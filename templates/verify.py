"""Checks for {{APP_NAME}}. Run: python3 verify.py   Add --selftest to prove each check can fail.

Done means 0 FAIL. Each page check has a "break" that damages a copy of the page;
--selftest runs every check on its broken copy and expects that check to fail.
FILE_CHECKS do the same for the Mac app files (electron/, tools/), when the app has them.
Add one check (with its break) for each new feature the app gets.
"""
import json, os, re, subprocess, sys, tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
APP_DIR = "{{APP_DIR}}"
results = []


def mark(ok, name, why=""):
    results.append(ok)
    print(("✔ PASS " if ok else "✖ FAIL ") + name + (f"  ({why})" if why and not ok else ""))


def node(code):
    r = subprocess.run(["node", "-e", code], capture_output=True, text=True)
    return (r.stdout + r.stderr).strip()


def script(html):
    m = re.search(r'<script type="module">(.*?)</script>', html, re.S)
    return m.group(1) if m else ""


def block(js, start, end):
    """The text of one function or block, from its first line up to (not including) the end marker."""
    i = js.find(start)
    j = js.find(end, i + 1) if i >= 0 else -1
    return js[i:j] if i >= 0 and j > i else ""


# ---- page checks: (name, check(html) -> (ok, why), break(html) -> broken html) ----

def c_parses(html):
    js = script(html)
    if not js:
        return False, "no module script"
    with tempfile.NamedTemporaryFile("w", suffix=".mjs", delete=False) as f:
        f.write(js)
    r = subprocess.run(["node", "--check", f.name], capture_output=True, text=True)
    return r.returncode == 0, r.stderr.strip()[:200]


def c_manifest(html):
    m = re.search(r'id="claude-artifacts-manifest">(.*?)</script>', html, re.S)
    try:
        perms = json.loads(m.group(1))["permissions"]
        return "full-access" in perms, str(perms)
    except Exception as e:
        return False, str(e)


def c_placeholders(html):
    left = sorted(set(re.findall(r"\{\{[A-Z_]+\}\}", html)))
    return not left, ", ".join(left)


def c_title(html):
    m = re.search(r"<title>(.*?)</title>", html)
    return bool(m and m.group(1).strip()), "empty or missing <title> (it is the app's name)"


def c_no_markup(html):
    # shortcut: a line is allowed only if it writes the kit's own fixed MARKS icons; upgrade if icons move elsewhere
    bad = re.findall(r"innerHTML|outerHTML|insertAdjacentHTML|document\.write", "\n".join(l for l in script(html).splitlines() if "MARKS[" not in l))
    return not bad, ", ".join(bad)


def c_gate(html):
    js = script(html)
    ok = "install.state(" in js and "install.request(" in js and "permissions.request(" in js and "D?.fs" in js
    return ok, "the desktop gate, install button, or permission ask is missing"


DEMO_OK = "const demoOk = (d) => d == null || (Array.isArray(d) && d.every((s) => s && Object.keys(s).length && Object.keys(s).every((k) => ['move', 'ripple', 'say', 'wait'].includes(k))));"


def c_whats_new(html):
    m = re.search(r"const WHATS_NEW = (\[.*?\n\]);", script(html), re.S)
    out = node(DEMO_OK + "const W = " + (m.group(1) if m else "[]") +
               "; const n = W[0]; console.log(n && n.v > 0 && n.items.length > 0 && W.every((w, i) => !i || w.v < W[i - 1].v) && n.items.every((i) => i.sel && i.title && i.text && demoOk(i.demo)) ? 'OK' : 'BAD')")
    return out == "OK", "the newest entry needs items with sel, title, text; demo steps only move, ripple, say, wait; versions newest first: " + out[:160]


def c_guide(html):
    m = re.search(r"const GUIDE = (\[.*?\n\]);", script(html), re.S)
    out = node("const G = " + (m.group(1) if m else "[]") +
               "; console.log(G.length > 0 && G.every((c) => c.id && c.title && c.steps.length && c.steps.every((s) => s.sel && s.title && s.text)) ? 'OK' : 'BAD')")
    return out == "OK", "every GUIDE chapter needs an id, a title, and steps with sel, title, text: " + out[:120]


