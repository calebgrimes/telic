// quick_steps.mjs: the click steps for the quick step (0.8), shared by both test suites.
// quickSteps(check, c): c.ns = "__app" or "__review", c.q = an expression for the waiting-notes array, c.sendNow = an expression that sends the batch now,
// c.gear = the gear button id. The page needs full access (the fake desktop layer). Each check name is also the name of a break in the suite.
export const QUICK_NAMES = {
  pause: "the wait does not run while Point is on, and runs after it ends",
  one: "ONE quick call for a batch of 3 notes, not one for each note",
  group: "a good quick answer groups the brief, large groups first, with the sizes",
  bad: "a bad quick answer (not JSON, a missing note, a duplicate note) sends the batch ungrouped with no sizes",
  slow: "a quick call that takes too long is skipped, and the batch still goes",
};
export function quickSteps(check, c) {
  const ns = c.ns, $ = (id) => `document.getElementById("${id}")`;
  const good = `JSON.stringify({ notes: [{ n: 1, size: "large" }, { n: 2, size: "small" }, { n: 3, size: "small" }], groups: [[2], [1, 3]] })`;
  const scen = `window.__scen = async (ans) => { __haiku = ans; __bg.length = 0; __sizeAsks.length = 0; __runs.length = 0; const q = ${c.q}; for (let i = 1; i <= 3; i++) q.push({ uid: "00000000-0000-4000-8000-00000000000" + i, text: "Change " + i, where: '/ · <h2#p' + i + '> "Part ' + i + '"', pins: [], sels: [], size: null, at: "" }); await ${c.sendNow}; return { asks: __sizeAsks.length, bg: __bg.length, brief: __bg[0] || "", runs: __runs.slice() }; }`;
  const run = (v, ans) => `eval=(async () => { window.${v} = await __scen(${ans}); return "ok"; })()`;
  const plain = (v) => `(r => r.bg === 1 && !r.brief.includes("Group") && !r.brief.includes("(large)") && !r.brief.includes("(small)") && r.brief.includes("Change 1") && r.brief.includes("Change 2") && r.brief.includes("Change 3"))(window.${v})`;
  const steps = [
    "reload", "wait=900",
    `eval=(${scen}, "ok")`,
    run("__r1", good),
    check(QUICK_NAMES.one, `__r1.asks === 1 && __r1.bg === 1`),
    check(QUICK_NAMES.group, `(r => { const U = (i) => "00000000-0000-4000-8000-00000000000" + i, b = r.brief, a = b.indexOf("Group A (large): notes " + U(1) + " and " + U(3) + " belong together; make one change."), g = b.indexOf("Group B: note " + U(2) + "."), l = b.indexOf("Note " + U(1) + ": (large) Pointed at:"); return a > 0 && g > a && l > a && l < g && b.indexOf("Note " + U(2) + ": (small)") > g && b.includes("ask the person one question") && b.includes("large groups first") && b.includes("Ledger rule"); })(__r1)`),
    run("__r2", `"Sorry, I cannot do that."`),
    run("__r3", `JSON.stringify({ notes: [{ n: 1, size: "large" }, { n: 2, size: "small" }], groups: [[1], [2]] })`),
    run("__r4", `JSON.stringify({ notes: [{ n: 1, size: "large" }, { n: 2, size: "small" }, { n: 3, size: "small" }], groups: [[1, 2], [2, 3]] })`),
    run("__r5", `JSON.stringify({ notes: [{ n: 1, size: "huge" }, { n: 2, size: "small" }, { n: 3, size: "small" }], groups: [[1], [2], [3]] })`),
    check(QUICK_NAMES.bad, `${plain("__r2")} && ${plain("__r3")} && ${plain("__r4")} && ${plain("__r5")} && [__r2, __r3, __r4, __r5].every((r) => r.asks === 1)`),
    `eval=(window.__quickDelay = 1500, ${ns}.quickWait = 300, "ok")`,
    run("__r6", good),
    `eval=(window.__quickDelay = 0, ${ns}.quickWait = 8000, "ok")`,
    check(QUICK_NAMES.slow, `${plain("__r6")} && __r6.asks === 1`),
  ];
  return steps;
}
