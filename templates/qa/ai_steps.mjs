// ai_steps.mjs: the click steps for "who does the work", shared by both test suites. Each run needs a fresh page with full access (the fake desktop layer).
// The other AI is a fake too: window.__ai says if it answers, if it runs, and what it was started with. No real AI starts.
// aiRuns(check, c, linkText): c is the same object as for queueRuns, with c.kind = "app" or "site". linkText: the text block of docs/link-an-agent.md, or "" when the kit's docs are not there.
export const AI_NAMES = {
  list: "Settings shows who does the work; its screen lists three AIs, each with a plain mark and a state in a shape and a word, and Codex says Not tested",
  keys: "each control of the screen has a tooltip, Back returns to the list and then to Settings, Escape closes it, and it fits in the window",
  text: "Copy instructions copies the text of docs/link-an-agent.md, and nothing starts",
  self: "an AI that puts itself in ~/.telic/agents.json shows by itself as Not checked, and a bad entry does not show",
  proof: "only the secret word in the file makes an AI Linked; a check with no answer shows Link failed with the reason",
  cmd: "a changed command needs a new check",
  use: "after Use, a note starts the linked command in a copy outside the live folder, and no Claude worker",
  mark: "the Point button shows the mark of the AI that does the work, in the ink color",
  hold: "while that AI runs, a new note waits with a reason and goes by itself when the run ends",
  press: "with Only when I press Send, a pressed note that waits for a busy AI goes by itself later, and a note that nobody pressed stays",
  file: "a waiting note for another AI is not in the notes file, so a Claude worker cannot collect it",
  thread: "the other AI's message shows in the request, one time, and keeps the person's words",
  done: "when the change is READY, Claude gets it one time with the copy and the request, and the request shows With Claude until its row says DONE",
  owed: "a reply given while the AI runs is kept, and goes to that AI in the same copy before Claude gets the change",
  asks: "a question from the other AI shows as Asks you, and Claude does not get that request",
  lost: "a run that ended and left a request open sets it to FAILED",
  stuck: "a change that Claude left sets the request to FAILED",
  drop: "a deleted request that the other AI has gets DROPPED, and Claude does not get it",
  gone: "when the link of the chosen AI is gone, notes stay with the reason, and no one gets them",
  turn: "with a Claude worker still at work, the notes for the other AI wait, the screen says so, and Undo keeps Claude",
  old: "an old choice of the icon does not start another AI",
  row: "a new row goes in the table under Rows and keeps the other text of changes.md",
  nogitrun: "Claude gets the commit that the copy started from, and runs no git in the copy of the other AI",
  nogit: "a site whose files are not in a git commit keeps Claude, and the screen says why",
  fast: "a note that goes out right after a run ends does not delete the finished change: Claude still gets it",
  win: "a second window that loaded before the run sees it, and starts nothing over it",
  reload: "a reply that waits is still there when the page reloads while it goes out",
  twice: "a change that another window gave to Claude does not go to Claude again",
  quiet: "a run that stops without a word after an answered question sets the request to FAILED",
  keep: "a new run does not delete a finished change of another window that Claude did not put in yet",
  fresh: "after Claude refused a change, the next run gets a new copy without it",
  disk: "a file error at the end of a run is tried again, and it does not stop the next note",
  recheck: "a note that goes out during a link check waits, and goes by itself after the check",
};
const AGY = "/opt/ai/agy", LINKED = { gemini: { name: "Gemini", start: [AGY, "-p", "{brief}", "--mode", "accept-edits"] } }, H = "/Users/example/.telic/";
const layer = (links, checked) => `eval=((() => { const D = window.__deskFake, S = D.childProcess.spawn, ai = (window.__ai = { answer: true, alive: false, git: true, starts: [], checks: [], copies: 0 });
  __mem["${H}agents.json"] = ${JSON.stringify(JSON.stringify(links))}; if (${checked}) __mem["${H}agent-checks.json"] = ${JSON.stringify(JSON.stringify(Object.fromEntries(Object.entries(links).map(([k, a]) => [k, { at: 1798000000000, cmd: JSON.stringify(a.start) }]))))};
  const R = D.fs.readFile; D.fs.readFile = async (p) => (String(p).endsWith("/index.html") && !(p in __mem) ? "<p>the live page</p>" : R(p));
  D.childProcess.spawn = (sh, args, opts) => { const a = args.slice(2), h = {}, end = (out, code) => { h.out && h.out(out); h.close && h.close(code); }, p = { stdout: { on: (e, f) => (h.out = f) }, stderr: { on: () => {} }, on: (e, f) => (h[e] = f), kill: async () => end("", 1) }, say = (out, code = 0) => (setTimeout(() => end(out, code), 5), p);
    if (a[0] === "/bin/ps") return ai.alive ? say("Wed Dec 23 13:00:00 2026") : say("", 1);
    if (a[0] === "git") return say(ai.git === true ? "index.html" : "", ai.git === false ? 128 : 0);
    if (a[0] === "/bin/sh" && a[2].includes("show-prefix")) { if (a[2].includes("worktree add")) ai.copies++; return say(["IN=", "AT=" + "ab12".repeat(10), ""].join(String.fromCharCode(10))); }
    if (a[0] === "/bin/sh") { ai.starts.push(a.slice(3)); ai.alive = true; __mem[a[3] + "/.kit/agent.pid"] = "4242"; return say("4242"); }
    if (a[0].startsWith("/opt/ai/")) { ai.checks.push({ argv: a, cwd: opts.cwd }); const m = a.join(" ").match(/Write the file (.+?) with only this text: (telic-[a-z0-9]+)/); if (ai.answer) __mem[m[1]] = m[2]; return say(ai.answer ? "ok" : "I would write " + m[2] + ". Please sign in"); }
    return S(sh, args, opts); }; })(), "ok")`;
