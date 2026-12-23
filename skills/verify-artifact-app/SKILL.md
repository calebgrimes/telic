---
name: verify-artifact-app
description: Prove a feedback-loop app (a Claude artifact app or a Mac app) works before and after a change: verify.py --selftest (each check proven to fail on a broken page or file, including the asks card, the arrow, the What's new tour, reduced motion, the Mac app's debug port and isolation, Connect Claude's security rules, and pinned npm versions), the fake desktop layer preview (qa/fake.js + qa/build_preview.py), headless Chrome screenshots at desktop and phone width in light and dark, click tests (qa/desk.mjs, qa/clicks.mjs), the real Mac app with a temp HOME (qa/mac_app.py), and a look at the REAL installed artifact with screencapture. Use when someone says "check the app", "screenshot the app", "test the feedback controls", "test the feedback loop", "test the asks card", "test the tour", "does the installed app work", "does the Mac app work", or before any publish or merge of an app. NOT for building the app (use new-artifact-app) and NOT for plain web pages with no desktop layer (use a normal browser check).
---

# Verify a kit app

The checks run in layers: the page text, the page with a fake desktop layer, and the real app. A Mac app can be tested for real by a script; an installed artifact runs inside the Claude desktop app, where a test cannot reach, so only a screenshot checks it.

Templates for every file named here: `${CLAUDE_PLUGIN_ROOT}/templates/` (`verify.py`, `qa/fake.js`, `qa/build_preview.py`, `qa/desk.mjs`, `qa/clicks.mjs`, `qa/*_steps.mjs`, `qa/mac_app.py`). If the app lacks one, copy it and fill `{{APP_NAME}}`, `{{APP_DIR}}`, and `{{APP_SLUG}}`.

## Layer 1: page and file checks
```
python3 verify.py --selftest
```
- Done means 0 FAIL.
- Each check has a "break": a small change that damages a copy of the page (or of a file). `--selftest` runs each check on its broken copy and expects it to fail. A check that cannot fail proves nothing.
- Page checks include: the Claude asks card reads `<app>/ask` and writes answers with a temp file and a rename; a pointed name becomes a selector; `#claude-cursor` exists and the tour moves it; the tour has its nav bar, ring, card, Show it, list, Guide, and keys; reduced motion stops the pulse; WHATS_NEW and GUIDE are well formed (demo steps only move, ripple, say, wait); the change brief has ask.py and the right publish rule for each target; Connect Claude starts with Allow changes off.
- `FILE_CHECKS` run only when the app has the file: `electron/main.js` (debug port on 127.0.0.1 only and `APP_DEBUG_PORT=off`; no Node in the page; the Connect channel's token, Origin refusal, and mode 600), `electron/package.json` (exact npm versions), `tools/ask.py` (finds the app from APP_DIR, so it works from a worktree), and `tools/mcp_server.py` (answers initialize and tools/list).
- If you add a feature, add one check and one break for it to `CHECKS` (or `FILE_CHECKS`).
- Two checks look at the computer: the `claude` command exists, and `claude agents --json` gives a list.

## Layer 2: the page with the fake desktop layer
`qa/fake.js` stands in for `claude.use("desktop")`. It runs no real command and touches no real file. It records what the page asks for: `window.__runs` (commands), `__bg` (each new worker's brief), `__pty` (typing into a worker), `__menu` (the last right-click menu), `__agents` (the fake session list; set it to test reuse), `__waiting` (true: the worker waits on a question), and `__mem` (files the page writes, such as answers in `ask/`). `__put(path, text)` writes a question as `tools/ask.py` does; `__app.askDir()` gives the folder.

`qa/build_preview.py` writes `qa/preview.html`: the page, the fake layer, the real `changes.md`, and the invented sample files in `qa/sample/`. Never put real data in `qa/sample/`.

Screenshots (headless Chrome; set `CHROME` if Chrome is not in /Applications):
```
node qa/desk.mjs --hash light shot=/tmp/app-light.png
node qa/desk.mjs --hash dark shot=/tmp/app-dark.png
node qa/desk.mjs --size 400x820 --hash light shot=/tmp/app-phone-light.png
node qa/desk.mjs --size 400x820 --hash dark shot=/tmp/app-phone-dark.png
node qa/desk.mjs --hash tour-light wait=1500 shot=/tmp/app-tour.png
node qa/desk.mjs --hash dark "eval=__put(__app.askDir() + '/q-1.json', JSON.stringify({id: 'q-1', text: 'Should this move left?', point: '#reqBtn', choices: ['Yes', 'No']})), 'ok'" wait=1500 shot=/tmp/app-ask.png
```
Read every screenshot yourself. Check alignment, title size, clipping, both themes, and the `pageWidth` from the `state` step (the two numbers must match: no sideways scroll). Check that each state has a shape and a word, not only a color. In the tour shot, check that the ring sits on the part, the card does not cover it, and nothing covers the nav bar.

Click tests:
```
node qa/clicks.mjs
```
They drive Point and comment, one Send, the countdown and the send by timer (one new worker by name, with the ledger rules and the large-note rule in its brief), the stop while Requests is open, Edit and Delete, the Haiku size check (fake), a held note after a failed send that is not sent again, drag select (one box per part, a nested part not picked twice), Shift-click group select, right-click Change this app…, reuse of a running worker (one bracketed paste, then Enter), a worker that waits on a question (nothing typed), Requests as a ticket queue (views, select, Send, Clear, Delete with Undo, conversations, replies, questions, Send after, Pop up replies, Outlines), text size, theme, Claude asks (card, outline, Claude's arrow, the demo ghost, badge, a choice and a typed answer written back, a broken file skipped, Q and ✕), and the tour (nav bar, ring, card off the part, arrow, → keeps the nav bar still, Show it, Esc, seen count, catch-up list, Mark all as seen, ? Guide). Done means 0 FAIL. Add a step and a `check(...)` for each new control. To prove a test can fail, break the feature in a copy of the folder and run it there.

`desk.mjs` steps: `shot=`, `click=CSS`, `clicktext=WORDS`, `rightclick=CSS`, `shiftclick=CSS`, `drag=CSS`, `drag=A::B`, `drag=X1,Y1,X2,Y2`, `type=CSS::TEXT`, `key=`, `wait=`, `text=CSS`, `state`, `eval=JS`, `reload`. Run it with no steps for the list.

## Layer 3a: the real Mac app
```
python3 qa/mac_app.py
SHOTS=/tmp/mac-shots python3 qa/mac_app.py
```
It needs `npm install` in `electron/` and Python with Playwright. It copies the app into a temp HOME with a stub `claude` that only logs, starts Electron with a random debug port, and checks: the desktop shim and the window buttons; a terminal through `/usr/bin/script`; Send queue with the Mac brief; `tools/ask.py --wait` gets a choice and a typed answer through the page, with the outline, the badge, and a notification; `tools/app_drive.py` cursor, mark, and shot; the tour; live reload; and Connect Claude when `tools/mcp_server.py` exists (initialize, tools/list, a read call, Allow changes off refuses, a wrong token and a web page refused, `.connect.json` mode 600). Done means 0 FAIL.

## Layer 3b: the real installed artifact
The fake layer cannot prove the real one. After the person installed the app and allowed it:
1. Ask the person to open the app and bring its window to the front.
2. Take a screenshot of the screen without touching it:
   ```
   screencapture -x /tmp/real-app.png
   ```
   (Or `screencapture -x -l <window id>` for one window.) Read the image.
3. Check that the app shows its main screen, not the gate ("Connect…" or "runs as a desktop app").
4. To check the feedback loop for real, ask the person to send one small test note. Then run `claude agents` and check that one session named "<App name> change" runs.
5. To check Claude asks for real, run `python3 tools/ask.py ask "Can you see this question in the app?" --choices "Yes|No" --wait 120` and ask the person to answer it.

Warning: never click a permission dialog for the person. Never use screen control, AppleScript, or a test tool to press Allow, Install, or Don't Allow. If a dialog is on screen, stop and ask the person to answer it.

## NOT for
- Building or changing the app: use new-artifact-app or app-change-worker.
- A page that has no desktop layer: check it in a normal browser.
