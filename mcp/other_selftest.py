#!/usr/bin/env python3
"""Checks for mcp/other_ai.py: a note from Telic Desktop that another AI than Claude does. No real AI starts: a small script is the AI, and another one is Claude.
  other_selftest.py           run the checks
  other_selftest.py --break   take out one guard at a time and show that its check then fails
"""
import inspect
import json
import os
import pathlib
import shutil
import subprocess
import sys
import tempfile
import threading
import time
from concurrent.futures import ThreadPoolExecutor

from adapters import patient, remove

KIT = pathlib.Path(__file__).resolve().parent.parent
read = lambda f: patient(lambda: f.read_text(encoding="utf-8"))  # Windows can refuse a read while the kit replaces the file
# The fake AI does what the note says: "write X", "ask", "words", "fail", "stop" or "slow".
# It deletes .git before it writes a new one: git hides that file on Windows, and Windows does not open a hidden file to write it over.
AI = r'''
import json, os, pathlib, re, sys, time
b = sys.argv[1]; home = pathlib.Path.cwd(); files = home / "files"; note = b.split("wrote this note:\n\n")[1].split("\n")[0]
open(os.environ["AI_LOG"], "a").write(json.dumps({"cwd": str(home), "note": note, "brief": b, "text": (files / "a.txt").read_text(), "pic": (home / "picture-1.png").exists()}) + "\n")
said = lambda s, t: (home / "answer.json").write_text(json.dumps({"status": s, "text": t}))
if note == "slow": time.sleep(3); open(os.environ["AI_LOG"] + ".end", "a").write("x")
if "The person: use navy" in b: (files / "a.txt").write_text("navy\n"); said("READY", "Navy now.")
elif note.startswith("write") or note == "slow": (files / "a.txt").write_text(note + "\n"); said("READY", "I changed the text.")
elif note == "touch git": (files / ".git").unlink(); (files / ".git").write_text("changed\n"); said("READY", "Done.")
elif note == "read-only": (files / "a.txt").write_text("x"); (files / ".git").unlink(); os.chmod(files / "a.txt", 0o444)
elif note == "folder link":
    out = os.environ["AI_LOG"] + ".out"
    if os.name == "nt": import _winapi; _winapi.CreateJunction(out, str(files / "linked"))
    else: os.symlink(out, files / "linked")
    said("READY", "Done.")
elif note == "stay":  # a folder that cannot go away: on Windows a program still uses it
    if os.name == "nt": import subprocess; subprocess.Popen([sys.executable, "-c", "import time; time.sleep(20)"], stdin=-3, stdout=-3, stderr=-3)
    else: (home / "stay").mkdir(); (home / "stay" / "x").write_text("x"); os.chmod(home / "stay", 0o500)
    said("READY", "Done.")
elif note == "ask": said("ASK", "Which blue?")
elif note == "words": said("READY", "It is bold already.")
elif note == "fail": said("FAILED", "This is not in the project.")
else: print("Please sign in")
'''


