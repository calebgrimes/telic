# Telic Desktop for Windows

Point at any part of any app on your screen. Write a note. The note goes to your AI worker. The answer comes back as a card next to the part.

This is the Windows build of the desktop surface. The design is shared with the Mac build: read `protocol/desktop.md`. The Mac build is in `templates/desktop/mac`.

## What you need
- Windows 10 or 11.
- Python 3.9 or newer on the PATH (it rings the worker, and it runs the tests).
- Git on the PATH, only if another AI than Claude does the work.
- Nothing else. The build uses the C# compiler that ships with Windows (.NET Framework 4.8, `csc.exe`). It installs nothing: no SDK, no NuGet package, no registry change.

## Build and run
1. Run `build.cmd`. It writes `build\TelicDesktop.exe` and `build\TelicTests.exe`. The `build` folder is not committed.
2. Run `build\TelicDesktop.exe`. A tray icon appears. There is no installer, no login item, and no setting change.
3. Press the Point key (default `Alt+C`, C for comment). Blue edges appear on every monitor.

## Use it
- Click a part. It gets a dashed blue outline and a numbered pin. A click that slips (under 8 points) still picks the part.
- Where no app names a part, the click picks a picture-only "Spot in <app>" (260 x 170 points). A small part gets a picture of at least 220 x 140 points.
- Drag a frame (24 points or more) to pick one whole "Area in <app>". Its text names the parts inside ("Holds: ..."). A frame around one thing picks that thing.
- Shift+click adds a part. Shift+click on a picked part takes it out. With 2 or more picks, the comment box shows one numbered chip per pick: click a cross to take that pick out. The last one out closes the box. A note holds 30 parts at most.
- Write the note. Click Send, or press Ctrl+Enter. Esc leaves point mode and closes the comment box.
- Drag any Telic panel (a card, Requests, the comment box) by any spot but a text field. A moved card stays where it was put.
- A chip at the bottom right shows the state with an icon and a word: WAIT (with the seconds left, "paused" or "press Send"), NOT SENT, FOR YOU, WORKING, or a cross with the reason of a failure. Click the chip to open Requests.
- The notes wait after the last note, for the time in Settings, **Send after**. Point mode, the comment box and an open Requests panel stop the wait. After a send that failed, nothing goes by itself until you press Send, or write or change a note.
- When the wait ends, the notes move to the worker's folder and the app runs `python <kit>/mcp/server.py --wake <surface> --count <n>`. The message holds a count only, never note text.
- An answer shows as a card next to the part, with the picture of the spot, the part name and app, a state badge (asks, done) and the words of the AI, beside its mark. Only a question and a finished change float a card. A progress reply waits in Requests, and so does a card whose part is not on the screen. The tray tip and the tray menu show how many need you.
- Answer a question with one of its choices, or type in the reply bar. Words that were not saved stay on the card, with the reason. The card and the conversation in Requests share the typed words. A card stays open while you type on it.
- Hover the picture on a card: the large picture shows in its own panel, left of the card (right of it only at the left screen edge).
- Esc on a card (click it first, so it has the keyboard) closes it. The request, and the words that you typed, stay in Requests.
- The mic button on a card and in a conversation (shown only when Settings has a Dictation app and key) focuses the reply field and presses the dictation key.

## Requests
The Requests panel holds every request. It takes the place of the notes list and the review list of the older versions. Open it with a click on the chip or in the tray menu.

- Six views, each with a count: **All**, **For you** (the AI asks, or there is a new reply or result), **Waiting**, **Working**, **Finished** and **Cleared**.
- Each row shows a state: Waiting, Not sent, With Claude (or the name of the other AI that has it), Asks you, Answered, Done, Failed or Dropped. A number is the count of new replies, and a dot is a new result.
- Pick rows with their check boxes, or all rows of the view with the one at the top. Then send, clear, bring back or delete them. Delete and Clear show Undo for 10 seconds. A request that an AI has is stopped when Undo is over.
- A row opens as a conversation in the same panel, also a cleared one. A reply on a finished or cleared request opens it again.
- A request that waits can change: open it and press Edit.
- A done request goes to Cleared by itself two minutes after its end, when you have seen it and the panel is closed.

| Key | In the list | In a conversation |
|---|---|---|
| Up, Down | move to a row | |
| Left, Right | the view before, the view after | |
| Space | pick the row | |
| Enter | open the row | send the reply |
| Ctrl+A | pick all, or none | |
| Ctrl+Enter | send the picked ones, or all that wait | send this one now |
| Ctrl+K | clear the picked ones, or all finished ones | clear it |
| Ctrl+B | bring back the picked ones | bring it back |
| Ctrl+E | | edit it, while it waits |
| Backspace, Delete | delete the picked ones | Ctrl+Backspace deletes it, if you typed nothing |
| Ctrl+Z | Undo | |
| Page Up, Page Down | scroll | scroll |
| Tab, Shift+Tab | go to each button; Enter or Space presses it | the same |
| Esc | close the panel | back to the list |

