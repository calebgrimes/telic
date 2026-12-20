# Telic Desktop for Windows

Point at any part of any app on your screen. Write a note. The note goes to your AI worker. The answer comes back as a card next to the part.

This is the Windows build of the desktop surface. The design is shared with the Mac build: read `protocol/desktop.md`. The Mac build is in `templates/desktop/mac`.

## What you need
- Windows 10 or 11.
- Python 3.9 or newer on the PATH (it rings the worker, and it runs the tests).
- Nothing else. The build uses the C# compiler that ships with Windows (.NET Framework 4.8, `csc.exe`). It installs nothing: no SDK, no NuGet package, no registry change.

## Build and run
1. Run `build.cmd`. It writes `build\TelicDesktop.exe` and `build\TelicTests.exe`. The `build` folder is not committed.
2. Run `build\TelicDesktop.exe`. A tray icon appears. There is no installer, no login item, and no setting change.
3. Press the Point key (default `Alt+C`, C for comment). Blue edges appear on every monitor.

## Use it
- Click a part. It gets a dashed blue outline and a numbered pin.
- Drag a frame of 5 points or more to pick a group of parts. Shift+click adds a part. A group holds 30 parts at most.
- Write the note. Click Send, or press Ctrl+Enter. Esc leaves point mode.
- A chip at the bottom right shows the state with a glyph and a word: `◐ WAIT` (with the seconds left), `◐ SENT`, `◐ WORKING`, `✔ DONE`, or `✖` with the reason. Click the chip to edit, delete, or send the notes now.
- The notes wait `debounce_seconds` after the last note. Point mode, the comment box and the notes list stop the wait.
- When the wait ends, the notes move to the worker's folder and the app runs `python <kit>/mcp/server.py --wake <surface> --count <n>`. The message holds a count only, never note text.
- An answer shows as a card next to the part: a message from the agent (✳), a question (?), or a DONE row (✔).

Blue is you. Orange is the agent and the wait. The app never pairs red with green. Every state has a glyph and a word, so color is never the only signal.

## Settings
Right-click the tray icon and choose **Settings...** (or start `TelicDesktop.exe --settings`). There are 4 rows, with the details in the tooltip of each row:
- **Point key**: click the button, then press the new key (Ctrl or Alt with a letter or digit, or F1 to F12). Esc cancels. **Reset** goes back to `Alt+C`. The key goes to `kit.pointKey` in `%USERPROFILE%\.telic\settings.json`, so every Telic page takes it too.
- **Wait before sending**: 5 to 600 seconds.
- **Picture of the part**: on or off.
- **A little of its text**: on or off.

A change works at once, with no restart. The window also shows what Telic needs on this computer, live: `✔ Ready` (blue) or `✖` with the reason (orange). On Windows that is the Point key (is it registered, or taken by another app) and UI Automation (it needs no permission).

## Files
All files sit in `%USERPROFILE%\.config\telic\desktop`. Set `TELIC_DESKTOP_DIR` to use another folder.

| File | Writer | Use |
|---|---|---|
| `settings.json` | you, or the Settings window | `point_key`, `debounce_seconds`, `picture`, `text_excerpt`, `kit_dir` |
| `%USERPROFILE%\.telic\settings.json` | the Telic pages, and the Settings window (new Point key) | the shared Point key, `kit.pointKey`. It wins over `point_key`. The app reads it again every second and switches keys at once. If the new key is taken, the old key stays and the chip says why. Set `TELIC_SHARED_SETTINGS` to use another path (tests). |
| `routes.json` | you | which app goes to which surface (see `../routes.example.json`) |
| `app-state.json` | the app | cards you have closed |
| `surfaces\<id>\queue.json` | the app | notes in the wait |
| `surfaces\<id>\.kit\notes.json` | the app | sent notes |
| `surfaces\<id>\shots\` | the app | a picture of each part (optional) |

The app writes each JSON file whole: a temporary file in the same folder, then a rename. If a write fails, your words stay in the box and the app shows `✖` with the reason.

## Limits and privacy
- No network connection, no listener, no telemetry.
- No text from password fields. `picture: false` stops all pictures. `text_excerpt: false` stops all part text.
- UI Automation cannot read the window of an app that runs as administrator when Telic does not. The app shows one card with the app name, and the part is the whole window.
- The picture is a screen copy of the part. If the copy fails, the note goes with `◐ no picture`.

## Test
Run `python tests\run-tests.py` from this folder. It builds the app, runs the unit cases, writes a sample note with `TelicDesktop.exe --write-sample <folder>`, and checks that note with `protocol/conformance.py` and with the real MCP server (`collect_notes`). Exit code 0 means every step passed.

The unit cases port the Mac tests: selector and id, routes, the Point key, the wait, the 2-display box case, and the store.

Other switches of `TelicDesktop.exe`:
- `--write-sample <dir>`: write one note into `<dir>`, then exit.
- `--pick X,Y`: print the part at a screen pixel as JSON, then exit. It only reads.
- Test variables: `TELIC_DESKTOP_DIR`, `TELIC_NO_WAKE=1` (no worker ring, no dialog), `TELIC_KIT`.

## Known gaps
- Not seen and not clicked: the overlay, the comment box, the chip and the cards compile and start, but nobody has looked at them on a screen. No run shows yet that the hit test skips the app's own layered window (if it fails, every click says "nothing to pick here"). A frame drag does up to 100 hit tests on the UI thread and is untested.
- The administrator card is unverified. It needs a UAC prompt to test. The app treats "access denied" on the target process as "runs as administrator".
- The wake (`python <kit>/mcp/server.py --wake`) is not proven on Windows. The selftest rows for it fail here because the fake `claude` is a file with no extension, and `shutil.which` does not find it on Windows.
- `state.url` is empty. The app does not read the address of a browser window yet. Routes by `port` use the window title only.
- The overlay, the comment box and the cards compile and run, but a person must check them on screen. The tests do not click.
- The picture is taken at the moment of the click. An outline of a part picked earlier can show in it.
