---
name: feedback-controls
description: Add or repair the feedback loop in an app that already exists (a Claude artifact app or a Mac app). A person points at a part, leaves a note, and an AI worker changes the app, asks on the same screen, and marks the change done. Covers "Point and comment" (click, drag a frame, or Shift-click a group), waiting notes that go by themselves 15 s after the last note, a quick size check, right-click "Change this app…", the artifact comments hook (onSendToClaude), ONE reusable worker, a "Requests" popup that reads changes.md, the asks card (questions from the worker, with an outline, an arrow, and a ghost of the idea on the part), the What's new tour, and, on request, the Mac app shell and Connect Claude. Use when someone says "add a feedback loop to", "add feedback controls", "point and comment on", "let me point at the app to change it", "add the asks card", "add the What's new tour", "make it a Mac app", "my notes do not send", "the countdown does nothing", or runs /telic:feedback. NOT for a new app from nothing (use new-artifact-app), NOT for doing a change request itself (use app-change-worker), and NOT for a page that is not an app (a report, a doc): that page gets the minimized loop from "Every artifact gets the loop" below.
---

# Feedback controls

The feedback loop lets the person change their app from inside it. Every path ends at ONE background session of the AI worker (Claude Code today), named "<App name> change", that edits the app folder by the ledger rules. The worker asks its questions inside the app, and the person learns about each change from a What's new tour.

The reference code is in `${CLAUDE_PLUGIN_ROOT}/templates/index.html`: the script between the markers `---- feedback: start ----` and `---- feedback: end ----`, the section "What's new tour, catch-up list, and Guide", and the HTML for `#pointBtn`, `#reqBtn`, `#qSend`, `#askBtn`, `#reqPop` (the ticket queue), `#rqRep` (the reply card), `#pop`, `#hl`, `#marq`, `#chgDlg`, `#askPanel`, `#cnPanel`, the `#gd*` tour parts, and `#claude-cursor`.

## What each part does
| Part | What the person does | What the page does |
|---|---|---|
| Point and comment | Clicks the button, then clicks a part, drags a frame over parts, or Shift-clicks a group; writes a note; clicks Send | Draws a select box on each part, adds `{text, where, pins, size}` to the saved list, drops a numbered pin on each part, and starts the 15 s wait |
| The notes chip | Watches it, or clicks it | After 15 s with no new note, sends every note as ONE "Batch of N change requests", large notes first. A click opens Requests. The wait stops while Requests is open |
| Quick step | Nothing | One small-model call for each batch marks sizes and groups |
| Right-click > Change this app… | Writes a change, clicks Send | Puts the note in the same waiting list |
| Artifact comment > Send to Claude | Writes a comment in the artifact's composer | `onSendToClaude` sends it to the change worker and answers `{handled: true}`; on failure it answers `{handled: false}`, so the comment goes to Claude the normal way |
| Requests | Clicks it | Shows the ticket queue: every request with a shape and a word, in six views, with Send, Clear, Delete and Undo. A click opens the conversation (`.kit/threads/<note id>.json`), with a reply field. Finished rows of `changes.md` that the page does not know are in Cleared |
| ◆ Questions (Claude asks) | Answers with a button or a few words; Q opens and closes the card | Reads `<app>/ask/*.json` every second, opens the card at the bottom left, outlines the `point` part (dashed orange, blue label, a short pulse), glides Claude's arrow from the card to it, plays the `demo` ghost if the question has one, counts open questions on a badge, groups them by request row, and writes the answer into the same file (a temp file, then a rename) |
| Claude's arrow | Watches it | `#claude-cursor` is one overlay arrow, not the real mouse. The tour, Claude asks, and `tools/app_drive.py cursor` move it |
| What's new | Opens the app after an update, or ⚙ › What's new | One tour engine: a fixed nav bar (version · step · title, ‹ › Close; ← → Esc), a blue ring that dims the rest, a card beside the part, a glide-and-ripple demo that presses nothing, Show it for hidden parts (`GD_NEED`), the catch-up list (unseen count on ⚙, Play all unseen, Mark all as seen), the Guide (?), and reduced-motion support |
| Connect Claude (Mac app, optional) | ⚙ › Connect Claude…, then turns on Allow changes | Shows the setup line for `tools/mcp_server.py` and the last calls. Allow changes starts off |

