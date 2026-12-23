# {{APP_NAME}}

{{APP_PURPOSE}}

<!-- artifact -->
- Live app (artifact): {{ARTIFACT_URL}}
- Source: `index.html`. To update the app, publish this file to the same artifact link. Omit capabilities, so the app keeps them.
<!-- /artifact -->
<!-- mac -->
- The app: a Mac app in `electron/` that opens `index.html` from this folder. A change to `index.html` reloads the window by itself.
<!-- /mac -->
- Plan and scope: `intent.md`. Every change request: `changes.md`.
- Checks: `python3 verify.py --selftest`. Done means 0 FAIL.
- Click tests: `node qa/clicks.mjs`. Done means 0 FAIL.
- Preview: `python3 qa/build_preview.py`, then open `qa/preview.html` (add `#dark`, `#light`, `#tour`, or `#qa` to the address).
- Drive it from the command line: `node qa/desk.mjs [--size 400x820] [--hash dark] STEP...` (run it with no steps for the list).
<!-- mac -->
- Test the real Mac app: `python3 qa/mac_app.py` (needs Python with Playwright). Done means 0 FAIL.
<!-- /mac -->

## Install
<!-- artifact -->
1. Open the artifact link in the Claude desktop app.
2. Pick "Install as app" in the artifact's menu, or click the Install as app button on the page.
3. Open the app from the Dock. Click Connect, then click Allow in the system dialog yourself.
<!-- /artifact -->
<!-- mac -->
1. Install Electron once: `npm install --prefix electron`, then `node electron/node_modules/electron/install.js` (npm can skip Electron's download step).
2. Start it from this folder: `electron/node_modules/.bin/electron electron`
3. Or build `{{APP_NAME}}.app` into ~/Applications: `npm run package --prefix electron`. Build again only when `electron/` changes.
4. If the app uses the mic or the camera, macOS asks you once. You click Allow yourself.
<!-- /mac -->

## Feedback controls
- **Point and comment** (the starburst icon; Settings > Word labels on buttons adds the words): click it, then click a part, drag a frame over parts, or Shift-click a group. Write a note and click Send.
- **The notes chip**: your notes go to Claude as one batch 15 seconds after the last one. Click the chip first to open Requests and change a note, delete it, or send now.
- **Right-click > Change this app…**: write a change and click Send. It joins the same waiting notes.
<!-- artifact -->
- **Artifact comments**: in the installed app, "Send to Claude" on a comment goes to the same worker.
<!-- /artifact -->
- **Requests**: every change you asked for, with a shape and a word for its state. Pick some to send, clear, or delete (with Undo). Click one to read its conversation and to reply. Cleared keeps the old ones; a Done one goes there by itself two minutes after you saw it.
- **◆ Questions (Claude asks)**: the worker asks short questions in a card at the bottom left. The part it asks about gets a dashed orange outline. Answer with a button or a few words. Q opens and closes the card.
- **⚙ › What's new**: a tour of each change, with a blue ring and Claude's arrow. ← → move, Esc ends. The number on ⚙ counts what you have not seen. ? opens the Guide.

Every path starts or reuses ONE Claude Code background session, named "{{APP_NAME}} change". See it with `claude agents`, and talk to it with `claude attach <id>`.

## Claude asks
The worker writes one file per question in `ask/` with `python3 tools/ask.py ask "QUESTION" --point "#css" --choices "A|B" --wait 540`. The app writes your answer into the same file. `ask/` stays on this computer (git ignores it).
<!-- mac -->

## Claude's pointer and the debug port
`python3 tools/app_drive.py shot|eval|click|mark|cursor` lets Claude see and point at the running app through a debug port on 127.0.0.1:{{DEBUG_PORT}}. It needs Python with Playwright.
Risk: while the app runs, any program on this computer can use that port to drive the app, and the app can run commands. To close the port, start the app with `APP_DEBUG_PORT=off`.

## Connect Claude (optional)
If `tools/mcp_server.py` is in this folder, your own Claude (Claude Code or Claude Desktop) can read the app, point at its parts, and ask you questions in it. Open ⚙ › Connect Claude… for the setup line. "Allow changes" starts off: Claude can only read until you turn it on.
- The app listens on 127.0.0.1 only, on a random port, and writes the port and a random token to `.connect.json` (mode 600, ignored by git). A wrong token or a call from a web page is refused.
- Give Claude more tools in `APP_TOOLS` in `index.html`. Claude calls them with `app_call`.
- Risk: any program that runs as you can read `.connect.json` and call the app. The token keeps out other users and web pages.
<!-- /mac -->

## First run of the change worker
`claude --bg` refuses a folder that Claude Code has not trusted yet ("Workspace not trusted"). Run `claude` once in this folder and accept the trust question. Then the app can start its worker.
