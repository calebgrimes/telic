---
name: new-artifact-app
description: Build a new app with the feedback loop built in. The default target is a Claude artifact app or a Mac app. The person points at a part, leaves a note, and an AI worker changes the app, asks on the same screen, and marks it done. Includes Point and comment with drag select and group select, notes that go by themselves 15 s after the last one, right-click "Change this app…", a Requests list, questions in the app, and a What's new tour. Asks for the target (a Claude artifact installed with "Install as app", or a Mac app of its own with Electron), then interviews the person, scaffolds the app folder (intent.md, changes.md, README.md, index.html, verify.py, qa/, tools/), checks it, and publishes the artifact or starts the Mac app. Use when someone says "make me a desktop app", "build an app from an artifact", "a Mac app that…", "an app I can change by pointing at it", "build an app with a feedback loop", or runs /telic:new. NOT for changing an app that already exists (use app-change-worker), NOT for adding the loop to an existing app (use feedback-controls), and NOT for a plain web page with no desktop install.
---

# New app with the feedback loop

You build a small desktop app from one page. The app can change itself: the person points at any part of it, writes a note, and an AI worker (Claude Code today) edits and checks it. The worker can ask the person short questions inside the app, and each change ends with a What's new tour.

Templates: `${CLAUDE_PLUGIN_ROOT}/templates/`. Scaffold script: `${CLAUDE_PLUGIN_ROOT}/scripts/scaffold.py`.

## The two targets
| | Artifact | Mac app |
|---|---|---|
| What it is | A Claude artifact, installed with "Install as app" in the Claude desktop app | A Mac app of its own (Electron, in `electron/`) |
| A change goes live by | One publish to the same artifact link | A merge to main: the window reloads by itself |
| Pick it when | The person wants the simplest path, and the app needs no mic or camera | The app needs the mic or the camera, must run without claude.ai, or wants a native window. Claude can also see and point at it (`tools/app_drive.py`), and the person's own Claude can connect to it (Connect Claude) |
| Needs | The Claude desktop app | `node` 22+, `npm`, about 250 MB for Electron. Python with Playwright for `app_drive.py` and `qa/mac_app.py` |

## Before you start
- Check that the Claude Code CLI is on this computer: look for `~/.local/bin/claude`, `/opt/homebrew/bin/claude`, or `/usr/local/bin/claude`. If none exists, tell the person the feedback controls need it.
- Check that `node` (version 22 or newer) and `python3` exist. The checks and the preview use them.
- Artifact target: the `desktop` capability's "full-access" permission works only on an artifact that the person's own account published. Each person publishes their own copy. Never send them a link to someone else's app for install.

