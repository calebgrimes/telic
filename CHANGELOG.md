# Changelog

## 0.37.0 (2026-12-29)
- **The doorbell has a safer way in: you approve a screen one time.** A screen that asks to connect shows a 6-digit code. You compare the code, say yes to Claude, and both sides get one new secret key. The key replaces the token and the address list, so a new address from your router no longer stops the rings.
- The screen checks that a computer has the key before it rings it, and each ring is signed and works one time. A screen that is not approved can only cause a notification on your Mac. It cannot start a worker or send text.
- Set `"pair": true` on a surface to use it. A surface with a token works as before.

## 0.36.1 (2026-12-29)
- **The back arrow works in a request that has a wide picture (Mac).** The small picture is cut to its frame, but the part that you do not see still took the clicks, on top of the arrow. Now the picture takes clicks only inside its frame. The comment box and the cards use the same picture, so they have the repair too. Windows does not have this fault: there, the picture takes clicks only inside its frame (from the code, not tested).
- Check: `--requests-check` has a real click on the arrow beside a wide picture. It fails without the repair.

## 0.36.0 (2026-12-24)
Telic Desktop for Windows gets the screen to choose the AI. It has the same design and the same rules as the Mac app (0.35.0).
- **The top row of Settings shows who does the work (Windows).** It opens the list of the AIs, the page of each one, Check link, and the three rows that say what leaves the computer. The choice of the project uses the folder window of Windows.
- **Requests, conversations, cards and the tray message show the name of the AI that has the note (Windows).**
- **A link on Windows must start an `.exe` file.** Telic refuses `cmd.exe` and each `.cmd` or `.bat` file, because `cmd.exe` can run a part of a note as a command. The link instructions have a new line for Windows, on every page and in the Mac app too.
- **The clean-up of a copy never follows a folder link (Windows).** Before, Git for Windows older than 2.54 could delete the files behind a folder link that the AI made in its copy.
- **A reply finds the right AI (Mac and Windows).** A reply that comes while the change waits for a busy Claude worker goes to that worker. After a stop in the middle, a reply or a yes goes to the AI that has the note.
- **Repairs for the work of another AI:** a very long conversation goes without its oldest messages (Mac and Windows), so that it fits in one Windows command. On Windows, a file that another program reads, a read-only file, or a copy that a program still uses does not stop the work. Two processes that write the hand-off list lose nothing.
- **The Mac app refuses a project with a git filter of its own when you choose it.** Before, only the worker refused it, later.
- **Claude is found in its own folder (Windows),** also when it is not in PATH.
- **Limits.** On Windows, the full path from the note to the change ran with a made-up AI only: no real AI, and not the check by Claude. Nobody used the new screen with a real mouse or a screen reader yet. If a Claude worker stays busy for more than 15 minutes and you reply in that time, Claude and the other AI can both work on that note.
- Checks: `mcp/other_selftest.py` (46 checks, 2 of the planted faults only on Windows), and the Windows unit cases and `--requests-check`.

## 0.35.2 (2026-12-24)
- **The second note reaches the worker (Windows).** A worker whose turn has ended gets the next note at once, in the same session. Before, the note was lost: Claude Code on Windows shows such a worker as "done" or "idle", and the wake took it for busy.
- **A busy worker (Windows):** the wake stays until the turn ends and then sends the line. If the turn does not end in 15 minutes, the wake ends with an error that the app shows. A line that the worker's own tools queued goes too, after their session has ended. If it cannot go, a handed-off note shows FAILED with the reason, and a reply on it tries again.
- **A handed-off note that does not arrive says so (Mac and Windows).** If the other project's worker waits on a question or cannot be reached, the wake ends with an error that names the note. Before, the note counted as sent. In `collect_notes` and `answers` it is in `not_delivered`.
- **`--if-running` never starts a worker (Mac and Windows),** also when the worker goes away while the line waits.
- **One worker, no copies (Windows).** The wake waits until the old program has closed before it resumes the session, and two wakes at the same moment take turns: the second one goes only after the worker has started on the first.

## 0.35.1 (2026-12-24)
- **Site Review: Claude runs no git command in the copy of another AI.** Before, the page told Claude to run git there. The other AI can write in that folder, and git can run a program from files in it. Now Claude makes its own worktree of the same commit and compares the two folders. The app page and the embed block did not have this fault. A review page that you made before keeps the old text until you make it again.

## 0.35.0 (2026-12-24)
The owner's words: "people need to be able to choose which one they want."
- **Telic Desktop for the Mac shows who does the work.** The top row of Settings opens the same list as in the Telic pages: Claude, Codex, Gemini, and any AI that you linked, with its link state and Check link.
- **You choose the AI and one project.** The page of the AI has three rows that say what leaves the Mac: your notes and replies (with the app, the window, the page address and the text of the part), the picture of the part, and a copy of one project. Claude stays the start choice.
- **Another AI works in a copy of the last commit, never in your folder.** A folder with many projects is refused. Claude checks each change and puts it in. With no Claude on the Mac, a card asks you.
- **Requests, messages and cards show the name and the mark of the AI that has the note.** Your reply goes to the AI that has it.
- **A private project is your choice.** Telic does not know what is in a project. It says what goes out, and it does not stop you.
- **You can change the choice at any time.** A note that waits follows the new choice. The note that the AI works on now stays with it.
- **"Put it in" is careful.** It never writes over a file that you changed and did not commit. It does not go in during a merge that you did not end, on another branch, or after the history changed.
- **The copy must not give git an order.** If the AI changes git's own files in its copy, Telic takes nothing from it. Telic runs no git hook there, and it refuses a project with a git filter of its own (Git LFS is fine).
- **Limits.** Two real trials in a small test project: Gemini made the change; one time a card asked, one time a Claude worker checked it and put it in. Nobody tested Codex, and the screen says so. If the Mac goes off during a run, the note starts again when Telic Desktop opens. Windows does not have the screen yet.
- Checks: `mcp/other_selftest.py` (35 checks, each proven with a break).

## 0.34.1 (2026-12-24)
Telic Desktop for Windows gets the ticket queue. Now every part of Telic has it.
- **One Requests panel (Windows)** replaces the notes list and the review list: the same six views, select all, Send, Clear, Delete with Undo, Bring back, and conversations as on the Mac. The keys are the same, with Ctrl.
- **Cards and conversations share the typed words (Windows).** A half-typed reply is never lost when a card closes.
- **Settings (Windows):** Send after and Pop up replies, with the same shared keys as the pages and the Mac.
- **A late answer rings the worker (Mac and Windows).** If the request ended while you typed on its card, the worker still hears your answer.
- **A failed save after a delete does not send the stop again (Mac and Windows).**
- **README:** new pictures of the Requests panel and of a conversation.

## 0.34.0 (2026-12-23)
The owner's words: "Just have it show if it's linked, verify the link works ... give us the option to be able to switch between the other AI agents, Gemini, Codex, etc."
- **The app page and Site Review show who does the work.** The top row of Settings opens the same screen as in the embed block (0.31.3): Claude, Codex, Gemini, and any AI that you linked, each with its link state, Check link, and Use. One link in `~/.telic/agents.json` works in all three.
- **The choice is real now.** Before, the AI menu changed only the icon and the name, and Claude did all the work. An old choice of the icon does not start another AI.
- **Another AI works in a copy, never in the live folder.** An app: a copy of its page. Site Review: a git worktree of the last commit. Claude then checks the change, puts it in, and sets DONE. A site whose files are not in a git commit keeps Claude, and the screen says why.
- **One AI at a time.** New requests and replies wait while the other AI works, and then go by themselves. A comment that you send to Claude goes to Claude at once, because Claude works in its own worktree. Each request shows who has it.
- **Plain marks** (a shape and two letters) are in place of the makers' logos, also on the Point button.
- **The quick step runs only for Claude.** `data-quick-model` and `data-agent` on `<html>` do nothing now.
- **Limits.** Gemini made one real change in a copy of a small test site, and a Claude worker checked it and merged it. Nobody tested Codex, and the screen says so. The desktop app does not have this screen yet.
- Checks: `templates/qa/ai_steps.mjs` holds the checks and their breaks for both pages. `site_clicks.mjs` also checks that the blocks that both pages share are the same text.

## 0.33.0 (2026-12-23)
Telic Desktop for the Mac gets the ticket queue. Windows still has the old list.
- **One Requests panel** replaces the notes list and the review list. It has the same six views, select all, Send, Clear, Delete with Undo, and Bring back as the pages.
- **Each request opens as a conversation in the panel**, also a cleared one. Text that you type and do not send stays with its request. Edit and Delete have keys.
- **Questions join their request.** A question from the worker shows as "Asks you", with its choices in the conversation.
- **Done requests go to Cleared by themselves** 2 minutes after the end, and only after you saw the result.
- **Delete tells the worker to stop** when Undo is over, if it had the request.
- **Settings:** Send after and Pop up replies, with the same shared keys as the pages.
- **The reply card stays in one place (all pages, embed v18).** The owner's words: "the comment queue's close out arrows are in different places vertically depending on the length of the chat." The card has one height now, so ✔ Got it does not move. A long reply scrolls inside, from its first line. The text stays where it is while you read, also when another reply comes.
- **For workers:** `mark_done` writes `.kit/ends.json`, a reply on an ended note sets its row to WORKING, and `server.py --wake --if-running` wakes only a worker that runs.

## 0.32.1 (2026-12-23)
The owner's words: "the hotkey doesn't work correctly ... it does global selection". He pressed the Point key in an app that has its own Telic picker.
- **The Point key uses the app's own picker (Mac).** Before, Telic Desktop took the key for the whole screen, and the app never got it. Now the key turns on the picker of the page in front: an app page, Site Review, or the feedback block, also when the block is closed. A second press turns it off. The page must fill at least half of the window, and the key does nothing while you type in one of its fields.
- **Other apps are as before.** The key points on the whole screen. "Point on the screen" in the menu bar does that in every app.
- **Not on Windows yet.**

## 0.32.0 (2026-12-22)
The owner's words: "lets also adjust teh queue to auto archive completed items in telic."
- **The app page and Site Review have the ticket queue.** One panel replaces the notes list and the old Requests list. It has the look and the behavior of the embed block: six views, select all, Send, Clear, Delete with Undo, Bring back, and a conversation for each request with a reply field.
- **What those lists did stays.** Size marks (● LARGE, ○ small), the pickup line, "With Claude" for collected notes, Clear for a stuck note, Copy all (Site Review), and the ✔ DONE stamp.
- **Questions join their request.** A question from the worker shows as "Asks you", with its choices in the conversation. `ask.py --row` takes a note id now. A question that names no request has a row of its own. The Claude asks card stays.
- **Old rows are in Cleared.** Finished rows of `changes.md` that the page does not know, and rows that "Clear finished" hid before, open there with their messages. A row that is still open stays in All.
- **Done requests go to Cleared by themselves**, two minutes after the result or the last message, and only after you saw it. Nothing moves while Requests is open. Failed, Dropped, Asks you and Answered stay, and so does one that you brought back.
- **Settings:** Send after, Pop up replies, and Outlines, with the same shared keys as the embed block. Outlines off hides the outlines and numbers on the parts that have an open request.
- **The worker talks back.** The brief of both pages tells it to answer in the note's thread, and to set FAILED with the reason when it cannot do a note.
- **Notes no longer wait behind a worker that is finished** on these two pages too (see 0.31.1).
- The notes chip opens Requests. The number on Requests counts what needs you, not every open row. In the app, a note keeps one number from the pin to Cleared.
- **After a cold review:** with two windows of one page, a save keeps a request that the other window added, and a deleted or edited request does not come back. A reply that you type stays with its request, also while another reply goes out or comes in, and after you press Back or close Requests. The card and the conversation show the same words. A reply on a Done request opens it again, also when it has an old question. "Only when I press Send" stops the other windows too. The keyboard focus stays in Requests, and Escape gives it back to the button.
- **On these two pages and in the embed block (v17):** a request that another window deleted or edited does not go out from an old window. Delete on an Answered request tells the worker to stop, and a new message brings a cleared one back. A request that ended before Undo was over gets no stop message. Undo of Clear gives the unread marks back. If your browser has no space, Telic says once that it could not save.
- **Embed block:** with "Only when I press Send", a request that you sent while another AI works goes by itself when that AI ends, also after a reload. Before, it stayed in the list.
- A reply over 1,000 characters is no longer cut without a message.
- Checks: `templates/qa/queue_steps.mjs` holds the queue checks and their breaks; both click suites run them.

## 0.31.4 (2026-12-22)
Fixes from a review of the ticket queue in the embed block (v16). The app page and Site Review get them in 0.32.0.
- **A reply goes to its own request.** Text that you type and do not send stays with its request, also when another request gets a reply, or when you open another conversation. You can type the next reply while the first one goes out. A reply that was not saved comes back in the field.
- **Send after counts at once.** "Only when I press Send" stops the wait in every window and takes the waiting notes out of the notes file. Defaults starts the wait again.
- **A second window keeps the notes of the first.** Before, a save in an old window could delete a new note from storage.
- **A Done request goes to Cleared only after you saw its result.** A reply that you read before the end does not count. A late reply keeps the request in the list, or brings it back.
- **A delete from before a reload is finished** when you delete another request. Before, the first one came back.
- **The keyboard focus stays in place** after Undo ends, after Send, and after Escape.

