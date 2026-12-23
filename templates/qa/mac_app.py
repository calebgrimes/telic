"""mac_app.py: start the real Mac app (Electron) with a temp HOME and test the loop end to end. Done means 0 FAIL.

Needs: npm install in electron/ (once), and Python with Playwright (pip install playwright).
Run:   python3 qa/mac_app.py        SHOTS=folder also saves screenshots (ask card and tour, light and dark).

It copies the app folder into a temp HOME, so nothing touches your real files, and puts a stub `claude` there that
only logs. Checks: the desktop shim (no gate, window buttons, a terminal through /usr/bin/script); Send now starts
one worker by name with the Mac brief; tools/ask.py --wait gets a choice and a typed answer through the page, with the
outline on the pointed part, the badge, and a notification; tools/app_drive.py cursor, mark and shot; the What's new
tour (nav bar, ring, arrow keys, Esc); live reload; and, if tools/mcp_server.py exists, Connect Claude (initialize,
tools/list, a read call, Allow changes off refuses, wrong token and web pages refused, .connect.json mode 600).
"""
import json, os, re, shutil, socket, stat, subprocess, sys, tempfile, time, urllib.error, urllib.request
from pathlib import Path
from playwright.sync_api import sync_playwright

APP = Path(__file__).resolve().parent.parent
ELECTRON = APP / "electron/node_modules/electron/dist/Electron.app/Contents/MacOS/Electron"
SHOTS = os.environ.get("SHOTS")
fails = []


def check(ok, what):
    print(("✔ PASS " if ok else "✖ FAIL ") + what)
    if not ok:
        fails.append(what)


def wait_for(f, secs, step=0.2):
    end = time.time() + secs
    while time.time() < end:
        try:
            v = f()
            if v:
                return v
        except Exception:
            pass
        time.sleep(step)
    return None


def free_port():
    s = socket.socket(); s.bind(("127.0.0.1", 0)); p = s.getsockname()[1]; s.close(); return p


def post(port, body, headers):
    req = urllib.request.Request(f"http://127.0.0.1:{port}/call", data=json.dumps(body).encode(), headers={"Content-Type": "application/json", **headers}, method="POST")
    try:
        with urllib.request.build_opener(urllib.request.ProxyHandler({})).open(req, timeout=10) as r:
            return r.status
    except urllib.error.HTTPError as e:
        return e.code


def mcp(env, server, msgs):
    """Run the MCP server once over stdio with these messages; return the answers by id."""
    lines = "".join(json.dumps(m) + "\n" for m in msgs)
    r = subprocess.run([sys.executable, str(server)], input=lines, env=env, capture_output=True, text=True, timeout=120)
    return {o["id"]: o for o in (json.loads(l) for l in r.stdout.splitlines() if l.strip())}


