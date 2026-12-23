// embed_clicks.mjs: click tests for the minimized feedback loop (templates/embed/feedback-embed.html), in real headless Chrome.
// It builds a plain sample page, puts the block in with scripts/embed_feedback.py, and drives it with templates/qa/desk.mjs (--url file://...).
//   node scripts/embed_clicks.mjs           Done means 0 FAIL. SHOTS=<folder> also saves eight screenshots there (833x573 and 390x800).
//   node scripts/embed_clicks.mjs --break   One run per break: damage the block in one place; the named check must then fail.
// Limit: the fake desktop layer (templates/qa/fake.js) and a fake comments capability stand in for the real ones. No real worker starts.
import { execFileSync } from "node:child_process";
import { mkdtempSync, writeFileSync, readFileSync, mkdirSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, dirname } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url)), kit = join(here, ".."), BREAK = process.argv.includes("--break");
const t = mkdtempSync(join(tmpdir(), "embed-clicks-")), fake = readFileSync(join(kit, "templates", "qa", "fake.js"), "utf8").replace(/<\//g, "<\\/");

// The sample page. Its own rules are plain on purpose: p is content-box with padding, and button has a style, so a leak from the block shows up.
const PAGE = (extra = "", head = "") => `<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>Quarterly report</title>${head}
<style>
body{font:16px/1.5 Georgia,serif;margin:0;padding:24px;color:#222;background:#fafaf7}
h1{font-size:28px;margin:0 0 8px}
p{padding:8px;width:300px}
button{background:#2b5d8a;color:#fff;border:0;padding:6px 10px;cursor:pointer}
table{border-collapse:collapse}td,th{border:1px solid #bbb;padding:4px 8px;text-align:left}
</style>${extra}</head><body>
<h1 id="title">Quarterly report</h1>
<p id="lead">Revenue grew in every region this quarter, led by the west.</p>
<p id="second">Costs stayed flat. The team plans two hires in the spring.</p>
<table id="tbl"><tr><th>Region</th><th>Revenue</th></tr><tr><td>West</td><td>412</td></tr><tr><td>East</td><td>308</td></tr><tr><td>South</td><td>221</td></tr></table>
<p><button id="hostBtn" type="button">Host button</button> <a id="lnk" href="#x">A link</a></p>
</body></html>`;
const FULL = '<script type="application/json" id="claude-artifacts-manifest">{"permissions": ["full-access"]}</script>';
const COMMENTS = `<script>window.claude = { use: async (n) => { if (n === "comments") return { openComposer: async (o) => { window.__comp = { tag: o.element && o.element.id, keys: Object.keys(o).join() }; return { opened: !window.__compNo }; } }; throw new Error("no " + n); } };</script>`;
// The full comments grant: a fake with every verb. window.__cc.mode is what canSendToClaude answers, __cc.err is a code that sendToClaude and create reject with, __cc.calls logs each call.
const FULLC = `<script>window.__cc = { mode: "available", err: "", calls: [], order: [] }; window.claude = { use: async (n) => { if (n !== "comments") throw new Error("no " + n); const rej = () => { if (__cc.err) throw { code: __cc.err, message: "fake " + __cc.err }; };
  return { openComposer: async (o) => { window.__comp = { tag: o.element && o.element.id, keys: Object.keys(o).join() }; return { opened: true }; }, anchorFor: async (el) => (__cc.order.push("anchor"), { path: "#" + el.id, x: 1, y: 2 }), canSendToClaude: async () => (__cc.order.push("can"), __cc.mode),
    sendToClaude: async (a) => { __cc.calls.push(["send", a]); rej(); return { threadId: "T1", commentId: "c" + __cc.calls.length }; }, create: async (a) => { __cc.calls.push(["create", a]); rej(); return { threadId: "T2", commentId: "c" + __cc.calls.length }; } }; } };</script>`;
const FULLS = FULLC.replace(/openComposer: async \(o\) => \{.*?\}; \}, /, ""); // the full grant without openComposer: the sendToClaude fallback
if (FULLS === FULLC) throw new Error("FULLS did not drop openComposer");
// The quick path: openComposer plus sample and artifact. __q.ans is Haiku's answer, __q.perr a code publish rejects with; __q.calls and __q.pub log the calls.
const QUICK = `<script>window.__q = { ans: { edits: [{ find: "Costs stayed flat.", replace: "Costs fell." }], summary: "costs line" }, perr: "", calls: [], pub: [] };
  window.__srcFake = async () => "<!DOCTYPE html>\\n" + document.documentElement.outerHTML.replace(/<script>window\\.__q[\\s\\S]*?<\\/script>/, "");
  window.claude = { use: async (n) => {
    if (n === "comments") return { openComposer: async (o) => { window.__comp = { tag: o.element && o.element.id }; return { opened: true }; } };
    if (n === "sample") return { json: async (input, opts) => { __q.calls.push({ input, opts }); return __q.ans; } };
    if (n === "artifact") return { publish: async (h) => { __q.pub.push(h); if (__q.perr) throw { code: __q.perr, message: "fake" }; return { version: "v2" }; } };
    throw new Error("no " + n); } };</script>`;
const withEmbed = (html, brk) => {
  const f = join(t, "build.html"); writeFileSync(f, html);
  execFileSync("python3", [join(here, "embed_feedback.py"), f], { stdio: "ignore" });
  let s = readFileSync(f, "utf8");
  if (brk) for (const [a, b] of [[brk[0], brk[1]]]) { if (s.split(a).length !== 2) throw new Error("break text not found exactly once: " + a); s = s.replace(a, b); }
  return s;
};
let n = 0;
const write = (html) => { const f = join(t, `p${n++}.html`); writeFileSync(f, html); return f; };
const check = (name, js) => `eval=(() => { try { return (${js}) ? "✔ PASS ${name}" : "✖ FAIL ${name}"; } catch (e) { return "✖ FAIL ${name} (" + e.message + ")"; } })()`;
function desk(file, steps, size = "833x573") {
  let txt = "";
  try { txt = execFileSync("node", [join(kit, "templates", "qa", "desk.mjs"), "--size", size, "--hash", "qa", "--url", "file://" + file, ...steps], { encoding: "utf8" }); }
  catch (e) { txt = String(e.stdout || "") + `\n✖ desk.mjs stopped (exit ${e.status})`; }
  return txt.split("\n").filter((l) => /^(✔ PASS|✖ |SNAP )/.test(l));
}

