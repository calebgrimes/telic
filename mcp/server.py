#!/usr/bin/env python3
"""Telic MCP server: the worker's half of the feedback loop, as the same tools for ANY AI worker.

  server.py [--config PATH]
  server.py [--config PATH] --wake SURFACE [--count N] [--if-running]   ring one surface's worker once, then exit (the desktop overlay uses this)

A local stdio MCP server (newline-delimited JSON-RPC 2.0). The AI client starts it; there is no network listener.
Surfaces come from --config, else ~/.config/telic/surfaces.json, else the doorbell config
~/.config/artifact-app-kit/doorbell.json. Read mcp/README.md. Python 3.9+ standard library only.
The server never runs note text as a command, and it never returns a token from the config.
"""
import argparse
import json
import os
import pathlib
import re
import subprocess
import sys
import threading
import time
import traceback

HERE = pathlib.Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
sys.path.insert(0, str(HERE.parent / "scripts"))
import intents  # noqa: E402  (the intent.md status line)
import doorbell  # noqa: E402  (find, start, and wake a worker the same way the doorbell does)
import other_ai  # noqa: E402  (another AI than Claude, on a desktop surface)
from adapters import ToolError, registry, write_atomic  # noqa: E402

NAME = "telic"
CONFIGS = [pathlib.Path("~/.config/telic/surfaces.json"), pathlib.Path("~/.config/ai-feedback-loops/surfaces.json"),
           doorbell.DEFAULT_CONFIG]  # the kit was called ai-feedback-loops before: its config still works
PROTOCOLS = ["2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05"]  # newest first
STATE_MAX_LINES = 30
MAX_WAIT = 600
ADAPTERS = registry()


# ---- config ------------------------------------------------------------------------

def slug(text):
    return re.sub(r"[^a-z0-9]+", "-", text.lower()).strip("-")[:63] or "surface"


def guess_adapter(s):
    if (pathlib.Path(s["project"]) / "tools" / "tv_notes.py").is_file() or re.search(r"\btv\b", s["name"], re.I):
        return "fire-tv"
    if re.search(r"\bapp\b", s["name"], re.I):
        return "app"
    return "website"


def load_surfaces(path):
    """The surfaces as a list of dicts. Raises ToolError (never exits): a bad config must not end the server."""
    paths = [pathlib.Path(path)] if path else [p.expanduser() for p in CONFIGS]
    found = next((p for p in paths if p.is_file()), None)
    if not found:
        raise ToolError("No surfaces config. Write ~/.config/telic/surfaces.json (see mcp/surfaces.example.json).")
    try:
        cfg = json.loads(found.read_text())
    except (OSError, ValueError) as e:
        raise ToolError(f"The surfaces config {found.name} is not valid JSON: {e}")
    out = []
    for s in cfg.get("surfaces", []) if isinstance(cfg, dict) else []:
        if not all(isinstance(s.get(k), str) and s[k] for k in ("name", "worker", "project")):
            raise ToolError(f"A surface in {found.name} has no name, worker, or project.")
        s = dict(s, project=os.path.expanduser(s["project"]))
        s["id"] = s.get("id") or slug(s["name"])
        s["state"] = os.path.expanduser(s.get("state") or os.path.join(s["project"], ".kit", "worker-state.md"))
        if s.get("review"):
            s["review"] = os.path.expanduser(s["review"])
        s["adapter"] = s.get("adapter") or guess_adapter(s)
        if s["adapter"] not in ADAPTERS:
            raise ToolError(f"{s['name']}: unknown adapter {s['adapter']!r}. Known: {', '.join(sorted(ADAPTERS))}.")
        out.append(s)
    if not out:
        raise ToolError(f"{found.name} lists no surfaces.")
    return out


# ---- the guards (small functions, so the selftest can take each one out) -------------

def find_surface(surfaces, key):
    for s in surfaces:
        if key in (s["id"], s["name"]):
            return s
    raise ToolError(f"No surface named {key!r}. list_surfaces gives the names.")


