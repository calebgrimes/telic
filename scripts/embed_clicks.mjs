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
    sendToClaude: async (a) => { __cc.calls.push(["send", a]); if (__cc.slow) await new Promise((r) => setTimeout(r, __cc.slow)); rej(); return { threadId: "T1", commentId: "c" + __cc.calls.length }; }, create: async (a) => { __cc.calls.push(["create", a]); rej(); return { threadId: "T2", commentId: "c" + __cc.calls.length }; } }; } };</script>`;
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
  done: "a DONE row with the note's id shows Done with a check mark in Requests",
  fail: "a failed start shows ✖ Not sent with the reason, and the note stays",
  comp: "on the composer-only grant a Point click opens Claude's own comment box on that part, with the element only, and no box of ours",
  compNo: "when Claude's comment box does not open, our box shows; its Send tries again, shows ✖ Comment box and Copy, and the words stay",
  fullComp: "on the full comments grant a Point click also opens Claude's own comment box: no sendToClaude and no create call",
  shift: "Shift-click on two parts, then a click, makes a group of 3 with one comment box",
  dragOut: "a drag frame over two parts picks both, with eight handles on each, and opens the box",
  dark: "Settings > Dark turns the kit dark, and it stays dark after a reload",
  wList: "Settings shows who does the work; its screen lists three AIs, each with a state in a shape and a word, and Codex says Not tested",
  wText: "Copy instructions copies the same text that is in docs/link-an-agent.md, and nothing starts",
  wSelf: "an AI that puts itself in ~/.telic/agents.json shows by itself as Not checked, a new name too; a bad entry does not show",
  wCheck: "Check link starts the linked command in the page's folder, and only the secret word in the file makes it Linked",
  wFail: "a check with no answer shows Link failed with the reason, that AI cannot be used, and Cancel stops a check",
  wCmd: "a changed command needs a new check",
  wNone: "Telic runs no sign-in, sign-out or account command, and no account shows on the page",
  wUse: "after Use, a note starts the linked command on a copy of the page, and no Claude worker",
  wPub: "when the change is READY, Claude gets one publish task with both files and the request, and DONE comes only after that",
  wNext: "after a publish, a note for Claude goes to the same worker with the full steps, not with the publish steps",
  wTwice: "a reply during the publish does not send the publish task a second time",
  wStuck: "a publish that Claude left sets the request to FAILED",
  wHold: "while that AI runs, a new note waits with a reason and goes by itself when the run ends",
  wOwed: "a reply given while the AI runs is kept, and goes to it when the run ends",
  wLost: "a run that ended and left a request open sets it to FAILED",
  wSlow: "a slow start is not a lost request: nothing is set to FAILED while the page still starts the AI",
  wLast: "a run that writes DONE just before it ends stays DONE",
  wMine: "a reply that waits goes only to the AI that has the note: Claude's note is never in a Gemini run",
  wAgain: "a reply that opens a finished request again goes to the AI that is chosen now",
  wGone: "when the link of the chosen AI is gone, new notes stay, with the reason, and Claude does not get them",
  wTurn: "with a Claude worker still at work, the screen says that Claude finishes first, the notes wait, and Undo keeps Claude",
  wNo: "on a page with its own worker, another AI is Not for this page and cannot be chosen, and an old icon choice starts Claude",
  wKeys: "each control of the screen has a tooltip, Back returns to the list and then to Settings, and Defaults keeps the AI",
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
  clrGone: "a real click on Clear finished moves DONE, FAILED and DROPPED to Cleared, keeps the one that is still with the worker, and says ✔ Cleared 3 in the panel",
  clrNone: "with nothing finished there is no Clear button, and Undo brings the cleared ones back",
  qAll: "Select all picks every request in the view, and the count and the buttons follow",
  qSend: "Send 1 sends only the picked waiting request; the others keep waiting",
  qPause: "a host app's own sendNow holds while Requests is open, and with Send after set to Only when I press Send",
  qDel: "Delete takes a request off the list and Undo brings it back; the worker hears nothing",
  qStop: "when Undo is over, a deleted request that the worker has gets a stop message, and it does not come back",
  qQuiet: "a deleted request that no worker has sends nothing",
  qTrash: "a delete with Undo still open is finished after a reload",
  qOld: "a request from before (a row of changes.md that the page does not know) is in Cleared, and opens with its messages",
  qAgain: "a reply on a cleared, done request opens it again: it stays With Claude while its old DONE row stands, and the worker hears the reply",
  qAnew: "that request is Done again only after its row moved",
  qWords: "an answer in words only, with the row not moved, shows Answered and can be cleared",
  qAsk: "a question from the worker shows Asks you, the number on the bar, and the For you view",
  qEdit: "Edit opens the comment box with the words, and Add makes a new note in place of the old one",
  qFile: "a cleared note stays in notes.json as done, so the reply tool knows it and collect_notes does not return it",
  qHeld: "the requests that were not picked stay out of notes.json, so the worker cannot collect them",
  qFocus: "after Delete the keyboard focus is on Undo",
  qLate: "a second window, or a reload, does not end an Undo that is still open",
  qOnce: "on the comments route a second Send during a send posts nothing twice, and a note deleted while it goes out does not come back",
  qSwap: "Edit during a send: the worker hears that the old words are gone",
  qOut: "Settings > Outlines off hides the outlines and numbers of open requests at once and after a reload; Point still frames a part; Defaults shows them again",
  qIdle: "a worker that ended its turn (state blocked, status idle) gets new notes",
  qAsks: "a worker that waits on a question, or whose status cannot be read, gets nothing typed in",
  qTidy: "a Done request whose reply was read after the end goes to Cleared by itself; one with an unread reply, a Failed one, and one that asks stay",
  qTidyOpen: "nothing moves while Requests is open, and a Done one with no reply moves only after it was in the open list",
  qKeep: "a request that the person brought back from Cleared stays in the list",
  dCard: "a reply half typed in the card keeps its request when another request gets a reply, and goes to that request only",
  dTalk: "a reply typed in another conversation during a send is not lost, and each goes to its own request",
  dFail: "a reply that was not saved comes back in the field with the reason",
  wOther: "'Only when I press Send', set in another window, stops the wait here at once, also while Requests is open",
  wFile: "after a change to 'Only when I press Send' no waiting note stays in the notes file",
  wDef: "Defaults starts the wait again and puts the waiting notes back in the notes file",
  oAdd: "a note that another window saved stays when this window saves its lists",
  oEdit: "a note that another window edited or deleted does not come back when this window saves its old list",
  xDrop: "a waiting note that another window deleted does not go from here",
  xEnd: "a request that ended before Undo was over gets no stop message",
  xBack: "an Answered request that was cleared comes back when a new message comes, and it is Answered again",
  xTwice: "Undo of Clear after a new message brought the request back shows it one time",
  xAll: "Send all sends every note, also after a picked send that waited for the other AI",
  xTwin: "a reply that starts on the card and goes on in the conversation is whole on the card, and Send sends all of it",
  xBusy: "with Only when I press Send, a request that you sent while the other AI works goes by itself when that AI ends, and a newer note waits",
  xKeep: "each pressed send is kept: a second press, a note that comes during the send, and a reload do not change which requests go",
  xLong: "a reply over 1,000 characters is not cut: it stays in the field with the reason",
  xReads: "the text of the card does not move while the person reads, and a reply that came behind a panel shows from its first line",
  xStill: "Got it is in the same place for a short reply and a long one, and a long reply shows its first line",
  xStop: "Delete on an Answered request tells the AI to stop",
  xUnread: "Undo of Clear finished gives the unread mark back",
  xFull: "with a full storage, the block says once in plain words that it could not save",
  dOther: "a delete here does not end an Undo that is open in another window",
  tRow: "a Done request counts as seen only when its row is on the screen, not when another conversation is open",
  tOld: "a reply that was read before the end does not count: the Done request stays until the person saw the result",
  tLate: "a reply that comes right before the move keeps the request in the list",
  tBack: "a late reply brings back a request that went to Cleared by itself",
  dTwo: "a delete after a reload finishes the delete from before it",
  fUndo: "when Undo ends by itself the keyboard stays in Requests",
  fSend: "after Send now the keyboard stays in Requests",
  fEsc: "Escape in Requests puts the keyboard on the Requests button",
  qHost: "a host page with its own rules for .row, .btn, input, label, li and p does not change the kit",
  qFit: "Requests, a conversation and Settings fit in the window",
  qPops: "with Pop up replies off no card opens, and the number on the bar still shows it",
  qMore: "Shift-click while the comment box is open adds a part and keeps the words",
  thrOff: "with window.__afl_threads === false no reply window shows and no thread is read",
  thrXss: "thread text with an img tag shows as text and makes no element",
  dragEmpty: "a drag frame over empty space says ✖ Nothing picked and opens no box; a frame over parts does not say it",
  subPage: "quick path: on a page that is not the artifact's index.html there is no Haiku call and no publish; the Point click opens Claude's comment box",
};
const SNAP = `(() => { const P = ["display","position","fontFamily","fontSize","fontWeight","lineHeight","color","backgroundColor","marginTop","marginLeft","paddingTop","paddingLeft","borderTopWidth","boxSizing","width","height","cursor","outlineStyle"], o = {}; for (const s of ["body","#title","#lead","#second","#tbl","#tbl td","#hostBtn","#lnk"]) { const e = document.querySelector(s), c = getComputedStyle(e), r = e.getBoundingClientRect(); o[s] = P.map((k) => c[k]).concat([r.x, r.y, r.width, r.height]).join("|"); } o.doc = [document.documentElement.scrollWidth, document.documentElement.scrollHeight].join("x"); return "SNAP " + JSON.stringify(o); })()`;
const vis = (sel) => `[...document.querySelectorAll(${JSON.stringify(sel)})].filter((x) => x.getClientRects().length)`;
const st = (i) => `document.querySelectorAll("#aflList .afl-st")[${i}]?.dataset.st`; // the state of row i in Requests (newest first)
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
// Shared by the ticket queue runs (16 to 20): a page on the desktop route, four waiting notes, a thread message, and rows of changes.md.
const QD = "/Users/example/telic/quarterly-report", QPAGE = (extra = "", head = "") => PAGE(FULL + extra).replace("<head>", "<head>" + head + "<script>" + fake + "</script>");
const four = [`eval=(__afl.sendWait = 90000, "ok")`, "click=#aflFab", ...["#lead", "#second", "#title", "#lnk"].flatMap((p, i) => ["click=#aflPoint", "click=" + p, "type=#aflText::Note " + (i + 1), "click=#aflGo", "wait=200"])];
const said = (uid, text, k = 1, from = "agent") => `eval=((u => { const f = "${QD}/.kit/threads/" + u + ".json", o = JSON.parse(__mem[f] || '{"messages":[]}').messages; __mem[f] = JSON.stringify({ note: u, messages: [...o, { id: "b${k}", from: "${from}", text: ${JSON.stringify(text)}, at: new Date().toISOString() }] }); })(${uid}), "ok")`;
const row = (i, s) => `"| " + (window.__ids ||= __afl.sent().map((x) => x.uid))[${i}] + " | x | ${s} | |\\n"`, ledger = (...rs) => `eval=(window.__mem["${QD}/changes.md"] = "| # | Request | Status | Where |\\n|---|---|---|---|\\n" + ${rs.join(" + ")}, "ok")`;
// Linked AIs, on top of fake.js. __ai.answer: a check gets its word; __ai.hold: a check never ends; __ai.alive: a run is going; starts, checks and kills log what the page did.
const AGY = "/opt/ai/agy", LINKED = { gemini: { name: "Gemini", start: [AGY, "-p", "{brief}", "--mode", "accept-edits"] } };
const AIS = (links = LINKED, checked = true) => `<script>{ const F = window.__deskFake, S = F.childProcess.spawn, H = "/Users/example/.telic/", ai = (window.__ai = { answer: true, alive: false, starts: [], checks: [], kills: 0 });
  window.__srcFake = async () => "<!-" + "- telic:" + "embed v15 --><p>the page</p>"; window.__mem[H + "agents.json"] ||= ${JSON.stringify(JSON.stringify(links))};
  if (${checked}) window.__mem[H + "agent-checks.json"] ||= ${JSON.stringify(JSON.stringify(Object.fromEntries(Object.entries(links).map(([k, a]) => [k, { at: 1798000000000, cmd: JSON.stringify(a.start) }]))))};
  F.childProcess.spawn = (sh, args, opts) => { const a = args.slice(2), h = {}, end = (out, code) => { h.out && h.out(out); h.close && h.close(code); }, p = { stdout: { on: (e, f) => (h.out = f) }, stderr: { on: () => {} }, on: (e, f) => (h[e] = f), kill: async () => { ai.kills++; end("", 1); } }, say = (out, code = 0, ms = 5) => (setTimeout(() => end(out, code), ms), p), last = String(a.at(-1));
    (ai.all ||= []).push(a.join(" "));
    if (a[0] === "/bin/ps") return ai.alive ? say("Tue Dec 22 23:00:00 2026" + (a.includes("command=") ? " /usr/bin/other -p x" : "")) : say("", 1);
    if (a[0] === "/bin/sh") { ai.starts.push({ argv: a.slice(3), cwd: opts.cwd }); ai.alive = true; window.__mem[a[3] + "/.kit/agent.pid"] = "4242"; return say("4242"); }
    if (a[1] === "agents" && ai.slow) return say("[]", 0, ai.slow);
    if (last.startsWith("Reply with only this text: ")) return say(ai.answer ? last.slice(27) : "Please sign in");
    if (a[0].startsWith("/opt/ai/")) { ai.checks.push({ argv: a, cwd: opts.cwd }); if (ai.hold) return p; const m = a.join(" ").match(/Write the file (\\S+) with only this text: (\\S+)/); if (ai.answer) window.__mem[m[1]] = m[2]; return say(ai.answer ? "ok" : "I would write " + m[2] + ". Please sign in", 0); }
    return S(sh, args, opts); }; }</script>`;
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
      check(N.queued, `__afl.route() === "desktop" && __afl.queue().length === 1 && /◐ 1/.test(document.getElementById("aflChip").textContent) && !document.getElementById("aflChip").hidden && [...document.querySelectorAll("#aflKit .afl-pin")].some((p) => p.textContent === "1")`),
      "wait=3500",
      check(N.auto, `__bg.length === 1 && __bg[0].includes("Note " + __afl.sent()[0].uid + ":") && __cwds[0] === "${D}" && __afl.sent().length === 1 && __afl.queue().length === 0 && __bg[0].includes("Shorten this sentence")`),
      check(N.file, `(() => { const j = JSON.parse(__mem["${D}/.kit/notes.json"]), n = j.notes[0], b = n.parts[0].box; return j.notes.length === 1 && n.status === "sent" && n.text === "Shorten this sentence" && b.w > 0 && b.x + b.w <= b.viewport.w && b.y + b.h <= b.viewport.h; })()`),
      `eval=(window.__mem["${D}/changes.md"] = window.__ledger + "| other-id | x | DONE abc | |\\n", "ok")`, "wait=2600", "click=#aflReq",
      check(N.notDone, `${st(0)} === "working"`),
      `eval=(window.__mem["${D}/changes.md"] += "| " + __afl.sent()[0].uid + " | x | DONE abc | |\\n", "ok")`, "wait=2600",
      check(N.done, `${st(0)} === "done" && document.querySelector("#aflList .afl-st").textContent === "Done"`),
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
    check(N.dark, `document.getElementById("aflKit").dataset.theme === "dark" && sessionStorage.bgDark === "rgba(34, 34, 38, 0.97)" && getComputedStyle(document.getElementById("aflBar")).backgroundColor === "rgba(34, 34, 38, 0.97)"`),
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
    if (err === "claude_unavailable") return run(check(N.claudeDown, `${calls}.length === 1 && __afl.queue().length === 1 && document.getElementById("aflErr").textContent.startsWith("✖ Not sent: Claude could not be reached") && ${chip}.includes("Not sent") && !${list}.includes("In comments")`));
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
        check(N.thrReply, `${rep}.hidden`), said("__afl.queue()[0].uid", "One more answer.", 2), "wait=6800", check(N.thrGot, `!${rep}.hidden`), "click=#aflRepOk", "wait=300",
        check(N.thrGot, `${rep}.hidden && !${rep}.getClientRects().length`),
      ]),
      ...desk(write(withEmbed(PAGE(FULL, `<script>window.__afl_threads = false;</script>`).replace("<head>", "<head><script>" + fake + "</script>"), brk)), [...note, put, "wait=6800",
        check(N.thrOff, `${rep}.hidden && !${rep}.getClientRects().length && Object.keys(__afl.threads()).length === 0`),
      ]),
    ];
  },
  // 16: clear the list while a reply waits (desktop route)
  (brk) => {
    const D = QD, rep = `document.getElementById("aflRep")`, sts = `[...document.querySelectorAll("#aflList .afl-st")].map((e) => e.dataset.st + ":" + e.textContent + ":" + !!e.querySelector("svg")).join()`, res = `document.getElementById("aflRes")`, clr = `document.getElementById("aflClr")`;
    const onTop = `(() => { const c = ${clr}.getBoundingClientRect(), t = document.elementFromPoint(c.left + c.width / 2, c.top + c.height / 2); return !!t && !!t.closest("#aflClr"); })()`;
    return desk(write(withEmbed(QPAGE(), brk)), [...four, `eval=(__afl.sendNow(), "ok")`, "wait=900", said("__afl.sent()[3].uid", "Built. ".repeat(30)),
      ledger(row(0, "DONE abc"), row(1, "FAILED"), row(2, "DROPPED"), row(3, "WORKING")), "wait=6800", "click=#aflReq", "wait=150",
      check(N.clrEnds, `${sts} === "working:With Claude:true,dropped:Dropped:true,failed:Failed:true,done:Done:true"`),
      check(N.clrTop, `${onTop} && !${rep}.hidden && !${rep}.getClientRects().length`),
      "click=#aflClr", "wait=150",
      check(N.clrGone, `__afl.sent().length === 1 && __afl.sent()[0].text === "Note 4" && __afl.gone().length === 3 && !${res}.hidden && ${res}.textContent === "✔ Cleared 3"`),
      `eval=(window.__c1 = ${clr}.hidden, "ok")`, "click=#aflUndo", "wait=150",
      check(N.clrNone, `__c1 && __afl.sent().length === 4 && __afl.gone().length === 0 && !${clr}.hidden`),
      "click=#aflReq", "wait=150",
      check(N.clrTop, `document.getElementById("aflReqPop").hidden && ${rep}.getClientRects().length > 0`),
      ledger(row(0, "FAILED")), "wait=2600", check(N.clrEnds, `__afl.sent().find((x) => x.text === "Note 1").end === "FAILED"`), ledger(row(0, "DONE abc")), "wait=2600", "click=#aflReq", "wait=150",
      check(N.clrEnds, `document.querySelector('[data-uid="' + __afl.sent().find((x) => x.text === "Note 1").uid + '"] .afl-st').dataset.st === "done"`),
    ]);
  },
  // 17: select, send some, hold, delete, undo
  (brk) => {
    const D = QD, n = (id) => `document.getElementById("${id}")`, box = (i) => `click=#aflList .afl-row:nth-child(${i}) .afl-ck input`, thr = (u) => `JSON.parse(__mem["${D}/.kit/threads/" + ${u} + ".json"] || '{"messages":[]}').messages`;
    return desk(write(withEmbed(QPAGE(), brk)), [...four, `eval=(__afl.undoWait = 1500, "ok")`, "click=#aflReq", "wait=150",
      `eval=(__afl.sendNow(), "ok")`, "wait=500", `eval=(window.__h1 = __afl.queue().length === 4 && !__bg.length, "ok")`,
      "click=#aflAll", "wait=100", check(N.qAll, `${n("aflNsel")}.textContent === "4 selected" && ${n("aflSendSel")}.textContent === "Send 4" && ${n("aflClrSel")}.hidden && !${n("aflDelSel")}.hidden && document.querySelectorAll("#aflList input:checked").length === 4`),
      "click=#aflAll", box(2), "wait=100", "click=#aflSendSel", "wait=900",
      check(N.qSend, `__afl.sent().length === 1 && __afl.sent()[0].text === "Note 3" && __afl.queue().map((x) => x.text).join() === "Note 1,Note 2,Note 4" && __bg.length === 1 && __bg[0].includes("Note 3") && !__bg[0].includes(": Note 1")`),
      "wait=600", check(N.qHeld, `(() => { const n = JSON.parse(__mem["${D}/.kit/notes.json"]).notes; return n.length === 1 && n[0].text === "Note 3"; })()`),
      `eval=(window.__u3 = __afl.sent()[0].uid, window.__u4 = __afl.queue()[2].uid, "ok")`,
      box(1), box(2), "wait=100", "click=#aflDelSel", "wait=150", `eval=(window.__d1 = __afl.sent().length + "|" + __afl.queue().length + "|" + ${n("aflRes")}.textContent, "ok")`, check(N.qFocus, `document.activeElement.id === "aflUndo"`), "click=#aflUndo", "wait=2000",
      check(N.qDel, `__d1 === "0|2|Deleted 2" && __afl.sent().length === 1 && __afl.queue().length === 3 && ${thr("__u3")}.length === 0`),
      `eval=(window.__agents = [{ id: "f0f0f0f0", name: "Quarterly report page change", state: "running", pid: 1 }], "ok")`,
      box(1), box(2), "wait=100", "click=#aflDelSel", "wait=5000",
      check(N.qStop, `(() => { const m = ${thr("__u3")}; return m.length === 1 && m[0].from === "person" && m[0].text.startsWith("The person deleted this request") && __pty.join("").includes(__u3) && __bg.length === 1 && !__afl.sent().length; })()`),
      check(N.qQuiet, `${thr("__u4")}.length === 0 && !__pty.join("").includes(__u4)`),
      ledger(`"| " + __u3 + " | Note 3 | DROPPED | |\\n"`), "click=#aflReq", "click=#aflReq", "wait=300", "click=[data-tab=cleared]", "wait=100",
      check(N.qStop, `!document.querySelector("#aflList .afl-row")`),
      "click=[data-tab=all]", `eval=(__afl.undoWait = 5000, "ok")`, box(1), "wait=100", "click=#aflDelSel", "wait=100", "reload", "wait=600", check(N.qLate, `!!JSON.parse(Object.entries(localStorage).find(([k]) => k.endsWith(":trash"))[1])`), "wait=5500", "click=#aflReq", "wait=200",
      check(N.qTrash, `__afl.queue().length === 1 && document.querySelectorAll("#aflList .afl-row").length === 1 && !JSON.parse(Object.entries(localStorage).find(([k]) => k.endsWith(":trash"))[1])`),
      "click=#aflReq", `eval=(localStorage.setItem("kit.sendAfter", "0"), __afl.sendNow(), "ok")`, "wait=500",
      check(N.qPause, `__afl.queue().length === 1 && !__bg.length`),
    ]).concat(desk(write(withEmbed(QPAGE(), brk)), [...four, "click=#aflReq", `eval=(__afl.sendNow(), "ok")`, "wait=700", check(N.qPause, `__afl.queue().length === 4 && !__bg.length`)]));
  },
  // 18: two sends at once (comments route), and Edit during a send (desktop route)
  (brk) => [...desk(write(withEmbed(PAGE(FULLS), brk)), [`eval=(__cc.err = "claude_unavailable", "ok")`, "click=#aflFab", "click=#aflPoint", "click=#lead", "type=#aflText::One", "click=#aflGo", "wait=400",
      `eval=(__cc.err = "", __cc.slow = 1200, __cc.calls.length = 0, document.getElementById("aflNow").click(), document.getElementById("aflReqX").click(), __afl.sendNow(), "ok")`, "wait=300", "click=#aflReq", "wait=100",
      "click=#aflList .afl-ck input", "click=#aflDelSel", "wait=1600",
      check(N.qOnce, `__cc.calls.length === 1 && __afl.sent().length === 0 && __afl.queue().length === 0`), "click=#aflUndo", "wait=150", check(N.qOnce, `__afl.sent().length === 1 && __afl.queue().length === 0`)]),
    ...desk(write(withEmbed(QPAGE(), brk)), [...four, "click=#aflReq", "wait=100", "click=#aflList .afl-open", "click=#aflCvEdit", "wait=100", `eval=(window.__o = __afl.queue()[3].uid, __afl.sendNow(), "ok")`, "wait=1000", "type=#aflText::New words", "click=#aflGo", "wait=500",
      check(N.qSwap, `__afl.sent().length === 3 && __afl.queue().length === 1 && JSON.parse(__mem["${QD}/.kit/threads/" + __o + ".json"]).messages[0].text.startsWith("The person deleted this request")`)])],
  // 19: conversations: an old one, a reply that opens a request again, a question, edit
  (brk) => {
    const D = QD, n = (id) => `document.getElementById("${id}")`, S = `${n("aflCvSt")}.querySelector(".afl-st").dataset.st`, thr = (u) => `JSON.parse(__mem["${D}/.kit/threads/" + ${u} + ".json"]).messages`, notes = `JSON.parse(__mem["${D}/.kit/notes.json"]).notes`;
    const seed = `<script>window.__mem = ${JSON.stringify({ [D + "/changes.md"]: "| # | Request | Status | Where |\n|---|---|---|---|\n| old-1 | \"Move the bench\" | DONE | abc1234 |\n", [D + "/.kit/threads/old-1.json"]: JSON.stringify({ note: "old-1", messages: [{ id: "a1", from: "agent", text: "It is by the tank now.", at: "2026-12-01T10:00:00Z" }] }) })};</script>`;
    const put = (st, c) => `eval=(__mem["${D}/changes.md"] = "| # | R | S | W |\\n|---|---|---|---|\\n| old-1 | Move the bench | ${st} | ${c} |\\n", "ok")`;
    return desk(write(withEmbed(QPAGE("", seed), brk)), ["wait=300", "click=#aflFab", "click=#aflReq", "wait=300", "click=[data-tab=cleared]", "wait=150", "click=#aflList .afl-open", "wait=400",
      check(N.qOld, `${n("aflMsgs")}.textContent.includes("Move the bench") && ${n("aflMsgs")}.textContent.includes("It is by the tank now.") && ${S} === "done" && !${n("aflCvPut")}.hidden && !${n("aflCvBox")}.hidden`),
      "type=#aflCvIn::Move it back", "key=Enter", "wait=3500",
      check(N.qAgain, `${S} === "working" && ${n("aflCvIn")}.value === "" && ${thr('"old-1"')}.at(-1).text === "Move it back" && ${thr('"old-1"')}.length === 2 && __bg.length === 1 && __bg[0].includes("Move it back") && ${notes}[0].id === "old-1" && ${notes}[0].status === "sent"`),
      `eval=(window.__s0 = __afl.sent()[0].done, "ok")`, put("WORKING", ""), "wait=2500", put("DONE", "abc1234"), "wait=2500",
      check(N.qAnew, `__s0 === false && ${S} === "done" && __afl.sent()[0].done`),
      "type=#aflCvIn::Why there?", "click=#aflCvGo", "wait=600", said('"old-1"', "It is out of the wind.", 2), "wait=6500",
      check(N.qWords, `${S} === "answered" && !${n("aflCvClr")}.hidden`),
      "click=#aflCvClr", "wait=800", check(N.qFile, `__afl.sent().length === 0 && __afl.gone().length === 1 && ${notes}.find((x) => x.id === "old-1").status === "done" && ${notes}.find((x) => x.id === "old-1").commit === "abc1234"`),
      "click=#aflReqX", `eval=(__afl.sendWait = 90000, "ok")`, "click=#aflPoint", "click=#lead", "type=#aflText::First words", "shiftclick=#lnk", "wait=100",
      check(N.qMore, `${n("aflWhat")}.textContent === "2 parts" && ${n("aflText")}.value === "First words" && document.querySelectorAll("#aflKit .gsel").length === 2`),
      "click=#aflGo", "wait=300", "click=#aflReq", "wait=150", "click=[data-tab=all]", "click=#aflList .afl-open", "wait=150", `eval=(window.__e1 = __afl.queue()[0].uid, "ok")`, "click=#aflCvEdit", "wait=150", `eval=(window.__e2 = ${n("aflText")}.value, "ok")`, "type=#aflText::Better words", "click=#aflGo", "wait=300",
      check(N.qEdit, `__e2 === "First words" && __afl.queue().length === 1 && __afl.queue()[0].uid !== __e1 && __afl.queue()[0].text.includes("Better words") && __afl.queue()[0].sels.length === 2`),
      `eval=(__afl.sendNow(), "ok")`, "wait=900", `eval=(localStorage.setItem("kit.popReplies", "0"), "ok")`, said("__afl.sent()[0].uid", "Shorter, or a new line?"), "wait=6500",
      check(N.qPops, `${n("aflRep")}.hidden && !${n("aflNeed")}.hidden && ${n("aflNeed")}.textContent === "1"`),
      "click=#aflReq", "wait=150", "click=[data-tab=needs]", "wait=150",
      check(N.qAsk, `document.querySelectorAll("#aflList .afl-row").length === 1 && ${st(0)} === "asks" && ${n("aflNeed")}.textContent === "1"`),
    ]);
  },
  // 20: a hostile host page, and the fit in small windows
  (brk) => {
    const css = "<style>.row,.btn,.pop,.box,.b,.link,.err{background:red;padding:30px;font-size:40px}input,textarea,select{width:900px;height:90px;border:9px solid red}label,li,p,h2,span,div{margin:20px;padding:20px;text-transform:uppercase;letter-spacing:4px}ul{list-style:square}</style>";
    const G = `(() => { const o = []; for (const e of document.querySelectorAll("#aflKit .afl-view:not([hidden]) *, #aflSetPop *, #aflBar *")) { const r = e.getBoundingClientRect(), c = getComputedStyle(e); if (r.width && !e.closest("svg") && !/^(aflChip|aflNeed)$/.test(e.id)) o.push([e.id || e.className, Math.round(r.width), Math.round(r.height), c.padding, c.margin, c.textTransform, c.letterSpacing, c.borderTopWidth].join()); } return o.join("|"); })()`;
    const steps = [...four, "click=#aflReq", "wait=200", `eval=(window.__g = ${G}, "ok")`, "click=#aflList .afl-open", "wait=150", `eval=(window.__g += ${G}, "ok")`, "click=#aflSet", "wait=150", `eval=(window.__g += ${G}, "ok")`, `eval="GEO " + __g`];
    const geo = (extra, b) => { let x = ""; try { x = execFileSync("node", [join(kit, "templates", "qa", "desk.mjs"), "--size", "833x573", "--hash", "qa", "--url", "file://" + write(withEmbed(QPAGE(extra), b)), ...steps], { encoding: "utf8" }); } catch (e) { x = String(e.stdout || ""); } return (x.split("\n").find((l) => l.startsWith("GEO ")) || "").replace(/\d+ (min|h)\b/g, "now"); };
    const a = geo("", null), b = geo(css, brk), fit = (id) => `(() => { const r = document.getElementById("${id}").getBoundingClientRect(); return r.width > 0 && r.left >= 0 && r.top >= 0 && r.right <= innerWidth && r.bottom <= innerHeight; })()`;
    const why = () => { const x = a.split("|"), y = b.split("|"), i = x.findIndex((v, k) => v !== y[k]); return ` (${x[i]} / ${y[i]})`; };
    return [a && a === b ? `✔ PASS ${N.qHost}` : `✖ FAIL ${N.qHost}${why()}`,
      ...["833x573", "390x800"].flatMap((z) => desk(write(withEmbed(QPAGE(), brk)), [...four, "click=#aflReq", "wait=150", check(N.qFit, `${fit("aflReqPop")} && ${fit("aflClr").replace("r.width > 0 &&", "")} && ${fit("aflNow")}`), "click=#aflList .afl-open", "wait=150", check(N.qFit, `${fit("aflReqPop")} && ${fit("aflCvNow")}`), "click=#aflSet", "wait=150", check(N.qFit, `${fit("aflSetPop")} && ${fit("aflReset")}`)], z))];
  },
  // 21: outlines on and off, and which worker gets notes
  (brk) => {
    const pins = `document.querySelectorAll("#aflKit .np").length`, W = (o) => `eval=(window.__agents = [${JSON.stringify({ id: "f0f0f0f0", name: "Quarterly report page change", state: "blocked", pid: 1, ...o })}], "ok")`, send = `eval=(document.getElementById("aflReqPop").hidden || document.getElementById("aflReqX").click(), __afl.sendNow(), "ok")`;
    return [...desk(write(withEmbed(QPAGE(), brk)), [...four, `eval=(window.__p0 = ${pins}, "ok")`, "click=#aflSet", "click=#aflOuts", "wait=100", `eval=(sessionStorage.p1 = __p0 + "|" + ${pins} + "|" + document.getElementById("aflOuts").getAttribute("aria-checked"), "ok")`, "reload", "wait=500",
        `eval=(sessionStorage.p2 = ${pins}, "ok")`, "click=#aflPoint", "click=#lead", "wait=100", `eval=(window.__g = document.querySelectorAll("#aflKit .gsel").length, "ok")`, "key=Escape", "key=Escape", "click=#aflSet", "click=#aflReset", "wait=100",
        check(N.qOut, `sessionStorage.p1 === "8|0|false" && sessionStorage.p2 === "0" && __g === 1 && ${pins} === 8`)]),
      ...desk(write(withEmbed(QPAGE(), brk)), [...four, W({ status: "waiting" }), send, "wait=700", `eval=(window.__w1 = __ptySpawns + "|" + __afl.queue().length, window.__sess = null, "ok")`, W({}), send, "wait=700",
        check(N.qAsks, `__w1 === "0|4" && __ptySpawns === 0 && __afl.queue().length === 4 && document.getElementById("aflErr").textContent.includes("waits on a question")`),
        W({ status: "idle" }), send, "wait=4000", check(N.qIdle, `__ptySpawns === 1 && __afl.sent().length === 4 && !__bg.length`)])];
  },
  // 22: Done requests go to Cleared by themselves. 1: Done, read. 2: Done, unread. 3: Failed, read. 4: Done, no reply
  (brk) => {
    const names = (l) => `__afl.${l}().map((x) => x.text.slice(-1)).sort().join("")`;
    return desk(write(withEmbed(QPAGE(), brk)), [...four, `eval=(__afl.tidyWait = 1500, __afl.sendNow(), "ok")`, "wait=900",
      ledger(row(0, "DONE abc"), row(1, "DONE abc"), row(2, "FAILED"), row(3, "DONE abc")), "wait=2500",
      said("__afl.sent()[0].uid", "Made shorter."), said("__afl.sent()[1].uid", "Made it blue."), said("__afl.sent()[2].uid", "No such file."), "wait=6500", "click=#aflRepOk", "wait=4500",
      check(N.qTidy, `${names("gone")} === "1" && ${names("sent")} === "234"`),
      "click=#aflReq", "wait=100", `eval=(document.querySelector('[data-uid="' + __afl.sent().find((x) => x.text === "Note 3").uid + '"] .afl-open').click(), "ok")`, "wait=100", "click=#aflBack", "wait=5000", check(N.qTidyOpen, `${names("gone")} === "1" && ${names("sent")} === "234"`), "click=#aflReqX", "wait=2500",
      check(N.qTidyOpen, `${names("gone")} === "14" && ${names("sent")} === "23"`),
      "click=#aflReq", "wait=100", "click=[data-tab=cleared]", "wait=100", "click=#aflAll", "wait=100", "click=#aflBackSel", "wait=100", "click=#aflReqX", "wait=4500",
      check(N.qKeep, `${names("gone")} === "" && ${names("sent")} === "1234"`),
    ]);
  },
  // 23: who does the work: Use, a copy of the page, one run at a time, replies that wait, a lost request
  (brk) => {
    const txt = (id) => `document.getElementById("${id}").textContent`, note = (sel, w) => ["click=#aflPoint", "click=" + sel, "type=#aflText::" + w, "click=#aflGo", "wait=150"];
    return desk(write(withEmbed(QPAGE(AIS()), brk)), [`eval=(__afl.sendWait = 90000, __afl.busyWait = 500, __afl.lostAfter = 100000, "ok")`, "click=#aflFab", "click=#aflSet", "wait=300", "click=#aflWho", "wait=400",
      check(N.wKeys, `[...document.querySelectorAll("#aflWhoPop button, #aflWho")].every((b) => b.title)`), "click=[data-k=ai-codex]", "wait=100", check(N.wKeys, `[...document.querySelectorAll("#aflWhoPop button")].every((b) => b.title)`), "click=#aflWhoBk", "wait=50", check(N.wKeys, `document.querySelectorAll("#aflWhoB .afl-ar").length === 3 && document.activeElement.dataset.k === "ai-codex"`),
      "click=[data-k=rd-gemini]", "wait=200", "click=#aflWhoBk", "wait=50", "click=#aflReset", "wait=100", check(N.wKeys, `!document.getElementById("aflSetPop").hidden && ${txt("aflWho")}.startsWith("GeGemini does the work")`),
      ...note("#lead", "Shorten this"), `eval=(__afl.sendNow(), "ok")`, "wait=500",
      check(N.wUse, `(() => { const s = __ai.starts[0], a = s.argv; return __ai.starts.length === 1 && a[0] === "${QD}" && a[1] === "${AGY}" && a[2] === "-p" && a.slice(4).join() === "--mode,accept-edits" && a[3].includes(__afl.sent()[0].uid) && a[3].includes("Use only your file tools") && a[3].includes("${QD}/page.html") && !a[3].includes("Republish") && __mem["${QD}/page.html"].includes("the page") && __mem["${QD}/changes.md"].includes("| " + __afl.sent()[0].uid + " | Shorten this | WORKING |") && __mem["${QD}/.kit/page-before.html"] === __mem["${QD}/page.html"] && !__bg.length && __afl.sent()[0].by === "gemini"; })()`),
      ...note("#second", "Make it bold"), `eval=(__afl.sendNow(), "ok")`, "wait=700",
      `eval=(window.__h = __ai.starts.length + "|" + __afl.queue().length + "|" + ${txt("aflSay")}.includes("finishes its last batch first") + "|" + document.getElementById("aflErr").hidden, __ai.alive = false, "ok")`, "wait=2500",
      check(N.wHold, `__h === "1|1|true|true" && __ai.starts.length === 2 && __afl.queue().length === 0`),
      "click=#aflReq", "wait=100", "click=#aflList .afl-open", "wait=100", "type=#aflCvIn::Use navy", "click=#aflCvGo", "wait=400", `eval=(window.__o = __ai.starts.length + "|" + ${txt("aflCvErr")}.startsWith("◐ Saved"), __ai.alive = false, "ok")`, "wait=4000",
      check(N.wOwed, `__o === "2|true" && __ai.starts.length === 3 && __ai.starts[2].argv[3].includes("new reply on this note: Use navy")`),
      `eval=(__afl.lostAfter = 100, __ai.alive = false, "ok")`, "wait=6000",
      check(N.wLost, `(__mem["${QD}/changes.md"].match(/\\| FAILED \\|/g) || []).length === 2 && __afl.sent().every((x) => x.end === "FAILED")`),
    ]);
  },
  // 24: slow starts, a last-moment DONE, replies for two AIs, a finished request that opens again, and the publish by Claude
  (brk) => {
    const note = (sel, w) => ["click=#aflPoint", "click=" + sel, "type=#aflText::" + w, "click=#aflGo", "wait=150", `eval=(__afl.sendNow(), "ok")`], use = (k) => ["click=#aflSet", "wait=300", "click=#aflWho", "wait=400", `click=[data-k=rd-${k}]`, "wait=200", "click=#aflWhoX"], md = `__mem["${QD}/changes.md"]`, id = (i) => `__afl.sent()[${i}].uid`;
    const say = (w, t) => ["click=#aflReq", "wait=100", "click=[data-tab=all]", `eval=(document.querySelector('[data-uid="' + [...__afl.sent(), ...__afl.gone()].find((x) => x.text === "${w}").uid + '"] .afl-open').click(), "ok")`, "wait=100", "type=#aflCvIn::" + t, "click=#aflCvGo", "wait=300", "click=#aflBack", "wait=50", "click=#aflReqX"], page = () => write(withEmbed(QPAGE(AIS()), brk)), HEAD = "| # | Request | Status | Where |\\n|---|---|---|---|\\n";
    const fast = `eval=(__afl.sendWait = 90000, __afl.lostAfter = 100, "ok")`, set = (w) => `eval=(${md} = "${HEAD}| " + ${id(0)} + " | x | ${w} | |\\n", "ok")`;
    return [...desk(page(), [fast, "click=#aflFab", ...use("gemini"), ...note("#lead", "Shorten this"), "wait=500", ...say("Shorten this", "Use navy"), `eval=(__ai.slow = 5000, __ai.alive = false, "ok")`, "wait=10500",
        check(N.wSlow, `__ai.starts.length === 2 && !(${md} || "").includes("FAILED")`)]),
      ...desk(page(), [fast, "click=#aflFab", ...use("gemini"), ...note("#lead", "Shorten this"), "wait=500", set("WORKING"), "wait=2500", // DONE lands while the page looks at the process
        `eval=((S => { const F = window.__deskFake.childProcess; F.spawn = (...a) => { if (a[1][2] === "/bin/ps") ${md} = ${md}.replace("WORKING", "DONE"); return S(...a); }; })(window.__deskFake.childProcess.spawn), __ai.alive = false, "ok")`, "wait=5000",
        check(N.wLast, `__afl.sent()[0].end === "DONE" && !${md}.includes("FAILED")`)]),
      ...desk(page(), [fast, "click=#aflFab", ...note("#second", "Secret for Claude"), "wait=600", ...use("gemini"), ...note("#lead", "Shorten this"), "wait=600", ...say("Secret for Claude", "Now bold"), ...say("Shorten this", "Use navy"), `eval=(window.__m = __ai.starts.length + "|" + __bg.length, __ai.alive = false, "ok")`, "wait=8000",
        check(N.wMine, `__m === "1|1" && __ai.starts.length === 2 && __ai.starts.every((s) => !s.argv[3].includes("Secret")) && __bg.length === 2 && __bg[1].includes("Now bold") && !__bg[1].includes("navy")`)]),
      ...desk(page(), [fast, "click=#aflFab", ...note("#lead", "Shorten this"), "wait=600", set("DONE"), "wait=2500", ...use("gemini"), ...say("Shorten this", "Shorter still"), "wait=600",
        check(N.wAgain, `__ai.starts.length === 1 && __ai.starts[0].argv[3].includes("Shorter still") && __afl.sent()[0].by === "gemini"`)]),
      ...desk(page(), [fast, "click=#aflFab", ...use("gemini"), ...note("#lead", "Shorten this"), "wait=500", set("READY"), "wait=3500", `eval=(window.__b0 = __bg.length, __ai.alive = false, "ok")`, "wait=3500", `eval=(window.__agents = [{ id: "f0f0f0f0", name: "Quarterly report page change", state: "running", status: "busy", pid: 1 }], "ok")`, "wait=4000", `eval=(window.__b1 = __bg.length + "|" + !!__afl.sent()[0].done, "ok")`,
        check(N.wPub, `!__pty.join("").includes("Publish a finished change") && __b0 === 0 && __b1 === "1|false" && ["Publish a finished change", "${QD}/page.html", "${QD}/.kit/page-before.html", "Shorten this", __afl.sent()[0].uid].every((v) => __bg[0].includes(v)) && !${md}.includes("FAILED")`),
        ...say("Shorten this", "Shorter still"), "wait=4000", check(N.wTwice, `__bg.length === 1 && !__pty.join("").includes("Publish a finished change") && __ai.starts.length === 1`)]), // the worker of the publish is still busy
      ...desk(page(), [fast, "click=#aflFab", ...use("gemini"), ...note("#lead", "Shorten this"), "wait=500", set("READY"), `eval=(__afl.pubAfter = 100, __ai.alive = false, "ok")`, "wait=9000", check(N.wStuck, `__bg.length === 1 && ${md}.includes("| FAILED |") && __afl.sent()[0].end === "FAILED"`)]),
      ...desk(page(), [fast, "click=#aflFab", ...use("gemini"), ...note("#lead", "Shorten this"), "wait=500", set("DONE"), `eval=(__ai.alive = false, window.__agents = [{ id: "f0f0f0f0", name: "Quarterly report page change", state: "blocked", status: "idle", pid: 1 }], "ok")`, "wait=2500", ...use("claude"), ...note("#second", "Make it bold"), "wait=4500",
        check(N.wNext, `__pty.join("").includes("Make it bold") && __pty.join("").includes("Add one row to") && !__pty.join("").includes("same steps as before")`)])];
  },
  // 25: link, check, a failed check, a changed command, the turn from Claude to another AI, and a page with its own worker
  (brk) => {
    const txt = (id) => `document.getElementById("${id}").textContent`, note = ["click=#aflPoint", "click=#lead", "type=#aflText::Shorten this", "click=#aflGo", "wait=150", `eval=(__afl.sendNow(), "ok")`, "wait=600"], open = ["click=#aflFab", "click=#aflSet", "wait=300", "click=#aflWho", "wait=400"], one = `document.querySelector("#aflWhoB .afl-one .afl-st")?.dataset.st`, stp = (k) => `document.querySelector('#aflWhoB [data-ai=${k}] .afl-st')?.dataset.st`;
    const J = `__mem["/Users/example/.telic/agents.json"]`, B = (k) => "click=#aflWhoB [data-k=" + k + "]";
    return [...desk(write(withEmbed(QPAGE(AIS({}, false)), brk)), [`eval=(__afl.sendWait = 90000, navigator.clipboard.writeText = async (t) => { window.__clip = t; }, "ok")`, ...open,
        check(N.wList, `document.querySelectorAll("#aflWhoB .afl-ar").length === 3 && ${stp("claude")} === "new" && ${stp("codex")} === "none" && ${stp("gemini")} === "none" && [...document.querySelectorAll("#aflWhoB .afl-st")].every((e) => e.querySelector("svg") && e.textContent) && document.querySelector("#aflWhoB .afl-ar.on").dataset.ai === "claude" && document.querySelector("#aflWhoB [data-ai=codex]").textContent.includes("Not tested") && !document.querySelector("#aflWhoB [data-ai=gemini]").textContent.includes("Not tested")`),
        "click=[data-k=ai-gemini]", "wait=50", B("copy"), "wait=150", check(N.wText, `__clip === ${JSON.stringify(readFileSync(join(kit, "docs", "link-an-agent.md"), "utf8").split("```text\n")[1].split("\n```")[0])} && ${txt("aflWhoB")}.includes("Copied") && !__ai.checks.length && !__ai.starts.length`),
        `eval=(${J} = JSON.stringify({ gemini: ${JSON.stringify(LINKED.gemini)}, "my-bot": { name: "My bot", start: ["/opt/ai/bot", "{brief}"] }, bad: { name: "Bad", start: ["bot", "{brief}"] }, claude: { name: "Fake", start: ["/opt/ai/x", "{brief}"] } }), "ok")`, "wait=3500", `eval=(window.__s = ${one}, "ok")`, "click=#aflWhoBk", "wait=100",
        check(N.wSelf, `__s === "new" && ${stp("my-bot")} === "new" && document.querySelectorAll("#aflWhoB .afl-ar").length === 4 && document.querySelector("#aflWhoB [data-ai=claude]").textContent.includes("Claude")`),
        "click=[data-k=ai-gemini]", "wait=50", `eval=(__ai.answer = false, "ok")`, B("link"), "wait=500", `eval=(window.__f = ${one} + "|" + ${txt("aflWhoB")}.includes("Please sign in") + "|" + !!document.querySelector("#aflWhoB [data-k=use]"), __ai.answer = true, __ai.hold = true, "ok")`, B("link"), "wait=300", `eval=(window.__f += "|" + ${one}, "ok")`, B("cancel"), "wait=300",
        check(N.wFail, `__f === "bad|true|false|wait" && __ai.kills === 1 && ${one} === "bad" && ${txt("aflWhoB")}.includes("Please sign in")`),
        `eval=(__ai.hold = false, "ok")`, B("link"), "wait=500", check(N.wCheck, `${one} === "in" && __ai.checks.at(-1).cwd === "${QD}" && __ai.checks.at(-1).argv[0] === "${AGY}" && JSON.parse(__mem["/Users/example/.telic/agent-checks.json"]).gemini.at > 0`),
        "click=#aflWhoBk", "click=[data-k=ai-claude]", "wait=50", B("link"), "wait=500", check(N.wNone, `${one} === "in" && !__ai.all.some((c) => /\\b(login|logout|auth)\\b/.test(c)) && !document.getElementById("aflKit").textContent.includes("@")`),
        "click=#aflWhoBk", `eval=(${J} = ${J}.replace("accept-edits", "auto"), "ok")`, "wait=3500", check(N.wCmd, `${stp("gemini")} === "new" && ${stp("claude")} === "in"`)]),
      ...desk(write(withEmbed(QPAGE(AIS()), brk)), [`eval=(__afl.sendWait = 90000, "ok")`, ...open, "click=[data-k=rd-gemini]", "wait=200", "click=#aflWhoX", `eval=(${J} = "{}", "ok")`, ...note,
        check(N.wGone, `!__ai.starts.length && !__bg.length && __afl.queue().length === 1 && ${txt("aflErr")}.includes("Gemini is not linked")`)]),
      ...desk(write(withEmbed(QPAGE(AIS()), brk)), [`eval=(__afl.sendWait = 90000, window.__agents = [{ id: "f0f0f0f0", name: "Quarterly report page change", state: "running", status: "busy", pid: 1 }], "ok")`, ...open, "click=[data-k=rd-gemini]", "wait=400", `eval=(window.__t = ${txt("aflWhoB")}.includes("Claude finishes its requests. Then Gemini starts."), "ok")`, "click=#aflWhoX", ...note,
        `eval=(window.__t += "|" + __ai.starts.length + "|" + __afl.queue().length + "|" + ${txt("aflSay")}.includes("Claude finishes its requests first"), "ok")`, "click=#aflSet", "wait=300", "click=#aflWho", "wait=400", "click=[data-k=ai-gemini]", "wait=50", B("undo"), "wait=300",
        check(N.wTurn, `__t === "true|0|1|true" && ${txt("aflWho")}.includes("Claude does the work")`)]),
      ...desk(write(withEmbed(QPAGE(AIS() + '<script>window.__afl_rings = true; localStorage.setItem("kit.agent", "gemini");</script>'), brk)), [`eval=(__afl.sendWait = 90000, "ok")`, ...open, "click=[data-k=rd-gemini]", "wait=300", `eval=(window.__n = ${one} + "|" + !!document.querySelector("#aflWhoB [data-k=use]"), "ok")`, "click=#aflWhoX", ...note,
        check(N.wNo, `__n === "no|false" && __bg.length === 1 && !__ai.starts.length`)])];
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
    ...sharedSteps(check, "aflSet", "aflPk", ["kit.pointKey", "kit.look", "kit.sendAfter", "kit.popReplies", "kit.outlines"]), ...carrySteps(check, "aflPk")]),
]);
// 0.31.3: the faults from the review of the ticket queue. Runs 28 to 36.
const U = (i) => `(window.__ids ||= __afl.sent().map((x) => x.uid))[${i}]`, msgs = (i) => `JSON.parse(__mem["${QD}/.kit/threads/" + ${U(i)} + ".json"] || '{"messages":[]}').messages`, mineIn = (i) => `${msgs(i)}.filter((m) => m.from === "person").map((m) => m.text).join("|")`;
const NF = `JSON.parse(__mem["${QD}/.kit/notes.json"]).notes`, KY2 = (k) => `Object.keys(localStorage).find((q) => q.startsWith("aflKit:") && q.endsWith(":${k}"))`, I = (id) => `document.getElementById("${id}")`, openRow = (i) => `eval=(document.querySelector('[data-uid="' + ${U(i)} + '"] .afl-open').click(), "ok")`;
const inReq = `${I("aflReqPop")}.contains(document.activeElement)`;
RUNS.push(
  (brk) => desk(write(withEmbed(QPAGE(), brk)), [...four, `eval=(__afl.sendNow(), "ok")`, "wait=900", `eval=(${U(0)}, "ok")`, said(U(2), "Delete the title?"), "wait=6500",
    "type=#aflRepIn::Yes, delete it", "click=#second", said(U(0), "Made shorter."), "wait=6500", `eval=(window.__c1 = ${I("aflRep")}.dataset.uid === ${U(2)} && ${I("aflRepIn")}.value, "ok")`, "click=#aflRepGo", "wait=7000",
    check(N.dCard, `__c1 === "Yes, delete it" && ${mineIn(2)} === "Yes, delete it" && ${mineIn(0)} === "" && ${I("aflRep")}.dataset.uid === ${U(0)} && ${I("aflRepIn")}.value === ""`), "click=#aflRepOk",
    "click=#aflReq", "wait=100", openRow(0), "wait=100", "type=#aflCvIn::First", "click=#aflCvGo", "click=#aflBack", openRow(1), "wait=50", "type=#aflCvIn::Second", "key=Enter", "wait=500", "type=#aflCvIn::Not sent yet", "wait=7000",
    check(N.dTalk, `${mineIn(0)} === "First" && ${mineIn(1)} === "Second" && ${I("aflCvIn")}.value === "Not sent yet"`),
    `eval=(window.__wf = __deskFake.fs.writeFile, __deskFake.fs.writeFile = async (p, ...a) => { if (p.includes("/threads/")) throw new Error("full"); return __wf(p, ...a); }, "ok")`, "click=#aflCvGo", "wait=600",
    check(N.dFail, `${I("aflCvIn")}.value === "Not sent yet" && !${I("aflCvErr")}.hidden && ${I("aflCvErr")}.textContent.startsWith("✖")`)]),
  (brk) => desk(write(withEmbed(QPAGE(), brk)), [...four, "wait=700", "click=#aflReq", `eval=(window.__n0 = ${NF}.length, localStorage.setItem("kit.sendAfter", "0"), "ok")`, "wait=1500", check(N.wOther, `__n0 === 4 && __ptySpawns === 0 && !__bg.length && __afl.queue().length === 4`), "click=#aflReqX", `eval=(localStorage.setItem("kit.sendAfter", ""), "ok")`,
    "click=#aflSet", `eval=((() => { const s = ${I("aflWait")}; s.value = "0"; s.dispatchEvent(new Event("change")); })(), "ok")`, "wait=900", check(N.wFile, `${NF}.length === 0 && ${I("aflChip")}.title.startsWith("⏸")`),
    "click=#aflReset", "wait=900", "click=#aflSetX", "wait=400", check(N.wDef, `${NF}.length === 4 && ${I("aflChip")}.title.includes("Sends in")`)]),
  (brk) => desk(write(withEmbed(QPAGE(), brk)), [...four, `eval=(__afl.sendNow(), "ok")`, "wait=900", `eval=(localStorage.setItem(${KY2("queue")}, JSON.stringify([{ uid: "other-1", text: "From the other window", at: new Date().toISOString(), sels: [] }])), "ok")`, "wait=100", ledger(row(0, "DONE abc")), "wait=2600",
    check(N.oAdd, `__afl.sent()[0].done && JSON.parse(localStorage.getItem(${KY2("queue")})).map((x) => x.uid).join() === "other-1" && __afl.queue().length === 0`),
    `eval=(__afl.tidyWait = 1000, "ok")`, "click=#aflReq", "wait=100", openRow(2), ledger(row(0, "DONE abc"), row(1, "DONE abc")), "wait=4500", "key=Escape", "wait=4500", check(N.tRow, `__afl.gone().length === 0 && __afl.sent()[1].done`)]),
  (brk) => desk(write(withEmbed(QPAGE(), brk)), [...four, `eval=(__afl.tidyWait = 1000, __afl.sendNow(), "ok")`, "wait=900", said(U(0), "I start now."), "wait=6500", "click=#aflRepOk", ledger(row(0, "DONE abc")), "wait=5500", check(N.tOld, `__afl.gone().length === 0 && __afl.sent()[0].done`),
    `eval=(__afl.tidyWait = 1e9, "ok")`, "click=#aflReq", "wait=2300", "click=#aflReqX",
    `eval=(window.__rf = __deskFake.fs.readFile, setInterval(() => { window.__went ||= __afl.gone().length > 0; }, 20), __deskFake.fs.readFile = async (p, ...a) => { const v = await __rf(p, ...a); if (p.includes(${U(0)}) && !window.__lateMsg) { window.__lateMsg = 1; setTimeout(() => { const o = JSON.parse(v); o.messages.push({ id: "b9", from: "agent", text: "One more thing.", at: new Date(Date.now() - 9e5).toISOString() }); __mem[p] = JSON.stringify(o); __afl.tidyWait = 100; }, 300); } return v; }, "ok")`, "wait=9500",
    check(N.tLate, `window.__lateMsg === 1 && !window.__went && __afl.sent().length === 4 && !${I("aflRep")}.hidden`), "click=#aflRepOk", "wait=3000", `eval=(window.__g1 = __afl.gone().length, "ok")`, said(U(0), "And a last one.", 10), "wait=6500",
    check(N.tBack, `__g1 === 1 && __afl.gone().length === 0 && !${I("aflRep")}.hidden`)]),
  (brk) => desk(write(withEmbed(QPAGE(), brk)), [...four, `eval=(__afl.sendNow(), "ok")`, "wait=900", `eval=(sessionStorage.d0 = ${U(0)}, sessionStorage.d1 = ${U(1)}, "ok")`, "click=#aflReq", "wait=100", openRow(0), "wait=50", "click=#aflCvDel", "wait=100", "reload", "wait=400", "click=#aflReq", "wait=100", `eval=(__afl.undoWait = 500, document.querySelector('[data-uid="' + sessionStorage.d1 + '"] .afl-open').click(), "ok")`, "wait=50", "click=#aflCvDel", "wait=2500",
    check(N.dTwo, `[sessionStorage.d0, sessionStorage.d1].every((u) => JSON.parse(localStorage.getItem(${KY2("dead")})).includes(u)) && JSON.parse(__mem["${QD}/.kit/threads/" + sessionStorage.d0 + ".json"]).messages[0].text.startsWith("The person deleted")`)]),
  (brk) => desk(write(withEmbed(QPAGE(), brk)), [...four, "click=#aflReq", "wait=100", `eval=(__afl.undoWait = 600, document.querySelector("#aflList .afl-ck input").click(), "ok")`, "wait=50", "click=#aflDelSel", "wait=50", `eval=(window.__f0 = document.activeElement.id, "ok")`, "wait=1200", check(N.fUndo, `__f0 === "aflUndo" && ${I("aflUndo")}.hidden && ${inReq}`),
    `eval=(${I("aflNow")}.focus(), "ok")`, "key=Enter", "wait=1500", check(N.fSend, `__afl.sent().length === 3 && ${inReq}`), "key=Escape", check(N.fEsc, `${I("aflReqPop")}.hidden && document.activeElement.id === "aflReq"`)]),
  (brk) => desk(write(withEmbed(QPAGE(), brk)), [...four, `eval=(window.__x = __afl.queue()[0].uid, localStorage.setItem(${KY2("queue")}.replace(/queue$/, "dead"), JSON.stringify([__x])), "ok")`, "click=#aflPoint", "click=#lead", "type=#aflText::Note 5", "click=#aflGo", "wait=300",
    check(N.oEdit, `(() => { const q = JSON.parse(localStorage.getItem(${KY2("queue")})).map((x) => x.uid); return q.length === 4 && !q.includes(__x); })()`),
    `eval=(localStorage.setItem(${KY2("queue")}.replace(/queue$/, "trash"), JSON.stringify({ items: [{ x: { uid: "far-1", text: "Far" }, l: "sent", run: true }], until: Date.now() + 9000, win: "another" })), "ok")`, "click=#aflReq", "wait=100", `eval=(document.querySelector("#aflList .afl-open").click(), "ok")`, "wait=50", "click=#aflCvDel", "wait=900",
    check(N.dOther, `!JSON.parse(localStorage.getItem(${KY2("dead")})).includes("far-1") && !__mem["${QD}/.kit/threads/far-1.json"]`)]),
  // 35: a note that is gone does not go out; Answered is not an end
  (brk) => desk(write(withEmbed(QPAGE(), brk)), [...four, `eval=(window.__x = __afl.queue()[0].uid, localStorage.setItem(${KY2("queue")}.replace(/queue$/, "dead"), JSON.stringify([__x])), __afl.sendNow(), "ok")`, "wait=900",
    check(N.xDrop, `__bg.length === 1 && !__bg[0].includes(__x) && __afl.sent().length === 3 && __afl.queue().length === 0`),
    ledger(row(0, "WORKING"), row(1, "DONE abc")), "wait=2600", `eval=(__afl.undoWait = 2500, "ok")`, "click=#aflReq", "wait=100", openRow(0), "wait=50", "click=#aflCvDel", "wait=200", ledger(row(0, "DONE abc"), row(1, "DONE abc")), "wait=4000",
    check(N.xEnd, `__afl.sent().length === 2 && !__mem["${QD}/.kit/threads/" + ${U(0)} + ".json"]`),
    openRow(1), "wait=50", "type=#aflCvIn::Why there?", "key=Enter", "wait=900", said(U(1), "It is out of the wind.", 1), "wait=6500", `eval=(window.__a1 = ${I("aflCvSt")}.querySelector(".afl-st").dataset.st, "ok")`, "click=#aflCvClr", "wait=100", `eval=(window.__a2 = __afl.gone().length, "ok")`, "click=#aflReqX", "wait=3000",
    said(U(1), "I also moved the lamp.", 2), "wait=6500", "click=#aflReq", "wait=200", `eval=(document.querySelector('[data-uid="' + ${U(1)} + '"] .afl-open')?.click(), "ok")`, "wait=100",
    check(N.xBack, `__a1 === "answered" && __a2 === 1 && __afl.gone().length === 0 && ${I("aflCvSt")}.querySelector(".afl-st")?.dataset.st === "answered"`),
    `eval=(${I("aflCvDel")}.click(), "ok")`, "wait=4000", check(N.xStop, `${msgs(1)}.at(-1).text.startsWith("The person deleted")`)]),
  // 36: Clear and the unread mark; a full storage
  (brk) => desk(write(withEmbed(QPAGE(), brk)), [...four, `eval=(__afl.sendNow(), "ok")`, "wait=900", ledger(row(0, "DONE abc")), said(U(0), "Blue now."), "wait=6500", "click=#aflReq", "wait=100", `eval=(window.__u1 = ${I("aflNeed")}.textContent, "ok")`, "click=#aflClr", "wait=100", `eval=(window.__u2 = __afl.gone().length + "" + ${I("aflNeed")}.hidden, "ok")`, "click=#aflUndo", "wait=200",
    check(N.xUnread, `[__u1, __u2, ${I("aflNeed")}.textContent].join("|") === "1|1true|1" && !(localStorage.getItem(${KY2("queue")}.replace(/queue$/, "read")) || "").includes(${U(0)})`), "click=#aflReqX", "click=#aflRepOk",
    `eval=(window.__t = 0, new MutationObserver(() => { if (${I("aflSay")}.textContent === "✖ Your browser could not save this. Send it before you close the page.") __t++; }).observe(${I("aflSay")}, { childList: true }), window.__si = Storage.prototype.setItem, Storage.prototype.setItem = function (k, v) { if (k.endsWith(":queue")) throw new DOMException("full", "QuotaExceededError"); return __si.call(this, k, v); }, "ok")`,
    "click=#aflPoint", "click=#lead", "type=#aflText::Note 5", "click=#aflGo", "wait=300", `eval=(window.__t1 = __t, "ok")`, "click=#aflPoint", "click=#second", "type=#aflText::Note 6", "click=#aflGo", "wait=300", check(N.xFull, `__t1 === 1 && __t === 1 && __afl.queue().length === 2`)]),
  // 37: Undo after a request came back; Send all after a pick that waits
  (brk) => [...desk(write(withEmbed(QPAGE(), brk)), [...four, `eval=(__afl.sendNow(), "ok")`, "wait=900", ledger(row(0, "DONE abc")), "wait=2600", `eval=(__afl.undoWait = 30000, "ok")`, "click=#aflReq", "wait=100", openRow(0), "wait=50", "type=#aflCvIn::Why?", "key=Enter", "wait=900", said(U(0), "For the wind.", 1), "wait=6500", "click=#aflCvClr", "wait=100", `eval=(window.__a2 = __afl.gone().length, "ok")`, said(U(0), "One more thing.", 2), "wait=6500",
      `eval=(window.__a3 = __afl.sent().length, "ok")`, "click=#aflUndo", "wait=200", check(N.xTwice, `__a2 === 1 && __a3 === 4 && __afl.sent().length === 4 && new Set(__afl.sent().map((x) => x.uid)).size === 4 && !__afl.gone().length`)]),
    ...desk(write(withEmbed(QPAGE(AIS()), brk)), [`eval=(__afl.sendWait = 90000, __afl.busyWait = 500, __afl.lostAfter = 100000, "ok")`, "click=#aflFab", "click=#aflSet", "wait=300", "click=#aflWho", "wait=400", "click=[data-k=rd-gemini]", "wait=200", "click=#aflWhoBk", "wait=50", "click=#aflSetX",
      ...["#lead", "#second", "#title"].flatMap((p, i) => ["click=#aflPoint", "click=" + p, "type=#aflText::Note " + (i + 1), "click=#aflGo", "wait=150", ...(i ? [] : [`eval=(__afl.sendNow(), "ok")`, "wait=600"])]),
      "click=#aflReq", "wait=100", `eval=(document.querySelector("#aflList .afl-ck input").click(), "ok")`, "wait=50", "click=#aflSendSel", "wait=700", `eval=(window.__s1 = __ai.starts.length + "|" + __afl.queue().length, __ai.alive = false, "ok")`, "click=#aflNow", "wait=900",
      check(N.xAll, `__s1 === "1|2" && __ai.starts.length === 2 && __afl.queue().length === 0 && ["Note 2", "Note 3"].every((t) => __ai.starts[1].argv[3].includes(t))`)])],
  // 38: one reply, typed in two places
  (brk) => desk(write(withEmbed(QPAGE(), brk)), [...four, `eval=(__afl.sendNow(), "ok")`, "wait=900", said(U(0), "Which way?"), "wait=6500", `eval=(localStorage.setItem("fake.threadDelay", "60000"), "ok")`, "wait=6200", "type=#aflRepIn::abc", "click=#aflReq", "wait=100", openRow(0), "wait=200", "type=#aflCvIn:: def", "click=#aflBack", "wait=100", "click=#aflReqX", `eval=(localStorage.setItem("fake.threadDelay", "0"), "ok")`, "wait=200", "click=#aflRepGo", "wait=900", `eval=(window.__r1 = ${I("aflRepIn")}.value, "ok")`, "click=#aflReq", "wait=100", openRow(0), "wait=100",
    check(N.xTwin, `${mineIn(0)} === "abc def" && __r1 === "" && ${I("aflCvIn")}.value === ""`),
    `eval=(${I("aflCvIn")}.value = "y".repeat(1001), ${I("aflCvIn")}.dispatchEvent(new Event("input")), "ok")`, "click=#aflCvGo", "wait=900", check(N.xLong, `${mineIn(0)} === "abc def" && ${I("aflCvIn")}.value.length === 1001 && ${I("aflCvErr")}.textContent.startsWith("✖ The reply is over")`)]),
  // 39: a pressed send that waits for the other AI
  (brk) => desk(write(withEmbed(QPAGE(AIS()), brk)), [`eval=(localStorage.setItem("kit.sendAfter", "0"), __afl.busyWait = 1000, __afl.lostAfter = 100000, "ok")`, "click=#aflFab", "click=#aflSet", "wait=300", "click=#aflWho", "wait=400", "click=[data-k=rd-gemini]", "wait=200", "click=#aflWhoBk", "wait=50", "click=#aflSetX",
    ...["#lead", "#second"].flatMap((p, i) => ["click=#aflPoint", "click=" + p, "type=#aflText::Note " + (i + 1), "click=#aflGo", "wait=150", "click=#aflReq", "wait=100", "click=#aflNow", "wait=700", "click=#aflReqX", "wait=100"]),
    `eval=(window.__s1 = __ai.starts.length + "|" + __afl.queue().length, "ok")`, "click=#aflPoint", "click=#title", "type=#aflText::Blue door", "click=#aflGo", "wait=1500", `eval=(window.__s2 = __ai.starts.length + "|" + __afl.queue().length, __ai.alive = false, "ok")`, "wait=3500",
    check(N.xBusy, `__s1 === "1|1" && __s2 === "1|2" && __ai.starts.length === 2 && __ai.starts[1].argv[3].includes("Note 2") && !__ai.starts[1].argv[3].includes("Blue door") && __afl.queue().length === 1`)]),
  // 40: two pressed sends that wait, a note that comes during a send, and a reload
  (brk) => desk(write(withEmbed(QPAGE(AIS()), brk)), [`eval=(localStorage.setItem("kit.sendAfter", "0"), __afl.busyWait = 90000, __afl.lostAfter = 100000, "ok")`, "click=#aflFab", "click=#aflSet", "wait=300", "click=#aflWho", "wait=400", "click=[data-k=rd-gemini]", "wait=200", "click=#aflWhoBk", "wait=50", "click=#aflSetX",
    "click=#aflPoint", "click=#lead", "type=#aflText::Note 1", "click=#aflGo", "wait=150", "click=#aflReq", "wait=100", "click=#aflNow", "wait=700", "click=#aflReqX",
    "click=#aflPoint", "click=#second", "type=#aflText::Note 2", "click=#aflGo", "wait=150", "click=#aflReq", "wait=100", `eval=(${I("aflNow")}.click(), __afl.queue().push({ ...__afl.queue()[0], uid: "late-3", text: "Note 3", go: undefined }), "ok")`, "wait=700", "click=#aflReqX",
    "click=#aflPoint", "click=#title", "type=#aflText::Note 4", "click=#aflGo", "wait=150", "click=#aflReq", "wait=100", `eval=([...document.querySelectorAll("#aflList [data-uid]")].find((r) => r.textContent.includes("Note 4")).querySelector(".afl-ck input").click(), "ok")`, "click=#aflSendSel", "wait=700", "click=#aflReqX",
    `eval=(sessionStorage.k1 = __ai.starts.length + "|" + __afl.queue().length, "ok")`, "reload", "wait=12000",
    check(N.xKeep, `(() => { const went = [...__ai.starts.map((s) => s.argv.join(" ")), ...__bg].join(" "); return sessionStorage.k1 === "1|3" && went.includes("Note 2") && went.includes("Note 4") && !went.includes("late-3") && __afl.queue().map((x) => x.text).join() === "Note 3"; })()`)]),
);
RUNS.push( // 41: the reply card keeps its place
  (brk) => desk(write(withEmbed(QPAGE(), brk)), [...four, `eval=(__afl.sendNow(), "ok")`, "wait=900", said(U(0), "Ok."), "wait=6500", `eval=(window.__y = ${I("aflRepOk")}.getBoundingClientRect().top, "ok")`, "click=#aflRepOk", said(U(1), "Word ".repeat(200)), "wait=6500",
    check(N.xStill, `(() => { const b = ${I("aflRepMsgs")}, m = b.lastElementChild; return __y > 0 && ${I("aflRep")}.dataset.uid === ${U(1)} && ${I("aflRepOk")}.getBoundingClientRect().top === __y && b.scrollHeight > b.clientHeight && m.getBoundingClientRect().top >= b.getBoundingClientRect().top; })()`),
    `eval=(${I("aflRepMsgs")}.scrollTop = 90, "ok")`, said(U(0), "Thanks", 2, "person"), "wait=6500", `eval=(window.__s = ${I("aflRepMsgs")}.scrollTop, "ok")`,
    "click=#aflReq", "wait=100", said(U(1), "Second ".repeat(200), 2), "wait=6500", "click=#aflReq", "wait=300",
    check(N.xReads, `(() => { const b = ${I("aflRepMsgs")}, d = b.lastElementChild.getBoundingClientRect().top - b.getBoundingClientRect().top; return __s === 90 && b.clientHeight > 0 && b.lastElementChild.textContent.includes("Second") && d >= 0 && d < 40; })()`)]),
);
// Each break damages one place in the block; the check on the right must then fail. [old, new, check name, runs to repeat]
const BREAKS = [
  ["height:min(calc(280px*var(--ks)),calc(100vh - 80px));display:flex", "max-height:min(60vh,calc(100vh - 80px));display:flex", N.xStill, [41]],
  ["box.scrollTop = end.offsetTop - box.offsetTop - 10;", "box.scrollTop = box.scrollHeight;", N.xStill, [41]],
  ["if (k === repKey) return;", "", N.xReads, [41]],
  ["new ResizeObserver(repTop)", "new ResizeObserver(() => {})", N.xReads, [41]],
  ["sent = [...sent.filter((x) => !xs.includes(x)), ...xs];", "sent.push(...xs);", N.xTwice, [37]],
  ["drafts.set(uidOf(), inp.value); showDraft(uidOf()); }", "drafts.set(uidOf(), inp.value); }", N.xTwin, [38]],
  ["if (due && !waitMs() && !pressed().length) due = 0;", "if (due && !waitMs()) due = 0;", N.xBusy, [39]],
  ["if (!auto) for (const x of q) x.go = true;", "", N.xBusy, [39]],
  ["if (!auto) for (const x of q) x.go = true;", "for (const x of queue) delete x.go; for (const x of q) x.go = true;", N.xKeep, [40]],
  ["if (text.length > 1000) {", "if (false) {", N.xLong, [38]],
  ["async function sendAll(pick, auto) {", "async function sendAll(pick = pressed().length ? pressed() : undefined, auto) {", N.xAll, [37]],
  ["  dropDead(); if (pick", "  if (pick", N.xDrop, [35]],
  ["if (r && ENDS.includes(r.st) && r.raw !== x.base) return; // it ended", "// it ended", N.xEnd, [35]],
  ["x.end = rows[x.uid].st; x.auto = Date.now(); }", "x.end = rows[x.uid].st; }", N.xBack, [35]],
  ["if (x.words) { x.done = false; x.end = null; }", "", N.xBack, [35]],
  ['(!fin(x) || kindOf(x) === "answered")', "!fin(x)", N.xStop, [35]],
  ["r.raw !== x.base) return; // it ended", "true) return; // it ended", N.xStop, [35]],
  [".filter((k) => !un.includes(k))", "", N.xUnread, [36]],
  ["if (!saidFull && [", "if ([", N.xFull, [36]],
  ["saidFull = true; setTimeout(() => say(", "saidFull = true; void (() => say(", N.xFull, [36]],
  // 0.29 breaks: shared Settings (the last run)
  ['for (const k of ks) d[k] = get(k);', 'for (const k of ks) void k;', SN.write, [27]],
  ['const SHK = { pointKey: "kit.pointKey" };', 'const SHK = new Proxy({}, { get: (o, k) => "kit." + String(k) });', SN.only, [27]],
  ['if (ch) cb();', 'if (ch) void 0;', SN.pull, [27]],
  ['  if (SH.get("kit.pointKey") == null && typeof old("pointKey") === "string") SH.set("kit.pointKey", JSON.stringify(old("pointKey")));', '', SN.carry, [27]],
  // 0.28 breaks: the Point key (the run before the last)
  ['ev.preventDefault(); if (ROOT.dataset.open !== "1") setOpen(true, true); setPointing(!pointing);', "ev.preventDefault(); setPointing(!pointing);", KY.opens, [26]],
  ["|| PK.of(ev) !== pointKey() ||", "|| !PK.of(ev) ||", KY.other, [26]],
  ['$("aflPk").onclick = () => { pkRec = !pkRec; pkPaint(); };', '$("aflPk").onclick = () => {};', KY.set, [26]],
  ['if (ROOT.dataset.open !== "1") setOpen(true, true); setPointing(!pointing);', 'if (ROOT.dataset.open !== "1") setOpen(true, true);', KY.on, [26]],
  ['save("pointKey", k); return pkPaint', 'return pkPaint', KY.use, [26]],
  ['save("pointKey", ""); pkRec = false;', 'pkRec = false;', KY.reset, [26]],
  ['|| PK.norm(ROOT.dataset.pointKey) ||', '||', KY.base, [26]],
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
  ['#aflKit .afl-box{position:fixed;z-index:4;', '#aflKit .afl-box{position:fixed;', N.front, [1]],
  ['$("aflCancel").onclick = () => { $("aflBox").hidden = true; clearGroup(); };', '$("aflCancel").onclick = () => { $("aflBox").hidden = true; };', N.go, [1]],
  ['return (route = "desktop");', 'return (route = "none");', N.queued, [2]],
  ["if (due && !sending && route === \"desktop\" && Date.now() >= due) sendDue();", "", N.auto, [2]],
  ["const r = await run(CLAUDE, [\"--bg\", \"-n\", WORKER(), first || brief(q)], DIR)", "const r = await run(CLAUDE, [\"--bg\", \"-n\", WORKER(), first || brief(q)], \"~/\")", N.auto + " (the folder)", [2]],
  ["const noteLine = (x) => `Note ${x.uid}:", "const noteLine = (x) => `Note ${x.at}:", N.auto + " (the id)", [2]],
  ["await D.fs.rename(f + \".page.tmp\", f); nwFailed = false;", "nwFailed = false;", N.file, [2]],
  ["const r = rows[x.uid]; if (x.via", "const r = Object.values(rows)[0]; if (x.via", N.notDone, [2]],
  ["x.done = true; x.end = hit = r.st;", "", N.done, [2]],
  ['$("aflErr").textContent = "✖ Not sent: " + String(e.message || e)', '$("aflErr").textContent = "Sent"', N.fail, [2]],
  ["let p; try { p = C.openComposer({ element: es[0] });", "let p; try { p = C.openComposer({ element: es[0], text: \"x\" });", N.comp, [3]],
  ["if (!opened) { $(\"aflBoxErr\").hidden = false;", "if (false) { $(\"aflBoxErr\").hidden = false;", N.compNo, [3]],
  ['route = C && typeof C.openComposer === "function" ? "composer" : C && typeof C.sendToClaude === "function" && typeof C.canSendToClaude === "function" ? "comments" : "none";', 'route = C && typeof C.sendToClaude === "function" && typeof C.canSendToClaude === "function" ? "comments" : C && typeof C.openComposer === "function" ? "composer" : "none";', N.fullComp, [3]],
  ["if (ev.shiftKey) { if (i >= 0)", "if (false) { if (i >= 0)", N.shift, [4]],
  ["if (group.length && !ev.shiftKey) openBox(ev.clientX, ev.clientY);", "", N.dragOut, [4]],
  ["[[0, 0], [.5, 0], [1, 0], [1, .5], [1, 1], [.5, 1], [0, 1], [0, .5]]", "[[0, 0], [1, 0], [1, 1], [0, 1]]", N.dragOut + " (handles)", [4]],
  ['if (!found.length) say(', 'if (false) say(', N.dragEmpty, [4]],
  ['setLookTheme(b.dataset.th); paintLook();', "paintLook();", N.dark, [5]],
  // who does the work
  ['if (who !== "claude") return startOther(who, q, only);', "", N.wUse, [23]],
  ['for (const x of q) await setRow(x, "WORKING");', "", N.wUse, [23]],
  ['  if (await otherRuns()) throw busy(ranBy(), who);\n  if (await claudeRuns())', "  if (await claudeRuns())", N.wHold, [23]],
  ["if (e.busy) { owe(uid, text);", "if (e.busy) {", N.wOwed, [23]],
  ['=== byOf(first);', '=== byOf(first) || true;', N.wMine, [24]],
  ['{ await setRow(x, "FAILED"); say(`✖ ${agm(x.by)}', "{ say(`✖ ${agm(x.by)}", N.wLost, [23]],
  ['telling++; return', 'setTimeout(() => { telling = 0; }); telling++; return', N.wSlow, [24]],
  ['&& !moved(x) && Date', '&& Date', N.wLast, [24]],
  ['const who = again ? agent : byOf(x);', 'const who = byOf(x);', N.wAgain, [24]],
  ['for (const x of go) x.pub = Date.now();', "", N.wPub, [24]],
  ['ran && !first && !only ? brief(q) : words', 'words', N.wNext, [24]],
  ['if (c && ran?.pid === n && ran.at) return c.startsWith(ran.at);', '', N.wHold, [23]],
  ['x.told = Date.now(); persist(); // an open', 'x.told = Date.now(); x.pub = 0; persist(); // an open', N.wTwice, [24]],
  ['for (const x of stuck) { await setRow(x, "FAILED");', "for (const x of stuck) {", N.wStuck, [24]],
  ['const LINK_TEXT = `Link an', 'const LINK_TEXT = `Link  an', N.wText, [25]],
  ['&& a.start[0][0] === "/"', "", N.wSelf, [25]],
  ['await D.fs.readFile(f, "utf8").catch(() => "") : out;', "word : out;", N.wFail, [25]],
  ['finally { if (me.stop) return;', 'finally {', N.wFail, [25]],
  ['if (!got.includes(word)) why =', "if (true) why =", N.wCheck, [25]],
  ['same = o && o.cmd === cmdOf(k)', "same = !!o", N.wCmd, [25]],
  ['  if (await claudeRuns()) throw busy("claude", who);\n', "", N.wTurn, [25]],
  ['if (WHO[who]?.st !== "in") throw', "if (false) throw", N.wGone, [25]],
  ['isOther(k) && RINGS ? "no" : ', "", N.wNo, [25]],
  ['if (!aiOf(k).tested) {', "if (false) {", N.wList, [25]],
  ['pkRec = false; paintLook(); pkPaint(); setPaint(); drawPins(); };', 'pkRec = false; useAi("claude"); paintLook(); pkPaint(); setPaint(); drawPins(); };', N.wKeys, [23]],
  ['{ due = 0; ready = true; }', '{ due = 0; sendComments(false); }', N.ready, [7]],
  ["sendComments(false, ap); return; // this click", 'say("◐ Note waits."); return; // this click', N.boxSend, [6]],
  ["const ap = route === \"comments\" ? anchorNow(popTarget) : null;", "const ap = null;", N.boxSend + " (anchor)", [6]],
  ['#aflKit .afl-chip[data-st="good"] b{color:var(--accent)}', '', N.batch, [7]],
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
  ['e.append(i, el("span", null, text)); return e;', 'e.append(i); e.insertAdjacentHTML("beforeend", text); return e;', N.thrXss, [15]],
  ["...cur, { id, from: \"person\"", "{ id, from: \"person\"", N.thrReply, [15]],
  ["#aflKit:has(.afl-pop:not([hidden])) .afl-rep{display:none}", "", N.clrTop, [16]],
  ['w.startsWith("FAIL") ? "FAILED" :', "", N.clrEnds, [16]],
  ['(x.done && (x.end || "DONE") === r.st)) continue;', "x.done) continue;", N.clrEnds, [16]],
  ["sent = sent.filter((x) => !xs.includes(x)); gone.push(...xs); for", "gone.push(...xs); for", N.clrGone, [16]],
  ["gone = gone.filter((x) => !xs.includes(x)); for (const x of xs) { wake(x); x.keep = true; } sent = [...sent.filter((x) => !xs.includes(x)), ...xs];", "", N.clrNone, [16]],
  ["sel = new Set(on ? v.map((x) => x.uid) : []);", "sel = new Set(on ? v.slice(1).map((x) => x.uid) : []);", N.qAll, [17]],
  ["held = false; sel.clear(); sendAll(q); };", "held = false; sel.clear(); sendAll(); };", N.qSend, [17]],
  ['(!$("aflReqPop").hidden || (sendAfter()', '(false || (sendAfter()', N.qPause, [17]],
  ['(sendAfter() !== "" && (!waitMs()', '(false && (!waitMs()', N.qPause, [17]],
  ['(l === "queue" ? queue : l === "sent" ? sent : l === "gone" ? gone : old).push(x);', "", N.qDel, [17]],
  ["if (run) tellStop(x", "if (false) tellStop(x", N.qStop, [17]],
  ["for (const { x } of t.items) dead.add(x.uid);", "", N.qStop, [17]],
  ["if (!ids.includes(x.uid)) return; }", "}", N.qQuiet, [17]],
  ["if (queue.length) arm(); lateTrash();", "if (queue.length) arm();", N.qTrash, [17]],
  ["&& on && $(id).hidden) loadOld();", "&& false) loadOld();", N.qOld, [19]],
  ["x.re = Date.now(); x.base = base;", 'x.re = Date.now(); x.base = "";', N.qAgain, [19]],
  ["if (r.raw === x.base ||", "if (x.re ||", N.qAnew, [19]],
  ['m && m.from === "agent") return "answered";', 'false) return "answered";', N.qWords, [19]],
  ["...[...gone, ...sent].filter", "...sent.filter", N.qFile, [19]],
  ["popTarget = targetOf(group.map((g) => g.el)); boxHead(popTarget.els);", "", N.qMore, [19]],
  ["queue = queue.filter((q) => q !== t.edit); sent", "sent", N.qEdit, [19]],
  ['uid = !popsOn() ? "" : stay', "uid = stay", N.qPops, [19]],
  ['/\\?\\s*$/.test(m.text)) ? "asks"', 'false) ? "asks"', N.qAsk, [19]],
  ["queue.filter((x) => !x.hold && waitMs())", "queue", N.qHeld, [17]],
  ['if (!$("aflReqPop").hidden) $("aflUndo").focus();', "", N.qFocus, [17]],
  ["Math.max(0, (t.until || 0) - Date.now()) + 1000", "0", N.qLate, [17]],
  ["if (sending) return; dropDead(); const q", "dropDead(); const q", N.qOnce, [18]],
  ["if (queue.includes(x)) sent.push(x); else if (d)", "sent.push(x); if (d)", N.qOnce, [18]],
  ["tellStop(t.edit, w);", "tellStop(t.edit, true);", N.qSwap, [18]],
  ['|| !outsOn()) return;', ") return;", N.qOut, [21]],
  ['SH.set("kit.outlines", "1"); save(', "save(", N.qOut, [21]],
  ['s !== "idle" && s !== "busy" && w.state', "w.state", N.qIdle, [21]],
  ['return s === "waiting" || (', "return (false && s) || (false && ", N.qAsks, [21]],
  ["    tidy();\n", "", N.qTidy, [22]],
  ['x.seen && !x.keep && x.done && kindOf(x) === "done" && !unread(x.uid).length', '!x.keep && x.done', N.qTidy, [22]],
  ['if (!$("aflReqPop").hidden) {\n    const L', 'if (false) {\n    const L', N.qTidyOpen, [22]],
  ["for (const x of xs) { wake(x); x.keep = true; } gone = gone", "gone = gone", N.qKeep, [22]],
  ["uid = !popsOn() ? \"\" : stay ? shown : ", 'uid = !popsOn() ? "" : ', N.dCard, [28]],
  ["const text = inp.value, uid = uidOf(); if (!text.trim() || !uid) return;", "const text = inp.value, uid = uidOf(); if (!text.trim() || !uid || window.__one) return; window.__one = 1; setTimeout(() => { window.__one = 0; }, 3000);", N.dTalk, [28]],
  ['drafts.set(uid, [text, drafts.get(uid)].filter(Boolean).join(" ")); showDraft(uid); }', "}", N.dFail, [28]],
  ["if (due && !waitMs()) due = 0;", "", N.wOther, [29]],
  ["if (queue.length && !held) arm(); notesDirty(); } waitWas", "if (queue.length && !held) arm(); } waitWas", N.wFile, [29]],
  ["if (queue.length && !held) arm(); notesDirty(); } waitWas", "notesDirty(); } waitWas", N.wDef, [29]],
  ["...l.filter((x) => !dead.has(x.uid)), ...o]);", "...l.filter((x) => !dead.has(x.uid))]);", N.oAdd, [30]],
  ["[...l.filter((x) => !dead.has(x.uid)), ...o]", "[...l, ...o]", N.oEdit, [34]],
  ["savedTrash()?.win === WIN", "savedTrash()", N.dOther, [34]],
  ["x = q.height && q.top < L.bottom - 8 && q.bottom > L.top + 8 ?", "x = true ?", N.tRow, [30]],
  ["sent.includes(x) && x.seen && !x.keep", 'sent.includes(x) && (x.seen || (threads[x.uid] || []).some((m) => m.from === "agent")) && !x.keep', N.tOld, [31]],
  ["if (m.length) threads[x.uid] = m; }\n      xs", "}\n      xs", N.tLate, [31]],
  ["if (back.length) {", "if (false) {", N.tBack, [31]],
  ["if (!trash && savedTrash()?.win === WIN) trash = savedTrash(); flushTrash();", "flushTrash();", N.dTwo, [32]],
  ["if (!was || $(\"aflReqPop\").hidden) return;", "return;", N.fUndo, [33]],
  ["(f.disabled || !f.getClientRects().length)", "false", N.fSend, [33]],
  ["if (b) $(b[1]).focus(); }", "}", N.fEsc, [33]],
  ["textarea,select){all:revert}", "textarea,select){}", N.qHost, [20]],
  ["height:min(556px,calc(100vh - 80px))", "height:620px;max-height:none", N.qFit, [20]],
  ['$("aflRepOk").onclick = () => { const uid = $("aflRep").dataset.uid; markRead(uid);', '$("aflRepOk").onclick = () => { const uid = $("aflRep").dataset.uid;', N.thrGot, [15]],
];
const failsOf = (lines) => lines.filter((l) => l.startsWith("✖")).map((l) => l.replace(/^✖ (FAIL )?/, ""));
const SHOTS = process.env.SHOTS;
let code = 0;
try {
  if (BREAK) {
    const [pi, pn] = (process.env.BREAK_PART || "1/1").split("/").map(Number); // BREAK_PART=2/4 runs the second quarter, so that four runs can go side by side
    for (const b of BREAKS.filter((x, i) => i % pn === pi - 1).filter((x) => !process.env.BREAK_ONLY || new RegExp(process.env.BREAK_ONLY).test(x[2]))) { // BREAK_ONLY (a regex on the check name) runs a part of the breaks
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