def c_tour(html):
    js = script(html)
    ids = ["gdNav", "gdRing", "gdCard", "gdPrev", "gdNext", "gdClose", "gdShow", "gdList", "gdGuide", "gdBadge", "gdRipple"]
    miss = [i for i in ids if f'id="{i}"' not in html]
    keys = all(k in js for k in ['e.key === "ArrowLeft"', 'e.key === "ArrowRight"', 'e.key === "Escape"', 'e.key === "?"'])
    return not miss and keys and "function gdListOpen(" in js and "gdAuto()" in js, f"tour parts missing: {miss}, keys ok: {keys}"


def c_reduced_motion(html):
    m = re.search(r"@media \(prefers-reduced-motion: reduce\) \{(.*?)\n\}", html, re.S)
    ok = bool(m) and "#gdRing" in m.group(1) and "animation: none" in m.group(1) and "gdRM()" in script(html)
    return ok, "reduced motion must stop the ring pulse and the ripple, and shorten the demo waits"


def c_cursor(html):
    fn = block(script(html), "function gdCursor(", "\nfunction gdRipple(")
    ok = '<div id="claude-cursor"' in html and "dataset.x" in fn and '$("claude-cursor")' in fn
    return ok, "the #claude-cursor overlay must be in the markup, and gdCursor must move it"


def c_ask(html):
    js = script(html)
    ans = block(js, "async function askAnswer(", "\nfunction setupAsk(")
    ok = 'appPath("/ask")' in js and ".page.tmp" in ans and "D.fs.rename(" in ans and "setupAsk()" in js and "setInterval(askPoll, 1000)" in js
    return ok, "the page must read <app>/ask every second and write each answer to a temp file, then rename it"


def c_ask_point(html):
    fn = block(script(html), "function askSel(", "\nfunction askTarget(")
    out = node(fn + 'console.log([askSel("<button#gearBtn.btn.ghost> \\"Settings\\""), askSel("#x .y"), askSel("<h2> \\"Title\\"")].join("|"))')
    return out == "#gearBtn|#x .y|h2", "a point given as a Point and comment name must become a selector: " + out[:120]


def c_feedback(html):
    js = script(html)
    need = ['"--bg", "-n", CHANGE_NAME', "onSendToClaude", '"contextmenu"', "D.Menu.popup", 'const CHANGE_NAME = APP_NAME + " change"', "setupFeedback()"]
    miss = [n for n in need if n not in js]
    return not miss, "missing: " + ", ".join(miss)


def c_brief(html):
    fn = block(script(html), "function changeBrief(", "\nfunction followUp(")
    out = node('const APP_NAME = "X", APP_DIR = "~/x";' + fn + 'console.log(changeBrief("Make it blue", "<h2>", false) + "\\n=====\\n" + changeBrief("Make it blue", "<h2>", true))')
    art, _, mac = out.partition("\n=====\n")
    both = ["changes.md", "One worker edits the page at a time", "WHATS_NEW", "with a demo", "verify.py --selftest", "0 FAIL", "Make it blue", "<h2>",
            "tools/ask.py ask", "--point", "--wait 540", "one question at a time, 10 to 20 words"]
    miss = [r for r in both if r not in art or r not in mac]
    miss += [r for r in ["Merge main into your branch and read the live artifact", "omit capabilities", "Batch changes into one publish"] if r not in art]
    miss += [r for r in ["Do not publish anything", "tools/app_drive.py"] if r not in mac]
    miss += ["(the Mac brief must not publish)"] if "omit capabilities" in mac else []
    return not miss, "brief lacks: " + ", ".join(miss)


def c_queue(html):
    js = script(html)
    fn = block(js, "function largeRule(", "\nfunction addNote(")
    out = node('const nid = (x) => x.uid || String(x.id);\n' + fn + 'console.log(queueBrief([{text: "a", where: "w", size: "small"}, {text: "b", size: "large"}]))')
    ok = (out.startswith("Batch of 2 change requests, large changes first") and out.index("(large) b") < out.index("(small) Pointed at: w")
          and "ask the person one question in the app" in out and "Ledger rule" in out and 'const KS = ["queue", ' in js and "save(k, mem()[k])" in js)
    return ok, out[:200]