def question_ok(text, choices):
    n = len(text.split())
    if not 1 <= n <= 25:
        raise ToolError(f"The question has {n} words. Use 1 to 25 (best: 10 to 20).")
    if choices and (not 2 <= len(choices) <= 4 or any(not c.strip() or len(c) > 40 for c in choices)):
        raise ToolError("choices needs 2 to 4 short choices (40 characters each at most), or none for a text field.")


def state_ok(text):
    n = len(text.splitlines())
    if n > STATE_MAX_LINES:
        raise ToolError(f"The state file has {n} lines. Keep it to {STATE_MAX_LINES} lines or fewer. Nothing was written.")


def done_ok(ids, commit, assumed):
    if not ids or any(not re.fullmatch(r"[\w.\-]{1,80}", x) for x in ids):
        raise ToolError("note_ids needs one or more note ids (letters, digits, . _ -).")
    if commit and not re.fullmatch(r"[0-9a-f]{7,40}", commit):
        raise ToolError("commit must be a git hash: 7 to 40 characters of 0-9 and a-f.")
    if assumed and len(assumed) > 300:
        raise ToolError("assumed is longer than 300 characters.")


def intent_info(s):
    """{'intent': {title, status}} when the project (else its review folder) has an intent.md, else {}."""
    for d in (s["project"], s.get("review")):
        f = pathlib.Path(d, "intent.md") if d else None
        if f and f.is_file():
            title, status = intents.read(f)
            return {"intent": {"title": title, "status": status}}
    return {}


# ---- the tools ---------------------------------------------------------------------

def S(props=None, required=None):
    s = {"type": "object", "properties": props or {}, "additionalProperties": False}
    if required:
        s["required"] = required
    return s


SURFACE = {"type": "string", "description": "The surface id or name (list_surfaces gives them)."}
TOOLS = [
    ("list_surfaces", "The surfaces this server knows: id, name, adapter, agent, and worker name.", S()),
    ("collect_notes", "The ready notes of a surface, as protocol notes with their parts.", S({"surface": SURFACE}, ["surface"])),
    ("ask", "Show one question on the surface (25 words at most) and wait for the answer, or return timed_out and its id.",
     S({"surface": SURFACE, "question": {"type": "string"},
        "choices": {"type": "array", "items": {"type": "string"}, "maxItems": 4, "description": "2 to 4 buttons; none gives a text field."},
        "part": {"type": "string", "description": "The part to outline: a CSS selector or 'Pointed at' text on a website, a part key on the TV."},
        "wait_seconds": {"type": "integer", "minimum": 0, "maximum": MAX_WAIT, "description": "Seconds to wait for the answer (default 0)."}},
       ["surface", "question"])),
    ("answers", "Answers and the person's thread replies (kind \"reply\", with note_id) that came in and were not read yet, each one once.", S({"surface": SURFACE}, ["surface"])),
    ("reply", "Talk back on a note: add your message to its thread, which the person reads on the surface (1,000 characters at most).",
     S({"surface": SURFACE, "note_id": {"type": "string", "description": "A note id from collect_notes."}, "text": {"type": "string"}},
       ["surface", "note_id", "text"])),
    ("mark_done", "Mark notes DONE by note id, so the surface shows DONE on their parts.",
     S({"surface": SURFACE, "note_ids": {"type": "array", "items": {"type": "string"}, "minItems": 1},
        "commit": {"type": "string", "description": "The git commit of the change."},
        "assumed": {"type": "string", "description": "The answer you assumed when a question timed out."},
        "summary": {"type": "string", "description": "One short line about the change."}},
       ["surface", "note_ids"])),
    ("whats_new", "Add a What's new entry for a visible change, where the surface has one; else supported: false.",
     S({"surface": SURFACE, "title": {"type": "string"}, "text": {"type": "string"}}, ["surface", "title", "text"])),
    ("read_state", "Read the surface's state file (what the last worker left), and the Status and title of intent.md if the project has one. Read it first.", S({"surface": SURFACE}, ["surface"])),
    ("write_state", f"Rewrite the surface's state file, {STATE_MAX_LINES} lines or fewer. Write it last.",
     S({"surface": SURFACE, "text": {"type": "string"}}, ["surface", "text"])),
    ("wake", "Give a line to the surface's one worker if it runs, else start it with that line and the state rules.",
     S({"surface": SURFACE, "message": {"type": "string"}}, ["surface", "message"])),
    ("read_note", "Desktop surface: one note by id, with its thread, its picture files, its ledger status, and who owns it now. A worker that got a note by hand-off reads it here.",
     S({"surface": SURFACE, "note_id": {"type": "string"}}, ["surface", "note_id"])),
    ("forward", "Desktop surface: hand notes to the worker of the project that owns them. That worker starts in the project's folder, "
     "with its rules, memory, and tools, reads each note with read_note, and answers on this surface. Later replies on the note go to it too.",
     S({"surface": SURFACE, "note_ids": {"type": "array", "items": {"type": "string"}, "minItems": 1, "maxItems": 20},
        "project": {"type": "string", "description": "The project folder: an absolute path inside this surface's project folder, or the project of another surface."}},
       ["surface", "note_ids", "project"])),
    ("route", "Desktop surface: learn a line, so later notes from that app go straight to a project. Only after the person said yes: "
     "ask first (choices, the first one a yes), then pass the ask id. A host app (Finder, Claude, a browser, a terminal) needs window or name too.",
     S({"surface": SURFACE, "ask_id": {"type": "string"}, "project": {"type": "string"},
        "bundle_id": {"type": "string"}, "window": {"type": "string", "description": "A regular expression on the window title."},
        "name": {"type": "string", "description": "A regular expression on the part name."}},
       ["surface", "ask_id", "project", "bundle_id"])),
]
# Apps that hold many projects' things: a route for one of them must also name a window or a part.
HOST_APPS = {"com.apple.finder", "com.anthropic.claudefordesktop", "com.apple.Safari", "com.google.Chrome", "org.mozilla.firefox",
             "com.microsoft.edgemac", "company.thebrowser.Browser", "com.apple.Terminal", "com.googlecode.iterm2", "com.microsoft.VSCode"}
