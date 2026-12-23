// clicks.mjs: click tests for the feedback controls, with the fake desktop layer. No real worker starts.
// Run: node qa/clicks.mjs   Done means 0 FAIL.   node qa/clicks.mjs --break proves the look checks can fail.
import { execFileSync } from "node:child_process";
import { mkdtempSync, writeFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { lookSteps, LOOK_NAMES, LOOK_NAMES2 } from "./look_steps.mjs";
import { quickSteps, QUICK_NAMES } from "./quick_steps.mjs";
import { waitSteps, WAIT_BREAKS } from "./queue_steps.mjs";

const here = dirname(fileURLToPath(import.meta.url));
// 0.11: the names of the notes-file checks, shared by the checks and their breaks.
const NF = {
  write: "with full access a note writes .kit/notes.json in the app's folder with a valid part box inside its viewport",
  rewrite: "an edit and a delete rewrite .kit/notes.json",
  chip: "a collected note keeps the chip with ◐ 1 note with the worker",
  shown: "a collected note shows ◐ with the worker in the notes list",
  push: "a collected note is not sent again by the page",
  none: "with no whats-new.json the page shows no worker news and no error",
  bad: "a whats-new.json that is not JSON shows nothing and no error",
  badge: "new worker entries count on the gear badge",
  news: "worker entries show in What's new as plain text, and an entry without an id is skipped",
  once: "a worker entry shows once: the next time the list opens it is gone, and its id is saved",
};
// 0.17: the names of the checks for the owner's notes on Settings, the comment box and Requests (the app matches Site Review), shared by the checks and their breaks.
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
const HDR = "# Change ledger\n\n## Rows\n| # | Request | Status | Where |\n|---|---|---|---|\n";
const RQ = {
  show: "Requests lists every row of changes.md",
  clear: "Clear finished hides DONE, FAILED and DROPPED rows, says how many, and leaves changes.md untouched",
  persist: "cleared rows stay cleared after a reload, and Show cleared brings them back",
  ask: "Cancel waiting asks once in the popover and cancels nothing yet",
  no: "No in the Cancel waiting question cancels nothing",
  sure: "Yes, cancel them drops the waiting notes, says how many, and sends nothing",
};
const E = (id) => `document.getElementById("${id}")`, ptTo = (id, v) => `((e) => { e.value = "${v}"; e.dispatchEvent(new Event("change", { bubbles: true })); })(${E(id)})`;
const circleJs = `(async () => { const bad = []; const set = (id, v, ev) => { const e = document.getElementById(id); e.value = String(v); e.dispatchEvent(new Event(ev, { bubbles: true })); };
  for (const lab of [false, true]) { if (document.getElementById("lblChk").checked !== lab) document.getElementById("lblChk").click(); for (const pt of [12, 13, 24]) for (const kb of [80, 100, 140]) { set("lookPt", pt, "change"); set("kbSize", kb, "input"); await new Promise((r) => setTimeout(r, 60));
    for (const id of ["pointBtn", "toolBtn", "askBtn", "reqBtn", "gearBtn"]) { const e = document.getElementById(id); if (!e || e.hidden) continue; const r = e.getBoundingClientRect(); if (lab ? r.width < r.height - .5 : Math.abs(r.width - r.height) > .5) bad.push(id + " " + lab + " " + pt + " " + kb + " " + r.width + "x" + r.height); } } }
  document.getElementById("lblChk").click(); return bad.join("; "); })().then((v) => { window.__circ = v; })`;
const LEDGER = "# Change ledger\n\n## Rows\n| # | Request | Status | Where |\n|---|---|---|---|\n| 1 | First | DONE abc | x |\n| 2 | Second | FAILED | x |\n| 3 | Third | WORKING | x |\n| 4 | Fourth | DONE def | x |\n| 5 | Fifth | DROPPED | x |\n";
const rows = `document.querySelectorAll("#reqList li").length`, RES = `document.getElementById("reqRes").textContent`;
const waitNote = (t) => ["clicktext=Point and comment", "click=#starter h2", `type=#pop-text::${t}`, "click=#pop-go", "key=Escape", "wait=300"];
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
const carrySteps = (check, pk) => [`eval=(localStorage.removeItem("fake.mem"), Object.keys(localStorage).filter((k) => k.startsWith("kit.")).forEach((k) => localStorage.removeItem(k)), localStorage.setItem("{{APP_SLUG}}-" + "pointKey", JSON.stringify("Ctrl+Alt+N")), "ok")`,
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
const check = (name, js) => `eval=(() => { try { return (${js}) ? "✔ PASS ${name}" : "✖ FAIL ${name}"; } catch (e) { return "✖ FAIL ${name} (" + e.message + ")"; } })()`;
const steps = [
  check("the app starts inside the fake desktop app", `!document.getElementById("app").hidden && !document.getElementById("pointBtn").hidden`),
  check("the bar shows no words by default: only icons, counts, and numbers", `["pointBtn", "reqBtn", "gearBtn"].every((id) => !/[A-Za-z]{3,}/.test(document.getElementById(id).innerText))`),
  `eval=__app.sendWait = 1500, window.__haiku = '{"notes":[{"n":1,"size":"large"}],"groups":[[1]]}', "ok"`,
  "clicktext=Point and comment",
  "click=#starter h2",
  "type=#pop-text::Make the title bigger",
  check("the comment box names the part in plain words, no code", `(() => { const t = document.getElementById("pop-what").textContent; return t.length > 0 && !t.includes("<") && !t.includes("#") && document.getElementById("pop").dataset.what.startsWith("<h2") && !!document.querySelector(".pcout.pcx") && !!document.querySelector(".gpill") && document.querySelector(".gpill").textContent === "1 part"; })()`),
  check("the hover box is hidden once the comment box opens", `getComputedStyle(document.getElementById("hl")).display === "none"`),
  check("Cancel and Send are round 34px icon buttons with an aria-label, a title, and an icon", `["pop-cancel", "pop-go"].every((id) => { const b = document.getElementById(id); return Math.abs(b.offsetWidth - 34 * parseFloat(getComputedStyle(document.documentElement).getPropertyValue("--ks"))) <= 1.5 && b.offsetHeight === b.offsetWidth && !!b.querySelector("svg") && !b.querySelector(".lb").offsetWidth && b.getAttribute("aria-label") === (id === "pop-cancel" ? "Cancel" : "Send") && b.title.length > 5; }) && document.getElementById("pop-go").getAttribute("aria-keyshortcuts") === "Meta+Enter Control+Enter"`),
  check("the comment field stays inside the card, with short text", `(() => { const a = document.getElementById("pop-text").getBoundingClientRect(), b = document.getElementById("pop").getBoundingClientRect(); return a.width > 0 && a.right <= b.right + .5 && a.left >= b.left - .5; })()`),
  check("the comment field grows with its text and shrinks back", `(() => { const t = document.getElementById("pop-text"), v = t.value, h0 = t.offsetHeight; t.value = v + "\\nline two\\nline three"; t.dispatchEvent(new Event("input")); const h1 = t.offsetHeight; t.value = v; t.dispatchEvent(new Event("input")); return h1 > h0 + 30 && h1 <= 131 && t.offsetHeight === h0; })()`),
  check("the comment box is the top layer over a popover that covers it, and stays inside the window", `(() => { const b = document.getElementById("pop"), r = b.getBoundingClientRect(), g = document.createElement("div"); g.className = "pop"; Object.assign(g.style, { left: r.left - 8 + "px", top: r.top - 8 + "px", width: r.width + 16 + "px", height: r.height + 16 + "px" }); document.body.append(g); const ok = [[.5, .5], [.1, .1], [.9, .9]].every(([x, y]) => b.contains(document.elementFromPoint(r.left + r.width * x, r.top + r.height * y))) && r.left >= 0 && r.top >= 0 && r.right <= innerWidth && r.bottom <= innerHeight; g.remove(); return ok; })()`),
  "click=#pop-go",
  check("the hover box stays hidden after Send", `getComputedStyle(document.getElementById("hl")).display === "none"`),
  check("Send shows ◐ SENT (Cancel hidden) in a copy of the box, while the real box is already closed", `(() => { const c = document.querySelector(".pcsent"); return !!c && c.textContent.includes("◐ SENT") && c.querySelector(".ghost").hidden && document.getElementById("pop").hidden; })()`),
  check(PK.sendEnds, `document.getElementById("pointBtn").getAttribute("aria-pressed") === "false" && !document.body.classList.contains("pointing") && /^◐ 1 note · send in \\d s$/.test(document.getElementById("qSend").title) && __bg.length === 0`),
  "clicktext=Point and comment", "wait=400", // Point is turned on again, to test that the wait holds while Point is on
  check("one Send: the note waits while Point is on (the chip says ⏸), and a pin shows", `document.getElementById("qSend").title === "⏸ 1 note wait" && document.querySelectorAll(".pin").length === 1 && __bg.length === 0 && !document.getElementById("c-queue")`),
  "wait=1800",
  check("Point is on, so the wait is over its 1.5 s and still nothing starts, and no quick call runs while notes only wait", `__bg.length === 0 && __sizeAsks.length === 0 && document.getElementById("qSend").title === "⏸ 1 note wait"`),
  "key=Escape", "wait=300",
  check("when Point ends, the chip counts down again", `/^◐ 1 note · send in \\d s$/.test(document.getElementById("qSend").title) && __bg.length === 0`),
  check("the notes chip is an icon with the count, no countdown and no words", `/^◐ 1$/.test(document.getElementById("qSend").innerText.trim()) && !/[A-Za-z]{3,}/.test(document.getElementById("qSend").innerText)`),
  check("each icon button has an aria-label and a title with the full words", `["pointBtn", "reqBtn", "askBtn", "qSend", "gearBtn"].every((id) => { const b = document.getElementById(id); return (b.getAttribute("aria-label") || "").length > 2 && (b.title || "").length > 2; })`),
  "clicktext=Point and comment",
  // a second note, then the list: edit one, delete one. The wait stops while the list is open.
  "click=#starter p", "type=#pop-text::Delete me", "click=#pop-go",
  "click=#qSend", "wait=2500",
  check("the wait stops while the list is open", `__bg.length === 0 && document.getElementById("qSend").title === "⏸ 2 notes wait"`),
  `click=[aria-label="Delete note 2"]`,
  check("✕ Delete removes the note and its pin", `__app.notes.list().length === 1 && document.querySelectorAll(".pin").length === 1 && !document.getElementById("qList").textContent.includes("Delete me")`),
  `click=[aria-label="Edit note 1"]`,
  `eval=document.querySelector("#qList textarea").value = "Make the title much bigger", "ok"`,
  `click=[aria-label="Edit note 1"]`, "wait=300",
  check("Edit saves the new text", `__app.notes.list()[0].text === "Make the title much bigger" && __sizeAsks.length === 0`),
  "key=Escape", "wait=2300",
  check("20 s after the last note (here 1.5 s) the notes go by themselves to ONE new worker, after ONE quick call", `__runs.filter((r) => r.startsWith("claude --bg -n " + document.title + " change")).length === 1 && __sizeAsks.length === 1 && __runs.filter((r) => r.startsWith("claude -p --model haiku --tools  --no-session-persistence")).length === 1`),
  check("the brief carries the ledger rules", `["One worker edits the page at a time", "Merge main into your branch and read the live artifact", "WHATS_NEW", "Batch changes into one publish", "verify.py --selftest"].every((t) => __bg[0].includes(t))`),
  check("the brief says to edit changes.md in the app's folder, not in a worktree", `__bg[0].includes("Edit changes.md in the app's folder itself, never a copy inside a git worktree")`),
  check("the brief holds the note, what it pointed at, and the large-change rule", `__bg[0].includes("(large) Pointed at: <h2") && __bg[0].includes("Make the title much bigger") && __bg[0].includes("ask the person one question in the app") && !__bg[0].includes("Delete me")`),
  check("the list clears after the send, and the pin keeps ◐ until the change is DONE", `document.getElementById("qSend").hidden && document.querySelectorAll(".pin").length >= 1 && [...document.querySelectorAll(".pin")].every((p) => p.querySelector("i")?.textContent === "◐")`),
  // The worker marks its row DONE: the stamp lands on the part, then the marks fade.
  `eval=window.__ledger += "| " + __app.nid(__app.sent()[0] || {}) + " | Make the title much bigger | DONE abc1234 | |\\n", "ok"`, "wait=1600",
  check("when the change is DONE, a tilted ✔ DONE stamp lands on the changed part", `(() => { const s = document.querySelector(".pcstamp"); return !!s && s.textContent === "✔ DONE" && getComputedStyle(s).borderTopColor === "rgb(255, 255, 255)" && s.getBoundingClientRect().height > 0; })()`),
  "wait=2400",
  check("then the stamp and the pins are gone", `!document.querySelector(".pcstamp") && !document.querySelector(".pin") && !document.querySelector(".pcout")`),
  // A worker by that name now runs: the next notes go into it, not into a new one.
  `eval=window.__agents = [{ id: "f0f0f0f0", pid: 4242, name: document.title + " change", state: "working" }], window.__haiku = "", "ok"`,
  "key=Escape",
  "rightclick=#starter p",
  check("right-click offers Change this app…", `(__menu || []).some((i) => i.label === "Change this app…")`),
  `eval=__menu.find((i) => i.label === "Change this app…").click(), "ok"`,
  "type=#c-text::Add a search box",
  "click=#c-go",
  check("the Change dialog has one Send, and its note waits in the same list", `!document.getElementById("chgDlg").open && __app.notes.list().length === 1 && __ptySpawns === 0`),
  "wait=4500",
  check("a second batch reuses the running worker (no second --bg)", `__runs.filter((r) => r.includes("--bg")).length === 1 && __ptySpawns === 1`),
  check("it types the batch as one bracketed paste, then Enter", `__pty[0].startsWith("\\x1b[200~") && __pty[0].includes("Add a search box") && __pty[0].endsWith("\\x1b[201~") && __pty[1] === "\\r"`),
  // A worker that waits on a question gets nothing typed into it, and the timer does not try again by itself.
  `eval=window.__waiting = true, "ok"`,
  "clicktext=Point and comment", "click=#starter h2", "type=#pop-text::Another change", "click=#pop-go", "key=Escape",
  "wait=2500",
  check("the ◐ SENT picture closes after about 1 s", `document.querySelectorAll(".pcsent").length === 0`),
  check("a failed send holds the note and shows why", `__ptySpawns === 1 && document.getElementById("qSend").title === "✖ 1 note not sent" && document.getElementById("qErr").textContent.includes("waits on a question")`),
  `eval=window.__n = __runs.length, "ok"`, "wait=2500",
  check("a held note is not sent again by the timer", `__runs.length === __n`),
  "click=#qClear",
  check("Delete all empties the list", `!__app.notes.list().length && document.getElementById("qSend").hidden`),
  // Drag select and group select: each part gets a select box; one note for the group.
  "clicktext=Point and comment",
  "drag=#starter h2::#starter p.muted",
  check("drag select picks each part inside the frame (not the card around them)", `document.querySelectorAll(".selbox").length === 3 && document.getElementById("pop-what").textContent.startsWith("3 parts") && document.querySelector(".gpill").textContent === "3 selected"`),
  check("each select box sits on its part, with EIGHT handles (4 corners, 4 sides)", `(() => { const b = document.querySelector(".selbox").getBoundingClientRect(), t = document.querySelector("#starter h2").getBoundingClientRect(); return Math.abs(b.left - t.left) <= 4 && Math.abs(b.top - t.top) <= 4 && [...document.querySelectorAll(".selbox")].every((x) => x.querySelectorAll("i").length === 8); })()`),
  "click=#pop-cancel",
  check("Cancel clears the select boxes", `!document.querySelector(".selbox") && document.getElementById("pop").hidden`),
  "drag=#legend",
  check("a part inside a picked part is not picked again (the list, not each of its items)", `document.querySelectorAll(".selbox").length === 1 && document.getElementById("pop").dataset.what.startsWith("<ul#legend") && document.getElementById("pop-what").textContent === "State marks this app uses"`),
  "click=#pop-cancel",
  "shiftclick=#starter h2", "shiftclick=#legend",
  check("Shift-click builds a group, with an outline on each part, a Group of 2 pill, and no comment box yet", `document.querySelectorAll(".pcout.pcx").length === 2 && document.querySelector(".gpill").textContent === "Group of 2" && document.getElementById("pop").hidden`),
  "click=#starter p.muted",
  check("a plain click on the last part opens one comment box for the group", `!document.getElementById("pop").hidden && document.getElementById("pop-what").textContent.startsWith("3 parts")`),
  "type=#pop-text::Line these up", "click=#pop-go",
  check("the group note names every part and drops a pin on each", `(() => { const n = __app.notes.list()[0]; return n.where.split(" + ").length === 3 && n.where.includes("<ul#legend") && document.querySelectorAll(".pin").length === 3; })()`),
  `eval=document.getElementById("qClear").click(), "ok"`, "key=Escape",
  `eval=window.__waiting = false, "ok"`,
  "clicktext=Requests", "wait=300",
  check("Requests lists the rows of changes.md", `document.querySelectorAll("#reqList li").length >= 1 && !document.getElementById("reqErr").textContent`),
  "key=Escape",
  "click=#gearBtn", "click=#tsUp",
  check("the text size control changes and saves the size", `document.documentElement.style.getPropertyValue("--scale") === "1.05"`),
  `eval=(document.getElementById("themeSel").value = "dark", document.getElementById("themeSel").dispatchEvent(new Event("change")), "ok")`,
  check("the theme control sets dark", `document.documentElement.dataset.theme === "dark"`),
  "key=Escape",
  // Claude asks: a question file (as tools/ask.py writes it) shows in the card, with the outline on its part.
  `eval=__put(__app.askDir() + "/q-1.json", JSON.stringify({ id: "q-1", text: "Should Requests move to the left?", point: '<button#reqBtn.btn.ghost> "Requests"', choices: ["Move it", "Keep it"], demo: { dx: -60, dy: 0, dw: 0, dh: 0 }, request: 1, created: "2026-01-01T00:00:00Z" })), "ok"`,
  `eval=__put(__app.askDir() + "/broken.json", "{not json"), "ok"`,
  "wait=1500",
  check("a question shows in the Claude asks card, and a broken file is skipped", `!document.getElementById("askPanel").hidden && document.querySelectorAll("#askList [data-q]").length === 1 && document.getElementById("askList").textContent.includes("Should Requests move")`),
  check("the pointed part gets the dashed outline and label", `(() => { const m = [...document.querySelectorAll(".claude-mark")].pop(), t = document.getElementById("reqBtn").getBoundingClientRect(); if (!m) return false; const r = m.getBoundingClientRect(); return Math.abs(r.left - t.left) <= 6 && Math.abs(r.top - t.top) <= 6 && m.textContent.includes("◆"); })()`),
  check("Claude's arrow goes to the part, and a ghost shows the idea", `document.getElementById("claude-cursor").style.opacity === "1" && !!document.querySelector(".claude-ghost") && document.querySelector(".claude-mark").classList.contains("pulse")`),
  `eval=(window.__th = document.documentElement.dataset.theme, document.documentElement.dataset.theme = "light", "ok")`,
  check("Claude's arrow is ORANGE in light mode and carries a Claude tag", `getComputedStyle(document.querySelector("#claude-cursor path")).fill === "rgb(255, 159, 10)" && document.querySelector("#claude-cursor span").textContent === "Claude"`),
  check("the asked part has the orange long-short dash outline", `(() => { const d = document.querySelector(".claude-mark .pcout.claude .dash"); return !!d && getComputedStyle(d).strokeDasharray.split(/[ ,]+/).length === 4 && getComputedStyle(d).stroke === "rgb(255, 159, 10)"; })()`),
  `eval=(document.documentElement.dataset.theme = window.__th, "ok")`,
  check("the badge counts one open question", `document.getElementById("askBadge").textContent === "1" && !document.getElementById("askBadge").hidden`),
  "clicktext=Move it", "wait=500",
  check("a choice is written into the same question file", `JSON.parse(__mem[__app.askDir() + "/q-1.json"]).answer === "Move it" && !(__app.askDir() + "/q-1.json.page.tmp" in __mem)`),
  check("the badge goes away when no question is open", `document.getElementById("askBadge").hidden`),
  `eval=__put(__app.askDir() + "/q-2.json", JSON.stringify({ id: "q-2", text: "What should the empty list say?", created: "2026-01-01T00:01:00Z" })), "ok"`,
  "wait=1500",
  "type=#askList [data-q=q-2] .askt::Nothing yet", "key=Enter", "wait=500",
  check("a typed answer is written into the question file", `JSON.parse(__mem[__app.askDir() + "/q-2.json"]).answer === "Nothing yet"`),
  "click=#askX",
  check("✕ closes the card", `document.getElementById("askPanel").hidden`),
  "key=q",
  check("Q opens the card again", `!document.getElementById("askPanel").hidden`),
  "key=q",
  `eval=(document.getElementById("lblChk").click(), "ok")`,
  check("the toggle shows the words: Show word labels puts a word beside each icon", `document.body.classList.contains("labels") && document.getElementById("pointBtn").innerText.includes("Point and comment") && document.getElementById("reqBtn").innerText.includes("Requests") && document.getElementById("askBtn").innerText.includes("Questions")`),
  `eval=(document.getElementById("lblChk").click(), "ok")`,
  check("and turning it off takes the words away again", `!document.body.classList.contains("labels") && !/[A-Za-z]{3,}/.test(document.getElementById("pointBtn").innerText)`),
  // The What's new tour: nav bar, ring, Claude's arrow, keys, Show it, the catch-up list, and the Guide.
  check("every item starts unseen, and the gear shows the count", `__app.guide.unseen().length === __app.guide.newest().length && document.getElementById("gdBadge").textContent === String(__app.guide.newest().length)`),
  `eval=__app.guide.start({ items: __app.guide.newest() }), "ok"`,
  "wait=1700",
  check("the nav bar shows the version and the step", `!document.getElementById("gdNav").hidden && document.getElementById("gdTag").textContent.startsWith("v1 · 1 of ")`),
  check("the blue ring surrounds the part", `(() => { const a = document.getElementById("gdRing").getBoundingClientRect(), t = document.getElementById("pointBtn").getBoundingClientRect(); return !document.getElementById("gdRing").hidden && a.left <= t.left && a.top <= t.top && a.right >= t.right && a.bottom >= t.bottom; })()`),
  check("the card does not cover the part", `(() => { const c = document.getElementById("gdCard").getBoundingClientRect(), t = document.getElementById("pointBtn").getBoundingClientRect(); return c.right <= t.left || c.left >= t.right || c.bottom <= t.top || c.top >= t.bottom; })()`),
  check("Claude's arrow glides through the demo and nothing is pressed", `document.getElementById("claude-cursor").style.opacity === "1" && !document.body.classList.contains("pointing")`),
  `eval=window.__nav = JSON.stringify(document.getElementById("gdNav").getBoundingClientRect()), "ok"`,
  "key=ArrowRight", "wait=300",
  check("→ goes on, and the nav bar stays in one place", `document.getElementById("gdTag").textContent.includes("2 of ") && JSON.stringify(document.getElementById("gdNav").getBoundingClientRect()) === __nav`),
  `eval=__app.guide.start({ items: __app.guide.newest(), ix: __app.guide.newest().length - 1 }), "ok"`, "wait=300",
  check("a hidden part gets a Show it button", `!document.getElementById("gdShow").hidden && !document.getElementById("gdMiss").hidden`),
  "click=#gdShow", "wait=600",
  check("Show it opens the panel that holds the part, and the ring finds it", `!document.getElementById("gearPop").hidden && !document.getElementById("gdRing").hidden`),
  "key=Escape", "wait=200",
  check("Esc ends the tour and puts the panel back", `document.getElementById("gdNav").hidden && document.getElementById("gearPop").hidden`),
  check("seen steps leave the count", `__app.guide.unseen().length < __app.guide.newest().length`),
  `eval=__app.guide.list(), "ok"`, "wait=200",
  check("the catch-up list offers Play all unseen", `!!document.getElementById("gdPlayAll")`),
  "click=#gdMarkAll",
  check("Mark all as seen clears the count", `__app.guide.unseen().length === 0 && document.getElementById("gdBadge").hidden`),
  "key=Escape", "key=?", "wait=200",
  check("? opens the Guide", `!document.getElementById("gdGuide").hidden && document.querySelectorAll("#gdChaps details").length >= 2`),
  // Command+Enter and Ctrl+Enter send a comment. Plain Enter is a new line.
  "key=Escape", `eval=window.__n0 = __app.notes.list().length, "ok"`,
  "clicktext=Point and comment", "click=#starter h2", "type=#pop-text::Key test", "key=Enter",
  check("plain Enter does not send: the box stays open and the note count is the same", `!document.getElementById("pop").hidden && __app.notes.list().length === __n0 && document.getElementById("pop-text").value.includes("\\n")`),
  `eval=(document.getElementById("pop-text").value += "W".repeat(400), "ok")`,
  check("the comment field stays inside the card, with very long text", `(() => { const a = document.getElementById("pop-text").getBoundingClientRect(), b = document.getElementById("pop").getBoundingClientRect(); return a.width > 0 && a.right <= b.right + .5 && a.left >= b.left - .5; })()`),
  "key=Meta+Enter",
  check("Command+Enter in the comment box sends the note", `document.getElementById("pop").hidden && __app.notes.list().length === __n0 + 1 && !!document.querySelector(".pcsent")`),
  "clicktext=Point and comment", "click=#starter p", "type=#pop-text::Ctrl key test", "key=Control+Enter",
  check("Ctrl+Enter in the comment box sends the note", `document.getElementById("pop").hidden && __app.notes.list().length === __n0 + 2`),
  "clicktext=Point and comment", // Send ended Point; the next checks need it on
  // The whole page can be picked; its name must not carry the page's style text.
  `eval=(document.documentElement.prepend(Object.assign(document.createElement("style"), { textContent: ".zzmark{color:red}" })), "ok")`,
  `eval=(document.getElementById("hl").style.display = "block", document.documentElement.dispatchEvent(new MouseEvent("click", { bubbles: true, clientX: 5, clientY: 5 })), "ok")`,
  check("the hover box is hidden once the comment box opens, even with no scroll", `getComputedStyle(document.getElementById("hl")).display === "none"`),
  check("a picked page keeps its style text out of its name", `(() => { const w = document.getElementById("pop").dataset.what; return !document.getElementById("pop").hidden && w.includes("<html") && !w.includes("zzmark"); })()`),
  "type=#pop-text::Page note", "click=#pop-go",
  check("a picked page gets a valid selector: html", `(() => { const q = __app.notes.list().at(-1).sels[0]; return q === "html" && document.querySelector(q) === document.documentElement; })()`),
  "clicktext=Point and comment", // Send ended Point; the next checks need it on
  // The hover box follows the pointer over a part, and goes when the pointer leaves the page.
  `eval=(document.querySelector("#starter h2").dispatchEvent(new PointerEvent("pointermove", { bubbles: true })), "ok")`,
  check("the hover box shows over a part while pointing", `getComputedStyle(document.getElementById("hl")).display === "block"`),
  `eval=(document.documentElement.dispatchEvent(new Event("mouseleave")), "ok")`,
  check("the hover box hides when the pointer leaves the page", `getComputedStyle(document.getElementById("hl")).display === "none"`),
  `eval=(document.getElementById("chgDlg").dataset.where = "", document.getElementById("chgDlg").showModal(), "ok")`, "type=#c-text::Change by key", "key=Enter",
  check("plain Enter in the Change dialog does not send", `document.getElementById("chgDlg").open && __app.notes.list().length === __n0 + 3`),
  "key=Meta+Enter",
  check("Command+Enter in the Change dialog sends the note", `!document.getElementById("chgDlg").open && __app.notes.list().length === __n0 + 4`),
  // 0.5.3: the comment box stays inside the window as the field grows, and a fast double Command+Enter sends one note.
  "click=#starter h2", "type=#pop-text::Box test", "wait=400",
  `eval=(() => { const p = document.getElementById("pop"), t = document.getElementById("pop-text"); p.style.top = innerHeight - 130 + "px"; t.value = "line\\n".repeat(10); t.dispatchEvent(new Event("input")); return "ok"; })()`,
  check("the comment box stays inside the window as the field grows: Cancel and Send stay visible", `["pop", "pop-cancel", "pop-go"].every((id) => document.getElementById(id).getBoundingClientRect().bottom <= innerHeight)`),
  `eval=(window.__n2 = __app.notes.list().length, (() => { const t = document.getElementById("pop-text"); for (let i = 0; i < 2; i++) t.dispatchEvent(new KeyboardEvent("keydown", { key: "Enter", metaKey: true, bubbles: true })); })(), "ok")`,
  check("a fast double Command+Enter sends one note", `__app.notes.list().length === __n2 + 1`),
  ...lookSteps(check, { v2: true, def: "auto", gear: "gearBtn", pop: "gearPop", ta: "pop-text", boxId: "pop", app: ["#starter", "#starter h2", "#starter p", "#starter .muted"], open: ["clicktext=Point and comment", "click=#starter h2"] }),
  // 0.8: the wait pauses while Point is on, the quick step, and the agent mark.
  "reload", "wait=900", "click=#qSend", "click=#qClear", "key=Escape", `eval=__app.sendWait = 3000, "ok"`,
  "clicktext=Point and comment", "click=#starter h2", "type=#pop-text::Pause test", "click=#pop-go", "clicktext=Point and comment", "wait=3600",
  `eval=window.__p1 = __bg.length + "|" + document.getElementById("qSend").title + "|" + document.body.classList.contains("pointing"), "ok"`,
  "key=Escape", "wait=1400",
  `eval=window.__p2 = __bg.length, "ok"`,
  "wait=2400",
  check(QUICK_NAMES.pause, `__p1 === "0|⏸ 1 note wait|true" && __p2 === 0 && __bg.length === 1`),
  ...quickSteps(check, { v2: true, ns: "__app", q: "__app.notes.list()", sendNow: "__app.notes.sendNow()", gear: "gearBtn" }),
  // 0.11: the notes file in the app's folder, the collected notes, and What's new from the worker.
  `eval=(localStorage.clear(), "ok")`, "reload", "wait=900", `eval=__app.sendWait = 600000, "ok"`,
  "clicktext=Point and comment", "click=#starter h2", "type=#pop-text::Notes file test", "click=#pop-go", "key=Escape", "wait=900",
  check(NF.write, `(() => { const f = JSON.parse(__mem[__app.kitFile("notes.json")]), n = f.notes[0], p = n.parts[0], b = p.box, v = b.viewport; return f.notes.length === 1 && /^[a-z0-9-]+$/.test(f.surface) && p.surface === f.surface && !isNaN(Date.parse(f.updated)) && n.id === __app.nid(__app.notes.list()[0]) && n.status === "waiting" && n.text === "Notes file test" && p.kind === "heading" && document.querySelector(p.selector) === document.querySelector("#starter h2") && b.w > 0 && b.h > 0 && b.x >= 0 && b.y >= 0 && b.x + b.w <= v.w && b.y + b.h <= v.h && v.w === innerWidth; })()`),
  `eval=(window.__w0 = __mt[__app.kitFile("notes.json")], "ok")`,
  "click=#qSend", `click=[aria-label="Edit note 1"]`, `eval=(document.querySelector("#qList textarea").value = "Notes file edited", "ok")`, `click=[aria-label="Edit note 1"]`, "wait=900",
  `eval=(window.__e = JSON.parse(__mem[__app.kitFile("notes.json")]).notes, "ok")`,
  `click=[aria-label="Delete note 1"]`, "wait=900",
  check(NF.rewrite, `__e.length === 1 && __e[0].text === "Notes file edited" && JSON.parse(__mem[__app.kitFile("notes.json")]).notes.length === 0 && __mt[__app.kitFile("notes.json")] > __w0`),
  "key=Escape",
  "clicktext=Point and comment", "click=#starter h2", "type=#pop-text::Collected note", "click=#pop-go", "key=Escape", "wait=900",
  `eval=(__put(__app.kitFile("collected.json"), JSON.stringify({ ids: [__app.nid(__app.notes.list()[0])], updated: "2026-12-06T10:00:00Z" })), "ok")`, "wait=1600",
  check(NF.chip, `document.getElementById("qSend").title === "◐ 1 note with the worker" && !document.getElementById("qSend").hidden`),
  "click=#qSend",
  check(NF.shown, `document.getElementById("qList").textContent.includes("◐ with the worker") && __app.notes.list().length === 0 && __app.sent().length === 1`),
  `eval=(__app.notes.sendNow(), "ok")`, "wait=800",
  check(NF.push, `__bg.length === 0 && __runs.filter((r) => r.includes("--bg")).length === 0 && JSON.parse(__mem[__app.kitFile("notes.json")]).notes[0].status === "sent"`),
  "key=Escape",
  check(NF.none, `!document.getElementById("gdBadge").textContent.includes("x") && document.getElementById("gdBadge").hidden === (__app.guide.unseen().length === 0)`),
  `eval=(__put(__app.kitFile("whats-new.json"), "not json {"), "ok")`, "wait=1300",
  check(NF.bad, `document.getElementById("app").hidden === false && (document.getElementById("gdBadge").hidden || Number(document.getElementById("gdBadge").textContent) === __app.guide.unseen().length)`),
  `eval=(__put(__app.kitFile("whats-new.json"), JSON.stringify({ entries: [{ id: "w1", title: "Worker title one", text: "Worker text one", at: "2026-12-06T10:00:00Z" }, { id: "w2", title: "<b>Markup</b>", text: "<img src=x onerror=window.__xss=1>", at: "2026-12-06T10:05:00Z" }, { id: "", title: "no id" }, 7] })), "ok")`, "wait=1300",
  check(NF.badge, `Number(document.getElementById("gdBadge").textContent) === __app.guide.unseen().length + 2`),
  `eval=__app.guide.list(), "ok"`, "wait=300",
  check(NF.news, `(() => { const t = document.getElementById("gdList").textContent; return t.includes("From the worker") && t.includes("Worker title one") && t.includes("Worker text one") && t.includes("<b>Markup</b>") && !t.includes("no id") && !document.querySelector("#gdList img, #gdList b:not(:empty) b") && !window.__xss; })()`),
  "key=Escape", `eval=__app.guide.list(), "ok"`, "wait=300",
  check(NF.once, `!document.getElementById("gdList").textContent.includes("Worker title one") && !JSON.parse(localStorage.getItem("{{APP_SLUG}}-wn-seen")).includes("w3") && JSON.parse(localStorage.getItem("{{APP_SLUG}}-wn-seen")).join() === "w1,w2"`),
  // 0.17: the app matches Site Review: the owner's notes on Settings, the comment box and Requests.
  `eval=(localStorage.clear(), "ok")`, "reload", "wait=900", "size=833x573", "click=#gearBtn", "wait=300", "click=#lookReset", "wait=300",
  check(LK.seg, `(() => { const on = document.querySelector('#lookTheme [aria-pressed="true"]'), off = document.querySelector('#lookTheme [aria-pressed="false"]'), a = getComputedStyle(on, "::after"); return a.content === "none" && getComputedStyle(on).backgroundColor !== "rgba(0, 0, 0, 0)" && +getComputedStyle(on).fontWeight >= 700 && +getComputedStyle(off).fontWeight < 700; })()`),
  `eval=(window.__circ = "pending", ${circleJs}, "ok")`, "wait=3500",
  check(LK.circle, `__circ === ""`), `eval=(${ptTo("lookPt", 13)}, "ok")`,
  check(LK.agent, `(() => { const b = ${E("agBtn")}; return b.getAttribute("aria-label") === "AI agent: Claude" && b.title === "AI agent: Claude" && !!b.querySelector("svg.lg") && !b.textContent.trim() && ${E("agMenu")}.hidden && !${E("lookAgent")} && b.getBoundingClientRect().width < 140; })()`),
  "click=#agBtn", "wait=200",
  check(LK.agentMenu, `(() => { const m = ${E("agMenu")}, it = [...m.querySelectorAll("button")]; return !m.hidden && it.length === 4 && it.every((x) => x.querySelector("svg.lg") && x.getBoundingClientRect().width > 40) && it.map((x) => x.textContent.trim()).join() === "Claude,Codex,Gemini,Other" && ${E("agBtn")}.getAttribute("aria-expanded") === "true"; })()`),
  `click=[data-ag="codex"]`, "wait=200",
  check(LK.agentPick, `(() => { const b = ${E("agBtn")}; return b.getAttribute("aria-label") === "AI agent: Codex" && b.title === "AI agent: Codex" && ${E("agMenu")}.hidden && localStorage.getItem("kit.agent") === "codex" && ${E("pointBtn")}.dataset.agent === "codex"; })()`),
  "click=#agBtn", `click=[data-ag="claude"]`, "wait=200",
  `eval=(window.__c0 = ${E("cbPt")}.value + ":" + getComputedStyle(${E("pop-text")}).fontSize, "ok")`, "click=#cbPtUp", "wait=200",
  `eval=(window.__c1 = ${E("cbPt")}.value + ":" + getComputedStyle(${E("pop-text")}).fontSize + ":" + JSON.parse(localStorage.getItem("kit.look")).cb, ${ptTo("cbPt", 99)}, window.__c2 = ${E("cbPt")}.value + ":" + getComputedStyle(${E("pop-text")}).fontSize, ${ptTo("cbPt", 2)}, window.__c3 = ${E("cbPt")}.value, ${ptTo("cbPt", "abc")}, window.__c4 = ${E("cbPt")}.value, "ok")`,
  check(LK.cbset, `(() => { const [n0, f0] = __c0.split(":"), [n1, f1, sv] = __c1.split(":"); return ${E("cbPt")}.min === "12" && ${E("cbPt")}.max === "28" && Math.round(parseFloat(f0)) === +n0 && +n1 === +n0 + 1 && f1 === n1 + "px" && +sv === +n1 && __c2 === "28:28px" && __c3 === "12" && __c4 === "12"; })()`),
  "key=Escape", "clicktext=Point and comment", "click=#starter h2", "wait=300",
  `eval=(window.__p0 = parseFloat(getComputedStyle(${E("pop-text")}).fontSize), window.__p0n = ${E("cbPt")}.value, "ok")`,
  check(LK.cbbox, `!document.getElementById("popFontUp") && !document.getElementById("popFontDn") && !${E("pop")}.querySelector("[id*=Font], [aria-label*=Larger], [aria-label*=Smaller]") && String(__p0) === __p0n && !${E("pop")}.hidden`),
  "key=Escape", "key=Escape", "click=#gearBtn", "wait=300", "click=#lookReset", "wait=300",
  check(LK.cbReset, `JSON.parse(localStorage.getItem("kit.look")).cb === null && parseFloat(getComputedStyle(${E("pop-text")}).fontSize) > 12 && ${E("cbPt")}.value === String(Math.round(parseFloat(getComputedStyle(${E("pop-text")}).fontSize)))`),
  `eval=(localStorage.setItem("kit.look", JSON.stringify({ style: "outline", cb: 99 })), "ok")`, "reload", "wait=1500",
  `eval=(localStorage.setItem("__o1", JSON.parse(localStorage.getItem("kit.look")).outline + ":" + JSON.parse(localStorage.getItem("kit.look")).cb + ":" + document.documentElement.dataset.ko), localStorage.setItem("kit.look", JSON.stringify({ style: "square", cb: "x" })), "ok")`, "reload", "wait=1500",
  `eval=(localStorage.setItem("__o2", JSON.parse(localStorage.getItem("kit.look")).outline + ":" + JSON.parse(localStorage.getItem("kit.look")).cb + ":" + document.documentElement.dataset.ko), localStorage.setItem("kit.look", JSON.stringify({ outline: true })), "ok")`, "reload", "wait=1500",
  check(LK.cbOld, `localStorage.getItem("__o1") === "true:28:1" && localStorage.getItem("__o2") === "false:null:0" && JSON.parse(localStorage.getItem("kit.look")).outline === true && document.documentElement.dataset.ko === "1"`),
  `eval=(localStorage.removeItem("__o1"), localStorage.removeItem("__o2"), localStorage.removeItem("kit.look"), "ok")`, "reload", "wait=800",
  // Requests: Clear finished and Cancel waiting
  `eval=(__app.sendWait = 600000, window.__ledger = ${JSON.stringify(LEDGER)}, "ok")`, "wait=400", "click=#reqBtn", "wait=600",
  check(RQ.show, `${rows} === 5`),
  "click=#reqClear", "wait=300",
  check(RQ.clear, `${rows} === 1 && document.querySelector("#reqList .tx").textContent === "Third" && ${RES} === "✔ Cleared 4 finished requests from this list. changes.md is unchanged." && window.__ledger === ${JSON.stringify(LEDGER)} && !Object.keys(__mem).some((k) => k.endsWith("changes.md"))`),
  "reload", "wait=800", `eval=(window.__ledger = ${JSON.stringify(LEDGER)}, "ok")`, "click=#reqBtn", "wait=600",
  `eval=(window.__r1 = ${rows} + ":" + !document.getElementById("reqShow").hidden, "ok")`, "click=#reqShow", "wait=300",
  check(RQ.persist, `__r1 === "1:true" && ${rows} === 5 && ${RES} === "✔ Showing 4 cleared requests again."`),
  `eval=(__app.sendWait = 600000, "ok")`, "key=Escape",
  ...waitNote("Waiting one"), ...waitNote("Waiting two"),
  "click=#reqBtn", "wait=500", "click=#reqCancel", "wait=200",
  check(RQ.ask, `${RES} === "Cancel 2 waiting notes? They will never be sent." && !document.getElementById("reqSure").hidden && document.getElementById("reqClear").hidden && __app.notes.list().length === 2`),
  "click=#reqNo", "wait=200",
  check(RQ.no, `__app.notes.list().length === 2 && ${RES} === "◐ Nothing cancelled." && document.getElementById("reqSure").hidden && !document.getElementById("reqCancel").hidden`),
  "click=#reqCancel", "wait=200", "click=#reqSure", "wait=300",
  check(RQ.sure, `__app.notes.list().length === 0 && ${RES} === "✔ Cancelled 2 waiting notes. They will not be sent." && __bg.length === 0 && __sizeAsks.length === 0 && document.getElementById("reqSure").hidden`),
  // 0.18: DONE by note id, the pickup line, and the stricter notes.
  `eval=(localStorage.clear(), "ok")`, "reload", "wait=900",
  `eval=(__app.sendWait = 600000, window.__haiku = "", window.__ledger = ${JSON.stringify(HDR)} + "| stale-1 | An old row | DONE abc1234 | |\\n", window.__n1 = __app.addNote("First open note", "", [], [], []).uid, window.__n2 = __app.addNote("Second open note", "", [], [], []).uid, __app.addNote("Stale note", "", [], [], [], "stale-1"), __app.addNote("Legacy", "", [], [], [], "legacy-x").uid = undefined, __app.notes.list().find((n) => n.text === "Legacy").id = 41, "ok")`,
  check(PK.uuid + " (new note)", `/^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/.test(__n1) && __app.nid(__app.notes.list().find((n) => n.text === "Legacy")) === "41"`),
  `eval=(__app.notes.sendNow(), "ok")`, "wait=1200",
  check(PK.brief, `__bg.length === 1 && __bg[0].includes("Note " + __n1 + ":") && __bg[0].includes("Note " + __n2 + ":") && __bg[0].includes("Ledger rule") && __bg[0].includes("# column") && __app.sent().length === 4`),
  check(PK.stale, `__app.sent().some((n) => n.text === "Stale note")`),
  `eval=(window.__ledger += "|   | First open note | DONE zzz | |\\n| 99 | First open note | DONE zzz | |\\n| " + __n2 + " | Second open note | DONE abc1234 | |\\n| 41 | Legacy | DONE abc1234 | |\\n", "ok")`, "wait=1600",
  check(PK.byId, `(() => { const t = __app.sent().map((n) => n.text); return t.includes("First open note") && !t.includes("Second open note") && !!document.querySelector(".pcstamp") && document.querySelector(".pcstamp").textContent === "✔ DONE"; })()`),
  check(PK.noId, `__app.sent().some((n) => n.text === "First open note") && __app.sent().length === 2`),
  check(PK.uuid + " (an older note with a number id is marked done by that id)", `!__app.sent().some((n) => n.text === "Legacy")`),
  // The pickup line. Time only moves forward, so the old pickup comes first. A collected note keeps the chip; the popover shows the line.
  `eval=(window.__iso = (ms) => new Date(Date.now() + ms).toISOString(), __put(__app.kitFile("pickup.json"), JSON.stringify({ at: __iso(-300000), ok: true })), __app.sent().forEach((n) => { n.b = Date.now() - 400000; }), "ok")`, "wait=1500", "click=#qSend",
  check(PK.late, `(() => { const p = document.getElementById("pickup"), c = document.getElementById("qSend"); return !p.hidden && p.textContent === "◐ Delayed — last pickup 5 min ago" && p.classList.contains("bad") && c.title === p.textContent && !c.hidden; })()`),
  `eval=(__app.sent().forEach((n) => { n.b = Date.now(); }), __put(__app.kitFile("collected.json"), JSON.stringify({ ids: [__n1] })), __put(__app.kitFile("pickup.json"), JSON.stringify({ at: __iso(0), ok: true })), "ok")`, "wait=1500",
  check(PK.good, `(() => { const p = document.getElementById("pickup"); return !p.hidden && /^✔ Picked up \\d+ s ago$/.test(p.textContent) && p.classList.contains("good") && getComputedStyle(p).color !== getComputedStyle(document.getElementById("qErr")).color; })()`),
  `eval=(__put(__app.kitFile("pickup.json"), JSON.stringify({ at: __iso(0), ok: false, error: "notes.json is damaged" })), "ok")`, "wait=1500",
  `eval=(window.__f1 = document.getElementById("pickup").textContent + "|" + document.getElementById("pickup").className, __put(__app.kitFile("pickup.json"), JSON.stringify({ at: __iso(-60000), ok: true })), "ok")`, "wait=1500",
  `eval=(window.__f2 = document.getElementById("pickup").textContent, __put(__app.kitFile("pickup.json"), JSON.stringify({ at: __iso(3000), ok: true })), "ok")`, "wait=1500",
  check(PK.fail, `__f1 === "✖ Pickup failed|pickup bad" && __f2 === "✖ Pickup failed" && /^✔ Picked up \\d+ s ago$/.test(document.getElementById("pickup").textContent)`),
  // Stricter notes: a resend, a conflict, a note that is too big, and the text cap.
  `eval=(window.__c0 = __app.notes.list().length, window.__d = "", (() => { try { __app.addNote("Same words", "", [], [], [], "dup-1"); __app.addNote("Same words", "", [], [], [], "dup-1"); } catch (e) { window.__d = e.message; } })(), "ok")`,
  check(PK.dup, `__d === "" && __app.notes.list().length === __c0 + 1`),
  `eval=(window.__e1 = "", (() => { try { __app.addNote("Other words", "", [], [], [], "dup-1"); } catch (e) { window.__e1 = e.message; } })(), "ok")`,
  check(PK.conflict, `/^conflict/.test(__e1) && __app.notes.list().length === __c0 + 1`),
  `eval=(window.__e2 = "", (() => { try { __app.addNote("Big", "", [], [], [{ id: "a", name: "A part", kind: "other", location: "/", selector: "body", text: "x".repeat(70000), box: { x: 0, y: 0, w: 1, h: 1, unit: "css-px", viewport: { w: 10, h: 10 } } }]); } catch (e) { window.__e2 = e.message; } })(), "ok")`,
  `key=Escape`, "clicktext=Point and comment", "click=#starter h2", `eval=(document.getElementById("pop-text").value = "y".repeat(4001), "ok")`, "click=#pop-go",
  check(PK.big, `/bytes; the limit is 65536/.test(__e2) && __app.notes.list().length === __c0 + 1 && !document.getElementById("pop").hidden && /^✖ Note not saved: the text is over 4,000/.test(document.getElementById("pop-err").textContent) && document.getElementById("pop-text").value.length === 4001`),
  check(PK.cap, `document.getElementById("pop-text").maxLength === 4000`),
  "key=Escape",
  "key=Escape", "size=1000x700",
  "key=Escape", ...keySteps(check, "pointBtn", "gearBtn", "pkBtn", "pkReset", `document.querySelector('meta[name="telic-point-key"]').content = "Ctrl+Alt+J"`),
  ...sharedSteps(check, "gearBtn", "pkBtn", ["kit.pointKey", "kit.labels", "kit.scale", "kit.theme", "kit.look", "kit.agent"]),
  ...seedSteps(check, "pkBtn", { "kit.scale": "1.2" }),
  ...carrySteps(check, "pkBtn"),
  // 0.32.0: "blocked" alone does not mean that the worker waits on a question.
  `eval=(__app.sendWait = 600000, __app.addNote("Wait one", "", [], [], []), "ok")`,
  ...waitSteps(check, { name: `document.title + " change"`, send: "__app.notes.sendNow()", left: "__app.notes.list().length", add: [`eval=(__app.addNote("Wait two", "", [], [], []), "ok")`] }),
];
// --break: each run damages one new look feature in a copy of the page; the check named on the right must then fail.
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
  [`|| PK.norm(document.querySelector('meta[name="telic-point-key"]')?.content) ||`, "||", KY.base],
  ['save("pointKey", k); return pkPaint', 'return pkPaint', KY.use],
  ['pkRec = false; save("pointKey", ""); pkPaint(', 'pkRec = false; pkPaint(', KY.reset],
  // 0.18 breaks
  [`$("pop").hidden = true; clearGroup(); setPointing(false); // Send ends point mode`, `$("pop").hidden = true; clearGroup(); // Send ends point mode`, PK.sendEnds],
  [".filter((x) => st.ids.includes(nid(x)) && !x.pre.includes(nid(x))).map((x) => x.b)", ".filter((x) => st.ids.length > 0).map((x) => x.b)", PK.byId, [["x.b === b && st.ids.includes(nid(x)) && !x.pre.includes(nid(x))", "x.b === b"]]],
  [".filter((x) => st.ids.includes(nid(x)) && !x.pre.includes(nid(x))).map((x) => x.b)", ".filter((x) => st.ids.length > 0).map((x) => x.b)", PK.noId, [["x.b === b && st.ids.includes(nid(x)) && !x.pre.includes(nid(x))", "x.b === b"]]],
  [".filter((x) => st.ids.includes(nid(x)) && !x.pre.includes(nid(x))).map((x) => x.b)", ".filter((x) => st.ids.includes(nid(x))).map((x) => x.b)", PK.stale, [["x.b === b && st.ids.includes(nid(x)) && !x.pre.includes(nid(x))", "x.b === b && st.ids.includes(nid(x))"]]],
  ["const noteLine = (x) => `Note ${nid(x)}: ", "const noteLine = (x) => `Note ${x.id}: ", PK.brief],
  ["const nid = (x) => x.uid || String(x.id);", "const nid = (x) => x.uid;", PK.uuid + " (an older note with a number id is marked done by that id)"],
  ["now - ref > PICK_LATE", "now - ref > 1e12", PK.late],
  ['`✔ Picked up ${s < 60', '`Picked up ${s < 60', PK.good],
  ['{ text: "✖ Pickup failed", bad: true }', '{ text: "✔ Picked up 0 s ago" }', PK.fail],
  ["(pk && at < pk.at)", "false", PK.fail],
  ["if (old.text === x.text && JSON.stringify(old.sels) === JSON.stringify(x.sels) && old.where === x.where) return old;", "if (false) return old;", PK.dup],
  ['throw new Error("conflict: a note with this id and other content exists.");', "{}", PK.conflict],
  ["if (bytes > NOTE_MAX_BYTES) throw", "if (bytes > 1e9) throw", PK.big],
  ['maxlength="4000" autocomplete="off"', 'autocomplete="off"', PK.cap],
  ['grow($("pop-text")); $("pop-err")', '$("pop-err")', "the comment field grows with its text"],
  ["body.labels .lb { display: inline; }", "body.labels .lb { display: none; }", "the toggle shows the words"],
  [".lb { display: none; }", ".lb { display: inline; }", "the bar shows no words by default"],
  ['aria-label="Point and comment" title="Point and comment" hidden>', 'title="Point and comment" hidden>', "each icon button has an aria-label"],
  ['[[0, 0], [.5, 0], [1, 0], [1, .5], [1, 1], [.5, 1], [0, 1], [0, .5]].forEach(', "[[0, 0], [1, 0], [1, 1], [0, 1]].forEach(", "each select box sits on its part, with EIGHT handles"],
  ["? humanName(es[0]) :", "? nameOf(es[0]) :", "the comment box names the part in plain words"],
  ['go.className = "btn sent"; go.textContent = "◐ SENT";', 'go.className = "btn"; go.textContent = "Send";', "Send shows ◐ SENT"],
  ["setTimeout(() => c.remove(), 1000);", "setTimeout(() => {}, 1000);", "the ◐ SENT picture closes"],
  ['style="fill: var(--pc-or)"', 'style="fill: var(--accent)"', "Claude's arrow is ORANGE"],
  ["st.done > x.done0 && st.open === 0", "st.done > 999", "when the change is DONE, a tilted"],
  ['(ev.metaKey || ev.ctrlKey) && !ev.isComposing && !ev.target.closest("[hidden]")) { ev.preventDefault(); $(go).click(); }', '(ev.metaKey || ev.ctrlKey) && !ev.isComposing && !ev.target.closest("[hidden]")) { }', "Command+Enter in the comment box sends the note"],
  ['ev.key === "Enter" && (ev.metaKey || ev.ctrlKey)', 'ev.key === "Enter"', "plain Enter does not send"],
  ['function openPop(x, y) {\n  $("hl").style.display = "none";\n', "function openPop(x, y) {\n", "the hover box is hidden once the comment box opens"],
  ['document.documentElement.addEventListener("mouseleave", () => { $("hl").style.display = "none"; });', "", "the hover box hides when the pointer leaves the page"],
  [".pcbox .btn.rnd { display: inline-flex; align-items: center; justify-content: center; gap: 6px; width: 34px; height: 34px; padding: 0;", ".pcbox .btn.rnd { width: auto; height: auto;", "Cancel and Send are round 34px icon buttons"],
  ['const t = (e.getAttribute?.("aria-label") || textOf(e) ||', 'const t = (e.getAttribute?.("aria-label") || e.textContent ||', "a picked page keeps its style text out of its name"],
  ["Edit changes.md in the app's folder itself, never a copy inside a git worktree", "Edit changes.md", "the brief says to edit changes.md in the app's folder"],
  ['if (e === document.documentElement) return "html"; if (e === document.body) return "body";', "", "a picked page gets a valid selector"],
  ['  $("pop-text").addEventListener("input", clampBox);\n', "", "the comment box stays inside the window as the field grows"],
  ['&& !ev.target.closest("[hidden]")) {', ") {", "a fast double Command+Enter sends one note", [['$("pop-text").value.trim(), t = popTarget; $("pop-text").value = "";', '$("pop-text").value.trim(), t = popTarget;']]],
  // 0.7
  ['S.setProperty("--ks", String(look.pt / 15));', '', LOOK_NAMES.size],
  ["width: min(calc(340px * var(--ks)), calc(100vw - 16px)); max-width: none;", "width: calc(340px * var(--ks)); max-width: none;", LOOK_NAMES.fit],
  [':root[data-kt="dark"] { --bg: #14181E; --panel: #1C222A; --ink: #E8ECF0;', ':root[data-kt="darkx"] { --bg: #14181E; --panel: #1C222A; --ink: #E8ECF0;', LOOK_NAMES.vars],
  [':root[data-kt="dark"] { --bg: #14181E; --panel: #1C222A; --ink: #E8ECF0;', ':root[data-kt="dark"] { --bg: #14181E; --panel: #1C222A; --ink: #5A6470;', LOOK_NAMES.contrast],
  ['SH.set("kit.look", JSON.stringify(look));', "", LOOK_NAMES.reload],
  ['$("lookReset").onclick = () => { look = { ...LOOK_DEF }; $("lblChk").checked = false; $("lblChk").onchange(); applyLook(); };', '$("lookReset").onclick = () => {};', LOOK_NAMES.reset],
  ['$("lookPtUp").onclick = () => { look.pt += 1; applyLook(); };', '$("lookPtUp").onclick = () => {};', LOOK_NAMES.pt],
  ['PT_MAX = 24, clampPt', 'PT_MAX = 999, clampPt', LOOK_NAMES.pt],
  ['function readLook() { look = { ...LOOK_DEF };', 'function readLook() { look = { ...LOOK_DEF, pt: 15 };', LOOK_NAMES.def],
  ['const pr = LOOK_SIZES.find((x) => x[0] === l.size); if (Number.isFinite(Number(l.pt))', 'const pr = LOOK_SIZES.find((x) => x[0] === l.size); if (false', LOOK_NAMES.ptReload],
  [':root, main {\n  --app-bg', ':root {\n  --app-bg', LOOK_NAMES.app],
  // 0.11
  ['if (k === "queue" || k === "sent") notesDirty(); }', ' }', NF.write],
  ['await collectTick(); const q = queue.slice();', 'const q = queue.slice();', NF.push, [['const mv = queue.filter(isCollected);', 'const mv = [];']]],
  ['c.hidden = !n && !wk;', 'c.hidden = !n;', NF.chip],
  ['$("qList").replaceChildren(...withWorker, ...queue.map(', '$("qList").replaceChildren(...queue.map(', NF.shown],
  ['typeof e.id === "string" && e.id && typeof e.title', 'typeof e.id === "string" && typeof e.title', NF.news],
  ['wnShown.forEach((e) => wnSeen.add(e.id)); save("wn-seen", [...wnSeen]);', '', NF.once],
  ['const n = gdUnseen().length + wnUnseen().length;', 'const n = gdUnseen().length;', NF.badge],
  ['await D.fs.rename(f + ".page.tmp", f); nwFailed = false;', 'nwFailed = false;', NF.write],
  // 0.8
  ['const waitStops = () => pointing || !$("qPop").hidden', 'const waitStops = () => !$("qPop").hidden', QUICK_NAMES.pause],
  ["const plan = await quickStep(q); if (plan) q.forEach", "const plan = (await Promise.all(q.map((x) => quickStep([x]))))[0]; if (plan) q.forEach", QUICK_NAMES.one],
  ["startChange(queueBrief(q, plan), \"\")", "startChange(queueBrief(q), \"\")", QUICK_NAMES.group],
  ["l.length === n && new Set(l).size === n && ", "", QUICK_NAMES.bad],
  ["sleep(__app.quickWait).then(() => null)", "new Promise(() => {})", QUICK_NAMES.slow],
  ['function setAgent(a) { SH.set("kit.agent", a); paintMark(); }', "function setAgent(a) { paintMark(); }", QUICK_NAMES.marks],
  ["(a.model && !model)", "false", QUICK_NAMES.agent],
  ["#pop { z-index: 36; }", "#pop { z-index: 1; }", "the comment box is the top layer over a popover that covers it"],
  // 0.12 (BREAK_FROM = the index of the first of these fifteen)
  [':root[data-kh="0"]{--shp:none;--shc:none}', ':root[data-kh="0"]{--shpx:none;--shc:none}', LOOK_NAMES.shadow],
  ['data-km="0"] :is(', 'data-km="9"] :is(', LOOK_NAMES.motion],
  [':root[data-ko="1"]{--kbd:1px solid rgb(var(--ink-rgb)/.35)}', ':root[data-ko="1"]{--kbd:0 solid rgb(var(--ink-rgb)/.35)}', LOOK_NAMES2.outline],
  ['<span class="tl">Button outlines</span>', '<span class="tl">Outlines</span>', LOOK_NAMES2.styles],
  ["height:calc(40px*var(--ks)*var(--kb,1));min-height:0;padding:0;border:var(--kbd,0)", "height:calc(40px*var(--ks));min-height:0;padding:0;border:var(--kbd,0)", LOOK_NAMES.bsize],
  ["border-radius:var(--kr,999px);background:var(--kbg,transparent)", "border-radius:999px;background:var(--kbg,transparent)", LOOK_NAMES.round],
  ["gap: calc(4px * var(--kd, 1)); padding:", "gap: 4px; padding:", LOOK_NAMES.space],
  ["padding: calc(5px * var(--kp, 1)) 12px;", "padding: 5px 12px;", LOOK_NAMES.barh],
  ["look.shadow = l.shadow !== false;", "look.shadow = true;", LOOK_NAMES.persist],
  ["look = { ...LOOK_DEF }; $(\"lblChk\").checked = false;", "look = { ...LOOK_DEF, kb: look.kb }; $(\"lblChk\").checked = false;", LOOK_NAMES.reset2],
  ["look.motion = l.motion !== false;", "look.motion = !!l.motion;", LOOK_NAMES.old],
  ['S.setProperty("--kb", String(look.kb / 100));', 'S.setProperty("--kb", String(look.kb / 100)); document.getElementById("starter").style.color = look.kb > 120 ? "red" : "";', LOOK_NAMES.ctlApp],
  // 0.14: the look of the bar and Settings (Hairline bar, Glass buttons)
  ['const LOOK_THEMES = [["light", "Light"], ["dark", "Dark"], ["auto", "Auto"]];', 'const LOOK_THEMES = [["light", "Light"], ["dark", "Dark"], ["auto", "Auto"], ["teal", "Teal"]];', LOOK_NAMES.themes],
  [':root[data-kt="dark"] { --bg: #14181E; --panel: #1C222A;', ':root[data-kt="dark"] { --bg: #14181E; --panel: #FFFFFF;', LOOK_NAMES.dark],
  ["border:var(--kbd,0);border-radius", "border:1px solid var(--ink);border-radius", LOOK_NAMES.noborder],
  ['[aria-expanded="true"]::after{content:"";position:absolute;bottom', '[aria-expanded="true"]::after{content:none;position:absolute;bottom', LOOK_NAMES.dot],
  ['.look .seg button[aria-pressed="true"] .lg{display:block}', '.look .seg button[aria-pressed="true"] .lg{display:none}', LOOK_NAMES.agent],
  ['const themeOf = (t) => (t === "light" || t === "dark" || t === "auto" ? t :', 'const themeOf = (t) => (t === "teal" ? t : t === "light" || t === "dark" || t === "auto" ? t :', LOOK_NAMES.oldTheme],
  ['id="kbSize" min="80" max="140" step="5" aria-label="Button size"', 'id="kbSize" min="80" max="140" step="5"', LOOK_NAMES.names],
  ["overflow-y:auto;overscroll-behavior:contain", "overflow-y:visible;overscroll-behavior:contain", LOOK_NAMES.scroll],
  // 0.17 (the app matches Site Review)
  ['.look .seg button[aria-pressed="true"]{background:color-mix(in srgb,var(--accent) 18%,transparent);color:var(--ink);font-weight:700;', '.look .seg button[aria-pressed="true"]{background:color-mix(in srgb,var(--accent) 18%,transparent);color:var(--ink);font-weight:500;', LK.seg],
  ['.look .seg .lg{', '.look .seg button[aria-pressed="true"]::after{content:"";position:absolute;left:50%;bottom:1px;width:.83em;height:2px;background:var(--accent)}.look .seg .lg{', LK.seg],
  ["flex:none;width:calc(40px*var(--ks)*var(--kb,1));aspect-ratio:1;", "flex:none;min-width:calc(52px*var(--ks)*var(--kb,1));aspect-ratio:auto;", LK.circle],
  ['$("agBtn").title = $("agBtn").ariaLabel = "AI agent: " + nm;', '$("agBtn").title = "AI agent: " + nm;', LK.agent],
  ['() => { setAgent(k); agOpen(false); }', '() => { setAgent(k); }', LK.agentPick],
  ['const CB_MIN = 12, CB_MAX = 28,', 'const CB_MIN = 12, CB_MAX = 99,', LK.cbset],
  ['<div class="acts"><button class="btn ghost rnd" id="pop-cancel"', '<div class="acts"><button class="btn" id="popFontUp">A+</button><button class="btn ghost rnd" id="pop-cancel"', LK.cbbox],
  ['look.outline = l.outline === true || l.style === "outline";', 'look.outline = l.outline === true;', LK.cbOld],
  ['f.forEach((r) => reqHide.add(r.n));', '', RQ.clear],
  ['save("req-hidden", [...reqHide]); renderR', 'renderR', RQ.persist],
  ['reqAsk(true); $("reqNo").focus(); };', '$("reqSure").onclick(); };', RQ.ask],
  ['$("reqNo").onclick = () => { reqAsk(false);', '$("reqNo").onclick = () => { queue = []; reqAsk(false);', RQ.no],
  ['queue = queue.filter(isCollected); if (!queue.length) held = false;', 'if (!queue.length) held = false;', RQ.sure],
  ...WAIT_BREAKS,
];
const desk = (extra) => { try { return execFileSync("node", [join(here, "desk.mjs"), ...extra, "--hash", "qa", ...steps], { encoding: "utf8" }); } catch (e) { return String(e.stdout || "") + String(e.message || e); } };
if (process.argv.includes("--break")) {
  const base = execFileSync("python3", ["-c", `import sys; sys.path.insert(0, ${JSON.stringify(here)}); import build_preview as b; sys.stdout.write(b.build())`], { encoding: "utf8", maxBuffer: 1 << 26 });
  const dir = mkdtempSync(join(tmpdir(), "clicks-break-")); let code = 0;
  for (const [a, b, name, more] of BREAKS.slice(+process.env.BREAK_FROM || 0, +process.env.BREAK_TO || undefined)) { // BREAK_FROM and BREAK_TO pick a slice
    if (![a, ...(more || []).map((m) => m[0])].every((x) => base.includes(x))) { console.log(`✖ FAIL break not found: ${a}`); code = 1; continue; }
    let broken = base.replace(a, b); for (const [x, y] of more || []) broken = broken.replace(x, y);
    writeFileSync(join(dir, "p.html"), broken);
    const out2 = desk(["--url", "file://" + join(dir, "p.html")]), fails = out2.split("\n").filter((l) => l.startsWith("✖ FAIL ")).map((l) => l.slice(7));
    if (process.env.BREAK_DEBUG) writeFileSync(process.env.BREAK_DEBUG, out2);
    const ok = fails.some((f) => f.startsWith(name));
    if (!ok) console.log("  failed instead: " + (fails.slice(0, 6).join(" | ") || "nothing"));
    console.log(`${ok ? "✔ PASS" : "✖ FAIL"} break "${a.slice(0, 50)}" makes "${name}" fail`); code ||= ok ? 0 : 1;
  }
  rmSync(dir, { recursive: true, force: true }); process.exit(code);
}
const out = desk([]);
const lines = out.split("\n").filter((l) => /PASS|FAIL|✖/.test(l));
console.log(lines.join("\n"));
const fails = lines.filter((l) => l.includes("✖")).length, passes = lines.filter((l) => l.includes("✔ PASS")).length;
console.log(`${fails ? "✖" : "✔"} ${passes} PASS, ${fails} FAIL`);
process.exit(fails ? 1 : 0);
