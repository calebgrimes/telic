#!/usr/bin/env python3
"""Selftest for mcp/server.py: talks MCP to it over stdio, against FAKE surfaces only.

  selftest.py           run every check (a temp website folder, a fake TV project, a fake `claude` on PATH)
  selftest.py --break   take out one guard at a time and show that its check then fails

No real config, no real TV, no real `claude`: HOME, PATH, and the config point into a temp folder.
Python 3 standard library only.
"""
import json
import os
import pathlib
import shutil
import subprocess
import sys
import tempfile
import threading
import time

MCP = pathlib.Path(__file__).resolve().parent
ROOT = MCP.parent
sys.path.insert(0, str(ROOT / "scripts"))
sys.path.insert(0, str(ROOT / "protocol"))
import conformance  # noqa: E402  (the protocol's own validator)
import doorbell  # noqa: E402  (its fake `claude` stub)

TOKEN = "secret-token-" + "x" * 24  # in the fake config; must never come back in any output

LEDGER = """# Site: change ledger

## Rows
| # | Request (the person's words, short) | Status | Where |
|---|---|---|---|
| 1 | Build the first version | DONE | v1 |
| 2 | Make the team heading say who we are | WORKING | |
| 3 | Give the cards more room | QUEUED | |
"""

TV_STUB = r'''#!/usr/bin/env python3
"""A fake tv_notes.py for the selftest: the same output lines as the real collector, no TV."""
import json, pathlib, re, sys, time
root = pathlib.Path(__file__).resolve().parent.parent
a = sys.argv[1:]
with open(root / "calls.jsonl", "a") as f:
    f.write(json.dumps(a) + "\n")
cmd = a[0] if a else ""
def replies():  # the person's thread replies: printed once, then gone from the "TV"
    q = root / "replies.txt"
    if q.is_file():
        print(q.read_text(encoding='utf-8'), end="")
        q.unlink()
wait = "--wait" in a
args = [x for i, x in enumerate(a[1:], 1) if x != "--wait" and a[i - 1] != "--wait"]
if cmd == "collect":
    ready = json.loads((root / "ready.json").read_text(encoding='utf-8'))
    print(f"ready {len(ready)} · waiting 0 · sent 0")
    if ready:
        (root / "tv-notes").mkdir(exist_ok=True)
        name = time.strftime("batch-%Y%m%d-%H%M%S.json")
        (root / "tv-notes" / name).write_text(json.dumps(ready, indent=2) + "\n", encoding='utf-8')
        for n in ready:
            print(f"  {n['id']} | {n['name']} | {n['key']} | {n['text']}")
        print(f"saved {name}; {len(ready)} marked sent on the TV")
        (root / "ready.json").write_text("[]", encoding='utf-8')
    replies()
elif cmd == "ask":
    if len(args) > 2 and args[2] and not re.fullmatch(r"[\w:.\-]+", args[2]):
        sys.exit(f"✖ Not a part key: {args[2]}")
    print(f"◆ ASKED 4242 | {args[0]}")
    if wait:
        print("✔ ANSWER 99 | an older answer")
        print("✔ ANSWER 4242 | " + (root / "tv_answer.txt").read_text(encoding='utf-8').strip())
        print("open questions on the TV: 0")
elif cmd == "answers":
    print("✔ ANSWER 7 | Yes")
    replies()
    print("open questions on the TV: 0")
elif cmd == "reply":
    if args[0] == "404":
        sys.exit("✖ No note 404 on the TV")
    print(f"✔ REPLIED {args[0]} m7")
elif cmd == "done":
    print(f"✔ DONE reported for {len(a[1].split(','))} notes")
else:
    sys.exit("✖ unknown command")
'''

AGENT_STUB = """#!/usr/bin/env python3
import json, pathlib, sys, time
with open(pathlib.Path(__file__).resolve().parent / "agent-calls.jsonl", "a") as f:
    f.write(json.dumps(sys.argv[1:]) + "\\n")
time.sleep(6)
"""

TV_READY = [
    {"id": 5, "text": "Make these | two tiles bigger", "key": "tile:com.example.video + tile:com.example.music",
     "name": "Video tile + Music tile", "state": "wait", "at": 1764900000000},
    {"id": 6, "text": "Make the clock smaller", "key": "clock", "name": "Clock", "state": "wait"},
]

# The guards that --break takes out, one at a time. Each patch runs in the server process before main().
BREAKS = {
    "state cap": ("server.state_ok = lambda text: None",
                  "write_state refuses 31 lines and keeps the old file"),
    "surface lookup": ("server.find_surface = lambda surfaces, key: next("
                       "(s for s in surfaces if key in (s['id'], s['name'])), surfaces[0])",
                       "an unknown surface gives a tool error, not a crash, and the server still answers"),
    "one worker": ("server.doorbell.find_worker = lambda claude, name: None",
                   "a second wake messages the running worker, with no second start"),
    "collected marks": ("import adapters.website as w; o = w.write_atomic; w.write_atomic = lambda p, t: None if str(p).endswith('collected.json') else o(p, t)",
                        "website collect from notes.json gives the waiting and sent notes as valid protocol notes, with their boxes, and a second call gives none"),
    "history": ("import adapters.website as w; w.history_of = lambda note, saved, row_status: []",
                "a note on a part with two earlier notes returns them in history, newest first, at most 5, with the ledger status"),
    "agent pid check": ("server.doorbell.agent_running = lambda pidfile: False",
                        "a second wake of a non-claude agent starts no second copy"),
    "whats_new cap": ("import adapters; adapters.WHATS_NEW_KEEP = 10 ** 9",
                      "whats_new keeps the last 50 entries, ids still increasing"),
    "intent status": ("server.intent_info = lambda s: {}",
                      "read_state returns the Status and title of intent.md when the project has one, and no intent key when it has none"),
    "resend dedupe": ("import adapters.website as w; w.conformance.merge_notes = lambda e, i, new=False: (list(e) + list(i), [])",
                      "a note sent twice with the same id and the same content is collected once, with no error"),
    "conflict check": ("import adapters.website as w; w.conformance.merge_notes = lambda e, i, new=False: (list({n['id']: n for n in list(e) + list(i)}.values()), [])",
                       "the same id with other content is rejected as a conflict and the first note stays"),
    "size cap note": ("import adapters.website as w; w.conformance.NOTE_MAX_BYTES = 10 ** 9",
                      "a note over 65,536 bytes is rejected with its size, and the other notes still come"),
    "unknown field": ("import adapters.website as w; w.conformance.schema = lambda name: {'properties': {k: 1 for k in ('id', 'text', 'parts', 'created', 'channel', 'size', 'status', 'commit', 'history', 'assumed', 'colour')}}",
                      "a note with an unknown top-level field is rejected and named"),
    "legacy id": ("import adapters.website as w, re; w.conformance.LEGACY_ID_RE = re.compile(r'[0-9a-f]{8}-[0-9a-f-]{27}')",
                  "a legacy non-UUID note still collects and is marked done by its id, like a UUID note"),
    "pickup record": ("import adapters.website as w; w.Website.pickup = lambda self, ok, error='': None",
                      "collect leaves .kit/pickup.json: ok true after a good call, ok false with the reason after a failed one"),
    "thread guards": ("import adapters.website as w; w.thread_ok = lambda ids, note_id, text: None",
                      "reply refuses an unknown note id and a text over 1,000 characters, and writes no thread file for them"),
    "reply seen list": ("import adapters.website as w; w.Website.replies = lambda self: [x for f in sorted(self.threads.glob('*.json')) "
                        "for m in __import__('json').loads(f.read_text(encoding='utf-8'))['messages'] if m['from'] == 'person' for x in [{'kind': 'reply', 'note_id': f.stem, 'text': m['text'], 'at': m['at'], 'id': m['id']}]]",
                        "answers returns the person's thread reply once, as kind reply with its note id, and an agent message is not returned"),
    "tv reply guards": ("import adapters.fire_tv as f; f.THREAD_TEXT = 10 ** 9; f.FireTV.reply = lambda self, n, t: {'id': 'm7', 'note_id': n, 'shown': str(self.run(['reply', n, t]))}",
                        "TV reply refuses a note id that is not a number and a text over 1,000 characters before it runs anything"),
    "tv replies parse": ("import adapters.fire_tv as f; f.FireTV.parse_replies = staticmethod(lambda out: [])",
                         "TV answers and collect hand over the person's thread replies, once each, as kind reply"),
    "reopened row": ("import adapters.desktop as d; d.Desktop.reopen = lambda self, ids: set()",
                     "a reply on an ended desktop note sets its row back to WORKING when answers gives it; a reply on a deleted note does not"),
    "end record": ("import adapters.desktop as d; del d.Desktop.mark_done",
                   "desktop mark_done records the time and the count of each end in .kit/ends.json, and a refused call changes no count"),
    "deleted owner": ("server.doorbell.can_hear = lambda claude, s: True; d = server.doorbell; o = d.wake_worker; d.wake_worker = lambda c, s, l, b, start=True: o(c, s, l, b)",
                      "a stop message on a deleted handed-off note starts no owner at a plain --wake or collect"),
    "desktop store": ("import adapters.desktop as d; d.Desktop.kit = property(lambda self: __import__('pathlib').Path(self.s['project']) / '.kit')",
                      "desktop collect reads the store's .kit/notes.json (not the project): the sent and waiting notes, valid, once each, with a WORKING row for each"),
    "question length": ("server.question_ok = lambda text, choices: None",
                        "a question of 26 words is refused and writes no file"),
    "hand-off folder": ("server.inside = lambda root, folder: True",
                        "forward refuses a folder outside the surface's project folder and the folder itself, and starts nothing"),
    "route yes": ("server.route_ok = lambda ad, ask_id, bundle_id, window, name: None",
                  "route learns nothing before the person picks the first choice, nor for a host app with no window or name"),
    "owner replies": ("server.auto_forward = lambda *a, **k: 0",
                      "a person reply on a handed-off note rings its owner, and the dispatcher's collect does not get it"),
    "ended worker": ("server.doorbell.turn_over = lambda w: w.get('state') == 'blocked'",
                     "resume mode: --wake reaches a worker that shows done, at once and as the same worker"),
    "idle worker": ("d = server.doorbell; o = d.turn_over; d.turn_over = lambda w: w.get('status') != 'idle' and o(w) or w.get('state') == 'done'",
                    "resume mode: --wake reaches a worker that shows working and idle when its transcript shows an ended turn"),
    "just started": ("d = server.doorbell; o = d.turn_over; d.turn_over = lambda w: w.get('status') == 'idle' or o(w)",
                     "resume mode: --wake does not stop a worker that shows idle before its first turn"),
    "stop before resume": ("d = server.doorbell; o = d.run_claude; d.run_claude = lambda c, a, p: d.subprocess.CompletedProcess(a, 0, '', '') if a[0] == 'stop' else o(c, a, p)",
                           "resume mode: --wake leaves no copy of a worker that is still open"),
    "program closed": ("server.doorbell.program_open = lambda pid: False",
                       "resume mode: --wake waits until the stopped worker's program has closed before it resumes"),
    "one-shot wait": ("server.doorbell.wait_queued = lambda: [('sent', 'abcd1234')]",
                      "resume mode: --wake on a busy worker stays until the turn ends, does not stop it, and then sends the line once"),
    "give up": ("server.doorbell.wait_queued = lambda: [('sent', 'abcd1234')]",
                "resume mode: --wake that never reaches a busy worker exits 1 with a plain reason"),
    "turn started": ("server.doorbell.turn_started = lambda *a: None",
                     "resume mode: a second --wake does not stop a worker that was just resumed and still shows idle"),
    "no late start": ("d = server.doorbell; o = d.wake_worker; d.wake_worker = lambda c, s, l, b, start=True: o(c, s, l, b)",
                      "resume mode: --wake --if-running starts no worker when the busy one goes away while the line waits"),
    "wait after error": ("o = server.ring; server.ring = (lambda *a, **k: __import__('os')._exit(1)) if '--wake' in sys.argv else o",
                         "resume mode: when the surface's own ring fails, a line that waits for another owner still goes, and the exit is 1"),
    "owner did not hear": ("o = server.send_on; server.send_on = lambda *a, **k: dict(o(*a, **k), action='sent')",
                           "resume mode: a handed-off note whose owner waits on a question, or is not reached, exits 1 and names the note"),
    "other AI way out": ("server.doorbell.wait_queued = lambda: []",
                         "resume mode: with another AI picked, a busy owner of a handed-off note still gets the reply that waits"),
    "other AI, late line": ("server.other_ai.choice = lambda: None",
                            "resume mode: a note for another AI never goes to a Claude worker, also not through a line that waited"),
    "own process tells": ("o = server.doorbell.wake_worker; server.doorbell.wake_worker = lambda c, s, *a: o(c, {k: v for k, v in s.items() if k != 'late'}, *a)",
                          "resume mode: a handed-off note whose owner stays busy too long is FAILED with a message, also after the MCP server has ended"),
    "hung owner": ("server.subprocess = __import__('types').SimpleNamespace(TimeoutExpired=KeyError)",
                   "one owner that hangs does not lose the reply for the next owner"),
    "own process": ("server.doorbell.ring_apart = lambda *a: False",
                    "resume mode: a line that the wake tool queued still goes after the MCP server has ended"),
    "wake lock": ("import os, time, contextlib; f = os.path.join(os.environ['DOORBELL_STUB'], 'agents.json'); "  # both rings go at one moment, or they can miss each other by luck
                  "server.doorbell.wake_lock = lambda s: (time.sleep(max(0, os.path.getmtime(f) + 3 - time.time())) if os.path.exists(f) else None, contextlib.nullcontext())[1]",
                  "resume mode: two --wake at the same moment both reach the one worker, with no copy and no second start"),
}


