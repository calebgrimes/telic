#!/usr/bin/env python3
"""Doorbell: lets a screen with no Claude on it (a TV, a kiosk) start or wake a Claude Code worker on this Mac.

  doorbell.py [--config PATH]        listen (the launchd agent runs this; see doorbell-install.sh)
  doorbell.py --pair SURFACE DEVICE  after the person's yes: approve a screen with "pair": true, and print its new key
  doorbell.py --unpair SURFACE       take the approval back
  doorbell.py --selftest             prove the guards with a fake `claude` (no real worker, config, or log)
  doorbell.py --selftest --break     show that the checks fail when their guard is taken out

The screen sends POST /ring with "Authorization: Bearer <token>" and {"surface": "...", "count": N}.
A screen with "pair": true signs its ring with its own key instead (POST /hello, then /ring), from any address.
If the surface's worker runs, the doorbell types a short line into it (claude attach, as the review page does).
If not, it starts one (claude --bg -n <worker>) in the project folder, with a brief that keeps a state file.
The doorbell never runs text from the request: the message is built from the config and the count only.
Read README.md > Doorbell. Python 3 standard library only.
"""
import argparse
import contextlib
import ctypes
import hashlib
import hmac
import json
import os
import pathlib
import re
import secrets
import select
import shutil
import signal
import subprocess
import sys
import tempfile
import threading
import time
import urllib.error
import urllib.request
import warnings
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

try:
    import pty  # Unix only: attach_send types into a running worker through it
except ImportError:  # Windows: the MCP server and the rest still work; attach_send says it cannot type
    pty = None
try:
    import fcntl
except ImportError:  # Windows has msvcrt in its place (wake_lock)
    import msvcrt

# pty.fork() warns in a program with threads; the child calls exec at once, so the warning does not apply.
warnings.filterwarnings("ignore", "This process", DeprecationWarning)

HERE = pathlib.Path(__file__).resolve().parent
# The kit was called artifact-app-kit, then ai-feedback-loops, and now Telic. The newest path that exists wins,
# so a doorbell that is already set up keeps working. With none, the Telic path is the default.
OLD_NAMES = ("telic", "ai-feedback-loops", "artifact-app-kit")  # newest first


def _pick(form):
    paths = [pathlib.Path(form.format(n)).expanduser() for n in OLD_NAMES]
    return next((p for p in paths if p.exists()), paths[0])


DEFAULT_CONFIG = _pick("~/.config/{}/doorbell.json")
DEFAULT_LOG = _pick("~/Library/Logs/{}/doorbell.log")
WINDOW = 30.0  # seconds: at most one action per surface in this window; rings inside it are merged
MAX_BODY = 4096


def version():
    try:
        return json.loads((HERE.parent / ".claude-plugin" / "plugin.json").read_text())["version"]
    except Exception:
        return "unknown"


def find_claude():
    for p in [shutil.which("claude"), "~/.local/bin/claude.exe", "~/.local/bin/claude", "/opt/homebrew/bin/claude", "/usr/local/bin/claude"]:
        if p and os.access(os.path.expanduser(p), os.X_OK):
            return os.path.expanduser(p)
    return None


def load_config(path):
    cfg = json.loads(pathlib.Path(path).read_text())
    surfaces = {}
    for s in cfg.get("surfaces", []):
        pair = s.get("pair") is True  # a paired screen has a key of its own (see --pair), so no token and no address list
        for key in ("name", "worker", "project") + (() if pair else ("token",)):
            if not isinstance(s.get(key), str) or not s[key]:
                sys.exit(f"✖ doorbell config: a surface has no {key}")
        if not pair and len(s["token"]) < 16:
            sys.exit(f"✖ doorbell config: the token of {s['name']} is shorter than 16 characters")
        if not pair and (not isinstance(s.get("allow"), list) or not s["allow"]):
            sys.exit(f"✖ doorbell config: {s['name']} has no allow list of IP addresses")
        s["project"] = os.path.expanduser(s["project"])
        s["state"] = os.path.expanduser(s.get("state") or os.path.join(s["project"], ".kit", "worker-state.md"))
        surfaces[s["name"]] = s
    if not surfaces:
        sys.exit("✖ doorbell config: no surfaces")
    return cfg.get("bind", "0.0.0.0"), int(cfg.get("port", 8787)), surfaces, cfg.get("log")


# ---- the guards (kept as small functions so --break can take each one out) ----

def ip_ok(s, ip):
    return ip in s["allow"]


def token_ok(s, auth):
    return hmac.compare_digest((auth or "").encode(), ("Bearer " + s["token"]).encode())


def sig_ok(key, sig, *parts):
    return hmac.compare_digest(str(sig).encode(), sign(key, *parts).encode())


# ---- a paired screen: its address and this computer's can change, so a key made on the person's yes proves both sides ----

KNOCK_QUIET = 600.0  # seconds: a screen that is not approved is told to the person at most this often


def sign(key, *parts):
    return hmac.new(bytes.fromhex(key), "|".join(str(p) for p in parts).encode(), "sha256").hexdigest()


def paired_file(config):
    return pathlib.Path(config).with_name("doorbell-paired.json")


def load_paired(path):
    """{surface: {"device", "key"}}. Read on each request, so an approval works with no restart."""
    try:
        return json.loads(pathlib.Path(path).read_text())
    except FileNotFoundError:
        return {}


def save_pair(path, surface, device):
    """Approve a screen (device), or take the approval back (None). Returns the new key. A new approval ends the old one."""
    path = pathlib.Path(path)
    rows = load_paired(path)
    rows.pop(surface, None)
    key = None
    if device:
        key = secrets.token_hex(32)
        rows[surface] = {"device": device, "key": key}
    tmp = path.with_name(path.name + ".new")
    with os.fdopen(os.open(tmp, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600), "w") as f:
        json.dump(rows, f, indent=1)
    os.replace(tmp, path)
    return key


def tell_person(name):
    """A macOS notification. The name comes from the config, never from the request."""
    if sys.platform == "darwin":
        subprocess.run(["/usr/bin/osascript", "-e", "on run a", "-e", 'display notification (item 1 of a) with title "Telic"', "-e", "end run",
                        f"{name} asks to connect. To allow it, tell Claude: approve {name}."], capture_output=True, timeout=20)


# ---- the claude commands (the same forms as templates/site-review/review.html) ----

def model_args(s):
    """`--model <name>` for a new worker when the surface sets `model`; nothing for a missing or odd value."""
    m = s.get("model")
    return ["--model", m] if isinstance(m, str) and re.fullmatch(r"[A-Za-z][\w.\-\[\]]{0,59}", m) else []