## Step 1: Interview (one question at a time)
Ask these, in this order. Wait for each answer.
1. What is the app for? (one sentence)
2. Which target: an artifact you install from the Claude desktop app, or a Mac app of its own? Give the "Pick it when" line of each from the table above.
3. Mac app only: should your own Claude (Claude Code or Claude Desktop) be able to connect to the app? (Connect Claude; it can only read until you turn on Allow changes.)
4. Who uses it? (just you, a team, on which computer)
5. What data does it show, and where does that data live? (a file in the app folder, a folder, a command's output)
6. What is the app's name? (1-50 characters; it is the window title and the Dock name)
7. Which folder holds the app? Suggest `~/apps/<name-in-lowercase-with-dashes>`.

If the data is private (clients, health, money, passwords), say this: the page holds no data; the app reads the data on this computer at run time.

## Step 2: Scaffold
Run one command. Add `--target mac` for the Mac app, and `--connect` if the answer to question 3 was yes:

```
python3 ${CLAUDE_PLUGIN_ROOT}/scripts/scaffold.py --name "<name>" --dir <folder> [--target mac] [--connect] --purpose "<answer 1>" --users "<answer 4>" --data "<answer 5>" --point-key "${user_config.point_key}"
```

It writes `index.html`, `verify.py`, `changes.md`, `intent.md`, `README.md`, `tools/ask.py`, and `qa/` (`fake.js`, `build_preview.py`, `desk.mjs`, `clicks.mjs`). The Mac app also gets `electron/`, `tools/app_drive.py`, and `qa/mac_app.py`; `--connect` adds `tools/mcp_server.py`. It refuses a folder that already has an `index.html`.

`intent.md` is a draft (`Status: draft.`) built from the answers in the interview: purpose, audience, in scope, out of scope, constraints, how we will know it works, and a change log. Scaffold never changes an existing `intent.md`. The worker reads it before each change (see the intent skill).

Then make the folder a git repo and commit:

```
git -C <folder> init
git -C <folder> add -A
git -C <folder> commit -m "Scaffold <name> from Telic"
```

## Step 3: Build the first screen
- Replace the block between `APP CONTENT START` and `APP CONTENT END` in `index.html` with the app's first screen.
- Put the app's logic between `APP CODE START` and `APP CODE END`. Read data at run time with `D.fs.readFile(APP_DIR + "/<file>", "utf8")` or `run(file, args)`.
- Build elements with `el(tag, class, text)`. Never use `innerHTML`.
- Show each state with `mark(state, word)`: a shape and a word, then color. Blue means good, orange means bad. Never red with green.
- Do not change the block between `---- feedback: start ----` and `---- feedback: end ----` unless the person asks.
- Put invented sample data (never real data) in `qa/sample/`. The preview serves each file there by its name.
- Keep the `WHATS_NEW` entry for version 1. It teaches the feedback controls. Add an item with a `demo` for the first screen.
- Connect Claude only: add tools for the person's Claude to `APP_TOOLS` (read tools with `act: false`).
- Add a row to `changes.md` for the first screen.

## Step 4: Check
Run each command from the app folder. Each must end with 0 FAIL.

```
python3 verify.py --selftest
node qa/clicks.mjs
```

Then take screenshots and look at each one yourself (see the verify-artifact-app skill):

```
node qa/desk.mjs --hash light shot=/tmp/<slug>-light.png
node qa/desk.mjs --hash dark shot=/tmp/<slug>-dark.png
node qa/desk.mjs --size 400x820 --hash light shot=/tmp/<slug>-phone.png
node qa/desk.mjs --hash tour-dark wait=1500 shot=/tmp/<slug>-tour.png
```

Fix what you see, then commit.

## Step 5a: Artifact - publish (once)
Publish `index.html` as an artifact with these capabilities:

```
{"desktop": {}, "comments": {"composer_only": true}}
```

- Publish one time. Each new published version makes the installed app ask for its permission again.
- Write the artifact link into `README.md` in place of `{{ARTIFACT_URL}}`. Change workers find the link there. Commit.
- A later publish goes to the same link. Omit `capabilities` then, so the app keeps them.

## Step 5b: Mac app - install and start
Run from the app folder:

```
npm install --prefix electron
node electron/node_modules/electron/install.js
python3 qa/mac_app.py
```

`npm install` fetches Electron from the npm registry. npm can skip Electron's download step, so `install.js` runs it. `qa/mac_app.py` starts the real app with a temp HOME and must show 0 FAIL (it needs Python with Playwright; if the person has none, say so and skip it). Nothing is published.

## Step 6: Hand over to the person
Tell them, in plain words.

Artifact:
1. Open the artifact link in the Claude desktop app.
2. Pick "Install as app" in the artifact's menu (or click the Install as app button on the page).
3. Open the app from the Dock. Click Connect. Then click Allow in the system dialog yourself.

Mac app:
1. Start it with `electron/node_modules/.bin/electron electron` in the app folder, or build `<name>.app` into ~/Applications with `npm run package --prefix electron`.
2. If the app uses the mic or the camera, macOS asks once. You click Allow yourself.
3. Connect Claude: ⚙ › Connect Claude… shows the setup line. Allow changes starts off.

Both:
1. Ask the person to accept the scope the first time: after the person has clicked Allow and the app runs, ask ONE question in the app with `python3 tools/ask.py ask "Accept this scope? (intent.md)" --choices "Accept|Change it|Later" --wait 540`. On "Accept", change the status line to `Status: accepted.`, add a dated Change log line, and commit. Only the person's answer accepts it.
2. Run `claude` once in the app folder and accept the trust question. Without it, the app cannot start its change worker ("Workspace not trusted").
3. To ask for a change: click Point and comment, click a part (or drag a frame over parts), write a note, and click Send. The notes go 15 seconds after the last one. Or right-click and pick "Change this app…".
4. When the worker has a question, a card opens at the bottom left. Answer with a button or a few words.
5. To make the app's tools comfortable, open the gear: pick a text size, a button style, a theme (Light, Dark, or Auto), and more. Reset look undoes it.
6. Optional, for a screen with no Claude on it (a TV, a kiosk): set up the doorbell so that screen can start or wake the worker by itself. See README > Doorbell.

Warning: never click a permission dialog for the person, and never use screen control to press Allow. The permission is their decision.

## NOT for
- Changes to an existing app: use the app-change-worker skill (the app's own worker does this).
- Adding the feedback loop to an app that has none: use the feedback-controls skill.
- Artifact apps for people outside the person's organization: full access is refused there. Tell the person before you build.