class Client:
    def __init__(self, cmd, env):
        self.p = subprocess.Popen(cmd, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                                  text=True, encoding="utf-8", env=env, bufsize=1)
        self.n = 0
        self.raw = []  # every stdout line, to prove the server prints only JSON-RPC
        threading.Thread(target=lambda: [None for _ in self.p.stderr], daemon=True).start()

    def send(self, obj):
        self.p.stdin.write((obj if isinstance(obj, str) else json.dumps(obj)) + "\n")
        self.p.stdin.flush()

    def read(self, timeout=60):
        line = [None]

        def get():
            line[0] = self.p.stdout.readline()
        t = threading.Thread(target=get, daemon=True)
        t.start()
        t.join(timeout)
        if not line[0]:
            raise RuntimeError("the server gave no answer")
        self.raw.append(line[0])
        return json.loads(line[0])

    def rpc(self, method, params=None, timeout=60):
        self.n += 1
        msg = {"jsonrpc": "2.0", "id": self.n, "method": method}
        if params is not None:
            msg["params"] = params
        self.send(msg)
        while True:
            r = self.read(timeout)
            if r.get("id") == self.n:
                return r

    def call(self, name, args=None, timeout=60):
        """(result object, is_error). A JSON-RPC error counts as an error too."""
        r = self.rpc("tools/call", {"name": name, "arguments": args or {}}, timeout)
        if "error" in r:
            return r["error"], True
        res = r["result"]
        return json.loads(res["content"][0]["text"]), bool(res.get("isError"))

    def close(self):
        try:
            self.p.stdin.close()
            self.p.wait(10)
        except Exception:
            self.p.kill()


def setup(tmp):
    (tmp / "bin").mkdir()
    stub = tmp / "bin" / "claude"
    stub.write_text(doorbell.STUB.replace("{py}", sys.executable), encoding='utf-8')
    stub.chmod(0o755)
    if os.name == "nt":  # Windows finds a program by PATHEXT; a .py fake runs by Python, so cmd.exe never cuts the multi-line brief
        (tmp / "bin" / "claude.py").write_text(doorbell.STUB.replace("{py}", sys.executable), encoding='utf-8')
    web = tmp / "site"
    (web / "review").mkdir(parents=True)
    (web / "changes.md").write_text(LEDGER, encoding='utf-8')
    tv = tmp / "tv"
    (tv / "tools").mkdir(parents=True)
    (tv / "tools" / "tv_notes.py").write_text(TV_STUB, encoding='utf-8')
    (tv / "ready.json").write_text(json.dumps(TV_READY), encoding='utf-8')
    (tv / "tv_answer.txt").write_text("Bigger\n", encoding='utf-8')
    app = tmp / "app"
    (app / ".kit").mkdir(parents=True)
    (app / "changes.md").write_text(LEDGER, encoding='utf-8')
    for d in ("codex", "gemini", "deskproj"):
        (tmp / d).mkdir()
    (tmp / "fake-agent.py").write_text(AGENT_STUB, encoding='utf-8')
    cfg = {"surfaces": [
        {"id": "test-site", "name": "Test site", "adapter": "website", "worker": "Test site change",
         "project": str(web), "review": str(web / "review"), "token": TOKEN, "allow": ["127.0.0.1"]},
        {"name": "Test TV", "worker": "Test TV change", "project": str(tv), "token": TOKEN,
         "brief": "Handle the test notes."},
        {"name": "Test app", "adapter": "app", "worker": "Test app change", "project": str(app)},
        {"name": "Test codex", "adapter": "website", "worker": "Test codex change", "project": str(tmp / "codex"),
         "agent": {"id": "codex", "start": [sys.executable, str(tmp / "fake-agent.py"), "{brief}"], "confirmed": False}},
        {"name": "Test gemini", "adapter": "website", "worker": "Test gemini change", "project": str(tmp / "gemini"),
         "agent": {"id": "gemini", "confirmed": False}},
        {"id": "test-desktop", "name": "Test desktop", "adapter": "desktop", "worker": "Test desktop change",
         "project": str(tmp / "deskproj")},
    ]}
    (tmp / "surfaces.json").write_text(json.dumps(cfg), encoding='utf-8')
    env = dict(os.environ, HOME=str(tmp), USERPROFILE=str(tmp), DOORBELL_STUB=str(tmp),
               PYTHONIOENCODING="utf-8", PYTHONUTF8="1",
               DOORBELL_PROJECTS=str(tmp / "projects"), TELIC_AGENTS_DIR=str(tmp / "links"), TELIC_RESUME_WAIT="0.3", TELIC_RESUME_GIVE_UP="60",  # the resume path reads the worker's transcript
               PATHEXT=os.environ.get("PATHEXT", "") + os.pathsep + ".PY",
               PATH=f"{tmp / 'bin'}{os.pathsep}{os.environ.get('PATH', '')}")
    return web, tv, env