class Bench:
    def __init__(self, kit, claude=False):
        self.t = pathlib.Path(tempfile.mkdtemp(prefix="telic-other-")).resolve()
        self.kit, self.claude = kit, claude
        self.store, self.p = self.t / "desktop" / "surfaces" / "desktop", self.t / "project"
        for d in (self.store / ".kit", self.store / "shots", self.p, self.t / "links", self.t / "many", self.t / "bin", self.t / "home"):
            d.mkdir(parents=True)
        self.sh("git", "init", "-q", "-b", "main", ".")
        (self.p / "a.txt").write_text("first\n")
        (self.p / ".gitignore").write_text("secret.txt\n")
        self.sh("git", "add", "-A")
        self.sh("git", "-c", "user.name=t", "-c", "user.email=t@t", "commit", "-qm", "one")
        (self.p / "secret.txt").write_text("private\n")
        (self.store / "shots" / "n.png").write_text("png")
        (self.t / "ai.py").write_text(AI)
        self.start = [sys.executable, str(self.t / "ai.py"), "{brief}"]
        self.link(self.start)
        self.pick()
        (self.t / "surfaces.json").write_text(json.dumps({"surfaces": [{"id": "desktop", "name": "Desktop", "adapter": "desktop", "worker": "Desktop change", "project": str(self.t / "many")}]}))
        self.notes = []
        env = {k: v for k, v in os.environ.items() if k in ("PATH", "TMPDIR", "SYSTEMROOT", "TEMP")}
        # Windows takes the home folder from USERPROFILE, not from HOME: with none of them, no ring can start. PYTHONUTF8: as the app starts it
        self.env = {**env, "HOME": str(self.t / "home"), "USERPROFILE": str(self.t / "home"), "PYTHONUTF8": "1", "TELIC_DESKTOP_DIR": str(self.t / "desktop"), "TELIC_AGENTS_DIR": str(self.t / "links"), "TELIC_AI_WORK": str(self.t / "work"), "AI_LOG": str(self.t / "ai.log")}

    def sh(self, *a):
        return subprocess.run(a, cwd=self.p, capture_output=True, text=True, check=True).stdout.strip()

    def link(self, start, checked=None):
        (self.t / "links" / "agents.json").write_text(json.dumps({"gemini": {"name": "Gemini", "start": start}}))
        (self.t / "links" / "agent-checks.json").write_text(json.dumps({"gemini": {"at": 1, "cmd": json.dumps(checked or start, separators=(",", ":"))}}))

    def pick(self, agent="gemini", folder=None):
        (self.t / "desktop" / "settings.json").write_text(json.dumps({"agent": agent, "agent_folder": str(folder or self.p)}))

    def note(self, nid, text, **kw):
        part = {"id": "p", "name": "Title", "kind": "text", "surface": "desktop", "location": "App: Win", "box": {"x": 0, "y": 0, "w": 1, "h": 1, "unit": "surface-px", "viewport": {"w": 9, "h": 9}}, "selector": "ax:x|AXWindow[0]", "state": {"app": "Notes", "window": "Win", "picture": "shots/n.png"}}
        self.notes = [n for n in self.notes if n["id"] != nid] + [{"id": nid, "text": text, "parts": [part], "created": "2026-12-24T10:00:00Z", "status": "sent", **kw}]
        (self.store / ".kit" / "notes.json").write_text(json.dumps({"surface": "desktop", "notes": self.notes}))

    def code(self):
        return f"import sys, json; sys.path[:0] = [{str(self.kit / 'mcp')!r}, {str(self.kit / 'scripts')!r}]; import doorbell, server; server.sys.argv = ['server.py'] + sys.argv[1:]; server.main()"

    def ring(self, *more):
        r = subprocess.run([sys.executable, "-c", self.code(), "--config", str(self.t / "surfaces.json"), "--wake", "desktop", *more], capture_output=True, text=True, encoding="utf-8", env=self.env)
        return r.stdout.strip() + r.stderr.strip()[-600:]

    def begin(self):
        """Ring, and wait until the AI works on the note "slow". Another note can go first, and a slow computer needs more than a fixed time."""
        slow = lambda: sum(1 for x in self.runs() if x["note"] == "slow")
        n, end = slow(), time.time() + 15
        self.ring()
        while slow() == n and time.time() < end:
            time.sleep(0.1)

    def idle(self, secs=25):
        end = time.time() + secs
        while time.time() < end:
            time.sleep(0.2)
            if not any(j.get("todo") for j in self.jobs().values()):
                time.sleep(0.4)
                return True
        return False

    def jobs(self):
        f = self.store / ".kit" / "other.json"
        return json.loads(read(f)) if f.is_file() else {}

    def row(self, nid):
        f = self.store / "changes.md"
        return next((l.split("|")[3].strip() for l in read(f).split("\n") if l.startswith(f"| {nid} |")), "") if f.is_file() else ""

    def said(self, nid):
        f = self.store / ".kit" / "threads" / f"{nid}.json"
        return [m["text"] for m in json.loads(read(f))["messages"] if m["from"] == "agent"] if f.is_file() else []

    def reply(self, nid, text):
        f = self.store / ".kit" / "threads" / f"{nid}.json"
        d = json.loads(read(f)) if f.is_file() else {"note": nid, "messages": []}
        d["messages"].append({"id": f"p{time.time_ns()}", "from": "person", "text": text, "at": "2026-12-24T10:05:00Z"})
        f.parent.mkdir(exist_ok=True)
        f.write_text(json.dumps(d))

    def ask(self):
        return [(p, json.loads(read(p))) for p in sorted((self.store / "ask").glob("*.json"))] if (self.store / "ask").is_dir() else []

    def answer(self, text):
        for p, q in [x for x in self.ask() if x[1].get("answer") is None][-1:]:  # with a guard out, there can be no card
            p.write_text(json.dumps({**q, "answer": text, "answeredAt": "2026-12-24T10:06:00Z"}))

    def runs(self):
        f = self.t / "ai.log"
        return [json.loads(l) for l in f.read_text().splitlines()] if f.is_file() else []

    def text(self):
        return (self.p / "a.txt").read_text().strip()


NO_CLAUDE = ("scripts/doorbell.py", "def find_claude(", "def find_claude(*a, **k):\n    return None\n\n\ndef find_claude_real(")
# No such file. With .py, Python starts it on Windows and ends with an error, as zsh does on a Mac. Without .py, no process starts at all.
CLAUDE = ("scripts/doorbell.py", "def find_claude(", "def find_claude(*a, **k):\n    return '/fake/claude.py'\n\n\ndef find_claude_real(")
SEND = ("mcp/server.py", "def send_on(s, t, ids, why, start=True):", "def send_on(s, t, ids, why, start=True):\n    open(os.environ['AI_LOG'] + '.claude', 'a').write(json.dumps([t['project'], ids, why]) + '\\n')\n    return {'action': 'sent'}\n\n\ndef send_on_real(s, t, ids, why, start=True):")