def run_claude(claude, args, cwd):
    """Through a login shell, like the page, so the worker gets the person's PATH even under launchd.
    Windows has no zsh: there the command runs as it is, with the PATH of the program that started the doorbell."""
    if os.name == "nt":
        # A .py claude (the selftest's fake) runs by Python, not through cmd.exe, which cuts an argument at its first newline.
        # shortcut: a real claude.cmd (an npm install) still goes through cmd.exe and loses a multi-line brief; use the native claude.exe.
        cmd = [sys.executable, claude, *args] if claude.lower().endswith(".py") else [claude, *args]
    else:
        cmd = ["/bin/zsh", "-lc", 'exec "$0" "$@"', claude, *args]
    return subprocess.run(cmd, cwd=cwd, stdin=subprocess.DEVNULL, capture_output=True, text=True, timeout=120,
                          encoding="utf-8", errors="replace")


def find_worker(claude, name):
    r = run_claude(claude, ["agents", "--json"], os.path.expanduser("~"))
    i = r.stdout.find("[")
    if r.returncode != 0 or i < 0:
        return None
    try:
        rows = json.loads(r.stdout[i:])
    except ValueError:
        return None
    for x in rows:
        if isinstance(x, dict) and x.get("name") == name and re.fullmatch(r"[0-9a-f]{8}", str(x.get("id", ""))) \
                and x.get("state") not in ("stopped", "failed"):
            return x
    return None


def transcript(session_id):
    """The worker's session transcript (jsonl), or None."""
    root = pathlib.Path(os.environ.get("DOORBELL_PROJECTS") or pathlib.Path.home() / ".claude" / "projects")
    return next(root.glob(f"*/{session_id}.jsonl"), None) if session_id else None


def entries(path):
    """The user and assistant entries at the end of a transcript, newest first."""
    try:
        with open(path, "rb") as f:
            f.seek(0, 2)
            f.seek(max(0, f.tell() - 262144))
            lines = f.read().decode(errors="replace").splitlines()
    except OSError:
        return
    for line in reversed(lines):
        try:
            d = json.loads(line)
        except ValueError:
            continue
        if d.get("type") in ("assistant", "user"):
            yield d


def turn_pending(path):
    """True if the last turn did not end: the last assistant message asks for a tool (a permission prompt or a
    question) and no tool result came after it. False if it ended (end_turn). None if the file cannot tell."""
    for d in entries(path):
        c = (d.get("message") or {}).get("content")
        kinds = {x.get("type") for x in c if isinstance(x, dict)} if isinstance(c, list) else {"text"}
        if d["type"] == "user":
            return False  # a tool result or a typed line came last: nothing waits on the person
        return "tool_use" in kinds
    return None


def worker_waits(w):
    """A worker on a question gets nothing typed in: Enter would answer the question."""
    # shortcut: reads Claude Code's own session files, whose format may change; upgrade when agents --json reports "waiting".
    if w.get("state") == "blocked":
        # A background worker that ENDED its turn also shows "blocked", so read how its transcript ends.
        t = transcript(w.get("sessionId"))
        pending = turn_pending(t) if t else None
        return pending is not False  # unknown = treat as waiting: never type into a possible question
    if not isinstance(w.get("pid"), int):
        return False
    try:
        return json.loads((pathlib.Path.home() / ".claude" / "sessions" / f"{w['pid']}.json").read_text()).get("status") == "waiting"
    except Exception:
        return False


def attach_send(claude, wid, text):
    """Types text into a running worker through `claude attach` in a pty: wait for its screen, paste, Enter, leave."""
    if pty is None:  # shortcut: no Unix pty on Windows, so a running worker cannot be typed into; port with ConPTY if needed
        return False
    env = dict(os.environ, TERM=os.environ.get("TERM") or "xterm-256color", COLUMNS="120", LINES="40")
    pid, fd = pty.fork()
    if pid == 0:
        try:
            os.chdir(os.path.expanduser("~"))
            os.execve("/bin/zsh", ["/bin/zsh", "-lc", 'exec "$0" attach "$1"', claude, wid], env)
        finally:
            os._exit(127)
    alive = True

    def drain(seconds):
        nonlocal alive
        got = False
        end = time.monotonic() + seconds
        while alive and time.monotonic() < end:
            if select.select([fd], [], [], 0.05)[0]:
                try:
                    alive = bool(os.read(fd, 65536)) and alive
                    got = True
                except OSError:
                    alive = False
        return got

    first = None
    end = time.monotonic() + 10
    while alive and time.monotonic() < end and not (first and time.monotonic() - first > 1.2):
        if drain(0.25) and first is None:
            first = time.monotonic()
    ok = False
    if alive and first:
        try:
            os.write(fd, b"\x1b[200~" + text.replace("\x1b", "").encode() + b"\x1b[201~")
            drain(0.3)
            os.write(fd, b"\r")
            ok = True
        except OSError:
            ok = False
    drain(0.8)
    for sig in (signal.SIGTERM, signal.SIGKILL):
        try:
            os.killpg(pid, sig)
        except OSError:
            pass
        for _ in range(30):
            if os.waitpid(pid, os.WNOHANG)[0]:
                break
            time.sleep(0.1)
        else:
            continue
        break
    os.close(fd)
    return ok


def brief(s, count, first=None):
    """The start brief. The state-file rules are always added, so a config brief cannot drop them."""
    own = s.get("brief") or ""
    if s.get("brief_file"):
        own = pathlib.Path(s["project"], os.path.expanduser(s["brief_file"])).read_text()
    return "\n".join([
        first or f"{count} new note{'s are' if count != 1 else ' is'} waiting on {s['name']}. A doorbell on this computer started you.",
        "",
        own.strip(),
        "",
        "Memory between sessions:",
        f"1. First read {s['state']}. It is what the last worker left for you. If it does not exist, start fresh.",
        "2. Collect the notes and handle them as this folder's docs say. Read CLAUDE.md, README.md, and intent.md if they exist.",
        f"3. Before you finish, rewrite {s['state']} in 30 lines or fewer: what you did, what is open, "
        "the decisions the person made, and the last note ids. Make the folder if it is missing.",
        "4. Later rings come into this session as a short message. Stay in this one session.",
        "5. Read intent.md first; out-of-scope or big changes ask in the app before building.",
        "6. Back and forth on one part: add a control for it. \"More X\" 2 or more times: ask in the app whether to research X, then save notes in the main folder's .kit/library/ (see INDEX.md), never in a worktree. Ask in the app before any download, install, paid API, or new tool.",
    ])


