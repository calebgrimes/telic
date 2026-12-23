// queue_steps.mjs: the checks of the request queue that the app page and Site Review share. Both click suites import it.
export const WAIT_NAMES = {
  asks: "a worker with the live status waiting gets nothing typed in, and the note stays",
  blind: "a blocked worker whose live status cannot be read gets nothing typed in",
  idle: "a blocked worker whose live status is idle (it ended its turn) gets the notes",
  file: "with no status in agents --json, the session file says idle and the notes go",
};
// c: name (the worker's name, as JS), send (sends the waiting notes, as JS), left (the number of waiting notes, as JS), add (steps that add one note; one waits already).
export function waitSteps(check, c) {
  const go = (w, sess, wait) => [`eval=(window.__p0 = __ptySpawns, window.__sess = ${sess}, window.__agents = [{ id: "f0f0f0f0", pid: 4242, name: ${c.name}, ...${w} }], ${c.send}, "ok")`, `wait=${wait}`];
  return [
    ...go(`{ state: "blocked", status: "waiting" }`, `"idle"`, 700), `eval=(window.__w1 = __ptySpawns - __p0, "ok")`, ...go(`{ state: "working", status: "waiting" }`, `"idle"`, 700),
    check(WAIT_NAMES.asks, `__w1 === 0 && __ptySpawns === __p0 && ${c.left} > 0`),
    ...go(`{ state: "blocked" }`, "null", 700), check(WAIT_NAMES.blind, `__ptySpawns === __p0 && ${c.left} > 0`),
    ...go(`{ state: "blocked", status: "idle" }`, "null", 4000), check(WAIT_NAMES.idle, `__ptySpawns === __p0 + 1 && ${c.left} === 0`),
    ...c.add, ...go(`{ state: "blocked" }`, `"idle"`, 4000), check(WAIT_NAMES.file, `__ptySpawns === __p0 + 1 && ${c.left} === 0`),
  ];
}
export const WAIT_BREAKS = [
  ['return s === "waiting" || ', "return ", WAIT_NAMES.asks],
  ['&& w.state === "blocked");', "&& false);", WAIT_NAMES.blind],
  ['(s !== "idle" && s !== "busy" &&', "(", WAIT_NAMES.idle],
  ["if (!s && Number.isInteger(w.pid))", "if (false)", WAIT_NAMES.file],
];