// Names of the checks, shared by the checks and their breaks.
const N = {
  collapsed: "starts collapsed: only one small button is visible, in the corner, and the bar is hidden",
  host1: "the host page's own styles and layout are the same with the block in (collapsed)",
  expand: "one click on the small button shows the bar: Point, Requests, Settings, Collapse",
  collapse: "the Collapse button hides the bar and shows the small button again",
  remember: "the expanded state is remembered after a reload, and so is collapsed",
  host2: "the host page's own styles and layout are the same with the bar open and Point on",
  pointOn: "Point and comment turns on with a shape and a word: ✔ Pointing",
  box: "a click on a paragraph opens the comment box inside the window, with a plain name and no code",
  noSend: "with no way to send, Send shows ✖ Cannot send here and a Copy button, and the words stay in the box",
  esc: "Escape ends point mode",
  queued: "on the desktop route a note waits: the chip shows ◐ 1 and a pin marks the part",
  auto: "the note goes by itself after the wait: ONE worker starts in the kit folder of the page with the note id in its brief",
  file: "the notes file .kit/notes.json holds the note with a part box inside its viewport",
  notDone: "a DONE row with another id does not mark the note done",
  done: "a DONE row with the note's id shows ✔ DONE in Requests",
  fail: "a failed start shows ✖ Not sent with the reason, and the note stays",
  comp: "on the composer-only grant a Point click opens Claude's own comment box on that part, with the element only, and no box of ours",
  compNo: "when Claude's comment box does not open, our box shows; its Send tries again, shows ✖ Comment box and Copy, and the words stay",
  fullComp: "on the full comments grant a Point click also opens Claude's own comment box: no sendToClaude and no create call",
  shift: "Shift-click on two parts, then a click, makes a group of 3 with one comment box",
  dragOut: "a drag frame over two parts picks both, with eight handles on each, and opens the box",
  dark: "Settings > Dark turns the kit dark, and it stays dark after a reload",
  agent: "choosing an agent changes the mark and the agent color, which shows only on the mark",
  menu: "each agent mark in the menu shows its own color, not the chosen agent's",
  front: "the comment box sits above the outlines of the picked part",
  boxSend: "on the full comments route Send in the box makes ONE sendToClaude call at once, with no chip click, and anchorFor is called before canSendToClaude",
  ready: "on the full comments route a note left waiting (after a failed send and a reload) shows ◐ Ready: click Send and NO call: the timer never sends",
  batch: "Send in the box for a second note makes ONE sendToClaude call with the waiting note too, both numbered with its part, anchored on the first part, and the chip shows ✔ Sent to Claude",
  reply: "a later note in the same visit goes as sendToClaude with the same threadId and no anchor",
  writers: "writers_only: the notes go with create() and the status says Posted as a comment; only editors can send to Claude",
  noSess: "no_session: no call, the status says ◐ No Claude session is open to receive it, and Post as comment and Copy are offered",
  claudeDown: "claude_unavailable: the notes stay waiting, the status says ✖ Not sent with the reason, and the chip says ✖ Not sent",
  consent: "consent_required: exactly one call, the notes stay, ✖ Not sent says the page was not allowed to comment",
  go: "Cancel closes the comment box and drops the pins",
  quickOk: "quick path: the Point click opens the kit's box (not the comment box), and Send makes ONE Haiku call and ONE publish of the source with the change and both kit markers",
  quickPass: "quick path: a pass answer publishes nothing, the button turns to Send to Claude, and its click opens Claude's comment box on the part",
  quickBad: "quick path: an edit that adds a script or a link publishes nothing and offers Send to Claude",
  quickConflict: "quick path: a publish conflict says the page changed and does not open the comment box",
  hostSvg: "a host page rule for every svg (min-width 900px) does not stretch the kit's icons: each bar button is on top at its own place, and a real click on Point starts pointing with the bar open",
  thrShow: "desktop route: a thread file with an agent message shows the reply window with that text and the note",
  thrReply: "Reply writes a person message to the thread file and keeps the agent message",
  thrGot: "Got it hides the reply window",
  clrTop: "with an unread reply, Requests is not covered: Clear finished is on top at its own place, and the reply window comes back when Requests closes",
  clrEnds: "a FAILED row and a DROPPED row show in Requests with a shape and a word, and a FAILED one can still become DONE",
  clrGone: "a real click on Clear finished takes DONE, FAILED and DROPPED off the list, keeps the one that is still with the worker, and says ✔ Cleared 3 in the panel",
  clrNone: "Clear finished with nothing finished says so in the panel, with the count that is still with the worker",
  thrOff: "with window.__afl_threads === false no reply window shows and no thread is read",
  thrXss: "thread text with an img tag shows as text and makes no element",
  dragEmpty: "a drag frame over empty space says ✖ Nothing picked and opens no box; a frame over parts does not say it",
  subPage: "quick path: on a page that is not the artifact's index.html there is no Haiku call and no publish; the Point click opens Claude's comment box",
};
const SNAP = `(() => { const P = ["display","position","fontFamily","fontSize","fontWeight","lineHeight","color","backgroundColor","marginTop","marginLeft","paddingTop","paddingLeft","borderTopWidth","boxSizing","width","height","cursor","outlineStyle"], o = {}; for (const s of ["body","#title","#lead","#second","#tbl","#tbl td","#hostBtn","#lnk"]) { const e = document.querySelector(s), c = getComputedStyle(e), r = e.getBoundingClientRect(); o[s] = P.map((k) => c[k]).concat([r.x, r.y, r.width, r.height]).join("|"); } o.doc = [document.documentElement.scrollWidth, document.documentElement.scrollHeight].join("x"); return "SNAP " + JSON.stringify(o); })()`;
const vis = (sel) => `[...document.querySelectorAll(${JSON.stringify(sel)})].filter((x) => x.getClientRects().length)`;
const same = (a, b, name) => { try { const x = JSON.parse(a.slice(5)), y = JSON.parse(b.slice(5)), bad = Object.keys(x).filter((k) => x[k] !== y[k]); return bad.length ? `✖ FAIL ${name} (${bad.join(", ")})` : `✔ PASS ${name}`; } catch { return `✖ FAIL ${name} (no snapshot)`; } };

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
const RUNS = [
  // 0: collapsed, expand, collapse, remember, and the host page unchanged
  (brk) => {
    const bare = desk(write(PAGE()), [`eval=${SNAP}`]).find((l) => l.startsWith("SNAP "));
    const out = desk(write(withEmbed(PAGE(), brk)), [`eval=${SNAP}`,
      check(N.collapsed, `(() => { const f = document.getElementById("aflFab"), r = f.getBoundingClientRect(), v = ${vis("#aflKit button")}; return document.getElementById("aflKit").dataset.open === "0" && v.length === 1 && v[0] === f && r.width <= 34 && r.height <= 34 && r.right > innerWidth - 30 && r.bottom > innerHeight - 30 && !document.getElementById("aflBar").getClientRects().length && f.getAttribute("aria-expanded") === "false"; })()`),
      "click=#aflFab",
      check(N.expand, `(() => { const v = ${vis("#aflKit button")}.map((x) => x.id); return document.getElementById("aflKit").dataset.open === "1" && v.join() === "aflPoint,aflReq,aflSet,aflMin" && !document.getElementById("aflFab").getClientRects().length; })()`),
      "click=#aflPoint", "wait=200", `eval=${SNAP}`,
      "key=Escape", "click=#aflMin",
      check(N.collapse, `document.getElementById("aflKit").dataset.open === "0" && !document.getElementById("aflBar").getClientRects().length && document.getElementById("aflFab").getClientRects().length > 0`),
      "click=#aflFab", "reload", `eval=(sessionStorage.o1 = document.getElementById("aflKit").dataset.open + "|" + document.getElementById("aflBar").getClientRects().length, "ok")`,
      "click=#aflMin", "reload",
      check(N.remember, `sessionStorage.o1 === "1|1" && document.getElementById("aflKit").dataset.open === "0" && !document.getElementById("aflBar").getClientRects().length`),
    ]);
    const snaps = out.filter((l) => l.startsWith("SNAP "));
    return [...out.filter((l) => !l.startsWith("SNAP ")), snaps[0] ? same(bare || "", snaps[0], N.host1) : `✖ FAIL ${N.host1} (no snapshot)`, snaps[1] ? same(bare || "", snaps[1], N.host2) : `✖ FAIL ${N.host2} (no snapshot)`];
  },
  // 1: point and comment with no way to send
  (brk) => desk(write(withEmbed(PAGE(), brk)), ["click=#aflFab", "click=#aflPoint",
    check(N.pointOn, `document.getElementById("aflPoint").getAttribute("aria-pressed") === "true" && document.getElementById("aflSay").textContent.startsWith("✔ Pointing")`),
    "click=#lead",
    check(N.box, `(() => { const b = document.getElementById("aflBox"), r = b.getBoundingClientRect(), w = document.getElementById("aflWhat").textContent; return !b.hidden && r.left >= 0 && r.top >= 0 && r.right <= innerWidth && r.bottom <= innerHeight && w.length > 0 && !/[<#>]/.test(w) && b.dataset.what.includes("#lead"); })()`),
    "type=#aflText::Make this sentence shorter", "click=#aflGo", "wait=300",
    check(N.noSend, `(() => { const e = document.getElementById("aflBoxErr"); return !document.getElementById("aflBox").hidden && e.textContent.startsWith("✖ Cannot send here") && !document.getElementById("aflCopy").hidden && document.getElementById("aflText").value === "Make this sentence shorter"; })()`),
    check(N.front, `(() => { const b = document.getElementById("aflBox"), s = document.querySelector("#aflKit .gsel"), z = (e) => parseInt(getComputedStyle(e).zIndex) || 0; return z(b) > z(s) && b.compareDocumentPosition(s) !== 0; })()`),
    "click=#aflCancel",
    check(N.go, `document.getElementById("aflBox").hidden && !document.querySelector("#aflKit .gsel")`),
    "click=#aflPoint", "click=#aflPoint", "key=Escape",
    check(N.esc, `document.getElementById("aflPoint").getAttribute("aria-pressed") === "false"`),
  ]),
  // 2: the desktop route
  (brk) => {
    const D = "/Users/example/telic/quarterly-report";
    return desk(write(withEmbed(PAGE(FULL, `<script>window.__afl_pre = 1;</script>`).replace("<head>", "<head><script>" + fake + "</script>"), brk)), [
      `eval=(window.__ledger = "# L\\n\\n## Rows\\n| # | Request | Status | Where |\\n|---|---|---|---|\\n", "ok")`,
      `eval=(__afl.sendWait = 1500, "ok")`,
      "click=#aflFab", "click=#aflPoint", "click=#lead", "type=#aflText::Shorten this sentence", "click=#aflGo", "wait=300",
      check(N.queued, `__afl.route() === "desktop" && __afl.queue().length === 1 && /◐ 1/.test(document.getElementById("aflChip").textContent) && !document.getElementById("aflChip").hidden && [...document.querySelectorAll("#aflKit .pin")].some((p) => p.textContent === "1")`),
      "wait=3500",
      check(N.auto, `__bg.length === 1 && __bg[0].includes("Note " + __afl.sent()[0].uid + ":") && __cwds[0] === "${D}" && __afl.sent().length === 1 && __afl.queue().length === 0 && __bg[0].includes("Shorten this sentence")`),
      check(N.file, `(() => { const j = JSON.parse(__mem["${D}/.kit/notes.json"]), n = j.notes[0], b = n.parts[0].box; return j.notes.length === 1 && n.status === "sent" && n.text === "Shorten this sentence" && b.w > 0 && b.x + b.w <= b.viewport.w && b.y + b.h <= b.viewport.h; })()`),
      `eval=(window.__mem["${D}/changes.md"] = window.__ledger + "| other-id | x | DONE abc | |\\n", "ok")`, "wait=2600", "click=#aflReq",
      check(N.notDone, `!document.getElementById("aflList").textContent.includes("✔ DONE") && document.getElementById("aflList").textContent.includes("◐ sent")`),
      `eval=(window.__mem["${D}/changes.md"] += "| " + __afl.sent()[0].uid + " | x | DONE abc | |\\n", "ok")`, "wait=2600",
      check(N.done, `document.getElementById("aflList").textContent.includes("✔ DONE")`),
      "click=#aflReq", "click=#aflPoint", "click=#second", "type=#aflText::Second note", "click=#aflGo", "wait=300",
      `eval=(window.__bgFail = true, window.__agents = [], __afl.sendNow(), "ok")`, "wait=900",
      check(N.fail, `(() => { const e = document.getElementById("aflErr"); return !e.hidden && e.textContent.startsWith("✖ Not sent: Workspace not trusted") && __afl.queue().length === 1; })()`),
    ]);
  },
  // 3: the comments route
  (brk) => [...desk(write(withEmbed(PAGE(COMMENTS), brk)), ["click=#aflFab", "click=#aflPoint", "click=#second", "wait=400",
    check(N.comp, `__afl.route() === "composer" && __comp && __comp.tag === "second" && __comp.keys === "element" && document.getElementById("aflBox").hidden && !window.__bg && document.getElementById("aflSay").textContent.includes("comment box opened")`),
    `eval=(window.__compNo = true, "ok")`, "click=#aflPoint", "click=#lead", "wait=400", "type=#aflText::Please add a chart", "click=#aflGo", "wait=400",
    check(N.compNo, `(() => { const e = document.getElementById("aflBoxErr"); return __comp.tag === "lead" && !e.hidden && e.textContent.startsWith("✖ Comment box") && !document.getElementById("aflCopy").hidden && document.getElementById("aflText").value === "Please add a chart"; })()`),
  ]), ...desk(write(withEmbed(PAGE(FULLC), brk)), ["click=#aflFab", "click=#aflPoint", "click=#lead", "wait=400",
    check(N.fullComp, `__afl.route() === "composer" && __comp && __comp.tag === "lead" && __cc.calls.length === 0 && document.getElementById("aflBox").hidden`),
  ])],
  // 4: group select and drag select
  (brk) => desk(write(withEmbed(PAGE(), brk)), ["click=#aflFab", "click=#aflPoint", "shiftclick=#title", "shiftclick=#lead", "click=#second",
    check(N.shift, `(() => { const p = document.querySelector("#aflKit .gpill"); return p && p.textContent === "Group of 3" && document.getElementById("aflWhat").textContent === "3 parts" && !document.getElementById("aflBox").hidden && document.querySelectorAll("#aflKit .gsel").length === 3; })()`),
    "click=#aflCancel", "drag=#lead::#second",
    check(N.dragOut, `(() => { const s = [...document.querySelectorAll("#aflKit .gsel")]; return s.length === 2 && s.every((b) => b.querySelectorAll("i").length === 8) && document.querySelector("#aflKit .gpill").textContent === "2 selected" && !document.getElementById("aflBox").hidden; })()`),
    check(N.dragEmpty + " (parts)", `!document.getElementById("aflSay").textContent.includes("Nothing picked")`),
    "click=#aflCancel", "drag=560,300,620,360",
    check(N.dragEmpty, `document.getElementById("aflSay").textContent.startsWith("✖ Nothing picked") && !document.getElementById("aflSay").hidden && document.getElementById("aflBox").hidden`),
  ]),
  // 5: settings
  (brk) => desk(write(withEmbed(PAGE(), brk)), ["click=#aflFab", "click=#aflSet", "clicktext=Dark", "wait=200",
    `eval=(sessionStorage.bgDark = getComputedStyle(document.getElementById("aflBar")).backgroundColor, "ok")`, "reload", "wait=300",
    check(N.dark, `document.getElementById("aflKit").dataset.theme === "dark" && sessionStorage.bgDark === "rgb(28, 34, 42)" && getComputedStyle(document.getElementById("aflBar")).backgroundColor === "rgb(28, 34, 42)"`),
    "click=#aflSet", "click=[data-ag=gemini]",
    check(N.agent, `(() => { const k = document.getElementById("aflKit"), c = (e) => getComputedStyle(e).getPropertyValue("--ag").trim(); return k.dataset.agent === "gemini" && c(k) === "#4285F4" && document.querySelector("#aflPoint .mk path.f").getAttribute("d").startsWith("M11.04") && getComputedStyle(document.getElementById("aflReq")).color !== "rgb(66, 133, 244)"; })()`),
    check(N.menu, `(() => { const c = (a) => getComputedStyle(document.querySelector("#aflKit .seg [data-ag=" + a + "]")).getPropertyValue("--ag").trim(); return c("claude") === "#D97757" && c("codex") === "#E8ECF0" && c("gemini") === "#4285F4" && c("other") === "#E8ECF0"; })()`),
  ]),
  // 6-10: the full comments route (sendToClaude). The box's Send is the gesture and sends at once; the chip is only for notes left waiting.
  (brk) => desk(write(withEmbed(PAGE(FULLS), brk)), ["click=#aflFab", "click=#aflPoint", "click=#lead", "type=#aflText::Shorten this", "click=#aflGo", "wait=500",
    check(N.boxSend, `(() => { const c = __cc.calls; return c.length === 1 && c[0][0] === "send" && c[0][1].anchor.path === "#lead" && c[0][1].text.includes("Shorten this") && __cc.order[0] === "anchor" && __afl.queue().length === 0 && document.getElementById("aflChip").textContent.includes("Sent to Claude"); })()`),
  ]),
  (brk) => {
    const calls = "__cc.calls", chip = `document.getElementById("aflChip").textContent`;
    const note = (id, w) => ["click=#aflPoint", "click=#" + id, "type=#aflText::" + w, "click=#aflGo", "wait=500"];
    return desk(write(withEmbed(PAGE(FULLS, "<script>window.__afl_wait = 600;</script>"), brk)), [`eval=(__cc.err = "claude_unavailable", "ok")`, "click=#aflFab", ...note("lead", "Shorten this"),
      "reload", "wait=1400",
      check(N.ready, `__afl.route() === "comments" && ${calls}.length === 0 && ${chip}.includes("Ready: click Send") && __afl.queue().length === 1`),
      ...note("second", "Add a chart"),
      check(N.batch, `(() => { const c = ${calls}, t = c[0] && c[0][1].text; return c.length === 1 && c[0][0] === "send" && c[0][1].anchor.path === "#lead" && t.includes("\\n1. ") && t.includes(": Shorten this") && t.includes("\\n2. ") && t.includes(": Add a chart") && t.indexOf("Shorten") < t.indexOf("Add a chart") && ${chip}.includes("Sent to Claude") && ["rgb(0, 114, 178)", "rgb(86, 180, 233)"].includes(getComputedStyle(document.querySelector("#aflChip b")).color) && __afl.queue().length === 0; })()`),
      ...note("title", "Bigger title"),
      check(N.reply, `(() => { const c = ${calls}; return c.length === 2 && c[1][0] === "send" && c[1][1].threadId === "T1" && !c[1][1].anchor && c[1][1].text.includes("Bigger title"); })()`),
    ]);
  },
  ...[
    ["writers_only", "", N.writers],
    ["no_session", "", N.noSess],
    ["available", "claude_unavailable", N.claudeDown],
    ["available", "consent_required", N.consent],
  ].map(([mode, err]) => (brk) => {
    const calls = "__cc.calls", chip = `document.getElementById("aflChip").textContent`, list = `document.getElementById("aflList").textContent`;
    const pre = [`eval=(__cc.mode = "${mode}", __cc.err = "${err}", "ok")`, "click=#aflFab", "click=#aflPoint", "click=#lead", "type=#aflText::Shorten this", "click=#aflGo", "wait=700"];
    const run = (c) => desk(write(withEmbed(PAGE(FULLS), brk)), [...pre, c]);
    if (mode === "writers_only") return run(check(N.writers, `${calls}.length === 1 && ${calls}[0][0] === "create" && ${calls}[0][1].text.includes("Shorten this") && document.getElementById("aflSay").textContent === "◐ Posted as a comment; only editors can send to Claude" && __afl.queue().length === 0`));
    if (mode === "no_session") return run(check(N.noSess, `${calls}.length === 0 && document.getElementById("aflErr").textContent.startsWith("◐ No Claude session is open to receive it") && !document.getElementById("aflPost").hidden && !document.getElementById("aflCopyAll").hidden && __afl.queue().length === 1`));
    if (err === "claude_unavailable") return run(check(N.claudeDown, `${calls}.length === 1 && __afl.queue().length === 1 && document.getElementById("aflErr").textContent.startsWith("✖ Not sent: Claude could not be reached") && ${chip}.includes("Not sent") && !${list}.includes("✔ Sent")`));
    return run(check(N.consent, `${calls}.length === 1 && __afl.queue().length === 1 && document.getElementById("aflErr").textContent.startsWith("✖ Not sent: you have not allowed")`));
  }),
  // 12: the quick path
  (brk) => {
    const go = ["click=#aflFab", "click=#aflPoint", "click=#second", "wait=300", "type=#aflText::Say costs fell", "click=#aflGo", "wait=600"];
    const say = `document.getElementById("aflBoxErr").textContent`;
    return [
      ...desk(write(withEmbed(PAGE(QUICK), brk)), [...go,
        check(N.quickOk, `(() => { const h = __q.pub[0] || "", c = __q.calls[0]; return !window.__comp && __q.calls.length === 1 && c.opts.model === "claude-haiku-5-5" && c.opts.modelTier === "quick" && c.input.includes("Say costs fell") && !c.input.includes("aflKit") && __q.pub.length === 1 && h.includes('<p id="second">Costs fell. The team plans') && (h.match(/telic:embed v/g) || []).length === 2 && h.includes('id="aflKit"'); })()`)]),
      ...desk(write(withEmbed(PAGE(QUICK), brk)), [`eval=(__q.ans = { pass: "needs a new chart" }, "ok")`, ...go,
        `eval=(window.__s1 = ${say}, window.__b1 = document.getElementById("aflGo").textContent, "ok")`, "click=#aflGo", "wait=400",
        check(N.quickPass, `__q.pub.length === 0 && __s1.startsWith("◐ Not a quick change (needs a new chart)") && __b1 === "Send to Claude" && window.__comp && __comp.tag === "second"`)]),
      ...desk(write(withEmbed(PAGE(QUICK), brk)), [`eval=(__q.ans = { edits: [{ find: "Costs stayed flat.", replace: "Costs fell.<script>alert(1)<\\/script>" }] }, "ok")`, ...go,
        check(N.quickBad, `__q.pub.length === 0 && ${say}.startsWith("◐ Not a quick change") && document.getElementById("aflGo").textContent === "Send to Claude"`)]),
      ...desk(write(withEmbed(PAGE(QUICK), brk)), [`eval=(__q.perr = "conflict", "ok")`, ...go,
        check(N.quickConflict, `__q.pub.length === 1 && ${say}.startsWith("✖ The page changed meanwhile") && !window.__comp`)]),
    ];
  },
  // 13: a host page that styles every svg (a page of wide drawings does this)
  (brk) => desk(write(withEmbed(PAGE("<style>svg{display:block;min-width:900px;width:100%;height:auto}</style>"), brk)), ["click=#aflFab", "click=#aflPoint",
    check(N.hostSvg, `["aflPoint", "aflReq", "aflSet", "aflMin"].every((id) => { const r = document.getElementById(id).getBoundingClientRect(), t = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2); return t && t.closest("button") && t.closest("button").id === id; }) && document.getElementById("aflKit").dataset.open === "1" && document.getElementById("aflPoint").getAttribute("aria-pressed") === "true" && document.getElementById("aflSay").textContent.startsWith("✔ Pointing")`),
  ]),
  // 14: the quick path on a sub-page of a multi-file artifact
  (brk) => desk(write(withEmbed(PAGE(QUICK + `<script>window.__pathFake = "/_f/v1/proof/map.html";</script>`), brk)), ["click=#aflFab", "click=#aflPoint", "click=#second", "wait=400",
    check(N.subPage, `__afl.route() === "composer" && window.__comp && __comp.tag === "second" && document.getElementById("aflBox").hidden && __q.calls.length === 0 && __q.pub.length === 0`),
  ]),
  // 15: the reply window (desktop route): thread files, Reply, Got it, the opt-out, and untrusted text
  (brk) => {
    const D = "/Users/example/telic/quarterly-report", T = (u) => `${D}/.kit/threads/${u}.json`, rep = `document.getElementById("aflRep")`;
    const note = ["eval=(__afl.sendWait = 90000, \"ok\")", "click=#aflFab", "click=#aflPoint", "click=#lead", "type=#aflText::Shorten this sentence", "click=#aflGo", "wait=300"];
    const put = `eval=((u => { __mem["${D}/.kit/threads/" + u + ".json"] = JSON.stringify({ note: u, messages: [{ id: "a1", from: "agent", text: "I made it shorter.", at: "2026-12-17T10:00:00Z" }, { id: "a2", from: "agent", text: "<img src=x onerror=window.__xss=1>", at: "2026-12-17T10:01:00Z" }] }); })(__afl.queue()[0].uid), "ok")`;
    return [
      ...desk(write(withEmbed(PAGE(FULL, `<script>window.__afl_pre = 1;</script>`).replace("<head>", "<head><script>" + fake + "</script>"), brk)), [...note, put, "wait=6800",
        check(N.thrShow, `(() => { const r = ${rep}; return !r.hidden && r.getClientRects().length > 0 && r.textContent.includes("I made it shorter.") && r.textContent.includes("Shorten this sentence") && r.textContent.includes("Claude") && Object.keys(__afl.threads()).length === 1; })()`),
        check(N.thrXss, `(() => { const r = ${rep}; return r.textContent.includes("<img src=x") && !r.querySelector("img") && !document.querySelector("#aflKit img") && !window.__xss; })()`),
        "type=#aflRepIn::Thanks, one more thing", "click=#aflRepGo", "wait=500",
        check(N.thrReply, `(() => { const u = __afl.queue()[0].uid, j = JSON.parse(__mem["${D}/.kit/threads/" + u + ".json"]), l = j.messages[j.messages.length - 1]; return j.note === u && j.messages.length === 3 && j.messages[0].id === "a1" && j.messages[0].from === "agent" && l.from === "person" && /^p[0-9a-f]{8}$/.test(l.id) && l.text === "Thanks, one more thing" && !isNaN(Date.parse(l.at)) && !("${D}/.kit/threads/" + u + ".json.page.tmp" in __mem); })()`),
        "click=#aflRepOk", "wait=300",
        check(N.thrGot, `${rep}.hidden && !${rep}.getClientRects().length`),
      ]),
      ...desk(write(withEmbed(PAGE(FULL, `<script>window.__afl_threads = false;</script>`).replace("<head>", "<head><script>" + fake + "</script>"), brk)), [...note, put, "wait=6800",
        check(N.thrOff, `${rep}.hidden && !${rep}.getClientRects().length && Object.keys(__afl.threads()).length === 0`),
      ]),
    ];
  },
  // 16: clear the list while a reply waits (desktop route)
  (brk) => {
    const D = "/Users/example/telic/quarterly-report", rep = `document.getElementById("aflRep")`, list = `document.getElementById("aflList").textContent`, res = `document.getElementById("aflRes")`;
    const onTop = `(() => { const c = document.getElementById("aflClr").getBoundingClientRect(), t = document.elementFromPoint(c.left + c.width / 2, c.top + c.height / 2); return !!t && t.id === "aflClr"; })()`;
    const row = (i, st) => `"| " + __afl.sent()[${i}].uid + " | x | ${st} | |\\n"`, ledger = (...rows) => `eval=(window.__mem["${D}/changes.md"] = "| # | Request | Status | Where |\\n|---|---|---|---|\\n" + ${rows.join(" + ")}, "ok")`;
    return desk(write(withEmbed(PAGE(FULL, `<script>window.__afl_pre = 1;</script>`).replace("<head>", "<head><script>" + fake + "</script>"), brk)), [
      `eval=(__afl.sendWait = 90000, "ok")`, "click=#aflFab",
      ...["#lead", "#second", "#title", "#lnk"].flatMap((p, i) => ["click=#aflPoint", "click=" + p, "type=#aflText::Note " + (i + 1), "click=#aflGo", "wait=200"]),
      `eval=(__afl.sendNow(), "ok")`, "wait=900",
      `eval=((u => { __mem["${D}/.kit/threads/" + u + ".json"] = JSON.stringify({ note: u, messages: [{ id: "a1", from: "agent", text: "Built. ".repeat(30), at: "2026-12-17T10:00:00Z" }] }); })(__afl.sent()[3].uid), "ok")`,
      ledger(row(0, "DONE abc"), row(1, "FAILED"), row(2, "DROPPED"), row(3, "WORKING")), "wait=6800", "click=#aflReq", "wait=150",
      check(N.clrEnds, `${list}.includes("✔ DONE") && ${list}.includes("✖ FAILED") && ${list}.includes("○ DROPPED") && ${list}.includes("◐ sent")`),
      check(N.clrTop, `${onTop} && !${rep}.hidden && !${rep}.getClientRects().length`),
      "click=#aflClr", "wait=150",
      check(N.clrGone, `__afl.sent().length === 1 && __afl.sent()[0].text === "Note 4" && !${res}.hidden && ${res}.textContent.startsWith("✔ Cleared 3 finished requests")`),
      "click=#aflClr", "wait=150",
      check(N.clrNone, `__afl.sent().length === 1 && ${res}.textContent.startsWith("◐ Nothing finished to clear. 1 still with Claude")`),
      "click=#aflReq", "wait=150",
      check(N.clrTop, `document.getElementById("aflReqPop").hidden && ${rep}.getClientRects().length > 0`),
      ledger(row(0, "FAILED")), "wait=2600", ledger(row(0, "DONE abc")), "wait=2600", "click=#aflReq", "wait=150",
      check(N.clrEnds, `${list}.includes("✔ DONE") && !${list}.includes("FAILED")`),
    ]);
  },
];