## 0.31.3 (2026-12-22)
The owner's words: "Just have it show if it's linked, verify the link works ... give us the option to be able to switch between the other AI agents, Gemini, Codex, etc. But we don't need to have the login baked in." He picked design A, in Settings.
- **Settings > who does the work.** The top of Settings shows the AI that does the work, and if it is linked. A click opens the list: Claude, Codex, Gemini, and any other AI that you linked. Pick one with one click.
- **An agent sets up its own link.** Copy instructions gives you one text for every AI. Paste it to the agent. It adds its start command to `~/.telic/agents.json`, and it shows in the list by itself. The same text is in `docs/link-an-agent.md`.
- **Check link proves it.** Telic starts the AI with a small test. The AI must write a word that only this test knows. A link that fails shows the reason.
- **No sign-in in Telic.** You sign in to each AI in its own app. Telic reads no password, key or account.
- **The choice is real now.** Before, it changed only the icon and the name, and Claude did all the work. Now the AI that you pick changes a copy of the page. Claude then compares the copy with the page before the change, and publishes it, because only Claude can publish a Claude artifact.
- **One AI at a time.** After a change of AI, the first one finishes its requests, and the new ones wait. If a run ends and leaves a request open, that request shows Failed.
- **Limits.** Gemini made one real change on a small test page. Codex is not tested, and the screen says so. A page with its own worker, such as a game with its own app, uses only Claude. The app page, Site Review and the desktop app get this in a later version.
- The marks are plain shapes with two letters, in place of the makers' logos. The embed block is v15.

## 0.31.2 (2026-12-22)
The owner's words: "lets also adjust teh queue to auto archive completed items in telic."
- **Done requests go to Cleared by themselves.** This happens two minutes after the result, and only after you saw it: you read the reply, or the request was in the open list. Nothing moves while Requests is open. A reply in Cleared opens the request again, as before.
- **These stay in the list:** a Done one with a reply that you did not read, Failed, Dropped, Asks you, Answered, and one that you brought back.
- The embed block is v14. The app page and Site Review get this in a later version.

## 0.31.1 (2026-12-22)
The owner's words: "i want to be able to toggle the pending outline things on and off, so I don't have to see them if I don't want to."
- **Settings > Outlines.** Off hides the outlines and numbers on the parts that have an open request. Requests still lists them, and Point still frames the part under the pointer. The choice is shared with the other Telic apps on the computer.
- **Notes no longer wait behind a worker that is finished.** Claude Code calls a worker "blocked" also when it ended its turn with a question in words, so the page kept every new note back. Now the live status decides: only a worker that really waits gets nothing.
- The embed block is v13. The app page and Site Review get both in a later version.

## 0.31.0 (2026-12-22)
The owner's words: "It should be a ticket queue ... You can see what you can send, open each thread, delete it, have a select all, select each pending request. It's like a conversational thread system." He picked layout A.
- **Requests is a ticket queue (embed block v12).** One corner panel lists every request with a shape, a word, the part, and the time. Views: All, For you, Waiting, Working, Finished, Cleared. Pick one, some, or all, then Send, Clear, or Delete. Clear and Delete have Undo.
- **Each request is a conversation.** A click opens it in the same panel, with your words, the replies, and what happened. A reply on a finished or cleared request opens it again, and the worker hears it.
- **Old conversations come back.** Cleared keeps what you cleared, and shows older rows of `changes.md` with their messages.
- **Delete tells the worker.** When Undo is over, the worker gets a stop message for a request that it still had. It goes on with the others.
- **Edit** changes a waiting request before it goes. **Shift-click** adds a part while the comment box is open.
- **Settings:** Send after (5 to 60 s, or only when you press Send), Pop up replies, and Text size are new. All are shared with the other Telic apps on the computer.
- **The page's styles stay out.** A page rule for `.row`, `.btn`, `input` or `p` no longer changes the kit.
- **After a second review:** a picked send keeps the others out of the notes file, a reload does not end an open Undo, two sends never overlap, and Undo gets the keyboard focus.
- For a host app: `__afl.sendNow()` holds while Requests is open and keeps to Send after. A host that rings the worker itself sets `window.__afl_rings = true`.
- Not here yet: Telic Desktop still has the old list.

## 0.30.23 (2026-12-22)
The owner's words: "The queue and clearing the queue, clear finished ... I can't clear it."
- **Clear finished works while a reply waits.** In the embed block, the reply window had the same place as Requests and sat on top of it, so it covered Clear finished and most of the list. Now the reply window waits while Requests or Settings is open, and comes back when you close it.
- **The answer shows in the panel.** "Cleared" and "Nothing finished to clear" were written behind the panel, so a click looked dead. They now show inside it, with the count of requests that are still with the worker.
- **FAILED and DROPPED requests are finished too.** The block knew only DONE, so a failed or dropped request showed "sent" for ever and never cleared. Each now has its own shape and word, as in the app and Site Review. A FAILED one can still become DONE.
- The block is v11. Checks: `node scripts/embed_clicks.mjs` has a new run with 5 breaks.

## Mac download (2026-12-22)
- **Telic Desktop is a download.** The GitHub release has a ready-made Mac app for Apple silicon and Intel, so no one has to build it in Terminal. It is the 0.30.22 app with no change in what it does. Apple has not notarized it; the README has the first-open steps.
- **`scripts/make-app.sh --zip`** makes the release file. It stops if the signing key is missing.
- **The README says how to give the notes a worker.** Before, a new user's first note failed with "No surfaces config", and no install step said why.

## 0.30.22 (2026-12-21)
The owner's words: "I get duplicate menu items sometimes, like the icons showing up twice in the menu bar."
- **One Telic icon in the menu bar (Mac).** Nothing stopped a second copy of Telic Desktop, and each copy added its own icon. Now one copy holds a lock and shows the icon. A second start passes its request (`--settings`, `--review`, `--point`) to the running copy and quits. The lock ends with the app, also after a crash.
- **Checks and test copies show no icon.** The daily checks and the drawings started the full app, so the icon showed twice for a moment. A copy with `TELIC_DESKTOP_DIR` set still runs beside the real one, with no icon.

## 0.30.21 (2026-12-21)
The owner's words: "it wouldn't let me paste from Superwhisper. It failed to paste automatically into the text block, and I also couldn't paste into it myself."
- **Paste works in Telic's boxes.** Telic Desktop is a menu bar app with no Edit menu, so ⌘V, ⌘C, ⌘X, ⌘A and ⌘Z reached no one. A dictation app that pastes with ⌘V (Superwhisper) failed the same way. Each Telic panel now sends those keys to the text box itself. Gemini wrote the fix.
- **A check for it.** `TelicDesktop --paste-check` puts a text field in a Telic panel, sends ⌘V, and exits 0 only if the text arrives. `--break` uses a plain panel without the fix and must fail. It puts the clipboard back after.

## 0.30.20 (2026-12-21)
- **A check for the app levels.** `TelicDesktop --access-check` runs the real pick code on a sample part at each level (Off, Name only, Name and text, Full), with Other apps at Off, with the picture switch off, and on a picture-only spot. It prints PASS or FAIL for each and exits 0 only if all pass. `--break` expects a wrong result, to prove the check can fail. It works in memory and never changes settings.json. The screen tools cannot see Telic's own windows, so this replaces a live click test.

## 0.30.19 (2026-12-21)
The owner's words: "set tiered permissions- so people can connect telix to specific apps - permissions rights. What we just made is global but not every one will like that."
- **A level for each app.** Telic Desktop now asks, per app, what it may take: ⊘ Off (Telic cannot point at the app), ◔ Name only (the part's name and your note), ◑ Name and text (adds a short piece of the part's text), ● Full (adds a picture). Each level adds to the one before it.
- **Settings > Apps.** "Other apps" sets the level for every app with no rule (default Full, as before). "Add app" gives one open app its own rule; each rule has a level menu and a remove button.
- **The menu bar menu** shows the app in front with its level, and a submenu to change it in one click.
- **The global switches still win.** Picture of the part off, or A little of its text off, turns that off for every app, whatever its level.
- **Where it is checked.** A click, a frame and a picture-only spot all go through the level. A frame across two apps leaves out every part of an app that is off. An unknown level word in settings.json reads as Off, so a typo never gives more access.
- **README pictures.** The page now opens with an animated loop on a sample app; `TelicDesktop --hero-png DIR` draws its frames.
- **Checks.** `swift test` passes (42, with 8 new tests for the levels). Settings drawn in light and dark. Not tested live: a click on an app that is Off.

## 0.30.18 (2026-12-21)
The owner's words: "Make the ui sexier. Add tool tips to everything", then, on the Design canvas: look "B but also dark mode option", icons "4".
- **One look, light or dark.** Every panel (comment box, chip, notes list, cards, review, Settings, permission card) uses "Native frost": the Mac's own blur under a light or dark tint, a bold title, grouped rows. Settings > Appearance picks System, Light or Dark.
- **Telic's own icons.** One icon set drawn for Telic replaces the system symbols and the ◐ marks. Each state has its own shape: clock (waiting), circular arrow (working), question bubble (asks), check (done), crossed frame (no picture). Point is a pointer with the logo's orange triangle. The path data is in `templates/desktop/icons.json`, so the Windows overlay can draw the same icons.
- **Hover text on every control**, including the menu bar menu.
- **Hover the card's picture to see it large.** The large picture is its own panel beside the card.
- **A mic button on each card.** In Settings, pick Dictation: Superwhisper or Wispr Flow, then record the key that app listens for. The mic button presses that key; the app types what you say. It is hidden until both are set.
- **Checks.** `swift test` passes (34, with 4 new tests for the icon path reader). `TelicDesktop --panels-png DIR` draws every panel in light and dark. Codex and Gemini read the looks and the icon sets before the pick. The live comment box was checked on screen in light mode. Not tested: the mic key press.

## Windows overlay (unreleased)
- **The Windows overlay is level with the Mac overlay (Mac 0.30.17 and the lines above).** The Windows build now does all of this:
  - Drag any Telic panel (cards, review list, comment box) by any spot but a text field. A moved card stays where it was put.
  - Hover a card's picture: the large picture shows in its own panel, left of the card (right only at the left screen edge).
  - A mic button on each card, and a Settings row "Dictation" (Off, Superwhisper, Wispr Flow) with a "Dictation key". The button focuses the reply box and presses that key. It is hidden until both are set.
  - A mouse move under 8 points, or a frame under 24 points, picks the part. A drag picks one "Area in <app>" with "Holds: ...". Where no part is named, a click picks a "Spot in <app>" (260 x 170 points). A small part gets a picture of at least 220 x 140 points.
  - Esc leaves point mode and closes the open comment box or card. A card closed with Esc waits in the review list.
  - With 2 or more picks the comment box shows one numbered chip per pick with a cross. Shift-click on a picked part takes it out. The last one out closes the box. The box opens beside the part.
  - New card look: a dark card with the spot's picture, the part name and app, a state badge, and your own note. Only a question and a finished change float a card. A progress reply waits in the review list (tray menu "Review N changes", the count is in the tray tip). Settings has "Card text size": System, Larger (+3 points), Largest (+6 points). `routes.json` is read again within a second.
  - `TelicDesktop.exe --version` prints 0.30.17.
- **The Windows overlay takes the Mac 0.30.18 look.** "Native frost" in light and dark; an Appearance row in Settings (System follows the Windows app mode, Light, Dark; saved as `appearance`); Telic's own icons drawn from `templates/desktop/icons.json` (embedded at build time, read by a new path reader in `src/Core`); the marks ◐ ✔ ✖ gone from the comment box, chip, notes list, cards and Settings (each state keeps an icon and a word); hover text on every control and tray menu item; `TelicDesktop.exe --panels-png <dir>` draws every panel in both looks. `--version` prints 0.30.18.
- **Windows look checks.** 21 new unit cases for the path reader, the icon file (every path in `icons.json`) and the Appearance setting. Not checked: the panels on a real screen; no Windows compiler could run in the Ubuntu job that wrote this.
- **Windows checks.** `build.cmd test`: 195 cases pass (59 new). `TelicDesktop.exe --shot-test <folder>` runs the real windows against a test store: hover zoom, a real mouse drag, the review list, point mode with Shift-click, a frame, Esc, and the Settings window. Not done on Windows: a speech-bubble pointer on the card, Notification Center, and the Mac-only items (menu bar tidy apps, Finder desktop files, Übersicht). Esc works on the panel that has the keyboard: click a card once first.

## 0.30.17 (2026-12-20)
The owner's report: "still cant drag the windows around either".
- **Drag any Telic panel.** The answer cards, the review list, the comment box and the notes list now move with the mouse. Press anywhere but the text field and drag. 0.30.13 asked macOS to move a card by its background, but the card's content takes every click, so it never moved. Each panel now moves itself once the mouse travels more than 4 points. A drag that starts on a button does not press it.
- **Checks.** A live test posts real mouse events on the demo comment box: 0.30.17 moves it 120,60 (PASS); 0.30.16 does not move it (FAIL). swift test passes.