def run(patch=None):
    tmp = pathlib.Path(tempfile.mkdtemp(prefix="afl-mcp-selftest-"))
    web, tv, env = setup(tmp)
    server = MCP / "server.py"
    if patch:
        code = f"import sys; sys.path.insert(0, {str(MCP)!r}); import server; {patch}; server.main(sys.argv[1:])"
        cmd = [sys.executable, "-c", code, "--config", str(tmp / "surfaces.json")]
    else:
        cmd = [sys.executable, str(server), "--config", str(tmp / "surfaces.json")]
    checks = []

    def check(what, test):
        try:
            ok = bool(test())
        except Exception as e:  # a crash in a check is a FAIL, with the reason
            ok = False
            what += f"  ({type(e).__name__}: {e})"
        checks.append((what, ok))

    if not server.is_file():
        checks.append(("mcp/server.py exists", False))
        return finish(checks, tmp)
    c = Client(cmd, env)
    try:
        init = c.rpc("initialize", {"protocolVersion": "2025-06-18", "capabilities": {},
                                    "clientInfo": {"name": "selftest", "version": "0"}})
        c.send({"jsonrpc": "2.0", "method": "notifications/initialized"})
        check("initialize gives the server name, the client's protocol version, and the tools capability",
              lambda: init["result"]["serverInfo"]["name"] == "telic"
              and init["result"]["protocolVersion"] == "2025-06-18" and "tools" in init["result"]["capabilities"])
        tools = c.rpc("tools/list")["result"]["tools"]
        want = {"list_surfaces", "collect_notes", "ask", "answers", "mark_done", "whats_new", "read_state",
                "write_state", "wake", "reply", "read_note", "forward", "route"}
        check("tools/list has all 13 tools, each with a description and an object inputSchema",
              lambda: {t["name"] for t in tools} == want and all(
                  t["description"] and t["inputSchema"]["type"] == "object" for t in tools))
        check("ping answers", lambda: c.rpc("ping")["result"] == {})

        surf, bad = c.call("list_surfaces")
        check("list_surfaces gives 6 surfaces with id, name, adapter, agent, worker; the TV adapter comes from its folder",
              lambda: not bad and [s["id"] for s in surf["surfaces"]] == ["test-site", "test-tv", "test-app", "test-codex", "test-gemini", "test-desktop"]
              and surf["surfaces"][3]["agent"] == "codex"
              and surf["surfaces"][1]["adapter"] == "fire-tv"
              and all(set(s) == {"id", "name", "adapter", "agent", "worker"} for s in surf["surfaces"]))

        def valid(notes, sid):
            rules = [conformance.RULES[r]({"id": sid}, notes, []) for r in ("R3", "R4", "R5")]
            return notes and not any(rules) and \
                all(not conformance.validate(n, conformance.schema("note.schema.json")) for n in notes)

        wn, bad = c.call("collect_notes", {"surface": "test-site"})
        check("website collect gives the open ledger rows as valid protocol notes",
              lambda: not bad and [n["id"] for n in wn["notes"]] == ["2", "3"] and valid(wn["notes"], "test-site")
              and [n["status"] for n in wn["notes"]] == ["working", "waiting"] and all(n["history"] == [] for n in wn["notes"]))
        saved = json.loads((MCP.parent / "protocol" / "examples" / "website" / "notes.json").read_text(encoding='utf-8'))
        kit = web / ".kit"
        kit.mkdir()
        (kit / "notes.json").write_text(json.dumps(saved), encoding='utf-8')
        n1, bad = c.call("collect_notes", {"surface": "test-site"})
        n2, bad2 = c.call("collect_notes", {"surface": "test-site"})
        check("website collect from notes.json gives the waiting and sent notes as valid protocol notes, with their boxes, and a second call gives none",
              lambda: not bad and not bad2 and [n["id"] for n in n1["notes"]] == ["5", "6"] and valid(n1["notes"], "test-site")
              and n1["notes"][1]["parts"][0]["box"]["w"] == 300 and n2["notes"] == []
              and json.loads((kit / "collected.json").read_text(encoding='utf-8'))["ids"] == ["5", "6"])
        saved["notes"].append({**saved["notes"][3], "id": "7", "status": "waiting"})
        (kit / "notes.json").write_text(json.dumps(saved), encoding='utf-8')
        n3, _ = c.call("collect_notes", {"surface": "test-site"})
        check("a note added later is collected once, and the old ones are not given again",
              lambda: [n["id"] for n in n3["notes"]] == ["7"])
        extra = [{**saved["notes"][3], "id": "2", "status": "waiting", "created": "2026-12-05T18:00:00Z"},
                 {**saved["notes"][3], "id": "8", "status": "waiting", "created": "2026-12-05T19:00:00Z"},
                 {**saved["notes"][0], "id": "9", "status": "waiting", "created": "2026-12-05T19:01:00Z",
                  "parts": [{**saved["notes"][0]["parts"][0], "id": "new part", "selector": "#brand-new"}]}]
        (kit / "notes.json").write_text(json.dumps({**saved, "notes": saved["notes"] + extra}), encoding='utf-8')
        n5, bad = c.call("collect_notes", {"surface": "test-site"})
        h = {n["id"]: n["history"] for n in n5["notes"]}
        check(BREAKS["history"][1],
              lambda: not bad and valid(n5["notes"], "test-site") and [x["id"] for x in h["8"]] == ["7", "6", "2"]
              and h["8"][0]["text"] == saved["notes"][3]["text"] and [x["status"] for x in h["8"]] == ["waiting", "sent", "working"])
        check("a note on a part with no earlier note has an empty history, and a changes.md row sets the status in history",
              lambda: h["9"] == [] and h["8"][2]["status"] == "working")
        tmpl = saved["notes"][3]
        u1, u2, u3, u4 = ("0b9f6c1e-3d4a-4f5b-8c7d-9e0a1b2c3d4" + c for c in "1234")
        (web / "changes.md").write_text((web / "changes.md").read_text(encoding='utf-8') + f"| {u1} | A UUID note | WORKING | |\n| L-9 | A legacy note | WORKING | |\n", encoding='utf-8')
        (kit / "notes.json").write_text(json.dumps({**saved, "notes": saved["notes"] + [
            {**tmpl, "id": u1, "status": "waiting"}, {**tmpl, "id": u1, "status": "waiting"},
            {**tmpl, "id": u2, "text": "First words"}, {**tmpl, "id": u2, "text": "Other words"},
            {**tmpl, "id": u3, "history": [{"id": "1", "text": "x" * 70000, "status": "done"}]},
            {**tmpl, "id": u4, "colour": "blue"}, {**tmpl, "id": "L-9", "status": "waiting"}]}), encoding='utf-8')
        sn, bad = c.call("collect_notes", {"surface": "test-site"})
        rej = {r["id"]: r["error"] for r in sn.get("rejected", [])}
        got = {n["id"]: n for n in sn["notes"]}
        check(BREAKS["resend dedupe"][1], lambda: not bad and [n["id"] for n in sn["notes"]].count(u1) == 1 and u1 not in rej)
        check(BREAKS["conflict check"][1], lambda: "conflict" in rej.get(u2, "") and got[u2]["text"] == "First words")
        check(BREAKS["size cap note"][1], lambda: "bytes" in rej.get(u3, "") and u3 not in got and u1 in got)
        check(BREAKS["unknown field"][1], lambda: "unknown field colour" in rej.get(u4, "") and u4 not in got)
        d, bad = c.call("mark_done", {"surface": "test-site", "note_ids": ["L-9", u1], "commit": "4be91c0"})
        md2 = (web / "changes.md").read_text(encoding='utf-8')
        check(BREAKS["legacy id"][1], lambda: "L-9" in got and not bad and f"| L-9 | A legacy note | DONE 4be91c0 |" in md2 and f"| {u1} | A UUID note | DONE 4be91c0 |" in md2)
        def rj(f):
            try:
                return json.loads(f.read_text(encoding='utf-8'))
            except OSError:
                return {}
        pk = rj(kit / "pickup.json")
        (kit / "notes.json").write_text("{not json", encoding='utf-8')
        _, badc = c.call("collect_notes", {"surface": "test-site"})
        pk2 = rj(kit / "pickup.json")
        (kit / "notes.json").write_text(json.dumps(saved), encoding='utf-8')
        c.call("collect_notes", {"surface": "test-site"})
        pk3 = rj(kit / "pickup.json")
        check(BREAKS["pickup record"][1], lambda: pk.get("ok") is True and pk["at"].endswith("Z") and badc and pk2.get("ok") is False and pk2["error"] and pk3.get("ok") is True)
        (kit / "notes.json").write_text(json.dumps(saved), encoding='utf-8')
        (kit / "notes.json").rename(kit / "gone.json")
        n4, bad = c.call("collect_notes", {"surface": "test-site"})
        check("website collect falls back to the changes.md rows when notes.json is missing",
              lambda: not bad and [n["id"] for n in n4["notes"]] == ["2", "3"])
        (kit / "gone.json").rename(kit / "notes.json")
        tn, bad = c.call("collect_notes", {"surface": "Test TV"})
        check("TV collect reads the saved batch: valid notes, a group key gives 2 parts, a pipe in the text survives",
              lambda: not bad and valid(tn["notes"], "test-tv") and [n["id"] for n in tn["notes"]] == ["5", "6"]
              and [p["id"] for p in tn["notes"][0]["parts"]] == ["tile:com.example.video", "tile:com.example.music"]
              and tn["notes"][0]["text"] == "Make these | two tiles bigger"
              and tn["notes"][0]["created"].startswith("2025-12-05"))

        askdir = web / "review" / "ask"

        def answer_soon():
            end = time.time() + 20
            while time.time() < end:
                for p in askdir.glob("*.json") if askdir.is_dir() else []:
                    q = json.loads(p.read_text(encoding='utf-8'))
                    if "answer" not in q:
                        q.update(answer="More space", answeredAt="2026-12-06T10:00:00Z")
                        tmpf = p.with_suffix(".page.tmp")
                        tmpf.write_text(json.dumps(q), encoding='utf-8')
                        os.replace(tmpf, p)
                        return
                time.sleep(0.2)
        threading.Thread(target=answer_soon, daemon=True).start()
        a, bad = c.call("ask", {"surface": "test-site", "question": "Should the cards get more space or get smaller?",
                                "choices": ["More space", "Smaller cards"], "part": "#cards", "wait_seconds": 15})
        files = list(askdir.glob("*.json")) if askdir.is_dir() else []
        q = json.loads(files[0].read_text(encoding='utf-8')) if files else {}
        check("website ask writes one question file in the ask.py form and returns the answer the person gave",
              lambda: not bad and a.get("answer") == "More space" and len(files) == 1
              and q["point"] == "#cards" and q["choices"] == ["More space", "Smaller cards"] and q["id"] == a["id"])
        a2, bad2 = c.call("ask", {"surface": "test-site", "question": "Is this the right footer?", "wait_seconds": 1})
        check("a question with no answer in its wait gives timed_out and its id",
              lambda: not bad2 and a2.get("timed_out") is True and a2.get("id"))
        long_q = " ".join(["word"] * 26) + "?"
        _, bad3 = c.call("ask", {"surface": "test-site", "question": long_q})
        check(BREAKS["question length"][1],
              lambda: bad3 and len(list(askdir.glob("*.json"))) == 2)
        late = askdir / (a2["id"] + ".json")
        lq = json.loads(late.read_text(encoding='utf-8'))
        lq.update(answer="Yes", answeredAt="2026-12-06T10:01:00Z")
        late.write_text(json.dumps(lq), encoding='utf-8')
        ans1, _ = c.call("answers", {"surface": "test-site"})
        ans2, _ = c.call("answers", {"surface": "test-site"})
        check("answers gives a late answer once, and not the one ask already returned",
              lambda: [x["id"] for x in ans1["answers"]] == [a2["id"]] and ans1["answers"][0]["answer"] == "Yes"
              and ans2["answers"] == [])
        nid = json.loads((kit / "notes.json").read_text(encoding='utf-8'))["notes"][0]["id"]
        tf = kit / "threads" / f"{nid}.json"
        r1, bad = c.call("reply", {"surface": "test-site", "note_id": nid, "text": "Started on it."})
        t1 = json.loads(tf.read_text(encoding='utf-8')) if tf.is_file() else {}
        check("reply writes an agent message into .kit/threads/<note id>.json with an id, a time, and the note id",
              lambda: not bad and t1["note"] == nid and len(t1["messages"]) == 1 and t1["messages"][0]["from"] == "agent"
              and t1["messages"][0]["text"] == "Started on it." and t1["messages"][0]["at"].endswith("Z") and t1["messages"][0]["id"])
        _, bad1 = c.call("reply", {"surface": "test-site", "note_id": "no-such-note", "text": "Hi"})
        _, bad2 = c.call("reply", {"surface": "test-site", "note_id": nid, "text": "x" * 1001})
        check(BREAKS["thread guards"][1],
              lambda: bad1 and bad2 and not (kit / "threads" / "no-such-note.json").exists()
              and len(json.loads(tf.read_text(encoding='utf-8'))["messages"]) == 1)
        t1["messages"].append({"id": "p1", "from": "person", "text": "Make it blue.", "at": "2026-12-10T10:00:00Z"})
        tf.write_text(json.dumps(t1), encoding='utf-8')  # the add-on's write
        r2, _ = c.call("reply", {"surface": "test-site", "note_id": nid, "text": "Done, it is blue."})
        check("a second reply keeps the person message that was written in between",
              lambda: [m["from"] for m in json.loads(tf.read_text(encoding='utf-8'))["messages"]] == ["agent", "person", "agent"])
        ra1, _ = c.call("answers", {"surface": "test-site"})
        ra2, _ = c.call("answers", {"surface": "test-site"})
        check(BREAKS["reply seen list"][1],
              lambda: [(x["kind"], x["note_id"], x["text"], x["id"]) for x in ra1["answers"]] == [("reply", nid, "Make it blue.", "p1")]
              and ra1["answers"][0]["at"] == "2026-12-10T10:00:00Z" and ra2["answers"] == [])
        t1["messages"] = [{"id": f"a{i}", "from": "agent", "text": "m", "at": "2026-12-10T10:00:00Z"} for i in range(200)]
        tf.write_text(json.dumps(t1), encoding='utf-8')
        c.call("reply", {"surface": "test-site", "note_id": nid, "text": "newest"})
        t3 = json.loads(tf.read_text(encoding='utf-8'))["messages"]
        check("a thread keeps 200 messages at most: the oldest one goes", lambda: len(t3) == 200 and t3[-1]["text"] == "newest" and t3[0]["id"] == "a1")
        ta, bad = c.call("ask", {"surface": "test-tv", "question": "Bigger or smaller tiles?",
                                 "choices": ["Bigger", "Smaller"], "part": "tile:com.example.video", "wait_seconds": 30})
        check("TV ask returns the answer to its own question id, not an older one",
              lambda: not bad and ta.get("id") == "4242" and ta.get("answer") == "Bigger")
        tans, bad = c.call("answers", {"surface": "test-tv"})
        check("TV answers are parsed", lambda: not bad and tans["answers"] == [{"id": "7", "answer": "Yes"}])
        (tv / "replies.txt").write_text("✔ REPLY 5 m1 | Make it bigger | still\n✔ REPLY 6 m2x | Thanks\n", encoding='utf-8')
        tans, bad = c.call("answers", {"surface": "test-tv"})
        rp = [{k: v for k, v in r.items() if k != "at"} for r in tans["answers"] if r.get("kind") == "reply"]
        check(BREAKS["tv replies parse"][1],
              lambda: not bad and {"id": "7", "answer": "Yes"} in tans["answers"] and len(tans["answers"]) == 3
              and rp == [{"kind": "reply", "note_id": "5", "text": "Make it bigger | still", "id": "m1"},
                         {"kind": "reply", "note_id": "6", "text": "Thanks", "id": "m2x"}]
              and tans["answers"][1]["at"].endswith("Z"))
        (tv / "ready.json").write_text(json.dumps(TV_READY[:1]), encoding='utf-8')
        (tv / "replies.txt").write_text("✔ REPLY 5 m3 | While collecting\n", encoding='utf-8')
        tc, bad = c.call("collect_notes", {"surface": "test-tv"})
        tc2, _ = c.call("collect_notes", {"surface": "test-tv"})
        check("TV collect hands over the replies it printed with the notes, once, and gives none the next time",
              lambda: not bad and [n["id"] for n in tc["notes"]] == ["5"]
              and [(r["note_id"], r["id"], r["text"]) for r in tc["replies"]] == [("5", "m3", "While collecting")]
              and "replies" not in tc2)
        (tv / "replies.txt").write_text("✔ REPLY 6 m4 | With no notes\n", encoding='utf-8')
        tc3, bad = c.call("collect_notes", {"surface": "test-tv"})
        check("TV collect with no ready notes still hands over a reply",
              lambda: not bad and tc3["notes"] == [] and [r["id"] for r in tc3["replies"]] == ["m4"])
        tr, bad = c.call("reply", {"surface": "test-tv", "note_id": "5", "text": "  Done, it is bigger.  "})
        calls = [json.loads(x) for x in (tv / "calls.jsonl").read_text(encoding='utf-8').splitlines()]
        check("TV reply runs tv_notes.py reply with the trimmed text and returns the message id",
              lambda: not bad and ["reply", "5", "Done, it is bigger."] in calls and tr["id"] == "m7"
              and tr["note_id"] == "5" and "Thread" in tr["shown"])
        _, bad404 = c.call("reply", {"surface": "test-tv", "note_id": "404", "text": "x"})
        check("TV reply on a note the TV does not know is a tool error (the script says no)", lambda: bad404)
        n0 = len((tv / "calls.jsonl").read_text(encoding='utf-8').splitlines())
        _, bad1 = c.call("reply", {"surface": "test-tv", "note_id": "5x", "text": "x"})
        _, bad2 = c.call("reply", {"surface": "test-tv", "note_id": "5", "text": "y" * 1001})
        _, bad3 = c.call("reply", {"surface": "test-tv", "note_id": "5", "text": "   "})
        calls2 = [json.loads(x) for x in (tv / "calls.jsonl").read_text(encoding='utf-8').splitlines()]
        check(BREAKS["tv reply guards"][1],
              lambda: bad1 and bad2 and bad3 and len(calls2) == n0)

        d, bad = c.call("mark_done", {"surface": "test-site", "note_ids": ["2"], "commit": "4be91c0",
                                      "summary": "Heading | now says who we are"})
        md = (web / "changes.md").read_text(encoding='utf-8')
        check("website mark_done sets the row DONE with the commit, by note id, and a pipe in the summary cannot break the table",
              lambda: not bad and "| 2 | Make the team heading say who we are | DONE 4be91c0 | Heading / now says who we are |" in md)
        before = (web / "changes.md").read_text(encoding='utf-8')
        _, bad = c.call("mark_done", {"surface": "test-site", "note_ids": ["3", "99"]})
        check("mark_done with an unknown id is a tool error and changes nothing",
              lambda: bad and (web / "changes.md").read_text(encoding='utf-8') == before)
        _, bad = c.call("mark_done", {"surface": "test-site", "note_ids": ["3"], "commit": "not a commit"})
        check("a commit that is not a hash is refused", lambda: bad)
        d, bad = c.call("mark_done", {"surface": "test-tv", "note_ids": ["5", "6"], "assumed": "Bigger tiles"})
        calls = [json.loads(x) for x in (tv / "calls.jsonl").read_text(encoding='utf-8').splitlines()]
        check("TV mark_done sends the ids to tv_notes.py done", lambda: not bad and ["done", "5,6"] in calls)
        _, bad = c.call("mark_done", {"surface": "test-tv", "note_ids": ["5x"]})
        check("a TV note id that is not a number is refused before any command",
              lambda: bad and not any(x[:1] == ["done"] and "5x" in x[1] for x in
                                      [json.loads(y) for y in (tv / "calls.jsonl").read_text(encoding='utf-8').splitlines()]))

        wk = web / ".kit" / "whats-new.json"
        w1n, bad = c.call("whats_new", {"surface": "test-site", "title": "New heading", "text": "It says who we are."})
        w2n, _ = c.call("whats_new", {"surface": "test-site", "title": "Roomier cards", "text": "The cards have more space."})
        ents = json.loads(wk.read_text(encoding='utf-8'))["entries"] if wk.is_file() else []
        check("whats_new writes <project>/.kit/whats-new.json: entries with id, title, text, at; ids increase; shown says how",
              lambda: not bad and [e["id"] for e in ents] == ["w1", "w2"] and ents[0]["title"] == "New heading"
              and ents[1]["text"] == "The cards have more space." and ents[0]["at"].endswith("Z")
              and w1n["id"] == "w1" and w2n["id"] == "w2" and w1n["path"] == str(wk) and "whats-new.json" in w1n["shown"])
        for i in range(3, 56):
            c.call("whats_new", {"surface": "test-site", "title": f"T{i}", "text": f"entry {i}"})
        ents = json.loads(wk.read_text(encoding='utf-8'))["entries"]
        check(BREAKS["whats_new cap"][1],
              lambda: len(ents) == 50 and ents[0]["id"] == "w6" and ents[-1]["id"] == "w55")
        wk.write_text("{not json", encoding='utf-8')
        _, bad = c.call("whats_new", {"surface": "test-site", "title": "x", "text": "y"})
        check("a damaged whats-new.json is a tool error and is not overwritten", lambda: bad and wk.read_text(encoding='utf-8') == "{not json")
        wtv, bad = c.call("whats_new", {"surface": "test-tv", "title": "x", "text": "y"})
        check("the TV whats_new still says supported: false and points to News.java",
              lambda: not bad and wtv.get("supported") is False and "News.java" in wtv["message"])
        appk = tmp / "app" / ".kit"
        (appk / "notes.json").write_text(json.dumps(saved), encoding='utf-8')
        ap, bad = c.call("collect_notes", {"surface": "test-app"})
        check("app collect gives the waiting and sent notes of <app folder>/.kit/notes.json as valid protocol notes",
              lambda: not bad and [n["id"] for n in ap["notes"]] == ["5", "6", "7"] and valid(ap["notes"], "test-app"))
        aw, bad = c.call("whats_new", {"surface": "test-app", "title": "A", "text": "B"})
        ad, bad2 = c.call("mark_done", {"surface": "test-app", "note_ids": ["2"], "commit": "4be91c0"})
        check("app whats_new writes the app's .kit/whats-new.json, and app mark_done sets the changes.md row",
              lambda: not bad and not bad2 and (appk / "whats-new.json").is_file()
              and "| 2 | Make the team heading say who we are | DONE 4be91c0 |" in (tmp / "app" / "changes.md").read_text(encoding='utf-8'))

        desktop_checks(c, check, valid, tmp)

        state = web / ".kit" / "worker-state.md"
        ok30, bad = c.call("write_state", {"surface": "test-site", "text": "\n".join(f"line {i}" for i in range(30))})
        rs, _ = c.call("read_state", {"surface": "test-site"})
        check("write_state keeps 30 lines in <project>/.kit/worker-state.md, and read_state gives them back",
              lambda: not bad and state.is_file() and rs["text"].splitlines()[-1] == "line 29")
        _, bad = c.call("write_state", {"surface": "test-site", "text": "\n".join(f"line {i}" for i in range(31))})
        check(BREAKS["state cap"][1], lambda: bad and state.read_text(encoding='utf-8').splitlines()[-1] == "line 29")

        rs0, _ = c.call("read_state", {"surface": "test-app"})
        (tmp / "app" / "intent.md").write_text("# Intent: Test app\nStatus: accepted.\n", encoding='utf-8')
        rs1, bad = c.call("read_state", {"surface": "test-app"})
        check(BREAKS["intent status"][1],
              lambda: "intent" not in rs0 and not bad and rs1.get("intent") == {"title": "Test app", "status": "accepted"})
        check("the server instructions tell the worker to read intent.md first",
              lambda: "Read intent.md first" in init["result"]["instructions"])
        check("the server instructions tell the worker to talk back with reply and read the person's replies in answers",
              lambda: "Talk back: call reply" in init["result"]["instructions"] and "give the person's replies" in init["result"]["instructions"])

        w1, bad = c.call("wake", {"surface": "test-tv", "message": "2 new notes are waiting on Test TV."})

        def stub_calls(kind):
            f = tmp / "calls.jsonl"
            rows = [json.loads(x) for x in f.read_text(encoding='utf-8').splitlines()] if f.exists() else []
            return [r for r in rows if r[:1] == [kind]]
        b = stub_calls("--bg")
        check("the first wake starts the worker once, by its name, with a brief that keeps the state file rules",
              lambda: not bad and w1.get("action") == "started" and len(b) == 1 and b[0][1:3] == ["-n", "Test TV change"]
              and "worker-state.md" in b[0][3] and "30 lines" in b[0][3] and "Handle the test notes." in b[0][3])
        w2, bad = c.call("wake", {"surface": "test-tv", "message": "1 new note is waiting on Test TV."})
        rec = tmp / "received.txt"
        if doorbell.resume_mode():  # no typing in: a busy worker is queued, and gets a resume call once its turn ends
            queued = w2.get("action") == "queued"
            (tmp / "projects" / "-x").mkdir(parents=True)
            (tmp / "projects" / "-x" / "s-idle.jsonl").write_text(json.dumps(
                {"type": "assistant", "message": {"stop_reason": "end_turn", "content": [{"type": "text", "text": "done"}]}}) + "\n")
            (tmp / "agents.json").write_text(json.dumps([{"id": "abcd1234", "sessionId": "s-idle", "name": "Test TV change", "state": "blocked"}]))
            for _ in range(100):
                if "1 new note is waiting on Test TV." in (rec.read_bytes().decode(errors="replace") if rec.exists() else ""):
                    break
                time.sleep(0.1)
            sent = lambda: queued and len(stub_calls("resume")) == 1 and not stub_calls("attach")  # noqa: E731
        else:
            sent = lambda: w2.get("action") == "sent" and bool(stub_calls("attach")) and not stub_calls("resume")  # noqa: E731
        check(BREAKS["one worker"][1],
              lambda: not bad and sent() and len(stub_calls("--bg")) == 1
              and "1 new note is waiting on Test TV." in rec.read_bytes().decode(errors="replace"))

        agent_calls = tmp / "agent-calls.jsonl"
        x1, bad = c.call("wake", {"surface": "test-codex", "message": "2 new notes are waiting on Test codex."})
        x2, bad2 = c.call("wake", {"surface": "test-codex", "message": "1 new note is waiting on Test codex."})
        for _ in range(50):  # the fake agent needs a moment to start and write its line
            if agent_calls.exists():
                break
            time.sleep(0.1)
        rows = [json.loads(x) for x in agent_calls.read_text(encoding='utf-8').splitlines()] if agent_calls.exists() else []
        check(BREAKS["agent pid check"][1],
              lambda: not bad and not bad2 and x1.get("action") == "started" and x2.get("action") == "running"
              and len(rows) == 1 and "worker-state.md" in rows[0][0] and (tmp / "codex" / ".kit" / "agent.pid").is_file()
              and len(stub_calls("--bg")) == 1)
        gm, bad = c.call("wake", {"surface": "test-gemini", "message": "1 new note is waiting."})
        check("a wake for an agent with no start command is a tool error that names docs/help-wanted-agents.md, and starts nothing",
              lambda: bad and "docs/help-wanted-agents.md" in json.dumps(gm) and len(stub_calls("--bg")) == 1
              and len(rows) == 1)
        _, bad = c.call("wake", {"surface": "test-tv", "message": "--dangerously-skip-permissions"})
        check("a wake message that starts with '-' is refused, with no start",
              lambda: bad and len(stub_calls("--bg")) == 1)
        desktop_wake_check(check, tmp, env, stub_calls)
        handoff_checks(c, check, tmp, env, stub_calls)
        second_ring_checks(check, patch)
        e, bad = c.call("collect_notes", {"surface": "No such surface"})
        check(BREAKS["surface lookup"][1],
              lambda: bad and "No such surface" in json.dumps(e) and c.rpc("ping")["result"] == {})
        r = c.rpc("no/such/method")
        check("an unknown method gives JSON-RPC error -32601", lambda: r["error"]["code"] == -32601)
        c.send("{not json")
        check("a line that is not JSON gives -32700, and the server goes on",
              lambda: c.read()["error"]["code"] == -32700 and c.rpc("ping")["result"] == {})
        _, bad = c.call("no_such_tool")
        check("an unknown tool is an error", lambda: bad)
    except Exception as e:
        checks.append((f"the session ran to the end ({type(e).__name__}: {e})", False))
    finally:
        c.close()

    def stdout_clean():
        rest = c.p.stdout.read() if c.p.stdout else ""
        lines = c.raw + [x for x in rest.splitlines(True) if x.strip()]
        return lines and all(json.loads(x).get("jsonrpc") == "2.0" for x in lines) and \
            not any(TOKEN in x for x in lines)
    check("stdout carries only JSON-RPC lines, and the token is in none of them", stdout_clean)
    if not patch:
        check("with no --config, the doorbell config gives the surfaces, and surfaces.json wins when both exist",
              lambda: default_configs(tmp, env))
    return finish(checks, tmp)