class Bell:
    def __init__(self, surfaces, claude, log_path, window=None, paired=None, tell=tell_person):
        self.paired, self.tell, self.nonces, self.knocked = paired, tell, {}, {}
        self.surfaces, self.claude, self.log_path = surfaces, claude, pathlib.Path(log_path)
        self.window = WINDOW if window is None else window
        self.mu = threading.Lock()
        self.last, self.pending, self.timer = {}, {}, {}
        self.acting = {name: threading.Lock() for name in surfaces}
        self.log_path.parent.mkdir(parents=True, exist_ok=True)

    def log(self, *parts):
        line = time.strftime("%Y-%m-%dT%H:%M:%S%z") + " " + " | ".join(str(p) for p in parts) + "\n"
        with self.mu, open(self.log_path, "a") as f:
            f.write(line)

    def check(self, ip, auth, surface):
        """Returns the surface, or None. One answer for every refusal, so a caller learns nothing."""
        s = self.surfaces.get(surface) if isinstance(surface, str) else None
        why = "unknown surface" if s is None else "a paired screen must sign its ring" if s.get("pair") else \
            "ip not allowed" if not ip_ok(s, ip) else \
            "bad token" if not token_ok(s, auth) else None
        if why:
            self.log(ip, "403", why if s is None else f"{s['name']}: {why}")
            return None
        return s

    def pair_of(self, data):
        """(surface, key) of an approved screen, or None."""
        s = self.surfaces.get(data.get("surface")) if isinstance(data.get("surface"), str) else None
        row = load_paired(self.paired).get(s["name"]) if s and s.get("pair") and self.paired else None
        return (s, row["key"]) if row and row["device"] == data.get("device") else None

    def hello(self, data, ip):
        """The screen asks "are you my computer?" The answer proves it with the key, and gives a number for one ring."""
        got, n1 = self.pair_of(data), data.get("n1")
        if not got or not re.fullmatch(r"[0-9a-f]{32}", str(n1)):
            self.log(ip, "403", "hello from a screen that is not approved")
            return None
        n2 = secrets.token_hex(16)
        with self.mu:
            now = time.monotonic()
            self.nonces = dict([(k, v) for k, v in self.nonces.items() if v[1] > now][-99:])
            self.nonces[n2] = (got[0]["name"], now + 30)
        return {"n2": n2, "proof": sign(got[1], "computer", n1, n2)}

    def signed(self, data, count, ip):
        """The surface of a signed ring, or None. Each number from hello works one time, for 30 seconds."""
        got = self.pair_of(data)
        with self.mu:
            name, end = self.nonces.pop(str(data.get("n2")), (None, 0))
        if not got or name != got[0]["name"] or time.monotonic() > end or not sig_ok(got[1], data.get("sig"), "screen", data["n2"], count):
            self.log(ip, "403", "a ring with no good signature")
            return None
        return got[0]

    def taken(self, data):
        """The proof that this computer took the ring."""
        got = self.pair_of(data)
        return sign(got[1], "taken", data["n2"]) if got else ""

    def knock(self, data, ip):
        """A screen that is not approved asks to connect. The person hears of it. It starts no worker and sends no text."""
        s = self.surfaces.get(data.get("surface")) if isinstance(data.get("surface"), str) else None
        if not s or not s.get("pair"):
            return
        with self.mu:
            now = time.monotonic()
            quiet = now - self.knocked.get(s["name"], -1e9) < KNOCK_QUIET
            if not quiet:
                self.knocked[s["name"]] = now
        if not quiet:
            self.log(ip, "knock", f"{s['name']} asks to connect")
            threading.Thread(target=self.tell, args=(s["name"],), daemon=True).start()

    def ring(self, s, count, ip):
        name = s["name"]
        with self.mu:
            self.pending[name] = self.pending.get(name, 0) + count
            if self.timer.get(name):
                merged = True
            else:
                wait = self.last.get(name, -1e9) + self.window - time.monotonic()
                merged = wait > 0
                t = threading.Timer(max(wait, 0), self.fire, (name,))
                t.daemon = True
                self.timer[name] = t
                t.start()
        self.log(ip, "ring", f"{name}: count {count}" + (" (merged, waits for the 30 s window)" if merged else ""))
        return merged

    def fire(self, name):
        with self.acting[name]:
            with self.mu:
                n = self.pending.pop(name, 0)
                self.last[name] = time.monotonic()
                self.timer[name] = None
            if n:
                try:
                    self.act(self.surfaces[name], n)
                except Exception as e:  # one failed action must not stop the listener
                    self.log("-", "error", f"{name}: {type(e).__name__}: {e}"[:300])

    def act(self, s, n):
        if not self.claude and agent_id(s) == "claude":
            self.log("-", "error", f"{s['name']}: the claude command was not found")
            return
        text = (f"{n} new note{'s are' if n != 1 else ' is'} waiting on {s['name']}, or replies in a note's thread. "
                "Collect them as your brief says: collect_notes returns new notes and replies. Answer a reply with reply on its note.")
        action, detail = wake_worker(self.claude, s, text, brief(s, n))
        msg = {"held": f"worker {detail} waits on a question; nothing typed", "sent": f"message to worker {detail} ({n} notes)",
               "unreached": f"could not reach worker {detail} ({n} notes)", "running": f"agent {detail} runs; no second start ({n} notes)",
               "started": f"worker {detail} ({n} notes)", "replaced": f"old worker stopped (kit updated); new worker {detail} ({n} notes)",
               "queued": f"worker {detail} is busy; the line goes when its turn ends ({n} notes)"}
        self.log("-", "error" if action in ("unreached", "error") else action, f"{s['name']}: " + msg.get(action, detail))


def agent_id(s):
    a = s.get("agent")
    return (a.get("id") if isinstance(a, dict) else a) or "claude"


def agent_running(pidfile):
    """True if the pid in the file is a live process. shortcut: a reused pid reads as running; upgrade if that bites."""
    try:
        os.kill(int(pathlib.Path(pidfile).read_text().strip()), 0)
        return True
    except (OSError, ValueError):
        return False