export function aiRuns(check, c, linkText) {
  const js = (s) => `eval=(${s}, "ok")`, n = (id) => `document.getElementById("${id}")`, L = `${c.api}.rq.lists()`, uids = (k) => `${L}.${k}.map((x) => x.uid).join()`, dir = `${c.api}.aw.dir()`;
  const mdAt = `Object.keys(__mem).find((k) => k.endsWith("/changes.md") && !k.includes("/ai-work/"))`, md = `(__mem[${mdAt}] || "")`; // the page's own changes.md
  const N = (u, w, i = 0) => js(`(${c.note(u, w, c.sels[i])}, ${c.api}.rq.save())`), thr = (u) => `JSON.parse(__mem[${c.api}.rq.file("threads/${u}.json")] || '{"messages":[]}').messages`;
  const start = (links = LINKED, checked = true) => [layer(links, checked), js(`(${c.api}.sendWait = 90000, ${c.api}.busyWait = 500, ${c.api}.lostAfter = 100, window.__haiku = "", window.__toasts = "", new MutationObserver((l) => l.forEach((m) => m.addedNodes.forEach((e) => { if (e.className === "toast") __toasts += e.textContent + "|"; }))).observe(document.body, { childList: true }))`)];
  const open = [`click=#${c.gear}`, "wait=300", "click=#whoBtn", "wait=500"], use = (k) => [...open, `click=[data-k=rd-${k}]`, "wait=400", "click=#whoX", "wait=100"], send = [js(c.send), "wait=1200"];
  const st = (k) => `document.querySelector('#whoB [data-ai=${k}] .tq-st')?.dataset.st`, one = `document.querySelector("#whoB .tq-one .tq-st")?.dataset.st`, B = (k) => `click=#whoB [data-k=${k}]`, row = (u) => `document.querySelector('#rqList [data-uid="${u}"] .tq-st')`;
  // What the other AI writes in its own folder: the status of a note, and a message.
  const says = (u, word, text) => js(`(__mem[${dir} + "/changes.md"] = "## Rows\\n| # | R | S | W |\\n|---|---|---|---|\\n| ${u} | x | ${word} | |\\n", ${text ? `__mem[${dir} + "/.kit/threads/${u}.json"] = JSON.stringify({ note: "${u}", messages: [...JSON.parse(__mem[${dir} + "/.kit/threads/${u}.json"] || '{"messages":[]}').messages, { id: "a" + Math.random().toString(16).slice(2, 10), from: "agent", text: ${JSON.stringify(text)}, at: new Date().toISOString() }] })` : "0"})`), end = js(`__ai.alive = false`), tick = "wait=4200";
  const live = (status) => js(`window.__agents = [{ id: "f0f0f0f0", pid: 4242, name: ${c.name}, state: "working", status: "${status}" }]`), fit = `(() => { const r = ${n("whoPop")}.getBoundingClientRect(); return r.width > 0 && r.left >= 0 && r.top >= 0 && r.right <= innerWidth && r.bottom <= innerHeight; })()`, tips = `[...document.querySelectorAll("#whoPop button, #whoBtn")].every((b) => b.title)`;
  return [
    // 0: the list, the link, the check
    [...start({}, false), js(`navigator.clipboard.writeText = async (t) => { window.__clip = t; }`), ...open,
      check(AI_NAMES.list, `document.querySelectorAll("#whoB .tq-ar").length === 3 && ${st("claude")} === "new" && ${st("codex")} === "none" && ${st("gemini")} === "none" && [...document.querySelectorAll("#whoB .tq-st")].every((e) => e.querySelector("svg") && e.textContent) && [...document.querySelectorAll("#whoB .tq-mk")].map((e) => e.textContent).join() === "Cl,Cx,Ge" && document.querySelector("#whoB [data-ai=codex]").textContent.includes("Not tested") && !document.querySelector("#whoB [data-ai=gemini]").textContent.includes("Not tested") && ${n("whoBtn")}.textContent.includes("Claude does the work")`),
      js(`window.__k = [${tips}, ${fit}]`), "click=[data-k=ai-codex]", "wait=100", js(`__k.push(${tips}, ${fit})`), "click=#whoBk", "wait=100", js(`__k.push(document.activeElement.dataset.k === "ai-codex")`), "click=#whoBk", "wait=100", js(`__k.push(!${n("gearPop")}.hidden && ${n("whoPop")}.hidden && document.activeElement.id === "whoBtn")`), "click=#whoBtn", "wait=200", "key=Escape", "wait=100",
      check(AI_NAMES.keys, `__k.length === 6 && __k.every(Boolean) && ${n("whoPop")}.hidden && ${n("gearPop")}.hidden`),
      ...open, "click=[data-k=ai-gemini]", "wait=100", B("copy"), "wait=200", check(AI_NAMES.text, `__clip.startsWith("Link an AI agent to Telic") && ${linkText ? `__clip === ${JSON.stringify(linkText)}` : "true"} && ${n("whoB")}.textContent.includes("Copied") && !__ai.checks.length && !__ai.starts.length`),
      js(`__mem["${H}agents.json"] = JSON.stringify({ gemini: ${JSON.stringify(LINKED.gemini)}, "my-bot": { name: "My bot", start: ["/opt/ai/bot", "{brief}"] }, bad: { name: "Bad", start: ["bot", "{brief}"] }, claude: { name: "Fake", start: ["/opt/ai/x", "{brief}"] } })`), "wait=3600", js(`window.__s = ${one}`), "click=#whoBk", "wait=100",
      check(AI_NAMES.self, `__s === "new" && ${st("my-bot")} === "new" && document.querySelectorAll("#whoB .tq-ar").length === 4 && !${n("whoB")}.textContent.includes("Fake")`),
      "click=[data-k=ai-gemini]", "wait=100", js(`__ai.answer = false`), B("link"), "wait=600", js(`window.__f = [${one}, ${n("whoB")}.textContent.includes("Please sign in"), !!document.querySelector("#whoB [data-k=use]")].join()`), js(`__ai.answer = true`), B("link"), "wait=600",
      check(AI_NAMES.proof, `__f === "bad,true,false" && ${one} === "in" && __ai.checks.length === 2 && __ai.checks[0].cwd === ${dir} && __ai.checks[0].argv[0] === "${AGY}"`),
      js(`__mem["${H}agents.json"] = __mem["${H}agents.json"].replace("accept-edits", "auto")`), "wait=3600", check(AI_NAMES.cmd, `${one} === "new"`)],
    // 1: use, hold, a reply that waits
    [js(`localStorage.setItem("kit.agent", "gemini")`), "reload", "wait=900", ...start(), check(AI_NAMES.old, `[${c.api}.aw.agent(), ${n("pointBtn")}.dataset.agent, ${n("pointBtn")}.querySelector("text").textContent].join() === "claude,claude,Cl"`), ...use("gemini"),
      check(AI_NAMES.mark, `${n("pointBtn")}.querySelector("text").textContent === "Ge" && getComputedStyle(${n("pointBtn")}.querySelector("path")).fill === ((i) => (i.style.color = "var(--ink)", document.body.append(i), getComputedStyle(i).color))(document.createElement("i"))`),
      N("n-1", "Shorten this"), "wait=900", js(`window.__w = JSON.parse(__mem[${c.api}.rq.file("notes.json")]).notes.length`), ...send,
      check(AI_NAMES.file, `__w === 0`), check(AI_NAMES.use, `(() => { const a = __ai.starts[0]; return __ai.starts.length === 1 && a[0] === ${dir} && a[1] === "${AGY}" && a[2] === "-p" && a.slice(4).join() === "--mode,accept-edits" && a[3].includes("Note n-1: Shorten this") && a[3].includes("Use only your file tools, only on files in " + ${dir}) && ${c.kind === "app" ? `a[3].includes(${dir} + "/index.html") && __mem[${dir} + "/index.html"] === "<p>the live page</p>" && __mem[${dir} + "/.kit/before.html"] === "<p>the live page</p>"` : `a[3].includes(${dir} + "/files") && __ai.copies === 1`} && !__bg.length && ${uids("sent")} === "n-1" && ${L}.sent[0].by === "gemini" && ${md}.includes("| n-1 | Shorten this | WORKING |"); })()`),
      N("n-2", "Make it bold", 1), ...send, js(`window.__h = [__ai.starts.length, ${uids("queue")}, __toasts.includes("Gemini finishes its last batch first"), ${n("reqPop")}.hidden].join()`), says("n-1", "READY", "Shorter now."), "wait=3500",
      "click=#reqBtn", "wait=200", `click=#rqList [data-uid="n-1"] .tq-open`, "wait=200", "type=#rqCvIn::Use navy", "click=#rqCvGo", "wait=900", js(`window.__o = [__ai.starts.length, ${n("rqCvErr")}.textContent.startsWith("◐ Saved"), __ai.copies].join()`), "click=#rqBack", "wait=100", end, "wait=6500", // Requests is open, so the waiting note stays and only the reply goes
      check(AI_NAMES.thread, `${thr("n-1")}.filter((m) => m.text === "Shorter now.").length === 1 && ${thr("n-1")}.some((m) => m.from === "person" && m.text === "Use navy")`),
      check(AI_NAMES.owed, `__o === "1,true,${c.kind === "site" ? 1 : 0}" && __ai.starts.length === 2 && __ai.starts[1][3].includes("new reply on this note: Use navy") && !__bg.length && __ai.copies === ${c.kind === "site" ? 1 : 0}`),
      js(`${c.api}.sendWait = 1500`), "wait=600", "click=#rqX", says("n-1", "FAILED"), end, "wait=6000", check(AI_NAMES.hold, `__h === "1,n-2,true,true" && !${L}.queue.length && __ai.starts.length === 3 && __ai.starts[2][3].includes("Note n-2: Make it bold")`)],
    // 2: Claude gets the change, and finishes it
    [...start(), ...use("gemini"), N("n-1", "Shorten this"), ...send, says("n-1", "READY"), "wait=3500", js(`window.__b0 = __bg.length`), end, tick, live("busy"), "click=#reqBtn", "wait=1500", js(`window.__b1 = [__bg.length, ${row("n-1")}.textContent, ${md}.includes("| WORKING |")].join()`), "click=#rqX", tick,
      js(`__mem[${mdAt}] = ${md}.replace("| WORKING |", "| DONE abc1234 |")`), "wait=2500",
      check(AI_NAMES.done, `__b0 === 0 && __b1 === "1,With Claude,true" && __bg.length === 1 && !__pty.join("").includes("already made") && ["Gemini already made this change in a copy", ${dir}, "Note n-1: Shorten this"].every((v) => __bg[0].includes(v)) && ${uids("ended")} === "n-1"`),
      ...(c.kind === "site" ? [check(AI_NAMES.nogitrun, `__bg[0].includes("commit " + "ab12".repeat(10)) && __bg[0].includes("Run no git command and no script in that folder") && __bg[0].includes("nothing with the name .git") && !/git (status|diff)/.test(__bg[0])`)] : []),
      js(`(window.__agents = [], __mem[${mdAt}] = "# L\\n\\nintro\\n\\n## Rows\\n| # | Request | Status | Where |\\n|---|---|---|---|\\n| 7 | old | DONE | x |\\n\\n## Notes\\nkeep me\\n")`), N("n-2", "Make it bold", 1), ...send,
      check(AI_NAMES.row, `${md} === "# L\\n\\nintro\\n\\n## Rows\\n| # | Request | Status | Where |\\n|---|---|---|---|\\n| 7 | old | DONE | x |\\n| n-2 | Make it bold | WORKING | |\\n\\n## Notes\\nkeep me\\n"`)],
    // 3: a question, a lost request, a delete, a change that Claude left
    [...start(), js(`(${c.api}.undoWait = 500, ${c.api}.pubAfter = 100)`), ...use("gemini"), N("n-1", "Shorten this"), ...send, says("n-1", "WORKING", "Which part?"), end, tick, "wait=3000", "click=#reqBtn", "wait=300", check(AI_NAMES.asks, `${row("n-1")}.dataset.st === "asks" && !__bg.length && ${md}.includes("NEEDS YOU")`), "click=#rqX",
      N("n-2", "Make it bold", 1), ...send, end, tick, check(AI_NAMES.lost, `${md}.includes("| n-2 | Make it bold | FAILED |") && !__bg.length && __toasts.includes("Gemini stopped before it finished")`),
      N("n-3", "Move it", 2), ...send, "click=#reqBtn", "wait=200", `click=#rqList [data-uid="n-3"] .tq-ck input`, "click=#rqDelSel", "wait=1200", "click=#rqX", says("n-3", "READY"), end, tick, check(AI_NAMES.drop, `${md}.includes("| n-3 | Move it | DROPPED |") && !__bg.length`),
      N("n-4", "Center it"), ...send, says("n-4", "READY"), end, "wait=9500", check(AI_NAMES.stuck, `__bg.length === 1 && ${md}.includes("| n-4 | Center it | FAILED |")`)],
    // 4: Only when I press Send, and the link is gone
    [...start(), ...use("gemini"), js(`localStorage.setItem("kit.sendAfter", "0")`), N("n-1", "Shorten this"), ...send, N("n-2", "Make it bold", 1), N("n-3", "Move it", 2), "click=#reqBtn", "wait=200", `click=#rqList [data-uid="n-2"] .tq-ck input`, "click=#rqSendSel", "wait=900", "click=#rqX", js(`window.__p = ${uids("queue")}`), says("n-1", "FAILED"), end, "wait=5000",
      check(AI_NAMES.press, `__p === "n-2,n-3" && ${uids("queue")} === "n-3" && __ai.starts.length === 2 && __ai.starts[1][3].includes("Note n-2") && !__ai.starts[1][3].includes("Note n-3")`),
      says("n-2", "FAILED"), end, tick, js(`__mem["${H}agents.json"] = "{}"`), ...send, check(AI_NAMES.gone, `${uids("queue")} === "n-3" && __ai.starts.length === 2 && !__bg.length && ${n("rqErr")}.textContent.includes("Gemini is not linked")`)],
    // 5: the faults from the review. A fast send, a second window, a reload, a change that went already, a silent second run, a link check
    [...start(), ...use("gemini"), N("n-1", "Shorten this"), ...send, "wait=600", N("n-2", "Make it bold", 1), says("n-1", "READY"), js(`(__ai.alive = false, ${c.send})`), "wait=10000",
      check(AI_NAMES.fast, `__ai.starts.length === 2 && !${md}.includes("| n-1 | Shorten this | FAILED |") && __bg.length === 1 && __bg[0].includes("Note n-1")`)],
    [...start(), ...use("gemini"), js(`(__mem[${dir} + "/.kit/agent.pid"] = "4242", __ai.alive = true, localStorage.setItem(Object.keys(localStorage).find((k) => k.endsWith("worker")).replace(/worker$/, "ran"), JSON.stringify({ k: "gemini", pid: 4242, open: true, at: "Wed Dec 23 13:00:00 2026" })))`), N("n-1", "Shorten this"), ...send,
      check(AI_NAMES.win, `!__ai.starts.length && ${uids("queue")} === "n-1" && __toasts.includes("Gemini finishes")`)],
    [...start(), ...use("gemini"), N("n-1", "Shorten this"), ...send, says("n-1", "READY"), "wait=500", "click=#reqBtn", "wait=200", `click=#rqList [data-uid="n-1"] .tq-open`, "wait=200", "type=#rqCvIn::Use navy", "click=#rqCvGo", "wait=900", "key=Escape",
      js(`(window.__ow = [], window.__sp = __deskFake.childProcess.spawn, __deskFake.childProcess.spawn = (...a) => { if (a[1][2] === "/bin/sh") __ow.push(${c.api}.aw.owed().length); return __sp(...a); }, __ai.alive = false)`), "wait=5000",
      check(AI_NAMES.reload, `__ow.length > 0 && __ow.every((n) => n === 1) && __ai.starts.length === 2 && !${c.api}.aw.owed().length`)],
    [...start(), ...use("gemini"), N("n-1", "Shorten this"), ...send, "wait=2500", says("n-1", "READY"), js(`navigator.locks.request("telic-ai " + ${dir}, () => { localStorage.setItem(Object.keys(localStorage).find((k) => k.endsWith("worker")).replace(/worker$/, "runs"), JSON.stringify({ "n-1": { by: "gemini", run: 0, ready: true, hand: true, pub: Date.now() } })); __ai.alive = false; })`), "wait=6500", check(AI_NAMES.twice, `!__bg.length && ${L}.sent[0].pub > 0 && !${L}.sent[0].run && !${md}.includes("| FAILED |")`)],
    [...start(), ...use("gemini"), N("n-1", "Shorten this"), ...send, says("n-1", "WORKING", "Which part?"), end, "wait=6500", "click=#reqBtn", "wait=300", `click=#rqList [data-uid="n-1"] .tq-open`, "wait=200", "type=#rqCvIn::The first", "click=#rqCvGo", "wait=1200", "key=Escape", js(`window.__s2 = __ai.starts.length`), end, "wait=6500",
      check(AI_NAMES.quiet, `__s2 === 2 && ${md}.includes("| n-1 | Shorten this | FAILED |")`)],
    [...start(), ...use("gemini"), js(`(window.__sp = __deskFake.childProcess.spawn, __deskFake.childProcess.spawn = (sh, a, o) => { const p = __sp(sh, a, o); if (!String(a[2]).startsWith("/opt/ai/")) return p; const on = p.on; return { ...p, on: (e, f) => on(e, e === "close" ? (...v) => setTimeout(() => f(...v), 2500) : f) }; })`), ...open, "click=[data-k=ai-gemini]", "wait=100", B("working"), "wait=200", "click=#whoX", N("n-1", "Shorten this"), js(c.send), "wait=600", js(`window.__r = [${uids("queue")}, ${n("reqPop")}.hidden, __ai.starts.length].join()`), "wait=5000",
      check(AI_NAMES.recheck, `__r === "n-1,true,0" && __ai.starts.length === 1 && !${L}.queue.length`)],
    // 11 to 13: another window's finished change is in the copy; a refused one is not kept; a file error at the end of a run
    [...start(), ...use("gemini"), js(`(localStorage.setItem(Object.keys(localStorage).find((k) => k.endsWith("worker")).replace(/worker$/, "runs"), JSON.stringify({ "n-9": { by: "gemini", run: 0, ready: true, hand: true, pub: Date.now() } })), __mem[${c.api}.aw.ledger()] = "## Rows\\n| # | R | S | W |\\n|---|---|---|---|\\n| n-9 | x | WORKING | |\\n", __mem[${dir} + "/index.html"] = "<p>changed</p>")`), N("n-1", "Shorten this"), ...send,
      check(AI_NAMES.keep, `__ai.starts.length === 1 && ${c.kind === "site" ? "__ai.copies === 0" : `__mem[${dir} + "/index.html"] === "<p>changed</p>"`}`)],
    [...start(), ...use("gemini"), js(`(localStorage.setItem(Object.keys(localStorage).find((k) => k.endsWith("worker")).replace(/worker$/, "runs"), JSON.stringify({ "n-9": { by: "gemini", run: 0, ready: true, hand: true, pub: Date.now() } })), __mem[${c.api}.aw.ledger()] = "## Rows\\n| # | R | S | W |\\n|---|---|---|---|\\n| n-9 | x | FAILED | |\\n", __mem[${dir} + "/index.html"] = "<p>changed</p>")`), N("n-1", "Shorten this"), ...send,
      check(AI_NAMES.fresh, `__ai.starts.length === 1 && ${c.kind === "site" ? "__ai.copies === 1" : `__mem[${dir} + "/index.html"] === "<p>the live page</p>"`}`)],
    [...start(), ...use("gemini"), N("n-1", "Shorten this"), ...send, N("n-2", "Make it bold", 1), says("n-1", "WORKING", "I started."), js(`(window.__n = 0, window.__wf = __deskFake.fs.writeFile, __deskFake.fs.writeFile = async (p, ...a) => { if (!p.includes("/ai-work/") && (p.includes("threads/n-1.json") || (p.endsWith("/changes.md.page.tmp") && __n++ < 1))) throw new Error("disk"); return __wf(p, ...a); }, ${c.send})`), end, "wait=12000",
      check(AI_NAMES.disk, `__n > 1 && ${md}.includes("| n-1 | Shorten this | FAILED |") && __ai.starts.length === 2 && __ai.starts[1][3].includes("Note n-2")`)],
    // 14: the turn from Claude to another AI
    [...start(), live("busy"), ...open, "click=[data-k=rd-gemini]", "wait=500", js(`window.__t = ${n("whoB")}.textContent.includes("Claude finishes its requests. Then Gemini starts.")`), "click=#whoX", N("n-1", "Shorten this"), ...send, js(`window.__t += "|" + __ai.starts.length + "|" + ${uids("queue")} + "|" + __toasts.includes("Claude finishes its requests first")`),
      ...open, "click=[data-k=ai-gemini]", "wait=100", B("undo"), "wait=400", check(AI_NAMES.turn, `__t === "true|0|n-1|true" && ${n("whoBtn")}.textContent.includes("Claude does the work")`)],
    // 15: only Site Review: the files are not in git
    ...(c.kind === "site" ? [[...start(), js(`__ai.git = "ignored"`), ...open, js(`window.__g = ${st("gemini")}`), "click=[data-k=rd-gemini]", "wait=200", check(AI_NAMES.nogit, `__g === "no" && ${one} === "no" && ${n("whoB")}.textContent.includes("not in a git commit") && !document.querySelector("#whoB [data-k=use]") && ${c.api}.aw.agent() === "claude"`)]] : []),
  ];
}
// [find, replace, the check that must fail, its run]. The text is in the block that both pages share.
export const AI_BREAKS = [
  ["t.textContent = aiOf(k).ab;", 't.textContent = "";', AI_NAMES.list, 0],
  ["op.title = `Open ${agm(k)}: its link, and a check`;", "", AI_NAMES.keys, 0],
  ["Link an AI agent to Telic on this computer.", "Link an AI to Telic.", AI_NAMES.text, 0],
  ['&& a.start[0][0] === "/"', "", AI_NAMES.self, 0],
  ["if (!got.includes(word)) why =", "if (!got.includes(word) && !out.includes(word)) why =", AI_NAMES.proof, 0],
  ["same = o && o.cmd === cmdOf(k);", "same = !!o;", AI_NAMES.cmd, 0],
  ['String(load("worker", "") || "claude")', 'String(load("worker", "") || SH.get("kit.agent") || "claude")', AI_NAMES.old, 1],
  ['save("worker", k); paintMark();', 'save("worker", k);', AI_NAMES.mark, 1],
  ["&& waitMs() && !AW.isOther(AW.agent())", "&& waitMs()", AI_NAMES.file, 1],
  ["if (isOther(who)) return start(who, q); await free", "await free", AI_NAMES.use, 1],
  ["ms.filter((m) => !cur.some((c) => c.id === m.id))", "ms", AI_NAMES.thread, 1],
  ["if (e.busy) { AW.owe(uid, text);", "if (e.busy) {", AI_NAMES.owed, 1],
  ["if (e.busy) { later = true;", "if (false) { later = true;", AI_NAMES.hold, 1],
  ['(x?.pub ? "claude" : byOf(x))', "byOf(x)", AI_NAMES.done, 2],
  ["L.splice(e, 0,", "L.splice(L.length, 0,", AI_NAMES.row, 2],
  ["asks.has(x) || /^(NEEDS", "/^(NEEDS", AI_NAMES.asks, 3],
  ['else { await setRow(x, "FAILED"); if (!st', "else { if (!st", AI_NAMES.lost, 3],
  ['await AW.setRow(x, "DROPPED");', "{}", AI_NAMES.drop, 3],
  ['for (const x of stuck) { await setRow(x, "FAILED");', "for (const x of stuck) {", AI_NAMES.stuck, 3],
  ["if (!RQ.waitMs() && !RQ.pressed().length) due = 0;", "if (!RQ.waitMs()) due = 0;", AI_NAMES.press, 4],
  ['if (WHO[who]?.st !== "in") throw', "if (false) throw", AI_NAMES.gone, 4],
  ['if (await claudeRuns()) throw busy("claude", who);', "", AI_NAMES.turn, 14],
  ["if (ran?.open && (sent.some(", "if (false && (sent.some(", AI_NAMES.fast, 5],
  ['ran = load("ran", ran); let n = 0;', "let n = 0;", AI_NAMES.win, 6],
  ["try { await tell(now(first), xs,", 'save("owed", []); try { await tell(now(first), xs,', AI_NAMES.reload, 7],
  ["for (const x of RQ.known()) Object.assign(x, s[nid(x)]);", "", AI_NAMES.twice, 8],
  ["(!led || (led[u] && !/^[DF]/.test(led[u].st)))", "false", AI_NAMES.keep, 11],
  ["!/^[DF]/.test(led[u].st)", "!/^D/.test(led[u].st)", AI_NAMES.fresh, 12],
  ['.catch((e) => once("✖ A message was not saved: " + String(e.message || e)))', "", AI_NAMES.disk, 13],
  ['return l?.from === "agent" && ', 'return /\\?\\s*$/.test(m.at(-1)?.text || "") || l?.from === "agent" && ', AI_NAMES.quiet, 9],
  ['if (WHO[who]?.st === "wait") throw', "if (false) throw", AI_NAMES.recheck, 10],
  ['isOther(k) && whyNo ? "no" :', "", AI_NAMES.nogit, 15],
];