def desktop_checks(c, check, valid, tmp):
    """The desktop surface: the store folder is ~/.config/telic/desktop/surfaces/<id>/ (HOME is the temp folder), not the project."""
    store = tmp / ".config" / "telic" / "desktop" / "surfaces" / "test-desktop"
    e0, bad = c.call("collect_notes", {"surface": "test-desktop"})
    check("desktop collect with no notes.json gives an empty list, not an error",
          lambda: not bad and e0["notes"] == [] and (store / ".kit" / "pickup.json").is_file())
    saved = json.loads((MCP.parent / "protocol" / "examples" / "desktop" / "notes.json").read_text(encoding='utf-8'))
    (store / ".kit").mkdir(parents=True, exist_ok=True)
    (store / ".kit" / "notes.json").write_text(json.dumps({"surface": "desktop", "updated": "2026-12-19T15:06:00Z", "notes": saved}), encoding='utf-8')
    n1, bad = c.call("collect_notes", {"surface": "test-desktop"})
    n2, bad2 = c.call("collect_notes", {"surface": "test-desktop"})
    ids = [x["id"] for x in saved]
    ledger = (store / "changes.md").read_text(encoding='utf-8') if (store / "changes.md").is_file() else ""
    check(BREAKS["desktop store"][1],
          lambda: not bad and not bad2 and [n["id"] for n in n1["notes"]] == ids[1:] and valid(n1["notes"], "test-desktop")
          and n1["notes"][0]["parts"][0]["state"]["bundle_id"] == "com.apple.TextEdit" and n2["notes"] == []
          and all(f"| {i} |" in ledger and "WORKING" in ledger for i in ids[1:]) and not (tmp / "deskproj" / ".kit").exists())
    r, bad = c.call("reply", {"surface": "test-desktop", "note_id": ids[1], "text": "It makes the selection bold."})
    th = store / ".kit" / "threads" / f"{ids[1]}.json"
    th.write_text(json.dumps({"note": ids[1], "messages": json.loads(th.read_text(encoding='utf-8'))["messages"]
                              + [{"id": "p1", "from": "person", "text": "And when it is bold already?", "at": "2026-12-19T15:08:00Z"}]}), encoding='utf-8')
    a, bad2 = c.call("answers", {"surface": "test-desktop"})
    check("desktop reply writes the agent message in the store's .kit/threads, and answers gives the person's reply once",
          lambda: not bad and not bad2 and th.is_file() and a["answers"] == [{"kind": "reply", "note_id": ids[1], "text": "And when it is bold already?", "at": "2026-12-19T15:08:00Z", "id": "p1"}])
    q, bad = c.call("ask", {"surface": "test-desktop", "question": "Toolbar button or menu item?", "choices": ["Toolbar button", "Menu item"], "part": ids[1]})
    qf = sorted((store / "ask").glob("q-*.json"))
    check("desktop ask writes the question file in the store's ask/ folder with the part id or note id in point",
          lambda: not bad and q.get("timed_out") and len(qf) == 1 and json.loads(qf[0].read_text(encoding='utf-8'))["point"] == ids[1])
    d, bad = c.call("mark_done", {"surface": "test-desktop", "note_ids": [ids[1]], "commit": "4be91c0"})
    w, bad2 = c.call("whats_new", {"surface": "test-desktop", "title": "A", "text": "B"})
    check("desktop mark_done sets the row DONE in the store's changes.md, and whats_new writes the store's .kit/whats-new.json",
          lambda: not bad and not bad2 and f"| {ids[1]} |" in (store / "changes.md").read_text(encoding='utf-8')
          and f"DONE 4be91c0" in (store / "changes.md").read_text(encoding='utf-8') and (store / ".kit" / "whats-new.json").is_file()
          and not (tmp / "deskproj" / ".kit").exists())
    nf = store / ".kit" / "notes.json"
    before, rows = nf.read_text(encoding='utf-8'), (store / "changes.md").read_text(encoding='utf-8')

    def says(mid):
        t = json.loads(th.read_text(encoding='utf-8'))
        t["messages"].append({"id": mid, "from": "person", "text": "Not right yet.", "at": "2026-12-19T15:20:00Z"})
        th.write_text(json.dumps(t), encoding='utf-8')
        return c.call("answers", {"surface": "test-desktop"})[0]["answers"]
    nf.write_text(json.dumps({"notes": [dict(n, status="dropped") if n["id"] == ids[1] else n for n in json.loads(before)["notes"]]}), encoding='utf-8')
    g = says("p2")
    same = (store / "changes.md").read_text(encoding='utf-8') == rows
    nf.write_text(before, encoding='utf-8')
    g2 = says("p3")
    row = next(x for x in (store / "changes.md").read_text(encoding='utf-8').splitlines() if x.startswith(f"| {ids[1]} |"))
    check(BREAKS["reopened row"][1], lambda: same and len(g) == 1 and "row" not in g[0] and "| WORKING |" in row and "WORKING" in g2[0]["row"])
    c.call("mark_done", {"surface": "test-desktop", "note_ids": [ids[1]], "commit": "4be91c0"})
    _, bad = c.call("mark_done", {"surface": "test-desktop", "note_ids": [ids[1], "no-such-note"]})
    ef = store / ".kit" / "ends.json"
    ends = json.loads(ef.read_text(encoding='utf-8')) if ef.is_file() else {}
    check(BREAKS["end record"][1], lambda: bad and list(ends) == [ids[1]] and ends[ids[1]]["count"] == 2 and ends[ids[1]]["at"].endswith("Z"))