def copy_kit(*patches):
    d = pathlib.Path(tempfile.mkdtemp(prefix="telic-kit-"))
    for f in ("mcp", "scripts", "protocol", ".claude-plugin"):
        shutil.copytree(KIT / f, d / f, ignore=shutil.ignore_patterns("__pycache__"))
    for f, a, b in patches:
        t = (d / f).read_text(encoding="utf-8")
        if t.count(a) != 1:
            raise SystemExit(f"✖ FAIL break not found once: {a}")
        (d / f).write_text(t.replace(a, b), encoding="utf-8")
    return d


def one_note(ok, k, kc, kh):
    b = Bench(k)
    b.note("n1", "write two")
    r = b.ring()
    b.idle()
    run = (b.runs() or [{}])[0]
    ok("the chosen AI gets the note in a copy of the last commit, with its picture, and no file that git ignores", '"other-ai"' in r and len(b.runs()) == 1 and run.get("text") == "first\n" and run["pic"] and str(b.t / "work") in run["cwd"] and b.text() == "first")
    q = b.ask()
    ok("with no Claude on the computer, a card asks the person, and nothing goes in before the yes", len(q) == 1 and q[0][1]["point"] == "n1" and "a.txt" in q[0][1]["text"] and b.row("n1") == "NEEDS YOU" and b.text() == "first")
    b.answer("Put it in")
    b.ring()
    b.idle()
    ok("after the yes the change is in the project, and the row says DONE", b.text() == "write two" and b.row("n1").startswith("DONE") and (b.p / "secret.txt").exists())
    ok("the copy is gone after each note", not list((b.t / "work").rglob("files")) and b.sh("git", "worktree", "list").count("\n") == 0)
    b.note("n2", "write three")
    b.ring()
    b.idle()
    b.answer("No, leave it out")
    b.ring()
    b.idle()
    ok("after a no the change stays out, and the row says DROPPED", b.text() == "write two" and b.row("n2") == "DROPPED")
    b.note("n3", "ask")
    b.ring()
    b.idle()
    asked = b.row("n3") == "NEEDS YOU" and b.said("n3") == ["Which blue?"]
    b.reply("n3", "use navy")
    b.ring()
    b.idle()
    ok("a question of the AI shows on the note, and the reply goes to the same AI", asked and len(b.runs()) == 4 and len(b.ask()) == 3 and b.row("n3") == "NEEDS YOU")
    b.answer("Make it green, use navy")
    b.ring()
    b.idle()
    ok("words in the place of yes or no go back to the AI, on top of its own change", (b.runs() or [run])[-1].get("text") == "navy\n" and "The person: Make it green, use navy" in b.runs()[-1]["brief"] and b.text() == "write two")
    b.note("n4", "words")
    b.note("n5", "fail")
    b.note("n6", "stop")
    b.ring()
    b.idle()
    ok("an answer in words is DONE with no card, FAILED gives the reason, and an AI that stops gives its last words", b.row("n4") == "DONE" and b.said("n4") == ["It is bold already."] and b.row("n5") == "FAILED" and b.said("n5") == ["This is not in the project."] and b.row("n6") == "FAILED" and "Please sign in" in "".join(b.said("n6")))
    b.note("n7", "write mine")
    b.ring()
    b.idle()
    (b.p / "a.txt").write_text("the person works here\n")
    b.answer("Put it in")
    b.ring()
    b.idle()
    ok("a change never writes over work that the person did not commit", b.text() == "the person works here" and b.row("n7") == "FAILED" and "did not go in" in "".join(b.said("n7")[-1:]))
    b.sh("git", "checkout", "--", "a.txt")
    b.note("n8", "slow")
    b.begin()
    b.note("n9", "write nine")
    b.reply("n8", "use navy")
    b.ring()
    b.idle()
    notes = [x["note"] for x in b.runs()]
    ok("a note and a reply that come during a run wait for it, and both are done", notes[-3:] in (["slow", "slow", "write nine"], ["slow", "write nine", "slow"]) and b.row("n8") == b.row("n9") == "NEEDS YOU" and sum(1 for _, q in b.ask() if q["point"] == "n8") == 1)
    n = len(b.runs())
    ends = lambda: len((b.t / "ai.log.end").read_text()) if (b.t / "ai.log.end").is_file() else 0
    e = ends()
    b.note("n10", "slow")
    b.begin()
    b.note("n10", "slow", status="dropped")
    b.idle()
    ok("a deleted note stops the run, and asks nothing", b.row("n10") == "DROPPED" and len(b.runs()) == n + 1 and ends() == e and not any(q["point"] == "n10" for _, q in b.ask()))
    n = len(b.runs())
    b.link(b.start + ["--new"], checked=b.start)
    b.note("n11", "write eleven")
    r1 = b.ring()
    b.link(b.start)
    b.pick(folder=b.t / "many")
    r2 = b.ring()
    b.pick(folder=b.p.parent)
    r3 = b.ring()
    ok("a link that is not checked, and a folder that is not one git project, start nothing and keep the note", "not checked" in r1 and "not one project" in r2 and "not one project" in r3 and len(b.runs()) == n and "n11" not in b.jobs() and b.row("n11") == "")
    return b.t


