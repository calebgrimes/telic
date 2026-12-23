// Fake desktop layer, for previews and click tests only. It stands in for `claude.use("desktop")`
// so the page runs in plain headless Chrome. It runs no real command and touches no real file.
// It records what the page asks for, so tests can check it:
//   window.__runs   every command the page runs, as one string ("claude --bg -n ...")
//   window.__argv   the same, as the raw argument lists
//   window.__bg     each brief given to `claude --bg`; window.__cwds the folder of each; window.__bgFail = true makes the start fail
//   window.__pty    every write to a fake terminal; window.__ptySpawns counts them
//   window.__menu   the last right-click menu (an item's click() can be called)
//   window.__sizeAsks / __haiku  the prompts of the quick step (ONE per batch; claude or gemini), and the answer it gets; __quickDelay = ms the answer takes
//   window.__agents the fake `claude agents --json` list (set it to test worker reuse)
//   window.__ledger the text of changes.md (build_preview.py fills it from the real file)
//   window.__files  invented sample files by name, from qa/sample/ (build_preview.py fills it). Never put real data there.
//   window.__mem    files the page writes (full path -> text), for example the Claude asks folder. Tests put questions here.
(() => {
  const HOME = "/Users/example";
  window.__runs = []; window.__argv = []; window.__bg = []; window.__cwds = []; window.__pty = []; window.__ptySpawns = 0;
  window.__agents = window.__agents || [];
  window.__sizeAsks = []; // each prompt of the quick step; set window.__haiku to its answer, for example '{"notes":[{"n":1,"size":"large"}],"groups":[[1]]}'
  window.__waiting = window.__waiting || false; // true: the change worker waits on a question
  window.__sess = undefined; // the status in the worker's session file, in place of what __waiting gives; null: there is no file
  window.__mem = window.__mem || {}; window.__mt = {}; window.__tick = 0;
  try { Object.assign(window.__mem, JSON.parse(localStorage.getItem("fake.mem") || "{}")); } catch {} // a test can seed files that are there before the page starts
  // A test writes a question as tools/ask.py would, with a new mtime so the page sees it.
  window.__put = (p, text) => { window.__mem[p] = text; window.__mt[p] = ++window.__tick; };
  const proc = (out, code = 0, delay = 5) => {
    const h = {};
    const p = { stdout: { on: (e, f) => (h.out = f) }, stderr: { on: (e, f) => (h.err = f) }, stdin: { write: async () => {}, end: async () => {} },
      on: (e, f) => (h[e] = f), kill: async () => {}, pid: Promise.resolve(4242) };
    setTimeout(() => { h.out && h.out(out); h.close && h.close(code, null); }, delay);
    return p;
  };
  window.__deskFake = {
    install: { state: async () => "installed", request: async () => "installed" },
    // window.__granted = false before load: full access starts off, and a request (from a click) turns it on
    permissions: { state: async () => ({ "full-access": window.__granted === false ? "prompt" : "granted" }), request: async () => { window.__granted = true; return { "full-access": "granted" }; }, manage: async () => {} },
    window: { setOptions: async () => ({ applied: "now", reloading: false }), getOptions: async () => ({ options: {}, applied: {} }),
      getBounds: async () => ({ x: 0, y: 0, width: 1000, height: 700 }), place: async (p) => ({ width: p.width || 1000, height: p.height || 700 }) },
    app: { dock: { setIcon: async () => ({ written: false }), setBadge: async () => true } },
    os: { platform: async () => "darwin", homedir: async () => HOME },
    notification: { show: async () => {} },
    shell: { openPath: async () => {}, showItemInFolder: async () => {}, trashItem: async () => {} },
    Menu: { popup: async (items) => { window.__menu = items; }, setApplicationMenu: async () => {} },
    tray: { set: async () => true, remove: async () => {} },
    fs: {
      exists: async (p) => p === HOME + "/.local/bin/claude" || p in window.__mem || String(p).split("/").pop() in (window.__files || {}),
      readFile: async (p) => {
        const slow = String(p).includes("/threads/") && Number(localStorage.getItem("fake.threadDelay")); if (slow) await new Promise((r) => setTimeout(r, slow)); // ms: the first read of a thread is late
        if (p in window.__mem) return window.__mem[p];
        if (String(p).endsWith("/changes.md")) return window.__ledger || "# Change ledger\n\n## Rows\n| # | Request | Status | Where |\n|---|---|---|---|\n";
        if (String(p).includes("/.claude/sessions/")) { if (window.__sess === null) throw new Error("ENOENT: " + p); return JSON.stringify({ status: window.__sess || (window.__waiting ? "waiting" : "busy") }); }
        const name = String(p).split("/").pop(); // invented sample data from qa/sample/, by file name
        if (window.__files && name in window.__files) return window.__files[name];
        throw new Error("ENOENT: " + p);
      },
      // An in-memory folder: writeFile, rename, readdir and stat work on window.__mem; mtimeMs counts each write.
      writeFile: async (p, d) => { window.__mem[p] = String(d); window.__mt[p] = ++window.__tick; },
      rename: async (a, b) => { if (!(a in window.__mem)) throw new Error("ENOENT: " + a); window.__mem[b] = window.__mem[a]; window.__mt[b] = ++window.__tick; delete window.__mem[a]; },
      readdir: async (d) => Object.keys(window.__mem).filter((p) => p.slice(0, p.lastIndexOf("/")) === d).map((p) => ({ name: p.split("/").pop(), isFile: true, isDirectory: false })),
      stat: async (p) => { if (!(p in window.__mem)) throw new Error("ENOENT"); return { mtimeMs: window.__mt[p] || 1, size: window.__mem[p].length, isFile: true }; },
      mkdir: async () => {},
    },
    childProcess: {
      exec: async (cmd) => ({ stdout: cmd.includes("command -v claude") ? HOME + "/.local/bin/claude\n" : "", stderr: "", code: 0, signal: null, truncated: false }),
      spawn: (sh, args, opts) => {
        const a = args.slice(2).map((x) => x.replace(HOME + "/.local/bin/claude", "claude")); // drop "-lc" and the exec line
        window.__runs.push(a.join(" ")); window.__argv.push(a);
        if (a.includes("agents")) return proc(JSON.stringify(window.__agents));
        if ((a[0] === "claude" || a[0] === "gemini") && a.includes("-p")) { window.__sizeAsks.push(a[0] === "gemini" ? a[a.indexOf("-p") + 1] : a.at(-1)); return proc(window.__haiku || "", 0, window.__quickDelay || 5); } // the quick step
        if (a.includes("--bg") && window.__bgFail) return proc("Workspace not trusted", 1); // a test sets window.__bgFail: the start fails
        if (a.includes("--bg")) { window.__bg.push(a.at(-1)); window.__cwds.push(opts && opts.cwd); return proc("Started in the background. claude attach f0f0f0f0\n"); }
        return proc("");
      },
    },
    pty: {
      spawn: (file, args) => {
        window.__ptySpawns++; window.__runs.push(args.slice(2).join(" "));
        const h = {};
        setTimeout(() => h.data && h.data("\x1b[2J fake attach screen"), 30);
        return { pid: Promise.resolve(4343), onData: (f) => (h.data = f), onExit: (f) => (h.exit = f), onError: () => {},
          write: async (d) => { window.__pty.push(d); }, resize: async () => {}, kill: async () => { h.exit && h.exit({ exitCode: 0 }); } };
      },
    },
  };
})();