def desktop_wake_check(check, tmp, env, stub_calls):
    """server.py --wake: the one-shot the overlay runs. The line holds the surface name and a count, never note text."""
    before = len(stub_calls("--bg"))
    r0 = subprocess.run([sys.executable, str(MCP / "server.py"), "--config", str(tmp / "surfaces.json"), "--wake", "test-desktop", "--if-running"],
                        env=env, capture_output=True, text=True, encoding="utf-8", timeout=60)
    check("server.py --wake --if-running starts no worker when none runs",
          lambda: r0.returncode == 0 and '"not-running"' in r0.stdout and len(stub_calls("--bg")) == before)
    from adapters.desktop import Desktop
    real = os.environ.get("TELIC_DESKTOP_DIR"); os.environ["TELIC_DESKTOP_DIR"] = str(tmp / "stop-desk")  # never the person's own folder
    ad = Desktop({"id": "stop", "name": "Stop", "adapter": "desktop", "project": str(tmp), "worker": "w", "state": str(tmp / "stop")})
    ad.threads.mkdir(parents=True, exist_ok=True)
    (ad.threads / "n1.json").write_text('{"messages": [{"id": "p1", "from": "person", "text": "Stop"}]}', encoding="utf-8")
    heard = []
    for st in ("sent", "dropped"):
        (ad.kit / "notes.json").write_text(json.dumps({"notes": [{"id": "n1", "status": st}]}), encoding="utf-8"); heard += [ad.replies_waiting(), ad.replies_waiting(stops=True)]
    os.environ.pop("TELIC_DESKTOP_DIR") if real is None else os.environ.__setitem__("TELIC_DESKTOP_DIR", real)
    check("the stop message of a deleted note counts as a waiting reply only for a worker that runs", lambda: heard == [True, True, False, True])
    r = subprocess.run([sys.executable, str(MCP / "server.py"), "--config", str(tmp / "surfaces.json"), "--wake", "test-desktop", "--count", "2"],
                       env=env, capture_output=True, text=True, encoding="utf-8", timeout=60)
    b = stub_calls("--bg")
    out = json.loads(r.stdout) if r.stdout.strip().startswith("{") else {}
    r2 = subprocess.run([sys.executable, str(MCP / "server.py"), "--config", str(tmp / "surfaces.json"), "--wake", "no-such-surface"],
                        env=env, capture_output=True, text=True, encoding="utf-8", timeout=60)
    check("server.py --wake starts the surface's worker once with a line that holds the surface name and a count only; an unknown surface exits 1 with a plain error",
          lambda: r.returncode == 0 and out.get("action") == "started" and len(b) == before + 1 and b[-1][1:3] == ["-n", "Test desktop change"]
          and b[-1][3].startswith("2 new notes are waiting on Test desktop.") and "Toolbar" not in b[-1][3]
          and r2.returncode == 1 and "No surface named" in r2.stdout)