FORWARD_BRIEF = ("You are the worker of this project for notes that the person made on the desktop overlay. Another worker "
                 "(the dispatcher) handed them to you because they belong to this folder. Use this folder's CLAUDE.md, memory, "
                 "skills, and tools. Read each note with read_note, reply on it when you start and when you finish, and mark it "
                 "done on the surface the message names.")
TOOL_NAMES = {t[0] for t in TOOLS}


def text_arg(a, key, required=True, limit=4000):
    v = a.get(key)
    if v is None and not required:
        return None
    if not isinstance(v, str) or (required and not v.strip()):
        raise ToolError(f"{key} must be a text.")
    if len(v) > limit:
        raise ToolError(f"{key} is longer than {limit} characters.")
    return v


def call_tool(config, name, a):
    surfaces = load_surfaces(config)
    if name == "list_surfaces":
        return {"surfaces": [{"id": s["id"], "name": s["name"], "adapter": s["adapter"], "agent": doorbell.agent_id(s),
                              "worker": s["worker"]} for s in surfaces]}
    s = find_surface(surfaces, text_arg(a, "surface"))
    ad = ADAPTERS[s["adapter"]](s)
    if name in ("read_note", "forward", "route"):
        return hand_off(surfaces, s, ad, name, a)
    if name in ("collect_notes", "answers") and s["adapter"] == "desktop":
        failed = []
        auto_forward(surfaces, s, ad, failed=failed)  # notes on a learned route and replies on handed-off notes go to their owner first
        other_ai.take(s, ad, config)   # and what is for another AI goes there
        if name == "collect_notes" and other_ai.choice():
            out = {"notes": [], "delivery": f"The person picked {other_ai.name_of(other_ai.choice()[0])} for new notes. Do not look for them.", **({"replies": r} if (r := ad.replies()) else {})}
        else:
            out = ad.collect() if name == "collect_notes" else ad.answers()
        return {**out, **({"not_delivered": failed} if failed else {})}
    if name == "collect_notes":
        return ad.collect()
    if name == "ask":
        q = " ".join(text_arg(a, "question").split())
        choices = a.get("choices") or []
        if not isinstance(choices, list) or not all(isinstance(c, str) for c in choices):
            raise ToolError("choices must be a list of texts.")
        choices = [c.strip() for c in choices]
        question_ok(q, choices)
        wait = a.get("wait_seconds") or 0
        if not isinstance(wait, int) or not 0 <= wait <= MAX_WAIT:
            raise ToolError(f"wait_seconds must be a whole number from 0 to {MAX_WAIT}.")
        return ad.ask(q, choices, text_arg(a, "part", False, 300), wait)
    if name == "answers":
        return ad.answers()
    if name == "reply":
        nid = text_arg(a, "note_id", limit=80)
        if not re.fullmatch(r"[\w.\-]{1,80}", nid):
            raise ToolError("note_id needs a note id (letters, digits, . _ -).")
        return ad.reply(nid, text_arg(a, "text"))
    if name == "mark_done":
        ids = a.get("note_ids")
        ids = [str(x) for x in ids] if isinstance(ids, list) else []
        commit, assumed = text_arg(a, "commit", False, 40), text_arg(a, "assumed", False, 300)
        done_ok(ids, commit, assumed)
        return ad.mark_done(ids, commit, assumed, text_arg(a, "summary", False, 300))
    if name == "whats_new":
        return ad.whats_new(text_arg(a, "title", limit=80), text_arg(a, "text", limit=500))
    if name == "read_state":
        p = pathlib.Path(s["state"])
        out = {"path": str(p), "exists": p.is_file(), "text": p.read_text() if p.is_file() else ""}
        out.update(intent_info(s))
        return out
    if name == "write_state":
        text = text_arg(a, "text", limit=8000)
        state_ok(text)
        p = pathlib.Path(s["state"])
        p.parent.mkdir(parents=True, exist_ok=True)
        write_atomic(p, text if text.endswith("\n") else text + "\n")
        return {"path": str(p), "lines": len(text.splitlines())}
    if name == "wake":
        msg = text_arg(a, "message", limit=2000)
        if msg.lstrip().startswith("-"):
            raise ToolError("message must not start with '-': the claude command would read it as an option.")
        return ring(s, msg)
    raise ToolError(f"No tool named {name}.")