## 0.30.16 (2026-12-20)
The owner's report on a desktop file: "it says area in uberschit".
- **A click that slips is still a click.** A mouse move under 8 points (was 5), or a frame under 24 points, now picks the part under the pointer, not an area.
- **A frame around one thing picks that thing.** A frame around one desktop file (its icon and its name) or one button picks it by name, as a click does.
- **An area takes the name of what it holds.** An area is named for the app that owns most of the parts inside it, not for a see-through widget layer on top. A frame over desktop files is "Area in Finder".
- **Checks.** swift test passes. Not checked on the live screen: the front window covered the desktop.

## 0.30.15 (2026-12-20)
The owner's report: "telic isn't recognizing the desktop files rn. and also - i want a way to deselect items when i multiselect".
- **A desktop file wins over a widget box.** A desktop widget app can lay a see-through box over the whole screen. When the point falls on a file or folder icon on the desktop (or its name), the overlay now picks that file, not the widget box above it.
- **Take one pick out.** With two or more picks, the comment box shows one numbered chip per pick, each with ✕. Shift-click on a picked part also takes it out again. The last one out closes the box.
- **Checks.** A test build of the hit test, with the front app left out, named the desktop files "My BS" and a PDF at their icons, and "Desktop group" on an empty spot. swift test passes.

## 0.30.14 (2026-12-20)
The owner's concern: "I don't even know if it's finding the right information or right context, right skills"; and "the menu bar icon disappeared and i don't have a way to access settings".
- **Hand-off to the project that owns a note.** Three new tools for a desktop surface: `read_note`, `forward`, and `route`. A worker in a parent folder can act as a dispatcher: it picks the project of each note and hands it on. The project's worker starts in the project's own folder, with its rules, memory, skills, and tools, reads the note, and answers on the same card. Later replies on that note go straight to it. A learned route (only after the person picks yes in the app) sends later notes from that app straight to the project, with no dispatcher. The ring holds note ids only, never note text. Read mcp/README.md, "Hand-off".
- **The menu bar icon keeps its place.** The icon now has a fixed name, so a menu bar tidy-up app does not hide it again after each update. It has room for the review count. Opening Telic Desktop again (Finder, Spotlight) opens Settings, a way in if the icon is hidden.
- **Checks.** mcp/selftest.py: 6 new checks (73 in all); `--break` takes out 3 new guards (hand-off folder, route yes, owner replies) and each one's check fails.

## 0.30.13 (2026-12-20)
The owner's report: 14 old Mac notifications stayed in Notification Center, the cards were small and too many popped up, and a new route line needed a restart.
- **Notifications clear themselves.** Each Mac notification now carries its card's id. When the card is seen (✔ Got it, hide, reply, an answer, or a change made in another window), its notification goes. At start, notifications of cards that are no longer open go too. The app asks for notification permission once.
- **Drag a card.** A card, and the review list, moves by its background. Once you move a card it stays there while it is open; the app no longer pulls it back beside the part.
- **Card text size.** The text on the cards starts at the Mac's system text size. Settings has a new "Card text size": System, Larger (+3 points), Largest (+6). The title, app line, your note, Claude's words, the choices, the reply field, the picture and the card width all grow together. It is saved in `settings.json` as `card_text`.
- **Fewer pop-ups.** Only a question and a finished change float a card and send a notification. A progress reply ("◐ working") goes quietly to the review list: the count in the menu bar, no float, no notification. A finished change shows one card, not two (its done card and its last message). With no memory file yet, old answers are not shown as new.
- **New route lines work at once.** `routes.json` is read again within a second of a change, as the Point key is. "Reload" is no longer needed.
- **Checks.** New tests for which cards float and for the text size setting (30 tests pass). `TelicDesktop --cards-png FILE --text largest` draws the cards at a size; the cards and the review list were looked at at the System and Largest sizes. A real notification removal needs the installed app.

## 0.30.12 (2026-12-20)
The owner's picks: look "A, but dark mode" for the cards; and "if I don't have the application ... open when it finishes, I want it to go into a notification ... in the top menu bar ... a number ... pending", to walk through the changes, add a thought, or approve them as done.
- **New card look: a dark speech bubble.** Each card that comes back on a note (a reply, a question, a done) shows the picture of the picked spot, the part's name and app, a state badge (◐ working, ? asks, ✔ done), your own note under a blue bar, and Claude's words beside the Telic mark. A reply bar sits at the bottom; a question shows its choices as pills over the bar; a done card has ✔ Got it. A small pointer faces the part. The card is dark in light and dark mode.
- **Changes from closed apps wait in the menu bar.** A card shows at its part only when the part can be found on the screen now (a spot or an area: when its app runs). Else it waits: the menu bar icon shows the count, the menu has "✳ Review N changes", and a Mac notification names the part. The review list opens at the top right, one card at a time, with ‹ 1 / 3 ›. Reply, answer, hide, or press ✔ Got it to approve a done change; each one leaves the list.
- **Checks.** `TelicDesktop --cards-png FILE` draws the three cards and the review list to PNGs; `--review` starts with the review list open. On a real Mac, with a copy of real notes in a test folder (`TELIC_DESKTOP_DIR`), the review list opened with 2 cards whose window was closed.

## 0.30.11 (2026-12-20)
The owner's report: "I've sent the telic message earlier, but I didn't see where it went. I don't know if it even got it."
- **The overlay finds the installed kit.** An overlay app copied to `~/Applications` sits outside the kit folder, so it found no `mcp/server.py`, and every send ended in "not rung: no kit folder": the notes were saved but no worker heard of them. It now also looks in the installed Telic plugin (`~/.claude/plugins/cache/telic/telic/<newest version>`). `kit_dir` in the overlay's `settings.json` still wins.
- **A surface can name its worker's model.** `"model": "opus"` in a surface starts a NEW worker with `claude --model opus`. Without it the worker starts on the default model, as before. A value that is not a plain model name (for example one that starts with `-`) adds nothing. A worker that already runs keeps its model. The example config's Desktop surface sets it.
- **Checks.** A new doorbell self-test check for the model rule; `doorbell.py --selftest` and `mcp/selftest.py` (67/67) pass.

## 0.30.10 (2026-12-20)
The owner's report: "It doesn't seem like the shift for more is working ... it also like is selecting ... each of the individual items versus the whole widget."
- **Shift-click works on parts that sit close together.** The comment box opened just below the picked part, so on a stack of rows (a widget list, a menu) it covered the next rows, and a Shift-click landed in the box. The box now opens beside the picked parts (right, else left), top-aligned, and goes below or above only when neither side has room.
- **A drag picks one whole area.** Dragging a frame used to pick every small part inside it (up to 30). Now it picks the frame as one part, "Area in <app>", with its picture; its text names the parts inside it ("Holds: ..."), so the worker can read what the area shows. Shift+drag adds an area to the parts already picked. A click still picks the one smallest part under the pointer.
- **Checks.** `TelicDesktop --pick X,Y,W,H` is a test drag; `--pick` now also prints the comment box position. On a real Mac: a click on a part at the right edge put the box to its left, a click on a small row put the box to its right, and a drag gave one "Area in Finder" part with the frame as its box.

## 0.30.9 (2026-12-20)
The owner's report: "you keep opening it, but not closing it???"
- **A test click closes itself.** `TelicDesktop --pick X,Y` printed the part, then left a second copy of the overlay in point mode, with its comment box, on the screen until something stopped it. Now it closes as soon as it prints. `--pick` with `--send` still closes after the send.

## 0.30.8 (2026-12-20)
The owner's ask: "It works on the desktop icons, but not the widgets. I want it to work on literally everything. Can't we have it default to a screenshot if nothing's detected?"
- **Desktop widgets are parts.** Web views (Übersicht widgets, Electron apps) often answer a hit test with a part that is not under the pointer, or with one screen-sized backdrop. The overlay now asks each app once to build its full accessibility tree (`AXManualAccessibility`), and in that case searches the window's own tree for the smallest part that holds the point. A widget layer with nothing at the point still passes the click on to Finder's desktop.
- **Every click picks something.** Where no app names a part (a canvas, a game, an app with no accessibility tree), the click picks a picture-only "Spot in <app>": a 260 × 170 box around the point, with its picture. The note tells the worker that it is picture only, and to ask the person if the picture is not clear.
- **Small parts get room in the picture.** A part smaller than 220 × 140 gets a picture of at least that size around it, so the worker sees where it sits. The part's own box does not change.
- **Checked** on a real Mac: three Übersicht widget rows each gave their own text label or widget group (15 to 180 ms); a bare wallpaper spot under the widget layer gave nothing, so the click goes on to Finder; `--pick` on two apps gave the same kind of parts as before; a spot box stays inside its display.

## 0.30.7 (2026-12-19)
The owner's report: "i cant select the desktop."
- **The desktop is a part.** The overlay left the desktop out of its window list, and skipped every screen-sized window outside the app layer. On a screen with a desktop widget layer (Übersicht and the like, which sits just above the desktop), a click on the desktop fell through to the window behind it, or to nothing. Now the desktop (Finder's icons) is in the list. A window below the apps counts only when the part it gives is under the pointer and is not a screen-sized backdrop (Finder's own desktop excepted).
- **Checked** with `TelicDesktop --pick X,Y` on a real Mac: a desktop spot under a widget layer gave the window behind it before and gives Finder's Desktop now; a bare desktop and an app page give the same part as before.

## 0.30.6 (2026-12-19)
- **The permission card follows the switches.** When both are on, its title reads "✔ Telic can point at other apps". A card that opened by itself at start closes by itself once both are on; a card opened from the menu stays until you close it.

