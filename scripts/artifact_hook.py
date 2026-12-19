#!/usr/bin/env python3
"""PostToolUse hook: every published artifact gets the minimized feedback loop.

  (Claude Code runs it; the tool call arrives as JSON on stdin)
  python3 scripts/artifact_hook.py --selftest [--break]

It watches the artifact publish tools. If the page it just published has no current feedback-loop block and did not opt out,
it tells Claude how to add the block and publish once more. Otherwise it prints nothing. It never blocks: exit 0 always,
errors go to stderr. Standard library only. Turn it off: remove the PostToolUse entry from hooks/hooks.json, or disable the plugin.
"""
import json, os, sys, tempfile
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import embed_feedback as ef

HERE = os.path.dirname(os.path.abspath(__file__))
TOOLS = {"publish_files", "publish_version", "edit_version"}
OFF_HOW = 'To skip a page on purpose, put <meta name="telic" content="off"> in its <head>.'
CAPS = 'Declare the capabilities as the feedback-controls skill says (call read_declaration first and keep what is there, such as desktop): {"comments": {}, "sample": {}, "artifact": {}}. comments lets a Point click open the comment box where the viewer presses Send to Claude; sample and artifact add the quick path, where Haiku makes a small change and the page publishes it. If the artifact already has {"comments": {"composer_only": true}}, use {"comments": {"composer_only": false}} in place of {"comments": {}}: the server refuses a plain {} over a stored composer_only. A quick change makes the live artifact newer than any local copy: read the live artifact before you publish this page again.'


def tool_kind(name):
    n = str(name or "")
    short = n.rsplit("__", 1)[-1]
    return short if short in TOOLS and n.startswith("mcp__") and "artifacts" in n else ("artifact" if n == "Artifact" else None)


def read(path):
    try:
        with open(os.path.expanduser(path), encoding="utf-8") as f:
            return f.read()
    except (OSError, UnicodeDecodeError) as e:
        print(f"artifact_hook: cannot read {path}: {e}", file=sys.stderr)
        return None


def need(html, how, path=None):
    s = ef.state(html)
    if s in ("current", "off", "full"):  # full: the app template or Site Review has the whole loop already
        return None
    cmd = f'python3 "{os.path.join(HERE, "embed_feedback.py")}"'
    key = ef.point_key(os.environ.get("CLAUDE_PLUGIN_OPTION_POINT_KEY"))  # the plugin setting reaches hooks only, so the hook passes it on
    if key and key != ef.POINT_KEY_DEFAULT:
        cmd += f" --point-key {key}"
    what = "has an old feedback-loop block" if s in ("old", "broken") else "has no feedback loop"
    run = f'Run: {cmd} "{path}".' if path else f"First save the page text to a file. Then run: {cmd} <that file>."
    last = "Publish the same artifact again, once, with publish_files and that file as index.html (same slug)."
    return (f"The page you just published {what}. Every artifact gets the loop (a small button that opens the feedback bar). {run} "
            f"{last} {CAPS} {OFF_HOW}")


def decide(data):
    """Return the text for Claude, or None. Never raises on odd input."""
    kind = tool_kind(data.get("tool_name"))
    if not kind:
        return None
    resp = data.get("tool_response")
    if isinstance(resp, dict) and (resp.get("is_error") or resp.get("isError")):
        return None
    ti = data.get("tool_input") or {}
    if not isinstance(ti, dict):
        return None
    if kind == "edit_version":  # the whole page is not visible: act only when an edit took the marker out
        for e in ti.get("edits") or []:
            if isinstance(e, dict) and ef.MARK.search(str(e.get("old_text", ""))) and not ef.MARK.search(str(e.get("new_text", ""))):
                return ("This edit removed the feedback-loop block from the page. If that was a mistake: read the artifact, save its page to a file, run "
                        f'python3 "{os.path.join(HERE, "embed_feedback.py")}" <that file>, and publish it again once. {OFF_HOW}')
        return None
    if kind == "publish_files":
        files = [f for f in ti.get("files") or [] if isinstance(f, dict)]
        page = next((f for f in files if f.get("as") == "index.html"), None)
        if not page:
            return ("This publish has no index.html. If the artifact is made from a type (a deck or a doc), it cannot take the feedback loop, so it is skipped. "
                    "Say nothing about this unless the person asks.") if files else None
        if not page.get("path"):
            return None
        html = read(page["path"])
        return None if html is None else need(html, "file", page["path"])
    html = ti.get("content") if kind == "publish_version" else (ti.get("content") or ti.get("html"))
    if kind == "artifact" and not html and ti.get("path"):
        html = read(ti["path"])
        return None if html is None else need(html, "file", ti["path"])
    return need(html, "content") if isinstance(html, str) and html.strip() else None