def ring(s, msg, start=True):
    claude = doorbell.find_claude()
    if not claude and doorbell.agent_id(s) == "claude":
        raise ToolError("The claude command was not found on this computer.")
    action, detail = doorbell.wake_worker(claude, s, msg, doorbell.brief(s, 0, first=msg), start)
    if action == "error":
        raise ToolError(f"{s['name']}: {detail}")
    if action == "unreached":
        raise ToolError(f"{s['name']}: worker {detail} runs, but the message did not reach it.")
    note = {"held": "The worker waits on a question, so nothing was typed. Try again later.",
            "running": "The agent runs and has no attach, so no line was sent. It reads new notes with collect_notes."}
    return {"action": action, "worker_session": detail, **({"message": note[action]} if action in note else {})}


# ---- hand-off (desktop surfaces) ---------------------------------------------------

def note_ids_ok(ids):
    if not isinstance(ids, list) or not ids or len(ids) > 20 or any(not isinstance(x, str) or not re.fullmatch(r"[\w.\-]{1,80}", x) for x in ids):
        raise ToolError("note_ids needs 1 to 20 note ids (letters, digits, . _ -).")
    return ids


def inside(root, folder):
    """A hand-off goes to a folder below the dispatcher's folder, never to that folder itself or outside it."""
    return root in folder.parents


