// site_clicks.mjs: click tests for the Site Review page, in real headless Chrome with the fake desktop layer. No real worker starts.
// It builds a fake site, runs site_review.py make, serves the review folder on 127.0.0.1, and drives it with templates/qa/desk.mjs.
//   node scripts/site_clicks.mjs           Done means 0 FAIL. SHOTS=<folder> also saves two screenshots there.
//   node scripts/site_clicks.mjs --break   One run per break (auto-send, Delete, drag select, Edit, size before send, read from this Mac, eight handles, plain name, ◐ SENT, orange arrow, DONE stamp, Command+Enter, hover box, stuck note, field width, worker brief, 0.6 kit feedback, and the 0.8 pause, quick step, and agent mark); each run must fail its check.
// Limit: headless Chrome starts no native drag from test events, so the guard against a link drag is not proven here.
import { execFileSync, spawn } from "node:child_process";
import { mkdtempSync, writeFileSync, readFileSync, mkdirSync, rmSync, cpSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { lookSteps, LOOK_NAMES, LOOK_NAMES2 } from "../templates/qa/look_steps.mjs";
import { quickSteps, QUICK_NAMES } from "../templates/qa/quick_steps.mjs";
import { waitSteps, WAIT_BREAKS } from "../templates/qa/queue_steps.mjs";

const here = dirname(fileURLToPath(import.meta.url)), kit = join(here, ".."), BREAK = process.argv.includes("--break");
const t = mkdtempSync(join(tmpdir(), "site-clicks-")), site = join(t, "site"), out = join(t, "review");
const pages = {
  "index.html": '<!doctype html><title>Home</title><body style="font:18px system-ui;padding:24px"><h1 id="title">Example</h1><p class="lead">Lead text for the page.</p><ul id="list"><li>One</li><li>Two</li></ul><nav style="display:inline-block"><a href="/about/">About</a><br><span id="tag" style="margin-left:60px">New</span></nav></body>',
  "about/index.html": '<!doctype html><title>About</title><body style="font:18px system-ui;padding:24px"><h2 id="team">Team</h2><p>We make things.</p></body>',
};
for (const [rel, body] of Object.entries(pages)) { mkdirSync(dirname(join(site, rel)), { recursive: true }); writeFileSync(join(site, rel), body); }
execFileSync("python3", [join(here, "site_review.py"), "make", "--site", site, "--name", "Test Site", "--out", out, "--repo", site], { stdio: "ignore" });
cpSync(site, join(out, "site"), { recursive: true });
// 0.10: the names of the notes-file checks, shared by the checks and their breaks.
const NF = {
  write: "with full access a note writes .kit/notes.json with a valid part box inside its viewport",
  rewrite: "an edit and a delete rewrite .kit/notes.json",
  none: "without full access no notes file is written",
  shown: "a collected note shows ◐ with the worker in the notes list",
  push: "a collected note is not sent again by the page",
  git: "a work folder that is a git repo with no .kit/ ignore gets a .gitignore line in the worker brief",
  bad: "a whats-new.json that is not JSON shows no card and no error",
  news: "worker entries show once in the What's new card as plain text, and an entry without an id is skipped",
  once: "a worker entry already shown is not shown again, a new one is",
};
// 0.14.1: the names of the tool-note checks inside an open popover, shared by the checks and their breaks.
// 0.18: the names of the checks for the pickup line, the note ids, the stricter notes, and Send ending point mode, shared by the checks and their breaks.
const PK = {
  sendEnds: "Send ends point mode: the Point button is off and the wait starts, with no second click",
  byId: "with two open notes, a ledger row that marks only the second one DONE leaves the first open and stamps DONE for the second",
  noId: "a DONE row with no id marks no note, and a row with a wrong id marks no note",
  stale: "a DONE row that was already there at the send does not mark the new note done",
  brief: "the brief gives each note its id and tells the worker to write it in the # column",
  good: "a good pickup shows ✔ Picked up N s ago in blue, with the shape and the word",
  late: "no pickup for over 3 minutes while a note waits shows ◐ Delayed — last pickup N min ago in orange",
  fail: "a failed pickup shows the Pickup failed error in orange, and a good pickup shows again only after a newer good record",
  dup: "a note sent again with the same id and the same content is the note already there: one note, no error",
  conflict: "the same id with other content is refused as a conflict, and the list keeps one note",
  big: "a note over 65,536 bytes is refused with a visible error and its size, and the comment box keeps the words",
  cap: "the comment field stops at 4,000 characters",
  uuid: "a new note has a UUID id, and an older note with a number id still loads and is marked done by that id",
};
const TN = {
  hover: "in tool mode, pointing at a control inside the open Settings popover outlines that control, not the popover",
  pick: "in tool mode, a click on the Dark theme option names that option: Theme: Dark",
  keep: "a tool-mode click inside Settings leaves it open and changes nothing: the style, a switch, a slider",
  box: "with Settings open at 833x573, the tool note box is fully in the window, is the top layer, and does not cover the popover",
  small: "with Settings open at 390 wide, the tool note box is fully in the window and is the top layer over the popover",
  slider: "in tool mode, a click on a slider names it and does not move it",
  sw: "in tool mode, a click on a switch names it and does not flip it",
  group: "in tool mode, Shift-click on two controls makes a group of two, and the note names both",
  frame: "in tool mode, a drag frame over controls inside Settings picks them as a group",
  noSend: "when the file write fails, Send to Claude shows ✖ Not sent and the reason, and the notes stay unsent",
  send: "with full access and no kit checkout, Send to Claude saves the tool notes to kit-notes.md and shows ◐ Saved",
  again: "a second Send to Claude does not write the same notes twice",
};
// 0.16.0: the names of the kit-worker checks, shared by the checks and their breaks.
const KS = {
  issue: "with KIT_DIR not a git checkout, Send to Claude runs no process and offers the notes as an issue body with the issues URL",
  start: "with KIT_DIR a git checkout, Send to Claude starts the kit worker in KIT_DIR with the kit-notes path in its brief",
  twice: "a second Send to Claude of the same notes sends nothing new",
  msg: "with the kit worker running, Send to Claude messages it with only the new notes",
  fail: "a failed start of the kit worker shows ✖ Not sent with the reason, and the note stays unsent",
};
// 0.16.0: names of the owner-note checks (settings look, comment box size, Requests clear), shared by the checks and their breaks.
const LK = {
  seg: "a selected Settings option shows a tint and bold text with no underline, and an unselected one does not",
  circle: "every icon-only bar button is a true circle at every button size and text size, and a labeled button may be a pill",
  agent: "AI agent is one compact button that shows the chosen logo, with its name in the aria-label and the tooltip",
  agentMenu: "the AI agent menu shows a logo and a name for each agent",
  agentPick: "choosing an agent in the menu sets the logo and the name, saves it, and closes the menu",
  cbset: "Comment box text in Settings sets the comment field text size from 12 to 28 px and is saved",
  cbbox: "the comment box has no A− or A+ buttons, and its text follows the Settings number",
  cbReset: "Reset look returns the comment box text to its start",
  cbOld: "an older saved look maps: Outline style or outlines become Button outlines On, other styles Off, a bad comment size is the default",
};
const RQ = {
  show: "Requests lists every row of changes.md",
  clear: "Clear finished hides DONE, FAILED and DROPPED rows, says how many, and leaves changes.md untouched",
  persist: "cleared rows stay cleared after a reload, and Show cleared brings them back",
  ask: "Cancel waiting asks once in the popover and cancels nothing yet",
  no: "No in the Cancel waiting question cancels nothing",
  sure: "Yes, cancel them drops the waiting notes so they never go out, and says how many",
};
const boxOk = (apart) => `(() => { const p = document.getElementById("pop"), r = p.getBoundingClientRect(), g = document.getElementById("gearPop").getBoundingClientRect(); if (p.hidden || r.left < 0 || r.top < 0 || r.right > innerWidth || r.bottom > innerHeight) return false; const pts = [[.5, .5], [.04, .04], [.96, .04], [.04, .96], [.96, .96]].every(([a, b]) => { const t = document.elementFromPoint(r.left + r.width * a, r.top + r.height * b); return !!t && p.contains(t); }); return pts && (${apart ? "r.right <= g.left || r.left >= g.right || r.bottom <= g.top || r.top >= g.bottom" : "true"}); })()`;
// Each break damages one feature in a copy of the page; its check (the name on the right) must then fail.
// 0.28: the Point key turns Point mode on and off; Settings > Point key changes it. Shared by the checks and their breaks.
// The steps set the page's build key to Ctrl+Alt+J and its own key to Alt+C first, so they pass whatever key a new app was made with.
const KY = {
  base: "the page's build key (Ctrl+Alt+J here) turns Point mode on",
  on: "the Point key (Alt+C) turns Point mode on, and pressed again turns it off",
  other: "another key (Alt+O) does not turn Point mode on",
  set: "Settings > Point key takes the next key pressed (Ctrl+Alt+K) and shows it",
  use: "the new Point key (Ctrl+Alt+K) works and the old one (Alt+C) no longer does",
  reset: "Default (or Reset) in Settings goes back to the page's build key",
  frame: "the Point key works with the focus inside the page copy",
  opens: "the Point key opens the collapsed kit and turns Point mode on",
};
// setBase: JS that sets the page's build key to Ctrl+Alt+J.
const keySteps = (check, point, gear, pk, reset, setBase) => {
  const on = `document.getElementById("${point}").getAttribute("aria-pressed") === "true"`;
  return [`eval=(${setBase}, "ok")`, "key=Control+Alt+j", "wait=150", check(KY.base, on), "key=Escape", "wait=150",
    `click=#${gear}`, `click=#${pk}`, "key=Alt+c", `click=#${gear}`, "wait=150",
    "key=Alt+c", "wait=150", `eval=(window.__k1 = ${on}, "ok")`, "key=Alt+c", "wait=150", check(KY.on, `window.__k1 && !(${on})`),
    "key=Alt+o", "wait=150", check(KY.other, `!(${on})`),
    `click=#${gear}`, `click=#${pk}`, "key=Control+Alt+k", "wait=150", check(KY.set, `/^✔ Ctrl\\+(Option|Alt)\\+K$/.test(document.getElementById("${pk}").textContent)`),
    `click=#${gear}`, "wait=150", "key=Control+Alt+k", "wait=150", `eval=(window.__k2 = ${on}, "ok")`, "key=Escape", "wait=150", "key=Alt+c", "wait=150", check(KY.use, `window.__k2 && !(${on})`),
    "key=Escape", `click=#${gear}`, `click=#${reset}`, `click=#${gear}`, "wait=150", "key=Control+Alt+j", "wait=150", check(KY.reset, on), "key=Escape", "wait=150"];
};
// 0.29: shared Settings: one set for every Telic page and app, in ~/.telic/settings.json (the fake desktop layer keeps it in memory).
const SF = "/Users/example/.telic/settings.json";
const SN = {
  write: "a Settings change goes to the shared file ~/.telic/settings.json",
  only: "the shared file holds only Settings, never notes or the queue",
  pull: "a change in the shared file (from another app) shows here when the window gets the focus",
  carry: "a Point key saved for one page before 0.30 joins the shared file at the next start",
  seed: "a new or cleared page takes the shared file's Settings and does not write its own defaults over them",
};
// The file is there before the page starts, and the page's own storage is empty (a new app, or one whose storage was cleared).
// Before 0.30 the Point key was saved only for its own page. The shared file is empty, the old key is there.
const carrySteps = (check, pk) => [`eval=(localStorage.removeItem("fake.mem"), Object.keys(localStorage).filter((k) => k.startsWith("kit.")).forEach((k) => localStorage.removeItem(k)), localStorage.setItem("site-review-Test Site-" + "pointKey", JSON.stringify("Ctrl+Alt+N")), "ok")`,
  "reload", "wait=900",
  check(SN.carry, `JSON.parse(window.__mem[${JSON.stringify(SF)}] || "{}")["kit.pointKey"] === '"Ctrl+Alt+N"' && /^Ctrl\\+(Option|Alt)\\+N$/.test(document.getElementById("${pk}").textContent)`)];
const seedSteps = (check, pk, extra) => {
  const seed = JSON.stringify({ "kit.pointKey": '"Ctrl+Alt+M"', "kit.look": '{"pt":18}', ...extra });
  return [`eval=(localStorage.setItem("fake.mem", JSON.stringify({ ${JSON.stringify(SF)}: ${JSON.stringify(seed)} })), Object.keys(localStorage).filter((k) => !k.startsWith("fake.")).forEach((k) => localStorage.removeItem(k)), "ok")`,
    "reload", "wait=900",
    check(SN.seed, `(() => { const s = ${seed}, d = JSON.parse(window.__mem[${JSON.stringify(SF)}] || "{}"); return Object.keys(s).every((k) => d[k] === s[k]) && /^Ctrl\\+(Option|Alt)\\+M$/.test(document.getElementById("${pk}").textContent) && document.documentElement.style.getPropertyValue("--ks") === "1.2"; })()`),
    `eval=(localStorage.removeItem("fake.mem"), "ok")`];
};
// allowed: the kit.* keys this page may write to the shared file.
const sharedSteps = (check, gear, pk, allowed) => {
  const f = `JSON.parse(window.__mem[${JSON.stringify(SF)}] || "{}")`;
  return [`click=#${gear}`, `click=#${pk}`, "key=Control+Alt+k", "wait=700", "key=Escape", "wait=150",
    check(SN.write, `${f}["kit.pointKey"] === '"Ctrl+Alt+K"'`),
    check(SN.only, `[...Object.keys(${f}), ...Object.keys(localStorage).filter((k) => k.startsWith("kit."))].every((k) => ${JSON.stringify(allowed)}.includes(k))`), // browser storage too: a queue saved later, with no click, never reaches the file
    `eval=(window.__mem[${JSON.stringify(SF)}] = JSON.stringify({ ...${f}, "kit.pointKey": '"Ctrl+Alt+L"' }), dispatchEvent(new Event("focus")), "ok")`, "wait=400",
    check(SN.pull, `/^Ctrl\\+(Option|Alt)\\+L$/.test(document.getElementById("${pk}").textContent)`)];
};
const BREAKS = [
  // 0.29 breaks: shared Settings
  ['for (const k of SHARED) if (SH.get("kit." + k) == null) try { const v = localStorage.getItem(KEY + k); if (v != null) SH.set("kit." + k, v); } catch {}', '', SN.carry],
  ['if (navigator.userActivation && !navigator.userActivation.isActive) return; ', '', SN.seed],
  ['for (const k of ks) d[k] = get(k);', 'for (const k of ks) void k;', SN.write],
  ['const shk = (k) => (SHARED.includes(k) ? "kit." + k : null);', 'const shk = (k) => "kit." + k;', SN.only],
  ['if (ch) cb();', 'if (ch) void 0;', SN.pull],
  // 0.28 breaks: the Point key
  ["ev.preventDefault(); setPointing(!pointing);\n}", "ev.preventDefault();\n}", KY.on],
  ["|| PK.of(ev) !== pointKey() ||", "|| !PK.of(ev) ||", KY.other],
  ['$("pkBtn").onclick = () => { pkRec = !pkRec; pkPaint(); };', '$("pkBtn").onclick = () => {};', KY.set],
  ["|| PK.norm(SITE.pointKey) ||", "||", KY.base],
  ['save("pointKey", k); return pkPaint', 'return pkPaint', KY.use],
  ['pkRec = false; save("pointKey", ""); pkPaint(', 'pkRec = false; pkPaint(', KY.reset],
  ['  d.addEventListener("keydown", pkKey, true);', '', KY.frame],
  // 0.18 breaks
  [`$("pop").hidden = true; clearGroup(); setPointing(false); // Send ends point mode`, `$("pop").hidden = true; clearGroup(); // Send ends point mode`, PK.sendEnds],
  ["sent.forEach((x) => { if (!x.done && st.ids.includes(nid(x)) && !x.pre.includes(nid(x))) x.done = true; });", "sent.forEach((x) => { if (!x.done && st.ids.length > 0) x.done = true; });", PK.byId],
  ["sent.forEach((x) => { if (!x.done && st.ids.includes(nid(x)) && !x.pre.includes(nid(x))) x.done = true; });", "sent.forEach((x) => { if (!x.done && st.ids.length > 0) x.done = true; });", PK.noId],
  ["st.ids.includes(nid(x)) && !x.pre.includes(nid(x))) x.done = true;", "st.ids.includes(nid(x))) x.done = true;", PK.stale],
  ["const noteLine = (x) => `Note ${nid(x)}: ", "const noteLine = (x) => `Note ${x.no}: ", PK.brief],
  ["const nid = (x) => x.uid || String(x.no);", "const nid = (x) => x.uid;", PK.uuid + " (an older note with a number id is marked done by that id)"],
  ["now - ref > PICK_LATE", "now - ref > 1e12", PK.late],
  ['`✔ Picked up ${s < 60', '`Picked up ${s < 60', PK.good],
  ['{ text: "✖ Pickup failed", bad: true }', '{ text: "✔ Picked up 0 s ago" }', PK.fail],
  ["(pk && at < pk.at)", "false", PK.fail],
  ["if (old.text === x.text && JSON.stringify(old.sels) === JSON.stringify(x.sels) && old.where === x.where) return old;", "if (false) return old;", PK.dup],
  ['throw new Error("conflict: a note with this id and other content exists.");', "{}", PK.conflict],
  ["if (bytes > NOTE_MAX_BYTES) throw", "if (bytes > 1e9) throw", PK.big],
  ['rows="1" maxlength="4000" aria-label="Your comment"', 'rows="1" aria-label="Your comment"', PK.cap],
  ["body.labels .lb{display:inline}", "body.labels .lb{display:none}", "the toggle shows the words"],
  [".lb{display:none}", ".lb{display:inline}", "the bar shows no words by default"],
  ['aria-label="Point and comment" title="Point and comment">', 'title="Point and comment">', "each icon button has an aria-label", [['$("pointBtn").setAttribute("aria-label", on ? "Pointing (Esc ends)" : "Point and comment");', ""]]], // the page sets the label again when it loads, so that line goes too
  ['if (ready) sendAll(); else', 'if (false) sendAll(); else', "the notes go by themselves after the wait"],
  ["rm.onclick = () => { queue.splice(i, 1); saveQueue(); };", "rm.onclick = () => {};", "✕ Delete removes the note and its pin"],
  [".filter((e) => !inside.has(e.parentElement))", "", "a part inside a picked part is not picked again"],
  ["if (v && v !== x.text) { x.text = v;", "if (v && v !== x.text) {", "Edit saves the new text"],
  ["const plan = await quickStep(q); if (plan) q.forEach", "const plan = null; if (plan) q.forEach", "notes added before full access are sized before they go"],
  ["const live = () => ready && !!D?.fs;", "const live = () => false;", "with full access the page reads the site from this Mac"],
  ["for (const [x, y] of [[0, 0], [.5, 0], [1, 0], [1, .5], [1, 1], [.5, 1], [0, 1], [0, .5]]) {", "for (const [x, y] of [[0, 0], [1, 0], [1, 1], [0, 1]]) {", "drag select inside the page puts a select box with EIGHT handles"],
  ["? humanName(es[0]) :", "? nameOf(es[0]) :", "the comment box names the part in plain words"],
  ['go.className = "btn sent"; go.textContent = "◐ SENT";', 'go.className = "btn"; go.textContent = "Send";', "Send shows ◐ SENT"],
  ['fill="#FF9F0A" stroke="#fff" stroke-width="2.4"', 'fill="#0072B2" stroke="#fff" stroke-width="2.4"', "Claude's arrow is ORANGE"],
  ["st.done > x.done0 && st.open === 0", "st.done > 999", "when the change is DONE, a tilted"],
  ['(ev.metaKey || ev.ctrlKey) && !ev.isComposing) { ev.preventDefault(); $("popGo").click(); }', '(ev.metaKey || ev.ctrlKey) && !ev.isComposing) { }', "Command+Enter in the comment box sends the note"],
  ['ev.key === "Enter" && (ev.metaKey || ev.ctrlKey)', 'ev.key === "Enter"', "plain Enter does not send"],
  ['function openPop(ev) {\n  $("hl").style.display = "none";\n', "function openPop(ev) {\n", "the hover box is hidden once the comment box opens"],
  ['d.documentElement.addEventListener("mouseleave", () => { $("hl").style.display = "none"; });', "", "the hover box hides when the pointer leaves the page copy"],
  ["clr.onclick = () => { sent.splice(sent.indexOf(x), 1);", "clr.onclick = () => { ", "a stuck sent note can be cleared"],
  [".pop.pcbox textarea{box-sizing:border-box;display:block;", ".pop.pcbox textarea{display:block;", "the comment field stays inside the card"],
  [".pop.pcbox .btn.rnd{display:inline-flex;align-items:center;justify-content:center;gap:6px;width:34px;height:34px;padding:0}", ".pop.pcbox .btn.rnd{width:auto;height:auto}", "Cancel and Send are round 34px icon buttons"],
  ['const t = (e.getAttribute?.("aria-label") || textOf(e) ||', 'const t = (e.getAttribute?.("aria-label") || e.textContent ||', "a picked page keeps its style text out of its name"],
  ["Always edit this changes.md in the main folder, never a copy inside a git worktree", "Edit changes.md", "the worker is told to keep changes.md in the main folder"],
  // 0.5.3
  ["queue = Array.isArray(queue) ? queue.map(cleanNote).filter(Boolean) : [];", 'queue = Array.isArray(queue) ? queue.filter((x) => x && typeof x.text === "string") : [];', "an old or damaged saved note never stops the page"],
  ['grow($("popText")); clampBox(); });', 'clampBox(); });', "the comment field grows with its text"],
  ['!$("pop").hidden && ev.key === "Enter"', 'ev.key === "Enter"', "a fast double Command+Enter sends one note", [['$("popText").value.trim(); $("popText").value = "";', '$("popText").value.trim();']]],
  [".pop{box-sizing:border-box;position:fixed;", ".pop{position:fixed;", "popovers fit a 390 px screen"],
  ['{ $("hl").style.display = "none"; drawPill(); }, true);', '{ $("hl").style.display = "none"; }, true);', "the group pill follows the page copy when it scrolls"],
  ["ro = new d.defaultView.ResizeObserver(follow); ro.observe(d.documentElement);", "", "the marks follow their parts when the page copy changes layout"],
  ['addEventListener("resize", follow);', "", "the open comment box and the marks follow a window resize", [["ro = new d.defaultView.ResizeObserver(follow); ro.observe(d.documentElement);", ""]]],
  ["\nnumberAll();", "", "every note has one number"],
  [".pop.pcbox,#askPanel,.bump{animation:none}}", ".pcbox,#askPanel,.bump{animation:none}}", "the comment box stops its pop with reduced motion"],
  ['d.addEventListener("keydown", (ev) => { if (ev.key === "Escape") escapeAll(); });', "", "Escape from inside the page copy closes the popover and resets its button"],
  ['function syncAria() { for (const [p, b] of POPS) $(b).setAttribute("aria-expanded", String(!$(p).hidden)); }', "function syncAria() {}", "Escape from inside the page copy closes the popover and resets its button"],
  // 0.5.4
  ['$("qSend").onclick = () => { const on = $("qPop").hidden;', '$("qSend").onclick = () => { if (needClick) return sendAll(); const on = $("qPop").hidden;', "the Click to send chip opens the list"],
  ["l = Math.max(0, r.left), t = Math.max(0, r.top), w = Math.min(v.clientWidth, r.right) - l, h = Math.min(v.clientHeight, r.bottom) - t;", "l = r.left, t = r.top, w = r.width, h = r.height;", "the hover box stays inside the page frame"],
  ['if (e === doc.documentElement) return "html"; if (e === doc.body) return "body";', "", "a picked page or body gets a valid selector"],
  ['if (pointing && d.body) { d.body.style.cursor = "crosshair"; d.body.style.userSelect = "none"; }', "", "Point clicked while a page loads"],
  ['if (on) focusIn($("gearPop"));', "", "opening a popover moves the keyboard focus into it"],
  ["#askPanel{max-height:60vh;overflow:auto;", "#askPanel{", "the Claude asks card with many questions stays on screen"],
  ['for (const p of ["pop", "qPop", "reqPop", "gearPop", "askPanel"]) $(p).hidden = true;', 'for (const p of ["pop", "qPop", "reqPop", "gearPop"]) $(p).hidden = true;', "opening one popover closes the Claude asks card"],
  ['aria-expanded="false" aria-controls="gearPop"><svg', 'aria-expanded="false"><svg', "the Requests and Settings buttons name the popover they open"],
  ['$("pointBtn").setAttribute("aria-label", on ? "Pointing (Esc ends)" : "Point and comment");', "", "while pointing, the Point button's aria-label says so"],
  ['c.ariaLabel = `Notes, ${n} ${sending ? "sending" : held ? "not sent" : needClick ? "waiting, click to send" : "waiting"}`;', "c.ariaLabel = c.title;", "the Notes chip keeps one aria-label"],
  ["--pc-ph:#636E82;", "--pc-ph:#A9B2C2;", "the placeholder in the comment box has contrast"],
  ["--bad:#B84F00;", "--bad:#D55E00;", "white text on the orange badge"],
  ['M21 4h-7M10 4H3M21 12h-9M8 12H3M21 20h-5M12 20H3M14 2v4M8 10v4M16 18v4', 'M3 3', "the Settings button is an icon button with a sliders drawing"],
  ['held = false; $("qErr").textContent = ""; saveQueue(); arm();', "held = false; saveQueue(); arm();", "a new note clears the old Not sent error"],
  ['needClick = false; $("qErr").textContent = ""; saveQueue(); };', "needClick = false; saveQueue(); };", "Delete all clears the old Not sent error"],
  ['$("popText").addEventListener("input", () => { $("popErr").textContent = ""; });', "", "typing in the comment box clears its error message"],
  ['c.setAttribute("aria-hidden", "true"); c.removeAttribute("role");', "", "the ◐ SENT picture is hidden from screen readers"],
  ['$("qList").querySelector("li textarea")?.closest("li").querySelector(".qacts .linkbtn").click();', "", "Escape while a note is being edited saves the edit"],
  [' || !!$("qList").querySelector("textarea");', ";", "an open edit holds the send timer"],
  // 0.6
  ['id="toolBtn" type="button" aria-pressed="false" aria-label="Comment on this tool"', 'id="toolBtn" type="button" aria-pressed="false"', "the tool note button exists, with an aria-label"],
  ["border:2px dashed var(--bad);border-radius:6px;background:#B84F000f", "border:2px solid var(--bad);border-radius:6px;background:#B84F000f", "tool mode shows a dashed orange outline"],
  ['if (toolMode) { ev.preventDefault(); ev.stopPropagation(); return; }', "", "tool mode never picks or opens the framed site"],
  ["if (n.id && KIT[n.id]) return [n, KIT[n.id]];", "", "tool mode picks a kit part and names it"],
  ['tools.push({ text, part: target.part, state: target.state, at: new Date().toISOString() }); save("tools", tools); renderTools();', "queue.push(x); saveQueue();", "a tool note is saved in its own list"],
  ["; ${innerWidth}x${innerHeight}; kit ${KIT_VERSION}`;", "`;", "a tool note records its state"],
  ["setTool(false); setPointing(false); for (const [p] of POPS)", "setPointing(false); for (const [p] of POPS)", "Escape leaves tool mode"],
  ["`Kit notes (${tools.length}) — kit ${KIT_VERSION}\\n`", "`Notes (${tools.length})\\n`", "Copy for Claude gives the tool notes as plain text"],
  ['$("tClear").onclick = () => { tools = []; renderTools(); };', '$("tClear").onclick = () => {};', "✕ Clear empties the tool notes"],
  ["  if (on) setTool(false);\n  pointing = on;", "  pointing = on;", "turning on page Point turns tool mode off"],
  ["if (on) setPointing(false); else if (target?.tool)", "if (false) setPointing(false); else if (target?.tool)", "turning on tool mode turns page Point off"],
  ['await D.fs.rename(f + ".page.tmp", f);', "", "with full access, Copy for Claude also saves the notes to kit-notes.md"],
  // 0.14.1
  ["    await saveToolFile();\n    const fresh", "    const fresh", TN.send],
  // 0.16.0
  ['if (!KIT_DIR || !(await D.fs.exists(abs(KIT_DIR) + "/.git"))) {', "if (true) {", KS.start],
  ['if (!KIT_DIR || !(await D.fs.exists(abs(KIT_DIR) + "/.git"))) {', "if (!KIT_DIR) {", KS.issue],
  ['$("tIssueUrl").textContent = ISSUES; $("tIssue").hidden = false;', "", KS.issue],
  ['fresh.forEach((x) => { x.sent = true; }); save("tools", tools);', "", KS.twice],
  ["`Read ${f} (every note, with its history). The new notes are:`", "`Read the notes file. The new notes are:`", KS.start],
  ['`Another batch of kit notes. Same steps as before. Read ${f}. The new notes are:\\n` + fresh.map(', '`Another batch of kit notes. Same steps as before. Read ${f}. The new notes are:\\n` + tools.map(', KS.msg],
  ['if (r.code !== 0 || !id) throw new Error((r.err || r.out).trim().slice(0, 600) || "No session id came back from Claude Code.");', "", KS.fail],
  ['catch (x) { e.textContent = "✖ Not sent: " +', 'catch (x) { e.textContent = "" + ', TN.noSend],
  ['const fresh = tools.filter((x) => !x.saved); if (!fresh.length) return 0;', 'const fresh = tools; if (!fresh.length) return 0;', TN.again],
  ["  if (c && pop.contains(c)) return [c, (c.id && KIT[c.id]) || ctlName(c)];\n", "", TN.pick],
  ["  if (c) c = c.parentElement.closest(\"label\") || c; // a switch is its whole label\n", "", TN.sw],
  ["  ev.preventDefault(); ev.stopPropagation();\n  if (tAte) return;", "  if (tAte) return;", TN.keep],
  ['document.addEventListener("mousedown", (ev) => { if (toolMode && $("pop").hidden && !ev.target.closest?.("#toolBtn")) ev.preventDefault(); }, true);', "", TN.slider],
  ["if (ev.shiftKey) { const i = tgroup.findIndex", "if (false) { const i = tgroup.findIndex", TN.group],
  ["for (const k of toolFrame(m)) tAdd(k);", "", TN.frame],
  ["#pop{z-index:36}", "#pop{z-index:20}", TN.small],
  ["const [l, t] = o.find((c) => free(c)) || o[0];", "const [l, t] = o[0];", TN.box],
  ["const k = toolMode && $(\"pop\").hidden ? kitPart(ev.target) : null, h = $(\"thl\");", "const k = toolMode && $(\"pop\").hidden ? (ev.target.closest?.(\".pop\") ? [ev.target.closest(\".pop\"), \"x\"] : kitPart(ev.target)) : null, h = $(\"thl\");", TN.hover],
  // 0.7
  ['S.setProperty("--ks", String(look.pt / 15));', '', LOOK_NAMES.size],
  ["width:min(calc(340px*var(--ks)),calc(100vw - 32px));border:0", "width:calc(340px*var(--ks));border:0", LOOK_NAMES.fit],
  [':root[data-kt="dark"]{--bg:#14181E;--ink:#E8ECF0;--muted:#A3ADB8;--line:#4A5563;--card:#1C222A;', ':root[data-kt="darkx"]{--bg:#14181E;--ink:#E8ECF0;--muted:#A3ADB8;--line:#4A5563;--card:#1C222A;', LOOK_NAMES.vars],
  [':root[data-kt="dark"]{--bg:#14181E;--ink:#E8ECF0;', ':root[data-kt="dark"]{--bg:#14181E;--ink:#5A6470;', LOOK_NAMES.contrast],
  ['SH.set("kit.look", JSON.stringify(look));', "", LOOK_NAMES.reload],
  ['$("lookReset").onclick = () => { look = { ...LOOK_DEF }; $("lblChk").checked = false; $("lblChk").onchange(); applyLook(); };', '$("lookReset").onclick = () => {};', LOOK_NAMES.reset],
  ['$("lookPtUp").onclick = () => { look.pt += 1; applyLook(); };', '$("lookPtUp").onclick = () => {};', LOOK_NAMES.pt],
  ['PT_MAX = 24, clampPt', 'PT_MAX = 999, clampPt', LOOK_NAMES.pt],
  ['function readLook() { look = { ...LOOK_DEF };', 'function readLook() { look = { ...LOOK_DEF, pt: 15 };', LOOK_NAMES.def],
  ['const pr = LOOK_SIZES.find((x) => x[0] === l.size); if (Number.isFinite(Number(l.pt))', 'const pr = LOOK_SIZES.find((x) => x[0] === l.size); if (false', LOOK_NAMES.ptReload],
  // 0.8 (BREAK_FROM = the index of the first of these seven)
  ['const waitStops = () => pointing || !$("qPop").hidden', 'const waitStops = () => !$("qPop").hidden', QUICK_NAMES.pause],
  ["const plan = await quickStep(q); if (plan) q.forEach", "const plan = (await Promise.all(q.map((x) => quickStep([x]))))[0]; if (plan) q.forEach", QUICK_NAMES.one],
  ["startChange(queueText(q, plan))", "startChange(queueText(q))", QUICK_NAMES.group],
  ["l.length === n && new Set(l).size === n && ", "", QUICK_NAMES.bad],
  ["sleep(__review.quickWait).then(() => null)", "new Promise(() => {})", QUICK_NAMES.slow],
  ['function setAgent(a) { SH.set("kit.agent", a); paintMark(); }', "function setAgent(a) { paintMark(); }", QUICK_NAMES.marks],
  ["(a.model && !model)", "false", QUICK_NAMES.agent],
  // 0.10 (BREAK_FROM = the index of the first of these six)
  ["w: Math.max(0, Math.min(vw, r.right) - x),", "w: vw + 1000,", NF.write],
  ['if (k === "queue" || k === "sent") notesDirty();', 'if ((k === "queue" || k === "sent") && !window.__nw1) { window.__nw1 = 1; notesDirty(); }', NF.rewrite],
  ["function notesDirty() { if (!nwTimer && ready && D?.fs) nwTimer", "function notesDirty() { if (!nwTimer) nwTimer", NF.none, [["nwTimer = 0; if (!ready || !D?.fs) return;", "nwTimer = 0;"]]],
  ['(isCollected(x) ? "◐ with the worker · " : "◐ Sent, waiting for DONE · ")', '"◐ Sent, waiting for DONE · "', NF.shown],
  ["await connect(); await collectTick(); const q = queue.slice();", "await connect(); const q = queue.slice();", NF.push, [["const mv = queue.filter(isCollected);", "const mv = [];"]]],
  ['if (!(await D.fs.exists(abs(SITE.dir) + "/.git"))) return "";', 'return "";', NF.git],
  // 0.11
  ['typeof e.id === "string" && e.id && typeof e.title', 'typeof e.id === "string" && typeof e.title', NF.news],
  ['&& !wnSeen.has(e.id) && !wnShown.some', '&& !wnShown.some', NF.once],
  // 0.12 and 0.14 (BREAK_FROM = the index of the first of these)
  [':root[data-kh="0"]{--shp:none;--shc:none}', ':root[data-kh="0"]{--shpx:none;--shc:none}', LOOK_NAMES.shadow],
  ['data-km="0"] :is(', 'data-km="9"] :is(', LOOK_NAMES.motion],
  [':root[data-ko="1"]{--kbd:1px solid rgb(var(--ink-rgb)/.35)}', ':root[data-ko="1"]{--kbd:0 solid rgb(var(--ink-rgb)/.35)}', LOOK_NAMES2.outline],
  ['<span class="tl">Button outlines</span>', '<span class="tl">Outlines</span>', LOOK_NAMES2.styles],
  ['.look .seg button[aria-pressed="true"]{background:color-mix(in srgb,var(--accent) 18%,transparent);color:var(--ink);font-weight:700;', '.look .seg button[aria-pressed="true"]{background:color-mix(in srgb,var(--accent) 18%,transparent);color:var(--ink);font-weight:500;', LK.seg],
  ['.look .seg .lg{', '.look .seg button[aria-pressed="true"]::after{content:"";position:absolute;left:50%;bottom:1px;width:.83em;height:2px;background:var(--accent)}.look .seg .lg{', LK.seg],
  ["flex:none;width:calc(40px*var(--ks)*var(--kb,1));aspect-ratio:1;", "flex:none;min-width:calc(52px*var(--ks)*var(--kb,1));aspect-ratio:auto;", LK.circle],
  ['$("agBtn").title = $("agBtn").ariaLabel = "AI agent: " + nm;', '$("agBtn").title = "AI agent: " + nm;', LK.agent],
  ['() => { setAgent(k); agOpen(false); }', '() => { setAgent(k); }', LK.agentPick],
  ['const CB_MIN = 12, CB_MAX = 28,', 'const CB_MIN = 12, CB_MAX = 99,', LK.cbset],
  ['<div class="row"><button class="btn rnd" id="popCancel"', '<div class="row"><button class="btn" id="popFontUp">A+</button><button class="btn rnd" id="popCancel"', LK.cbbox],
  ['look.outline = l.outline === true || l.style === "outline";', 'look.outline = l.outline === true;', LK.cbOld],
  ['f.forEach((r) => reqHide.add(r.n));', '', RQ.clear],
  ['save("req-hidden", [...reqHide]); renderR', 'renderR', RQ.persist],
  ['reqAsk(true); $("reqNo").focus(); };', '$("reqSure").onclick(); };', RQ.ask],
  ['$("reqNo").onclick = () => { reqAsk(false);', '$("reqNo").onclick = () => { queue = []; reqAsk(false);', RQ.no],
  ['queue = queue.filter(isCollected); if (!queue.length) { held', 'if (!queue.length) { held', RQ.sure],
  ["height:calc(40px*var(--ks)*var(--kb,1));min-height:0;padding:0;border:var(--kbd,0)", "height:calc(40px*var(--ks));min-height:0;padding:0;border:var(--kbd,0)", LOOK_NAMES.bsize],
  ["border-radius:var(--kr,999px);background:var(--kbg,transparent)", "border-radius:999px;background:var(--kbg,transparent)", LOOK_NAMES.round],
  ["gap:calc(4px*var(--kd,1));padding-block", "gap:4px;padding-block", LOOK_NAMES.space],
  ["padding-block:calc(5px*var(--kp,1));", "padding-block:5px;", LOOK_NAMES.barh],
  ["look.shadow = l.shadow !== false;", "look.shadow = true;", LOOK_NAMES.persist],
  ["look = { ...LOOK_DEF }; $(\"lblChk\").checked = false;", "look = { ...LOOK_DEF, kb: look.kb }; $(\"lblChk\").checked = false;", LOOK_NAMES.reset2],
  ["look.motion = l.motion !== false;", "look.motion = !!l.motion;", LOOK_NAMES.old],
  ['S.setProperty("--kb", String(look.kb / 100));', 'S.setProperty("--kb", String(look.kb / 100)); $("view").contentDocument.getElementById("title").style.color = look.kb > 120 ? "red" : "";', LOOK_NAMES.ctlApp],
  // 0.14: the look of the bar and Settings (Hairline bar, Glass buttons)
  ['const LOOK_THEMES = [["light", "Light"], ["dark", "Dark"], ["auto", "Auto"]];', 'const LOOK_THEMES = [["light", "Light"], ["dark", "Dark"], ["auto", "Auto"], ["teal", "Teal"]];', LOOK_NAMES.themes],
  [':root[data-kt="dark"]{--bg:#14181E;--ink:#E8ECF0;--muted:#A3ADB8;--line:#4A5563;--card:#1C222A;', ':root[data-kt="dark"]{--bg:#14181E;--ink:#E8ECF0;--muted:#A3ADB8;--line:#4A5563;--card:#FFFFFF;', LOOK_NAMES.dark],
  ["border:var(--kbd,0);border-radius", "border:1px solid var(--ink);border-radius", LOOK_NAMES.noborder],
  ['[aria-expanded="true"]::after{content:"";position:absolute;bottom', '[aria-expanded="true"]::after{content:none;position:absolute;bottom', LOOK_NAMES.dot],
  ['.look .agmenu .lg{width:1.3em;height:1.3em;flex:none}', '.look .agmenu .lg{display:none}', LOOK_NAMES.agent],
  ['const themeOf = (t) => (t === "dark" || t === "auto" ? t : "light");', 'const themeOf = (t) => t;', LOOK_NAMES.oldTheme],
  ['id="kbSize" min="80" max="140" step="5" aria-label="Button size"', 'id="kbSize" min="80" max="140" step="5"', LOOK_NAMES.names],
  ["overflow-y:auto;overscroll-behavior:contain", "overflow-y:visible;overscroll-behavior:contain", LOOK_NAMES.scroll],
  ...WAIT_BREAKS,
];
const base = readFileSync(join(out, "review.html"), "utf8");
const fake = readFileSync(join(kit, "templates", "qa", "fake.js"), "utf8") + '\nwindow.claude = { use: async (n) => (n === "desktop" ? window.__deskFake : null) };\n';
function preview(brk, granted) { // the fake desktop layer and a stand-in for window.claude.use, then the page itself
  let page = base;
  if (brk) for (const [a, b] of [[brk[0], brk[1]], ...(brk[3] || [])]) { if (!page.includes(a)) throw new Error("break not found: " + a); page = page.replace(a, b); } // brk[3]: more damage for the same break
  writeFileSync(join(out, "preview.html"), page.replace('<html lang="en">', '<html lang="en"><script>' + (granted ? "" : "window.__granted = false;\n") + fake.replace(/<\//g, "<\\/") + "</script>"));
}

const fits = (id) => `(() => { const e = document.getElementById("${id}"), r = e.getBoundingClientRect(); return !e.hidden && r.width > 0 && r.left >= 0 && r.right <= innerWidth + .5; })()`;
// Open a popover, click inside the page copy (so the keys go there), press Escape: the popover must close and its button must say so.
const escCheck = (btn, pop, label) => [`click=#${btn}`, "wait=500", "click=frame:#title", `eval=(window.__o = !document.getElementById("${pop}").hidden && document.getElementById("${btn}").getAttribute("aria-expanded") === "true", "ok")`, "key=Escape",
  `eval=(() => { try { return (window.__o && document.getElementById("${pop}").hidden && document.getElementById("${btn}").getAttribute("aria-expanded") === "false") ? "✔ PASS Escape from inside the page copy closes the popover and resets its button: ${label}" : "✖ FAIL Escape from inside the page copy closes the popover and resets its button: ${label}"; } catch (e) { return "✖ FAIL Escape from inside the page copy closes the popover and resets its button: ${label} (" + e.message + ")"; } })()`];
const check = (name, js) => `eval=(() => { try { return (${js}) ? "✔ PASS ${name}" : "✖ FAIL ${name}"; } catch (e) { return "✖ FAIL ${name} (" + e.message + ")"; } })()`;
const F = 'document.querySelector("iframe").contentDocument';
const steps = [
  check("the bar shows no words by default: only icons, counts, and numbers", `["pointBtn", "reqBtn", "gearBtn"].every((id) => !/[A-Za-z]{3,}/.test(document.getElementById(id).innerText))`),
  `eval=__review.sendWait = 1500, window.__haiku = '{"notes":[{"n":1,"size":"large"}],"groups":[[1]]}', "ok"`, "wait=400",
  "clicktext=Point and comment",
  `eval=(${F}.querySelector("#title").dispatchEvent(new PointerEvent("pointermove", { bubbles: true })), "ok")`, // the pointer is over the part, so the hover box shows
  "click=frame:#title", "type=#popText::Make the title bigger",
  check("the comment box names the part in plain words, no code", `(() => { const t = document.getElementById("popWhat").textContent; return t.length > 0 && !t.includes("<") && !t.includes("#") && document.getElementById("pop").dataset.what.includes("<h1#title") && !!${F}.querySelector(".__rv-out.__rv-pick") && document.querySelector(".gpill").textContent === "1 part"; })()`),
  check("the hover box is hidden once the comment box opens", `getComputedStyle(document.getElementById("hl")).display === "none"`),
  check("Cancel and Send are round 34px icon buttons with an aria-label, a title, and an icon", `["popCancel", "popGo"].every((id) => { const b = document.getElementById(id); return Math.abs(b.offsetWidth - 34 * parseFloat(getComputedStyle(document.documentElement).getPropertyValue("--ks"))) <= 1.5 && b.offsetHeight === b.offsetWidth && !!b.querySelector("svg") && !b.querySelector(".lb").offsetWidth && b.getAttribute("aria-label") === (id === "popCancel" ? "Cancel" : "Send") && b.title.length > 5; }) && document.getElementById("popGo").getAttribute("aria-keyshortcuts") === "Meta+Enter Control+Enter"`),
  check("the comment field stays inside the card, with short text", `(() => { const a = document.getElementById("popText").getBoundingClientRect(), b = document.getElementById("pop").getBoundingClientRect(); return a.width > 0 && a.right <= b.right + .5 && a.left >= b.left - .5; })()`),
  check("the comment field grows with its text and shrinks back", `(() => { const t = document.getElementById("popText"), v = t.value, h0 = t.offsetHeight; t.value = v + "\\nline two\\nline three"; t.dispatchEvent(new Event("input")); const h1 = t.offsetHeight; t.value = v; t.dispatchEvent(new Event("input")); return h1 > h0 + 30 && h1 <= 131 && t.offsetHeight === h0; })()`),
  "click=#popGo",
  check("the hover box stays hidden after Send", `getComputedStyle(document.getElementById("hl")).display === "none"`),
  check("each icon button has an aria-label and a title with the full words", `["pointBtn", "reqBtn", "gearBtn"].every((id) => { const b = document.getElementById(id); return (b.getAttribute("aria-label") || "").length > 2 && (b.title || "").length > 2; })`),
  check("Send shows ◐ SENT (Cancel hidden) in a copy of the box, while the real box is already closed", `(() => { const c = document.querySelector(".pcsent"); return !!c && c.textContent.includes("◐ SENT") && c.querySelector(".btn:not(.sent)").hidden && document.getElementById("pop").hidden; })()`),
  check(PK.sendEnds, `document.getElementById("pointBtn").getAttribute("aria-pressed") === "false" && /^◐ 1 note · send in \\d+ s$/.test(document.getElementById("qSend").title) && __bg.length === 0`),
  "clicktext=Point and comment", "wait=400", // Point is turned on again, to test that the wait holds while Point is on
  check("one Send: the note waits while Point is on (the chip says ⏸), and a pin shows in the page", `document.getElementById("qSend").title === "⏸ 1 note wait" && ${F}.querySelectorAll(".__rv-pin").length === 1 && !document.getElementById("qBtn")`),
  "wait=700",
  check(NF.none, `Object.keys(__mem).filter((k) => k.includes("/.kit/")).length === 0`),
  "key=Escape", "wait=300",
  check("when Point ends, the chip counts down", `/^◐ 1 note · send in \\d s$/.test(document.getElementById("qSend").title)`),
  "wait=2300",
  check("without full access the timer asks for one click, and starts nothing", `document.getElementById("qSend").title === "● Click to send 1 note" && __bg.length === 0`),
  "click=#qSend",
  check("the Click to send chip opens the list, with a Send now button", `!document.getElementById("qPop").hidden && !!document.getElementById("qNow").offsetParent && __bg.length === 0`),
  "click=#qNow", "wait=700",
  check("notes added before full access are sized before they go", `__bg.length === 1 && __bg[0].includes("(large)")`),
  check("that click sends the note to ONE new worker, with the ask.py rule in its brief", `__runs.filter((r) => r.startsWith("claude --bg -n Test Site change")).length === 1 && __bg[0].includes("Make the title bigger") && __bg[0].includes("/ask.py ask") && document.getElementById("qSend").hidden`),
  `eval=(document.getElementById("lblChk").click(), "ok")`,
  check("the toggle shows the words: Show word labels puts a word beside each icon", `document.body.classList.contains("labels") && /Point/.test(document.getElementById("pointBtn").innerText) && document.getElementById("reqBtn").innerText.includes("Requests") && document.getElementById("qSend").innerText.includes("Notes")`),
  `eval=(document.getElementById("lblChk").click(), "ok")`,
  check("the pin keeps ◐ until the change is DONE", `${F}.querySelectorAll(".__rv-pin i").length === 1`),
  // The worker marks its row DONE: the stamp lands on the part (Site Review has no tour), then the marks fade.
  `eval=window.__ledger = "# L\\n\\n## Rows\\n| # | Request | Status | Where |\\n|---|---|---|---|\\n| " + __review.nid(__review.sent()[0] || {}) + " | Make the title bigger | DONE abc1234 | |\\n", "ok"`, "wait=1600",
  check("when the change is DONE, a tilted ✔ DONE stamp lands on the changed part", `(() => { const s = ${F}.querySelector(".__rv-stamp"); return !!s && s.textContent === "✔ DONE" && getComputedStyle(s).borderTopColor === "rgb(255, 255, 255)" && s.getBoundingClientRect().height > 0; })()`),
  "wait=2400",
  check("then the stamp and the ◐ pin are gone", `!${F}.querySelector(".__rv-stamp") && ${F}.querySelectorAll(".__rv-pin i").length === 0`),
  "clicktext=Point and comment", "click=frame:p.lead", "type=#popText::Delete me", "click=#popGo",
  "clicktext=Point and comment", "click=frame:#title", "type=#popText::Edit me", "click=#popGo", "wait=400",
  check("a note that only waits runs no quick call: the call is made once, when the wait ends", `__sizeAsks.length === 1 && __review.queue().every((x) => x.size === null)`),
  "click=#qSend", "wait=2300",
  check("the wait stops while the list is open", `__ptySpawns === 0 && __runs.filter((r) => r.includes("--bg")).length === 1 && document.getElementById("qSend").title === "⏸ 2 notes wait"`),
  `click=[aria-label="Delete note 1"]`,
  check("✕ Delete removes the note and its pin", `__review.queue().length === 1 && __review.queue()[0].text === "Edit me" && ${F}.querySelectorAll(".__rv-pin").length === 1`),
  `click=[aria-label="Edit note 1"]`, `eval=(document.querySelector("#qList textarea") || {}).value = "The title in blue", "ok"`, `click=[aria-label="Edit note 1"]`,
  check("Edit saves the new text", `__review.queue()[0].text === "The title in blue"`),
  `eval=window.__agents = [{ id: "f0f0f0f0", pid: 4242, name: "Test Site change", state: "working" }], "ok"`,
  "key=Escape", "wait=4500",
  check("the notes go by themselves after the wait, into the running worker, large first", `__ptySpawns === 1 && __pty[0].includes("The title in blue") && __pty[0].includes("(large)") && __pty[0].includes("ask the person one question in the page")`),
  "clicktext=Point and comment",
  "drag=frame:#title::frame:p.lead",
  check("drag select inside the page puts a select box with EIGHT handles on each part", `${F}.querySelectorAll(".__rv-sel").length === 2 && [...${F}.querySelectorAll(".__rv-sel")].every((b) => b.querySelectorAll("i").length === 8) && document.getElementById("popWhat").textContent.startsWith("2 parts") && document.querySelector(".gpill").textContent === "2 selected"`),
  ...(process.env.SHOTS ? [`shot=${join(process.env.SHOTS, "site-drag.png")}`] : []),
  "click=#popCancel",
  "drag=@frame:a::frame:#tag",
  check("a drag that starts on a link draws the frame and picks what is inside", `${F}.querySelectorAll(".__rv-sel").length === 1 && document.getElementById("pop").dataset.what.includes("<span#tag") && !${F}.querySelector(".__rv-marq")`),
  "click=#popCancel",
  "drag=frame:#list",
  check("a part inside a picked part is not picked again", `${F}.querySelectorAll(".__rv-sel").length === 1 && document.getElementById("pop").dataset.what.includes("<ul#list")`),
  "click=#popCancel",
  "shiftclick=frame:#title", "shiftclick=frame:#list",
  check("Shift-click builds a group, with an outline on each part, a Group of 2 pill, and no comment box yet", `${F}.querySelectorAll(".__rv-out.__rv-pick").length === 2 && document.querySelector(".gpill").textContent === "Group of 2" && document.getElementById("pop").hidden`),
  "click=frame:p.lead",
  check("a plain click on the last part opens one comment box for the group", `!document.getElementById("pop").hidden && document.getElementById("popWhat").textContent.startsWith("3 parts")`),
  "click=#popCancel", "key=Escape",
  `eval=__put(__review.askDir() + "/q-1.json", JSON.stringify({ id: "q-1", text: "Should the team heading be larger?", point: '/about/ · <h2#team> "Team"', choices: ["Make it larger", "Keep it"], demo: { dx: 0, dy: 0, dw: 60, dh: 10 }, created: "2026-01-01T00:00:00Z" })), "ok"`,
  "wait=1800",
  check("a question opens the card and goes to the page it is about", `!document.getElementById("askPanel").hidden && document.getElementById("page").value === "about/" && document.getElementById("askBadge").textContent === "1"`),
  check("Claude's arrow is ORANGE and carries a Claude tag, and the asked part has the orange long-short dash outline", `getComputedStyle(document.querySelector("#claude-cursor path")).fill === "rgb(255, 159, 10)" && document.querySelector("#claude-cursor span").textContent === "Claude" && getComputedStyle(${F}.querySelector(".__rv-mark .__rv-out.claude .dash")).strokeDasharray.split(/[ ,]+/).length === 4`),
  check("the part gets the outline, Claude's arrow, and a ghost of the idea", `!!${F}.querySelector(".__rv-mark") && !!${F}.querySelector(".__rv-ghost") && document.getElementById("claude-cursor").style.opacity === "1"`),
  ...(process.env.SHOTS ? [`shot=${join(process.env.SHOTS, "site-ask.png")}`] : []),
  "clicktext=Keep it", "wait=600",
  check("a choice is written into the question file", `JSON.parse(__mem[__review.askDir() + "/q-1.json"]).answer === "Keep it" && document.getElementById("askPanel").hidden`),
  // Command+Enter and Ctrl+Enter send a comment. Plain Enter is a new line.
  `eval=window.__n0 = __review.queue().length, "ok"`,
  "clicktext=Point and comment", "click=frame:#team", "type=#popText::Key test", "key=Enter",
  check("plain Enter does not send: the box stays open and the note count is the same", `!document.getElementById("pop").hidden && __review.queue().length === __n0 && document.getElementById("popText").value.includes("\\n")`),
  `eval=(document.getElementById("popText").value += "W".repeat(400), "ok")`,
  check("the comment field stays inside the card, with very long text", `(() => { const a = document.getElementById("popText").getBoundingClientRect(), b = document.getElementById("pop").getBoundingClientRect(); return a.width > 0 && a.right <= b.right + .5 && a.left >= b.left - .5; })()`),
  "key=Meta+Enter",
  check("Command+Enter in the comment box sends the note", `document.getElementById("pop").hidden && __review.queue().length === __n0 + 1 && !!document.querySelector(".pcsent")`),
  "clicktext=Point and comment", "click=frame:p", "type=#popText::Ctrl key test", "key=Control+Enter",
  check("Ctrl+Enter in the comment box sends the note", `document.getElementById("pop").hidden && __review.queue().length === __n0 + 2`),
  "clicktext=Point and comment", // Send ended Point; the next checks need it on
  // The whole page can be picked; its name must not carry the page's style text.
  `eval=(document.getElementById("hl").style.display = "block", ${F}.documentElement.dispatchEvent(new MouseEvent("click", { bubbles: true, clientX: 5, clientY: 5 })), "ok")`,
  check("the hover box is hidden once the comment box opens, even with no scroll", `getComputedStyle(document.getElementById("hl")).display === "none"`),
  check("a picked page keeps its style text out of its name", `(() => { const w = document.getElementById("pop").dataset.what; return !document.getElementById("pop").hidden && w.includes("<html") && !w.includes("{") && !w.includes("__rv"); })()`),
  check("a picked page or body gets a valid selector: html or body", `(() => { const d = ${F}, a = __review.selOf(d.documentElement), b = __review.selOf(d.body); return a === "html" && b === "body" && d.querySelector(a) === d.documentElement && d.querySelector(b) === d.body; })()`),
  "click=#popCancel",
  // The hover box follows the pointer over a part, and goes when the pointer leaves the page copy.
  `eval=(${F}.querySelector("h1, h2").dispatchEvent(new PointerEvent("pointermove", { bubbles: true })), "ok")`,
  check("the hover box shows over a part while pointing", `getComputedStyle(document.getElementById("hl")).display === "block"`),
  `eval=(${F}.documentElement.dispatchEvent(new Event("mouseleave")), "ok")`,
  check("the hover box hides when the pointer leaves the page copy", `getComputedStyle(document.getElementById("hl")).display === "none"`),
  // 0.5.4: the hover box is clipped to the frame, and Point clicked while a page loads.
  `eval=(${F}.body.style.minHeight = "3000px", ${F}.defaultView.scrollTo(0, 300), "ok")`, "wait=300",
  `eval=(${F}.documentElement.dispatchEvent(new PointerEvent("pointermove", { bubbles: true })), "ok")`,
  check("the hover box stays inside the page frame, even for a part taller than the frame", `(() => { const h = document.getElementById("hl"), a = h.getBoundingClientRect(), f = document.getElementById("view").getBoundingClientRect(); return getComputedStyle(h).display === "block" && a.top >= f.top - .5 && a.bottom <= f.bottom + .5 && a.left >= f.left - .5 && a.right <= f.right + .5; })()`),
  `eval=(__review.go("about/"), document.getElementById("pointBtn").click(), "ok")`, "wait=900",
  check("Point clicked while a page loads: the new page gets the crosshair and no text selection", `${F}.body.style.cursor === "crosshair" && ${F}.body.style.userSelect === "none" && document.getElementById("pointBtn").getAttribute("aria-pressed") === "true"`),
  check("while pointing, the Point button's aria-label says so", `document.getElementById("pointBtn").getAttribute("aria-label") === "Pointing (Esc ends)"`),
  // A sent note whose worker never wrote a DONE row waits for ever. It shows the chip after a while, and ✕ Clear takes it away.
  `eval=(localStorage.setItem("site-review-Test Site-queue", "[]"), localStorage.setItem("site-review-Test Site-page", '""'),localStorage.setItem("site-review-Test Site-sent", JSON.stringify([{ text: "Stuck note", where: "/ · <h1#title> Example", page: "", sels: ["#title"], b: Date.now() - 700000, done0: 0, no: 1 }])), "ok")`,
  "reload", "wait=900",
  check("a stuck sent note keeps its ◐ pin and shows the chip", `${F}.querySelectorAll(".__rv-pin i").length === 1 && !document.getElementById("qSend").hidden && document.getElementById("qSend").title.includes("1 sent note wait for DONE")`),
  "click=#qSend",
  check("the notes list shows it as ◐ Sent, waiting for DONE, with a ✕ Clear button", `document.getElementById("qList").textContent.includes("◐ Sent, waiting for DONE") && !!document.querySelector('[aria-label="Clear sent note 1"]')`),
  `click=[aria-label="Clear sent note 1"]`, "wait=400",
  check("a stuck sent note can be cleared: the ◐ pin, the chip, and the saved note go", `${F}.querySelectorAll(".__rv-pin").length === 0 && document.getElementById("qSend").hidden && document.getElementById("qPop").hidden && localStorage.getItem("site-review-Test Site-sent") === "[]"`),
  // 0.5.3: an old or damaged saved note, note numbers, the comment box, marks that follow the layout, Escape, a narrow screen, reduced motion.
  `eval=(localStorage.setItem("site-review-Test Site-seq", "0"), localStorage.setItem("site-review-Test Site-queue", JSON.stringify([{ text: "old note" }, { text: "b", where: 5, sels: "#title", pins: "nope", page: "" }, { text: 7 }, null])), localStorage.setItem("site-review-Test Site-sent", JSON.stringify([{ text: "s1", no: 1, where: "/ · <h1#title> Example", page: "", sels: ["#title"], b: Date.now() - 700000, done0: 0 }, { text: "s2" }])), localStorage.setItem("site-review-Test Site-page", '""'), "ok")`,
  "reload", "wait=900", `eval=__review.sendWait = 600000, "ok"`,
  check("an old or damaged saved note never stops the page: it loads and the usable notes stay", `!!${F}.getElementById("title") && __review.queue().length === 2 && __review.sent().length === 2 && __review.queue().every((x) => typeof x.where === "string" && Array.isArray(x.sels) && Array.isArray(x.pins)) && __review.sent().every((x) => typeof x.where === "string")`),
  "click=#qSend",
  check("every note has one number: no two are the same", `(() => { const n = [...__review.sent(), ...__review.queue()].map((x) => x.no); return n.length === 4 && new Set(n).size === 4 && n.every(Number.isInteger); })()`),
  check("every note has one number: the list shows it for waiting and sent notes", `(() => { const t = document.getElementById("qList").textContent; return /3\\. old note/.test(t) && /1\\. s1/.test(t) && /2\\. s2/.test(t); })()`),
  "click=#qSend",
  "clicktext=Point and comment", "click=frame:#title", "type=#popText::Numbered", `eval=(document.getElementById("qErr").textContent = "✖ Not sent: old", "ok")`, "click=#popGo",
  check("every note has one number: a new note continues after the highest", `__review.queue().at(-1).no === 5`),
  check("a new note clears the old Not sent error", `document.getElementById("qErr").textContent === ""`),
  "key=Escape", "wait=300",
  `eval=(window.__a1 = document.getElementById("qSend").getAttribute("aria-label"), window.__t1 = document.getElementById("qSend").title, "ok")`, "wait=1300",
  check("the Notes chip keeps one aria-label while the countdown runs", `__t1 !== document.getElementById("qSend").title && /^Notes, \\d+ waiting$/.test(__a1) && __a1 === document.getElementById("qSend").getAttribute("aria-label")`),
  "clicktext=Point and comment",
  check("the Requests and Settings buttons name the popover they open", `["reqBtn:reqPop", "gearBtn:gearPop"].every((s) => { const [b, p] = s.split(":"); return document.getElementById(b).getAttribute("aria-controls") === p; })`),
  check("the Settings button is an icon button with a sliders drawing", `(() => { const g = document.getElementById("gearBtn"), d = (g.querySelector("svg.ic path") || {}).getAttribute?.("d") || ""; return g.classList.contains("ibtn") && d.split("M").length > 8 && !g.textContent.includes("⚙"); })()`),
  "click=frame:p.lead", "type=#popText::Box test", "wait=400",
  `eval=(window.__cr = (a, b) => { const l = (s) => { const [r, g, bl] = s.match(/[\\d.]+/g).slice(0, 3).map((v) => { v /= 255; return v <= .03928 ? v / 12.92 : ((v + .055) / 1.055) ** 2.4; }); return .2126 * r + .7152 * g + .0722 * bl; }, x = l(a), y = l(b); return (Math.max(x, y) + .05) / (Math.min(x, y) + .05); }, "ok")`,
  check("the placeholder in the comment box has contrast 4.5 to 1 on its field", `__cr(getComputedStyle(document.getElementById("popText"), "::placeholder").color, getComputedStyle(document.getElementById("popText")).backgroundColor) >= 4.5`),
  check("white text on the orange badge, and orange error text, have contrast 4.5 to 1", `(() => { const b = getComputedStyle(document.getElementById("askBadge")), e = getComputedStyle(document.getElementById("popErr")); return __cr(b.color, b.backgroundColor) >= 4.5 && __cr(e.color, "rgb(255, 255, 255)") >= 4.5; })()`),
  `eval=(() => { const p = document.getElementById("pop"), t = document.getElementById("popText"); p.style.top = innerHeight - 130 + "px"; t.value = "line\\n".repeat(10); t.dispatchEvent(new Event("input")); return "ok"; })()`,
  check("the comment box stays inside the window as the field grows: Cancel and Send stay visible", `["pop", "popCancel", "popGo"].every((id) => document.getElementById(id).getBoundingClientRect().bottom <= innerHeight)`),
  `eval=(window.__n1 = __review.queue().length, (() => { const t = document.getElementById("popText"); for (let i = 0; i < 2; i++) t.dispatchEvent(new KeyboardEvent("keydown", { key: "Enter", metaKey: true, bubbles: true })); })(), "ok")`,
  check("a fast double Command+Enter sends one note", `__review.queue().length === __n1 + 1`),
  "clicktext=Point and comment", // Send ended Point; the next checks need it on
  // The marks follow the page copy: scroll (the pill is fixed), a layout change, and a window resize with the comment box open.
  `eval=(${F}.body.style.cssText += ";padding-top:200px;min-height:3000px", "ok")`, "shiftclick=frame:#title", "wait=300",
  `eval=(${F}.defaultView.scrollTo(0, 100), "ok")`, "wait=300",
  check("the group pill follows the page copy when it scrolls", `Math.abs(document.querySelector(".gpill").getBoundingClientRect().top - (document.querySelector("iframe").getBoundingClientRect().top + ${F}.querySelector("#title").getBoundingClientRect().top - 34)) < 2`),
  `eval=(${F}.body.style.paddingTop = "100px", "ok")`, "wait=300",
  check("the marks follow their parts when the page copy changes layout", `Math.abs(${F}.querySelector(".__rv-out.__rv-pick").getBoundingClientRect().top - (${F}.querySelector("#title").getBoundingClientRect().top - 6)) < 2`),
  "click=frame:p.lead", "wait=400", "size=500x300", "wait=300",
  check("the open comment box and the marks follow a window resize", `(() => { const p = document.getElementById("pop"), r = p.getBoundingClientRect(); return !p.hidden && r.right <= innerWidth && r.bottom <= innerHeight && Math.abs(${F}.querySelector(".__rv-out.__rv-pick").getBoundingClientRect().top - (${F}.querySelector("#title").getBoundingClientRect().top - 6)) < 2; })()`),
  "click=#popCancel", "size=1000x700", "click=#pointBtn",
  ...escCheck("gearBtn", "gearPop", "Settings"),
  ...escCheck("reqBtn", "reqPop", "Requests"),
  ...escCheck("qSend", "qPop", "Notes"),
  "click=#gearBtn", "wait=200", `eval=(window.__f1 = document.getElementById("gearPop").contains(document.activeElement), "ok")`, "key=Escape",
  check("opening a popover moves the keyboard focus into it, and closing gives it back to its button", `window.__f1 && document.activeElement.id === "gearBtn"`),
  `eval=__put(__review.askDir() + "/q-2.json", JSON.stringify({ id: "q-2", text: "Second question?", choices: ["Yes", "No"], created: "2026-01-02T00:00:00Z" })), "ok"`, "wait=1800",
  "click=frame:#title", `eval=(window.__o = !document.getElementById("askPanel").hidden && document.getElementById("askBtn").getAttribute("aria-expanded") === "true", "ok")`, "key=Escape",
  check("Escape from inside the page copy closes the popover and resets its button: Claude asks", `window.__o && document.getElementById("askPanel").hidden && document.getElementById("askBtn").getAttribute("aria-expanded") === "false"`),
  "size=390x800", "wait=300",
  "click=#gearBtn", check("popovers fit a 390 px screen: Settings", fits("gearPop")),
  "click=#reqBtn", "wait=400", check("popovers fit a 390 px screen: Requests", fits("reqPop")),
  "click=#qSend", check("popovers fit a 390 px screen: Notes", fits("qPop")),
  `eval=__put(__review.askDir() + "/q-3.json", JSON.stringify({ id: "q-3", text: "Third question, a long one about the heading on this page, to see that the card fits?", choices: ["Yes", "No"], created: "2026-01-03T00:00:00Z" })), "ok"`, "wait=1800",
  check("popovers fit a 390 px screen: Claude asks", fits("askPanel")),
  `eval=(Array.from({ length: 12 }, (_, i) => __put(__review.askDir() + "/q-" + (i + 10) + ".json", JSON.stringify({ id: "q-" + (i + 10), text: "Question " + (i + 10) + " about the heading on this page, long enough to wrap?", choices: ["Yes", "No"], created: "2026-01-04T00:" + String(i + 10) + ":00Z" }))), "ok")`, "wait=2500",
  check("the Claude asks card with many questions stays on screen and scrolls", `(() => { const a = document.getElementById("askPanel"), r = a.getBoundingClientRect(); return !a.hidden && r.top >= 0 && r.bottom <= innerHeight && a.scrollHeight > a.clientHeight; })()`),
  `eval=(document.getElementById("gearBtn").click(), "ok")`, "wait=200", // by script: at this width the open lists lie over the bar
  check("opening one popover closes the Claude asks card", `document.getElementById("askPanel").hidden && !document.getElementById("gearPop").hidden`),
  "key=Escape",
  "size=1000x700", "click=#pointBtn", "click=frame:p.lead", "wait=400", "reduce=on", "wait=200",
  check("the comment box stops its pop with reduced motion", `!document.getElementById("pop").hidden && getComputedStyle(document.getElementById("pop")).animationName === "none"`),
  // The comment box error, the SENT picture, and the notes list while a note is edited.
  "click=#popGo", `eval=(window.__e1 = document.getElementById("popErr").textContent, "ok")`, "type=#popText::x",
  check("typing in the comment box clears its error message", `__e1.length > 3 && document.getElementById("popErr").textContent === ""`),
  `eval=__review.sendWait = 1200, "ok"`, "click=#popGo",
  check("the ◐ SENT picture is hidden from screen readers and is not a dialog", `(() => { const c = document.querySelector(".pcsent"); return !!c && c.getAttribute("aria-hidden") === "true" && !c.hasAttribute("role"); })()`),
  "click=#qSend", `click=[aria-label="Edit note 1"]`, `eval=(document.querySelector("#qList textarea").value = "Edited then Escape", "ok")`, "key=Escape",
  check("Escape while a note is being edited saves the edit", `__review.queue()[0].text === "Edited then Escape" && document.getElementById("qPop").hidden`),
  "clicktext=Point and comment", "click=frame:p.lead", "type=#popText::Fourth", "click=#popGo",
  "click=#qSend", `click=[aria-label="Edit note 1"]`, `eval=(document.querySelector("#qList textarea").value = "Pending edit", "ok")`, "click=#qSend", "wait=2500",
  check("an open edit holds the send timer, so the old text never goes", `document.getElementById("qSend").title.startsWith("⏸") && !!document.querySelector("#qList textarea")`),
  `eval=(document.getElementById("qErr").textContent = "✖ Not sent: old", "ok")`, "click=#qSend", "click=#qClear",
  check("Delete all clears the old Not sent error", `document.getElementById("qErr").textContent === ""`),  // 0.6: kit feedback. Tool mode points at the kit's own parts and keeps its notes apart from the site.
  "size=1000x700", "click=#gearBtn", "wait=200",
  check("the tool note button exists, with an aria-label, a title, and a wrench drawing", `(() => { const b = document.getElementById("toolBtn"); return b.classList.contains("ibtn") && b.getAttribute("aria-label") === "Comment on this tool" && b.title === "Comment on this tool" && !!b.querySelector("svg.ic path") && !/[A-Za-z]{3,}/.test(b.innerText); })()`),
  "click=#toolBtn", "wait=200",
  `eval=(window.__q0 = __review.queue().length, window.__r0 = __runs.length, window.__b0 = __bg.length, window.__pg0 = document.getElementById("page").value, document.getElementById("pointBtn").dispatchEvent(new PointerEvent("pointermove", { bubbles: true })), "ok")`,
  check("tool mode shows a dashed orange outline with the word Tool note on a kit part", `(() => { const h = document.getElementById("thl"), c = getComputedStyle(h); return c.display === "block" && c.borderTopStyle === "dashed" && c.borderTopColor === "rgb(184, 79, 0)" && getComputedStyle(h, "::after").content === '"Tool note"'; })()`),
  "click=frame:a", "wait=300",
  check("tool mode never picks or opens the framed site: a link click does nothing", `document.getElementById("pop").hidden && document.getElementById("page").value === __pg0 && ${F}.querySelectorAll(".__rv-pick").length === 0`),
  "click=#pointBtn", "wait=200",
  check("tool mode picks a kit part and names it: the Tool note box says Point button", `!document.getElementById("pop").hidden && document.getElementById("popWhat").textContent === "Point button" && document.getElementById("popLead").textContent === "Tool note on" && document.getElementById("pointBtn").getAttribute("aria-pressed") === "false" && document.getElementById("toolBtn").getAttribute("aria-pressed") === "true"`),
  "type=#popText::The point button is too small", "click=#popGo", "wait=200",
  check("a tool note is saved in its own list and does not enter the site queue or start a send", `(() => { const t = __review.tools(); return t.length === 1 && t[0].part === "Point button" && t[0].text === "The point button is too small" && JSON.parse(localStorage.getItem("site-review-Test Site-tools")).length === 1 && __review.queue().length === __q0 && JSON.parse(localStorage.getItem("site-review-Test Site-queue")).length === __q0 && __runs.length === __r0 && __bg.length === __b0 && document.getElementById("pop").hidden && !document.querySelector(".pcsent"); })()`),
  check("a tool note records its state: open popovers, the chip text, the window size, the kit version", `__review.tools()[0].state === "settings popover open; chip '◐ 2 sent notes wait for DONE'; 1000x700; kit 0.26.0"`),
  "key=Escape",
  check("Escape leaves tool mode", `document.getElementById("toolBtn").getAttribute("aria-pressed") === "false" && getComputedStyle(document.getElementById("thl")).display === "none"`),
  `eval=(window.__clip = "", navigator.clipboard.writeText = async (t) => { window.__clip = t; }, "ok")`,
  "click=#tChip", "click=#tCopy", "wait=300",
  check("Copy for Claude gives the tool notes as plain text", `__clip === "Kit notes (1) — kit 0.26.0\\n1. [Part: Point button] [State: settings popover open; chip '◐ 2 sent notes wait for DONE'; 1000x700; kit 0.26.0] The point button is too small"`),
  check("after a copy the list stays, until ✕ Clear", `__review.tools().length === 1 && !document.getElementById("tChip").hidden && document.getElementById("tChip").getAttribute("aria-label") === "Tool notes (1)" && document.getElementById("tChip").textContent.trim() === "1" && !!document.getElementById("tChip").querySelector("svg")`),
  "click=#tClear",
  check("✕ Clear empties the tool notes", `__review.tools().length === 0 && document.getElementById("tChip").hidden && localStorage.getItem("site-review-Test Site-tools") === "[]"`),
  `eval=(document.getElementById("toolBtn").click(), document.getElementById("pointBtn").onclick(), "ok")`,
  check("turning on page Point turns tool mode off", `document.getElementById("toolBtn").getAttribute("aria-pressed") === "false" && document.getElementById("pointBtn").getAttribute("aria-pressed") === "true"`),
  `eval=(document.getElementById("toolBtn").click(), "ok")`,
  check("turning on tool mode turns page Point off", `document.getElementById("toolBtn").getAttribute("aria-pressed") === "true" && document.getElementById("pointBtn").getAttribute("aria-pressed") === "false"`),
  "key=Escape",
  // 0.14.1: tool notes inside an open popover (Settings), at the owner's window size.
  "size=833x573", "wait=300",
  `eval=(document.getElementById("gearBtn").click(), document.getElementById("toolBtn").click(), window.__kb0 = document.documentElement.dataset.kt, window.__pt0 = document.getElementById("kbSize").value, window.__lc0 = document.getElementById("lblChk").checked, document.querySelector('#lookTheme [data-lt="dark"]').dispatchEvent(new PointerEvent("pointermove", { bubbles: true })), "ok")`, "wait=200",
  check(TN.hover, `(() => { const h = document.getElementById("thl").getBoundingClientRect(), b = document.querySelector('#lookTheme [data-lt="dark"]').getBoundingClientRect(); return getComputedStyle(document.getElementById("thl")).display === "block" && Math.abs(h.width - b.width) < 8 && Math.abs(h.height - b.height) < 8 && Math.abs(h.left - b.left) < 6; })()`),
  `click=#lookTheme [data-lt="dark"]`, "wait=300",
  check(TN.pick, `document.getElementById("popWhat").textContent === "Theme: Dark" && document.getElementById("popLead").textContent === "Tool note on"`),
  check(TN.keep, `!document.getElementById("gearPop").hidden && (document.documentElement.dataset.kt) === __kb0`),
  check(TN.box, boxOk(true)),
  "type=#popText::Outline looks heavy", "click=#popGo", "wait=200",
  check("a tool note made inside Settings keeps the control name and the open popover in its state", `(() => { const t = __review.tools().at(-1); return t.part === "Theme: Dark" && t.state.startsWith("settings popover open;") && t.state.includes("833x573"); })()`),
  "click=#kbSize", "wait=300",
  check(TN.slider, `document.getElementById("popWhat").textContent === "Button size slider" && document.getElementById("kbSize").value === __pt0 && !document.getElementById("gearPop").hidden`),
  "click=#popCancel",
  "click=label.tg", "wait=300",
  check(TN.sw, `document.getElementById("popWhat").textContent === "Word labels on buttons switch" && document.getElementById("lblChk").checked === __lc0 && !document.getElementById("gearPop").hidden`),
  "click=#popCancel",
  "shiftclick=#lookPtDn", "shiftclick=#lookPtUp",
  check(TN.group, `document.getElementById("pop").hidden && document.querySelector(".tpill")?.textContent === "Group of 2" && document.querySelectorAll(".tsel").length === 2`),
  "click=#lookPtUp", "wait=300",
  check(TN.group + " (the box)", `document.getElementById("popWhat").textContent === "Smaller text button + Larger text button"`),
  "click=#popCancel",
  check("Cancel clears the picked controls", `!document.querySelector(".tpill") && document.querySelectorAll(".tsel").length === 0`),
  "drag=#lookPtUp::#lookPtDn", "wait=300",
  check(TN.frame, `(() => { const n = document.querySelectorAll(".tsel").length; return n >= 2 && document.querySelector(".tpill")?.textContent === "Group of " + n && document.getElementById("popWhat").textContent.split(" + ").length === n; })() && !document.getElementById("gearPop").hidden && document.getElementById("lookPt").value === "13"`),
  "click=#popCancel", "key=Escape",
  "size=390x800", "wait=300",
  `eval=(document.getElementById("gearBtn").click(), document.getElementById("toolBtn").click(), "ok")`, "wait=200",
  `click=#lookTheme [data-lt="dark"]`, "wait=300",
  check(TN.small, boxOk(false)),
  "key=Escape", `eval=(document.getElementById("tClear").click(), "ok")`, "size=1000x700", "wait=300",
  "click=#toolBtn", "click=#pointBtn", "type=#popText::Send me", "click=#popGo", "key=Escape", `eval=(window.__ww = __deskFake.fs.writeFile, __deskFake.fs.writeFile = async () => { throw new Error("disk full"); }, "ok")`, "click=#tChip", "click=#tSend", "wait=400",
  check(TN.noSend, `document.getElementById("tErr").textContent === "✖ Not sent: disk full" && __review.tools().every((x) => !x.saved)`),
  `eval=(__deskFake.fs.writeFile = __ww, "ok")`, "key=Escape", `eval=(document.getElementById("tClear").click(), "ok")`,
  ...lookSteps(check, { v2: true, def: "light", autoSys: true, gear: "gearBtn", pop: "gearPop", ta: "popText", boxId: "pop", open: ["clicktext=Point and comment", "click=frame:#title"], appJs: `(() => { const e = document.querySelector("iframe").contentDocument.getElementById("title"), s = getComputedStyle(e); return s.color + s.backgroundColor + s.fontSize + getComputedStyle(e.ownerDocument.body).backgroundColor; })()` }),
  "key=Escape", "wait=300", ...keySteps(check, "pointBtn", "gearBtn", "pkBtn", "pkReset", `SITE.pointKey = "Ctrl+Alt+J"`),
  "click=frame:#title", "wait=150", "key=Control+Alt+j", "wait=150", check(KY.frame, `document.getElementById("pointBtn").getAttribute("aria-pressed") === "true"`), "key=Escape", "wait=150",
];

// 0.16.0: the owner's notes on Settings and the comment box (a fresh page, no full access needed).
const E = (id) => `document.getElementById("${id}")`, ptTo = (id, v) => `((e) => { e.value = "${v}"; e.dispatchEvent(new Event("change", { bubbles: true })); })(${E(id)})`;
const circleJs = `(async () => { const bad = []; const set = (id, v, ev) => { const e = document.getElementById(id); e.value = String(v); e.dispatchEvent(new Event(ev, { bubbles: true })); };
  for (const lab of [false, true]) { if (document.getElementById("lblChk").checked !== lab) document.getElementById("lblChk").click(); for (const pt of [12, 13, 24]) for (const kb of [80, 100, 140]) { set("lookPt", pt, "change"); set("kbSize", kb, "input"); await new Promise((r) => setTimeout(r, 60));
    for (const id of ["pointBtn", "toolBtn", "askBtn", "reqBtn", "gearBtn"]) { const r = document.getElementById(id).getBoundingClientRect(); if (lab ? r.width < r.height - .5 : Math.abs(r.width - r.height) > .5) bad.push(id + " " + lab + " " + pt + " " + kb + " " + r.width + "x" + r.height); } } }
  document.getElementById("lblChk").click(); return bad.join("; "); })().then((v) => { window.__circ = v; })`;
const look2 = [
  "size=833x573", `click=#gearBtn`, "wait=300", `click=#lookReset`, "wait=300",
  check(LK.seg, `(() => { const on = document.querySelector('#lookTheme [aria-pressed="true"]'), off = document.querySelector('#lookTheme [aria-pressed="false"]'), a = getComputedStyle(on, "::after"); return a.content === "none" && getComputedStyle(on).backgroundColor !== "rgba(0, 0, 0, 0)" && +getComputedStyle(on).fontWeight >= 700 && +getComputedStyle(off).fontWeight < 700; })()`),
  `eval=(window.__circ = "pending", ${circleJs}, "ok")`, "wait=3500",
  check(LK.circle, `__circ === ""`), `eval=(${ptTo("lookPt", 13)}, "ok")`,
  check(LK.agent, `(() => { const b = ${E("agBtn")}; return b.getAttribute("aria-label") === "AI agent: Claude" && b.title === "AI agent: Claude" && !!b.querySelector("svg.lg") && !b.textContent.trim() && ${E("agMenu")}.hidden && !${E("lookAgent")} && b.getBoundingClientRect().width < 140; })()`),
  "click=#agBtn", "wait=200",
  check(LK.agentMenu, `(() => { const m = ${E("agMenu")}, it = [...m.querySelectorAll("button")]; return !m.hidden && it.length === 4 && it.every((x) => x.querySelector("svg.lg") && x.getBoundingClientRect().width > 40) && it.map((x) => x.textContent.trim()).join() === "Claude,Codex,Gemini,Other" && ${E("agBtn")}.getAttribute("aria-expanded") === "true"; })()`),
  `click=[data-ag="codex"]`, "wait=200",
  check(LK.agentPick, `(() => { const b = ${E("agBtn")}; return b.getAttribute("aria-label") === "AI agent: Codex" && b.title === "AI agent: Codex" && ${E("agMenu")}.hidden && localStorage.getItem("kit.agent") === "codex" && ${E("pointBtn")}.dataset.agent === "codex"; })()`),
  "click=#agBtn", `click=[data-ag="claude"]`, "wait=200",
  `eval=(window.__c0 = ${E("cbPt")}.value + ":" + getComputedStyle(${E("popText")}).fontSize, "ok")`, "click=#cbPtUp", "wait=200",
  `eval=(window.__c1 = ${E("cbPt")}.value + ":" + getComputedStyle(${E("popText")}).fontSize + ":" + JSON.parse(localStorage.getItem("kit.look")).cb, ${ptTo("cbPt", 99)}, window.__c2 = ${E("cbPt")}.value + ":" + getComputedStyle(${E("popText")}).fontSize, ${ptTo("cbPt", 2)}, window.__c3 = ${E("cbPt")}.value, ${ptTo("cbPt", "abc")}, window.__c4 = ${E("cbPt")}.value, "ok")`,
  check(LK.cbset, `(() => { const [n0, f0] = __c0.split(":"), [n1, f1, sv] = __c1.split(":"); return ${E("cbPt")}.min === "12" && ${E("cbPt")}.max === "28" && Math.round(parseFloat(f0)) === +n0 && +n1 === +n0 + 1 && f1 === n1 + "px" && +sv === +n1 && __c2 === "28:28px" && __c3 === "12" && __c4 === "12"; })()`),
  "key=Escape", "click=#gearBtn", "key=Escape", "clicktext=Point and comment", "click=frame:#title", "wait=300",
  `eval=(window.__p0 = parseFloat(getComputedStyle(${E("popText")}).fontSize), window.__p0n = ${E("cbPt")}.value, "ok")`,
  check(LK.cbbox, `!document.getElementById("popFontUp") && !document.getElementById("popFontDn") && String(__p0) === __p0n && !${E("pop")}.hidden`),
  "key=Escape", "click=#gearBtn", "wait=300", "click=#lookReset", "wait=300",
  check(LK.cbReset, `JSON.parse(localStorage.getItem("kit.look")).cb === null && parseFloat(getComputedStyle(${E("popText")}).fontSize) > 12 && ${E("cbPt")}.value === String(Math.round(parseFloat(getComputedStyle(${E("popText")}).fontSize)))`),
  `eval=(localStorage.setItem("kit.look", JSON.stringify({ style: "outline", cb: 99 })), "ok")`, "reload", "wait=800",
  `eval=(localStorage.setItem("__o1", JSON.parse(localStorage.getItem("kit.look")).outline + ":" + JSON.parse(localStorage.getItem("kit.look")).cb + ":" + document.documentElement.dataset.ko), localStorage.setItem("kit.look", JSON.stringify({ style: "square", cb: "x" })), "ok")`, "reload", "wait=800",
  `eval=(localStorage.setItem("__o2", JSON.parse(localStorage.getItem("kit.look")).outline + ":" + JSON.parse(localStorage.getItem("kit.look")).cb + ":" + document.documentElement.dataset.ko), localStorage.setItem("kit.look", JSON.stringify({ outline: true })), "ok")`, "reload", "wait=800",
  check(LK.cbOld, `localStorage.getItem("__o1") === "true:28:1" && localStorage.getItem("__o2") === "false:null:0" && JSON.parse(localStorage.getItem("kit.look")).outline === true && document.documentElement.dataset.ko === "1"`),
  `eval=(localStorage.removeItem("__o1"), localStorage.removeItem("__o2"), "ok")`, `eval=(localStorage.removeItem("kit.look"), "ok")`, "reload", "wait=800",
];
steps.push(...look2);
const server = spawn("python3", ["-u", "-m", "http.server", "0", "--bind", "127.0.0.1", "--directory", out], { stdio: ["ignore", "pipe", "pipe"] });
const port = await new Promise((res, rej) => { let s = ""; const on = (c) => { s += c; const m = s.match(/port (\d+)/); if (m) res(m[1]); }; server.stdout.on("data", on); server.stderr.on("data", on); setTimeout(() => rej(new Error("the test server did not start")), 8000); });
// A second visit: full access was given before, so the page connects at load. Notes then go with no click, sized.
const visit2 = [
  `eval=__review.sendWait = 1500, window.__haiku = '{"notes":[{"n":1,"size":"large"}],"groups":[[1]]}', "ok"`, "wait=400",
  "clicktext=Point and comment", "click=frame:#title", "type=#popText::Make the title bigger", "click=#popGo", "wait=400",
  check("with full access from an earlier visit, a note that only waits runs no quick call", `__sizeAsks.length === 0 && __review.queue()[0].size === null`),
  "key=Escape", "wait=2300",
  check("and the notes go by themselves, after ONE quick call, large first, with no click", `__bg.length === 1 && __sizeAsks.length === 1 && __bg[0].includes("(large)") && document.getElementById("qSend").hidden`),
  "click=#toolBtn", "click=#pointBtn", "type=#popText::File note", "click=#popGo", "key=Escape",
  `eval=(navigator.clipboard.writeText = async () => {}, "ok")`, "click=#tChip", "click=#tCopy", "wait=500",
  check("with full access, Copy for Claude also saves the notes to kit-notes.md, with an atomic write", `(() => { const f = __review.SITE.review.replace(/^~/, "/Users/example") + "/kit-notes.md"; return (__mem[f] || "").includes("[Part: Point button]") && (__mem[f] || "").includes("File note") && !(f + ".page.tmp" in __mem); })()`),
  "click=#toolBtn", "click=#pointBtn", "type=#popText::Second tool note", "click=#popGo", "key=Escape", "click=#tChip", "click=#tSend", "wait=500",
  check(TN.send, `(() => { const f = __review.SITE.review.replace(/^~/, "/Users/example") + "/kit-notes.md", e = document.getElementById("tErr").textContent; return e.startsWith("◐ Saved. These notes are about the kit itself") && (__mem[f] || "").includes("Second tool note") && !(f + ".page.tmp" in __mem) && __bg.length === 1; })()`),
  "click=#tSend", "wait=400",
  check(TN.again, `(() => { const f = __review.SITE.review.replace(/^~/, "/Users/example") + "/kit-notes.md"; return (__mem[f] || "").split("Second tool note").length === 2 && document.getElementById("tErr").textContent.startsWith("◐ Saved."); })()`),
  check("the worker is told not to republish, so full access stays on", `__bg[0].includes("Do not republish the review page")`),
  check("the worker is told to keep changes.md in the main folder, not in a worktree", `__bg[0].includes("in your folder itself") && __bg[0].includes("never a copy inside a git worktree") && __bg[0].includes("WORKING, DONE) there too")`),
  // The worker changes the page on disk: the review shows it from this Mac, with its new style, and no new version.
  `eval=(() => { const s = __review.SITE.site.replace(/^~/, "/Users/example"); __put(s + "/index.html", '<!doctype html><title>Home</title><link rel="stylesheet" href="/s.css"><body><h1 id="title">From this Mac</h1></body>'); __put(s + "/s.css", "h1{color:rgb(1, 2, 3)}"); return "ok"; })()`,
  "wait=4500",
  check("with full access the page reads the site from this Mac", `${F}.getElementById("title").textContent === "From this Mac" && getComputedStyle(${F}.getElementById("title")).color === "rgb(1, 2, 3)"`),
];
// 0.8: the wait pauses while Point is on, then the quick step and the agent mark (full access, a fresh page).
const visit3 = [
  `eval=__review.sendWait = 3000, "ok"`, "wait=400",
  "clicktext=Point and comment", "click=frame:#title", "type=#popText::Pause test", "click=#popGo", "clicktext=Point and comment", "wait=3600",
  `eval=window.__p1 = __bg.length + "|" + document.getElementById("qSend").title + "|" + document.getElementById("pointBtn").getAttribute("aria-pressed"), "ok"`,
  "key=Escape", "wait=1400",
  `eval=window.__p2 = __bg.length, "ok"`,
  "wait=2400",
  check(QUICK_NAMES.pause, `__p1 === "0|⏸ 1 note wait|true" && __p2 === 0 && __bg.length === 1`),
  ...quickSteps(check, { v2: true, ns: "__review", q: "__review.queue()", sendNow: "__review.sendNow()", gear: "gearBtn" }),
];
// 0.10: the notes file (full access from an earlier visit).
const kf = (n) => `__review.SITE.dir.replace(/^~/, "/Users/example") + "/.kit/${n}"`;
const KD = `__review.KIT_DIR.replace(/^~/, "/Users/example")`, KN = `__review.SITE.review.replace(/^~/, "/Users/example") + "/kit-notes.md"`, TE = `document.getElementById("tErr").textContent`;
const kitNote = (txt, first) => ["click=#toolBtn", "click=#pointBtn", `type=#popText::${txt}`, "click=#popGo", "key=Escape", ...(first ? ["click=#tChip"] : ["click=#tChip"])];
// 0.16.0: Send to Claude delivers the tool notes to the kit worker (full access from an earlier visit).
const visit5 = [
  `eval=__review.sendWait = 600000, "ok"`, `eval=(navigator.clipboard.writeText = async (t) => { window.__clip = t; }, "ok")`, "wait=400",
  ...kitNote("Kit note one"), "click=#tSend", "wait=500",
  check(KS.issue, `(() => { return ${TE}.startsWith("◐ Saved. These notes are about the kit itself: send them to its authors") && !document.getElementById("tIssue").hidden && document.getElementById("tIssueUrl").textContent === "https://github.com/calebgrimes/telic/issues/new" && __bg.length === 0 && __ptySpawns === 0 && !__runs.some((r) => r.includes("agents") || r.includes("--bg")) && (__mem[${KN}] || "").includes("Kit note one"); })()`),
  "click=#tIssueCopy", "wait=300",
  check("Copy as issue copies the notes as text", `(window.__clip || "").startsWith("Kit notes (1)") && window.__clip.includes("Kit note one")`),
  `eval=(__put(${KD} + "/.git", "x"), "ok")`, "click=#tSend", "wait=700",
  check(KS.start, `(() => { const a = __argv.find((x) => x.includes("--bg")); return !!a && a[a.indexOf("-n") + 1] === "telic kit change" && __bg.length === 1 && __cwds[0] === ${KD} && __bg[0].includes(${KN}) && __bg[0].includes("Kit note one") && __bg[0].includes("never touch the site's folder") && ${TE} === "✔ Sent to the kit worker (started)" && document.getElementById("tIssue").hidden; })()`),
  "click=#tSend", "wait=500",
  check(KS.twice, `__bg.length === 1 && __ptySpawns === 0 && ${TE} === "✔ Sent to the kit worker (already sent)"`),
  `eval=(window.__agents = [{ name: "telic kit change", id: "abcd1234", state: "idle" }], "ok")`,
  ...kitNote("Kit note two"), "click=#tSend", "wait=4000",
  check(KS.msg, `__bg.length === 1 && __ptySpawns === 1 && __pty[0].includes("Kit note two") && !__pty[0].includes("Kit note one") && ${TE} === "✔ Sent to the kit worker (messaged)"`),
  `eval=(window.__agents = [], window.__bgFail = true, "ok")`,
  ...kitNote("Kit note three"), "click=#tSend", "wait=700",
  check(KS.fail, `${TE} === "✖ Not sent: Workspace not trusted" && __review.tools().filter((x) => !x.sent).length === 1 && __bg.length === 1`),
];
const LEDGER = "# Change ledger\n\n## Rows\n| # | Request | Status | Where |\n|---|---|---|---|\n| 1 | First | DONE abc | x |\n| 2 | Second | FAILED | x |\n| 3 | Third | WORKING | x |\n| 4 | Fourth | DONE def | x |\n| 5 | Fifth | DROPPED | x |\n";
const rows = `document.querySelectorAll("#reqList li").length`, RES = `document.getElementById("reqRes").textContent`;
const waitNote = (t) => ["clicktext=Point and comment", "click=frame:#title", `type=#popText::${t}`, "click=#popGo", "key=Escape", "wait=300"];
// 0.16.0: Requests, Clear finished and Cancel waiting (full access from an earlier visit).
const shotSteps = () => ["size=833x573", "key=Escape", ...["light", "dark"].flatMap((th) => {
  const f = (n) => `shot=${join(process.env.SHOTS, `${n}-${th}.png`)}`;
  return [`click=#gearBtn`, "wait=300", `click=[data-lt="${th}"]`, "wait=400", f("settings-top"), "click=#agBtn", `eval=(document.getElementById("gearPop").scrollTop = 99999, "ok")`, "wait=300", f("settings-bottom-agent-menu"), `eval=(agOpen(false), "ok")`, "key=Escape", "key=Escape",
    "click=#reqBtn", "wait=500", f("requests"), "key=Escape", "clicktext=Point and comment", "click=frame:#title", "wait=500", f("comment-box"), "key=Escape", "key=Escape"];
})];
const visit6 = [
  `eval=(__review.sendWait = 600000, window.__ledger = ${JSON.stringify(LEDGER)}, "ok")`, "wait=400", "click=#reqBtn", "wait=600",
  check(RQ.show, `${rows} === 5`),
  "click=#reqClear", "wait=300",
  check(RQ.clear, `${rows} === 1 && document.querySelector("#reqList .tx").textContent === "Third" && ${RES} === "✔ Cleared 4 finished requests from this list. changes.md is unchanged." && window.__ledger === ${JSON.stringify(LEDGER)} && !Object.keys(__mem).some((k) => k.endsWith("changes.md"))`),
  "reload", "wait=800", `eval=(window.__ledger = ${JSON.stringify(LEDGER)}, "ok")`, "click=#reqBtn", "wait=600",
  `eval=(window.__r1 = ${rows} + ":" + !document.getElementById("reqShow").hidden, "ok")`, "click=#reqShow", "wait=300",
  check(RQ.persist, `__r1 === "1:true" && ${rows} === 5 && ${RES} === "✔ Showing 4 cleared requests again."`),
  `eval=(__review.sendWait = 600000, "ok")`, "key=Escape",
  ...waitNote("Waiting one"), ...waitNote("Waiting two"),
  "click=#reqBtn", "wait=500", "click=#reqCancel", "wait=200",
  check(RQ.ask, `${RES} === "Cancel 2 waiting notes? They will never be sent." && !document.getElementById("reqSure").hidden && document.getElementById("reqClear").hidden && __review.queue().length === 2`),
  "click=#reqNo", "wait=200",
  check(RQ.no, `__review.queue().length === 2 && ${RES} === "◐ Nothing cancelled." && document.getElementById("reqSure").hidden && !document.getElementById("reqCancel").hidden`),
  "click=#reqCancel", "wait=200", "click=#reqSure", "wait=300",
  check(RQ.sure, `__review.queue().length === 0 && ${RES} === "✔ Cancelled 2 waiting notes. They will not be sent." && __bg.length === 0 && __sizeAsks.length === 0 && document.getElementById("reqSure").hidden`),  ...(process.env.SHOTS ? shotSteps() : []), // SHOTS=<folder> also saves Settings, Requests and the comment box at 833x573, Light and Dark
];
const visit4 = [
  `eval=__review.sendWait = 600000, "ok"`, "wait=400",
  "clicktext=Point and comment", "click=frame:#title", "type=#popText::Notes file test", "click=#popGo", "key=Escape", "wait=900",
  check(NF.write, `(() => { const f = JSON.parse(__mem[${kf("notes.json")}]), n = f.notes[0], p = n.parts[0], b = p.box, v = b.viewport; return f.notes.length === 1 && f.surface === "test-site" && !isNaN(Date.parse(f.updated)) && n.id === __review.nid(__review.queue()[0]) && n.status === "waiting" && n.text === "Notes file test" && p.kind === "heading" && p.selector === "#title" && p.location === "/" && p.surface === "test-site" && !/[<#]/.test(p.name) && p.text === "Example" && b.unit === "css-px" && b.w > 0 && b.h > 0 && b.x >= 0 && b.y >= 0 && b.x + b.w <= v.w && b.y + b.h <= v.h && !Object.keys(__mem).some((k) => k.endsWith(".page.tmp")); })()`),
  `eval=(window.__w0 = __mt[${kf("notes.json")}], "ok")`,
  "click=#qSend", `click=[aria-label="Edit note 1"]`, `eval=(document.querySelector("#qList textarea").value = "Notes file edited", "ok")`, `click=[aria-label="Edit note 1"]`, "wait=900",
  `eval=(window.__e = JSON.parse(__mem[${kf("notes.json")}]).notes, "ok")`,
  `click=[aria-label="Delete note 1"]`, "wait=900",
  check(NF.rewrite, `__e.length === 1 && __e[0].text === "Notes file edited" && JSON.parse(__mem[${kf("notes.json")}]).notes.length === 0 && __mt[${kf("notes.json")}] > __w0`),
  "key=Escape",
  "clicktext=Point and comment", "click=frame:#title", "type=#popText::Collected note", "click=#popGo", "key=Escape", "wait=900",
  `eval=(__put(${kf("collected.json")}, JSON.stringify({ ids: [__review.nid(__review.queue()[0])], updated: "2026-12-06T10:00:00Z" })), "ok")`, "wait=1600",
  "click=#qSend",
  check(NF.shown, `document.getElementById("qList").textContent.includes("◐ with the worker") && __review.queue().length === 0 && __review.sent().length === 1`),
  `eval=(__review.sendNow(), "ok")`, "wait=800",
  check(NF.push, `__bg.length === 0 && __runs.filter((r) => r.includes("--bg")).length === 0 && JSON.parse(__mem[${kf("notes.json")}]).notes[0].status === "sent"`),
  `eval=(__put(__review.SITE.dir.replace(/^~/, "/Users/example") + "/.git", "x"), "ok")`,
  `eval=(__review.gitNote().then((a) => { window.__g1 = a; }), "ok")`, "wait=200",
  `eval=(__put(__review.SITE.dir.replace(/^~/, "/Users/example") + "/.gitignore", "node_modules\\n.kit/\\n"), __review.gitNote().then((a) => { window.__g2 = a; }), "ok")`, "wait=200",
  check(NF.git, `__g1.includes(".gitignore") && __g1.includes(".kit/") && __g2 === ""`),
  // 0.11: What's new from the worker
  `eval=(__put(${kf("whats-new.json")}, "not json {"), "ok")`, "wait=1300",
  check(NF.bad, `document.getElementById("wnCard").hidden`),
  `eval=(__put(${kf("whats-new.json")}, JSON.stringify({ entries: [{ id: "w1", title: "Worker title one", text: "Worker text one", at: "2026-12-06T10:00:00Z" }, { id: "w2", title: "<b>Markup</b>", text: "<img src=x onerror=window.__xss=1>" }, { id: "", title: "no id" }, 7] })), "ok")`, "wait=1300",
  check(NF.news, `(() => { const c = document.getElementById("wnCard"), t = c.textContent; return !c.hidden && t.includes("Worker title one") && t.includes("Worker text one") && t.includes("<b>Markup</b>") && !t.includes("no id") && !c.querySelector("img") && !window.__xss && c.getBoundingClientRect().right <= innerWidth && c.getBoundingClientRect().bottom <= innerHeight; })()`),
  "click=#wnOk",
  `eval=(__put(${kf("whats-new.json")}, JSON.stringify({ entries: [{ id: "w1", title: "Worker title one", text: "Worker text one" }, { id: "w3", title: "Worker title three", text: "Third" }] })), "ok")`, "wait=1300",
  check(NF.once, `(() => { const c = document.getElementById("wnCard"), t = c.textContent; return !c.hidden && t.includes("Worker title three") && !t.includes("Worker title one") && JSON.parse(localStorage.getItem("site-review-Test Site-wn-seen")).join() === "w1,w2,w3"; })()`),
];
// 0.18: DONE by note id, the pickup line, and the stricter notes (full access from an earlier visit).
const HDR = "# Change ledger\n\n## Rows\n| # | Request | Status | Where |\n|---|---|---|---|\n";
const note = (text, uid) => `({ uid: ${JSON.stringify(uid)}, no: __review.nextNo(), text: ${JSON.stringify(text)}, where: "", page: "", pins: [], sels: [], parts: [], size: null, at: new Date().toISOString() })`;
const visit7 = [
  `eval=(__review.sendWait = 600000, window.__haiku = "", window.__ledger = ${JSON.stringify(HDR)} + "| stale-1 | An old row | DONE abc1234 | |\\n", window.__n1 = "11111111-1111-4111-8111-111111111111", window.__n2 = "22222222-2222-4222-8222-222222222222", __review.addNote(${note("First open note", "11111111-1111-4111-8111-111111111111")}), __review.addNote(${note("Second open note", "22222222-2222-4222-8222-222222222222")}), __review.addNote(${note("Stale note", "stale-1")}), __review.addNote(${note("Legacy", "")}), "ok")`,
  `eval=(__review.queue().find((n) => n.text === "Legacy").uid = undefined, __review.queue().find((n) => n.text === "Legacy").no = 41, "ok")`,
  check(PK.uuid + " (an older note)", `__review.nid(__review.queue().find((n) => n.text === "Legacy")) === "41" && __review.nid(__review.queue()[0]) === __n1`),
  `eval=(__review.sendNow(), "ok")`, "wait=1500",
  check(PK.brief, `__bg.length === 1 && __bg[0].includes("Note " + __n1 + ":") && __bg[0].includes("Note " + __n2 + ":") && __bg[0].includes("Ledger rule") && __bg[0].includes("# column") && __review.sent().length === 4`),
  check(PK.stale, `__review.sent().some((n) => n.text === "Stale note")`),
  `eval=(window.__ledger += "|   | First open note | DONE zzz | |\\n| 99 | First open note | DONE zzz | |\\n| " + __n2 + " | Second open note | DONE abc1234 | |\\n| 41 | Legacy | DONE abc1234 | |\\n", "ok")`, "wait=1600",
  check(PK.byId, `(() => { const t = __review.sent().map((n) => n.text); return t.includes("First open note") && !t.includes("Second open note") && !!${F}.querySelector(".__rv-stamp") && ${F}.querySelector(".__rv-stamp").textContent === "✔ DONE"; })()`),
  check(PK.noId, `__review.sent().some((n) => n.text === "First open note") && __review.sent().length === 2`),
  check(PK.uuid + " (an older note with a number id is marked done by that id)", `!__review.sent().some((n) => n.text === "Legacy")`),
  // The pickup line. Time only moves forward, so the old pickup comes first. A collected note keeps the chip; the popover shows the line.
  `eval=(window.__iso = (ms) => new Date(Date.now() + ms).toISOString(), __put(${kf("pickup.json")}, JSON.stringify({ at: __iso(-300000), ok: true })), __review.sent().forEach((n) => { n.b = Date.now() - 400000; }), "ok")`, "wait=1500", "click=#qSend",
  check(PK.late, `(() => { const p = document.getElementById("pickup"), c = document.getElementById("qSend"); return !p.hidden && p.textContent === "◐ Delayed — last pickup 5 min ago" && p.classList.contains("bad") && c.title === p.textContent && !c.hidden; })()`),
  `eval=(__review.sent().forEach((n) => { n.b = Date.now(); }), __put(${kf("collected.json")}, JSON.stringify({ ids: [__n1] })), __put(${kf("pickup.json")}, JSON.stringify({ at: __iso(0), ok: true })), "ok")`, "wait=1500",
  check(PK.good, `(() => { const p = document.getElementById("pickup"); return !p.hidden && /^✔ Picked up \\d+ s ago$/.test(p.textContent) && p.classList.contains("good") && getComputedStyle(p).color !== getComputedStyle(document.getElementById("qErr")).color; })()`),
  `eval=(__put(${kf("pickup.json")}, JSON.stringify({ at: __iso(0), ok: false, error: "notes.json is damaged" })), "ok")`, "wait=1500",
  `eval=(window.__f1 = document.getElementById("pickup").textContent + "|" + document.getElementById("pickup").className, __put(${kf("pickup.json")}, JSON.stringify({ at: __iso(-60000), ok: true })), "ok")`, "wait=1500",
  `eval=(window.__f2 = document.getElementById("pickup").textContent, __put(${kf("pickup.json")}, JSON.stringify({ at: __iso(3000), ok: true })), "ok")`, "wait=1500",
  check(PK.fail, `__f1 === "✖ Pickup failed|pickup bad" && __f2 === "✖ Pickup failed" && /^✔ Picked up \\d+ s ago$/.test(document.getElementById("pickup").textContent)`),
  // Stricter notes: a resend, a conflict, a note that is too big, and the text cap.
  `eval=(window.__c0 = __review.queue().length, window.__d = "", (() => { try { __review.addNote(${note("Same words", "dup-1")}); __review.addNote(${note("Same words", "dup-1")}); } catch (e) { window.__d = e.message; } })(), "ok")`,
  check(PK.dup, `__d === "" && __review.queue().length === __c0 + 1`),
  `eval=(window.__e1 = "", (() => { try { __review.addNote(${note("Other words", "dup-1")}); } catch (e) { window.__e1 = e.message; } })(), "ok")`,
  check(PK.conflict, `/^conflict/.test(__e1) && __review.queue().length === __c0 + 1`),
  `eval=(window.__e2 = "", (() => { try { const x = ${note("Big", "big-1")}; x.parts = [{ id: "a", name: "A part", kind: "other", location: "/", selector: "body", text: "x".repeat(70000), box: { x: 0, y: 0, w: 1, h: 1, unit: "css-px", viewport: { w: 10, h: 10 } } }]; __review.addNote(x); } catch (e) { window.__e2 = e.message; } })(), "ok")`,
  `key=Escape`, "clicktext=Point and comment", "click=frame:#title", `eval=(document.getElementById("popText").value = "y".repeat(4001), "ok")`, "click=#popGo",
  check(PK.big, `/bytes; the limit is 65536/.test(__e2) && __review.queue().length === __c0 + 1 && !document.getElementById("pop").hidden && /^✖ Note not saved: the text is over 4,000/.test(document.getElementById("popErr").textContent) && document.getElementById("popText").value.length === 4001`),
  check(PK.cap, `document.getElementById("popText").maxLength === 4000`),
  "key=Escape",
  // 0.29: shared Settings need full access, so they run on a granted visit.
  "key=Escape", "wait=300",
  ...sharedSteps(check, "gearBtn", "pkBtn", ["kit.pointKey", "kit.labels", "kit.look", "kit.agent"]),
  ...seedSteps(check, "pkBtn", {}),
  ...carrySteps(check, "pkBtn"),
  // 0.32.0: "blocked" alone does not mean that the worker waits on a question.
  `eval=(__review.addNote(${note("Wait one", "wait-1")}), "ok")`,
  ...waitSteps(check, { name: `"Test Site change"`, send: "__review.sendNow()", left: "__review.queue().length", add: [`eval=(__review.addNote(${note("Wait two", "wait-2")}), "ok")`] }),
];
function runOnce(brk, granted = false, list = steps) { // the result lines of one run: only the step and check lines, never the echoed command
  preview(brk, granted);
  let txt = "";
  try { txt = execFileSync("node", [join(kit, "templates", "qa", "desk.mjs"), "--url", `http://127.0.0.1:${port}/preview.html`, ...list], { encoding: "utf8" }); }
  catch (e) { txt = String(e.stdout || "") + `\n✖ desk.mjs stopped (exit ${e.status})`; }
  return txt.split("\n").filter((l) => /^(✔ PASS|✖ )/.test(l));
}
let code = 0;
try {
  if (BREAK) {
    // BREAK_FROM and BREAK_TO pick a slice of the breaks; BREAK_ONLY (a regex on the check name) and BREAK_RUNS (0 = the first page, 1 to 6 = visit2 to visit7) narrow a run to the breaks and visits that matter, to run them in parallel
    const RUNS = [[false, steps], [true, visit2], [true, visit3], [true, visit4], [true, visit5], [true, visit6], [true, visit7]], pick = (process.env.BREAK_RUNS || "0,1,2,3,4,5,6").split(",").map(Number);
    for (const brk of BREAKS.slice(+process.env.BREAK_FROM || 0, +process.env.BREAK_TO || undefined).filter((b) => !process.env.BREAK_ONLY || new RegExp(process.env.BREAK_ONLY).test(b[2]))) {
      const fails = pick.flatMap((i) => runOnce(brk, RUNS[i][0], RUNS[i][1])).filter((l) => l.startsWith("✖ FAIL ")).map((l) => l.slice(7));
      const ok = fails.some((f) => f.startsWith(brk[2]));
      console.log(`${ok ? "✔ PASS" : "✖ FAIL"} break "${brk[0].slice(0, 50)}" makes "${brk[2]}" fail`);
      code ||= ok ? 0 : 1;
    }
  } else {
    // ONLY=6 runs one page only (0 = the first page, 1 to 6 = visit2 to visit7)
    const lines = [[false, steps], [true, visit2], [true, visit3], [true, visit4], [true, visit5], [true, visit6], [true, visit7]].flatMap(([g, l], i) => !process.env.ONLY || process.env.ONLY.split(",").includes(String(i)) ? runOnce(null, g, l) : []), failed = lines.filter((l) => l.startsWith("✖"));
    console.log(lines.join("\n"));
    console.log(`${failed.length ? "✖" : "✔"} ${lines.length - failed.length} PASS, ${failed.length} FAIL`);
    code = failed.length ? 1 : 0;
  }
} finally { server.kill(); rmSync(t, { recursive: true, force: true }); }
process.exit(code);