def wake_other(s, start_brief):
    """An agent that is not claude has no attach: start it once from agent.start (an argv list with {brief}), detached,
    and do not start a second copy while its pid file names a live process. Returns the same (action, detail) pairs."""
    a = s.get("agent")
    start = a.get("start") if isinstance(a, dict) else None
    if not (isinstance(start, list) and start and all(isinstance(x, str) and x for x in start)
            and any("{brief}" in x for x in start)):
        return "error", (f"agent {agent_id(s)} has no start command (agent.start: an argv list with {{brief}}). "
                         "Read docs/help-wanted-agents.md.")
    kit = pathlib.Path(s["project"]) / ".kit"
    pidfile = kit / "agent.pid"
    if agent_running(pidfile):
        return "running", pidfile.read_text().strip()
    kit.mkdir(parents=True, exist_ok=True)
    try:
        with open(kit / "agent.log", "ab") as log:
            p = subprocess.Popen([x.replace("{brief}", start_brief) for x in start], cwd=s["project"], stdin=subprocess.DEVNULL,
                                 stdout=log, stderr=log, start_new_session=True)
    except OSError as e:
        return "error", f"start failed: {e}. Read docs/help-wanted-agents.md."
    pidfile.write_text(str(p.pid))
    threading.Thread(target=p.wait, daemon=True).start()  # reap it, so a finished agent is not a zombie that reads as running
    return "started", str(p.pid)


def record_file(s):
    # A hand-off worker (mcp/server.py forward) keeps its record in the desktop store, not in the project's folder.
    return pathlib.Path(s["record"]) if s.get("record") else pathlib.Path(s["project"]) / ".kit" / "worker-kit.json"


def write_record(s, wid):
    """Which worker the doorbell started, and on which kit version."""
    f = record_file(s)
    f.parent.mkdir(parents=True, exist_ok=True)
    tmp = f.with_suffix(".tmp")
    tmp.write_text(json.dumps({"id": wid, "version": version()}))
    tmp.replace(f)


def stale(s, w):
    """True when this worker was not started on the current kit version (no record, another id, or an older version)."""
    try:
        rec = json.loads(record_file(s).read_text())
    except (OSError, ValueError):
        return True
    return not isinstance(rec, dict) or rec.get("id") != w.get("id") or rec.get("version") != version()


def can_hear(claude, s):
    """True when a ring reaches a worker that runs now, and starts none. An old-kit worker whose turn ended would be replaced, so it is False."""
    if agent_id(s) != "claude":
        return agent_running(pathlib.Path(s["project"]) / ".kit" / "agent.pid")
    w = find_worker(claude, s["worker"]) if claude else None
    return bool(w) and not (stale(s, w) and turn_over(w))


def wake_worker(claude, s, line, start_brief, start=True):
    with wake_lock(s):
        return wake_now(claude, s, line, start_brief, start)


def wake_now(claude, s, line, start_brief, start=True):
    """ONE step for the surface's one worker: type a line into it if it runs, else start it with the brief.
    Returns (action, detail): held, sent, unreached, queued (detail = worker id), started (worker id), or error (text).
    The MCP server (mcp/server.py) calls this too, so both wake a worker the same way.
    Another agent than claude: see wake_other; it adds the action "running" (no second copy).
    start=False: only a worker that runs gets the line; else the action is "not-running"."""
    if agent_id(s) != "claude":
        return wake_other(s, start_brief) if start or can_hear(claude, s) else ("not-running", "")
    w, replaced = find_worker(claude, s["worker"]), False
    if w:
        if worker_waits(w):
            return "held", w["id"]
        # A worker keeps the kit tools it started with, so after a kit update it cannot see new tools (for example
        # the thread). Replace it only when its turn has ended (turn_over, and not waiting); a busy one gets the line.
        if resume_mode() and (not stale(s, w) or not turn_over(w)):
            return resume_send(claude, s, w, line, start_brief, start)
        if not stale(s, w) or not turn_over(w):
            return ("sent" if attach_send(claude, w["id"], line) else "unreached"), w["id"]
    if not start:
        return "not-running", w["id"] if w else ""
    if w:
        run_claude(claude, ["stop", w["id"]], s["project"])
        replaced = True
    r = run_claude(claude, ["--bg", "-n", s["worker"], *model_args(s), start_brief], s["project"])   # shortcut: a resumed worker keeps its own model
    m = re.search(r"claude attach ([0-9a-f]{8})", r.stdout)
    if r.returncode == 0 and m:
        try:
            write_record(s, m.group(1))
        except OSError:
            pass  # without the record the next ring replaces this worker once; that is safe
        return ("replaced" if replaced else "started"), m.group(1)
    return "error", f"start failed, exit {r.returncode}: {(r.stderr or r.stdout).strip()[:200]}"


def resume_mode():
    """Windows has no pty, so it resumes. TELIC_WAKE_MODE=resume forces that path on a Mac, so the selftest can run it."""
    return os.name == "nt" or os.environ.get("TELIC_WAKE_MODE") == "resume"


RESUME_WAIT = float(os.environ.get("TELIC_RESUME_WAIT") or 15)  # Windows: seconds between looks at a busy worker; env is for tests
RESUME_GIVE_UP = float(os.environ.get("TELIC_RESUME_GIVE_UP") or 900)  # Windows: stop waiting for a busy worker after this long; env is for tests
RESUME_HEARD = 20  # Windows: the longest wait for a resumed worker to start its turn (measured: 5 to 6 s)
DETACH = False  # the MCP server sets it: it ends with its own session, so a line that waits goes to a process of its own
QUEUED = []  # the threads that wait for a busy worker; each gets .result = (action, detail) when it ends


def turn_over(w):
    """The worker's turn has ended (worker_waits was asked first). A worker that ended shows "blocked", or on Claude Code
    2.1.354 for Windows "done", or "working" with status "idle". The last one counts only when its transcript shows an
    ended turn, so a worker that has just started is left alone.
    shortcut: "done" and "idle" count in resume mode only; the attach path types into such a worker as before."""
    if w.get("state") == "blocked":
        return True
    if not resume_mode() or w.get("status") == "busy":
        return False
    if w.get("state") == "done":
        return True
    t = transcript(w.get("sessionId")) if w.get("status") == "idle" else None
    return bool(t) and turn_pending(t) is False


@contextlib.contextmanager
def wake_lock(s):
    """Resume mode: one ring at a time for each worker, over all processes. Between the stop and the resume the worker
    looks gone, and a second ring would start a second worker. The system drops the lock when its process ends."""
    if not resume_mode():
        yield
        return
    key = hashlib.sha256(f"{s['project']}|{s['worker']}".encode()).hexdigest()[:16]
    with open(pathlib.Path(tempfile.gettempdir()) / f"telic-wake-{key}.lock", "a+b") as f:
        end = time.monotonic() + 300
        while True:
            try:
                f.seek(0)
                msvcrt.locking(f.fileno(), msvcrt.LK_NBLCK, 1) if os.name == "nt" else fcntl.flock(f, fcntl.LOCK_EX | fcntl.LOCK_NB)
                break
            except OSError:
                if time.monotonic() > end:
                    raise
                time.sleep(0.1)
        try:
            yield
        finally:
            f.seek(0)
            msvcrt.locking(f.fileno(), msvcrt.LK_UNLCK, 1) if os.name == "nt" else fcntl.flock(f, fcntl.LOCK_UN)