def c_send_timer(html):
    js = script(html)
    need = ["window.__app.sendWait = 15000", "if (sending || !queue.length) return;", "held = true", "if (due && !sending && waitStops()) due = Date.now()",
            'id="pop-go" type="button"']
    miss = [n for n in need if n not in js and n not in html]
    miss += ["(an Add to queue button is left)"] if "Add to queue" in html else []
    return not miss, "missing: " + ", ".join(miss)


def c_size(html):
    fn = block(script(html), "const QUICK = {", "\nfunction setupQueue(")
    need = ['"-p", "--model", "haiku", "--tools", "", "--no-session-persistence", "--strict-mcp-config", "--setting-sources", ""', 'x.size === "small" || x.size === "large"']
    miss = [n for n in need if n not in fn]
    return not miss, "the size check must run Haiku with no tools, settings or MCP, and read only small or large; missing: " + ", ".join(miss)


def c_box_select(html):
    js = script(html)
    fn = block(js, "function partsIn(", "\nfunction openPop(")
    ok = "!inside.has(e.parentElement)" in fn and "mine(e)" in fn and "ateClick = true" in js and "ev.shiftKey" in js
    return ok, "drag select must keep the outermost parts, skip the kit's own UI, eat the click after a drag, and take Shift-click"


def c_handles(html):
    js = script(html)
    ok = "[[0, 0], [.5, 0], [1, 0], [1, .5], [1, 1], [.5, 1], [0, 1], [0, .5]]" in js and 'el("div", "selbox")' in js
    return ok, "a drag select box must have eight handles: four corners and four sides"


def c_plain_name(html):
    js = script(html)
    pop = block(js, "function openPop(", "\n// Send: the box shows")
    ok = "humanName(es[0])" in pop and 'what: names.join(" + ")' in pop and "const names = group.map((g) => nameOf(g.el))" in pop and 'replace(/[<>]/g, "")' in block(js, "function humanName(", "\n// A short CSS selector")
    return ok, "the box header must show a plain name (never code); the brief keeps the code name"


def c_sent_box(html):
    fn = block(script(html), "function flashSent(", "\nfunction setupPointing(")
    ok = "◐ SENT" in fn and "c.remove(), 1000" in fn and "flashSent(text);" in script(html) and ".hidden = true" in fn
    return ok, "Send must show a ◐ SENT copy of the box (Cancel hidden) for about 1 s, then close it"


def c_arrow_orange(html):
    m = re.search(r'<div id="claude-cursor".*?</div>', html, re.S)
    ok = bool(m) and "var(--pc-or)" in m.group(0) and "<span>Claude</span>" in m.group(0)
    return ok, "Claude's arrow must be orange (the --pc-or token) and carry a Claude tag"


def c_done_stamp(html):
    js = script(html)
    ok = "✔ DONE" in block(js, "async function landDone(", "\nlet sentBusy") and "if (await sentTick()) await sleep(" in js and js.index("if (await sentTick())") < js.index("\n  gdAuto();\n}", js.index("if (await sentTick())"))
    return ok, "a DONE stamp must land on the changed part first, and the tour starts after it"


def c_film_colors(html):
    root = html[html.index(":root {"):html.index("@media (prefers-color-scheme: dark)")]
    dark = html[html.index(':root[data-theme="dark"]'):html.index("* { box-sizing")]
    light_ok = all(c in root for c in ("--pc-blue: #0A84FF", "--pc-or: #FF9F0A", "--pc-wait: #B25000", "--pc-label: #0A6CFF", "--pc-ink: #10141C"))
    return light_ok and "--pc-or: #E69F00" in dark and "--pc-blue: #56B4E9" in dark, "light mode must use the film colors, dark mode the Okabe-Ito colors"