def second_ring_checks(check, patch=None):
    """server.py --wake where the program cannot type into a worker (Windows; TELIC_WAKE_MODE=resume elsewhere)."""
    tmp = pathlib.Path(tempfile.mkdtemp(prefix="afl-mcp-ring-"))
    _, tv, env = setup(tmp)
    env.update(TELIC_WAKE_MODE="resume")
    (tmp / "projects" / "-x").mkdir(parents=True)
    code = f"import sys; sys.path.insert(0, {str(MCP)!r}); import server; {patch or 'pass'}; server.main(sys.argv[1:])"
    cmd = [sys.executable, "-c", code, "--config", str(tmp / "surfaces.json"), "--wake", "test-tv"]
    agents, calls = tmp / "agents.json", tmp / "calls.jsonl"

    def worker(state, status, pid=99999999):  # no such process
        agents.write_text(json.dumps([{"id": "abcd1234", "sessionId": "s-idle", "name": "Test TV change", "state": state, "status": status, "pid": pid}]))

    def begin(state, status, kit=None):
        worker(state, status)
        calls.unlink(missing_ok=True)
        (tv / ".kit").mkdir(exist_ok=True)
        (tv / ".kit" / "worker-kit.json").write_text(json.dumps({"id": "abcd1234", "version": kit or doorbell.version()}))

    def ring(*args, **more):
        return subprocess.Popen(cmd + list(args), env=dict(env, **more), stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, encoding="utf-8")

    def end(p, seconds=40):
        try:
            out, _ = p.communicate(timeout=seconds)
        except subprocess.TimeoutExpired:
            p.kill()
            return None, {}
        return p.returncode, json.loads(out) if out.strip().startswith("{") else {}

    def seen(kind):
        rows = [json.loads(x) for x in calls.read_text(encoding="utf-8").splitlines()] if calls.exists() else []
        return [r for r in rows if r[:1] == [kind] and (kind != "stop" or r[1] == "abcd1234")]

    def ids():
        return [x["id"] for x in json.loads(agents.read_text())]

    begin("done", "idle")
    rc, out = end(ring(TELIC_RESUME_GIVE_UP="2"))
    r, st, bg, who = seen("resume"), seen("stop"), seen("--bg"), ids()
    check(BREAKS["ended worker"][1], lambda: rc == 0 and out.get("action") == "sent" and not out.get("waited")
          and [x[1] for x in r] == ["s-idle"] and "1 new note is waiting on Test TV." in r[0][2] and len(st) == 1 and not bg)
    check(BREAKS["stop before resume"][1], lambda: who == ["abcd1234"])

    begin("working", "idle")
    rc7, out7 = end(ring(TELIC_RESUME_GIVE_UP="1"))
    r7, st7 = seen("resume"), seen("stop")
    check(BREAKS["just started"][1], lambda: rc7 == 1 and "did not hear it" in out7.get("error", "") and not r7 and not st7)
    (tmp / "projects" / "-x" / "s-idle.jsonl").write_text(json.dumps(
        {"type": "assistant", "message": {"stop_reason": "end_turn", "content": [{"type": "text", "text": "done"}]}}) + "\n")
    begin("working", "idle")
    rc8, out8 = end(ring(TELIC_RESUME_GIVE_UP="1"))
    r8, bg8, who8 = seen("resume"), seen("--bg"), ids()
    check(BREAKS["idle worker"][1], lambda: rc8 == 0 and out8.get("action") == "sent" and len(r8) == 1 and not bg8 and who8 == ["abcd1234"])

    begin("done", "idle")
    slow = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(6)"])  # a program that is slow to close
    threading.Thread(target=slow.wait, daemon=True).start()  # reap it at once: a dead child that nobody reaped still looks open on a Mac
    worker("done", "idle", slow.pid)
    rc6, _ = end(ring())
    closed = slow.poll() is not None
    check(BREAKS["program closed"][1], lambda: rc6 == 0 and closed)

    begin("working", "busy")
    p = ring()
    time.sleep(3)
    early = p.poll() is None and not seen("resume") and not seen("stop")
    worker("done", "idle")
    rc2, out2 = end(p)
    r2, bg2 = seen("resume"), seen("--bg")
    check(BREAKS["one-shot wait"][1], lambda: early and rc2 == 0 and out2.get("action") == "sent" and out2.get("waited") is True
          and len(r2) == 1 and not bg2)

    begin("working", "busy")
    rc3, out3 = end(ring(TELIC_RESUME_GIVE_UP="1"))
    r3, st3 = seen("resume"), seen("stop")
    check(BREAKS["give up"][1], lambda: rc3 == 1 and "did not hear it" in out3.get("error", "") and not r3 and not st3)

    begin("done", "idle")
    both = [ring(), ring()]
    for _ in range(150):  # each line starts a turn; end the turn, so the other ring can go
        if all(x.poll() is not None for x in both):
            break
        rows = json.loads(agents.read_text() or "[]")  # without the lock the list can be empty here
        if rows and rows[0].get("state") == "working":
            worker("done", "idle")
        time.sleep(0.2)
    res = [end(x, 45) for x in both]
    r4, bg4, who4 = seen("resume"), seen("--bg"), ids()
    order = [x[0] for x in map(json.loads, calls.read_text(encoding="utf-8").splitlines()) if x[0] in ("stop", "resume")]  # one ring at a time
    check(BREAKS["wake lock"][1], lambda: [x[0] for x in res] == [0, 0] and len(r4) == 2 and not bg4 and who4 == ["abcd1234"]
          and order == ["stop", "resume"] * 2)

    begin("done", "idle", kit="0.0.1")
    rc5, out5 = end(ring())
    st5, bg5, r5 = seen("stop"), seen("--bg"), seen("resume")
    check("resume mode: an ended worker from an older kit is stopped, and one fresh worker starts",
          lambda: rc5 == 0 and out5.get("action") == "replaced" and len(st5) == 1 and len(bg5) == 1 and not r5)

    begin("done", "idle")
    one, two = ring(DOORBELL_STUB_SLOW="2"), ring(DOORBELL_STUB_SLOW="2")
    res = [end(one), end(two)]
    r9, killed, bg9 = seen("resume"), seen("killed"), seen("--bg")
    check(BREAKS["turn started"][1], lambda: [x[0] for x in res] == [0, 0] and len(r9) == 2 and not killed and not bg9)

    begin("working", "busy")
    p = ring("--if-running")
    time.sleep(3)
    agents.write_text("[]")
    rc10, out10 = end(p)
    bg10 = seen("--bg")
    check(BREAKS["no late start"][1], lambda: rc10 == 0 and out10.get("action") == "not-running" and not bg10)

    begin("working", "busy")
    c = Client(cmd[:-2], env)
    q, bad = c.call("wake", {"surface": "test-tv", "message": "1 new note is waiting."})
    c.close()
    ended = c.p.poll() is not None
    worker("done", "idle")
    for _ in range(100):
        if seen("resume"):
            break
        time.sleep(0.2)
    r11 = seen("resume")
    check(BREAKS["own process"][1], lambda: not bad and q["action"] == "queued" and ended and len(r11) == 1)

    # a note that the dispatcher handed to app1, with a new reply on it
    store, app1 = tmp / ".config" / "telic" / "desktop" / "surfaces" / "test-desktop", tmp / "deskproj" / "app1"
    for d in (store / ".kit" / "threads", store / "forwards" / "app1", app1, tmp / "deskproj" / ".kit"):
        d.mkdir(parents=True, exist_ok=True)
    for f, wid in ((store / "forwards" / "app1", "abcd1234"), (tmp / "deskproj" / ".kit", "dddd1234")):
        (f / "worker-kit.json").write_text(json.dumps({"id": wid, "version": doorbell.version()}))
    (store / ".kit" / "forwards.json").write_text(json.dumps({"n1": {"project": str(app1.resolve()), "worker": "app1 change (Telic)"}}))
    (tmp / "projects" / "-x" / "s-ask.jsonl").write_text(json.dumps(
        {"type": "assistant", "message": {"stop_reason": "tool_use", "content": [{"type": "tool_use", "name": "Bash"}]}}) + "\n")
    owner = {"id": "abcd1234", "name": "app1 change (Telic)", "sessionId": "s-idle"}

    def stage(notes, *rows, said=[{"id": "p1", "from": "person", "text": "Blue."}]):
        calls.unlink(missing_ok=True)
        (store / ".kit" / "threads" / ".seen").unlink(missing_ok=True)
        (store / ".kit" / "threads" / "n1.json").write_text(json.dumps({"note": "n1", "messages": said}))
        (store / ".kit" / "notes.json").write_text(json.dumps({"notes": [{"id": i, "status": "sent"} for i in notes]}))
        (store / ".kit" / "collected.json").write_text(json.dumps({"ids": ["n1"]}))
        agents.write_text(json.dumps(rows))

    def reply_on(notes, *rows, **more):
        stage(notes, *rows, **more)
        return subprocess.Popen(cmd[:-1] + ["test-desktop"], env=env, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, encoding="utf-8")

    p = reply_on(["n1", "n2"], dict(owner, state="working", status="busy"), {"id": "dddd1234", "name": "Test desktop change", "state": "done", "status": "idle"})
    time.sleep(3)
    rows = json.loads(agents.read_text())
    rows[0].update(state="done", status="idle")
    agents.write_text(json.dumps(rows))
    rc12, out12 = end(p)
    r12 = seen("resume")
    check(BREAKS["wait after error"][1], lambda: rc12 == 1 and "did not reach it" in out12.get("error", "") and len(r12) == 1 and "n1" in r12[0][2])

    held = end(reply_on(["n1"], dict(owner, sessionId="s-ask", state="blocked")))
    lost = end(reply_on(["n1"], {**owner, "sessionId": None, "state": "done", "status": "idle"}))
    check(BREAKS["owner did not hear"][1], lambda: held[0] == 1 and "n1 did not reach app1 change (Telic): it waits on a question" in held[1].get("error", "")
          and lost[0] == 1 and "n1 did not reach" in lost[1].get("error", ""))

    def ends():
        rows = json.loads(agents.read_text())
        rows[0].update(state="done", status="idle")
        agents.write_text(json.dumps(rows))

    # the MCP server queues a reply for a busy owner and ends; the process on its own gives up after 2 seconds
    stage(["n1"], dict(owner, state="working", status="busy"))
    (store / "changes.md").write_text("## Rows\n\n| ID | Request | Status | Where |\n|---|---|---|---|\n| n1 | Blue | WORKING | |\n", encoding="utf-8")
    c = Client(cmd[:-2], dict(env, TELIC_RESUME_GIVE_UP="2"))
    a, bad = c.call("answers", {"surface": "test-desktop"})
    c.close()

    def told():
        return [m["text"] for m in json.loads((store / ".kit" / "threads" / "n1.json").read_text(encoding="utf-8"))["messages"] if m["from"] == "agent"]
    for _ in range(75):
        if told():
            break
        time.sleep(0.2)
    said, ledger = told(), (store / "changes.md").read_text(encoding="utf-8")
    log = store / "forwards" / "app1" / "ring.log"
    check(BREAKS["own process tells"][1], lambda: not bad and "not_delivered" not in a and len(said) == 1 and "did not reach app1 change (Telic)" in said[0]
          and "| FAILED |" in ledger and log.is_file())

    # two owners, and the first one hangs
    app2 = tmp / "deskproj" / "app2"
    app2.mkdir(exist_ok=True)
    (store / ".kit" / "forwards.json").write_text(json.dumps({"n1": {"project": str(app1.resolve()), "worker": "app1 change (Telic)"},
                                                              "n3": {"project": str(app2.resolve()), "worker": "app2 change (Telic)"}}))
    (store / ".kit" / "threads" / "n3.json").write_text(json.dumps({"note": "n3", "messages": [{"id": "p1", "from": "person", "text": "Green."}]}))
    hang = ("d = server.doorbell; ow = d.wake_worker\n"
            "def w(c, s, *a):\n    if s['worker'].startswith('app1'): raise d.subprocess.TimeoutExpired('claude', 120)\n    return ow(c, s, *a)\n"
            "d.wake_worker = w\n")
    stage(["n1", "n3"])
    (store / ".kit" / "collected.json").write_text(json.dumps({"ids": ["n1", "n3"]}))
    two = cmd[:-1] + ["test-desktop"]
    two[2] = code.replace("server.main(", "exec(" + repr(hang) + "); server.main(")
    rc14, out14 = end(subprocess.Popen(two, env=env, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, encoding="utf-8"))
    bg14 = seen("--bg")
    check(BREAKS["hung owner"][1], lambda: rc14 == 1 and "n1 did not reach" in out14.get("error", "") and [x[2] for x in bg14] == ["app2 change (Telic)"])
    (store / ".kit" / "forwards.json").write_text(json.dumps({"n1": {"project": str(app1.resolve()), "worker": "app1 change (Telic)"}}))
    (store / ".kit" / "threads" / "n3.json").unlink()

    pick = store.parent.parent / "settings.json"
    pick.write_text(json.dumps({"agent": "gemini", "agent_folder": str(app1)}))
    p = reply_on(["n1"], dict(owner, state="working", status="busy"))
    time.sleep(3)
    ends()
    rc13, out13 = end(p)
    r13 = seen("resume")
    check(BREAKS["other AI way out"][1], lambda: rc13 == 0 and out13.get("action") == "other-ai" and len(r13) == 1 and "n1" in r13[0][2])

    pick.unlink()
    desk = {"id": "dddd1234", "name": "Test desktop change", "sessionId": "s-idle", "state": "working", "status": "busy"}
    p = reply_on(["n1", "n2"], desk, said=[])
    time.sleep(3)
    pick.write_text(json.dumps({"agent": "gemini", "agent_folder": str(app1)}))  # the person picks another AI while the line waits
    ends()
    end(p)
    lines = [r[2] for r in seen("resume")]
    c = Client(cmd[:-2], env)
    got, bad = c.call("collect_notes", {"surface": "test-desktop"})
    c.close()
    calls.unlink(missing_ok=True)
    late = end(subprocess.Popen(cmd[:-1] + ["test-desktop"], env=env, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, encoding="utf-8"))
    rung = seen("resume") + seen("--bg") + seen("stop")
    check(BREAKS["other AI, late line"][1], lambda: len(lines) >= 1 and not any("n2" in x for x in lines) and not bad and got["notes"] == []
          and "n2" not in (store / ".kit" / "collected.json").read_text() and late[0] == 1 and "not linked" in late[1].get("error", "") and not rung)
    shutil.rmtree(tmp, ignore_errors=True)