def forward_target(surfaces, s, ad, project):
    """The worker that gets a hand-off: the surface whose project is that folder, else a worker made for the folder.
    The folder must be inside this surface's project folder (and not that folder itself), or another surface's project."""
    p = pathlib.Path(os.path.expanduser(project)) if isinstance(project, str) else None
    if p is None or not p.is_absolute() or not p.is_dir():
        raise ToolError("project must be the absolute path of a folder that exists.")
    rp = p.resolve()
    if any(t is not s and pathlib.Path(t["project"]).resolve() == rp for t in surfaces):
        return folder_worker(surfaces, s, ad, rp)
    root = pathlib.Path(s["project"]).resolve()
    if not inside(root, rp) and str(rp) not in {str(pathlib.Path(j["folder"]).expanduser().resolve()) for j in other_ai.Jobs(ad).all().values() if j.get("folder")}:
        raise ToolError(f"project must be a folder inside {root}, or the project of another surface. "
                        "A note for this folder itself: handle it here.")
    return folder_worker(surfaces, s, ad, rp)


def folder_worker(surfaces, s, ad, rp):
    """The worker of a folder: the surface whose project it is, else one made for it."""
    for t in surfaces:
        if t is not s and pathlib.Path(t["project"]).resolve() == rp:
            return t
    home = ad.store / "forwards" / slug(rp.name)
    return {"id": f"{s['id']}>{slug(rp.name)}", "name": f"{rp.name} (from {s['name']})", "adapter": s["adapter"],
            "worker": f"{rp.name} change (Telic)", "project": str(rp), "state": str(home / "state.md"),
            "record": str(home / "worker-kit.json"), "model": s.get("model"), "brief": s.get("forward_brief") or FORWARD_BRIEF}


def send_on(s, t, ids, why, start=True):
    """Ring the owner's worker with a line of ids only (never note text)."""
    line = (f"{why}: note{'s' if len(ids) != 1 else ''} {', '.join(ids)} on surface {s['id']}. "
            f"Call read_note (surface {s['id']}) for each, reply on it, do the work in this folder, then mark_done on surface {s['id']}.")
    claude = doorbell.find_claude()
    if not claude and doorbell.agent_id(t) == "claude":
        raise ToolError("The claude command was not found on this computer.")
    late = {"late": {"surface": s, "ids": ids}} if s["adapter"] == "desktop" else {}  # a ring in its own process tells the note when it gives up
    action, detail = doorbell.wake_worker(claude, {**t, **late}, line, doorbell.brief(t, 0, first=line), start)
    if action == "error":
        raise ToolError(f"{t['name']}: {detail}")
    return {"action": action, "worker": t["worker"], "worker_session": detail, "project": t["project"]}


def not_heard(s, ids, worker, why):
    """A line that waited for the owner of these notes did not go. The row and the thread say so, so the app shows it.
    A note that ended or was deleted in the meantime stays as it is."""
    ad = ADAPTERS["desktop"](s)
    reason = "it waits on a question" if why == "held" else "it was busy for too long, or it could not be reached"
    with ad.ledger_lock():
        open_ids = {c[0] for _, c in ad.rows()[0] if len(c) > 2 and c[2].upper().startswith("WORKING")} - other_ai.dropped(ad)
    for nid in ids:
        if nid in open_ids:
            other_ai.row(ad, nid, "FAILED")
            ad.reply(nid, f"This note did not reach {worker}: {reason}. Reply here to try again.")


def owner_of(surfaces, s, ad, rec):
    return forward_target(surfaces, s, ad, rec["project"])