def c_icon_bar(html):
    bad = [i for i in ("pointBtn", "reqBtn", "askBtn", "gearBtn") if not re.search(rf'<button[^>]*id="{i}"[^>]*aria-label="[^"]{{3,}}"[^>]*title="[^"]{{3,}}"|<button[^>]*id="{i}"[^>]*title="[^"]{{3,}}"[^>]*aria-label="[^"]{{3,}}"', html)]
    ok = not bad and ".lb { display: none; }" in html and 'class="lb"' in html
    return ok, "each top-bar button must be an icon with an aria-label and a title (the words), and its word must be hidden by default: " + ", ".join(bad)


def c_labels_toggle(html):
    js = script(html)
    ok = 'id="lblChk"' in html and "body.labels .lb { display: inline; }" in html and 'classList.toggle("labels"' in js and 'save("labels"' in js and 'load("labels"' in js
    return ok, "Settings must have a saved Show word labels toggle that puts a word beside each icon"


def c_paste(html):
    fn = block(script(html), "async function attachSend(", "\nasync function startChange(")
    ok = r'"\x1b[200~" + text.replace(/\x1b/g, "") + "\x1b[201~"' in fn and r'p.write("\r")' in fn and "p.kill()" in fn
    return ok, "the send into a running worker must strip Esc, use bracketed paste, press Enter, and close the terminal"


def c_ledger(html):
    fn = block(script(html), "function parseLedger(", "\nfunction ledgerState(")
    md = "# L\n\n## Rules\n| not | a row | here |\n\n## Rows\n| # | Request | Status | Where |\n|---|---|---|---|\n| 1 | Bigger title | DONE | v2 |\n| 2 | Search box | QUEUED | |\n\n## Notes\n| 9 | x | y |\n"
    out = node(fn + "console.log(JSON.stringify(parseLedger(" + json.dumps(md) + ").map((r) => r.n + ':' + r.status)))")
    return out == '["1:DONE","2:QUEUED"]', out[:200]


def c_states(html):
    m = re.search(r"const STATES = (\{.*?\n\});", script(html), re.S)
    out = node("const S = " + (m.group(1) if m else "{}") + "; const v = Object.values(S);"
               "console.log(v.length >= 3 && v.every((s) => s.shape && s.word && /^[A-Z ]+$/.test(s.word) && ['good','bad','calm'].includes(s.tone)) ? 'OK' : 'BAD')")
    return out == "OK", "every state needs a shape, an UPPER-CASE word, and a tone: " + out[:120]


def c_themes(html):
    ok = "@media (prefers-color-scheme: dark)" in html and ':root[data-theme="dark"]' in html and ':root:not([data-theme="light"])' in html
    return ok, "dark tokens must exist for the system setting and for the theme control"


def c_no_fill(html):
    tags = re.findall(r"<(?:input|textarea|select)\b[^>]*>", html)
    bad = [t for t in tags if 'autocomplete="off"' not in t]
    return not bad, "; ".join(bad)[:200]


def c_app_dir(html):
    m = re.search(r'const APP_DIR = "(.*?)";', script(html))
    d = Path(os.path.expanduser(m.group(1))).resolve() if m else None
    ok = d is not None and (HERE == d or (d / ".claude" / "worktrees") in HERE.parents)
    return ok, f"APP_DIR in the page is {m.group(1) if m else 'missing'}, but this page is in {HERE}"


def c_connect(html):
    js = script(html)
    fn = block(js, "async function cnCall(", "\nfunction cnPaint(")
    ok = ('let cnAllow = load("connect-allow", false) === true;' in js and "if (!CN_READ.includes(tool) && !cnAllow)" in fn
          and "if (t.act && !cnAllow)" in js and 'if (!window.claude?.connect) return;' in js)
    return ok, "Connect Claude: Allow changes must start off, and act tools (and act APP_TOOLS) must be refused while it is off"


def c_mac_page(html):
    js = script(html)
    ok = 'id="winBtns"' in html and "if (window.claude?.win) setupWindowButtons(" in js and "changeBrief(text, where, MAC)" in js and "if (D.window)" in js
    return ok, "the page must show its window buttons only in the Mac app, and tell the worker which target it is"


# ---- Mac app files (only when the app has them): (name, file, check(text), break(text)) ----

