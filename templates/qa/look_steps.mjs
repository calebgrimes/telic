// look_steps.mjs: the click steps for the Look settings (text size, theme, buttons), shared by both test suites.
// lookSteps(check, c): c.gear = the gear button id, c.pop = the Settings popover id, c.ta = the comment field id, c.boxId = the comment box id,
// c.open = the steps that open the comment box (Point, then click a part). c.def = the theme a fresh look starts with ("light" for Site Review, "auto" for the app).
// c.autoSys = true when Auto follows the system theme (Site Review); in the app Auto follows the app's own theme.
// c.app (optional) = CSS selectors of the app's own content: a theme must not change them. c.appJs (optional) = a JS expression that gives the site's colors (Site Review). Each check name is also the name of a break in the suite.
export const LOOK_NAMES = {
  size: "the text size number sets the text size of the kit, and the saved size keeps its name",
  fit: "Extra large (21 px) still fits a 390 px window",
  themes: "Theme has only Light, Dark and Auto, and there is no accent color control",
  vars: "each theme sets its own colors, and Auto follows the system or the app",
  dark: "Dark sets real dark colors on the bar, with a hairline edge",
  contrast: "each theme keeps text at 4.5:1 or better",
  reload: "the look choice survives a reload",
  reset: "Reset look returns to Small and the first theme",
  app: "a theme never changes the app's own content, only the kit's own parts",
  def: "with no saved choice the text size starts at Small",
  pt: "the text size number steps, takes a typed value, and keeps its range",
  ptReload: "a typed text size number survives a reload",
  shadow: "the Shadows switch takes the shadow off the Settings panel and says On or Off in words",
  motion: "the Motion switch stops the bar button transitions",
  outline: "the High contrast outlines switch gives the bar buttons and the panel a thick border",
  noborder: "the bar buttons have no border and no shadow",
  dot: "a selected bar button shows a tint and a dot under its icon, and an unselected one shows none",
  styles: "each button style gives the bar buttons its own look, and the choice shows as selected",
  agent: "the AI agent's color shows only on its own mark, and every selected control stays blue",
  bsize: "the Button size slider changes the size of a bar button",
  round: "the Corner roundness slider changes the corners of a bar button, 0 is square",
  space: "the Spacing slider changes the gap between bar buttons",
  barh: "the Bar height slider changes the height of the bar",
  persist: "every control survives a reload",
  reset2: "Reset look returns every control to its start",
  old: "an older saved look loads, and bad saved values fall back to the defaults",
  oldTheme: "an older saved color theme loads as Light (teal, graphite) or Dark, and an older Ghost style loads as Soft pill",
  ctlApp: "no control changes the content of the app or the site",
  names: "every control in Settings has a name, takes the keyboard focus, and sits under its heading",
  scroll: "the Settings panel scrolls inside a short window and Reset look can be reached",
};
// 0.16: the names that replace some of the above when c.v2 is true (Site Review): one Button outlines switch, no style row.
export const LOOK_NAMES2 = {
  outline: "the Button outlines switch puts a hairline outline on each bar button, saves, and says On or Off in words",
  styles: "Settings has no button style row (Filled and Square are gone), and the switch for the buttons is named Button outlines, apart from the Outlines switch of the requests",
};
export function lookSteps(check, c) {
  const root = "document.documentElement", $ = (id) => `document.getElementById("${id}")`;
  const themes = ["light", "dark", "auto"];
  // WCAG contrast of the main pairs: text in a popover, a plain button, a filled button, a pressed button, and the orange badge.
  const contrast = `(() => { const px = (v) => { const m = v.match(/[\\d.]+/g).map(Number); return m.slice(0, 3).map((x) => { x /= 255; return x <= .03928 ? x / 12.92 : ((x + .055) / 1.055) ** 2.4; }); };
    const L = (v) => { const [r, g, b] = px(v); return .2126 * r + .7152 * g + .0722 * b; };
    const ratio = (a, b) => { const x = L(a), y = L(b); return (Math.max(x, y) + .05) / (Math.min(x, y) + .05); };
    const mk = (tag, cls, attrs) => { const e = document.createElement(tag); e.className = cls; for (const [k, v] of Object.entries(attrs || {})) e.setAttribute(k, v); ${$(c.pop)}.append(e); return e; };
    const els = [${$(c.pop)}, mk("button", "btn"), mk("button", "btn primary"), mk("button", "btn", { "aria-pressed": "true" }), mk("span", "badge")];
    const r = els.map((e) => { const s = getComputedStyle(e); return ratio(s.color, s.backgroundColor); }); els.slice(1).forEach((e) => e.remove()); return Math.min(...r); })()`;
  // the colors of the app's own content (c.app) plus the page background: the same in every theme
  const appSig = c.app ? `[${c.app.map((q) => JSON.stringify(q)).join(",")}].map((q) => { const s = getComputedStyle(document.querySelector(q)); return s.color + s.backgroundColor + s.borderTopColor; }).join("|") + getComputedStyle(document.body).backgroundColor` : '""';
  const ks = `parseFloat(getComputedStyle(${root}).getPropertyValue("--ks"))`, num = `document.getElementById("lookPt")`;
  const ptSet = (v) => `((v) => { ${num}.value = v; ${num}.dispatchEvent(new Event("change", { bubbles: true })); })("${v}")`; // a typed value, as a person types it
  // no saved choice: the text size starts at Small (13 px)
  const steps = [`eval=(localStorage.removeItem("kit.look"), "ok")`, "reload", "wait=800", `click=#${c.gear}`, "wait=300",
    check(LOOK_NAMES.def, `${root}.dataset.ks === "s" && Math.abs(${ks} - 13 / 15) < .001 && ${num}.value === "13" && ${root}.dataset.kt === "${c.def}" && document.querySelector('[data-lt="${c.def}"]').getAttribute("aria-pressed") === "true"`)];
  // the text size is one number: the four old preset sizes are typed values now, and each keeps its name on the root
  for (const v of [13, 15, 18, 21]) steps.push(`eval=(${ptSet(v)}, (window.__lookFs = window.__lookFs || {})["${v}"] = parseFloat(getComputedStyle(${$(c.ta)}).fontSize) + ":" + ${root}.dataset.ks, "ok")`);
  steps.push(check(LOOK_NAMES.size, `(() => { const f = (k) => parseFloat(__lookFs[k]); return f(13) < f(15) && f(15) < f(18) && f(18) < f(21) && f(15) === 20 && __lookFs[13].endsWith(":s") && __lookFs[15].endsWith(":m") && __lookFs[18].endsWith(":l") && __lookFs[21].endsWith(":xl"); })()`));
  const acc = `(() => { const t = document.createElement("i"); t.style.color = "var(--accent)"; document.body.append(t); const v = getComputedStyle(t).color; t.remove(); return v; })()`;
  steps.push(`eval=(${ptSet(15)}, ${root}.dataset.theme = "light", "ok")`); // the app has its own light/dark theme; pin it so Light is the light default
  const barQ0 = `document.querySelector(".bar")`;
  for (const k of themes) steps.push(`click=[data-lt="${k}"]`, `eval=((window.__lookTh = window.__lookTh || {})["${k}"] = { sig: ["--ink", "--card", "--panel", "--accent", "--good", "--pc-blue"].map((v) => getComputedStyle(${root}).getPropertyValue(v).trim()).join("|") + getComputedStyle(${$(c.pop)}).backgroundColor, on: document.querySelector('[data-lt="${k}"]').getAttribute("aria-pressed"), n: document.querySelectorAll('[data-lt][aria-pressed="true"]').length, set: ${root}.dataset.kt, c: ${contrast}, app: ${appSig}, bar: getComputedStyle(${barQ0}).backgroundColor, edge: getComputedStyle(${barQ0}).borderBottomColor, cs: getComputedStyle(${root}).colorScheme, ic: getComputedStyle(${$(c.gear)}).color }, "ok")`);
  steps.push(
    check(LOOK_NAMES.themes, `[...document.querySelectorAll("[data-lt]")].map((b) => b.dataset.lt).join() === "light,dark,auto" && [...document.querySelectorAll("#lookTheme button")].map((b) => b.textContent.trim()).join() === "Light,Dark,Auto" && !["kAccent", "kAccentV", "kAccentOff"].some((id) => document.getElementById(id)) && !document.querySelector('[data-lt="teal"], [data-lt="graphite"], [data-lt="hc"], [data-lt="blue"]')`),
    check(LOOK_NAMES.vars, `(() => { const t = __lookTh; return Object.keys(t).join() === "light,dark,auto" && Object.entries(t).every(([k, v]) => v.on === "true" && v.n === 1 && v.set === k) && t.light.sig !== t.dark.sig && t.auto.sig === (${c.autoSys ? 'matchMedia("(prefers-color-scheme: dark)").matches ? t.dark.sig : t.light.sig' : "t.light.sig"}); })()`),
    check(LOOK_NAMES.dark, `(() => { const d = __lookTh.dark, l = __lookTh.light, lum = (v) => { const m = v.match(/[\\d.]+/g).map(Number); return (m[0] + m[1] + m[2]) / 3; }; return d.bar === "rgb(28, 34, 42)" && lum(d.bar) < 60 && lum(d.ic) > 180 && d.edge === "rgba(232, 236, 240, 0.1)" && d.cs === "dark" && l.bar === "rgb(255, 255, 255)" && /^rgba\\(\\d+, \\d+, \\d+, 0\\.1\\)$/.test(l.edge) && l.cs === "light"; })()`),
    ...(c.app ? [check(LOOK_NAMES.app, `(() => { const t = Object.values(__lookTh); return new Set(t.map((v) => v.app)).size === 1 && t[0].app.length > 20; })()`)] : []),
    check(LOOK_NAMES.contrast, `Object.values(__lookTh).every((v) => v.c >= 4.5)`),
    `eval=(${ptSet(21)}, "ok")`, `click=[data-lt="dark"]`, "reload", "wait=800",
    check(LOOK_NAMES.reload, `${root}.dataset.ks === "xl" && ${root}.dataset.kt === "dark" && document.querySelector('[data-lt="dark"]').getAttribute("aria-pressed") === "true"`),
    "size=390x844", `click=#${c.gear}`, "wait=300", `eval=(${ptSet(21)}, "ok")`, "wait=200", `key=Escape`, ...c.open, "wait=600",
    check(LOOK_NAMES.fit, `(() => { const r = (id) => document.getElementById(id).getBoundingClientRect(), p = r("${c.boxId}"); return parseFloat(getComputedStyle(${$(c.ta)}).fontSize) > 26 && !document.getElementById("${c.boxId}").hidden && p.left >= 0 && p.right <= innerWidth + .5 && p.bottom <= innerHeight + .5 && ${root}.scrollWidth <= innerWidth; })()`),
    "key=Escape", "size=1000x700", `click=#${c.gear}`, "wait=300", `click=#lookReset`,
    check(LOOK_NAMES.reset, `${root}.dataset.ks === "s" && ${root}.dataset.kt === "${c.def}" && ${num}.value === "13" && document.querySelector('[data-lt="${c.def}"]').getAttribute("aria-pressed") === "true" && JSON.parse(localStorage.getItem("kit.look")).size === "s" && JSON.parse(localStorage.getItem("kit.look")).theme === "${c.def}"`),
    // the text size as a number: steppers, a typed value, the range
    `eval=(window.__pt = [], "ok")`,
    `click=#lookPtUp`, `eval=(__pt.push(${num}.value + ":" + ${root}.dataset.ks + ":" + Math.round(${ks} * 150)), "ok")`,
    `click=#lookPtDn`, `click=#lookPtDn`, `eval=(__pt.push(${num}.value), ${ptSet(99)}, __pt.push(${num}.value), ${ptSet(2)}, __pt.push(${num}.value), ${ptSet("abc")}, __pt.push(${num}.value), "ok")`,
    `eval=(${ptSet(21)}, __pt.push(${num}.value + ":" + ${root}.dataset.ks), ${ptSet(17)}, __pt.push(${num}.value + ":" + Math.round(${ks} * 150) + ":" + JSON.parse(localStorage.getItem("kit.look")).pt), "ok")`,
    check(LOOK_NAMES.pt, `JSON.stringify(__pt) === JSON.stringify(["14:c:140", "12", "24", "10", "10", "21:xl", "17:170:17"])`),
    "reload", "wait=800",
    check(LOOK_NAMES.ptReload, `${num}.value === "17" && Math.round(${ks} * 150) === 170 && ${root}.dataset.ks === "c" && JSON.parse(localStorage.getItem("kit.look")).pt === 17`),
  );
  // 0.12: the control panel. Motion goes off first, so every later measure is instant (the bar buttons otherwise fade for 150 ms).
  const G = $(c.gear), gs = (p) => `getComputedStyle(${G}).${p}`, barQ = `document.querySelector(".bar")`, popQ = $(c.pop), ps = (p) => `getComputedStyle(${popQ}).${p}`;
  const setv = (id, v) => `(() => { const e = ${$(id)}; e.value = "${v}"; e.dispatchEvent(new Event("input", { bubbles: true })); })()`, tog = (id) => `${$(id)}.click()`;
  const word = (id) => `getComputedStyle(document.querySelector("#${id} ~ .tv"), "::after").content`, h = `${G}.getBoundingClientRect().height`;
  const off = /^0s(, 0s)*$/, DEF = JSON.stringify({ size: "s", pt: 13, theme: c.def, ...(c.v2 ? { cb: null } : { style: "soft" }), kb: 100, round: null, kd: 100, kp: 100, shadow: true, motion: true, outline: false });
  const saved = `JSON.parse(localStorage.getItem("kit.look"))`, appNow = c.appJs || appSig;
  const bars = `["pointBtn", "toolBtn", "askBtn", "reqBtn", "gearBtn"].map((id) => document.getElementById(id)).filter(Boolean)`;
  steps.push(
    "size=1000x700", `eval=(${root}.dataset.theme = "light", "ok")`, `click=#${c.gear}`, "wait=300", `click=#lookReset`, "wait=400",
    `eval=(window.__b = { td: ${gs("transitionDuration")}, sh: ${ps("boxShadow")}, bw: ${gs("borderTopWidth")}, pw: ${ps("borderTopWidth")}, h: ${h}, gap: getComputedStyle(${barQ}).columnGap, bh: ${barQ}.getBoundingClientRect().height, nb: ${bars}.every((e) => { const s = getComputedStyle(e); return ["Top", "Right", "Bottom", "Left"].every((d) => s["border" + d + "Width"] === "0px") && s.boxShadow === "none"; }) && ${bars}.length >= 3 }, ${tog("kMotion")}, window.__m = { td: ${gs("transitionDuration")}, w: ${word("kMotion")} }, "ok")`,
    check(LOOK_NAMES.noborder, `__b.nb === true`),
    check(LOOK_NAMES.motion, `!${off}.test(__b.td) && ${off}.test(__m.td) && __m.w === '"Off"' && ${saved}.motion === false`),
    `eval=(window.__s = { a: ${ps("boxShadow")}, aw: ${word("kShadow")} }, ${tog("kShadow")}, __s.b = ${ps("boxShadow")}, __s.bw = ${word("kShadow")}, ${tog("kShadow")}, __s.c = ${ps("boxShadow")}, "ok")`,
    check(LOOK_NAMES.shadow, `__s.a !== "none" && __s.aw === '"On"' && __s.b === "none" && __s.bw === '"Off"' && __s.c === __s.a`),
    `eval=(${tog("kOutline")}, window.__o = { w: ${gs("borderTopWidth")}, c: ${gs("borderTopColor")}, p: ${ps("borderTopWidth")} }, ${tog("kOutline")}, __o.w2 = ${gs("borderTopWidth")}, "ok")`,
    c.v2 ? check(LOOK_NAMES2.outline, `__b.bw === "0px" && __b.pw === "1px" && __o.w === "1px" && __o.c !== "rgba(0, 0, 0, 0)" && __o.p === "1px" && __o.w2 === "0px"`) : check(LOOK_NAMES.outline, `__b.bw === "0px" && __b.pw === "1px" && __o.w === "2px" && __o.c === getComputedStyle(document.body).color && __o.p === "2px" && __o.w2 === "0px"`),
    // a selected bar button: Settings is open, so the gear is selected; Requests is closed
    `eval=(window.__d = { on: getComputedStyle(${G}, "::after").content, onw: getComputedStyle(${G}, "::after").width, onc: getComputedStyle(${G}, "::after").backgroundColor, bg: ${gs("backgroundColor")}, off: getComputedStyle(${$("reqBtn")}, "::after").content, offbg: getComputedStyle(${$("reqBtn")}).backgroundColor, acc: ${acc} }, "ok")`,
    check(LOOK_NAMES.dot, `__d.on === '""' && __d.onw === "4px" && __d.onc === __d.acc && __d.off === "none" && __d.bg !== "rgba(0, 0, 0, 0)" && __d.offbg === "rgba(0, 0, 0, 0)"`),
    `eval=(window.__st = {}, "ok")`,
  );
  const R = $("reqBtn"), rs = (p) => `getComputedStyle(${R}).${p}`; // the Requests button is not selected, so its own style shows
if (!c.v2) for (const k of ["soft", "outline", "filled", "square"]) steps.push(`click=[data-lb="${k}"]`, `eval=(__st["${k}"] = { bg: ${rs("backgroundColor")}, bw: ${rs("borderTopWidth")}, bc: ${rs("borderTopColor")}, r: parseFloat(${rs("borderTopLeftRadius")}), on: document.querySelector('[data-lb="${k}"]').getAttribute("aria-pressed"), n: document.querySelectorAll('[data-lb][aria-pressed="true"]').length, set: ${root}.dataset.kb, rowOn: document.querySelectorAll('#lookStyle button').length }, "ok")`);
  const brand = { claude: "rgb(217, 119, 87)", codex: "rgb(17, 17, 17)", gemini: "rgb(66, 133, 244)", other: "rgb(61, 72, 82)" };
  // every element of the bar and the panel that wears the brand color of the chosen agent must sit inside the agent's own mark
  const agentEval = `(async () => { const out = {}, B = ${JSON.stringify(brand)}; for (const a of ["claude", "codex", "gemini", "other"]) { document.querySelector('[data-ag="' + a + '"]').click(); await new Promise((r) => setTimeout(r, 60)); const hit = []; for (const e of document.querySelectorAll(".bar, .bar *, #${c.pop}, #${c.pop} *")) { const s = getComputedStyle(e); if ([s.color, s.backgroundColor, s.borderTopColor, s.outlineColor, s.fill, s.stroke].includes(B[a])) hit.push(e); } const m = getComputedStyle(document.querySelector("#pointBtn .ic path")), g = getComputedStyle(document.querySelector('[data-ag="' + a + '"] .lg path')); out[a] = { scan: hit.length >= 2 && hit.every((e) => e.closest("${c.v2 ? "#pointBtn .ic, #agMenu .lg, #agBtn .lg" : "#pointBtn .ic, #lookAgent .lg"}")), mark: [m.fill, m.stroke].join(" ").includes(B[a]), seg: [g.fill, g.stroke].join(" ").includes(B[a]), logos: document.querySelectorAll("${c.v2 ? "#agMenu .lg" : "#lookAgent .lg"}").length, shown: getComputedStyle(document.querySelector('[data-ag="' + a + '"] .lg')).display, sw: getComputedStyle(${$("kShadow")}.nextElementSibling).backgroundColor, tab: getComputedStyle(${c.v2 ? 'document.getElementById("gearBtn")' : `document.querySelector('[data-lt][aria-pressed="true"]')`}, "::after").backgroundColor }; } window.__ag = out; return "ok"; })()`;
  steps.push(
    ...(c.v2 ? [check(LOOK_NAMES2.styles, `(() => { const tl = [...document.querySelectorAll(".look .tl")].map((e) => e.textContent.trim()); return !document.querySelector("[data-lb]") && !document.getElementById("lookStyle") && !/Filled|Square/.test(document.getElementById("${c.pop}").textContent) && tl.includes("Button outlines") && new Set(tl).size === tl.length; })()`)] : [check(LOOK_NAMES.styles, `(() => { const t = __st, clear = "rgba(0, 0, 0, 0)", ink = getComputedStyle(document.body).color; return Object.keys(t).join() === "soft,outline,filled,square" && Object.entries(t).every(([k, v]) => v.on === "true" && v.n === 1 && v.set === k && v.rowOn === 4) && t.soft.bg === clear && t.soft.bw === "0px" && t.soft.r >= 15 && t.outline.bg === clear && t.outline.bw === "1px" && t.filled.bg === ink && t.filled.bw === "0px" && t.square.r === 0 && t.square.bg !== clear && new Set(Object.values(t).map((v) => [v.bg, v.bw, v.bc, v.r].join("|"))).size === 4; })()`)]),
    ...(c.v2 ? [] : [`click=[data-lb="soft"]`]),
    // the AI agent: its brand color shows on its own mark only (the Point button and the chosen name); every selected control stays blue
    `eval=(window.__ag0 = getComputedStyle(${root}).getPropertyValue("--accent").trim(), ${agentEval}, "ok")`, "wait=700",
    `click=[data-lt="dark"]`, ...(c.v2 ? ["click=#agBtn"] : []), `click=[data-ag="codex"]`, "wait=100",
    `eval=(window.__agd = [getComputedStyle(document.querySelector("#pointBtn .ic path")).fill, getComputedStyle(document.querySelector('[data-ag="codex"] .lg path')).fill], "ok")`,
    ...(c.v2 ? ["click=#agBtn"] : []), `click=[data-ag="claude"]`, `click=[data-lt="${c.def}"]`,
    check(LOOK_NAMES.agent, `(() => { const a = ${acc}; return Object.keys(__ag).length === 4 && Object.values(__ag).every((v) => v.scan && v.mark && v.seg && v.logos === 4 && v.shown === "block" && v.sw === a && v.tab === a) && getComputedStyle(${root}).getPropertyValue("--accent").trim() === __ag0 && __agd.every((x) => x === "rgb(255, 255, 255)"); })()`),
    `eval=(window.__z = [${setv("kbSize", 80)}, ${h}, ${setv("kbSize", 100)}, ${h}, ${setv("kbSize", 140)}, ${h}].filter((x) => typeof x === "number"), "ok")`,
    check(LOOK_NAMES.bsize, `__z[0] < __z[1] && __z[1] < __z[2] && ${$("kbSizeV")}.textContent === "140%" && ${saved}.kb === 140`),
    `eval=(${setv("kbSize", 100)}, window.__r = [${setv("kRound", 0)}, ${gs("borderTopLeftRadius")}, ${setv("kRound", 50)}, ${gs("borderTopLeftRadius")}, ${setv("kRound", 100)}, ${gs("borderTopLeftRadius")}].filter((x) => typeof x === "string"), "ok")`,
    check(LOOK_NAMES.round, `JSON.stringify(__r) === JSON.stringify(["0px", "12.5px", "999px"]) && ${saved}.round === 100`),
    `eval=(window.__g = [${setv("kSpace", 50)}, getComputedStyle(${barQ}).columnGap, ${setv("kSpace", 100)}, getComputedStyle(${barQ}).columnGap, ${setv("kSpace", 150)}, getComputedStyle(${barQ}).columnGap].filter((x) => typeof x === "string").map(parseFloat), "ok")`,
    check(LOOK_NAMES.space, `__g[0] < __g[1] && __g[1] < __g[2] && __g[1] === parseFloat(__b.gap)`),
    `eval=(window.__w = [${setv("kBar", 50)}, ${barQ}.getBoundingClientRect().height, ${setv("kBar", 100)}, ${barQ}.getBoundingClientRect().height, ${setv("kBar", 200)}, ${barQ}.getBoundingClientRect().height].filter((x) => typeof x === "number"), "ok")`,
    check(LOOK_NAMES.barh, `__w[0] < __w[1] && __w[1] < __w[2] && Math.abs(__w[1] - __b.bh) < 1`),
    // the content of the app (or the site) does not move under any control
    `eval=(${tog("kMotion")}, window.__a0 = ${appNow}, "ok")`,
    ...(c.v2 ? [] : [`click=[data-lb="filled"]`]), `click=[data-lt="dark"]`, `eval=(${setv("kbSize", 140)}, ${setv("kRound", 0)}, ${setv("kSpace", 150)}, ${setv("kBar", 200)}, ${tog("kShadow")}, ${tog("kOutline")}, ${tog("kMotion")}, window.__a1 = ${appNow}, "ok")`,
    check(LOOK_NAMES.ctlApp, `__a0.length > 4 && __a0 === __a1`),
    // saved, reloaded, reset
    ...(c.v2 ? [] : [`click=[data-lb="outline"]`]), `eval=(${setv("kbSize", 120)}, ${setv("kRound", 40)}, ${setv("kSpace", 70)}, ${setv("kBar", 150)}, ${tog("lblChk")}, "ok")`,
    "reload", "wait=800", `click=#${c.gear}`, "wait=300",
    check(LOOK_NAMES.persist, `(() => { const l = ${saved}, v = (id) => document.getElementById(id).value; return ${c.v2 ? "true" : 'l.style === "outline"'} && l.theme === "dark" && l.kb === 120 && l.round === 40 && l.kd === 70 && l.kp === 150 && l.shadow === false && l.motion === false && l.outline === true && ${c.v2 ? "true" : `document.querySelector('[data-lb="outline"]').getAttribute("aria-pressed") === "true"`} && document.querySelector('[data-lt="dark"]').getAttribute("aria-pressed") === "true" && ${root}.dataset.kt === "dark" && v("kbSize") === "120" && v("kRound") === "40" && v("kSpace") === "70" && v("kBar") === "150" && !${$("kShadow")}.checked && !${$("kMotion")}.checked && ${$("kOutline")}.checked && ${c.v2 ? `${root}.dataset.ko === "1"` : `${root}.dataset.kb === "outline"`} && ${gs("borderTopLeftRadius")} === "10px" && document.body.classList.contains("labels"); })()`),
    `click=#lookReset`, "wait=400",
    check(LOOK_NAMES.reset2, `JSON.stringify(${saved}) === ${JSON.stringify(DEF)} && ${ps("boxShadow")} !== "none" && !${off}.test(${gs("transitionDuration")}) && ${$("kShadow")}.checked && ${$("kMotion")}.checked && !${$("kOutline")}.checked && ${$("kbSize")}.value === "100" && ${$("kRound")}.value === "100" && ${$("kSpace")}.value === "100" && ${$("kBar")}.value === "100" && ${c.v2 ? "true" : `document.querySelector('[data-lb="soft"]').getAttribute("aria-pressed") === "true"`} && document.querySelector('[data-lt="${c.def}"]').getAttribute("aria-pressed") === "true" && !document.body.classList.contains("labels")`),
    // an older saved look (no new keys) loads; bad values fall back
    `eval=(localStorage.setItem("kit.look", JSON.stringify({ size: "m", pt: 15, theme: "teal", accent: "#cc79a7" })), "ok")`, "reload", "wait=800",
    check(LOOK_NAMES.old, `JSON.stringify(${saved}) === JSON.stringify({ ...JSON.parse(${JSON.stringify(DEF)}), size: "m", pt: 15, theme: "light" })`),
    `eval=(localStorage.setItem("kit.look", JSON.stringify({ style: "zzz", kb: 9999, round: "x", kd: -5, accent: "red", shadow: "no", outline: "yes", pt: "abc", theme: "neon" })), "ok")`, "reload", "wait=800",
    check(LOOK_NAMES.old, `JSON.stringify(${saved}) === JSON.stringify({ ...JSON.parse(${JSON.stringify(DEF)}), kb: 140, kd: 50 })`),
    // older color themes: teal and graphite are Light, Dark stays Dark; an older Ghost style is the plain Soft pill
    `eval=(localStorage.setItem("kit.look", JSON.stringify({ theme: "teal", style: "ghost" })), "ok")`, "reload", "wait=800",
    `eval=(localStorage.setItem("__ot", ${saved}.theme + ":" + ${c.v2 ? `${saved}.outline` : `${saved}.style`} + ":" + ${root}.dataset.kt + ":" + ${c.v2 ? `${root}.dataset.ko` : `${root}.dataset.kb`}), localStorage.setItem("kit.look", JSON.stringify({ theme: "graphite" })), "ok")`, "reload", "wait=800",
    `eval=(localStorage.setItem("__ot", localStorage.getItem("__ot") + "|" + ${saved}.theme + ":" + ${root}.dataset.kt), localStorage.setItem("kit.look", JSON.stringify({ theme: "dark" })), "ok")`, "reload", "wait=800",
    `eval=(localStorage.setItem("__ot", localStorage.getItem("__ot") + "|" + ${saved}.theme + ":" + ${root}.dataset.kt), "ok")`,
    `click=#${c.gear}`, "wait=300",
    check(LOOK_NAMES.oldTheme, `localStorage.getItem("__ot") === "${c.v2 ? "light:false:light:0" : "light:soft:light:soft"}|light:light|dark:dark" && document.querySelector('[data-lt="dark"]').getAttribute("aria-pressed") === "true"`),
    `eval=(localStorage.removeItem("__ot"), "ok")`,
    `click=#lookReset`, "wait=300",
    check(LOOK_NAMES.names, `(() => { const p = ${popQ}, els = [...p.querySelectorAll("input, button, select")], nm = (e) => e.getAttribute("aria-label") || (e.labels && e.labels[0] && e.labels[0].textContent.trim()) || e.textContent.trim(), hs = [...p.querySelectorAll(".look h4")]; return els.length > 20 && els.every((e) => nm(e) && e.tabIndex >= 0 && !e.disabled) && hs.map((x) => x.textContent).join() === "Text,Buttons,Color,Layout,Behavior" && hs.every((x) => parseFloat(getComputedStyle(x).fontSize) >= parseFloat(getComputedStyle(p).fontSize)); })()`),
    "key=Escape", "size=1000x420", `click=#${c.gear}`, "wait=300",
    `eval=(window.__sc = (() => { const p = ${popQ}; p.scrollTop = 0; const r = p.getBoundingClientRect(), ov = getComputedStyle(p).overflowY, tall = p.scrollHeight > p.clientHeight; document.getElementById("lookReset").scrollIntoView({ block: "nearest" }); const b = document.getElementById("lookReset").getBoundingClientRect(); return { ov, tall, fit: r.bottom <= innerHeight + .5, reach: b.top >= 0 && b.bottom <= innerHeight + .5 }; })(), "ok")`,
    check(LOOK_NAMES.scroll, `__sc.ov === "auto" && __sc.tall && __sc.fit && __sc.reach`),
    "key=Escape", "size=1000x700", `click=#${c.gear}`, "wait=300", `click=#lookReset`, "key=Escape",
  );
  return steps;
}