// ---- the ticket queue ----
export const Q_NAMES = {
  all: "select all picks every request in the view, and the buttons show what each action covers",
  pick: "Send sends only the picked requests to one worker, and the others wait",
  held: "the requests that were not picked stay out of notes.json, so the worker cannot collect them",
  focus: "after Delete the keyboard focus is on Undo",
  del: "Undo after Delete brings every request back to its place, and the worker hears nothing",
  stop: "when Undo is over, the worker gets a stop message for a request that it had, and an old row does not bring the request back",
  quiet: "a deleted request that the worker never had sends no stop message",
  late: "a reload does not end an Undo that is still open; the delete is finished later",
  pause: "with Send after on Only when I press Send, no request goes by itself and none is in notes.json",
  ends: "Done, Failed and Dropped each show their own shape and word, in blue, orange and gray",
  views: "each view shows its own requests, with the count on its tab",
  bulk: "Clear finished moves the finished requests to Cleared, says how many, and Undo brings them back",
  stuck: "a sent request with no answer for a long time can be cleared, and Bring back returns it",
  size: "a row shows its number and its size mark, and a collected request shows With Claude",
  once: "a second Send during a send starts nothing twice, and a request deleted while it goes out does not come back",
  swap: "Edit during a send: the worker hears that the old words are gone",
  old: "a finished row of changes.md that the page does not know is in Cleared, and opens with its messages",
  open: "an open row of changes.md that the page does not know stays in All",
  hidden: "a row that Clear finished hid in an older kit is in Cleared",
  again: "a reply on a cleared, done request opens it again: it stays With Claude while its old DONE row stands, and the worker hears the reply",
  anew: "that request is Done again only after its row moved",
  words: "an answer in words only, with the row not moved, shows Answered; the bulk Clear leaves it, and its own Clear takes it",
  file: "a cleared request stays in notes.json as done with its commit, so the reply tool knows it",
  edit: "Edit opens the comment box with the words, and Send makes a new note on the same part in place of the old one",
  text: "thread text with an img tag shows as text and makes no element",
  card: "a reply opens the reply card with its text, and the card waits while Requests is open",
  pops: "with Pop up replies off no card opens, and the number on Requests still shows the reply",
  ask: "a question that names a request shows Asks you, and its choices are in that conversation",
  askGo: "a choice in the conversation is written into the question file",
  askOwn: "a question that names no request is a row of its own that cannot be selected",
  find: "Show the part draws a thick outline on the part",
  set: "Send after and Pop up replies are saved under the shared keys, and Reset sets them back",
  lines: "Outlines off hides the outlines and numbers of the open requests at once and after a reload; Show the part still works",
  linesOn: "Outlines back on, or Reset, shows them again at once",
  tidy: "a Done request goes to Cleared by itself after the wait, only when its reply was read; Done with an unread reply, Failed and an unseen Done stay",
  tidyOpen: "nothing moves while Requests is open; a Done request that was in the open list goes after Requests closes",
  keep: "a Done request that was brought back stays in the list, also after Undo of a clear; a reply lets it go again",
  fit: "Requests, a conversation and Settings fit in the window",
  tips: "every control in Requests has a tooltip and a name",
};
// c: api ("__app" or "__review"), note (JS that adds a note: (uid, text, selector)), sels (three selectors in the page), box (the comment box ids: text, go), name (the worker's name, as JS), doc (JS for the document of the parts), pins and lines (their selectors), gear, reset.
export function queueRuns(check, c) {
  const n = (id) => `document.getElementById("${id}")`, L = `${c.api}.rq.lists()`, uids = (k) => `${L}.${k}.map((x) => x.uid).join()`, file = (f) => `${c.api}.rq.file(${JSON.stringify(f)})`;
  const js = (s) => `eval=(${s}, "ok")`, thr = (u) => `JSON.parse(__mem[${file(`threads/${u}.json`)}] || '{"messages":[]}').messages`, notes = `JSON.parse(__mem[${file("notes.json")}] || '{"notes":[]}').notes`;
  const quick = js(`(${c.api}.sendWait = 90000, window.__haiku = "")`), some = (k = 4) => [quick, js(Array.from({ length: k }, (_, i) => c.note(`n-${i + 1}`, `Note ${i + 1}`, c.sels[i % 3])).join(", ") + `, ${c.api}.rq.save()`), "wait=300"], put = (...a) => js(`(${c.note(...a)}, ${c.api}.rq.save())`);
  const box = (u) => `click=#rqList [data-uid="${u}"] .tq-ck input`, open = (u) => `click=#rqList [data-uid="${u}"] .tq-open`, tab = (k) => `click=#rqTabs [data-tab="${k}"]`, st = (u) => `document.querySelector('#rqList [data-uid="${u}"] .tq-st')?.dataset.st`;
  const rows = (...r) => js(`window.__ledger = "# L\\n\\n## Rows\\n| # | Request | Status | Where |\\n|---|---|---|---|\\n" + ${JSON.stringify(r.map((x) => `| ${x} |\n`).join(""))}`);
  const said = (u, text, k = 1) => js(`(() => { const f = ${file(`threads/${u}.json`)}, o = ${thr(u)}; __mem[f] = JSON.stringify({ note: "${u}", messages: [...o, { id: "b${k}", from: "agent", text: ${JSON.stringify(text)}, at: new Date().toISOString() }] }); })()`), poll = [js(`${c.api}.rq.poll()`), "wait=400"];
  const send = [js(`${c.send}`), "wait=1200"], cvSt = `${n("rqCvSt")}.querySelector(".tq-st").dataset.st`, listed = `[...document.querySelectorAll("#rqList .tq-row")].map((x) => x.dataset.uid).sort().join()`, live = js(`window.__agents = [{ id: "f0f0f0f0", pid: 4242, name: ${c.name}, state: "working", status: "busy" }]`);
  const fits = (id) => `(() => { const r = ${n(id)}.getBoundingClientRect(); return r.width > 0 && r.left >= 0 && r.top >= 0 && r.right <= innerWidth && r.bottom <= innerHeight; })()`, marks = `${c.doc}.querySelectorAll("${c.pins}, ${c.lines}").length`, gear = `click=#${c.gear}`;
  return [
    // 0: select, send some, hold, delete, undo, stop
    [...some(), js(`${c.api}.undoWait = 1500`), "click=#reqBtn", "wait=300", "click=#rqAll", "wait=100",
      check(Q_NAMES.all, `${n("rqNsel")}.textContent === "4 selected" && ${n("rqSendSel")}.textContent === "Send 4" && ${n("rqClrSel")}.hidden && !${n("rqDelSel")}.hidden && document.querySelectorAll("#rqList input:checked").length === 4`),
      "click=#rqAll", box("n-3"), "wait=100", "click=#rqSendSel", "wait=1200",
      check(Q_NAMES.pick, `${uids("sent")} === "n-3" && ${uids("queue")} === "n-1,n-2,n-4" && __bg.length === 1 && __bg[0].includes("Note 3") && !__bg[0].includes("Note 1") && !${n("reqPop")}.hidden`),
      "wait=600", check(Q_NAMES.held, `${notes}.map((x) => x.id).join() === "n-3"`),
      box("n-3"), box("n-4"), "wait=100", "click=#rqDelSel", "wait=150", js(`window.__d1 = ${uids("sent")} + "|" + ${uids("queue")} + "|" + ${n("rqRes")}.textContent`), check(Q_NAMES.focus, `document.activeElement.id === "rqUndo"`), "click=#rqUndo", "wait=2000",
      check(Q_NAMES.del, `__d1 === "|n-1,n-2|Deleted 2" && ${uids("sent")} === "n-3" && ${L}.queue.length === 3 && ${thr("n-3")}.length === 0`),
      live, box("n-3"), box("n-4"), "wait=100", "click=#rqDelSel", "wait=6000",
      check(Q_NAMES.quiet, `${thr("n-4")}.length === 0 && !__pty.join("").includes("n-4")`),
      rows("n-3 | Note 3 | DROPPED | "), "click=#rqX", "click=#reqBtn", "wait=400", tab("cleared"), "wait=100",
      check(Q_NAMES.stop, `(() => { const m = ${thr("n-3")}; return m.length === 1 && m[0].from === "person" && m[0].text.startsWith("The person deleted this request") && __pty.join("").includes("n-3") && __bg.length === 1 && !document.querySelector("#rqList .tq-row"); })()`),
      tab("all"), js(`${c.api}.undoWait = 6000`), box("n-1"), "wait=100", "click=#rqDelSel", "wait=100", "reload", "wait=600", js(`window.__t1 = Object.entries(localStorage).some(([k, v]) => k.endsWith("trash") && v.includes("n-1"))`), "wait=6500",
      check(Q_NAMES.late, `__t1 && ${uids("queue")} === "n-2" && !Object.entries(localStorage).some(([k, v]) => k.endsWith("trash") && v.includes("n-1"))`),
      gear, "wait=200", put("n-5", "Note 5", c.sels[0]), js(`(${c.api}.sendWait = 300, window.__haiku = "", ((e) => { e.value = "0"; e.dispatchEvent(new Event("change")); })(${n("rqWait")}))`), "key=Escape", "wait=1800",
      check(Q_NAMES.pause, `${L}.queue.length === 2 && !__bg.length && ${notes}.every((x) => x.status !== "waiting")`)],
    // 1: what happened, the views, Clear, stuck, the size mark
    [...some(), js(`window.__haiku = '{"notes":[{"n":1,"size":"large"},{"n":2,"size":"small"},{"n":3,"size":"small"},{"n":4,"size":"small"}],"groups":[[1],[2],[3],[4]]}'`), ...send,
      js(`__put(${file("collected.json")}, '{"ids":["n-1"]}')`), "wait=1300", "click=#reqBtn", "wait=300",
      check(Q_NAMES.size, `(() => { const t = (u) => document.querySelector('#rqList [data-uid="' + u + '"]').textContent; return /#1/.test(t("n-1")) && t("n-1").includes("● LARGE change") && t("n-1").includes("With Claude") && ${st("n-1")} === "working" && t("n-2").includes("○ small change") && ${st("n-2")} === "sent"; })()`),
      put("n-5", "Note 5", c.sels[0]), rows("n-1 | a | DONE | abc1234", "n-2 | b | FAILED | ", "n-3 | c | DROPPED | ", "n-4 | d | WORKING | "), "wait=4500",
      check(Q_NAMES.ends, `${st("n-1")} === "done" && ${st("n-2")} === "failed" && ${st("n-3")} === "dropped" && ${st("n-4")} === "working" && ${["n-1:bl", "n-2:or", "n-3:"].map((x) => `document.querySelector('#rqList [data-uid="${x.split(":")[0]}"] .tq-st').dataset.c === "${x.split(":")[1]}"`).join(" && ")} && [...document.querySelectorAll("#rqList .tq-st")].every((x) => x.querySelector("svg") && x.textContent)`),
      ...["waiting", "working", "finished", "cleared", "needs"].flatMap((k) => [tab(k), "wait=80", js(`(window.__v ||= {}).${k} = ${listed} + ":" + document.querySelector('[data-tab="${k}"]').textContent.replace(/\\D/g, "")`)]),
      check(Q_NAMES.views, `JSON.stringify(__v) === '{"waiting":"n-5:1","working":"n-4:1","finished":"n-1,n-2,n-3:3","cleared":":0","needs":":0"}'`),
      tab("all"), "click=#rqClr", "wait=150", js(`window.__c1 = ${uids("gone")} + "|" + ${n("rqRes")}.textContent + "|" + ${uids("ended")}`), "click=#rqUndo", "wait=150",
      check(Q_NAMES.bulk, `__c1.split("|")[0].split(",").sort().join() === "n-1,n-2,n-3" && __c1.split("|")[1] === "✔ Cleared 3" && !__c1.split("|")[2] && ${L}.ended.length === 3 && !${L}.gone.length`),
      js(`(${L}.sent[0].b = Date.now() - 700000)`), box("n-4"), "wait=100", js(`window.__s1 = ${n("rqClrSel")}.textContent`), "click=#rqClrSel", "wait=100", js(`window.__s2 = ${uids("gone")}`), tab("cleared"), "wait=100", box("n-4"), "click=#rqBackSel", "wait=100",
      check(Q_NAMES.stuck, `__s1 === "Clear 1" && __s2 === "n-4" && ${uids("sent")} === "n-4" && !${L}.gone.length`),
      tab("all"), "wait=100", check(Q_NAMES.tips, `[...${n("reqPop")}.querySelectorAll("button, input")].every((b) => (b.title || b.closest("[title]")) && (b.ariaLabel || b.textContent.trim() || b.id || b.closest("[title]")))`)],
    // 2: two sends at once, a delete and an edit during a send
    [...some(2), js(`(window.__quickDelay = 1500, window.__haiku = "")`), js(`(${c.send}, ${c.send})`), "wait=300", "click=#reqBtn", "wait=200", "click=#rqNow".replace("click=#rqNow", js(`${n("rqNow")}.click()`)), box("n-1"), "click=#rqDelSel", "wait=2500",
      check(Q_NAMES.once, `__bg.length === 1 && ${uids("sent")} === "n-2" && !${L}.queue.length && !__bg[0].includes("Note 1")`),
      js(`(window.__quickDelay = 0, window.__sizeAsks.length = 0)`), put("n-7", "Note 7", c.sels[0]), live, "wait=200", tab("all"), open("n-7"), "click=#rqCvEdit", "wait=150", js(c.send), "wait=300", `type=#${c.box.text}::Changed`, `click=#${c.box.go}`, "wait=9000",
      check(Q_NAMES.swap, `${thr("n-7")}[0]?.text.startsWith("The person deleted this request") && ${L}.queue.length === 1 && ${L}.queue[0].text.includes("Changed") && !${uids("sent")}.includes("n-7")`)],
    // 3: conversations: an old one, a reply that opens a request again, answered, edit
    [quick, js(`(${c.api}.rq.save(), localStorage.setItem(Object.keys(localStorage).find((k) => k.endsWith("-queue")).replace(/queue$/, "req-hidden"), '["hid-1"]'))`), "reload", quick, rows(`old-1 | "Move the bench" | DONE | abc1234`, "hid-1 | Hidden one | WORKING | ", "run-1 | Still open | WORKING | "),
      js(`(__mem[${file("threads/old-1.json")}] = JSON.stringify({ note: "old-1", messages: [{ id: "a1", from: "agent", text: "It is by the tank now. <img src=x>", at: "2026-01-01T10:00:00Z" }] }))`), "click=#reqBtn", "wait=500",
      check(Q_NAMES.open, `${listed} === "run-1"`), tab("cleared"), "wait=150", check(Q_NAMES.hidden, `${listed} === "hid-1,old-1"`), open("old-1"), "wait=500",
      check(Q_NAMES.old, `${n("rqMsgs")}.textContent.includes("Move the bench") && ${n("rqMsgs")}.textContent.includes("It is by the tank now.") && ${cvSt} === "done" && !${n("rqCvPut")}.hidden && !${n("rqCvBox")}.hidden`),
      check(Q_NAMES.text, `${n("rqMsgs")}.textContent.includes("<img src=x>") && !${n("rqMsgs")}.querySelector("img")`),
      "type=#rqCvIn::Move it back", "key=Enter", "wait=3500",
      check(Q_NAMES.again, `${cvSt} === "working" && ${n("rqCvIn")}.value === "" && ${thr("old-1")}.length === 2 && ${thr("old-1")}.at(-1).text === "Move it back" && __bg.length === 1 && __bg[0].includes("Move it back") && ${notes}.find((x) => x.id === "old-1").status === "sent"`),
      rows("old-1 | Move the bench | WORKING | "), "wait=2500", js(`window.__s0 = ${uids("sent")}`), rows("old-1 | Move the bench | DONE | abc1234"), "wait=4500",
      check(Q_NAMES.anew, `__s0 === "old-1" && ${cvSt} === "done" && ${uids("ended")} === "old-1"`),
      live, "type=#rqCvIn::Why there?", "click=#rqCvGo", "wait=4000", said("old-1", "It is out of the wind.", 2), ...poll, js(`window.__a1 = ${cvSt} + ${n("rqCvClr")}.hidden`), "click=#rqBack", "wait=100", tab("all"), "wait=100", js(`window.__a2 = ${n("rqClr")}.hidden`), open("old-1"), "click=#rqCvClr", "wait=800",
      check(Q_NAMES.words, `__a1 === "answeredfalse" && __a2 && ${uids("gone")} === "old-1"`),
      check(Q_NAMES.file, `(() => { const x = ${notes}.find((y) => y.id === "old-1"); return x.status === "done" && x.commit === "abc1234"; })()`),
      put("n-1", "First words", c.sels[0]), tab("all"), "wait=100", open("n-1"), "click=#rqCvEdit", "wait=200", js(`window.__e = ${n(c.box.text)}.value`), `type=#${c.box.text}::Better words`, `click=#${c.box.go}`, "wait=300",
      check(Q_NAMES.edit, `__e === "First words" && ${L}.queue.length === 1 && ${L}.queue[0].uid !== "n-1" && ${L}.queue[0].text.includes("Better words") && ${L}.queue[0].sels[0] === ${JSON.stringify(c.sels[0])}`)],
    // 4: replies and questions
    [...some(2), ...send, said("n-1", "Built it. <img src=x>"), ...poll, js(`window.__r1 = !!${n("rqRep")}.getClientRects().length && ${n("rqRepMsgs")}.textContent.includes("Built it. <img") && !${n("rqRepMsgs")}.querySelector("img")`), "click=#reqBtn", "wait=300",
      check(Q_NAMES.card, `__r1 && !${n("rqRep")}.getClientRects().length && !${n("rqRep")}.hidden && ${n("reqBadge")}.textContent === "1"`),
      "click=#rqX", "click=#rqRepOk", "wait=100", gear, "wait=200", js(`${n("rqPops")}.click()`), "key=Escape", said("n-2", "Shorter, or a new line?", 2), ...poll,
      check(Q_NAMES.pops, `${n("rqRep")}.hidden && !${n("reqBadge")}.hidden && ${n("reqBadge")}.textContent === "1"`),
      js(`(__put(${c.api}.askDir() + "/q-1.json", JSON.stringify({ id: "q-1", request: "n-1", text: "Which blue?", choices: ["Light", "Dark"], created: "2026-01-01T00:00:00Z" })), __put(${c.api}.askDir() + "/q-2.json", JSON.stringify({ id: "q-2", text: "Is the name final?", created: "2026-01-02T00:00:00Z" })))`), "wait=2000", "click=#reqBtn", "wait=300", tab("needs"), "wait=100",
      check(Q_NAMES.askOwn, `${listed} === "ask:q-2,n-1,n-2" && document.querySelector('#rqList [data-uid="ask:q-2"] input').disabled && ${st("ask:q-2")} === "asks" && ${n("reqBadge")}.textContent === "3"`),
      open("n-1"), "wait=200", check(Q_NAMES.ask, `${cvSt} === "asks" && ${n("rqMsgs")}.textContent.includes("Which blue?") && [...${n("rqAsk")}.children].map((b) => b.textContent).join() === "Light,Dark"`),
      "click=#rqAsk .tq-btn", "wait=900", check(Q_NAMES.askGo, `JSON.parse(__mem[${c.api}.askDir() + "/q-1.json"]).answer === "Light" && ${n("rqAsk")}.hidden && ${cvSt} !== "asks"`),
      "click=#rqFind", "wait=200", check(Q_NAMES.find, `${c.doc}.querySelectorAll("${c.look}").length === 1`)],
    // 5: Settings
    [...some(2), js(`window.__m1 = ${marks}`), gear, "wait=300", js(`((e) => { e.value = "30"; e.dispatchEvent(new Event("change")); })(${n("rqWait")})`), "click=#gearPop label:has(#rqPops)", "click=#gearPop label:has(#rqLines)", "wait=200",
      js(`window.__k = ["kit.sendAfter", "kit.popReplies", "kit.outlines"].map((k) => localStorage.getItem(k)).join() + "|" + ${marks}`), "key=Escape", "reload", "wait=600", js(`window.__m2 = ${marks}`), "click=#reqBtn", "wait=300", open("n-1"), "click=#rqFind", "wait=200",
      check(Q_NAMES.lines, `__m2 === 0 && ${c.doc}.querySelectorAll("${c.look}").length === 1 && !${n("rqLines")}.checked && ${L}.queue.length === 2`), "key=Escape", gear, "wait=200", "click=#gearPop label:has(#rqLines)", "wait=200", js(`window.__m3 = ${marks}`), "click=#gearPop label:has(#rqLines)", "wait=200", js(`window.__m4 = ${marks}`), js(`${n(c.reset)}.click()`), "wait=300",
      check(Q_NAMES.linesOn, `__m3 >= 4 && __m4 === 0 && ${marks} === __m3 && ${n("rqLines")}.checked`), check(Q_NAMES.set, `${n("rqWait")}.value === "" && ${n("rqPops")}.checked && localStorage.getItem("kit.popReplies") === "1"`)],
    // 6: the fit in small windows
    [...some(), ...["833x573", "390x800"].flatMap((z) => [`size=${z}`, "click=#reqBtn", "wait=300", check(`${Q_NAMES.fit}: ${z}`, `${fits("reqPop")} && ${fits("rqNow")} && ${fits("rqX")}`), open("n-2"), "wait=150", check(`${Q_NAMES.fit}: ${z}, a conversation`, `${fits("reqPop")} && ${fits("rqCvNow")}`), "click=#rqBack", "click=#rqX", gear, "wait=300", check(`${Q_NAMES.fit}: ${z}, Settings`, fits("gearPop")), "key=Escape"])],
    // 7: Done requests go to Cleared by themselves. 1: Done, read. 2: Done, unread. 3: Failed, read. 4: Done, no reply
    [...some(), js(`(${c.api}.tidyWait = 1500, localStorage.setItem("kit.popReplies", "0"))`), ...send, said("n-1", "Made shorter."), said("n-2", "Made it blue."), said("n-3", "No such file."), ...poll,
      "click=#reqBtn", "wait=200", open("n-1"), "click=#rqBack", open("n-3"), "click=#rqBack", "click=#rqX", rows("n-1 | a | DONE | abc1234", "n-2 | b | DONE | abc1234", "n-3 | c | FAILED | ", "n-4 | d | DONE | abc1234"), "wait=6500",
      check(Q_NAMES.tidy, `${uids("gone")} === "n-1" && ${L}.ended.length === 3`),
      "click=#reqBtn", "wait=4000", js(`window.__o = ${uids("gone")}`), "click=#rqX", "wait=2500", check(Q_NAMES.tidyOpen, `__o === "n-1" && ${uids("gone")} === "n-1,n-4"`),
      "click=#reqBtn", "wait=200", tab("cleared"), "wait=100", "click=#rqAll", "wait=100", "click=#rqBackSel", "wait=100", tab("all"), "wait=100", js(`${c.api}.undoWait = 9000`), box("n-3"), "wait=100", "click=#rqClrSel", "wait=100", "click=#rqUndo", "click=#rqX", "wait=4000",
      js(`window.__k1 = ${uids("gone")} + "|" + ${L}.ended.length`), live, "click=#reqBtn", "wait=200", open("n-1"), "type=#rqCvIn::Shorter still", "key=Enter", "wait=4000", rows("n-1 | a | WORKING | "), "wait=2500", rows("n-1 | a | DONE | abc1234"), said("n-1", "Shorter now.", 2), ...poll, "wait=3000", "key=Escape", "wait=3500",
      check(Q_NAMES.keep, `__k1 === "|4" && ${uids("gone")} === "n-1"`)],
  ];
}
// [find, replace, the check that must fail, its run]. The text is in the block that both pages share.
export const Q_BREAKS = [
  ["  setInterval(tidy, 1000);", "", Q_NAMES.tidy, 7],
  ['kindOf(x) === "done" && !unread(nid(x)).length);', 'kindOf(x) === "done");', Q_NAMES.tidy, 7],
  ['if (!$("reqPop").hidden) { const now = done', "if (false) { const now = done", Q_NAMES.tidyOpen, 7],
  ["for (const x of xs) { x.keep = true; if", "for (const x of xs) { if", Q_NAMES.keep, 7],
  ['sel = new Set($("rqAll").checked ? inTab(tab)', 'sel = new Set($("rqAll").checked ? inTab(tab).slice(1)', Q_NAMES.all, 0],
  ["held = false; sel.clear(); sendAll(q); };", "held = false; sel.clear(); sendAll(); };", Q_NAMES.pick, 0],
  ["queue.filter((x) => !x.hold && waitMs())", "queue.filter((x) => waitMs())", Q_NAMES.held, 0],
  ['if (!$("reqPop").hidden) $("rqUndo").focus(); };', "};", Q_NAMES.focus, 0],
  ['put(trash.items); trash = null; save("trash", null);', 'trash = null; save("trash", null);', Q_NAMES.del, 0],
  ["if (run) tellStop(x", "if (false) tellStop(x", Q_NAMES.stop, 0],
  ["if (!ids.map(String).includes(uid)) return; }", "}", Q_NAMES.quiet, 0],
  ["Math.max(0, (t.until || 0) - Date.now()) + 1000", "1e9", Q_NAMES.late, 0],
  ["(sendAfter() === \"\" ? TQ.api.sendWait : Number(sendAfter()) * 1000)", "TQ.api.sendWait", Q_NAMES.pause, 0],
  ['w.startsWith("FAIL") ? "FAILED" :', "", Q_NAMES.ends, 1],
  ["!g && !x.ask && !queue.includes(x) && !fin(x)]", "!g && !x.ask && !fin(x)]", Q_NAMES.views, 1],
  ["const it = take(xs); gone.push(...xs);", "const it = take(xs);", Q_NAMES.bulk, 1],
  ["(fin(x) || stuck(x) || old.includes(x))", "(fin(x) || old.includes(x))", Q_NAMES.stuck, 1],
  ['(x.size === "large" ? "● LARGE change"', '(x.size === "large" ? ""', Q_NAMES.size, 1],
  ['title="Select all in this view"><input id="rqAll"', '><input id="rqAll"', Q_NAMES.tips, 1],
  ["const q = all.filter((x) => queue.includes(x)); if (q.length", "const q = all; if (q.length", Q_NAMES.once, 2],
  ["take([x]); dead.add(nid(x)); persist(); refresh(); tellStop(x, w); }", "take([x]); dead.add(nid(x)); persist(); refresh(); }", Q_NAMES.swap, 2],
  ["known.has(u) && !dead.has(u) && r.ask)", "known.has(u) && !dead.has(u) && false)", Q_NAMES.old, 3],
  ["(!!x.done || hid.has(x.uid))", "true", Q_NAMES.open, 3],
  ["(!!x.done || hid.has(x.uid))", "(!!x.done)", Q_NAMES.hidden, 3],
  ["re: Date.now(), base, at:", 're: Date.now(), base: "", at:', Q_NAMES.again, 3],
  ["if (r.raw === x.base || (x.done", "if (x.re || (x.done", Q_NAMES.anew, 3],
  ['m && m.from === "agent") return "answered";', 'false) return "answered";', Q_NAMES.words, 3],
  ["...[...gone, ...ended, ...sent].filter", "...[...ended, ...sent].filter", Q_NAMES.file, 3],
  ["if (t.edit) RQ.replaceNote(t.edit);", "", Q_NAMES.edit, 3, "if (target.edit) RQ.replaceNote(target.edit);"],
  ['i.append(s); e.append(i, el("span", null, text)); return e;', 'i.append(s); e.append(i); e.insertAdjacentHTML("beforeend", text); return e;', Q_NAMES.text, 3],
  ["body:has(:is(#reqPop,#gearPop,#wnCard):not([hidden])) #rqRep,", "", Q_NAMES.card, 4],
  ["const inp = $(\"rqRepIn\"), uid = popsOn() ?", "const inp = $(\"rqRepIn\"), uid = true ?", Q_NAMES.pops, 4],
  ["c.disabled = ask;", "", Q_NAMES.askOwn, 4],
  ["if (x) askBy.set(", "if (false) askBy.set(", Q_NAMES.ask, 4],
  ["if (!(await askAnswer(q.id, String(c))))", "if (false)", Q_NAMES.askGo, 4],
  ["setTimeout(() => o.remove(), 2000); return true;", "o.remove(); return true;", Q_NAMES.find, 4],
  ['if (SH.get("kit.outlines") === "0") return;', "", Q_NAMES.lines, 5],
  ['$("rqLines").checked ? "1" : "0"); drawPins(); };', '$("rqLines").checked ? "1" : "0"); };', Q_NAMES.linesOn, 5],
  ['SH.set("kit.sendAfter", ""); SH.set("kit.popReplies", "1");', "", Q_NAMES.set, 5],
  ['p.style.maxHeight = Math.max(200, innerHeight - r.bottom - 20) + "px";', "", Q_NAMES.fit, 6],
];