def f_debug_port(t):
    ok = 'appendSwitch("remote-debugging-address", "127.0.0.1")' in t and 'PORT !== "off"' in t
    return ok, "the debug port must listen on 127.0.0.1 only, and APP_DEBUG_PORT=off must turn it off"


def f_isolation(t):
    ok = "contextIsolation: true" in t and "nodeIntegration: false" in t and 'return { action: "deny" }' in t and '"will-navigate"' in t
    return ok, "the page gets no Node, opens no window, and never leaves its own file"


def f_channel(t):
    need = ['srv.listen(0, "127.0.0.1"', "crypto.timingSafeEqual(", "if (req.headers.origin) return send(403", "{ mode: 0o600 }", "fs.chmodSync(tmp, 0o600)", "JSON.stringify(o.tool)"]
    miss = [n for n in need if n not in t]
    return not miss, "Connect Claude channel rules missing: " + ", ".join(miss)


def f_pinned(t):
    try:
        deps = json.loads(t).get("devDependencies", {})
    except ValueError as e:
        return False, str(e)
    bad = [f"{k}@{v}" for k, v in deps.items() if not re.fullmatch(r"\d+\.\d+\.\d+", v)]
    return bool(deps) and not bad, "every npm version must be pinned exactly (no ^ or ~): " + ", ".join(bad)


def f_ask_tool(t):
    ok = 'APP = Path(os.path.expanduser(APP_DIR))' in t and "os.replace(tmp, path)" in t and "n > 25" in t
    return ok, "ask.py must find the app from APP_DIR (not its own place), write files atomically, and refuse long questions"


