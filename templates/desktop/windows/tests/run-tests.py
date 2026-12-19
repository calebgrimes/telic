#!/usr/bin/env python3
"""Run the checks of the Windows desktop build (protocol/desktop.md section 11). Python 3.9+, standard library only.

  python templates/desktop/windows/tests/run-tests.py            build, run the unit cases, write a sample note, check it
  python templates/desktop/windows/tests/run-tests.py --no-build  skip the build (use build\\*.exe as they are)

Steps:
  1. build.cmd (the C# compiler that ships with Windows)
  2. TelicTests.exe: the ported unit cases (selector and id, routes, point key, wait, 2-display geometry, store)
  3. TelicDesktop.exe --write-sample <temp>: a note written by the Windows code, through the store code
  4. that note passes protocol/conformance.py (note schema, part schema and the rules R1 to R8)
  5. that note loads through the real MCP server (collect_notes with the desktop adapter), once, with a WORKING row
Exit code 0 when every step passes, 1 when one fails.
"""
import json
import os
import pathlib
import subprocess
import sys
import tempfile

HERE = pathlib.Path(__file__).resolve().parent
WIN = HERE.parent
REPO = WIN.parents[2]
sys.path.insert(0, str(REPO / "protocol"))
sys.path.insert(0, str(REPO / "mcp"))

fails = 0
if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")


def check(label, ok, detail=""):
    global fails
    print(("\u2714 PASS " if ok else "\u2716 FAIL ") + label + (("  " + detail) if detail and not ok else ""))
    fails += not ok


def run(cmd, **kw):
    kw.setdefault("env", None)
    return subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace", **kw)


def main(argv):
    if "--no-build" not in argv:
        b = run(["cmd", "/c", str(WIN / "build.cmd")], cwd=str(WIN))
        check("the app and the test program compile with zero errors", b.returncode == 0, b.stdout[-600:] + b.stderr[-600:])
        if b.returncode:
            return 1
    exe, tests = WIN / "build" / "TelicDesktop.exe", WIN / "build" / "TelicTests.exe"

    t = run([str(tests), str(REPO)])
    lines = [x for x in t.stdout.splitlines() if x.strip()]
    for x in lines:
        if "FAIL" in x:
            print(x)
    check("unit cases: " + (lines[-1] if lines else "no output"), t.returncode == 0 and bool(lines) and "0 failed" in lines[-1])

    tmp = pathlib.Path(tempfile.mkdtemp(prefix="telic-win-"))
    w = run([str(exe), "--write-sample", str(tmp / "store")])
    check("--write-sample writes a note", w.returncode == 0, w.stdout + w.stderr)
    notes_file = tmp / "store" / "surfaces" / "desktop" / ".kit" / "notes.json"
    check("the note file exists and no queue is left", notes_file.is_file() and json.loads(
        (tmp / "store" / "surfaces" / "desktop" / "queue.json").read_text(encoding="utf-8"))["notes"] == [])
    leftovers = [p.name for p in (tmp / "store").rglob("*.tmp")]
    check("no temp file is left behind by the atomic write", not leftovers, str(leftovers))
    if not notes_file.is_file():
        return 1
    env_notes = json.loads(notes_file.read_text(encoding="utf-8"))
    note = env_notes["notes"][0]

    import conformance
    ex = REPO / "protocol" / "examples" / "desktop"
    surface = json.loads((ex / "surface.json").read_text(encoding="utf-8"))
    asks = json.loads((ex / "asks.json").read_text(encoding="utf-8"))
    errs = conformance.check(surface, env_notes["notes"], asks)
    check("the Windows note passes conformance (note schema, part schema, R1 to R8)", not errs, "; ".join(errs[:3]))
    p = note["parts"][0]
    check("the note is a Windows note: uia selector, exe in state, box inside its viewport",
          p["selector"].startswith("uia:notepad.exe|") and p["state"]["bundle_id"] == "notepad.exe"
          and p["box"]["x"] + p["box"]["w"] <= p["box"]["viewport"]["w"] and p["box"]["y"] + p["box"]["h"] <= p["box"]["viewport"]["h"],
          json.dumps(p["box"]))

    # The note loads through the real server: the desktop adapter reads TELIC_DESKTOP_DIR.
    import selftest
    (tmp / "proj").mkdir()
    cfg = {"surfaces": [{"id": "desktop", "name": "Desktop", "adapter": "desktop", "worker": "Desktop change", "project": str(tmp / "proj")}]}
    (tmp / "surfaces.json").write_text(json.dumps(cfg), encoding="utf-8")
    env = dict(os.environ, TELIC_DESKTOP_DIR=str(tmp / "store"), PYTHONUTF8="1")
    c = selftest.Client([sys.executable, str(REPO / "mcp" / "server.py"), "--config", str(tmp / "surfaces.json")], env)
    try:
        c.rpc("initialize", {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "win-test", "version": "0"}})
        c.send({"jsonrpc": "2.0", "method": "notifications/initialized"})
        r1, bad1 = c.call("collect_notes", {"surface": "desktop"})
        r2, bad2 = c.call("collect_notes", {"surface": "desktop"})
        ledger = tmp / "store" / "surfaces" / "desktop" / "changes.md"
        rows = ledger.read_text(encoding="utf-8") if ledger.is_file() else ""
        check("collect_notes returns the Windows note once, with the part intact",
              not bad1 and not bad2 and [n["id"] for n in r1["notes"]] == [note["id"]] and r2["notes"] == []
              and r1["notes"][0]["parts"][0]["selector"] == p["selector"], json.dumps([r1, r2])[:300])
        check("the ledger gets a WORKING row for the note", "| %s |" % note["id"] in rows and "WORKING" in rows)
    finally:
        c.p.kill()
    print("\u2714 all steps passed" if not fails else "\u2716 %d step(s) failed" % fails)
    return 1 if fails else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