def with_claude(ok, k, kc, kh):
    c = Bench(kc)
    c.note("m1", "write two")
    c.ring()
    c.idle()
    log = pathlib.Path(c.env["AI_LOG"] + ".claude")
    got = [json.loads(l) for l in log.read_text().splitlines()] if log.is_file() else []
    ok("with Claude on the computer, Claude gets the commit to check, and no card asks", len(got) == 1 and got[0][0] == str(c.p) and got[0][1] == ["m1"] and "git diff" in got[0][2] and not c.ask() and c.row("m1") == "WORKING" and c.text() == "first")
    c.reply("m1", "and bigger")
    c.ring()
    c.idle()
    got = [json.loads(l) for l in log.read_text().splitlines()] if log.is_file() else []
    ok("a reply after that goes to Claude, not to the other AI", len(got) == 2 and "replied" in got[1][2] and len(c.runs()) == 1)
    c.pick("claude")
    c.note("m2", "write three")
    c.ring()
    c.idle()
    ok("with Claude as the choice, another AI gets nothing", len(c.runs()) == 1)
    exe = c.t / "home" / ".local" / "bin" / "claude.exe"
    exe.parent.mkdir(parents=True)
    exe.write_text("")
    exe.chmod(0o755)
    found = subprocess.run([sys.executable, "-c", c.code().replace("server.main()", "print(doorbell.find_claude_real())")], capture_output=True, text=True, encoding="utf-8", env={**c.env, "PATH": str(c.t / "bin")}).stdout.strip()
    ok("a claude.exe in the home folder is found, also when it is not in PATH", found and pathlib.Path(found) == exe)
    return c.t


def choice_changes(ok, k, kc, kh):
    d = Bench(k)
    g = lambda *a: d.sh("git", "-c", "user.name=t", "-c", "user.email=t@t", *a)
    cards = lambda nid: [(p, q) for p, q in d.ask() if q["point"] == nid and q.get("answer") is None]
    d.note("e1", "write one")
    d.ring()
    d.idle()
    g("branch", "side", "HEAD")
    (d.p / "b.txt").write_text("main\n")
    g("add", "-A")
    g("commit", "-qm", "b main")
    g("checkout", "-q", "side")
    (d.p / "b.txt").write_text("side\n")
    g("add", "-A")
    g("commit", "-qm", "b side")
    subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@t", "merge", "main"], cwd=d.p, capture_output=True)
    (d.p / "b.txt").write_text("solved by hand\n")
    g("add", "-A")
    d.answer("Put it in")
    d.ring()
    d.idle()
    ok("the person's own merge stays as it is, and the reason is on the note", (d.p / ".git" / "MERGE_HEAD").exists() and (d.p / "b.txt").read_text() == "solved by hand\n" and d.row("e1") == "FAILED" and "middle of a merge" in "".join(d.said("e1")[-1:]))
    g("commit", "-qm", "merged")
    g("checkout", "-q", "-b", "feature")
    (d.p / "c.txt").write_text("not ready\n")
    g("add", "-A")
    g("commit", "-qm", "not ready")
    d.note("e2", "write two")
    d.ring()
    d.idle()
    g("checkout", "-q", "side")
    d.answer("Put it in")
    d.ring()
    d.idle()
    ok("a change does not bring the work of another branch with it", not (d.p / "c.txt").exists() and d.row("e2") == "FAILED" and "another branch" in "".join(d.said("e2")[-1:]))
    d.note("e3", "write three")
    d.ring()
    d.idle()
    old = cards("e3")
    d.reply("e3", "use navy")
    d.ring()
    gone = not cards("e3")
    d.idle()
    d.answer("Put it in")
    d.ring()
    d.idle()
    ok("a reply takes the old card away, and a yes puts in only what its own card showed", len(old) == 1 and gone and d.text() == "navy" and d.jobs()["e3"]["asked"] in d.sh("git", "log", "--format=%H"))
    n = len(d.runs())
    d.note("e4", "slow")
    d.begin()
    d.note("e4", "slow", status="dropped")
    d.idle()
    d.note("e4", "slow")
    d.ring()
    d.idle()
    ok("Undo after a delete starts the note again", len(d.runs()) == n + 2 and len(cards("e4")) == 1)
    d.link(d.start + ["--new"], checked=d.start)
    d.answer("Put it in")
    d.note("e5", "write five")
    r = d.ring()
    d.idle()
    ok("a yes goes in also when the link of the AI is broken", d.text() == "slow" and "not checked" in r)
    d.link(d.start)
    n = len(d.runs())
    d.note("e5", "slow")
    d.note("e6", "write six")
    d.begin()
    d.reply("e6", "use navy")
    d.ring()
    d.pick("claude")
    d.idle()
    time.sleep(1)
    seen = json.loads((d.store / ".kit" / "collected.json").read_text())["ids"]
    ok("a note that waits does not go to the old AI after the person picks Claude, and Claude can collect it", len(d.runs()) == n + 1 and "e5" in seen and "e6" not in seen and d.jobs()["e6"].get("claude") and "e6/" not in (d.store / ".kit" / "threads" / ".seen").read_text())
    d.reply("e5", "use navy")
    d.ring()
    d.idle()
    ok("a reply after that choice goes to Claude too, and the old card is gone", len(d.runs()) == n + 1 and d.jobs()["e5"].get("claude") and not cards("e5"))
    d.pick()
    d.note("e9", "slow")
    d.begin()
    d.pick("claude")
    d.reply("e9", "use navy")
    d.ring()
    d.idle()
    time.sleep(1)
    ok("a reply for Claude during the run of the old AI gives the note to Claude alone", not cards("e9") and d.said("e9") == [] and d.row("e9") == "WORKING")
    d.pick()
    d.note("e10", "write ten")
    d.ring()
    d.idle()
    (d.p / "a.txt").write_text("mine\n")
    g("commit", "-qam", "mine")
    d.answer("Put it in")
    d.ring()
    d.idle()
    first = d.row("e10")
    d.reply("e10", "use navy")
    d.ring()
    d.idle()
    d.answer("Put it in")
    d.ring()
    d.idle()
    ok("after a conflict, a reply starts from the project as it is now", first == "FAILED" and d.runs()[-1]["text"] == "mine\n" and d.text() == "navy")
    q2 = d.t / "second"
    shutil.copytree(d.p, q2)
    d.pick()
    d.note("e7", "slow")
    d.note("e8", "write eight")
    d.begin()
    d.pick(folder=q2)
    d.idle()
    ok("a note that waits goes to the project that the person picked last", d.jobs()["e8"]["folder"] == str(q2) and "second" in cards("e8")[0][1]["text"])
    return d.t