def main():
    try:
        data = json.load(sys.stdin)
        text = decide(data) if isinstance(data, dict) else None
        if text:
            print(json.dumps({"hookSpecificOutput": {"hookEventName": "PostToolUse", "additionalContext": text}}))
    except (Exception, SystemExit) as e:  # never block a publish (SystemExit: a damaged template)
        print(f"artifact_hook: {e}", file=sys.stderr)
    return 0


def rows():
    import subprocess, time
    out = []
    row = lambda name, ok: out.append((name, bool(ok)))
    d = tempfile.mkdtemp()
    page = "<!doctype html><title>T</title><body><h1>Hi</h1></body>"
    cur, _ = ef.embed(page)
    old = cur.replace("embed v" + ef.current_version() + " -->", "embed v0 -->")
    off = page.replace("<title>", '<meta name="telic" content="off"><title>')
    def f(name, html):
        p = os.path.join(d, name); open(p, "w").write(html); return p
    pf = lambda p: {"tool_name": "mcp__claude-artifacts__publish_files", "tool_input": {"files": [{"as": "index.html", "path": p}]}, "tool_response": {}}
    pv = lambda c: {"tool_name": "mcp__claude-artifacts__publish_version", "tool_input": {"content": c}, "tool_response": {}}
    r = decide(pf(f("a.html", page)))
    row("publish_files, page without the loop: Claude is told to run embed_feedback.py on that path", r and "embed_feedback.py" in r and os.path.join(d, "a.html") in r and "publish_files" in r)
    row("the message names the comments capability and the opt-out line", r and '{"comments": {}, "sample": {}, "artifact": {}}' in r and '{"composer_only": false}' in r and 'content="off"' in r)
    row("publish_files, page with the current loop: silent", decide(pf(f("b.html", cur))) is None)
    row("publish_files, page that opted out: silent", decide(pf(f("c.html", off))) is None)
    r = decide(pf(f("d.html", old)))
    full = page.replace("<body>", '<body><button id="pointBtn"></button>')
    row("publish_files, page with the full app loop (pointBtn): silent", decide(pf(f("f.html", full))) is None)
    row("publish_files, old block: Claude is told it is old", r and "old feedback-loop block" in r)
    r = decide(pv(page))
    row("publish_version, page without the loop: Claude is told to save the page to a file first", r and "save the page text to a file" in r)
    row("publish_version, page with the loop or opted out: silent", decide(pv(cur)) is None and decide(pv(off)) is None)
    ev = lambda o, n: {"tool_name": "mcp__claude-artifacts__edit_version", "tool_input": {"edits": [{"old_text": o, "new_text": n}]}, "tool_response": {}}
    row("edit_version that does not touch the marker: silent", decide(ev("a", "b")) is None)
    r = decide(ev("x <!-- telic:embed v1 --> y", "x y"))
    row("edit_version that removes the marker: Claude is told", r and "removed the feedback-loop block" in r)
    row("a tool that is not an artifact publish tool: silent", decide({"tool_name": "Bash", "tool_input": {"content": page}}) is None)
    r = decide({"tool_name": "mcp__claude-artifacts__publish_files", "tool_input": {"files": [{"as": "deck.json", "path": "/x"}]}})
    row("publish_files with no index.html (a type): the note says it is skipped", r and "made from a type" in r)
    row("a failed publish (is_error): silent", decide({**pf(f("e.html", page)), "tool_response": {"is_error": True}}) is None)
    row("a path that cannot be read: silent", decide(pf(os.path.join(d, "missing.html"))) is None)
    row("the tool named Artifact with content is checked too", (decide({"tool_name": "Artifact", "tool_input": {"content": page}}) or "").startswith("The page you just published"))
    t0 = time.time()
    p1 = subprocess.run([sys.executable, __file__], input=json.dumps(pf(f("g.html", page))), capture_output=True, text=True)
    el = time.time() - t0
    j = json.loads(p1.stdout or "{}")
    row("as a process: exit 0, valid hookSpecificOutput JSON, and under 1 s", p1.returncode == 0 and j.get("hookSpecificOutput", {}).get("hookEventName") == "PostToolUse" and "additionalContext" in j["hookSpecificOutput"] and el < 1)
    p2 = subprocess.run([sys.executable, __file__], input="not json {", capture_output=True, text=True)
    row("bad input: exit 0, nothing on stdout, the error on stderr", p2.returncode == 0 and not p2.stdout and "artifact_hook" in p2.stderr)
    import io, contextlib
    bad_t = os.path.join(d, "bad-template.html"); open(bad_t, "w").write("<!-- telic:embed v1 --><div></div>")
    keep = (ef.TEMPLATE, sys.stdin); ef.TEMPLATE = type(ef.TEMPLATE)(bad_t); sys.stdin = io.StringIO(json.dumps(pf(f("i.html", cur))))
    so, se = io.StringIO(), io.StringIO()
    try:
        with contextlib.redirect_stdout(so), contextlib.redirect_stderr(se): rc = main()
    except BaseException: rc = "raised"
    finally: ef.TEMPLATE, sys.stdin = keep
    row("a damaged template (SystemExit) still gives exit 0, no output, and the error on stderr", rc == 0 and not so.getvalue() and "artifact_hook" in se.getvalue())
    p3 = subprocess.run([sys.executable, __file__], input=json.dumps(pf(f("h.html", cur))), capture_output=True, text=True)
    row("as a process, page with the loop: exit 0 and no output", p3.returncode == 0 and not p3.stdout)
    return out