def f_mcp(t):
    with tempfile.NamedTemporaryFile("w", suffix=".py", delete=False) as f:
        f.write(t)
    msgs = "".join(json.dumps(m) + "\n" for m in [{"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {}}, {"jsonrpc": "2.0", "id": 2, "method": "tools/list"}])
    r = subprocess.run([sys.executable, f.name], input=msgs, capture_output=True, text=True, timeout=30)
    try:
        names = {x["name"] for x in json.loads(r.stdout.splitlines()[1])["result"]["tools"]}
    except (ValueError, IndexError, KeyError):
        return False, (r.stderr or r.stdout)[-200:]
    want = {"app_status", "get_requests", "show", "ask_user", "app_call"}
    return want <= names, f"tools/list gave {sorted(names)}"


FILE_CHECKS = [
    ("Mac app: the debug port is on 127.0.0.1 only and can be turned off", "electron/main.js", f_debug_port, lambda t: t.replace('"remote-debugging-address", "127.0.0.1"', '"remote-debugging-address", "0.0.0.0"', 1)),
    ("Mac app: the page has no Node and cannot leave its file", "electron/main.js", f_isolation, lambda t: t.replace("contextIsolation: true", "contextIsolation: false", 1)),
    ("Mac app: the Connect Claude channel keeps its security rules", "electron/main.js", f_channel, lambda t: t.replace("if (req.headers.origin) return send(403", "if (false) return send(403", 1)),
    ("Mac app: npm versions are pinned exactly", "electron/package.json", f_pinned, lambda t: re.sub(r'"electron": "', '"electron": "^', t, count=1)),
    ("tools/ask.py reaches the real app folder from a worktree", "tools/ask.py", f_ask_tool, lambda t: t.replace("APP = Path(os.path.expanduser(APP_DIR))", "APP = Path(__file__).resolve().parent.parent", 1)),
    ("tools/mcp_server.py answers initialize and lists its tools", "tools/mcp_server.py", f_mcp, lambda t: t.replace('("ask_user",', '("ask_person",', 1)),
]


CHECKS = [
    ("page script parses", c_parses, lambda h: h.replace("const sleep =", "const sleep = =", 1)),
    ("manifest asks for full access", c_manifest, lambda h: h.replace('["full-access"]', '[]', 1)),
    ("no {{PLACEHOLDER}} is left in the page", c_placeholders, lambda h: h.replace("</title>", "{{" + "APP_NAME}}</title>", 1)),  # split, so the scaffold does not fill it in
    ("the page has a <title> (the app's name)", c_title, lambda h: re.sub(r"<title>.*?</title>", "<title></title>", h, count=1)),
    ("the page never writes text as markup", c_no_markup, lambda h: h.replace("e.textContent = text;", "e.innerHTML = text;", 1)),
    ("desktop gate: install button outside the app, full access asked from a click", c_gate, lambda h: h.replace("D.install.request()", "D.install.ask()")),
    ("WHATS_NEW exists, newest first, and its items and demos are well formed", c_whats_new, lambda h: h.replace("{ move: \"#pointBtn\" }, { ripple: true }", "{ move: \"#pointBtn\" }, { click: true }", 1)),
    ("GUIDE chapters each have steps with a part, a title, and a text", c_guide, lambda h: h.replace("const GUIDE = [", "const GUIDE_OLD = [", 1)),
    ("tour: fixed nav bar, ring, card, Show it, catch-up list, Guide, ← → Esc ?", c_tour, lambda h: h.replace('id="gdNav"', 'id="gdNavX"', 1)),
    ("reduced motion stops the pulse and the ripple", c_reduced_motion, lambda h: h.replace("#gdRing, #gdRipple.go { animation: none; }", "", 1)),
    ("Claude's pointer: one #claude-cursor overlay that the tour moves", c_cursor, lambda h: h.replace('<div id="claude-cursor"', '<div id="claude-arrow"', 1)),
    ("Claude asks: the page reads <app>/ask and writes answers safely", c_ask, lambda h: h.replace('await D.fs.rename(p + ".page.tmp", p);\n    askFiles', 'await D.fs.writeFile(p, JSON.stringify(q), "utf8");\n    askFiles', 1)),
    ("Claude asks: a pointed name becomes a selector for the outline", c_ask_point, lambda h: h.replace("(?:#([\\w-]+))?", "(?:#([\\w]+))?", 1).replace('m[2] ? "#" + m[2] : m[1]', "m[1]", 1)),
    ("feedback loop: --bg worker by name, comment hook, right-click menu", c_feedback, lambda h: h.replace('"onSendToClaude" in C', '"onSend" in C', 1).replace("C.onSendToClaude(", "C.onSend(", 1)),
    ("change brief carries the ledger rules, ask.py questions, and the right publish rule for each target", c_brief, lambda h: h.replace(" --wait 540", "", 1)),
    ("notes wait in a saved list and go as one batch, large changes first", c_queue, lambda h: h.replace('(b.size === "large") - (a.size === "large")', "0", 1)),
    ("one Send; the notes go by themselves after 15 s, one send at a time, no retry loop", c_send_timer, lambda h: h.replace("if (sending || !queue.length) return;", "if (!queue.length) return;", 1)),
    ("the Haiku size check runs with no tools, settings or MCP servers", c_size, lambda h: h.replace('"--tools", "", ', "", 1)),
    ("drag select keeps the outermost parts; Shift-click builds a group", c_box_select, lambda h: h.replace(".filter((e) => !inside.has(e.parentElement))", "", 1)),
    ("drag select boxes have eight handles", c_handles, lambda h: h.replace("[1, .5], [1, 1], [.5, 1], ", "[1, 1], ", 1)),
    ("the comment box header is a plain name, not code", c_plain_name, lambda h: h.replace("humanName(es[0])", "nameOf(es[0])", 1)),
    ("Send shows ◐ SENT for about 1 s, then closes", c_sent_box, lambda h: h.replace('go.textContent = "◐ SENT"', 'go.textContent = "Send"', 1)),
    ("Claude's arrow is orange and tagged Claude", c_arrow_orange, lambda h: h.replace('style="fill: var(--pc-or)"', 'style="fill: var(--accent)"', 1)),
    ("a ✔ DONE stamp lands on the changed part before the tour", c_done_stamp, lambda h: h.replace("if (await sentTick()) await sleep(", "if (false) await sleep(", 1)),
    ("light mode uses the film colors, dark mode keeps Okabe-Ito", c_film_colors, lambda h: h.replace("--pc-or: #FF9F0A;", "--pc-or: #E69F00;", 1)),
    ("the top bar is icons with aria-label and title; words are hidden by default", c_icon_bar, lambda h: h.replace('id="reqBtn" type="button" aria-expanded="false" aria-label="Requests"', 'id="reqBtn" type="button" aria-expanded="false"', 1)),
    ("Settings has a saved Show word labels toggle", c_labels_toggle, lambda h: h.replace('id="lblChk"', 'id="lblChkX"', 1)),
    ("a request typed into a running worker is a safe bracketed paste", c_paste, lambda h: h.replace('text.replace(/\\x1b/g, "")', "text", 1)),
    ("Requests reads only the Rows table of changes.md", c_ledger, lambda h: h.replace("if (on && /^##\\s/.test(line)) break;", "", 1)),
    ("every state mark has a shape and a word, not color alone", c_states, lambda h: h.replace('word: "FAILED"', 'word: ""', 1)),
    ("light and dark color tokens", c_themes, lambda h: h.replace(':root[data-theme="dark"]', ":root.dark")),
    ("text boxes opt out of AutoFill", c_no_fill, lambda h: h.replace('<textarea id="c-text" autocomplete="off"', '<textarea id="c-text"', 1)),
    ("APP_DIR in the page is this folder (or a worktree of it)", c_app_dir, lambda h: re.sub(r'const APP_DIR = ".*?";', 'const APP_DIR = "~/not-this-folder";', h, count=1)),
    ("Connect Claude: Allow changes starts off and guards every act tool", c_connect, lambda h: h.replace("if (!CN_READ.includes(tool) && !cnAllow)", "if (false)", 1)),
    ("Mac app parts in the page: window buttons only with claude.win, target in the brief", c_mac_page, lambda h: h.replace("if (window.claude?.win) setupWindowButtons(", "if (true) setupWindowButtons(", 1)),
]


def find_claude():
    for p in ("~/.local/bin/claude", "/opt/homebrew/bin/claude", "/usr/local/bin/claude"):
        if os.access(os.path.expanduser(p), os.X_OK):
            return os.path.expanduser(p)
    r = subprocess.run(["/bin/zsh", "-lic", "command -v claude"], capture_output=True, text=True)
    p = r.stdout.strip().split("\n")[-1] if r.stdout.strip() else ""
    return p if p.startswith("/") else None


def main():
    html = (HERE / "index.html").read_text()
    for name, fn, _ in CHECKS:
        ok, why = fn(html)
        mark(ok, name, why)

    # Files that only some apps have (the Mac app, Connect Claude): checked when they exist.
    files = [c for c in FILE_CHECKS if (HERE / c[1]).exists()]
    for name, rel, fn, _ in files:
        ok, why = fn((HERE / rel).read_text())
        mark(ok, name, why)

    # The computer: the feedback loop needs the claude command and its background sessions.
    claude = find_claude()
    mark(bool(claude), "the claude command is on this computer", "install Claude Code, then run verify.py again")
    if claude:
        r = subprocess.run([claude, "agents", "--json"], capture_output=True, text=True, timeout=60)
        i = r.stdout.find("[")
        try:
            ok = r.returncode == 0 and i >= 0 and isinstance(json.loads(r.stdout[i:]), list)
        except ValueError:
            ok = False
        mark(ok, "`claude agents --json` gives a list (the app finds its change worker there)", (r.stderr or r.stdout).strip()[:200])

    if "--selftest" in sys.argv:
        for name, fn, brk in CHECKS:
            broken = brk(html)
            ok, _ = fn(broken)
            mark(broken != html and not ok, f"selftest: '{name}' fails on a broken page", "the break did not change the page" if broken == html else "the check still passed")
        for name, rel, fn, brk in files:
            text = (HERE / rel).read_text()
            broken = brk(text)
            ok, _ = fn(broken)
            mark(broken != text and not ok, f"selftest: '{name}' fails on a broken {rel}", "the break did not change the file" if broken == text else "the check still passed")

    n_fail = results.count(False)
    print(f"{'✔' if not n_fail else '✖'} {len(results) - n_fail} PASS, {n_fail} FAIL")
    sys.exit(1 if n_fail else 0)


if __name__ == "__main__":
    main()