def auto_forward(surfaces, s, ad, running=False, failed=None):
    """Before the dispatcher sees anything: new notes that match a learned line, and the person's new replies on
    handed-off notes, go to their owner. Returns how many notes went. A failure leaves the note for the dispatcher.
    running: only replies, and only for an owner that runs (--if-running). A reply on a deleted note always goes that way.
    failed: a list that gets one line for each owner that did not hear: its notes are taken, so nobody else would tell."""
    went, by = 0, {}
    lines = [] if running or other_ai.choice() else ad.routes()
    for n in ad.new_notes() if lines else []:
        line = next((r for r in lines if isinstance(r, dict) and r.get("project") and desktop_route_match(r, n)), None)
        if line:
            by.setdefault(line["project"], {"new": [], "reply": []})["new"].append(str(n["id"]))
    fw = ad.forwards()
    gone = {str(n.get("id")) for n in ad.saved() if isinstance(n, dict) and n.get("status") == "dropped"} if fw else set()
    hears = {}  # a deleted note has only a stop message: no owner starts for it
    for p in {r["project"] for i, r in fw.items() if running or i in gone}:
        try:
            hears[p] = doorbell.can_hear(doorbell.find_claude(), forward_target(surfaces, s, ad, p))
        except ToolError:
            hears[p] = False
    fw = {i: r for i, r in fw.items() if not (running or i in gone) or hears[r["project"]]}
    for nid in ad.take_replies(sorted(fw)) if fw else []:
        by.setdefault(fw[nid]["project"], {"new": [], "reply": []})["reply"].append(nid)
    for project, got in by.items():
        try:
            t = forward_target(surfaces, s, ad, project)
            taken = ad.claim(got["new"])
            if taken:
                ad.record_forward(taken, t["project"], t["worker"])
        except (ToolError, OSError) as e:
            if got["reply"] and failed is not None:
                failed.append(f"Note {', '.join(got['reply'])} did not reach its worker: {e}")
            continue  # the dispatcher then gets the new notes
        for ids, why in ((taken, "A learned route sends you new notes"), (got["reply"], "The person replied on notes you own")):
            if not ids:
                continue
            stop_only = all(i in gone for i in ids)
            try:
                action = send_on(s, t, ids, why, start=not running and not stop_only)["action"]
                bad = {"held": "it waits on a question", "unreached": "the message did not go through",
                       "not-running": "" if stop_only else "it stopped running"}.get(action)
            except subprocess.TimeoutExpired:
                bad = "the claude command did not answer in time"
            except (ToolError, OSError) as e:
                bad = str(e)
            if not bad:
                went += len(ids)
            elif failed is not None:
                failed.append(f"Note {', '.join(ids)} did not reach {t['worker']}: {bad}. Send it again later (the forward tool, or a reply on the note).")
    return went


def desktop_route_match(line, note):
    from adapters.desktop import route_match
    return route_match(line, note)


def route_ok(ad, ask_id, bundle_id, window, name):
    """The person said yes in the app: the ask exists, has choices, and its answer is the first choice."""
    if not re.fullmatch(r"q-[\w\-]{1,60}", ask_id or ""):
        raise ToolError("ask_id needs the id that ask returned (q-...).")
    f = ad.askdir / f"{ask_id}.json"
    try:
        q = json.loads(f.read_text())
    except (OSError, ValueError):
        raise ToolError(f"No question {ask_id}. Ask the person first, with choices; the first choice is the yes.")
    if not q.get("choices") or q.get("answer") != q["choices"][0]:
        raise ToolError("The person has not chosen the first choice (the yes) on that question. Nothing was learned.")
    if not re.fullmatch(r"[\w.\-]{1,200}", bundle_id or ""):
        raise ToolError("bundle_id needs the app id from the note's part (state.bundle_id).")
    if bundle_id in HOST_APPS and not (window or name):
        raise ToolError(f"{bundle_id} holds many projects' things: add window or name, so the line is narrow.")
    for rx in (window, name):
        if rx:
            try:
                re.compile(rx)
            except re.error as e:
                raise ToolError(f"Not a regular expression: {rx!r} ({e}).")


