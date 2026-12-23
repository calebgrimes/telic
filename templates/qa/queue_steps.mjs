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