## 0.30.5 (2026-12-19)
The owner's ask: "set option+c and alt+c as the overlay default - it's a 'comment'".
- **The default Point key is now Alt+C (Option+C on a Mac).** C is for Comment. It changes in the app page, Site Review, the embed block, the plugin setting `point_key`, the scripts (`scaffold.py`, `site_review.py`, `embed_feedback.py`), the Mac overlay (`PointKey.default`, virtual key code 8) and the docs. A key a person already chose (in a page's Settings, in `~/.telic/settings.json` or in `point_key`) stays. Option+C types ç, but its code is still `KeyC`, so the page and the overlay still read it. The Windows overlay is not part of this change.
- **Checks.** The tests that press or expect the default now use Alt+C; the tests for another key (Ctrl+Alt+K, Alt+O, a plain letter) are the same.

## 0.30.4 (2026-12-19)
- **Permissions survive a rebuild.** `templates/desktop/mac/scripts/make-signing-key.sh` makes a self-signed "Telic Local Signing" key once, in its own keychain on that Mac. `make-app.sh` signs each build with it when it exists, so macOS sees every build as the same app and the Accessibility and Screen Recording switches stay on. Without the key, the build is signed ad hoc, as before. Checked: two builds got the same designated requirement (certificate leaf hash), and `codesign --verify --strict` passes.
- **The Telic logo.** The app has the Telic icon (Finder, System Settings, the permission panes), and the menu bar shows the logo's two interlocked triangles as a template image, so it follows light and dark menu bars.

## 0.30.3 (2026-12-19)
The owner's report: "the permissions are on for my mac, but the settings tab doesn't show that to be true."
- **Live permission state.** The overlay reads Accessibility and Screen Recording again every second. The Settings window shows each one at the bottom (✔ on, ◐ off, with hover text), and the permission card updates by itself instead of showing the state at the time it opened.
- **Why a switch can be on but not count.** macOS ties the switch to one build of an ad hoc signed app, so a new build is a stranger to it. The card now says so and gives the fix: in the pane, remove Telic Desktop with −, then add it again with +. A **Restart** button quits and opens Telic, because Screen Recording counts only after a fresh start.

## 0.30.2 (2026-12-19)
A fix found in review: a Settings value saved for one page before 0.30 (most of all the Point key and Word labels) did not reach the shared file, so that page kept its old key while the others used the default.
- **Old values carry over.** At start, each shared Setting that has no shared value takes the page's own older value. It stays local until the page reaches `~/.telic/settings.json`, where it is added only if the file has no value yet: the file still wins. The embed block does the same for its Point key, theme and AI.
- **A Settings window in the desktop overlay.** The owner's ask: "no settings in the overlay menu. I have to open the JSON file ... it needs to be simple." The menu now has **Settings…** (⌘,) in place of "Open settings.json": the Point key (click, then press the new key; Esc cancels; the arrow goes back to Option+P), Wait before sending (5 to 600 s), Picture of the part, and A little of its text, in the same plain rows as a page's Settings, with the details in the hover text. A new Point key goes to `~/.telic/settings.json`, so every page takes it too. `TelicDesktop --settings` opens the window, and `--settings-png FILE` draws it to a picture for checks.
- **Checks.** `templates/qa/clicks.mjs`, `scripts/site_clicks.mjs` and `scripts/embed_clicks.mjs`: 1 new check each, each with a break. `swift test`: 1 new test (28 in all) for the key press, the shared write and the overlay's own settings.
- The CHANGELOG line for 0.30.0 that says the first app "adds what it had saved before" is true from this version on.

## 0.30.1 (2026-12-19)
The owner's ask: "make the overlay use the same Point key".
- **One Point key for the pages and the desktop overlay.** The Mac overlay now takes `kit.pointKey` from `~/.telic/settings.json`, the file the Telic pages share. It reads the file every second, so a new key set in any page's Settings works in the overlay at once. If no page set a key (or Default was chosen), the overlay's own `point_key` counts, then `Alt+P`. `protocol/desktop.md` now says the same for the Windows build.
- **Checks.** `swift test`: 1 new test (27 in all), proven to fail when the overlay's own key wins.

## 0.30.0 (2026-12-19)
The owner's ask: "whatever settings you choose stay persistent across the computer usage - regardless of the app / context you're in". Before this, the Point key, App zoom, App colors and Word labels were saved per page, so a choice in one app did not reach another.
- **One set of Settings.** The Point key, Word labels, App zoom, App colors, Look (`kit.look`) and the AI (`kit.agent`) are the same in every Telic page: an app, Site Review, and the embed block. The embed block's Look follows the theme in `kit.look`, as the apps do. Notes, the queue, and what a page has seen stay per page.
- **One file on this computer.** With full access (an installed app, the Mac app, Site Review, and the embed block on the desktop route), the Settings live in `~/.telic/settings.json`. A change goes there in 300 ms (read, merge, temp file, rename), and a page reads the file again when its window gets the focus, so another open app takes the change when you go back to it. The first app that opens the file adds what it had saved before. Browser storage keeps a quick copy for the first paint.
- **Where it cannot reach.** A page in a browser tab has no file access, so it uses only browser storage, which a browser may keep apart for each artifact. The plugin setting `point_key` is still the default for every new page.
- **Default goes back everywhere.** Default under Point key (Reset on the embed block) clears the shared key, so every page goes back to its own build key.
- **Checks.** `templates/qa/clicks.mjs`, `scripts/site_clicks.mjs` and `scripts/embed_clicks.mjs`: 3 new checks each (the change reaches the file, only Settings are in the file, a change in the file shows on focus), each with a break. The embed marker is now v9: run `scripts/embed_feedback.py` on a page again to get it.

## 0.29.0 (2026-12-19)
The owner's ask: point at anything on the screen, in any app, and get an answer back. Local only.
- **The desktop overlay for the Mac.** `templates/desktop/mac` is a Swift package (`swift build`, no Xcode) with a menu bar app. The Point key (Option+P by default, set in `~/.config/telic/desktop/settings.json`) puts a see-through layer over every display. A click picks one part, a drag picks a group. The app reads the part through Accessibility: app, window, role, name, and an AX path. It writes a note with the part, a box on its display, and an optional cropped picture. The same wait (20 s), chip, notes list, edit, delete and send now as the web pages. Answers come back as cards pinned at the part, a question shows as buttons or a field, and DONE shows a stamp and a system notice.
- **Permissions.** The app needs Accessibility. Screen Recording is optional ("◐ no picture" without it). The app asks for neither: one card names the pane and opens it.
- **Routes.** `~/.config/telic/desktop/routes.json` maps a bundle id, a window title or a localhost port to a surface. No match goes to `desktop`. Example: `templates/desktop/routes.example.json`.
- **The back half.** `mcp/adapters/desktop.py` (adapter `desktop`) keeps each surface in `~/.config/telic/desktop/surfaces/<id>/`. `mcp/server.py --wake <surface> --count <n>` rings one worker once and exits. 6 new rows in `mcp/selftest.py` (67 in all).
- **The shared design.** `protocol/desktop.md` says what the Mac and the Windows builds must share. `protocol/examples/desktop/` passes `protocol/conformance.py`.
- **Checks.** `swift test` (26 tests: the screen flip, the AX path, routes, the key rule, the wait, the store, and the shared sample file).
- Not done: the Windows build (a separate session follows `protocol/desktop.md`), signing and notarising, a login item.

## 0.28.0 (2026-12-18)
The owner's ask: a key that turns Point mode on, with a default, a setting at install, and a way to change it.
- **The Point key.** Alt+P (Option+P on a Mac) turns Point mode on and off in the app page, in Site Review, and in the embed block. In Site Review it also works with the focus inside the page copy. On the embed block it opens the collapsed bar first. The key does nothing while the focus is in a field. The page reads the key from `KeyP`-style codes, so Option+P on a Mac (which types π) still counts.
- **A plugin setting.** `userConfig.point_key` in `plugin.json` (default `Alt+P`, so the install asks nothing). Change it with `/plugin configure telic@telic` or in `/config`. The new-app and Site Review skills pass it to `scaffold.py` and `site_review.py make` as `--point-key`. The artifact hook reads it from `CLAUDE_PLUGIN_OPTION_POINT_KEY` and adds `--point-key` to the `embed_feedback.py` command it gives Claude.
- **One rule for a valid key.** Ctrl, Alt (Option) or Meta (Cmd) with a letter or digit, or F1-F12. A plain letter, Shift with a letter, a doubled modifier, or another key is refused with a message. An empty setting gives Alt+P. `point_key()` in `scripts/embed_feedback.py` and `PK.norm` in each page use the same rule.
- **Change it on one page.** Settings > Point key: click, then press the new key (Esc cancels). Default (Reset on the embed block) goes back to the page's own key. The Point button's tooltip names the key.
- **Where the key is stored.** The app page: `<meta name="telic-point-key">`. Site Review: `SITE.pointKey`. The embed block: `data-point-key` on `#aflKit`. The embed marker is now v8: run `scripts/embed_feedback.py` on a page again to get the key.
- **Checks.** `scripts/embed_feedback.py --selftest`: 4 new rows (18 in all), each with a break. `templates/qa/clicks.mjs`, `scripts/site_clicks.mjs` and `scripts/embed_clicks.mjs`: 6, 7 and 7 new checks, each with a break. The checks set the page's own key first, so a new app made with another key still passes its own `qa/clicks.mjs`. Tested with an app and a Mac app made with `--point-key Ctrl+Alt+K`: `verify.py` and `qa/clicks.mjs` 0 FAIL. `templates/qa/desk.mjs` now sends `KeyP`-style codes for letter and digit keys, as a real keyboard does.

## 0.27.6 (2026-12-18)
The owner's ask: a drag frame that finds nothing must say so.
- **An empty drag frame now answers.** In Point mode, a frame that holds no part (for example on a page drawn on a canvas) shows "✖ Nothing picked: no part sits inside that frame. Click a part, or drag over parts." A frame that holds parts works as before.
- `scripts/embed_clicks.mjs`: 2 new checks and 1 new break.

## 0.27.5 (2026-12-17)
The owner's ask: the worker's replies must show in the app, not only in the MCP tools.
- **A reply window in the embed block.** On the desktop route, the block reads `.kit/threads/<note id>.json` of each note about every 6 s. If a note has an agent message that the person has not marked as read, a small window shows the note, the last 3 messages ("Claude" or "You"), a field "Reply to Claude", a Reply button and a Got it button. Reply adds a `person` message to the file (the file is read again right before the write, at most 200 messages are kept, the folder is made first). A write error shows "✖ Not saved" on the button. Got it keeps the read message ids in the block's own store. A missing or damaged file means no messages. Thread text is set as text only. The window does not redraw while the person types.
- **Opt out.** A page with its own reader sets `window.__afl_threads = false`: the block then does not poll and shows no window. `window.__afl.threads()` gives the messages of each note.
- **Requests list.** A row with a reply shows "◆ 1 reply".
- **The worker prompt** has a new step: answer each note in its thread, with the `reply` tool or by writing the thread file; a `person` message is the person's reply.
- **The embed marker is now v7.** A page with v6 reads as old: run `scripts/embed_feedback.py` on it again.
- `scripts/embed_clicks.mjs`: 5 new checks (45 in all) and 5 new breaks.

## 0.27.4 (2026-12-16)
The owner's ask: note 42 on the TV. Reply threads on the Fire TV surface.
- **`reply` works on the TV.** It runs `tv_notes.py reply <note id> <text>`. It refuses a note id that is not a number, and a text of 0 or more than 1,000 characters, before it runs anything. If the TV does not know the note, the script says no and the worker sees the error.
- **The person's replies reach the worker.** `answers` gives each `✔ REPLY` line as `{kind: "reply", note_id, text, at, id}`, with the answers. `collect_notes` gives them as `replies`, like the website. `ask` also passes on any reply its run printed. The script drops a reply from the TV when it prints it, so none is thrown away.
- **The TV side is installed.** The Fire TV home app with reply threads and the new `tv_notes.py` went on the TV on 2026-12-12. A reply went from the Mac to the TV and one came back on 2026-12-16. Another TV needs its own app update first; without it, `reply` fails with the script's error.
- **Checks.** `mcp/selftest.py`: 6 new checks (reply ok, unknown note, bad input, answers with replies, collect with replies, collect with no notes) and 2 new breaks.

## 0.27.3 (2026-12-16)
The owner's report: on a live artifact, a click on Point closed the bar.
- **The cause.** The page had a rule for every svg (`svg{min-width:900px}`, for wide drawings). The rule reached the kit's icons. Each icon became 900 px wide, and the Collapse icon covered the whole bar, so each click on the bar was a click on Collapse.
- **The fix.** The kit's svg rule now sets `min-width`, `min-height`, `max-width` and `max-height` again and takes no clicks. The button is the only click target. The embed marker is now v6: run `scripts/embed_feedback.py` on a page again to get the fix.
- **The quick path stays on the entry page.** `artifact.publish(html)` replaces `index.html`. On a sub-page of a multi-file artifact, the quick path read `index.html` and could publish over it. Now a sub-page has no quick path: the Point click opens Claude's comment box.
- `scripts/embed_clicks.mjs` has 2 new checks (40 in all), each with a break. Both failed on 0.27.2. The older checks did not see the fault, because their sample page had no svg rule.

## 0.27.2 (2026-12-15)
The owner's ask: an automated doorbell on Windows.
- **Windows wake.** Windows has no pty, so the doorbell cannot type into a running worker. Now, on Windows, a worker whose turn has ended gets the line as a new turn with `claude --bg --resume <session> "<line>"` (the same session, the same id). A busy worker is left alone: one thread looks every 15 s and sends the line when its turn ends (it gives up after 15 minutes; the next ring tries again). The log says "queued" for that case.
- **Start at log-in on Windows.** A shortcut in the Startup folder runs `pythonw -X utf8 scripts\doorbell.py` (no window). A log-in task in Task Scheduler needs admin rights; the shortcut does not.
- Tested on Windows 10 with Blender 5.3.1: ring 1 started the worker "Blender change"; ring 2 reached the same worker through `--resume`. Both notes got a reply and DONE, with no prompt.

## 0.27.1 (2026-12-15)
The MCP server now starts on Windows.
- `scripts/doorbell.py` loads `pty` only where it exists. The server imports this file, so on Windows it stopped at start with "No module named 'termios'".
- On Windows, `run_claude` runs `claude` directly (no `/bin/zsh`). Typing into a running worker (`attach_send`) still needs a Unix pty, so on Windows it reports that it could not type.
- `.mcp.json` sets `PYTHONUTF8=1`, so notes with marks like ◐ and ✔ read correctly on Windows.
- Tested on Windows 10: a node note from the Blender add-on, then `collect_notes` (row WORKING), then `mark_done` (row DONE). `mcp/selftest.py`: 49 of 55 pass; the 6 that fail start a fake Unix `claude` for `wake`.
- Windows needs a real `python3` command. If `python3` opens the Microsoft Store, copy `python.exe` to `python3.exe` in the Python folder, or turn off the App execution alias.

## 0.27.0 (2026-12-15)
The owner's ask: a way to work with Blender's nodes in an intuitive way.
- **Node pins.** The Blender add-on now has its Telic tab in the Shader Editor and the Geometry Node Editor too. Select one or more nodes, write a note, press Send. Each node goes to the worker as one part (kind `tool-part`) with the tree, the node name and type, and its inputs.
- **The same marks on nodes.** A node of an open note gets a frame and "◐ WAIT", "◐ SENT", "◐ WORKING" or "✔ DONE" in the node editor, as objects do in the 3D view.
- A material's own tree is always named "Shader Nodetree", so its parts go by the material ("material:Stone"); a node group goes by its own name ("nodegroup:Ripples").
- `scripts/blender_check.py` has 9 new checks. With the 0.26.0 add-on, 4 of them fail.

## 0.26.0 (2026-12-12)
The owner's ask: a one-line change took about 3 minutes, because the note went to a long build session.
- **The quick path.** On an artifact that declares `sample` and `artifact` as well as `comments`, Send in the kit's box asks Haiku (`claude-haiku-5-5`, tier quick, on the viewer's own Claude account) for a small edit to the page's stored source (`fetch("index.html")`, checked on a live artifact). The page applies at most 6 find-and-replace edits, each found exactly once, with no scripts, links, URLs, handlers or comments, and the kit block untouched, then publishes itself with `artifact.publish`. The page reloads with the change and says "✔ Changed: …".
- **Everything else still goes to Claude.** A "pass" from Haiku, an edit that fails a check, or an error turns the button to Send to Claude, which opens Claude's comment box with the words copied. A publish conflict says the page changed and asks for the note again.
- `onSendToClaude` (catching Claude's own Send) is not offered in the owner's view today, so the quick path lives in the kit's box.
- The publish hook and the feedback-controls skill now say to declare all three capabilities, and to read the live artifact before a republish. Block marker v5.

## 0.25.0 (2026-12-12)
A fault report from the owner's storyboard artifact: notes sent with the kit's button never reached the Claude session that watched the artifact ("A listening Claude session's configuration blocked the reply").
- **What we saw.** The kit's threads had `source: page` and `sent_by_user: false`. A thread made in Claude's own comment box with Send to Claude arrived and got a reply. We did not see which call the page made (`sendToClaude`, or the silent `create` fallback); both give a page thread that a watching Claude does not act on.
- **The fix: Claude's own comment box.** On an artifact with the comments capability, a Point click now opens Claude's comment box on that part (`openComposer`, the element only). You write there and press Send to Claude, so the note is your own send. If the box does not open, the kit's box shows, and its Send tries again and copies the words. `sendToClaude` stays only for a view that has no `openComposer`.
- Block marker v4: run `scripts/embed_feedback.py` on a page to upgrade its block, then republish the page.

## 0.24.2 (2026-12-12)
- **The front door is now `/telic:start`.** Claude Code puts a plugin's commands under the plugin's name, so the 0.24.1 command was `/telic:telic`. `/telic:start` reads better. To get a bare `/telic` on your own computer, add `~/.claude/commands/telic.md` with one line: `Run the /telic:start command of the Telic plugin with: $ARGUMENTS`.

## 0.24.1 (2026-12-12)
The owner's ask: one general command.
- **`/telic`, the front door.** With nothing after it, it shows where things stand in the current folder: the surface, open and done notes, waiting questions, and the last change. It reads only. With a wish after it ("review my site", "make me an app that ..."), it sends the wish to the right skill.

## 0.24.0 (2026-12-11)
The owner's ask: one name across GitHub, the plugin, the local folder, and the website. The kit is now **Telic**.
- **New name everywhere.** The repo is `calebgrimes/telic` (old links redirect). The plugin and marketplace are `telic` (`/telic:new`, `/telic:site-review`). The MCP server is `telic`. The Blender add-on file is `telic.py`, and its sidebar tab is "Telic". New logo and icon.
- **Old names still work where people already have them.** The embed marker and the opt-out meta are read under both names, so no page gets a second block. A page keeps its notes in `~/ai-feedback-loops/<page>/` if that folder is there. The config and log paths look for `telic`, then `ai-feedback-loops`, then `artifact-app-kit`. `ARTIFACT_APP_KIT_NO_UPDATE_CHECK` still works beside `TELIC_NO_UPDATE_CHECK`.
- **Needs a step:** reinstall the plugin under the new name, run `doorbell-install.sh` again (new launchd label `com.telic.doorbell`; it prints the command that stops the old one), and reinstall the Blender add-on. See README > Moved from ai-feedback-loops.
- **Blender: pin anytime.** Hold Option (Alt) and click a mesh to drop a pin, with no mode to start or end, as in the Claude app. It works in Object Mode; in Edit Mode, Alt+click stays Blender's loop select.
- **Blender: a key to start Point mode**, Ctrl+Alt+N by default. Change both keys in the add-on's Preferences. The panel shows them.
- **Blender: no seconds count.** The panel says "N note(s) wait" and the ring still goes after the wait. Point mode stays on after Send.

## 0.23.2 (2026-12-10)
The owner's ask: propose the bolder version once, at plan time.
- **Intent skill: an optional Stretch line.** `template.md` (under Purpose) and `change-template.md` (under Proposed outcome) have a line "Stretch (optional)": the version that sounds impossible, and the check that would prove it. The worker fills it in the draft. If it is too big, the worker says so in Open questions. The person decides. Only the accepted scope is built. The line is advice, not a gate.
- The scaffold's `templates/intent.md` is unchanged: setup fills it, and no draft step follows.

## 0.23.1 (2026-12-10)
The owner's report: a thread reply sent while the worker was finishing was never seen.
- **Cause.** The worker had started on 0.22.0. A worker keeps the kit tools it started with, so it had no thread tools and could not read the reply. The doorbell also told it only "new notes", and replies came only through `answers`.
- **The doorbell replaces an old worker.** It records which worker it started and on which kit version (`.kit/worker-kit.json`). If a ring finds a worker from another version whose turn has ended, it stops it and starts a fresh one with the brief. A busy worker is never stopped: it gets the line.
- **Replies come with notes.** `collect_notes` now also gives the person's new thread replies (`replies`), once in total with `answers`. The wake line names thread replies.
- **Checks.** Doorbell selftest: 4 new checks (record, replace, busy guard, wake line), each proven to fail on broken code. `blender_check`: replies through `collect_notes`, handed over once.

## 0.23.0 (2026-12-10)
The owner's ask: "We need the talk back system".
- **A thread on each note.** `<project>/.kit/threads/<note id>.json` holds `{note, messages: [{id, from: agent|person, text, at}]}`. Each message is 1 to 1,000 characters; a thread keeps 200 messages. Each writer re-reads the file right before it writes and adds only its own message (the small race that remains is noted in the code as a `shortcut:`).
- **Worker side.** New MCP tool `reply(surface, note_id, text)` (website, app, and Blender surfaces). It refuses an unknown note id and an over-long text. `answers` now also gives each new person message once, as `{kind: "reply", note_id, text, at, id}`; the old answer entries are unchanged. The server instructions tell the worker to reply when it starts a note, when it finishes (say what changed), and when it is unsure.
- **Blender sidebar (native).** Each note card shows the latest message and a count, a **Thread** toggle (one open at a time; at most 20 messages shown, "N earlier"), a reply field and a **Reply** button. Reply rings the doorbell with a count only. "● NEW" marks an agent message you have not read, until you open the thread. Done notes have threads too. The 2 s poll reads a thread file only when its mtime changed, and only for notes in the list.
- **Protocol.** `surface-contract.md` has a Thread section; the back half has a `reply` operation.
- **Checks.** `mcp/selftest.py`: 6 new checks and 2 new breaks. `scripts/blender_check.py`: 15 new checks.
- **NEW survives a restart.** What you have read is kept in `.kit/blender-read.json`. "● NEW" is a shape and a word with no color icon, because Blender's swatch icons hold red.
- **Checked live.** The card, the Thread button, and the thread were checked in Blender 5.3.

## 0.22.0 (2026-12-10)
The owner's two notes on the Blender surface.
- **"◐ WORKING" shows on the object.** The Blender adapter's `collect` adds a row `| <note id> | <parts>: "<text>" | WORKING | |` to `changes.md` for each new note (it makes the file, or the Rows table, if it is missing; never a second row for one id). The add-on already read that file every 2 s, so a WORKING (or NEEDS, BLOCKED) row now shows "◐ WORKING" in orange on the object and in the panel. Order: WAIT, SENT, WORKING, DONE. The viewport redraws when a mark changes. `mark_done` now works with no worker setup. The seed text lives in both the add-on and the adapter; the check fails if they differ.
- **Mark a point, or a part of a mesh.** A **Point** button (modal): click on a mesh to pin it (ray cast; object, face index, hit point in the object's local space, so the pin follows the object). Esc or the button again ends it; a click on empty space does nothing; the selection and scene are untouched. In Edit Mode, Send uses the selected faces (or vertices) as one `region` part (first 500 indices stored, "N faces" in the name). Ids: `<afl_id>:p:<short>` and `<afl_id>:sel:<hash of sorted indices>`. The overlay draws a diamond and the mark word at each pin; the panel shows pending pins with Clear pins. Send with nothing marked says "✖".
- **Protocol.** `part.schema.json` adds the kind `point` (`region` was there).
- **Check.** `scripts/blender_check.py`: 20 new checks (ray cast, local space, clamped box, Edit Mode via bmesh, ids, conformance, WORKING and DONE on pins). Five breaks were proven to fail it.
- **Not checked.** The modal click, the cursor, the overlay drawing, and the panel layout need a live window (no GPU in the check).
- **The notes list collapses** (the owner's note: the queue was awkward). Notes is its own sub-panel with an arrow, and its header shows the counts ("Notes · 1 open · 3 done"). Each note is a small card: its mark and objects on one line, its text wrapped to 3 lines, and icon buttons for Edit and Delete. Done notes stay hidden until "Show N done" is on.
- **No old DONE frames on open.** A note that was DONE before the file opened, or before the add-on loaded, gets no new 8 s frame.

## 0.21.2 (2026-12-10)
- **Fix: the Blender worker found no ledger.** `mark_done` needs `changes.md` with a Rows table, but nothing made one for a Blender folder, so the first live worker had to invent its own form. The add-on now writes an empty ledger at the first Send if the folder has none. The check proves it (the old add-on fails).
- **"✔ DONE" frames fade by themselves** (the owner's note). A DONE frame stays in the viewport for 8 s (`DONE_SHOW`), then goes away. The note stays in the panel list. The check proves it (the old add-on fails).

## 0.21.1 (2026-12-10)
- **Fix: the Blender add-on said "✖ The doorbell did not answer" after a good ring.** The doorbell answers HTTP 202, and the add-on took only 200 as success. It now takes any 2xx. The check's stand-in doorbell now answers 202, like the real one, so the old code fails it.

## 0.21.0 (2026-12-10)
The owner's decision: the feedback loop lives inside Blender.
- **Blender add-on.** `templates/blender/ai_feedback_loops.py` (one file; Edit > Preferences > Add-ons > Install from disk). A "Feedback" tab in the 3D viewport sidebar. Select objects, write a note, and Send. Each selected object is a part (kind `object`, id = a UUID kept in the custom property `afl_id`, so a rename keeps it). The note waits 20 s (restarts on each note, pauses while you type or edit), then goes to `<folder of the .blend>/.kit/notes.json` and the add-on rings the doorbell with the surface name and a count. The panel lists notes (Edit, Delete, Delete all, Send now), shows the worker's questions with choice buttons or a text field, and shows "◐ SENT" and "✔ DONE" on each object, in the panel and as a viewport overlay (blue and orange, shape and word).
- **Adapter `blender`.** `mcp/adapters/blender.py` is a three-line subclass of the website adapter. Nothing needed an override.
- **Protocol.** `part.schema.json` adds the kind `object`. New sample set `protocol/examples/blender/`.
- **Check.** `scripts/blender_check.py` runs inside Blender (`--background --factory-startup`): 34 checks, from the unsaved file to the adapter's `collect`, `mark_done`, `ask`, and `answers`. Four breaks were proven to fail it.
- **Docs.** `templates/blender/README.md`; a help-wanted section for Maya, Cinema 4D, and Houdini in `docs/help-wanted-agents.md`.
- **Not checked.** The live viewport drawing (the overlay) and the sidebar layout: the check has no GPU and no window. A real Blender session must confirm them. The "✔" and "◐" glyphs need the Blender font to have them. The doorbell ring was tested against a fake local server only.

## 0.20.0 (2026-12-10)
The owner's decision: the minimized loop sends to Claude from our own comment box, not from Anthropic's.
- **Direct send.** With the full grant `{"comments": {}}` the block calls `sendToClaude` (one call per batch, never one per note). Send in the box is the viewer's click and sends at once (`anchorFor` is the first call in the handler). The timer never sends: a note left waiting shows "◐ Ready: click Send" and a click on the chip (or Send now in Requests) sends it. One comment per send: a short header and each note numbered with its part and group, anchored on the first note's part, split only if over 4 KiB. Later notes in the same visit go to the same thread (`threadId`). Claude replies in the thread.
- **Fallbacks.** `writers_only` or `off`: a plain `create()` comment and "◐ Posted as a comment; only editors can send to Claude". `no_session`: "◐ No Claude session is open to receive it", with Post as comment and Copy. `composer_only` (or an old page): `openComposer` as before. No capability: Copy.
- **Status, shape and word.** "◐ Sending", "✔ Sent to Claude", "✖ Not sent: <reason>". A failed send keeps every note. `consent_required` makes exactly one call and never loops; `claude_unavailable` posts nothing and keeps the notes.
- **Block marker is now v2**, so the hook asks for an upgrade of pages that carry v1.
- **Hook, skill, README** now tell Claude to declare `{"comments": {}}` and not `composer_only`. A note over 3,500 bytes is refused when added (the 4 KiB limit).
- **Tests.** `scripts/embed_clicks.mjs`: a fake full comments namespace; 7 new checks, 8 new breaks.
- **Not checked.** Only a live claude.ai run can prove: that consent is asked at the first send, that a click on the chip counts as a "recent gesture" after the awaited `canSendToClaude` and `anchorFor`, that `canSendToClaude` answers as the types say, and that Claude replies in the thread. The fake follows the type definitions only. The app template (`templates/index.html`) still uses `composer_only`.

## 0.19.0 (2026-12-10)
The owner's decision: every artifact Claude builds gets the feedback loop, as a minimized version. (The repo was already at 0.18.0 when this work began, so this release is 0.19.0.)
- **A minimized block for any page.** `templates/embed/feedback-embed.html`: one style, markup, and one script, all under `#aflKit`, with a marker comment `<!-- ai-feedback-loops:embed v1 -->` at the start and the end. It shows ONE small, quiet circle (the agent mark) in the corner. One click opens the 0.17 bar: Point and comment (click, Shift-click group, drag frame, with the comment box and waiting notes), a notes chip, Requests, Settings (Light, Dark, Auto, AI agent), and Collapse. It remembers open or collapsed for each page. Every state has a shape and a word, the accent is blue, and the agent color shows only on its mark.
- **Three ways to send.** (a) Installed desktop app with full access: the notes file `.kit/notes.json` and ONE worker, as in the app template. (b) The artifact comments capability: Send opens the comment box on the pointed element (`openComposer({element})`). (c) Otherwise "✖ Cannot send here" and a Copy button.
- **`scripts/embed_feedback.py`.** Inserts the block before `</body>` (at the end of a page with no `</body>`), replaces an older block, does nothing for a page with `<meta name="ai-feedback-loops" content="off">`, and `--check` exits 0 or 1. `--selftest` has 12 rows, and `--selftest --break` proves 9 of them can fail. A page with the full app loop (the app template or Site Review, found by `id="pointBtn"`) gets no second loop.
- **`scripts/artifact_hook.py` and a PostToolUse entry in `hooks/hooks.json`.** After an artifact publish (`publish_files`, `publish_version`, `edit_version`, or a tool named `Artifact`), a page without the current block gets a plain message to Claude: run the script, publish once more, declare the comments capability. A page that has the block, opted out, or cannot take raw HTML (made from a type) is silent or skipped. It never blocks: exit 0 always, errors go to stderr. `--selftest` has 19 rows, and `--selftest --break` proves 8 of them can fail. A page with the full app loop is silent too, and a damaged template cannot break the exit 0.
- **Click test.** `scripts/embed_clicks.mjs` (25 checks, 28 breaks): collapsed at the start, one click opens, collapse, remembered after a reload, the host page's computed styles and layout unchanged, point and comment, the three delivery routes, group and drag select, Settings. `SHOTS=<folder>` saves eight screenshots (833x573 and 390x800: collapsed, expanded, comment box, Settings in dark).
- **Not checked.** The real artifact runtime was not used: the desktop and comments capabilities were faked. Whether `openComposer` accepts a prefilled text is not known: the block passes the text, copies it to the clipboard, and says so in its status line. The hook was tested with written tool input, not inside a live Claude Code session. The block does not survive a host page that rewrites `document.body.innerHTML` after load.

## 0.18.0 (2026-12-09)
An idea from a partner's feedback system: the page finds its DONE by note id, shows when the worker last picked up, and checks each note at the edge.
- **DONE is matched by note id, not by count.** The brief gives each note an id ("Note <id>: ...") and tells the worker to write that id in the `#` column of the note's row. The page marks a note done only when the row with ITS id says DONE. A row with no id (or a wrong id) marks no note, so the note stays open. A DONE row that was already there at the send does not count. The old count rule and its `shortcut:` comment are gone. This matches the MCP `mark_done`, which was already by id.
- **Last pickup line.** The server writes `.kit/pickup.json` (`{at, ok, error}`) on every `collect_notes` call, also when it finds no note and also when it fails. The Notes list shows the last pickup: `✔ Picked up N s ago` (blue), `◐ Delayed — last pickup N min ago` (orange; a sent note waits over 3 minutes with no pickup and no ledger row), or `✖ Pickup failed` (orange). The chip shows a delay or a failure. A good line never follows a failure until a newer good record comes.
- **Send ends point mode.** Send (the button and ⌘↩ or Ctrl+Enter) ends point mode, so the wait starts and the note travels with no second click. Both pages.
- **Stricter notes.** A new note has a UUID id (`crypto.randomUUID`); an older note with a number id still loads and is still marked done by that id. A note over 65,536 bytes, or with text over 4,000 characters, is refused with "✖ Note not saved: ..." and the comment box keeps the words. The comment field stops at 4,000 characters. The same id with the same content is the note already there; the same id with other content is a conflict. The server and `note.schema.json` reject unknown top-level fields. `collect_notes` lists a refused note in `rejected` with the reason. New rule R8 in `conformance.py`.
- **Old saved notes.** A sent note saved by an older kit has no uid and no stale-row guard: its id is its number, and a DONE row with that number marks it done.
- **Tests.** Each new check has a break that makes it fail: click tests in `templates/qa/clicks.mjs` and `scripts/site_clicks.mjs` (two open notes with one DONE row, a row with no id, a stale row, the brief, good, late, and failed pickup, Send ends point, resend, conflict, size, cap), six new guards in `mcp/selftest.py --break`, and R8 samples in `conformance.py --selftest --break`.
- **Not checked.** The real-world check (a note from a real surface through a real worker) was not run. The pages ran only in the fake desktop layer, not in the installed Mac app or the Claude artifact. `crypto.randomUUID` needs a secure page. The pickup line was tested with written pickup files, not with a live worker.

## 0.17.0 (2026-12-09)
- **The app matches Site Review.** The app page `templates/index.html` now has the same kit chrome as Site Review 0.16.1. The app keeps its own extras: App zoom, the What's new list, the Guide, Change this app…, and the App colors choice. The app's own content is still not changed by any look control.
  - **Settings.** No Style row. One "Button outlines" switch replaces the Style row and the old Outlines switch. A selected option shows a tint and bold text, with no underline. Text has "Comment box text" (12 to 28 px, with steppers); the comment box has no A− or A+ buttons. AI agent is one compact logo dropdown (aria-label and tooltip name the agent; each menu item shows the logo and the name). Reset look returns all to the defaults.
  - **Bar buttons are true circles** at every button size and text size. With word labels on, a button may be a pill.
  - **Requests.** One line per request, with a shape and a word. "Clear finished" hides DONE, FAILED, and DROPPED rows (kept in this browser; `changes.md` is not touched), "Show cleared" brings them back, and "Cancel waiting" asks once in the popover, then drops the notes that are not sent or collected. Each action says what it did.
  - **Old saved looks load.** An old Outline style (or old outlines setting) is Button outlines On, any other style is Off. Old themes map to Light or Dark (or Auto, as before).
- **Tests.** `templates/qa/clicks.mjs` turns on the Site Review checks (`v2`) for the app and adds one check with a break for each item above. Removed controls (Style row, second Outlines switch, Filled and Square) no longer have checks.

## 0.16.1 (2026-12-09)
- **Comment box text size is set only in Settings.** The A− and A+ buttons are gone from the comment box (the owner's note). Settings > Text > Comment box text still sets it.

## 0.16.0 (2026-12-08)
- **Send to Claude reaches the kit worker.** The tool notes list now delivers by itself. It saves the notes to `kit-notes.md` in the review folder, then sends them to ONE worker named "ai-feedback-loops kit change", started in the kit folder. It uses the same find, start, and attach path as site notes. The worker reads the notes, follows the repo's skills, works in a worktree, runs the tests, and marks each note done in `kit-notes.md`. It never touches the site's folder.
  - Where the kit folder has no `.git` (an installed plugin copy), no worker starts. The page says "◐ Saved. These notes are about the kit itself: send them to its authors", shows the issues address, and a "Copy as issue" button. No network call.
  - The result line is "✔ Sent to the kit worker (started)", "(messaged)", or "(already sent)", or "✖ Not sent: <reason>". A note that was sent goes once.
  - `site_review.py make` embeds the kit folder in the page (`kitDir` in the SITE line).
- **Requests can be cleared.** "Clear finished" hides DONE, FAILED, and DROPPED rows from the list (kept in this browser; `changes.md` is not touched). "Show cleared" brings them back. "Cancel waiting" asks once in the popover, then drops the notes that are not yet sent or collected. Each action says what it did.
- **Settings.** A selected option shows a tint and bold text, with no underline. The Filled and Square button styles are gone. One switch, "Button outlines", replaces the Style row and the old Outlines switch: On puts a hairline outline on each bar button. An old saved Outline style or outlines setting loads as On, any other style as Off.
- **Bar buttons are true circles.** An icon-only bar button has equal width and height at every button size and text size. With word labels on, a button may be a pill.
- **AI agent is a dropdown.** One compact button shows the chosen logo (aria-label and tooltip name it). Its menu lists each agent with its logo and name.
- **Comment box text size.** Settings > Text has "Comment box text" (12 to 28 px, with steppers). The comment box has A− and A+ buttons. It is saved with the look, and Reset look clears it.
- **Scope.** The Settings, comment box, and Requests changes are in Site Review. The app page `templates/index.html` keeps its own Settings (Style row, Outlines switch) for now.
- **Tests.** New checks with breaks in `scripts/site_clicks.mjs` for each item above, and a fake desktop layer that records the folder of each started worker (`__cwds`) and can fail a start (`__bgFail`).

## 0.15.0 (2026-12-08)
- **A new look, picked by the owner from three researched directions.** The research note is in the local library (button design: Apple, Material 3, Radix, Linear, Figma).
  - The bar is one thin surface with hairline dividers. Its buttons are borderless icons from one icon family. A selected button shows a soft tint and a dot under the icon.
  - Settings is a dense inspector: names in the left column, controls in the right. Text size is one number field with steppers.
  - Requests is one line per request, with ✔ DONE, ◐ WORKING, ◆ NEEDS YOU, ✖ FAILED, or ○ WAITING.
- **Color.** The five color themes are gone. The theme is Light, Dark, or Auto, with real dark colors. Blue is the one accent. The connected agent's brand color shows only on its own mark. An old saved theme loads as Light or Dark.

## 0.14.1 (2026-12-08)
- **Tool note box on top.** With Settings (or any popover) open, the tool note box used to open behind it. Now the comment box is the top layer, and it opens beside an open popover when there is room, so it never hides its own part. It stays inside the window at 833 px and at 390 px wide.
- **Point at one control in a popover.** In tool mode, a popover was one big part. Now the smallest control under the pointer is the part, with a plain name: "Button style: Outline", "Shadows switch", "Text size slider", "Smaller text button", a section heading. A tool-mode click or press does nothing to the control: the popover stays open, and no style, switch, or slider changes.
- **Group and frame in tool mode.** Shift-click adds a control to a group ("Group of 2"), and a drag frame picks every control inside it. One note names the group.
- **Send to Claude.** The tool notes list has a Send to Claude button. It saves the notes to `kit-notes.md` in the review folder (the kit's own notes, never the site worker) and shows "✔ Sent: ..." with the file, or "✖ Not sent: <reason>". Before, only Copy for Claude existed, and its file save failed without a sign.
- **Tests.** 13 new click checks with breaks in `scripts/site_clicks.mjs`, and a comment-box-on-top check in `templates/qa/clicks.mjs`.

## 0.14.0 (2026-12-06)
- **Settings is a real control panel.** Both pages now have five sections: Text, Buttons, Color, Layout, and Behavior.
  - Text: the px number with − and +, a slider, and 4 presets.
  - Buttons: a style row (Soft pill, Outline, Filled, Square, Ghost), sliders for button size and roundness, and switches for word labels and shadows.
  - Color: the 5 named themes and a custom accent color.
  - Layout: sliders for spacing and bar height.
  - Behavior: switches for motion and high contrast outlines, and the AI agent row.
- Each change shows at once and is kept. A selected item shows "✔", and each switch says On or Off in words. Reset look returns all to the defaults. Old saved looks still load.
- Only the kit's own bar and panels change. The app's or site's content keeps its colors.

## 0.13.0 (2026-12-06)
- **The intent.md system.** A new skill `intent` keeps each project in scope as the person builds. The root `intent.md` holds the scope of the whole app or site: purpose, audience, in scope, out of scope, constraints, how we will know it works, and a change log. A bigger change gets `intent/<date>-<name>/` with `intent.md`, `spec.md` (numbered requirements), and `plan.md` (files, order, risks, proof). Each file has a `Status: draft|accepted|done|closed.` line in its first 3 lines.
- **A scope check in the worker loop.** The `app-change-worker` and `site-review` skills tell the worker to read `intent.md` before each change. In scope and small: build it, with no extra gate. Out of scope, or it changes a constraint: ask ONE question in the app ("Add it to the scope", "Do it once, keep scope", "Skip it"). Big change: write the intent, spec, and plan, and ask for the person's go in the app before building. A separate reviewer agent reads the diff against the spec before release, where the agent can start one.
- **The person keeps the gates.** Only the person's answer in the app accepts, changes, or closes an intent. The worker is the product owner (draft) and the builder. Nobody approves their own work.
- **The board.** `scripts/intents.py` lists the intent files of a project or a folder of projects (`--all`, `--check`). `--check` fails on a missing status and on an open intent unchanged for 14 days. It skips worktree copies and template files. `--selftest` proves each rule can fail.
- **Setup writes a draft.** `site_review.py make` writes a draft `intent.md` into a new review folder (from `--purpose` and the page list), and never changes an existing one. A new app gets a draft from the scaffold, now in the same sections. Both ask the person to accept it in the app the first time.
- **Protocol 0.2, Scope.** `protocol/README.md` has a Scope section: where `intent.md` sits in the stages (read at Act, a change only with a yes at Ask back, status done at Confirm, the decisions kept beside the library at Remember) and the role map. `protocol/surface-contract.md` says the worker MUST read `intent.md` before a change when it exists.
- **Briefs and MCP.** Both pages, the doorbell, and the MCP server instructions carry the line "Read intent.md first; out-of-scope or big changes ask in the app before building." `read_state` also returns the Status and title of `intent.md`.
- **Tests.** `scripts/intents.py --selftest` (with breaks), two `site_review.py --selftest` rows (a new folder gets the draft, an existing one is kept), an `mcp/selftest.py` row with a break for the `read_state` intent, and a `doorbell.py --selftest` row for the brief line.

## 0.12.0 (2026-12-06)
- **Two cues in the loop.** If the person goes back and forth on one part (bigger, smaller, bigger), the worker adds a control for it (a slider, steppers, a toggle, or a picker) and stops guessing. If the person asks for "more X" on one part 2 or more times, the worker asks ONE question in the app: should it research X?
- **The worker grows a local library.** On yes, the worker researches, then saves what it learns in the project: `.kit/library/<topic>.md` (terms, tools, sources, what to try next), a line in `.kit/library/INDEX.md`, and a project skill when a procedure repeats. Later workers read the index first. A download, an install, or a paid tool needs the person's yes first.
- **Protocol 0.2.** New Stage 8, Grow, in `protocol/README.md`. The surface contract and the `app-change-worker` and `site-review` skills follow it.
- **`history` on each collected note.** `collect_notes` on a website or app adds the earlier notes on the same part (same part id or selector), newest first, at most 5, as `{id, text, status}`. A `changes.md` row sets the status. `note.schema.json` has the new optional field.
- **Briefs.** Both pages, the doorbell, and the MCP server instructions name the two cues and point at `.kit/library/INDEX.md`.
- **Tests.** `mcp/selftest.py` has a history check with a break (two earlier notes come back newest first with the ledger status) and a check that a new part has an empty history.

## 0.11.0 (2026-12-06)
- **Text size is a number.** Both pages show the kit's text size in px, with − and + steppers and a field to type a value from 10 to 24. The four buttons stay as presets (13, 15, 18, 21 px). The default is now Small (13 px). A saved choice is kept.
- **Themes no longer recolor the app.** In the app template, a Look theme changes only the kit's own bar, popovers, and lists. The app's content keeps its own colors. The old app-wide size row is now named "App zoom".
- **The app saves its notes to a file.** With full access, the app template writes `<app folder>/.kit/notes.json` in the same form as Site Review, and shows notes the worker collected as "◐ with the worker".
- **What's new from the worker.** `whats_new` now writes `<project>/.kit/whats-new.json` (the last 50 entries) for websites and apps. Both pages read it and show new entries: the app in its What's new list, Site Review in a small card.
- **The app adapter works.** It uses the website adapter on the app folder: collect, ask, answers, mark_done, and whats_new.
- **Wake for other agents.** A surface's `agent.start` (an argv list with `{brief}`) starts a non-Claude agent in the project folder, one copy at a time. Codex and Gemini stay unconfirmed: see `docs/help-wanted-agents.md`, the note for the first person who runs them.
- **Doorbell fix.** A background worker that ended its turn shows "blocked", the same as one that waits on a question, so every ring after the first was held. The doorbell now reads the end of the worker's transcript: a pending tool request waits, an ended turn gets the ring.

## 0.10.0 (2026-12-06)
- **Site Review saves its notes to a file.** With full access, the page writes `<work folder>/.kit/notes.json` each time the notes change (add, edit, delete, sent, size or group). It writes a temp file and renames it, at most once in 500 ms. Without full access nothing is written. The page is the only writer of that file.
- **Each part has its real box.** When you point, the page measures the part in the frame (its box and the frame size), and keeps its plain name, kind, page path, selector, and a short text excerpt. Old notes without a box get a zero box.
- **The MCP server can pull them.** `collect_notes` on a website returns each waiting or sent note once, and records the ids in `.kit/collected.json`. The server is the only writer of that file. Without `notes.json` it still returns the open `changes.md` rows. The page shows a collected note as "◐ with the worker" and never sends it again in its own push.
- **Push stays.** The brief still carries the notes, and now says the notes are also in `.kit/notes.json`. If the work folder is a git repo with no `.kit/` ignore line, the brief tells the worker to add one. The page edits no site file.
- **Note numbers are never used twice.** The page keeps the last number, so a new note never gets the number of a note that is gone (the number is the note id in the two files).
- **Protocol.** The example `notes.json` for the website is now in the form the page saves, and `conformance.py` reads that form.
- **Tests.** New checks, each with a break: a valid box inside its viewport, an edit and a delete rewrite the file, no file without full access, "with the worker", a collected note is not pushed again, and the `.gitignore` line. `mcp/selftest.py` checks collect once, a later note, and the changes.md fallback.

## 0.9.0 (2026-12-06)
- **The MCP server.** `mcp/server.py` gives any AI worker (Claude Code, Gemini CLI, Codex CLI, or another MCP client) the same tools for the worker's half of the loop: `list_surfaces`, `collect_notes`, `ask`, `answers`, `mark_done`, `whats_new`, `read_state`, `write_state`, and `wake`. It is a local stdio server, Python standard library only, with no port.
- **One adapter file for each surface.** `mcp/adapters/website.py` reads and writes `changes.md` and the `ask/` folder in the `ask.py` form. `mcp/adapters/fire_tv.py` runs a TV project's `tools/tv_notes.py`. `app.py` is a stub that says `supported: false`. A new surface is one file.
- **The config.** `~/.config/ai-feedback-loops/surfaces.json`, else the doorbell config. See `mcp/surfaces.example.json`. No tool returns a token.
- **Plugin users get it by itself.** `.mcp.json` at the plugin root starts the server in Claude Code. `mcp/README.md` shows the setup for Gemini CLI and Codex CLI (TO CONFIRM).
- **One wake for both.** The doorbell's find, start, and wake steps are now one function, `wake_worker` in `scripts/doorbell.py`. The doorbell and the `wake` tool both call it. The doorbell's checks are unchanged.
- **Tests.** `mcp/selftest.py` talks MCP to the server over stdio, against a fake website folder, a fake TV project, and a fake `claude`. `--break` takes out the state cap, the surface lookup, the one-worker rule, and the question limit, and shows that each one's check fails.
- **Renamed to ai-feedback-loops.** Install again with the new names:
  `/plugin marketplace add calebgrimes/ai-feedback-loops` then `/plugin install ai-feedback-loops@ai-feedback-loops`. Slash commands are now `/ai-feedback-loops:new`, `/ai-feedback-loops:feedback`, and `/ai-feedback-loops:site-review`. The doorbell keeps its old launchd label and reads `~/.config/ai-feedback-loops/` first, then the old `~/.config/artifact-app-kit/`. The update check variable `ARTIFACT_APP_KIT_NO_UPDATE_CHECK` still works.
- **Neutral wording.** The kit is described as a feedback loop for any surface and any AI worker. Words in the page that name the worker ("asks", "Copy for ...") follow the AI setting in the gear. Claude artifacts and Claude Code are the first surface and the first agent, not the only ones.

## 0.8.0 (2026-12-06)
- **The wait pauses while you point.** The 15 s wait did not run while the comment box, the list, or an edit was open. It now also stops while Point is on. The chip shows "⏸ 2". When you stop, the full 15 s starts again. Same in Site Review and in the app template.
- **One quick call for each batch.** Before, a small model (Haiku) ran once for each note, as you wrote it. Now ONE call runs for the whole batch, right when the wait ends. It marks each note small or large and groups notes that one change can do together. The brief to the worker lists notes by group ("Group A: notes 1 and 3 belong together; make one change."), large groups first, and a large group still gets one question first. If the call fails, gives a wrong answer, or takes more than 8 s, the batch goes ungrouped with no sizes, as before. It never blocks a send.
- **Quick step for any AI.** A small table in the page (`QUICK`) holds the quick command for each AI: Claude (`claude -p --model haiku ...`), Gemini (`gemini -p ... -m <model> -o json`), and Codex (TO CONFIRM, skipped). Gemini has no default model: the page maker sets `data-quick-model` on `<html>`, and with none, the quick step is skipped. The Gemini CLI has a `flash-lite` alias in its source, but nobody ran it end to end here.
- **Agent mark.** The gear's Look group has a new AI row: Claude, Codex, Gemini, Other. The choice is saved on this computer; the page maker can set `data-agent` on `<html>` for the first choice. It changes the mark on the Point button (the Claude spark, the OpenAI and Gemini logos from Simple Icons, or a plain sparkle) and picks the quick command. The mark turns white while you point. **The worker start command is still Claude only in this release**: only the quick step and the mark follow the setting.
- **The protocol.** `agent.quick` (`cli`, `args`, `model`, `confirmed`) is new in `surface.schema.json`. The Wait stage describes the quick step. The three examples are updated.
- **Tests.** New checks in both suites, each with a break: the wait does not run while Point is on and runs after it ends, ONE quick call for 3 notes, a good answer groups the brief, a bad answer (not JSON, a missing note, a duplicate note, a wrong size) goes ungrouped with no sizes, a slow call is skipped, each agent has its own mark that turns white, and the AI setting picks the quick command. Old checks that expected one Haiku call for each note are changed.

## 0.7.0 (2026-12-05)
- **Quieter chip, shorter wait.** The notes chip shows only "◐ 2", with no countdown in the bar (its title still says when). Notes now go 15 seconds after the last one, not 20.
- **Better buttons.** The bar's buttons are soft white pills like the notes chip. The wrench, Requests, and Settings icons come from the Lucide set.
- **Look settings.** The gear now has a Look group. Pick a text size (Small, Medium, Large, Extra large) and a color theme (Blue, Teal, Graphite, High contrast, Dark). It changes only the kit's own tools: the bar, the pop-ups, the comment box, the notes list, the pins, and the Claude asks card. It never changes your site or app.
- **Saved and quick.** The choice is saved on this computer and applied before the page shows, so it does not flash. Reset look goes back to Medium and Blue.
- **Readable in every theme.** Each theme keeps text at 4.5 to 1 contrast or better. Orange still means "needs you" in every theme.
- **Both templates.** The same Look group is in Site Review and in the app template.
- **Clearer bar icons.** The wrench, Requests (now a three-line checklist), and Settings (now sliders) are redrawn to fit their round buttons with the same line weight as the spark. The Tool notes chip now shows the wrench and the count, and says "Tool notes (2)" when you hover or use a screen reader. The app has the same Requests and Settings icons.
- **Tests.** Six new checks in each suite (sizes in order, Extra large fits a 390 px window, each theme sets its colors, contrast, reload keeps the choice, Reset), each with a break.
- **The protocol.** `protocol/` writes down the loop that the website, the app, and the TV already run: seven stages, two channels, JSON Schemas for parts, notes, asks, and the surface manifest (with the agent it uses), a surface contract, and `conformance.py` (`--selftest`, `--break`) with one passing example for each surface.
- **Fork watch and update check.** A weekly workflow (`scripts/forks.py`) lists forks that are ahead of the kit and opens one issue with their new commits. A SessionStart hook (`scripts/update_check.py`) says once a day if a newer version exists. Both have `--selftest` and `--break`.
- **Doorbell, for screens without Claude.** A TV or a kiosk can now start or wake its change worker on your Mac by itself. `scripts/doorbell.py` listens for a short ring (a token and an IP allow list for each screen). It types one line into the running worker, or it starts one with `claude --bg`. Each worker reads and rewrites a state file, so the next one knows what happened. At most one action per screen in 30 s. One log line for each ring, with no note text.
- **Install with launchd.** `scripts/doorbell-install.sh` writes the agent file and prints the `launchctl` command for you to run. `--uninstall` removes it.
- **Tests.** `doorbell.py --selftest` uses a fake `claude`. `--selftest --break` shows that the token, IP, and 30 s checks fail when their guard is taken out.
- **Guides.** The hand-over steps of both skills name the doorbell as an option.

## 0.6.0 (2026-12-05)
- **Comment on the tool itself.** Site Review has a new wrench button. Click it, then click any part of the review tool: the bar, a button, the Notes chip, a popover, or the comment box. The part gets a dashed orange outline and the words "Tool note". The comment box opens and names the part.
- **Each tool note records the moment.** It saves which popovers were open, the text on the Notes chip, the window size, and the kit version.
- **Tool notes stay apart from the site.** They never go to the change worker and they never change the kit. They sit in their own list, "Tool notes (N)".
- **Copy for Claude.** The list has a Copy for Claude button. It copies the notes as plain text to paste into a chat. With full access it also adds them to `kit-notes.md` in the review folder. The list stays until you press "✕ Clear".
- **One mode at a time.** Escape ends tool mode. Turning on Point turns tool mode off, and the other way round. In tool mode you cannot reach the site, so a link click does nothing.
- **Tests.** One new check for each of these in `scripts/site_clicks.mjs`, each with a break.

## 0.5.5 (2026-12-05)
- **The comment box grows.** It grows with your text up to 130 px, then scrolls. Before, it stayed one line in the desktop app, because that browser does not have the CSS rule the box used. Same fix in the app.
- **App: an old error clears when you type.** Same fix as Site Review in 0.5.4.

## 0.5.4 (2026-12-05)
The rest of the fixes from the test of the Site Review page.

- **The hover box stays in the page.** The dashed box no longer draws over the bar or makes the page longer when you point at the whole page.
- **A picked page or body works.** It now has a valid name, so its mark shows. Same fix in the app.
- **Point while a page loads.** If you click Point as a new page loads, the new page gets the crosshair and no text selection.
- **Keyboard.** A popover that you open takes the focus. When you close it, the focus goes back to its button. The Notes chip keeps one steady label, with no countdown for a screen reader. Settings and Requests name the popover they open. The Point button label says "Pointing" while it is on.
- **Claude asks.** The card is no taller than 60% of the window and scrolls. Opening another popover closes the card.
- **Colors.** The placeholder in the comment box and the orange badge and error text now have contrast of at least 4.5 to 1. The orange is a little darker.
- **Settings is an icon.** It has the same round icon button as the others, with a gear drawing.
- **Notes.** The old "Not sent" error goes when you add a note or press Delete all. Escape on a note you are editing saves the edit. An open edit holds the send timer, so the old text never goes. The "Click to send" chip now opens the list, and Send now is its button. The list closes after a good send.
- **Comment box.** The error goes when you type. The "SENT" picture is hidden from screen readers and is not a dialog.
- **Tests.** One new check for each fix in `scripts/site_clicks.mjs`, each with a break. One new check in `qa/clicks.mjs` for the app fix.

## 0.5.3 (2026-12-05)
More fixes from a second test of the Site Review page.

- **The page always loads.** A saved note from an older kit, or a damaged one, no longer breaks the page for good. The page fixes each note when it loads, or drops it if it has no text.
- **The comment box stays on screen.** When the text field grows, the box moves up so Cancel and Send stay in view. It does the same when the window changes size. Same fix in the app.
- **One Send for a fast double press.** Pressing Command+Enter twice very fast sends one note, not two. The field also clears after Send. Same fix in the app.
- **Popovers fit a narrow screen.** Settings, Notes, Requests, and the Claude asks card are no longer wider than a 390 px screen.
- **Marks follow the page.** The group pill moves when the page copy scrolls. The select boxes, pill, pins, outlines, and the open comment box follow the page when the window or the page layout changes.
- **One number for each note.** A note keeps its number from the first send until DONE. A new note takes the next free number. The notes list shows the number for waiting and sent notes.
- **Reduced motion.** The comment box now stops its pop-in when the person asks for less motion.
- **Escape closes every popover.** This includes Settings, Notes, Requests, and Claude asks, also when the cursor is inside the page copy. Each bar button resets its open state. Requests now has this state too.
- **Tests.** One new check for each fix in `scripts/site_clicks.mjs`, and for the two app fixes in `qa/clicks.mjs`, each with a break. `qa/desk.mjs` has two new steps: `size=WxH` and `reduce=on`.

## 0.5.2 (2026-12-05)
Fixes from a test of the Site Review page.

- **The hover box goes away.** The dashed box that follows the pointer no longer stays on a part. It hides when the comment box opens, after Send or Cancel, and when the pointer leaves the page. Same fix in the app.
- **Sent notes that never finish.** The worker brief now says to keep `changes.md` in the main folder, never in a git worktree, so the page can read the rows and clear the note's ◐. The app brief and `changes.md` rules say the same. In Site Review, a sent note that waits more than 10 minutes shows the notes chip, and the notes list shows it as "◐ Sent, waiting for DONE" with a "✕ Clear" button.
- **The comment field fits the card.** The text field no longer sticks out past the right edge of the comment box in Site Review. The app was already right, and its test now guards it.
- **Cancel and Send in the comment box are round ✕ and arrow buttons.** Each is 34 px, with an aria-label and a title. The "◐ SENT" pill after Send stays. With "Show word labels" on, each shows its word.
- **A picked page or body no longer shows the page's style text in its name.**
- **The Point and comment button shows a Claude spark.** It keeps its color. While pointing, the spark turns white on the blue button.
- **Tests.** New checks for the hover box, the field width with short and very long text, clearing a stuck note, and the brief wording, each with a break, in `qa/clicks.mjs` and `scripts/site_clicks.mjs`.

## 0.5.1 (2026-12-03)
Send a comment with the keyboard.

- **Command+Enter sends.** In a comment box, Command+Enter (Ctrl+Enter on Windows and Linux) does the same as the Send button. Plain Enter still makes a new line. It works in the app's comment box and Change dialog, and in the Site Review comment box. It does nothing while you type with an input method (a composing key press).
- **You can find it.** The Send buttons have a title and `aria-keyshortcuts`, and the text fields end their hint with "(⌘↩ to send)".
- **Tests.** New checks that Command+Enter and Ctrl+Enter send and that plain Enter does not, in `qa/clicks.mjs` and `scripts/site_clicks.mjs`, each with a break (two more runs in each `--break`). `qa/desk.mjs` `key=` now takes modifiers, for example `key=Meta+Enter`.

## 0.5.0 (2026-12-03)
The point-and-comment parts now look and move like the reel film. The behavior rules do not change.

- **Film colors in light mode.** Person blue #0A84FF, label blue #0A6CFF, Claude orange #FF9F0A, waiting text #B25000, ink #10141C. Dark mode keeps the Okabe-Ito colors. Each state has a shape and a word: "◐ SENT", "✔ DONE", "◆ Claude asks".
- **The pick.** A click shows a ring (25% to 125%, 0.34 s). The part gets an outline: thick dashes on a white halo, a light blue fill, dashes that move slowly, the part's own corners, a snap on (1.2 to 1, 0.2 s). The pin has a white ring and a shadow.
- **The comment box.** Large corners, a soft large shadow, a pop (0.82 to 1, 0.2 s), a 2 px blue text field with a blue caret, a Cancel pill and a dark Send pill. The header shows a plain name of the part ("coin", "3 buttons", "2 parts"), not code. The brief to the worker still carries the code name.
- **Send.** The box shows "◐ SENT" (orange text and border, Cancel hidden) for about 1 s, then closes. The pin keeps a ◐ until the change is DONE.
- **DONE.** When `changes.md` shows the change as DONE, a tilted "✔ DONE" stamp lands on the changed part (2.2 to 1 in 0.3 s). The pins and outlines fade. In the app, the What's new tour runs after it. In Site Review the stamp is alone.
- **Group and drag select.** A dark pill counts the parts ("1 part", "Group of 2", "4 selected"). A drag gives each part a select box with EIGHT handles (4 corners, 4 sides) and a white halo. The drag frame has a light blue fill. A notes chip bumps when a note joins.
- **Claude asks.** The card has a 3 px orange border and large corners. The header is "◆ Claude asks" in dark orange. The choices are pills side by side, and the one you pick turns blue with a "✔". Claude's arrow is orange and carries a small "Claude" tag. The asked part gets the orange long-short dash outline with a light orange fill.
- **The top bar is icons.** "Point and comment" is a starburst (filled blue with a white burst while pointing), Questions is a "?" with its count, the notes chip is "◐ 2 · 14 s", Requests is a checklist with its open count, and the gear stays. Each keeps an aria-label and a title with the full words, so the tooltip explains it. Settings has "Show word labels" (saved; also in Site Review): each icon then shows its word ("Point and comment", "Questions", "Notes", "Requests"). Each state still has a shape and a word (in the title, and on screen with labels on).
- **Same in Site Review,** and `tools/app_drive.py mark` uses the orange outline and tag.
- **Reduced motion.** No motion, and the same end states.
- **Not in this version.** No A/B ghost previews of the choices on the part.
- **Known limit.** A batch is matched to the rows of `changes.md` by counting DONE rows, not by id, because the worker briefs carry no note id. A batch stays "waiting" if a row stays open.
- **Tests.** New checks for eight handles, the plain name, "◐ SENT", the orange arrow, the DONE stamp, no words in the bar by default, the labels toggle, and an aria-label on each icon button, each with a break: `verify.py` (8 checks), `node qa/clicks.mjs --break` (9 runs), and `node scripts/site_clicks.mjs --break` (8 more runs). The chip's words are now its title, so tests read `title`.

## 0.4.1 (2026-12-03)
Two fixes from the end-to-end test.

- **Every note is sized before it goes.** A note added before full access now gets its small or large mark before the send, in the app and in Site Review. Before, the first batch went with no marks.
- **Site Review reads the site from your Mac.** With full access, the page loads each page, its CSS, images, and fonts from the site folder, and reloads when a file or `changes.md` changes. The worker no longer republishes after each batch, because a new version turns full access off and stopped the auto-send. It republishes only when you ask.
- **Known limit:** the app template still publishes a new version for each change, so after a change click the chip once to send.

## 0.4.0 (2026-12-03)
One Send button. Your notes go by themselves, and Claude asks before a large change. Both the app and the Site Review page.

- **No queue button.** The comment box and the Change dialog have one Send. The note waits in a saved list. The chip in the bar counts down, and 20 seconds after the last note every note goes to the worker as one batch. The wait stops while the list or a comment box is open.
- **The list stays yours.** Click the chip to edit a note, delete it (its pins go with it), delete all, or send now. A failed send holds the notes, shows why, and does not try again by itself. One send at a time, so the timer and a click never start two workers.
- **Size check.** A quick Haiku call (no tools, settings, or MCP servers) marks each note small or large. The batch puts large notes first, and a note marked large makes the worker ask one question in the app, with its plan, before it builds.
- **Drag select and group select.** In pointing mode, drag a frame over parts: each part gets its own select box with corner handles. Shift-click builds a group. One note for the whole group, with a pin on each part.
- **Claude asks back with a highlight and a small animation.** Claude's arrow glides from the card to the part, the outline pulses, and `ask.py --demo "dx,dy,dw,dh"` (and `demo` in `ask_user`) shows a ghost of the part that moves or grows.
- **Site Review gets the whole loop,** and Claude asks in the page: `make` copies `ask.py` into the review folder, and the page reads `ask/` after full access. Until full access, the chip asks for one click ("● Click to send").
- **Site Review fixes.** `make` prints the one-time trust step with the exact folder, and keeps `ask/` out of git. `files` never lists `changes.md`. A page with full access from an earlier visit connects at load, so the size check and Claude asks work at once.
- **Drag on a link.** While pointing, a drag that starts on a link or an image draws the frame; the native drag is off.
- **Tests.** New click tests for the timer, the stop while the list is open, Edit, Delete, the size mark, a held note, drag select, a nested part, and group select (`qa/clicks.mjs`). New page checks with breaks in `verify.py`. `desk.mjs` gets `drag`, `shiftclick`, `frame:` selectors, and `--url`. New `scripts/site_clicks.mjs` with `--break`.

## 0.3.0 (2026-12-03)
A second use of the loop: review a whole static website, not only an app.

- **Site Review.** New skill `site-review` and command `/artifact-app-kit:site-review`. A private artifact shows copies of every page of a static site in a same-origin frame, with the Page menu, Point and comment, numbered pins, the queue, Send queue to ONE worker named "<site name> change", and Requests from `changes.md`. Root links point at the copies under `site/`.
- **`scripts/site_review.py`.** `make` fills `templates/site-review/review.html` from a site folder (pages from each `index.html` and `.html` file, titles from `<title>`), and copies itself and a `README.md` into the review folder. `check` fails when a page has no file. `files` prints the publish list and skips dotfiles, `.git`, `node_modules`, `__pycache__`, and `--exclude` globs. `--selftest` proves each check can fail.

## 0.2.0 (2026-12-01)
The whole loop now runs inside the app: point, send, Claude asks, the change lands live, a tour shows it, and Requests shows ✔ DONE.

- **Claude asks.** The change worker asks short questions inside the app with `tools/ask.py` (`ask`, `answers`, `show`, `--wait`). A card opens at the bottom left with buttons or a text box. The part the question is about gets a dashed orange outline with a blue label. A badge counts open questions, Q opens and closes the card, and questions group into one thread per request. The worker brief now tells the worker to ask one 10 to 20 word question at a time, with `--point`.
- **Claude's pointer.** One overlay arrow, `#claude-cursor`. The tour moves it, and in the Mac app `tools/app_drive.py` (shot, eval, click, mark, cursor) drives it over a debug port on 127.0.0.1.
- **What's new tour.** One engine for every tour: a fixed nav bar (version · step · title, ‹ › Close, ← → Esc), a blue ring that dims the rest, a card beside the part, a glide-and-ripple demo that presses nothing, Show it for hidden parts, a catch-up list (unseen count on ⚙, Play all unseen, Mark all as seen), a Guide (?), and reduced-motion support. It replaces the 0.1 tour bubbles; the seen state of a 0.1 app carries over.
- **Mac app target.** `scaffold.py --target mac` adds `electron/`: a frameless window with its own close, minimize, and full-screen buttons, a `window.claude` desktop shim (fs, child processes, a terminal through `/usr/bin/script`, notifications), live reload when `index.html` changes, and `npm run package`. Pick it for the mic or the camera, no claude.ai, or a native window. Electron and the packager are pinned exactly.
- **Connect Claude (optional, Mac app).** `scaffold.py --connect` adds `tools/mcp_server.py` (standard library MCP over stdio) with `app_status`, `get_requests`, `show`, `ask_user`, and `app_call` for the app's own `APP_TOOLS`. The app listens on 127.0.0.1 on a random port with a random token in `.connect.json` (mode 600). Web pages and wrong tokens are refused. "Allow changes" starts off.
- **Checks.** `verify.py` has a check and a break for each new part, plus file checks for the Mac app (debug port, isolation, channel rules, pinned versions). `qa/clicks.mjs` tests the ask card and the tour. New `qa/mac_app.py` tests the real Mac app end to end with a temp HOME.

## 0.1.2
- Clean the test Chrome profile on Ctrl-C and on a kill too.

## 0.1.1
- Delete the temp Chrome profile after each test run.

## 0.1.0
- First release: the artifact app with Point and comment, the comment queue, Change this app…, Requests, and a What's new tour.