Blue is you. Orange is the agent and the wait. The app never pairs red with green. Every state has an icon and a word, so color is never the only signal. The look is "Native frost" (the Mac look B): a soft panel with a hairline edge, in a light or a dark value of every color. Telic's own icons come from `templates/desktop/icons.json`, which the build embeds, and are drawn with GDI+. Every control has hover text.

## Settings
Right-click the tray icon and choose **Settings...** (or start `TelicDesktop.exe --settings`). The top row says who does the work. Below it there are 9 rows in two groups, with the details in the tooltip of each row:
- **Who does the work**: a click opens the list of the AIs, and a row there opens the page of one AI. See "Another AI than Claude" below.
- **Point key**: click the button, then press the new key (Ctrl or Alt with a letter or digit, or F1 to F12). Esc cancels. **Reset** goes back to `Alt+C`. The key goes to `kit.pointKey` in `%USERPROFILE%\.telic\settings.json`, so every Telic page takes it too.
- **Send after**: Normal (this app's own wait: `debounce_seconds`, 20 seconds if it is not set), 5, 15, 30 or 60 seconds, or Only when I press Send. It takes the place of "Wait before sending". It goes to `kit.sendAfter` in the shared file, so the Telic pages use the same choice.
- **Pop up replies**: on or off. Off: no card opens, only the count changes, and the reply waits in Requests. A question that belongs to no request still opens a card, because it has no other place. It goes to `kit.popReplies` in the shared file.
- **Picture of the part**: on or off. The picture goes with the note, to the AI that does the work.
- **A little of its text**: on or off.
- **Appearance**: System (follows the Windows app mode, `AppsUseLightTheme`), Light or Dark. It goes to `appearance` (a missing key means System). The panels draw again within a second.
- **Card text size**: System (the Windows text size), Larger (+3 points), Largest (+6 points). The text, the card and the picture grow together. It goes to `card_text`.
- **Dictation**: Off, Superwhisper or Wispr Flow. It goes to `dictation_engine`. Off hides the mic button.
- **Dictation key**: click the button, then press the key the dictation app listens for (Ctrl or Alt with a letter or digit, or F1 to F12). It goes to `dictation_key`. Set the same key in the dictation app.

A change works at once, with no restart. The window also shows what Telic needs on this computer, live: a check icon and "Ready" (blue), or a cross icon with the reason (orange). On Windows that is the Point key (is it registered, or taken by another app) and UI Automation (it needs no permission).

## Another AI than Claude
Claude does the work until you pick another AI. The same links work for the Telic pages ([docs/link-an-agent.md](../../../docs/link-an-agent.md)). Telic signs nobody in.

1. Click the top row of Settings, then the AI. **Copy instructions** gives you a text for that AI. It links itself, and the page shows the link by itself.
2. Click **Check link**. Telic starts the program with a small test, for 3 minutes at most, with no shell and no console window. **Cancel** or a late end stops the program and all that it started.
3. Read the three rows under "What goes to ...": your notes and replies, the picture of the part, and a copy of one project. Click **Choose** and pick the project. It must be the top of one git project with a commit, and with no git filter of its own (Git LFS is fine).
4. Click **Use**. The button is off until the link is good and a project is chosen. The notes that wait go to that AI now.

Claude checks each change before it goes in. With no Claude on this computer, a card asks you. **Use Claude** is always the way back.

A link needs the full path of an `.exe` file. A link that starts `cmd.exe`, or a `.cmd` or `.bat` file, shows with the reason and never starts: `cmd.exe` can run a part of a note as a command.

## Files
All files sit in `%USERPROFILE%\.config\telic\desktop`. Set `TELIC_DESKTOP_DIR` to use another folder.

| File | Writer | Use |
|---|---|---|
| `settings.json` | you, or the Settings window | `point_key`, `debounce_seconds`, `picture`, `text_excerpt`, `kit_dir`, `card_text`, `appearance`, `dictation_engine`, `dictation_key`, `agent` (no key: Claude), `agent_folder` |
| `%USERPROFILE%\.telic\agents.json` | an AI that links itself | the command that starts each AI (the app only reads it). `TELIC_AGENTS_DIR` moves the folder of this file and the next one. |
| `%USERPROFILE%\.telic\agent-checks.json` | the Telic pages, and Check link | the result of the last check of each link |
| `%USERPROFILE%\.telic\settings.json` | the Telic pages, and the Settings window | the shared settings: `kit.pointKey` (it wins over `point_key`), `kit.sendAfter` and `kit.popReplies`. The app reads them again every second. If a new Point key is taken, the old key stays and the chip says why. Set `TELIC_SHARED_SETTINGS` to use another path (tests). |
| `routes.json` | you (read again within a second of a change) | which app goes to which surface (see `../routes.example.json`) |
| `app-state.json` | the app | the replies and results that you have seen, and the message about a damaged file until you close it. The form of the older Windows version is read too. |
| `surfaces\<id>\queue.json` | the app | notes in the wait |
| `surfaces\<id>\requests.json` | the app | its memory of each request: sent, ended, seen, cleared, and what a delete can bring back |
| `surfaces\<id>\.kit\notes.json` | the app | sent notes |
| `surfaces\<id>\.kit\ends.json` | the MCP server | when each request ended, and how many times (the app only reads it) |
| `surfaces\<id>\.kit\other.json` | the MCP server | the notes that another AI has (the app only reads it) |
| `surfaces\<id>\shots\` | the app | a picture of each part (optional) |

The app writes each JSON file whole: a temporary file in the same folder, then a rename. If a write fails, your words stay in the box and the app shows `✖` with the reason. If another program has the file open, the app tries again for a fifth of a second. A damaged `queue.json`, `requests.json`, `app-state.json` or `notes.json` is kept under another name, and Requests says so.

## Limits and privacy
- No network connection, no listener, no telemetry. An AI that you link has its own connection: its page says what goes to it.
- No text from password fields. `picture: false` stops all pictures. `text_excerpt: false` stops all part text.
- UI Automation cannot read the window of an app that runs as administrator when Telic does not. The app shows one card with the app name, and the part is the whole window.
- The picture is a screen copy of the part. If the copy fails, the note goes with `◐ no picture`.

## Test
Run `python tests\run-tests.py` from this folder. It builds the app, runs the unit cases, writes a sample note with `TelicDesktop.exe --write-sample <folder>`, and checks that note with `protocol/conformance.py` and with the real MCP server (`collect_notes`). Exit code 0 means every step passed.

The unit cases port the Mac tests: selector and id, routes, the Point key, the wait, the 2-display box case, the store, the rules of Requests, and the links of the AIs. The test program takes the place of an AI: no real one starts.

Other switches of `TelicDesktop.exe`:
- `--write-sample <dir>`: write one note into `<dir>`, then exit.
- `--pick X,Y`: print the part at a screen pixel as JSON, then exit. It only reads.
- `--shot-test <dir>`: run the real windows against a test store (set `TELIC_DESKTOP_DIR`, `TELIC_NO_WAKE=1` and `TELIC_SHARED_SETTINGS` first). It hovers a card picture, drags a card with real mouse events, opens Requests, picks with Shift-click and a frame, presses Esc, opens Settings, and writes a picture of each to `<dir>`. It prints PASS or FAIL for each check. It needs an unlocked screen.
- `--panels-png <dir>`: draw every panel (comment box, chip, Requests in each state, the cards, Settings, the AI screen) in the light and the dark look with fixed example words, one PNG each. It reads no store of yours and sends nothing. It needs a Windows desktop session.
- `--requests-check [--break]`: press the keys of the real Requests panel, of the cards and of the AI screen on a made-up store, off the screen. No other app gets a key. It prints PASS or FAIL for each line. With `--break` it sends no key and no click, so it must fail.
- `--version`: print the version. It is the Mac version that this build matches. It can be lower than the plugin version.
- Test variables: `TELIC_DESKTOP_DIR`, `TELIC_NO_WAKE=1` (no worker ring, no dialog), `TELIC_KIT`, `TELIC_SHARED_SETTINGS`, `TELIC_AGENTS_DIR`, `TELIC_AI_WORK` (the work folder of the AIs).

## Known gaps
- The panels use a flat tinted surface. They do not blur what is behind them as the Mac frost does. Windows draws the line around an open drop-down list.
- The overlay, the cards, the hover zoom, a mouse drag, Shift-click, a frame and Esc were run on a real screen with `--shot-test` (1024 x 768 at 100 percent), in the version before Requests. It was not run again since. The test calls the pick and Esc code directly: it sends no real key press and no mouse click on the point-mode overlay (it does send real mouse events for the hover and the drag). Other monitors, other DPI scales and several monitors at once are not checked.
- Requests and the cards were checked with `--requests-check` and `--panels-png` only, not in daily use.
- Requests keeps its scale when it moves to a display with another scale. Start Telic again to get the new one.
- The AI screen was checked with `--requests-check` and `--panels-png` only. No real AI was linked on Windows, and the folder picker and the copy button were not pressed.
- No screen reader was tried. Each button has a name, and the panel tells where the keyboard is.
- The words of a conversation cannot be selected with the mouse.
- The administrator card is unverified. It needs a UAC prompt to test. The app treats "access denied" on the target process as "runs as administrator".
- The wake (`python <kit>/mcp/server.py --wake`) was run on Windows 10 with Claude Code 2.1.354 and a real worker: three notes in a row, one of them while the worker was busy, reached the same worker. A reply from a card and the app's own Send use the same command, but nobody ran them with a real worker yet. A worker that waits on a question gets nothing, and the app does not say so.
- `state.url` is empty. The app does not read the address of a browser window yet. Routes by `port` use the window title only.
- The mic key press (the dictation app) is not tested. The card has no speech-bubble pointer toward the part. Esc needs the keyboard on the panel: there is no global Esc key.
- A frame drag does up to 64 hit tests on the UI thread (the Mac build does up to 196).
- The picture is taken at the moment of the click. An outline of a part picked earlier can show in it.
