#!/usr/bin/env python3
"""Telic MCP server: the worker's half of the feedback loop, as the same tools for ANY AI worker.

  server.py [--config PATH]
  server.py [--config PATH] --wake SURFACE [--count N]   ring one surface's worker once, then exit (the desktop overlay uses this)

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
import sys
import threading
import time
import traceback

HERE = pathlib.Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
sys.path.insert(0, str(HERE.parent / "scripts"))
import intents  # noqa: E402  (the intent.md status line)
import doorbell  # noqa: E402  (find, start, and wake a worker the same way the doorbell does)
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
]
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
        claude = doorbell.find_claude()
        if not claude and doorbell.agent_id(s) == "claude":
            raise ToolError("The claude command was not found on this computer.")
        action, detail = doorbell.wake_worker(claude, s, msg, doorbell.brief(s, 0, first=msg))
        if action == "error":
            raise ToolError(f"{s['name']}: {detail}")
        if action == "unreached":
            raise ToolError(f"{s['name']}: worker {detail} runs, but the message did not reach it.")
        note = {"held": "The worker waits on a question, so nothing was typed. Try again later.",
                "running": "The agent runs and has no attach, so no line was sent. It reads new notes with collect_notes."}
        return {"action": action, "worker_session": detail, **({"message": note[action]} if action in note else {})}
    raise ToolError(f"No tool named {name}.")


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
                                    "(say what changed), and when you are unsure. collect_notes and answers both give the person's replies (each once); answer them on the note. Read each note's history: back and forth on one part "
                                    "means add a control; \"more X\" twice means ask whether to research it, then save notes in .kit/library/. "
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


def main(argv=None):
    global OUT
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--config", help="the surfaces config (default: see above)")
    ap.add_argument("--wake", metavar="SURFACE", help="one-shot: wake that surface's worker (the wake tool), print the result, and exit; the desktop overlay uses it")
    ap.add_argument("--count", type=int, default=1, help="with --wake: how many notes wait (the line holds a count, never note text)")
    a = ap.parse_args(argv)
    if a.wake:
        try:
            s = find_surface(load_surfaces(a.config), a.wake)
            n = max(1, min(a.count, 1000))
            line = f"{n} new note{'s are' if n != 1 else ' is'} waiting on {s['name']}. Collect them with collect_notes."
            print(json.dumps(call_tool(a.config, "wake", {"surface": s["id"], "message": line}), ensure_ascii=False))
        except ToolError as e:
            print(json.dumps({"error": str(e)}, ensure_ascii=False))
            sys.exit(1)
        return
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