RUNS.push((brk) => [
  ...desk(write(withEmbed(PAGE(), brk)), ["key=Alt+c", "wait=200",
    check(KY.opens, `document.getElementById("aflKit").dataset.open === "1" && document.getElementById("aflPoint").getAttribute("aria-pressed") === "true"`),
    "key=Alt+c", "wait=150", ...keySteps(check, "aflPoint", "aflSet", "aflPk", "aflReset", `document.getElementById("aflKit").dataset.pointKey = "Ctrl+Alt+J"`)]),
]);
// 0.29: shared Settings: one set for every Telic page and app, in ~/.telic/settings.json (the fake desktop layer keeps it in memory).
const SF = "/Users/example/.telic/settings.json";
const SN = {
  write: "a Settings change goes to the shared file ~/.telic/settings.json",
  only: "the shared file holds only Settings, never notes or the queue",
  pull: "a change in the shared file (from another app) shows here when the window gets the focus",
  carry: "a Point key saved for one page before 0.30 joins the shared file at the next start",
};
// Before 0.30 the Point key was saved only for its own page. The shared file is empty, the old key is there.
const carrySteps = (check, pk) => [`eval=(localStorage.removeItem("fake.mem"), Object.keys(localStorage).filter((k) => k.startsWith("kit.")).forEach((k) => localStorage.removeItem(k)), localStorage.setItem("aflKit:" + location.pathname + ":" + (document.title || "").slice(0, 60) + ":" + "pointKey", JSON.stringify("Ctrl+Alt+N")), "ok")`,
  "reload", "wait=900",
  check(SN.carry, `JSON.parse(window.__mem[${JSON.stringify(SF)}] || "{}")["kit.pointKey"] === '"Ctrl+Alt+N"' && /^Ctrl\\+(Option|Alt)\\+N$/.test(document.getElementById("${pk}").textContent)`)];
