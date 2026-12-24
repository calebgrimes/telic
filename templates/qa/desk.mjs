// desk.mjs: see and drive the app from the command line, with the fake desktop layer (qa/fake.js) in headless Chrome.
// It builds qa/preview.html first, runs your steps in ONE page session, and prints what happened.
//
//   node qa/desk.mjs [--size 1000x700] [--hash qa] STEP...
//
// STEPs (one argument each):
//   shot=out.png        screenshot of the page
//   click=CSS           click the first visible element that matches
//   clicktext=WORDS     click the first visible button whose text contains WORDS
//   type=CSS::TEXT      click the field, then type TEXT
//   key=Escape          press a key (also key=Meta+Enter, key=Enter, key=Tab, key=ArrowLeft, key=ArrowRight, key=q, key=?)
//   rightclick=CSS      right-click the element (the page's context menu goes to window.__menu)
//   shiftclick=CSS      click the element with Shift held (group select)
//   drag=CSS            real mouse drag of a frame around the element, 12 px outside each corner (drag select)
//   drag=A::B           real mouse drag from 6 px above-left of A to 6 px below-right of B (A and B are CSS)
//   drag=@A::B          real mouse drag from the center of A (for example a link) to 6 px below-right of B
//   drag=X1,Y1,X2,Y2    real mouse drag between two points
//   size=WxH            change the window size (size=390x800)
//   reduce=on           turn on prefers-reduced-motion
//   wait=MS             wait
//   text=CSS            print the visible text of the element
//   state               print the title, the notes chip, open popovers and dialogs, and the page width
//   eval=JS             run JavaScript in the page and print the result
//   reload              load the page again (localStorage stays)
//   A CSS that starts with frame: looks inside the page's first iframe (for example frame:h1). --url URL drives that page instead of qa/preview.html.
//
// Pass any --hash (for example --hash qa) to keep the What's new tour shut. #dark and #light force a theme.
// Limit: this drives the fake layer, not the installed app. Check the real app with screencapture (see README.md).
import { spawn, execFileSync } from "node:child_process";
import { readFileSync, writeFileSync, mkdtempSync, existsSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, dirname } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const CHROME = process.env.CHROME || "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome";
const args = process.argv.slice(2);
let size = "1000x700", hash = "", url = "";
const steps = [];
for (let i = 0; i < args.length; i++) {
  if (args[i] === "--size") size = args[++i];
  else if (args[i] === "--hash") hash = args[++i];
  else if (args[i] === "--url") url = args[++i];
  else steps.push(args[i]);
}
if (!steps.length) { console.error(readFileSync(fileURLToPath(import.meta.url), "utf8").split("\n").slice(1, 26).map((l) => l.replace(/^\/\/ ?/, "")).join("\n")); process.exit(2); }
const [W, H] = size.split("x").map(Number);

const file = url ? "" : execFileSync("python3", [join(here, "build_preview.py")], { encoding: "utf8" }).trim(); // --url: drive another page (the Site Review test)
const FIND = (sel) => `((s) => s.startsWith("frame:") ? document.querySelector("iframe")?.contentDocument?.querySelector(s.slice(6)) : document.querySelector(s))(${JSON.stringify(sel)})`;
const RECT = "((e) => { const r = e.getBoundingClientRect(), f = e.ownerDocument.defaultView.frameElement, o = f ? f.getBoundingClientRect() : { left: 0, top: 0 }; return { left: r.left + o.left, top: r.top + o.top, right: r.right + o.left, bottom: r.bottom + o.top, width: r.width, height: r.height }; })";