def hand_off(surfaces, s, ad, name, a):
    if s["adapter"] != "desktop":
        raise ToolError(f"{name} works on a desktop surface; {s['name']} is {s['adapter']}.")
    if name == "read_note":
        nid = text_arg(a, "note_id", limit=80)
        note_ids_ok([nid])
        return ad.note(nid)
    project = text_arg(a, "project", limit=500)
    if name == "forward":
        ids = note_ids_ok(a.get("note_ids"))
        have = {str(n.get("id")) for n in ad.saved()}
        missing = [x for x in ids if x not in have]
        if missing:
            raise ToolError(f"No note {', '.join(missing)} in .kit/notes.json of {s['name']}. Nothing was sent.")
        t = forward_target(surfaces, s, ad, project)
        ad.record_forward(ids, t["project"], t["worker"])
        return send_on(s, t, ids, "The dispatcher handed you")
    window, pname = text_arg(a, "window", False, 200), text_arg(a, "name", False, 200)
    bundle = text_arg(a, "bundle_id", limit=200)
    route_ok(ad, text_arg(a, "ask_id", limit=80), bundle, window, pname)
    t = forward_target(surfaces, s, ad, project)
    line = {"project": t["project"], "bundle_id": bundle, **({"window": window} if window else {}), **({"name": pname} if pname else {})}
    return {"learned": line, "routes": len(ad.add_route(line))}


# ---- MCP over stdio ----------------------------------------------------------------

OUT = sys.stdout
WRITE = threading.Lock()
CALLS = []  # tool calls in their threads: each one answers before the server ends


def reply(mid, result=None, error=None):
    msg = {"jsonrpc": "2.0", "id": mid}
    msg["error" if error else "result"] = error or result
    with WRITE:
        OUT.write(json.dumps(msg, ensure_ascii=False) + "\n")
        OUT.flush()


def run_tool(config, mid, p):
    name, a = p.get("name"), p.get("arguments") or {}
    if name not in TOOL_NAMES:
        return reply(mid, error={"code": -32602, "message": f"Unknown tool: {name}"})
    if not isinstance(a, dict):
        return reply(mid, error={"code": -32602, "message": "arguments must be an object"})
    try:
        r, bad = call_tool(config, name, a), False
    except ToolError as e:
        r, bad = {"error": str(e)}, True
    except Exception as e:  # one bad call must not end the server
        print(traceback.format_exc(), file=sys.stderr)
        r, bad = {"error": f"{type(e).__name__}: {e}"}, True
    reply(mid, {"content": [{"type": "text", "text": json.dumps(r, ensure_ascii=False, indent=1)}], "isError": bad})


def handle(config, m):
    if not isinstance(m, dict) or m.get("jsonrpc") != "2.0":
        return reply(m.get("id") if isinstance(m, dict) else None, error={"code": -32600, "message": "Invalid Request"})
    mid, method, p = m.get("id"), m.get("method"), m.get("params") or {}
    if mid is None:  # a notification (notifications/initialized and others): never answered
        return
    if method == "initialize":
        asked = p.get("protocolVersion")
        reply(mid, {"protocolVersion": asked if asked in PROTOCOLS else PROTOCOLS[0], "capabilities": {"tools": {}},
                    "serverInfo": {"name": NAME, "version": doorbell.version()},
                    "instructions": "The worker's half of the feedback loop. Call read_state first, then collect_notes. "
                                    "Ask the person only with ask, one question at a time. Report mark_done by note id. "
                                    "Call write_state last (30 lines or fewer). Talk back: call reply on a note when you start it, when you finish it "
                                    "(say what changed), and when you are unsure. collect_notes and answers both give the person's replies (each once); answer them on the note. If one of them has not_delivered, a handed-off note did not reach its worker: tell the person with reply on that note, or forward it again. Read each note's history: back and forth on one part "
                                    "means add a control; \"more X\" twice means ask whether to research it, then save notes in .kit/library/. "
                                    "A note handed to you names its surface: read it with read_note and answer on that surface. "
                                    "Read intent.md first; out-of-scope or big changes ask in the app before building."})
    elif method == "ping":
        reply(mid, {})
    elif method == "tools/list":
        reply(mid, {"tools": [{"name": n, "description": d, "inputSchema": s} for n, d, s in TOOLS]})
    elif method == "tools/call":
        # a thread for each call: an ask that waits must not stop ping or other calls
        t = threading.Thread(target=run_tool, args=(config, mid, p), daemon=True)
        CALLS.append(t)
        t.start()
    else:
        reply(mid, error={"code": -32601, "message": f"Method not found: {method}"})