def program_open(pid):
    """True while the process lives. On Windows os.kill(pid, 0) is not a test, it sends Ctrl+C, so ask the system."""
    if os.name != "nt":
        try:
            os.kill(pid, 0)
        except ProcessLookupError:
            return False
        except OSError:
            pass
        return True
    k = ctypes.WinDLL("kernel32")
    k.OpenProcess.restype = ctypes.c_void_p
    h = k.OpenProcess(0x00100000, False, pid)  # SYNCHRONIZE
    if not h:
        return False
    try:
        return k.WaitForSingleObject(ctypes.c_void_p(h), 0) == 0x102  # WAIT_TIMEOUT: it has not ended
    finally:
        k.CloseHandle(ctypes.c_void_p(h))


def resume_line(claude, s, w, line):
    """The line as a new turn of the same session, under the same id. A worker that is still open is stopped first:
    a resume of an open session makes a copy. If a copy starts anyway, it is stopped. True when the worker got the line."""
    before = last_said(w)
    if isinstance(w.get("pid"), int):
        if run_claude(claude, ["stop", w["id"]], s["project"]).returncode != 0:
            return False
        end = time.monotonic() + 20
        while program_open(w["pid"]):  # "stop" returns about 1 s before the program closes; a resume in that second makes a copy
            if time.monotonic() > end:
                return False
            time.sleep(0.1)
    r = run_claude(claude, ["--bg", "--resume", w["sessionId"], line], s["project"])
    copy = re.search(r"started a copy as ([0-9a-f]{8})", r.stdout + r.stderr)
    if copy:
        run_claude(claude, ["stop", copy.group(1)], s["project"])
    if r.returncode != 0 or copy:
        return False
    turn_started(claude, s, w, before)
    return True


def last_said(w):
    t = transcript(w.get("sessionId"))
    return next((d for d in entries(t) if d["type"] == "assistant"), None) if t else None


def turn_started(claude, s, w, before):
    """Wait until the resumed worker is busy, or has answered already. For about 5 s after a resume it shows "idle" with
    the old, ended turn in its transcript: the next ring, which waits for our lock, would stop it and lose this line."""
    end = time.monotonic() + RESUME_HEARD
    while time.monotonic() < end:
        said = last_said(w)  # None for a moment while the program opens the transcript: that is no answer
        if (find_worker(claude, s["worker"]) or {}).get("status") == "busy" or (said and said != before):
            return
        time.sleep(0.2)


def ring_apart(claude, s, line, start_brief, start):
    """The same ring in a process of its own, which outlives this one. False if it cannot start."""
    how = {"creationflags": subprocess.CREATE_NO_WINDOW | subprocess.CREATE_NEW_PROCESS_GROUP} if os.name == "nt" else {"start_new_session": True}
    try:
        p = subprocess.Popen([sys.executable, str(pathlib.Path(__file__).resolve()), "--ring"], cwd=os.path.expanduser("~"),
                             stdin=subprocess.PIPE, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, **how)
        with p.stdin:  # through the pipe, so the brief and the token stand in no command line and no file
            p.stdin.write(json.dumps([claude, s, line, start_brief, start]).encode())
    except (OSError, TypeError, ValueError):
        return False
    return True


def ring_alone(claude, s, line, start_brief, start):
    """What the process of ring_apart does. Nobody waits for its result, so a line that does not go is told: in the log,
    and for a handed-off note (s["late"], from mcp/server.py send_on) on the note itself."""
    try:
        got = [wake_worker(claude, s, line, start_brief, start)]
        got += wait_queued()
    except Exception as e:  # any end without a send must be told
        got = [("error", f"{type(e).__name__}")]
    bad = next((r for r in got if r[0] in ("unreached", "held", "error")), None)
    if not bad:
        return
    log = record_file(s).with_name("ring.log")
    log.parent.mkdir(parents=True, exist_ok=True)
    with open(log, "a", encoding="utf-8") as f:
        f.write(f"{time.strftime('%Y-%m-%dT%H:%M:%S%z')} {s['worker']} did not hear a line: {bad[0]}, {bad[1]}\n")
    if s.get("late"):
        sys.path.insert(0, str(HERE.parent / "mcp"))
        import server
        server.not_heard(s["late"]["surface"], s["late"]["ids"], s["worker"], bad[0])


def resume_send(claude, s, w, line, start_brief, start=True):
    """Windows has no pty, so a worker cannot be typed into. A worker whose turn has ended gets the line as a new turn.
    A busy worker is left alone: one thread waits until its turn ends, then rings again. A program that ends after one
    ring must call wait_queued, or the line is lost with it."""
    if turn_over(w):
        return ("sent" if w.get("sessionId") and resume_line(claude, s, w, line) else "unreached"), w["id"]

    if DETACH and ring_apart(claude, s, line, start_brief, start):
        return "queued", w["id"]

    def later():
        end = time.monotonic() + RESUME_GIVE_UP
        while time.monotonic() < end:
            time.sleep(RESUME_WAIT)
            with wake_lock(s):
                cur = find_worker(claude, s["worker"])
                if cur is None:  # it is gone: ring as for a new note
                    t.result = wake_now(claude, s, line, start_brief, start)
                    return
                if turn_over(cur) and not worker_waits(cur):  # also one from an older kit: it was busy, so it gets the line
                    t.result = resume_send(claude, s, cur, line, start_brief, start)
                    return
    t = threading.Thread(target=later, daemon=True)
    t.result = ("unreached", w["id"])
    del QUEUED[:-50]
    QUEUED.append(t)
    t.start()
    return "queued", w["id"]


def wait_queued():
    """Wait for every queued line. Returns the results, in order. A thread can queue again, so the list can grow."""
    out = []
    while QUEUED:
        t = QUEUED.pop(0)
        t.join()
        out.append(t.result)
    return [r for r in out if r[0] != "queued"]