const dir = mkdtempSync(join(tmpdir(), "desk-"));
const chrome = spawn(CHROME, ["--headless=new", "--disable-gpu", "--hide-scrollbars", `--window-size=${W},${H}`, "--remote-debugging-port=0", `--user-data-dir=${dir}`, "about:blank"], { stdio: "ignore" });
let done = false;
async function finish(code) { // also on Ctrl-C or a kill, so a stopped run leaves no profile behind
  if (done) return; done = true;
  chrome.kill();
  if (chrome.exitCode === null && chrome.signalCode === null) await new Promise((r) => { chrome.once("exit", r); setTimeout(r, 3000); });
  rmSync(dir, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 }); // each run makes a new Chrome profile; left behind, a test loop fills the disk
  process.exit(code);
}
for (const s of ["SIGINT", "SIGTERM", "SIGHUP"]) process.on(s, () => finish(130));
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
async function port() {
  for (let i = 0; i < 100; i++) { const f = join(dir, "DevToolsActivePort"); if (existsSync(f)) return readFileSync(f, "utf8").split("\n")[0]; await sleep(100); }
  throw new Error("Chrome did not start. Set CHROME to the Chrome program path.");
}
let code = 0;
try {
  const p = await port();
  const list = await (await fetch(`http://127.0.0.1:${p}/json/list`)).json();
  const ws = new WebSocket(list.find((t) => t.type === "page").webSocketDebuggerUrl);
  await new Promise((r, j) => { ws.onopen = r; ws.onerror = j; });
  let id = 0; const wait = new Map();
  ws.onmessage = (m) => { const d = JSON.parse(m.data); if (d.id && wait.has(d.id)) { wait.get(d.id)(d); wait.delete(d.id); } };
  const cdp = (method, params = {}) => new Promise((res, rej) => { const n = ++id; wait.set(n, (d) => (d.error ? rej(new Error(d.error.message)) : res(d.result))); ws.send(JSON.stringify({ id: n, method, params })); });
  const ev = async (expr) => { const r = await cdp("Runtime.evaluate", { expression: expr, awaitPromise: true, returnByValue: true }); if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || "page error"); return r.result.value; };
  await cdp("Page.enable");
  await cdp("Emulation.setDeviceMetricsOverride", { width: W, height: H, deviceScaleFactor: 1, mobile: false });
  await cdp("Page.navigate", { url: (url || "file://" + file) + (hash ? "#" + hash : "") });
  await sleep(1200);
  const mouse = async (x, y, button = "left") => { for (const type of ["mouseMoved", "mousePressed", "mouseReleased"]) await cdp("Input.dispatchMouseEvent", { type, x, y, button, clickCount: 1 }); };
  const center = (js) => ev(`(() => { const e = ${js}; if (!e) return null; if (e.closest(".pop")) e.scrollIntoView({ block: "nearest" }); const r = ${RECT}(e); return r.width && r.height ? [r.left + r.width / 2, r.top + r.height / 2] : null; })()`);
  for (const step of steps) {
    const eq = step.indexOf("="), name = eq < 0 ? step : step.slice(0, eq), val = eq < 0 ? "" : step.slice(eq + 1);
    if (name === "shot") { const r = await cdp("Page.captureScreenshot", { format: "png" }); writeFileSync(val, Buffer.from(r.data, "base64")); console.log("✔ shot " + val); }
    else if (name === "click" || name === "clicktext" || name === "rightclick") {
      const js = name === "clicktext" ? `[...document.querySelectorAll("button")].find((b) => b.offsetParent && b.textContent.includes(${JSON.stringify(val)}))` : FIND(val);
      const c = await center(js);
      if (!c) { console.log(`✖ ${name} ${val}: nothing visible matches`); code = 1; } else { await mouse(...c, name === "rightclick" ? "right" : "left"); await sleep(250); console.log(`✔ ${name} ${val}`); }
    }
    else if (name === "shiftclick") {
      const c = await center(FIND(val));
      if (!c) { console.log(`✖ shiftclick ${val}: nothing visible matches`); code = 1; }
      else { for (const type of ["mouseMoved", "mousePressed", "mouseReleased"]) await cdp("Input.dispatchMouseEvent", { type, x: c[0], y: c[1], button: "left", clickCount: 1, modifiers: 8 }); await sleep(250); console.log("✔ shiftclick " + val); }
    }
    else if (name === "drag") {
      let p = /^[\d.]+,[\d.]+,[\d.]+,[\d.]+$/.test(val) ? val.split(",").map(Number) : await ev(`(() => { const [a, b] = ${JSON.stringify(val.replace(/^@/, "").split("::"))}.map((s) => s.startsWith("frame:") ? document.querySelector("iframe")?.contentDocument?.querySelector(s.slice(6)) : document.querySelector(s)); if (!a) return null; const r = ${RECT}(a), q = ${RECT}(b || a), o = b ? 6 : 12; return ${JSON.stringify(val.startsWith("@"))} ? [(r.left + r.right) / 2, (r.top + r.bottom) / 2, q.right + 6, q.bottom + 6] : [r.left - o, r.top - o, q.right + o, q.bottom + o]; })()`);
      if (!p) { console.log(`✖ drag ${val}: nothing visible matches`); code = 1; }
      else {
        await cdp("Input.dispatchMouseEvent", { type: "mouseMoved", x: p[0], y: p[1] });
        await cdp("Input.dispatchMouseEvent", { type: "mousePressed", x: p[0], y: p[1], button: "left", clickCount: 1 });
        for (let i = 1; i <= 10; i++) await cdp("Input.dispatchMouseEvent", { type: "mouseMoved", x: p[0] + (p[2] - p[0]) * i / 10, y: p[1] + (p[3] - p[1]) * i / 10, button: "left", buttons: 1 });
        await cdp("Input.dispatchMouseEvent", { type: "mouseReleased", x: p[2], y: p[3], button: "left", clickCount: 1 });
        await sleep(250); console.log("✔ drag " + val);
      }
    }
    else if (name === "type") {
      const [sel, ...rest] = val.split("::");
      const c = await center(FIND(sel));
      if (!c) { console.log(`✖ type ${sel}: nothing visible matches`); code = 1; } else { await mouse(...c); await cdp("Input.insertText", { text: rest.join("::") }); console.log(`✔ type ${sel}`); }
    }
    else if (name === "key") {
      const mods = val.split("+"), k = mods.pop(), md = mods.reduce((n, m) => n | ({ Alt: 1, Control: 2, Meta: 4, Shift: 8 }[m] || 0), 0); // key=Meta+Enter
      const kc = /^[a-z]$/i.test(k) ? "Key" + k.toUpperCase() : /^\d$/.test(k) ? "Digit" + k : k; // key=Alt+c sends code KeyC, as a real keyboard does
      const named = { Enter: [13, "\r"], Escape: [27], Tab: [9], ArrowLeft: [37], ArrowRight: [39] }[k] || [k.toUpperCase().charCodeAt(0), k];
      await cdp("Input.dispatchKeyEvent", { type: "keyDown", key: k, code: kc, modifiers: md, windowsVirtualKeyCode: named[0], text: md ? undefined : named[1] });
      await cdp("Input.dispatchKeyEvent", { type: "keyUp", key: k, code: kc, modifiers: md, windowsVirtualKeyCode: named[0] });
      await sleep(150); console.log("✔ key " + val);
    }
    else if (name === "size") { const [w, h] = val.split("x").map(Number); await cdp("Emulation.setDeviceMetricsOverride", { width: w, height: h, deviceScaleFactor: 1, mobile: false }); await sleep(300); console.log("✔ size " + val); } // size=390x800
    else if (name === "reduce") { await cdp("Emulation.setEmulatedMedia", { features: [{ name: "prefers-reduced-motion", value: "reduce" }] }); await sleep(200); console.log("✔ reduce"); }
    else if (name === "reload") { await cdp("Page.reload"); await sleep(1200); console.log("✔ reload"); }
    else if (name === "wait") await sleep(Number(val) || 500);
    else if (name === "text") console.log(await ev(`(document.querySelector(${JSON.stringify(val)}) || {}).innerText ?? "(no match)"`));
    else if (name === "state") console.log(await ev(`JSON.stringify({ title: document.title, theme: document.documentElement.dataset.theme || "auto", notes: document.getElementById("qSend").hidden ? 0 : document.getElementById("qSend").textContent, pointing: document.body.classList.contains("pointing"), open: [...document.querySelectorAll(".pop:not([hidden]), dialog[open]")].map((d) => d.id), pageWidth: document.documentElement.scrollWidth + "/" + innerWidth })`));
    else if (name === "eval") console.log(await ev(val));
    else { console.log("✖ unknown step " + step); code = 2; }
  }
  ws.close();
} catch (e) { console.log("✖ " + (e.message || e)); code = 1; }
await finish(code);