def handoff_checks(c, check, tmp, env, stub_calls):
    """The dispatcher: read_note, forward to a project worker, replies to the owner, and a learned route."""
    store = tmp / ".config" / "telic" / "desktop" / "surfaces" / "test-desktop"
    app1, other = tmp / "deskproj" / "app1", tmp / "elsewhere"
    app1.mkdir(parents=True, exist_ok=True)
    other.mkdir(parents=True, exist_ok=True)
    ids = [n["id"] for n in json.loads((store / ".kit" / "notes.json").read_text(encoding='utf-8'))["notes"]]
    r, bad = c.call("read_note", {"surface": "test-desktop", "note_id": ids[1]})
    r2, bad2 = c.call("read_note", {"surface": "test-desktop", "note_id": "no-such-note"})
    check("read_note gives the note, its thread, and its ledger status; an unknown id is a tool error",
          lambda: not bad and r["note"]["id"] == ids[1] and r["thread"] and r["ledger"].startswith("DONE") and bad2)
    before = len(stub_calls("--bg"))
    o1, bad1 = c.call("forward", {"surface": "test-desktop", "note_ids": [ids[1]], "project": str(other)})
    o2, bad2 = c.call("forward", {"surface": "test-desktop", "note_ids": [ids[1]], "project": str(tmp / "deskproj")})
    check(BREAKS["hand-off folder"][1], lambda: bad1 and bad2 and len(stub_calls("--bg")) == before)
    f, bad = c.call("forward", {"surface": "test-desktop", "note_ids": [ids[1]], "project": str(app1)})
    b = stub_calls("--bg")
    fw = json.loads((store / ".kit" / "forwards.json").read_text(encoding='utf-8')) if (store / ".kit" / "forwards.json").is_file() else {}
    check("forward starts the project's worker by its own name with a line of note ids only, records the owner, and writes nothing in the project's folder",
          lambda: not bad and f["action"] == "started" and len(b) == before + 1 and b[-1][1:3] == ["-n", "app1 change (Telic)"]
          and ids[1] in b[-1][3] and "bold" not in b[-1][3].lower() and fw[ids[1]]["project"] == str(app1.resolve())
          and not (app1 / ".kit").exists())
    th = store / ".kit" / "threads" / f"{ids[1]}.json"
    t = json.loads(th.read_text(encoding='utf-8'))
    t["messages"].append({"id": "p9", "from": "person", "text": "Make it blue.", "at": "2026-12-20T10:00:00Z"})
    th.write_text(json.dumps(t), encoding='utf-8')
    if doorbell.resume_mode():  # a busy worker would only be queued: end its turn first
        (tmp / "agents.json").write_text(json.dumps([{"id": "abcd1234", "sessionId": "s-idle", "name": "app1 change (Telic)", "state": "blocked"}]), encoding='utf-8')
        (store / "forwards" / "app1" / "worker-kit.json").write_text(json.dumps({"id": "abcd1234", "version": doorbell.version()}), encoding='utf-8')
    n_calls = len((tmp / "calls.jsonl").read_text(encoding='utf-8').splitlines())
    a, bad = c.call("answers", {"surface": "test-desktop"})
    rung = (tmp / "calls.jsonl").read_text(encoding='utf-8').splitlines()[n_calls:]
    check(BREAKS["owner replies"][1],
          lambda: not bad and not any(x.get("id") == "p9" for x in a.get("answers", [])) and any(x.startswith(("[\"attach\"", "[\"--bg\"", "[\"resume\"")) for x in rung))
    nf = store / ".kit" / "notes.json"
    keep = nf.read_text(encoding='utf-8')
    nf.write_text(json.dumps({"notes": [dict(n, status="dropped") if n["id"] == ids[1] else n for n in json.loads(keep)["notes"]]}), encoding='utf-8')
    t["messages"].append({"id": "p10", "from": "person", "text": "The person deleted this request.", "at": "2026-12-20T10:01:00Z"})
    th.write_text(json.dumps(t), encoding='utf-8')
    agents = (tmp / "agents.json").read_text(encoding='utf-8')
    (tmp / "agents.json").write_text("[]", encoding='utf-8')      # the owner does not run now
    n_calls = len((tmp / "calls.jsonl").read_text(encoding='utf-8').splitlines())
    a, bad = c.call("answers", {"surface": "test-desktop"})
    rung = (tmp / "calls.jsonl").read_text(encoding='utf-8').splitlines()[n_calls:]
    (tmp / "agents.json").write_text(agents, encoding='utf-8')
    nf.write_text(keep, encoding='utf-8')
    check(BREAKS["deleted owner"][1], lambda: not bad and not any(x.startswith(("[\"attach\"", "[\"--bg\"", "[\"stop\"")) for x in rung))
    q, _ = c.call("ask", {"surface": "test-desktop", "question": "Send TextEdit notes to app1 from now on?", "choices": ["Yes, always", "No"], "part": ids[1]})
    args = {"surface": "test-desktop", "ask_id": q["id"], "project": str(app1), "bundle_id": "com.apple.TextEdit"}
    n1, bad1 = c.call("route", args)
    qf = store / "ask" / f"{q['id']}.json"
    qd = json.loads(qf.read_text(encoding='utf-8'))
    qd["answer"] = "Yes, always"
    qf.write_text(json.dumps(qd), encoding='utf-8')
    n2, bad2 = c.call("route", dict(args, bundle_id="com.apple.finder"))
    check(BREAKS["route yes"][1], lambda: bad1 and bad2 and not (store / ".kit" / "forward-routes.json").exists())
    n3, bad3 = c.call("route", args)
    new = dict(json.loads((MCP.parent / "protocol" / "examples" / "desktop" / "notes.json").read_text(encoding='utf-8'))[1],
               id="b1c2d3e4-0009-4a5b-8c6d-7e8f90a1b2c3")
    nf = store / ".kit" / "notes.json"
    env_notes = json.loads(nf.read_text(encoding='utf-8'))
    env_notes["notes"].append(new)
    nf.write_text(json.dumps(env_notes), encoding='utf-8')
    if doorbell.resume_mode():  # the owner is busy with the reply above: end its turn, or the wake waits for it
        (tmp / "agents.json").write_text(json.dumps([{"id": "abcd1234", "sessionId": "s-idle", "name": "app1 change (Telic)", "state": "blocked"}]), encoding='utf-8')
    bg = len(stub_calls("--bg"))
    w = subprocess.run([sys.executable, str(MCP / "server.py"), "--config", str(tmp / "surfaces.json"), "--wake", "test-desktop"],
                       env=env, capture_output=True, text=True, encoding="utf-8", timeout=60)
    col, bad4 = c.call("collect_notes", {"surface": "test-desktop"})
    fw = json.loads((store / ".kit" / "forwards.json").read_text(encoding='utf-8'))
    check("after the person's yes, route learns the line; a new TextEdit note then goes to app1 at the wake, the dispatcher is not rung, and its collect does not get the note",
          lambda: not bad3 and n3["learned"]["bundle_id"] == "com.apple.TextEdit" and '"handed-off"' in w.stdout
          and not any(x[1:3] == ["-n", "Test desktop change"] for x in stub_calls("--bg")[bg:])
          and not bad4 and new["id"] not in [x["id"] for x in col["notes"]] and fw[new["id"]]["worker"] == "app1 change (Telic)"
          and f"| {new['id']} |" in (store / "changes.md").read_text(encoding='utf-8'))