def main():
    if not ELECTRON.exists():
        check(False, f"Electron is installed (run npm install in {APP / 'electron'})"); return
    app_dir = re.search(r'const APP_DIR = "(.*?)";', (APP / "index.html").read_text()).group(1)
    name = re.search(r'const APP_NAME = "(.*?)";', (APP / "index.html").read_text()).group(1)
    tmp = Path(tempfile.mkdtemp(prefix="mac-app-")).resolve()
    home = tmp / "home"
    # The page and the tools find the app folder from APP_DIR (~/...), so the copy goes to the same place under the temp HOME.
    copy = home / app_dir[2:] if app_dir.startswith("~/") else APP
    if copy != APP:
        shutil.copytree(APP, copy, ignore=shutil.ignore_patterns("node_modules", ".git", ".claude", "ask", ".connect.json"))
    (home / ".local/bin").mkdir(parents=True)
    stub = home / ".local/bin/claude"
    stub.write_text('#!/bin/sh\nprintf "%s\\n" "$*" >> "$HOME/claude.log"\ncase "$*" in *agents*) echo "[]";; *--bg*) echo "Started. claude attach abcd1234";; esac\n')
    stub.chmod(0o755)
    sb = home / "stubbin"; sb.mkdir()
    port = free_port()
    env = {**os.environ, "HOME": str(home), "APP_DEBUG_PORT": str(port), "APP_USER_DATA": str(tmp / "profile"), "APP_NO_FOCUS": "1", "APP_STUB_BIN": str(sb)}
    tool = lambda script, *a, timeout=60: subprocess.run([sys.executable, str(copy / "tools" / script), *a], env=env, capture_output=True, text=True, timeout=timeout)
    log = open(tmp / "electron.log", "w")
    proc = subprocess.Popen([str(ELECTRON), str(copy / "electron")], env=env, stdout=log, stderr=subprocess.STDOUT)
    try:
        ok = wait_for(lambda: urllib.request.urlopen(f"http://127.0.0.1:{port}/json/version", timeout=1).status == 200, 30)
        check(bool(ok), f"the Mac app starts with its debug port on 127.0.0.1:{port}")
        if not ok:
            return
        with sync_playwright() as pw:
            br = pw.chromium.connect_over_cdp(f"http://127.0.0.1:{port}")
            pg = wait_for(lambda: next(p for c in br.contexts for p in c.pages if p.url.startswith("file:")), 15)
            errs = []; pg.on("pageerror", lambda e: errs.append(str(e)))
            pg.evaluate("location.hash = 'qa'"); pg.reload(); pg.wait_for_function("window.__app && window.__app.askDir", timeout=15000)
            vis = lambda sel: pg.evaluate("s => { const e = document.querySelector(s); if (!e) return false; const r = e.getBoundingClientRect(); return r.width > 0 && r.height > 0; }", sel)
            txt = lambda sel: pg.evaluate("s => (document.querySelector(s) || {}).innerText || ''", sel)

            # 1. the desktop shim
            check(vis("#app") and not vis("#gate") and pg.evaluate("window.claude.isMacApp === true"), "the page runs past the gate with the desktop shim (window.claude.isMacApp)")
            check(vis("#winBtns") and not pg.evaluate("document.getElementById('bar').classList.contains('inset')"), "the frameless window shows its own close, minimize, and full-screen buttons")
            pg.click("#winMin"); pg.click("#winFs")
            wl = wait_for(lambda: "fullscreen" in (sb / "win.log").read_text() and (sb / "win.log").read_text(), 5) or ""
            fs_on = wait_for(lambda: pg.evaluate("document.getElementById('winFs').getAttribute('aria-pressed')") == "true", 5)
            check("minimize" in wl and "fullscreen" in wl and bool(fs_on), f"the window buttons reach the main process, and full screen comes back to the page ({wl.split()})")
            out = pg.evaluate("""window.claude.use('desktop').then((d) => new Promise((res) => { let s = ''; const p = d.pty.spawn('/bin/echo', ['pty-ok']); p.onData((c) => { s += c; }); p.onExit(() => res(s)); setTimeout(() => res(s), 5000); }))""")
            check("pty-ok" in out, f"a terminal runs through /usr/bin/script ({out.strip()[:40]!r})")

            # 2. The waiting notes: Send now starts one worker by name, with the Mac brief
            pg.click("#pointBtn"); pg.click("#starter h2"); pg.fill("#pop-text", "Make the title bigger"); pg.click("#pop-go"); pg.keyboard.press("Escape")
            pg.click("#qSend"); pg.click("#rqNow")
            cl = wait_for(lambda: "--bg" in (home / "claude.log").read_text() and (home / "claude.log").read_text(), 10) or ""
            check(f"--bg -n {name} change" in cl and "Do not publish anything" in cl and "tools/ask.py ask" in cl, "Send now starts one change worker by name, with the Mac brief (no publish, ask in the app)")

            # 3. Claude asks: a choice answer comes back to ask.py --wait
            q1 = "Should the Requests button move to the left side of the top bar?"
            w = subprocess.Popen([sys.executable, str(copy / "tools/ask.py"), "ask", q1, "--point", "#reqBtn", "--choices", "Move it|Keep it", "--row", "1", "--wait", "30"], env=env, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
            shown = wait_for(lambda: vis("#askPanel") and q1 in txt("#askPanel"), 8)
            check(bool(shown), "the question shows in the Claude asks card within the 1 s poll")
            mk = pg.evaluate("""() => { const t = document.querySelector('#reqBtn').getBoundingClientRect(), m = [...document.querySelectorAll('.claude-mark')].pop();
                if (!m) return null; const r = m.getBoundingClientRect(); return { dx: Math.abs(r.left - t.left), dy: Math.abs(r.top - t.top), label: m.textContent }; }""")
            check(bool(mk) and mk["dx"] <= 6 and mk["dy"] <= 6 and "◆" in mk["label"], f"the dashed outline and label sit on the pointed part #reqBtn ({mk})")
            check(txt("#askBadge").strip() == "1", "the header badge counts 1 open question")
            note = wait_for(lambda: (sb / "notify.log").read_text(), 5) or ""
            check(q1 in note, "a notification goes out while the window has no focus (stub)")
            if SHOTS:
                os.makedirs(SHOTS, exist_ok=True)
                for scheme in ("light", "dark"):
                    pg.emulate_media(color_scheme=scheme); pg.click(".askpt"); pg.wait_for_timeout(300)
                    pg.screenshot(path=f"{SHOTS}/mac-ask-{scheme}.png")
                pg.emulate_media(color_scheme=None)
            pg.click("#askList .askc >> text=Move it")
            try:
                o, e = w.communicate(timeout=20)
            except subprocess.TimeoutExpired:
                w.kill(); o, e = w.communicate()
            check(w.returncode == 0 and o.strip() == "Move it", f"ask.py --wait prints the answer clicked in the app ({w.returncode}, {o.strip()!r}) {e[-200:]}")
            check(wait_for(lambda: not vis("#askBadge"), 3) is not None, "the badge goes away when no question is open")

            # 4. a typed answer
            q2 = "What should the empty list say before you add your first item?"
            w = subprocess.Popen([sys.executable, str(copy / "tools/ask.py"), "ask", q2, "--wait", "30"], env=env, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
            box = wait_for(lambda: pg.evaluate("q => { const l = [...document.querySelectorAll('#askList [data-q]')].find((x) => x.textContent.includes(q)); return l && l.dataset.q; }", q2), 8)
            if box:
                pg.fill(f'#askList [data-q="{box}"] .askt', "Nothing here yet"); pg.click(f'#askList [data-q="{box}"] button[type=submit]')
            try:
                o, e = w.communicate(timeout=20)
            except subprocess.TimeoutExpired:
                w.kill(); o, e = w.communicate()
            check(o.strip() == "Nothing here yet", f"a typed answer comes back to ask.py --wait ({o.strip()!r})")
            r = tool("ask.py", "ask", " ".join(["word"] * 26))
            check(r.returncode != 0, "ask.py refuses a question of more than 25 words")

            # 5. Claude's pointer and app_drive.py
            r = tool("app_drive.py", "--port", str(port), "cursor", "#gearBtn")
            cur = pg.evaluate("""() => { const c = document.getElementById('claude-cursor'), g = document.querySelector('#gearBtn').getBoundingClientRect();
                return { x: +c.dataset.x, y: +c.dataset.y, gx: g.left + g.width / 2, gy: g.top + g.height / 2, op: c.style.opacity }; }""")
            check(r.returncode == 0 and abs(cur["x"] - cur["gx"]) < 2 and abs(cur["y"] - cur["gy"]) < 2 and cur["op"] == "1", f"app_drive.py cursor glides Claude's arrow to #gearBtn ({cur}) {r.stderr[-200:]}")
            r = tool("app_drive.py", "--port", str(port), "mark", "#pointBtn", "Here", "--secs", "3")
            check(r.returncode == 0 and pg.evaluate("[...document.querySelectorAll('.claude-mark')].some((e) => e.textContent.includes('Here'))"), "app_drive.py mark outlines a part with a label")
            r = tool("app_drive.py", "--port", str(port), "shot", str(tmp / "shot.png"))
            check(r.returncode == 0 and (tmp / "shot.png").stat().st_size > 1000, "app_drive.py shot saves a screenshot of the window")

            # 6. the What's new tour
            pg.evaluate("window.__app.guide.start({ items: window.__app.guide.newest() })"); pg.wait_for_timeout(1200)
            n = pg.evaluate("window.__app.guide.state().n")
            ring = pg.evaluate("""() => { const a = document.getElementById('gdRing').getBoundingClientRect(), t = document.getElementById('pointBtn').getBoundingClientRect();
                return a.left <= t.left && a.top <= t.top && a.right >= t.right && a.bottom >= t.bottom; }""")
            check(vis("#gdNav") and txt("#gdTag").startswith(f"v1 · 1 of {n}") and ring, f"the tour shows the nav bar ({txt('#gdTag')!r}) and the ring around the first part")
            nav0 = pg.evaluate("JSON.stringify(document.getElementById('gdNav').getBoundingClientRect())")
            if SHOTS:
                for scheme in ("light", "dark"):
                    pg.emulate_media(color_scheme=scheme); pg.wait_for_timeout(300); pg.screenshot(path=f"{SHOTS}/mac-tour-{scheme}.png")
                pg.emulate_media(color_scheme=None)
            pg.keyboard.press("ArrowRight"); pg.wait_for_timeout(400)
            check(txt("#gdTag").startswith(f"v1 · 2 of {n}") and pg.evaluate("JSON.stringify(document.getElementById('gdNav').getBoundingClientRect())") == nav0, "→ goes to step 2, and the nav bar stays in one place")
            pg.keyboard.press("Escape")
            check(not vis("#gdNav") and not vis("#gdRing"), "Esc ends the tour")

            # 7. Connect Claude (only when the app has tools/mcp_server.py)
            server = copy / "tools/mcp_server.py"
            if server.exists():
                cf = copy / ".connect.json"
                c = wait_for(lambda: json.loads(cf.read_text()), 10) or {}
                check(bool(c) and stat.S_IMODE(cf.stat().st_mode) == 0o600, "the app writes .connect.json with mode 600")
                res = mcp(env, server, [{"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {}}, {"jsonrpc": "2.0", "method": "notifications/initialized"},
                                        {"jsonrpc": "2.0", "id": 2, "method": "tools/list"},
                                        {"jsonrpc": "2.0", "id": 3, "method": "tools/call", "params": {"name": "app_status", "arguments": {}}},
                                        {"jsonrpc": "2.0", "id": 4, "method": "tools/call", "params": {"name": "show", "arguments": {"selector": "#reqBtn"}}}])
                names = {t["name"] for t in res.get(2, {}).get("result", {}).get("tools", [])}
                check(res.get(1, {}).get("result", {}).get("serverInfo") and {"app_status", "get_requests", "show", "ask_user", "app_call"} <= names, f"MCP initialize and tools/list ({sorted(names)})")
                st = json.loads(res[3]["result"]["content"][0]["text"]) if 3 in res else {}
                check(st.get("running") is True and st.get("allow_changes") is False and any(t["name"] == "list_states" for t in st.get("app_tools", [])), f"a read call reaches the running app (app_status: running, Allow changes off, app tools listed)")
                check(res.get(4, {}).get("result", {}).get("isError") is True, "with Allow changes off, the act tool show is refused")
                check(post(c.get("port"), {"tool": "app_status"}, {"X-App-Token": "0" * 64}) == 403, "a wrong token is refused (403)")
                check(post(c.get("port"), {"tool": "app_status"}, {"X-App-Token": c.get("token", ""), "Origin": "https://example.com"}) == 403, "a call from a web page (Origin header) is refused (403)")
                pg.evaluate("window.__app.connect.open(true)"); pg.check("#cnAllow")
                res = mcp(env, server, [{"jsonrpc": "2.0", "id": 5, "method": "tools/call", "params": {"name": "show", "arguments": {"selector": "#reqBtn", "label": "This one"}}},
                                        {"jsonrpc": "2.0", "id": 6, "method": "tools/call", "params": {"name": "app_call", "arguments": {"tool": "list_states"}}}])
                check(res.get(5, {}).get("result", {}).get("isError") is False and res.get(6, {}).get("result", {}).get("isError") is False, "with Allow changes on, show and app_call work")
                check("✔ CONNECTED" in txt("#cnState"), "the Connect Claude panel shows ✔ CONNECTED")
                if SHOTS:
                    pg.screenshot(path=f"{SHOTS}/mac-connect.png")
                pg.evaluate("window.__app.connect.open(false)")

            # 8. live reload: a new index.html on disk reloads the window
            pg.evaluate("window.__before = 1")
            page = copy / "index.html"; page.write_text(page.read_text() + "\n")
            check(bool(wait_for(lambda: pg.evaluate("window.__before === undefined && !!window.__app"), 10)), "the window reloads when index.html changes")
            check(not errs, f"no page errors {errs[:3]}")
    finally:
        proc.terminate()
        try:
            proc.wait(10)
        except subprocess.TimeoutExpired:
            proc.kill()
        shutil.rmtree(tmp, ignore_errors=True)


main()
print(f"{'✔' if not fails else '✖'} {len(fails)} FAIL")
sys.exit(1 if fails else 0)