def selftest(brk):
    if not brk:
        res = rows()
        for n, ok in res: print(("✔ PASS " if ok else "✖ FAIL ") + n)
        bad = [n for n, ok in res if not ok]
        print(f"{'✖' if bad else '✔'} {len(res) - len(bad)} PASS, {len(bad)} FAIL")
        return 1 if bad else 0
    real_need, real_state, real_kind = need, ef.state, tool_kind
    breaks = [("need never speaks", {"need": lambda *a: None}, "publish_files, page without the loop: Claude is told to run embed_feedback.py on that path"),
              ("need always speaks", {"need": lambda html, how, path=None: "x"}, "publish_files, page with the current loop: silent"),
              ("opt-out ignored", {"ef.state": lambda h: "current" if ef.MARK.search(h) else "none"}, "publish_files, page that opted out: silent"),
              ("an old block counts as current", {"ef.state": lambda h: "current" if ef.MARK.search(h) else ("off" if ef.opted_out(h) else "none")}, "publish_files, old block: Claude is told it is old"),
              ("the full loop is not seen", {"ef.FULL": __import__("re").compile(r"(?!x)x")}, "publish_files, page with the full app loop (pointBtn): silent"),
              ("SystemExit gets out", {"main_catch": True}, "a damaged template (SystemExit) still gives exit 0, no output, and the error on stderr"),
              ("any tool matches", {"tool_kind": lambda n: "publish_version"}, "a tool that is not an artifact publish tool: silent"),
              ("main lets an error out", {"main_raise": True}, "bad input: exit 0, nothing on stdout, the error on stderr")]
    bad = 0
    for what, patch, name in breaks:
        g = globals(); old = {}
        for k, v in patch.items():
            if k in ("main_raise", "main_catch"): continue
            if k.startswith("ef."): old[k] = getattr(ef, k[3:]); setattr(ef, k[3:], v)
            else: old[k] = g[k]; g[k] = v
        env = {}
        try:
            if patch.get("main_catch"):
                old_main = g["main"]
                def narrow():
                    try:
                        data = json.load(sys.stdin); text = decide(data) if isinstance(data, dict) else None
                        if text: print(json.dumps({"hookSpecificOutput": {"hookEventName": "PostToolUse", "additionalContext": text}}))
                    except Exception as e:
                        print(f"artifact_hook: {e}", file=sys.stderr)
                    return 0
                g["main"] = narrow
                try: res = dict(rows())
                finally: g["main"] = old_main
                ok = res.get(name) is False
            elif patch.get("main_raise"):  # the process must not exit 0 on bad input if the guard is gone: model it by running a copy without the try
                src = open(__file__).read().replace("    except (Exception, SystemExit) as e:  # never block a publish (SystemExit: a damaged template)\n        print(f\"artifact_hook: {e}\", file=sys.stderr)\n", "    except KeyboardInterrupt:\n        pass\n")
                fp = os.path.join(tempfile.mkdtemp(), "artifact_hook.py"); open(fp, "w").write(src)
                import subprocess
                p = subprocess.run([sys.executable, fp], input="not json {", capture_output=True, text=True, cwd=HERE, env={**os.environ, "PYTHONPATH": HERE})
                ok = not (p.returncode == 0 and not p.stdout and "artifact_hook" in p.stderr)
            else:
                res = dict(rows()); ok = res.get(name) is False
        except Exception:
            ok = True
        finally:
            for k, v in old.items():
                if k.startswith("ef."): setattr(ef, k[3:], v)
                else: g[k] = v
        bad += not ok
        print(f"{'✔ PASS' if ok else '✖ FAIL'} break \"{what}\" makes \"{name}\" fail")
    print(f"{'✖' if bad else '✔'} {len(breaks) - bad} PASS, {bad} FAIL")
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(selftest("--break" in sys.argv) if "--selftest" in sys.argv else main())