def one_shot(a, failed):
    """--wake: hand off what has an owner or is for another AI, then ring the surface's worker for the rest. Returns the
    result to print; failed gets a line for each hand-off that did not arrive. Each way out goes back to main, which waits
    for the lines that a busy owner still has to get."""
    surfaces = load_surfaces(a.config)
    s = find_surface(surfaces, a.wake)
    n, bad = max(1, min(a.count, 1000)), None
    if s["adapter"] == "desktop":
        ad = ADAPTERS["desktop"](s)
        went = auto_forward(surfaces, s, ad, a.if_running, failed)
        if not a.if_running:
            took, more, bad = other_ai.take(s, ad, a.config)
            if bad and not more:
                raise bad
            if (took or other_ai.choice()) and not more:
                return {"action": "other-ai", "notes": took + went}
        left = len(ad.new_notes())
        if (went or failed) and not left and not ad.replies_waiting(stops=a.if_running):
            return {"action": "handed-off", "notes": went}
        if went:
            n = max(1, left)
    if a.if_running and not doorbell.can_hear(doorbell.find_claude(), s):
        return {"action": "not-running"}
    line = f"A reply or an answer of the person waits on {s['name']}. Call answers." if bad else f"{n} new note{'s are' if n != 1 else ' is'} waiting on {s['name']}. Collect them with collect_notes, then call answers: the person can have answered a question."
    out = ring(s, line, start=not a.if_running)
    if bad:  # Claude has its replies now. The new notes for the other AI still wait, and the person must know why
        failed.append(str(bad))
    return out


def main(argv=None):
    global OUT
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--config", help="the surfaces config (default: see above)")
    ap.add_argument("--wake", metavar="SURFACE", help="one-shot: wake that surface's worker (the wake tool), print the result, and exit; the desktop overlay uses it")
    ap.add_argument("--count", type=int, default=1, help="with --wake: how many notes wait (the line holds a count, never note text)")
    ap.add_argument("--if-running", action="store_true", help="with --wake: ring only a worker that runs; never start one (the overlay uses it for a deleted note)")
    a = ap.parse_args(argv)
    if a.wake:
        failed, out = [], {}
        try:
            out = one_shot(a, failed)
        except Exception as e:  # also after a crash: a line that waits for an owner must still go
            if not isinstance(e, ToolError):
                print(traceback.format_exc(), file=sys.stderr)
            failed.append(str(e) or type(e).__name__)
        late = doorbell.wait_queued()  # a busy worker (Windows): this program is the one that waits, also when another ring failed
        failed += [f"The worker did not hear it: it was busy or could not be reached ({r[0]}, {r[1]})."
                   for r in late if r[0] in ("unreached", "error", "held")]
        if failed:
            print(json.dumps({"error": " ".join(failed)}, ensure_ascii=False))
            print(" ".join(failed), file=sys.stderr)  # the overlay shows this line
            sys.exit(1)
        if out.get("action") == "queued":
            out.update(action=late[-1][0], worker_session=late[-1][1], waited=True)
        print(json.dumps(out, ensure_ascii=False))
        return
    doorbell.DETACH = True
    OUT, sys.stdout = sys.stdout, sys.stderr  # stdout is for JSON-RPC only: a stray print goes to stderr
    for line in sys.stdin:
        if not line.strip():
            continue
        try:
            m = json.loads(line)
        except ValueError:
            reply(None, error={"code": -32700, "message": "Parse error"})
            continue
        try:
            handle(a.config, m)
        except Exception as e:
            print(traceback.format_exc(), file=sys.stderr)
            if isinstance(m, dict) and m.get("id") is not None:
                reply(m["id"], error={"code": -32603, "message": str(e)})
    end = time.monotonic() + 5  # the client closed stdin: give quick calls time to answer, but not a long ask
    for t in CALLS:
        t.join(max(0.0, end - time.monotonic()))


if __name__ == "__main__":
    main()