def default_configs(tmp, env):
    door = tmp / ".config" / "artifact-app-kit" / "doorbell.json"
    door.parent.mkdir(parents=True)
    door.write_text(json.dumps({"surfaces": [{"name": "Door TV", "worker": "Door TV change", "project": str(tmp / "tv"),
                                              "token": TOKEN, "allow": ["127.0.0.1"]}]}), encoding='utf-8')

    def ids():
        c = Client([sys.executable, str(MCP / "server.py")], env)
        try:
            r, bad = c.call("list_surfaces")
            return [] if bad else [x["id"] for x in r["surfaces"]]
        finally:
            c.close()
    first = ids()
    own = tmp / ".config" / "telic" / "surfaces.json"
    own.parent.mkdir(parents=True, exist_ok=True)  # the desktop checks made .config/telic already
    own.write_text(json.dumps({"surfaces": [{"name": "Own site", "worker": "Own site change", "project": str(tmp / "site")}]}), encoding='utf-8')
    return first == ["door-tv"] and ids() == ["own-site"]


def finish(checks, tmp):
    for what, ok in checks:
        print(("✔ PASS  " if ok else "✖ FAIL  ") + what)
    shutil.rmtree(tmp, ignore_errors=True)
    return dict(checks)


def main():
    if "--break" in sys.argv[1:]:
        good = True
        for guard, (patch, check) in BREAKS.items():
            print(f"-- guard taken out: {guard}")
            r = run(patch)
            failed = r.get(check) is False
            print(("✔ PASS  " if failed else "✖ FAIL  ") + f"without the {guard} guard, '{check}' fails")
            good &= failed
        sys.exit(0 if good else 1)
    r = run()
    print(f"{sum(r.values())}/{len(r)} checks pass")
    sys.exit(0 if all(r.values()) else 1)


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):  # Windows consoles default to cp1252, which cannot print the check marks
        stream.reconfigure(encoding="utf-8")
    main()