## How the worker is started or reused
1. Find the CLI: `~/.local/bin/claude`, `/opt/homebrew/bin/claude`, `/usr/local/bin/claude`, then `zsh -lic 'command -v claude'`. The app's PATH often lacks it.
2. Run `claude agents --json` and look for a live session with the exact name `<App name> change` (not stopped, not failed).
3. If one runs: read `~/.claude/sessions/<pid>.json`. If its status is `waiting`, do not type into it (Enter would pick a menu choice). Keep the notes and tell the person to answer it with `claude attach <id>`.
4. If one runs and does not wait: open a short `claude attach <id>` terminal (`D.pty.spawn`), wait until its screen draws, write the request as a bracketed paste with Esc removed (`"\x1b[200~" + text + "\x1b[201~"`), wait 300 ms, write `"\r"`, then close the terminal.
5. If none runs: `claude --bg -n "<App name> change" "<brief>"` with the app folder as the working folder. Read the id from `claude attach <id>` in the output. Show the full error text if it fails. The usual one is "Workspace not trusted": the person must run `claude` once in the app folder.
6. Clear the list only after a send worked, and only the notes that went.

Because the worker asks with `tools/ask.py` and not in its terminal, it seldom waits on a terminal question, so later notes still reach it.

## How notes wait and go (0.4)
- **Finish.** The app reads `changes.md`. When the row with a note's id says DONE, a tilted "✔ DONE" stamp (white on blue, lands 2.2 to 1 in 0.3 s) lands on the changed part, the pins and outlines fade, and then the What's new tour runs.
- **Icons, not words.** The top bar buttons (`#pointBtn` starburst, `#reqBtn` checklist with the count of requests that need the person, `#qSend` chip "◐ 2 · 14 s", `#askBtn` "?" with its badge) show no words by default. Each keeps `aria-label` and `title` with the full words (the chip's title is the full phrase, for example "◐ 2 notes · send in 14 s"). Settings has a saved "Word labels on buttons" switch (`#lblChk`, `body.labels`): each `.lb` span then shows its word. Copy the `.ibtn`, `.lb`, and `body.labels .lb` CSS with the buttons.
- **Look.** Light mode uses the film colors (`--pc-*` tokens: blue #0A84FF, orange #FF9F0A, wait text #B25000, ink #10141C); dark mode keeps the Okabe-Ito colors. Reduced motion shows the same end states with no motion.
- There is no queue button. The comment box and the Change dialog have one **Send** button. Send puts the note in a saved list and drops a numbered pin on each part. The box header shows a plain name of the part (`humanName`: its label, its first words, or a role word; "N parts" for a group), never code; the brief keeps the code name (`nameOf`). After Send the box shows "◐ SENT" for about 1 s (a copy of the box, `flashSent`) and closes. The pin keeps a ◐ until the change is DONE.
- The chip in the bar (`#qSend`) shows "◐ 2" (no countdown); its title says "◐ 2 notes · send in 9 s". 15 seconds after the last note (`window.__app.sendWait`), every note goes to the worker as ONE batch. Each new note starts the wait again.
- The wait stops while Requests, the comment box, or the Change dialog is open ("⏸ 2 notes wait").
- A click on the chip opens Requests. Its code is one block (`ticket queue: start` to `end`) that is the same in the app page and in Site Review; the `TQ` object above it holds what differs. Edit opens the comment box with the words. Pins come from the lists, so a deleted note takes its pins with it. Settings > Outlines (`kit.outlines`) hides them.
- One send at a time (`sending`), so the timer and a click never start two workers. A failed send holds the notes ("✖ 1 note not sent"), opens Requests with the reason, and does not try again by itself. A new note, or Send now, tries again.
- **Quick step.** When the wait ends, ONE call for the whole batch (not one for each note) returns JSON: each note's size and which notes belong together. It runs the agent's quick command (the gear's AI row picks it; Claude: `claude -p --model haiku --tools "" --no-session-persistence --strict-mcp-config --setting-sources "" "<prompt>"`; about 5 s; no tools, settings, or MCP servers). The batch lists notes by group, large groups first. A wrong answer, an error, or more than 8 s means the batch goes ungrouped with no sizes: the send never waits for it.
- **The rule for a large note** is in one function, `largeRule()`. A note marked `(large)` makes the worker ask the person one question in the app (with `--point`) that names its plan, before it builds that change.
- **Drag select and group select.** In pointing mode, drag a frame over parts: each part fully inside gets its own select box with eight handles (4 corners, 4 sides). A plain click or Shift-click gives the part a dashed outline and a pin instead. A dark pill counts the parts ("1 part", "Group of 2", "4 selected"). A part whose parent is also inside counts as part of that parent (at most 30 parts). Shift-click adds or removes one part; a plain click on the last part opens one comment box for the group. The note names every part, joined by " + ". The kit's own UI is never a part (`KIT_UI`), and the click that ends a drag is not a click on a part.
- **Claude asks back** with a highlight and a small animation: the part gets the dashed orange outline, which pulses three times; Claude's arrow glides from the ask card to the part and shows a click ripple. The outline is the orange long-short dash with a light orange fill, a small orange tag names it, and Claude's arrow is orange with a "Claude" tag. In the card the choices are pills side by side; the picked one turns blue with a ✔. A question with `demo: {dx, dy, dw, dh}` (pixels; `ask.py --demo "dx,dy,dw,dh"`) also shows a ghost of the part that moves or grows to show the idea, three times. With reduced motion, the ghost shows the end state and nothing pulses.

## Every artifact gets the loop (kit 0.20)
A page that is not an app (a report, a doc, a one-off page) gets the **minimized** loop: `templates/embed/feedback-embed.html`, one block under `#aflKit` that shows only a small circle until one click opens the bar. Do not copy the app's feedback code into such a page. Run `python3 ${CLAUDE_PLUGIN_ROOT}/scripts/embed_feedback.py PAGE.html` (it is safe to run again; it upgrades an old block), then publish the same artifact once and declare `{"comments": {}, "sample": {}, "artifact": {}}` (call `read_declaration` first and keep `desktop` if the page has it). `sample` and `artifact` turn on the quick path: Haiku makes small changes and the page publishes them itself, so before you republish such a page, read the live artifact (`read_artifact`): it may be newer than your local file. `composer_only` also works: the kit now opens Anthropic's own comment box in both cases. The PostToolUse hook `scripts/artifact_hook.py` reminds you after each artifact publish. A page opts out with `<meta name="telic" content="off">`. A note goes by the desktop route when the page has full access, by Anthropic's own comment box (`openComposer` from the Point click; the viewer writes there and presses Send to Claude, which is the only send a watching Claude acts on) when it has the comments capability, by `sendToClaude` only when `openComposer` is missing, and otherwise shows "✖ Cannot send here" with a Copy button.

## Bring an app from kit 0.3 to 0.4
1. In the bar, remove `#qBtn` and keep one `#qSend` (it is now the chip). Copy the ticket queue markup (`ticket queue html: start` to `end`) in place of `#qPop` and `#reqPop`. Remove the `Add to queue` buttons; `#pop-go` and `#c-go` say Send. Add `<div id="marq"></div>` after `#hl`.
2. Copy the CSS for `#marq`, `.selbox`, the ticket queue (`ticket queue css: start` to `end`), `.claude-mark.pulse`, and `.claude-ghost` from the template.
3. Copy the script from "The waiting notes" to the end of `setupChange()`, the `TQ` object and the ticket queue block, and `askShow()` after `askMark()`.
4. Copy `setupPops()`, and the tour text for `#qSend` and `#reqBtn`.
5. Add a `WHATS_NEW` entry with a demo for Send, the countdown chip, and drag select.
6. Copy `qa/fake.js`, `qa/desk.mjs`, `qa/clicks.mjs`, the `qa/*_steps.mjs` files, `qa/mac_app.py`, `tools/ask.py`, and `verify.py` from the templates and fill their placeholders. Run the checks. Both must show 0 FAIL.

## Steps to add or repair
1. Read the app's `index.html`, `intent.md`, and `changes.md`. If `changes.md` does not exist, copy `${CLAUDE_PLUGIN_ROOT}/templates/changes.md` and fill the app's name.
2. Copy the feedback block and its HTML from the template. Keep the app's own code. Set `APP_NAME`, `APP_DIR`, and `KEY` at the top of the script.
3. Check that the manifest tag lists `"full-access"` and that the page reaches the desktop API with `claude.use("desktop")`.
4. Call `setupFeedback()` after full access is granted, not on load.
5. Make sure the brief in `changeBrief(text, where, mac)` holds the ledger rules: one worker edits the page at a time; a WHATS_NEW entry with a demo for every visible change; `verify.py --selftest` 0 FAIL; questions in the app with `tools/ask.py`, one at a time, 10 to 20 words, `--point` for a part. For the artifact: merge main and read the live artifact before publishing, and batch changes into one publish. For the Mac app: do not publish.
6. Add a `WHATS_NEW` entry, with a `demo`, that explains the new controls: Send, the countdown chip, drag select, and group select.
7. If the app has no `verify.py`, `qa/`, or `tools/ask.py`, copy them from the templates and fill `{{APP_NAME}}`, `{{APP_DIR}}`, `{{APP_SLUG}}` (see the verify-artifact-app skill). Then run `python3 verify.py --selftest` and `node qa/clicks.mjs`. Both must show 0 FAIL.
8. Artifact: publish once to the same link, with `{"desktop": {}, "comments": {}}` if the artifact lacks `comments`; otherwise omit capabilities. Mac app: nothing to publish.

## Add the 0.2 parts to an app made with kit 0.1
1. From the template `index.html`, copy the CSS for `.winb`, `.badge`, `#askPanel` and `.ask*`, `#claude-cursor`, `#gd*`, `body.touring`, the reduced-motion block, and `#cnPanel`.
2. Copy the markup for `#winBtns`, `#askBtn`, `#gdBadge`, the Settings links (`#tourBtn`, `#guideBtn`, `#cnBtn`), `#askPanel`, `#cnPanel`, and the tour block (`#gdRing` to `#claude-cursor`).
3. Copy the script sections "What's new tour, catch-up list, and Guide", "Claude asks", "Connect Claude", `setupWindowButtons`, and the new `boot()` and `startApp()`.
4. Remove the old tour (`#tour`, `#tourArrow`, `showTour`, `placeTour`, `maybeTour`).
5. Turn each old `WHATS_NEW` entry into `{ v, name, date, items }`. Items keep `sel`, `title`, `text`. Seen state carries over: the old saved version number marks those items as seen.
6. Copy `tools/ask.py` and fill its placeholders. Add `ask/` to `.gitignore`.
7. Run the checks. Both must show 0 FAIL.

## Turn an artifact app into a Mac app
Do this only when the person asks for it.
1. Copy `electron/`, `tools/app_drive.py`, and `qa/mac_app.py` from the templates.
2. Fill `{{APP_NAME}}`, `{{APP_DIR}}`, `{{APP_SLUG}}`, and `{{DEBUG_PORT}}` (a free port from 9400 to 9899).
3. For Connect Claude, also copy `tools/mcp_server.py`.
4. Add `electron/node_modules/` and `.connect.json` to `.gitignore`.
5. Follow Step 5b of the new-artifact-app skill.

The page needs no change. It finds `window.claude.isMacApp` and switches its brief and its window buttons by itself.

## Rules
- Build every element with text only (`textContent`). Never `innerHTML`.
- Ask for permissions only from a click. Never click a permission dialog for the person.
- A rejected comment write is not proof that nothing was written. Do not retry in a loop.
- Do not start a second change worker while one runs. Keep the one `sending` guard: the timer and a click share it.
- A failed send must not try again by itself. A timer that retries can start many workers.
- A tour demo only moves Claude's arrow. It never clicks, types, or changes data.
- Connect Claude: keep Allow changes off by default. Keep the channel on 127.0.0.1, with its token check and the refusal of web pages. Never let the app edit a Claude config file.

## NOT for
- A new app: use new-artifact-app.
- Doing the change a note asks for: that is the change worker's job (app-change-worker).
- A page that is not installed as an app: the full loop needs the desktop API, so use the minimized loop ("Every artifact gets the loop" above). It sends by the artifact comment box when the desktop API is missing.