def make_handler(bell):
    class Handler(BaseHTTPRequestHandler):
        server_version = "doorbell"
        sys_version = ""

        def log_message(self, *a):  # the doorbell keeps its own log, with no request text
            pass

        def reply(self, code, data):
            body = json.dumps(data).encode()
            self.send_response(code)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)

        def do_GET(self):
            if self.path == "/health":
                self.reply(200, {"ok": True, "version": version()})
            else:
                self.reply(404, {"ok": False})

        def do_POST(self):
            ip = self.client_address[0].removeprefix("::ffff:")
            if self.path not in ("/ring", "/hello", "/knock"):
                return self.reply(404, {"ok": False})
            try:
                size = int(self.headers.get("Content-Length") or 0)
            except ValueError:
                size = -1
            if not 0 < size <= MAX_BODY:
                return self.reply(413 if size > MAX_BODY else 400, {"ok": False})
            try:
                data = json.loads(self.rfile.read(size))
                surface = data["surface"]
                if self.path == "/knock":
                    bell.knock(data, ip)
                    return self.reply(202, {"ok": True})
                if self.path == "/hello":
                    got = bell.hello(data, ip)
                    return self.reply(200 if got else 403, got or {"ok": False})
                count = min(max(int(data.get("count", 1)), 1), 999)
            except Exception:
                bell.log(ip, "400", "bad body")
                return self.reply(400, {"ok": False})
            s = bell.signed(data, count, ip) if "sig" in data else bell.check(ip, self.headers.get("Authorization"), surface)
            if s is None:
                return self.reply(403, {"ok": False})
            bell.ring(s, count, ip)
            # The proof shows the screen that this computer took the ring, not a device in the middle.
            self.reply(202, {"ok": True, **({"proof": bell.taken(data)} if "sig" in data else {})})
    return Handler


def serve(bell, bind, port):
    srv = ThreadingHTTPServer((bind, port), make_handler(bell))
    srv.daemon_threads = True
    return srv


# ---- selftest -------------------------------------------------------------------

STUB = r'''#!{py}
import json, os, pathlib, sys, time
d = pathlib.Path(os.environ["DOORBELL_STUB"])
a = sys.argv[1:]
resume = a[:2] == ["--bg", "--resume"]  # logged as ["resume", sid, line], so the "--bg" count stays the count of starts
with open(d / "calls.jsonl", "a") as f:
    f.write(json.dumps(["resume"] + a[2:] if resume else a) + "\n")
st = d / "agents.json"
rows = json.loads(st.read_text()) if st.exists() else []
if resume:
    with open(d / "received.txt", "ab") as f:
        f.write(a[3].encode())
    row = next((r for r in rows if r.get("sessionId") == a[2]), {})
    if "pid" in row:  # as the real one: a resume of an open session starts a copy
        print("note: session is already running in the background, so this started a copy as c0c0c0c0")
        st.write_text(json.dumps(rows + [dict(row, id="c0c0c0c0", state="working")]))
    elif row:
        slow = float(os.environ.get("DOORBELL_STUB_SLOW") or 0)  # as the real one: idle for some seconds, then busy, then done
        if row.get("state") == "stopped":
            row["pid"] = 99999999
        row.update(state="working", status="idle" if slow else "busy", **({"busy_at": time.time() + slow, "done_at": time.time() + 2 * slow} if slow else {}))
        st.write_text(json.dumps(rows))
elif a[:2] == ["agents", "--json"]:
    for r in rows:
        if r.get("busy_at") and r.get("state") == "working":
            r.update(state="done", status="idle") if time.time() > r["done_at"] else r.update(status="busy" if time.time() > r["busy_at"] else "idle")
            st.write_text(json.dumps(rows))
    print("some banner text\n" + (st.read_text() if st.exists() else "[]"))
elif a[:1] == ["--bg"]:
    st.write_text(json.dumps([{"id": "abcd1234", "name": a[2], "state": "working"}]))
    print("Started in the background. claude attach abcd1234")
elif a[:1] == ["stop"]:
    row = next((r for r in rows if r.get("id") == a[1] and "pid" in r), None)
    if row and row.get("state") == "working" and row.get("busy_at"):
        with open(d / "calls.jsonl", "a") as f:
            f.write(json.dumps(["killed", a[1]]) + "\n")
    if row:  # as the real one: the session stays in the list as stopped, with no program
        row.pop("pid")
        row.update(state="stopped", status="")
        st.write_text(json.dumps(rows))
        time.sleep(0.5)
    else:
        st.write_text("[]")
elif a[:1] == ["attach"]:
    print("attached to " + a[1], flush=True)
    while True:
        b = os.read(0, 4096)
        if not b:
            break
        with open(d / "received.txt", "ab") as f:
            f.write(b)
'''