// allowed: the kit.* keys this page may write to the shared file.
const sharedSteps = (check, gear, pk, allowed) => {
  const f = `JSON.parse(window.__mem[${JSON.stringify(SF)}] || "{}")`;
  return [`click=#${gear}`, `click=#${pk}`, "key=Control+Alt+k", "wait=700", "key=Escape", "wait=150",
    check(SN.write, `${f}["kit.pointKey"] === '"Ctrl+Alt+K"'`),
    check(SN.only, `[...Object.keys(${f}), ...Object.keys(localStorage).filter((k) => k.startsWith("kit."))].every((k) => ${JSON.stringify(allowed)}.includes(k))`), // browser storage too: a queue saved later, with no click, never reaches the file
    `eval=(window.__mem[${JSON.stringify(SF)}] = JSON.stringify({ ...${f}, "kit.pointKey": '"Ctrl+Alt+L"' }), dispatchEvent(new Event("focus")), "ok")`, "wait=400",
    check(SN.pull, `/^Ctrl\\+(Option|Alt)\\+L$/.test(document.getElementById("${pk}").textContent)`)];
};
RUNS.push((brk) => [
  ...desk(write(withEmbed(PAGE(FULL).replace("<head>", "<head><script>" + fake + "</script>"), brk)), ["wait=300", "click=#aflFab", "wait=150",
    ...sharedSteps(check, "aflSet", "aflPk", ["kit.pointKey", "kit.agent", "kit.look"]), ...carrySteps(check, "aflPk")]),
]);
// Each break damages one place in the block; the check on the right must then fail. [old, new, check name, runs to repeat]
const BREAKS = [
  // 0.29 breaks: shared Settings (the last run)
  ['for (const k of ks) d[k] = get(k);', 'for (const k of ks) void k;', SN.write, [RUNS.length - 1]],
  ['const SHK = { pointKey: "kit.pointKey" };', 'const SHK = new Proxy({}, { get: (o, k) => "kit." + String(k) });', SN.only, [RUNS.length - 1]],
  ['if (ch) cb();', 'if (ch) void 0;', SN.pull, [RUNS.length - 1]],
  ['  if (SH.get("kit.pointKey") == null && typeof old("pointKey") === "string") SH.set("kit.pointKey", JSON.stringify(old("pointKey")));', '', SN.carry, [RUNS.length - 1]],
  // 0.28 breaks: the Point key (the run before the last)
  ['ev.preventDefault(); if (ROOT.dataset.open !== "1") setOpen(true, true); setPointing(!pointing);', "ev.preventDefault(); setPointing(!pointing);", KY.opens, [RUNS.length - 2]],
  ["|| PK.of(ev) !== pointKey() ||", "|| !PK.of(ev) ||", KY.other, [RUNS.length - 2]],
  ['$("aflPk").onclick = () => { pkRec = !pkRec; pkPaint(); };', '$("aflPk").onclick = () => {};', KY.set, [RUNS.length - 2]],
  ['if (ROOT.dataset.open !== "1") setOpen(true, true); setPointing(!pointing);', 'if (ROOT.dataset.open !== "1") setOpen(true, true);', KY.on, [RUNS.length - 2]],
  ['save("pointKey", k); return pkPaint', 'return pkPaint', KY.use, [RUNS.length - 2]],
  ['save("pointKey", ""); pkRec = false;', 'pkRec = false;', KY.reset, [RUNS.length - 2]],
  ['|| PK.norm(ROOT.dataset.pointKey) ||', '||', KY.base, [RUNS.length - 2]],
  ['<div id="aflKit" data-open="0"', '<div id="aflKit" data-open="1"', N.collapsed, [0]],
  ['$("aflFab").onclick = () => setOpen(true);', '$("aflFab").onclick = () => {};', N.expand, [0]],
  ['$("aflMin").onclick = () => setOpen(false);', '$("aflMin").onclick = () => {};', N.collapse, [0]],
  ['ROOT.dataset.open = on ? "1" : "0"; save("open", on);', 'ROOT.dataset.open = on ? "1" : "0";', N.remember, [0]],
  ["#aflKit *{box-sizing:border-box}", "*{box-sizing:border-box}", N.host1, [0]],
  ["#aflKit button{all:unset;", "button{all:unset;", N.host2, [0]],
  ['if (on) say("✔ Pointing: click', 'if (on) say("Pointing: click', N.pointOn, [1]],
  ["drawBoxes(); openBox(ev.clientX, ev.clientY);\n}, true);", "drawBoxes();\n}, true);", N.box, [1]],
  ['$("aflBoxErr").textContent = "✖ Cannot send here. Copy the note and paste it to Claude."; $("aflCopy").hidden = false; return; }', '$("aflBoxErr").textContent = "Sent"; $("aflText").value = ""; return; }', N.noSend, [1]],
  ['if (ev.key === "Escape" && ROOT.dataset.open === "1") { if (!$("aflBox").hidden) { $("aflBox").hidden = true; clearGroup(); } else if (pointing) setPointing(false); else closePops(); }', "", N.esc, [1]],
  ['#aflKit .box{position:fixed;z-index:3;', '#aflKit .box{position:fixed;', N.front, [1]],
  ['$("aflCancel").onclick = () => { $("aflBox").hidden = true; clearGroup(); };', '$("aflCancel").onclick = () => { $("aflBox").hidden = true; };', N.go, [1]],
  ['return (route = "desktop");', 'return (route = "none");', N.queued, [2]],
  ["if (due && !sending && route === \"desktop\" && Date.now() >= due) sendAll();", "", N.auto, [2]],
  ["const r = await run(CLAUDE, [\"--bg\", \"-n\", WORKER(), brief(q)], DIR)", "const r = await run(CLAUDE, [\"--bg\", \"-n\", WORKER(), brief(q)], \"~/\")", N.auto + " (the folder)", [2]],
  ["const noteLine = (x) => `Note ${x.uid}:", "const noteLine = (x) => `Note ${x.at}:", N.auto + " (the id)", [2]],
  ["await D.fs.rename(f + \".page.tmp\", f);", "", N.file, [2]],
  ["ids.includes(x.uid) && !(x.pre || []).includes(x.uid)", "ids.length > 0 && !(x.pre || []).includes(x.uid)", N.notDone, [2]],
  ["ids.includes(x.uid) && !(x.pre || []).includes(x.uid)", "false", N.done, [2]],
  ['"✖ Not sent: " + String(e.message || e)', '"Sent"', N.fail, [2]],
  ["let p; try { p = C.openComposer({ element: es[0] });", "let p; try { p = C.openComposer({ element: es[0], text: \"x\" });", N.comp, [3]],
  ["if (!opened) { $(\"aflBoxErr\").hidden = false;", "if (false) { $(\"aflBoxErr\").hidden = false;", N.compNo, [3]],
  ['route = C && typeof C.openComposer === "function" ? "composer" : C && typeof C.sendToClaude === "function" && typeof C.canSendToClaude === "function" ? "comments" : "none";', 'route = C && typeof C.sendToClaude === "function" && typeof C.canSendToClaude === "function" ? "comments" : C && typeof C.openComposer === "function" ? "composer" : "none";', N.fullComp, [3]],
  ["if (ev.shiftKey) { if (i >= 0)", "if (false) { if (i >= 0)", N.shift, [4]],
  ["if (group.length && !ev.shiftKey) openBox(ev.clientX, ev.clientY);", "", N.dragOut, [4]],
  ["[[0, 0], [.5, 0], [1, 0], [1, .5], [1, 1], [.5, 1], [0, 1], [0, .5]]", "[[0, 0], [1, 0], [1, 1], [0, 1]]", N.dragOut + " (handles)", [4]],
  ['if (!found.length) say(', 'if (false) say(', N.dragEmpty, [4]],
  ['#aflKit .seg [data-ag="claude"]{--ag:#D97757}', '', N.menu, [5]],
  ['setLookTheme(b.dataset.th); paintLook();', "paintLook();", N.dark, [5]],
  ['agent = b.dataset.ag; setAgentKey(agent); paintLook();', "", N.agent, [5]],
  ['{ due = 0; ready = true; }', '{ due = 0; sendComments(false); }', N.ready, [7]],
  ["sendComments(false, ap); return; // this click", 'say("◐ Note waits."); return; // this click', N.boxSend, [6]],
  ["const ap = route === \"comments\" ? anchorNow(popTarget) : null;", "const ap = null;", N.boxSend + " (anchor)", [6]],
  ['#aflKit .chip[data-st="good"] b{color:var(--accent)}', '', N.batch, [7]],
  ["const bs = batches(q), first = bs[0];\n    for (const b of bs) {", "const bs = q.map((x) => ({ items: [x], text: x.text })), first = bs[0];\n    for (const b of bs) {", N.batch, [7]],
  ["if (threadId && send) r =", "if (false) r =", N.reply, [7]],
  ['const send = how === "available";', "const send = true;", N.writers, [8]],
  ['if (how === "no_session") {', "if (false) {", N.noSess, [9]],
  ['held = true; if (e && e.code === "not_found") threadId = "";', 'held = true; queue = []; if (e && e.code === "not_found") threadId = "";', N.claudeDown, [10]],
  ['held = true; if (e && e.code === "not_found") threadId = "";', 'if (!window.__r) { window.__r = 1; return sendComments(false); } held = true; if (e && e.code === "not_found") threadId = "";', N.consent, [11]],
  ['flash = { word: send ? "✔ Sent to Claude" : "✔ Posted as a comment", until: Date.now() + 8000 };', "", N.batch + " (chip)", [7]],
  ["if (FAST && !t.slow) return quick(text, t);", "", N.quickOk, [12]],
  ["t.slow = true; go.textContent = \"Send to Claude\";", "go.textContent = \"Send to Claude\";", N.quickPass, [12]],
  ["if (f.includes(KIT) || BAD.test(f) || BAD.test(r) || inScript(p, i))", "if (f.includes(KIT) || inScript(p, i))", N.quickBad, [12]],
  ['if (e && e.code === "conflict") {', "if (false) {", N.quickConflict, [12]],
  ["#aflKit svg{display:block;flex:none;min-width:0;min-height:0;max-width:none;max-height:none;pointer-events:none}", "#aflKit svg{display:block;flex:none}", N.hostSvg, [13]],
  ["if (ENTRY && s && typeof s.json", "if (s && typeof s.json", N.subPage, [14]],
  ["if (route !== \"desktop\" || window.__afl_threads === false || tBusy) return;", "if (route !== \"desktop\" || tBusy) return;", N.thrOff, [15]],
  ["$(\"aflRep\").hidden = !uid; if (!uid) return;", "$(\"aflRep\").hidden = true; if (!uid) return;", N.thrShow, [15]],
  ["li.append(el(\"b\", null, m.from === \"agent\" ? \"Claude\" : \"You\"), document.createTextNode(m.text));", "li.insertAdjacentHTML(\"beforeend\", m.text);", N.thrXss, [15]],
  ["...cur, { id, from: \"person\"", "{ id, from: \"person\"", N.thrReply, [15]],
  ["#aflKit:has(.pop:not([hidden])) .rep{display:none}", "", N.clrTop, [16]],
  ["/^(DONE|FAIL|DROPPED)/i.exec", "/^(DONE)/i.exec", N.clrEnds, [16]],
  ['(!x.done || (x.end || "DONE") !== ends[x.uid])', "!x.done", N.clrEnds, [16]],
  ["sent = sent.filter((x) => !(x.done || x.via)); persist();", "persist();", N.clrGone, [16]],
  ["const left = sent.length;", "const left = 0;", N.clrNone, [16]],
  ["for (const m of unread(uid)) read.add(uid + \"/\" + m.id); save(\"read\", [...read]);", "", N.thrGot, [15]],
];
const failsOf = (lines) => lines.filter((l) => l.startsWith("✖")).map((l) => l.replace(/^✖ (FAIL )?/, ""));
const SHOTS = process.env.SHOTS;
let code = 0;
try {
  if (BREAK) {
    for (const b of BREAKS.filter((x) => !process.env.BREAK_ONLY || new RegExp(process.env.BREAK_ONLY).test(x[2]))) { // BREAK_ONLY (a regex on the check name) runs a part of the breaks
      const want = b[2].replace(/ \((the folder|the id|handles|chip|anchor)\)$/, "");
      const lines = b[3].flatMap((i) => RUNS[i](b)); if (process.env.SHOW) console.log(lines.join("\n"));
      const fails = lines.filter((l) => l.startsWith("✖ FAIL ")).map((l) => l.slice(7));
      const ok = fails.some((f) => f.startsWith(want));
      console.log(`${ok ? "✔ PASS" : "✖ FAIL"} break "${b[0].slice(0, 46).replace(/\n/g, " ")}" makes "${want}" fail`);
      code ||= ok ? 0 : 1;
    }
  } else {
    const only = process.env.ONLY ? process.env.ONLY.split(",") : null;
    const lines = RUNS.flatMap((r, i) => (!only || only.includes(String(i)) ? r(null) : []));
    console.log(lines.join("\n"));
    const failed = failsOf(lines);
    console.log(`${failed.length ? "✖" : "✔"} ${lines.length - failed.length} PASS, ${failed.length} FAIL`);
    code = failed.length ? 1 : 0;
    if (SHOTS) {
      mkdirSync(SHOTS, { recursive: true });
      const f = write(withEmbed(PAGE()));
      for (const size of ["833x573", "390x800"]) desk(f, [`shot=${join(SHOTS, "collapsed-" + size + ".png")}`, "click=#aflFab", `shot=${join(SHOTS, "expanded-" + size + ".png")}`, "click=#aflPoint", "click=#lead", "type=#aflText::Make this sentence shorter", `shot=${join(SHOTS, "comment-" + size + ".png")}`], size).forEach((l) => console.log(l));
      const fc = write(withEmbed(PAGE(FULLS))), note = ["click=#aflFab", "click=#aflPoint", "click=#lead", "type=#aflText::Make this sentence shorter"]; // direct-send shots, 833x573
      desk(fc, [...note, `shot=${join(SHOTS, "direct-box.png")}`, "click=#aflGo", "wait=600", `shot=${join(SHOTS, "direct-sent.png")}`]).forEach((l) => console.log(l));
      desk(fc, [`eval=(__cc.err = "claude_unavailable", "ok")`, ...note, "click=#aflGo", "wait=600", `shot=${join(SHOTS, "direct-error.png")}`]).forEach((l) => console.log(l));
      for (const size of ["833x573", "390x800"]) desk(f, ["click=#aflFab", "click=#aflSet", "clicktext=Dark", `shot=${join(SHOTS, "settings-dark-" + size + ".png")}`], size).forEach((l) => console.log(l));
    }
  }
} finally { rmSync(t, { recursive: true, force: true }); }
process.exit(code);