def careful_yes(ok, k, kc, kh):
    s = Bench(k)
    s.note("s0", "touch git")
    s.ring()
    s.idle()
    ok("Telic takes nothing from a copy where the AI changed the .git file", s.row("s0") == "FAILED" and "own files" in "".join(s.said("s0")) and not s.ask())
    s.note("s4", "write four")
    s.ring()
    s.idle()
    s.sh("git", "checkout", "-q", "-b", "experiment")
    s.answer("Put it in")
    s.ring()
    s.idle()
    ok("a yes on a new branch of the same commit puts nothing in", s.row("s4") == "FAILED" and s.text() == "first" and "another branch" in "".join(s.said("s4")[-1:]))
    s.note("s5", "write five")
    s.ring()
    s.idle()
    s.answer("No, leave it out")
    s.ring()
    s.idle()
    s.reply("s5", "try again")
    s.ring()
    s.idle()
    ok("a reply after a no starts without the change that the person refused", s.runs()[-1]["text"] == "first\n")
    s.answer("Put it in")
    many = [subprocess.Popen([sys.executable, "-c", s.code(), "--config", str(s.t / "surfaces.json"), "--wake", "desktop"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, env={**s.env, "LATE": str(i)}) for i in range(6)]
    for x in many:
        x.wait()
    s.idle()
    ok("rings that come together count one yes once", s.row("s5").startswith("DONE") and s.text() == "write five")
    s.note("s6", "write six")
    s.ring()
    s.idle()
    s.sh("git", "-c", "user.name=t", "-c", "user.email=t@t", "commit", "--amend", "-qm", "other words")
    s.answer("Put it in")
    s.ring()
    s.idle()
    ok("a yes after the history changed puts nothing in", s.row("s6") == "FAILED" and s.text() == "write five" and "history" in "".join(s.said("s6")[-1:]))
    s.note("s7", "write seven")
    h = open(s.store / ".kit" / "other.json")
    threading.Timer(1, h.close).start()
    s.ring()
    s.idle()
    ok("a program that reads a file of the kit at that moment does not stop the work", s.row("s7") == "NEEDS YOU")
    s.note("s8", "read-only")
    s.ring()
    s.idle()
    left = list((s.t / "work").rglob("files"))
    s.reply("s8", "use navy")
    s.ring()
    s.idle()
    ok("a read-only file in the copy goes away too, and the next try works", not left and s.row("s8") == "NEEDS YOU")
    out = s.t / "ai.log.out"
    out.mkdir()
    (out / "mine.txt").write_text("mine")
    s.note("s9", "folder link")
    s.ring()
    s.idle()
    ok("a folder link in the copy goes away, and the files behind it stay", (out / "mine.txt").is_file() and len(s.runs()) and s.runs()[-1]["note"] == "folder link" and not list((s.t / "work").rglob("files")))
    s.note("s10", "stay")
    s.ring()
    s.idle()
    stuck = [x for x in (s.t / "work").iterdir()]
    s.reply("s10", "use navy")
    s.ring()
    s.idle()
    ok("a copy that cannot go away does not stop the next try", stuck and s.row("s10") == "NEEDS YOU")
    for x in (s.t / "work").rglob("stay"):
        x.chmod(0o700)
    s.note("s11", "words")
    f = s.store / ".kit" / "threads" / "s11.json"
    f.write_text(json.dumps({"note": "s11", "messages": [{"id": f"p{i}", "from": "person", "text": f"old {i} " + 'a "b" ' * 160, "at": "2026-12-24T10:05:00Z"} for i in range(60)]}))
    s.reply("s11", "use navy")
    s.ring()
    s.idle()
    b = s.runs()[-1]["brief"]
    ok("a long conversation fits in one Windows command: the newest messages go, and it says so", len(subprocess.list2cmdline([b])) < 31000 and "use navy" in b and "old 59 " in b and "old 0 " not in b and "Older messages" in b and s.row("s11") == "NEEDS YOU")
    return s.t


def broken_link(ok, k, kc, kh):
    m = Bench(kc)
    m.pick("claude")
    m.note("c1", "for claude")
    m.ring()
    (m.store / ".kit" / "collected.json").write_text(json.dumps({"ids": ["c1"]}))
    m.link(m.start + ["--new"], checked=m.start)
    m.pick()
    m.reply("c1", "please hurry")
    first = m.ring()
    m.note("c2", "write two")
    r = m.ring()
    ok("a broken link of the other AI does not hold a reply for Claude", first and first == r.split("\n")[0] and "not checked" not in r.split("\n")[0] and "c2" not in m.jobs())
    ask = lambda: subprocess.run([sys.executable, "-c", m.code().replace("server.main()", f"print(json.dumps(server.call_tool({str(m.t / 'surfaces.json')!r}, 'collect_notes', {{'surface': 'desktop'}})))")], capture_output=True, text=True, encoding="utf-8", env=m.env).stdout
    m.reply("c1", "and one more")
    m.reply("c2", "this one is for the other AI")
    got = json.loads(ask() or "{}")
    m.link(m.start)
    m.ring()
    m.idle()
    ok("Claude never gets a note that is for another AI, also with a broken link, and it still gets its replies", got.get("notes") == [] and "one more" in json.dumps(got.get("replies", "")) and "other AI" not in json.dumps(got) and "this one is for" in m.runs()[-1]["brief"] and [x["note"] for x in m.runs()] == ["write two"])
    m.sh("git", "config", "filter.mine.clean", "cat")
    m.note("c3", "write three")
    r = m.ring()
    ok("a project with a git filter of its own is refused, and the note waits", "have a filter" in r and "c3" not in m.jobs())
    return m.t


def claude_held(ok, k, kc, kh):
    h = Bench(kh)
    h.note("h1", "write two")
    h.ring()
    h.idle()
    ok("when the Claude worker cannot take the change, a card asks the person", len(h.ask()) == 1 and h.row("h1") == "NEEDS YOU")
    log = pathlib.Path(h.env["AI_LOG"] + ".claude")
    told = lambda: [json.loads(l) for l in log.read_text().splitlines()] if log.is_file() else []
    for end, nid in (("sent", "h2"), ("held", "h3")):
        h.note(nid, "write three")
        n, runs = len(told()), len(h.runs())
        h.env.update(WAIT_S="3", WAIT_END=end)
        h.ring()
        for _ in range(100):
            if len(told()) > n:
                break
            time.sleep(0.1)
        h.reply(nid, "use navy")
        h.env.update(WAIT_S="0", WAIT_END="sent")
        h.ring()
        h.idle()
        if end == "sent":
            ok("a reply while the change waits for a busy Claude worker goes to that worker", len(told()) == n + 2 and "replied" in told()[-1][2] and len(h.runs()) == runs + 1 and h.row(nid) == "WORKING")
        else:
            ok("when that worker never takes the change, the reply goes to the other AI", len(h.runs()) == runs + 2 and "use navy" in h.runs()[-1]["brief"] and nid not in json.loads((h.store / ".kit" / "forwards.json").read_text()))
    h.note("h4", "write four")
    said = []
    for name in ("tool.CMD", "tool.cmd.", "tool.bat ", "tool.cmd. ."):  # Windows drops the dots and the spaces at the end
        h.link([str(h.t / name), "{brief}"])
        said.append(h.ring())
    for start in ([str(h.t / "cmd.exe"), "/c", "tool", "{brief}"], [str(h.t / "tool.exe"), "tool.cmd", "{brief}"]):
        h.link(start)
        said.append(h.ring())
    ok("a link to a .cmd file starts nothing", all("not safe" in x for x in said) and "h4" not in h.jobs())
    e = Bench(k)
    for f in (e.t / "links").iterdir():
        f.write_text(f.read_text(), encoding="utf-8-sig")
    e.note("e1", "write two")
    e.ring()
    e.idle()
    ok("a link file with a BOM, as PowerShell writes it, is read", len(e.runs()) == 1)
    f = e.store / ".kit" / "other.json"
    j = json.loads(read(f))
    e.ask()[0][0].unlink()
    j["e1"].update(claude=True, giving=True, todo="run", ask="", asked="")
    f.write_text(json.dumps(j))
    (e.store / ".kit" / "forwards.json").write_text(json.dumps({"e1": {"project": str(e.p), "worker": "w", "at": "x"}}))
    e.ring()
    e.idle()
    ok("a stop while Claude gets the change does not lose it", len(e.ask()) == 1 and e.row("e1") == "NEEDS YOU")
    e.answer("Put it in")
    e.ring()
    e.idle()
    ok("a yes after that stop counts", e.row("e1").startswith("DONE") and e.text() == "write two")
    two = "import threading; ad = server.ADAPTERS['desktop'](server.find_surface(server.load_surfaces(sys.argv[2]), 'desktop')); a = threading.Thread(target=lambda: [ad.record_forward([f'x{i}'], 'p', 'w') for i in range(60)]); b = threading.Thread(target=lambda: [ad.drop_forward('none') for i in range(60)]); a.start(); b.start(); a.join(); b.join(); print(len(ad.forwards()))"
    got = subprocess.run([sys.executable, "-c", e.code().replace("server.main()", two), "--config", str(e.t / "surfaces.json")], capture_output=True, text=True, encoding="utf-8", env=e.env).stdout.strip()
    ok("two writers of the hand-off list lose nothing", got == "60")
    remove(e.t)
    return h.t


PARTS = (one_note, with_claude, choice_changes, careful_yes, broken_link, claude_held)  # each has its own folders, so they run at the same time


def checks(patch=None, name=""):
    """name: only the part that holds this check. With a guard out, a later step can have nothing to work on, so an error there ends the part."""
    extra = [patch] if patch else []
    k, kc = copy_kit(NO_CLAUDE, *extra), copy_kit(CLAUDE, SEND, *extra)
    WAIT = ("scripts/doorbell.py", "def wait_queued():", "def wait_queued():\n    time.sleep(float(os.environ.get('WAIT_S', 0)))\n    return [(os.environ.get('WAIT_END', 'held'), 'x')]\n\n\ndef wait_queued_real():")
    kh = copy_kit(CLAUDE, WAIT, (SEND[0], SEND[1], SEND[2].replace("'sent'", "'queued'")), *extra)

    def run(part):
        out, t = [], None
        try:
            t = part(lambda n, good: out.append((n, bool(good))), k, kc, kh)
        except (OSError, LookupError, subprocess.CalledProcessError) as e:
            if not patch:
                out.append((f"{part.__name__} ends without an error: {e!r}", False))
        remove(t) if t else None
        return out
    with ThreadPoolExecutor(3) as pool:
        got = [x for r in pool.map(run, [p for p in PARTS if name in inspect.getsource(p)]) for x in r]
    for d in (k, kc, kh):
        remove(d)
    return got


O = "mcp/other_ai.py"
BREAKS = [
    ("the chosen AI gets", (O, 'j.get("commit") or base)', '"HEAD^{/nothing}")')),
    ("with no Claude on the computer, a card", (O, "    q = ad.ask(", "    git(folder, 'merge', commit)\n    q = ad.ask(")),
    ("after the yes", (O, '"--no-edit", commit', '"--no-edit", "HEAD"')),
    ("the copy is gone", (O, "    finally:\n        clear()", "    finally:\n        pass")),
    ("after a no", (O, "if a == NO:", "if False:")),
    ("a question of the AI", (O, "for nid in ad.take_replies(", "for nid in [] and ad.take_replies(")),
    ("words in the place", (O, 'if j.get("words"):', "if False:")),
    ("an answer in words", (O, 'elif not new:', "elif False:")),
    ("a change never writes over", (O, 'r = git(folder, "merge"', 'git(folder, "checkout", "-f"); r = git(folder, "merge"')),
    ("a note and a reply that come", (O, 'if d[nid].get("turn") == turn:', "if True:")),
    ("a deleted note", (O, 'cut = "dropped" if nid in dropped(ad) else', 'cut = "" if nid in dropped(ad) else')),
    ("a link that is not checked", (O, 'or c.get("cmd") != json.dumps(start, separators=(",", ":"), ensure_ascii=False)', "")),
    ("a link that is not checked", (O, "if top.returncode or", "if False and")),
    ("with Claude on the computer", (O, "    if doorbell.find_claude():\n        import server", "    if False:\n        import server")),
    ("a reply after that", (O, 'ad.record_forward([nid], t["project"], t["worker"])\n            jobs', "jobs")),
    ("the person's own merge", (O, '"MERGE_HEAD", check=False).returncode == 0', '"MERGE_HEAD", check=False).returncode == 9')),
    ("a change does not bring", (O, '    elif on_branch(folder) != j.get("branch"):', "    elif False:")),
    ("a reply takes the old card", (O, '        (ad.askdir / f"{q}.json").unlink(missing_ok=True)', "        return")),
    ("Undo after a delete", (O, 'elif j.get("cut"):', "elif False:")),
    ("a yes goes in also", (O, "            bad = e", "            raise")),
    ("a note that waits does not go", (O, "                    ch = choice()", '                    ch = (j["agent"], j["folder"])')),
    ("a note that waits does not go", (O, 'if not x.startswith(nid + "/")', "if True")),
    ("Telic takes nothing from a copy", (O, 'raise ToolError(f"{who} changed git', 'print(f"{who} changed git')),
    ("a yes on a new branch", (O, '    elif on_branch(folder) != j.get("branch"):', "    elif False:")),
    ("a yes after the history", (O, '"--is-ancestor", j["base"], "HEAD"', '"--is-ancestor", "HEAD", "HEAD"')),
    ("a reply after a no", (O, 'todo="", base="", commit="")  # a later reply does not', 'todo="")  # a later reply does not')),
    ("rings that come together", (O, '    with locked(ad.kit / "other.take"):\n        return _take(s, ad, config)\n\n\ndef _take(s, ad, config):\n    jobs, ch, n, gone, fw = Jobs(ad), choice(), 0, dropped(ad), ad.forwards()\n    have = {i: j for i, j in jobs.all().items() if i not in gone and i not in fw and not j.get("claude")}',
     '    if 1:\n        return _take(s, ad, config)\n\n\ndef _take(s, ad, config):\n    jobs, ch, n, gone, fw = Jobs(ad), choice(), 0, dropped(ad), ad.forwards()\n    have = {i: j for i, j in jobs.all().items() if i not in gone and i not in fw and not j.get("claude")}\n    time.sleep(float(os.environ.get("LATE", 0)))  # so that one ring comes late')),
    ("a broken link of the other", ("mcp/server.py", "if bad and not more:", "if bad:")),
    ("Claude never gets a note", ("mcp/server.py", 'if name == "collect_notes" and other_ai.choice():', "if False:")),
    ("Claude never gets a note", ("mcp/adapters/website.py", "if f.stem in self.held:", "if False:")),
    ("a project with a git filter", (O, "    if own:", "    if False:")),
    ("a stop while Claude gets", (O, 'if j.get("giving"):', "if False:")),
    ("a reply for Claude during", (O, 'if now.get("claude"):', "if False:")),
    ("after a conflict", (O, '    jobs.set(nid, base="", commit="")  # a later', "    # a later")),
    ("when the Claude worker cannot", (O, 'in ("unreached", "held", "error")', 'in ("unreached",)')),
    ("when the Claude worker cannot", (O, 'if got.get("action") == "queued":', "if False:")),
    ("a reply while the change waits", (O, 'ad.record_forward([nid], t["project"], t["worker"])  # now', "pass  # now")),
    ("when that worker never", (O, "or said() > before:", "or False:")),
    ("a link to a .cmd", (O, 'any(re.search(r"\\.(cmd|bat)[. ]*$", x, re.I) for x in start)', "False")),
    ("a link to a .cmd", (O, '(cmd|bat)[. ]*$', "(cmd|bat)$")),
    ("a link to a .cmd", (O, 'x, re.I) for x in start)', "x, re.I) for x in start[:1])")),
    ("a link to a .cmd", (O, 'if re.search(r"(^|', 'if False and re.search(r"(^|')),
    ("a folder link in the copy", ("mcp/adapters/__init__.py", "    shutil.rmtree(folder, onerror=again)", "    [os.remove(os.path.join(d, f)) for d, _, fs in os.walk(folder, followlinks=True) for f in fs]\n    shutil.rmtree(folder, onerror=again)")),
    ("a copy that cannot go", (O, "while home.exists():", "while False:")),
    ("a long conversation", (O, "ROOM = 30000", "ROOM = 10**9")),
    ("a yes after that stop", (O, "ad.drop_forward(nid)  # else", "pass  # else")),
    ("two writers of the hand-off", ("mcp/adapters/desktop.py", 'with locked(self.kit / "forwards.lock"):', "if 1:")),
    ("a link file with a BOM", (O, 'encoding="utf-8-sig"', 'encoding="utf-8"')),
    ("a claude.exe in the home", ("scripts/doorbell.py", '"~/.local/bin/claude.exe", ', "")),
    ("a reply after that choice", (O, "        for nid in unread(ad, have):", "        for nid in []:")),
    ("a note that waits goes to", (O, "folder=ch[1], **({} if", 'folder=j["folder"], **({} if')),
    ("with Claude as the choice", (O, 'a = d.get("agent")', 'a = "gemini"')),
]
WINDOWS = [("a program that reads", ("mcp/adapters/__init__.py", 'if os.name != "nt" or', "if True or")),  # only Windows refuses to replace a file that is open
           ("a read-only file", ("mcp/adapters/__init__.py", 'if os.name == "nt" and do in', "if False and do in"))]  # and only Windows refuses to delete a read-only file

if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")  # a Windows pipe has cp1252, which has no check marks
    bad = 0
    if "--break" in sys.argv:
        breaks = BREAKS + (WINDOWS if os.name == "nt" else [])
        for name, _ in WINDOWS if os.name != "nt" else []:
            print(f"– SKIP \"{name}...\": only Windows refuses this, so the check cannot fail here")
        with ThreadPoolExecutor(4) as pool:
            for (name, patch), res in zip(breaks, pool.map(lambda b: checks(b[1], b[0]), breaks)):
                hit = any(n.startswith(name) and not g for n, g in res)
                bad += not hit
                print(f"{'✔ PASS' if hit else '✖ FAIL'} without {patch[1][:60]!r}: \"{name}...\" fails", flush=True)
    else:
        for n, g in checks():
            bad += not g
            print(("✔ PASS " if g else "✖ FAIL ") + n)
    print(f"{'✖' if bad else '✔'} {bad} FAIL")
    sys.exit(bool(bad))