def selftest(broken=None):
    global ip_ok, token_ok, sig_ok
    real_ip, real_token, real_sig = ip_ok, token_ok, sig_ok
    if broken == "sign":
        sig_ok = lambda key, sig, *parts: True  # noqa: E731
    if broken == "token":
        token_ok = lambda s, auth: True  # noqa: E731
    if broken == "ip":
        ip_ok = lambda s, ip: True  # noqa: E731
    tmp = pathlib.Path(tempfile.mkdtemp(prefix="doorbell-selftest-"))
    (tmp / "bin").mkdir()
    stub = tmp / "bin" / "claude"
    stub.write_text(STUB.replace("{py}", sys.executable))
    stub.chmod(0o755)
    if os.name == "nt":  # as in mcp/selftest.py: a .py fake found by PATHEXT, run by Python, never through cmd.exe
        (tmp / "bin" / "claude.py").write_text(STUB.replace("{py}", sys.executable), encoding="utf-8")
        os.environ["PATHEXT"] = os.environ.get("PATHEXT", "") + os.pathsep + ".PY"
    os.environ["DOORBELL_STUB"] = str(tmp)
    os.environ["PATH"] = f"{tmp / 'bin'}{os.pathsep}{os.environ.get('PATH', '')}"
    claude = find_claude()
    tok = "t" * 32
    surfaces = {
        "Test TV": {"name": "Test TV", "worker": "Test TV change", "project": str(tmp), "allow": ["127.0.0.1"],
                    "token": tok, "brief": "Handle the test notes.", "state": str(tmp / ".kit" / "worker-state.md")},
        "Far screen": {"name": "Far screen", "worker": "Far change", "project": str(tmp), "allow": ["10.9.9.9"],
                       "token": tok, "brief": "x", "state": str(tmp / "s.md")},
        "Paired TV": {"name": "Paired TV", "worker": "Paired change", "project": str(tmp), "pair": True, "brief": "x", "state": str(tmp / "p.md")},
    }
    window = 0.0 if broken == "window" else 2.0
    told = []
    bell = Bell(surfaces, claude, tmp / "doorbell.log", window=window, paired=tmp / "doorbell-paired.json", tell=told.append)
    srv = serve(bell, "127.0.0.1", 0)
    threading.Thread(target=srv.serve_forever, daemon=True).start()
    url = f"http://127.0.0.1:{srv.server_address[1]}"

    def post(body, token=tok, path="/ring", full=False):
        req = urllib.request.Request(url + path, json.dumps(body).encode(), method="POST",
                                     headers={"Authorization": f"Bearer {token}", "Content-Type": "application/json"})
        try:
            r = urllib.request.urlopen(req, timeout=5)
            return json.loads(r.read()) if full else r.status
        except urllib.error.HTTPError as e:
            return e.code

    def calls(kind):
        f = tmp / "calls.jsonl"
        rows = [json.loads(x) for x in f.read_text().splitlines()] if f.exists() else []
        return [r for r in rows if r[:1] == [kind]]

    def received():
        f = tmp / "received.txt"
        return f.read_bytes().decode(errors="replace") if f.exists() else ""

    def until(test, seconds):
        end = time.monotonic() + seconds
        while time.monotonic() < end and not test():
            time.sleep(0.1)
        return test()

    proj = tmp / "projects" / "-x"
    proj.mkdir(parents=True)
    os.environ["DOORBELL_PROJECTS"] = str(tmp / "projects")
    ask = {"type": "assistant", "message": {"stop_reason": "tool_use", "content": [{"type": "tool_use", "name": "Bash"}]}}
    end = {"type": "assistant", "message": {"stop_reason": "end_turn", "content": [{"type": "text", "text": "done"}]}}
    (proj / "s-idle.jsonl").write_text(json.dumps(ask) + "\n" + json.dumps({"type": "user", "message": {"content": [{"type": "tool_result"}]}})
                                       + "\n" + json.dumps(end) + "\n" + json.dumps({"type": "system", "subtype": "turn_duration"}) + "\n")
    (proj / "s-ask.jsonl").write_text(json.dumps(end) + "\n" + json.dumps(ask) + "\n")
    idle_w = {"id": "abcd1234", "sessionId": "s-idle", "state": "blocked"}
    resume = resume_mode()
    os.environ["TELIC_RESUME_WAIT"] = "0.3"  # short look-again wait for the resume rows
    globals()["RESUME_WAIT"] = 0.3
    globals()["RESUME_HEARD"] = 2  # the rows below change agents.json at once, so the busy state can be missed

    def log_count(word):
        return (tmp / "doorbell.log").read_text().count(word)

    def turn_ends(name="Test TV change"):  # the busy worker finishes its turn: blocked, transcript ends with end_turn
        (tmp / "agents.json").write_text(json.dumps([{**idle_w, "name": name}]))

    checks = []
    checks.append(("a surface's model goes to a new worker as --model; a missing value, or one that reads as an option, adds nothing",
                   model_args({"model": "opus"}) == ["--model", "opus"] and model_args({}) == []
                   and model_args({"model": "--dangerously-skip-permissions"}) == [] and model_args({"model": "a b"}) == []))
    health = json.loads(urllib.request.urlopen(url + "/health", timeout=5).read())
    checks.append(("GET /health answers with no token, and only ok and version",
                   health.get("ok") is True and set(health) == {"ok", "version"}))
    first = post({"surface": "Test TV", "count": 1})
    checks.append(("a good ring starts a worker once",
                   first == 202 and until(lambda: len(calls("--bg")) == 1, 15) and len(calls("--bg")) == 1))
    b = calls("--bg")[0] if calls("--bg") else []
    checks.append(("the start uses the worker name and the brief names the state file and its 30-line limit",
                   len(b) > 3 and b[1:3] == ["-n", "Test TV change"] and str(tmp / ".kit" / "worker-state.md") in b[3]
                   and "30 lines" in b[3] and "Handle the test notes." in b[3]))
    checks.append(("the brief tells the worker to read intent.md first and to ask in the app about out-of-scope or big changes",
                   len(b) > 3 and "Read intent.md first; out-of-scope or big changes ask in the app before building." in b[3]))
    second = post({"surface": "Test TV", "count": 2})
    time.sleep(0.5)
    checks.append(("a second ring inside the window does not start or send anything yet",
                   second == 202 and len(calls("--bg")) == 1 and not calls("attach") and not calls("resume") and log_count("is busy") == 0))
    if resume:  # a busy worker is queued, and gets nothing until its turn ends
        queued_ok = until(lambda: log_count("is busy") == 1, 20) and "2 new notes" not in received()
        turn_ends()
    checks.append(("after the window, the merged ring goes to the running worker as a message, not a second start",
                   until(lambda: "2 new notes are waiting on Test TV" in received(), 20) and len(calls("--bg")) == 1))
    if resume:
        checks.append(("resume path: a busy worker is queued, then sent as one resume call with the line, and nothing is typed in",
                       queued_ok and len(calls("resume")) == 1 and "2 new notes are waiting on Test TV" in calls("resume")[0][2]
                       and not calls("attach")))
    else:
        checks.append(("attach path: the line is typed in through attach, with no resume call",
                       bool(calls("attach")) and not calls("resume")))
    if resume:
        time.sleep(3)  # the ring above still looks if its worker is busy: those looks are not the refused rings
    before = len(calls("agents"))
    checks.append(("a wrong token gets 403", post({"surface": "Test TV", "count": 1}, token="wrong" * 8) == 403))
    checks.append(("an IP not in the allow list gets 403", post({"surface": "Far screen", "count": 1}) == 403))
    checks.append(("an unknown surface gets 403", post({"surface": "Nobody", "count": 1}) == 403))
    time.sleep(window + 1)
    checks.append(("a refused ring starts no action", len(calls("agents")) == before))
    checks.append(("the wait check: an ended turn is free, a pending tool waits, no transcript waits",
                   (worker_waits(idle_w) is False or broken == "idle") and worker_waits({**idle_w, "sessionId": "s-ask"})
                   and worker_waits({**idle_w, "sessionId": "none"})))
    if broken != "idle":
        (tmp / "agents.json").write_text(json.dumps([{**idle_w, "name": "Test TV change"}]))
        sent_before = received()
        post({"surface": "Test TV", "count": 3})
        checks.append(("a worker that ended its turn (blocked, end_turn) gets the ring typed in",
                       until(lambda: "3 new notes are waiting on Test TV" in received(), 20)))
        if resume:
            checks.append(("resume path: an ended-turn worker gets the ring as a resume call on its session",
                           until(lambda: any(r[1] == "s-idle" and "3 new notes" in r[2] for r in calls("resume")), 20)))
    if broken != "idle":
        rec = tmp / ".kit" / "worker-kit.json"
        checks.append(("a started worker is recorded with the kit version", json.loads(rec.read_text()) == {"id": "abcd1234", "version": version()}))
        rec.write_text(json.dumps({"id": "abcd1234", "version": "0.0.1"}))
        (tmp / "agents.json").write_text(json.dumps([{**idle_w, "name": "Test TV change"}]))
        starts = len(calls("--bg"))
        time.sleep(window + 0.5)
        post({"surface": "Test TV", "count": 1})
        checks.append(("an idle worker from an older kit is stopped and a fresh one starts",
                       until(lambda: len(calls("--bg")) == starts + 1 and json.loads(rec.read_text())["version"] == version(), 20)
                       and calls("stop") == [["stop", "abcd1234"]]))
        checks.append(("the wake line names thread replies and collect_notes", "replies in a note's thread" in received()))
        rec.write_text(json.dumps({"id": "abcd1234", "version": "0.0.1"}))
        (tmp / "agents.json").write_text(json.dumps([{"id": "abcd1234", "name": "Test TV change", "state": "working"}]))
        starts, stops, lines = len(calls("--bg")), len(calls("stop")), received().count("replies in a note's thread")
        time.sleep(window + 0.5)
        post({"surface": "Test TV", "count": 1})
        if resume:  # busy: queued first, then its turn ends and the line goes by resume
            until(lambda: log_count("is busy") == 2, 20)
            turn_ends()
        got = until(lambda: received().count("replies in a note's thread") > lines or len(calls("stop")) > stops, 20)
        checks.append(("a busy worker from an older kit is never stopped: it gets the line",
                       got and received().count("replies in a note's thread") > lines
                       and len(calls("--bg")) == starts and len(calls("stop")) == stops))
    (tmp / "agents.json").write_text(json.dumps([{"id": "abcd1234", "sessionId": "s-ask", "name": "Test TV change", "state": "blocked"}]))
    time.sleep(window + 0.5)
    sent_before = received()
    post({"surface": "Test TV", "count": 1})
    checks.append(("a worker that waits on a question gets nothing typed",
                   until(lambda: "held" in (tmp / "doorbell.log").read_text(), 15) and received() == sent_before))
    # A paired screen. Its rings are caught here, so these rows start no worker.
    rung, bell.ring = [], lambda s, count, ip: rung.append((s["name"], count))
    who = {"surface": "Paired TV", "device": "d" * 16}

    def hello():
        return post({**who, "n1": "a" * 32}, path="/hello", full=True)

    def signed(h, key, count=2, full=False, **more):
        return post({**who, "count": count, "n2": h["n2"], "sig": sign(key, "screen", h["n2"], count), **more}, full=full)
    post(who, path="/knock"), post(who, path="/knock")
    until(lambda: told, 5)
    checks.append(("a screen that is not approved: the person is told one time, and hello and ring get 403",
                   told == ["Paired TV"] and hello() == 403 and post({**who, "count": 1}) == 403 and not rung))
    key = save_pair(tmp / "doorbell-paired.json", "Paired TV", who["device"])
    h = hello()
    checks.append(("after the approval, the computer proves itself with the key", h["proof"] == sign(key, "computer", "a" * 32, h["n2"])))
    checks.append(("a signed ring goes through from any address, one time only", signed(h, key) == 202 and signed(h, key) == 403 and rung == [("Paired TV", 2)]))
    h = hello()
    checks.append(("the answer to a signed ring proves who took it", signed(h, key, full=True)["proof"] == sign(key, "taken", h["n2"])))
    checks.append(("a ring signed with another key gets 403", signed(hello(), "0" * 64) == 403))
    checks.append(("a signed ring with a changed count, another device, or an old-style token gets 403",
                   signed(hello(), key, sig=sign(key, "screen", "x", 2)) == 403 and signed(hello(), key, device="e" * 16) == 403 and post({"surface": "Paired TV", "count": 1}) == 403))
    mode = (tmp / "doorbell-paired.json").stat().st_mode & 0o777
    save_pair(tmp / "doorbell-paired.json", "Paired TV", None)
    checks.append(("taking the approval back stops the screen at once; only the owner can read the key file", hello() == 403 and (os.name == "nt" or mode == 0o600)))
    log = (tmp / "doorbell.log").read_text()
    checks.append(("the log has one line per ring and action, with no request text",
                   "started" in log and "sent" in log and "403" in log and "Handle the test notes" not in log))
    srv.shutdown()
    ip_ok, token_ok, sig_ok = real_ip, real_token, real_sig
    for what, ok in checks:
        print(("✔ PASS  " if ok else "✖ FAIL  ") + what)
    shutil.rmtree(tmp, ignore_errors=True)
    return dict(checks)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--config", default=str(DEFAULT_CONFIG))
    ap.add_argument("--selftest", action="store_true")
    ap.add_argument("--break", dest="brk", action="store_true")
    ap.add_argument("--pair", nargs=2, metavar=("SURFACE", "DEVICE"), help="after the person's yes: approve this screen and print its new key")
    ap.add_argument("--unpair", metavar="SURFACE", help="take the approval back")
    ap.add_argument("--ring", action="store_true", help=argparse.SUPPRESS)  # ring_apart starts this
    a = ap.parse_args()
    if a.ring:
        return ring_alone(*json.load(sys.stdin.buffer))
    if a.pair or a.unpair:
        name = a.pair[0] if a.pair else a.unpair
        if not load_config(a.config)[2].get(name, {}).get("pair"):
            sys.exit(f"✖ {name} is not a screen with \"pair\": true in {a.config}")
        key = save_pair(paired_file(a.config), name, a.pair[1] if a.pair else None)
        print(key or f"✔ {name} is not approved any more")
        return
    if a.selftest and a.brk:
        targets = {"token": "a wrong token gets 403", "ip": "an IP not in the allow list gets 403",
                   "sign": "a ring signed with another key gets 403",
                   "window": "a second ring inside the window does not start or send anything yet"}
        good = True
        for guard, check in targets.items():
            print(f"-- guard taken out: {guard}")
            failed = not selftest(guard)[check]
            print(("✔ PASS  " if failed else "✖ FAIL  ") + f"without the {guard} guard, '{check}' fails")
            good &= failed
        sys.exit(0 if good else 1)
    if a.selftest:
        sys.exit(0 if all(selftest().values()) else 1)
    bind, port, surfaces, log = load_config(a.config)
    bell = Bell(surfaces, find_claude(), os.path.expanduser(log) if log else DEFAULT_LOG, paired=paired_file(a.config))
    srv = serve(bell, bind, port)
    bell.log("-", "listen", f"{bind}:{port}, version {version()}, surfaces: {', '.join(surfaces)}")
    srv.serve_forever()


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):  # Windows consoles and pipes default to cp1252, which cannot print the check marks
        stream.reconfigure(encoding="utf-8")
    main()
