# Telic desktop for the Mac

A menu bar app. Point at any part of any app, write a note, get the answer back as a card. The design is in `protocol/desktop.md`.

## Build and run
```
swift build                 # a bare binary: .build/debug/TelicDesktop
swift test                  # the core tests
scripts/make-signing-key.sh # once per Mac: a local signing key, so a rebuild keeps the Accessibility and Screen Recording switches
scripts/make-app.sh         # .build/Telic Desktop.app (no Dock icon). Open it with: open ".build/Telic Desktop.app"
scripts/make-app.sh --zip   # the release file for both Mac types: .build/Telic-Desktop-mac.zip (needs the signing key)
```
The build installs nothing. It adds no login item and changes no setting. Quit from the menu bar item.

## Permissions (you grant them)
- Accessibility (required): System Settings > Privacy & Security > Accessibility.
- Screen Recording (optional, for the picture): System Settings > Privacy & Security > Screen & System Audio Recording.

The app does not ask. If Accessibility is off, it shows one card with the pane name and a button that opens the pane. A new build of the bundle has a new signature, so macOS may ask again.

## Requests
One panel holds every request: **Requests** in the menu bar menu, or a click on the chip. It opens in the top right corner of the screen; drag it where you want it.
- **Tabs with counts:** All, For you (Claude asks you, has a new reply, or has a result that you did not see yet), Waiting, Working, Finished, Cleared. The number in the menu bar is the count of For you.
- **A click on a row** opens its conversation in the same panel: your words, the replies, the questions, what happened, and a reply field. A reply on a finished or cleared request opens it again.
- **Check boxes** pick requests. **Send** sends only those; the rest keep waiting. **Clear** moves finished ones to Cleared, with their conversations. **Bring back** puts them in the list again.
- **Delete** can be undone for 10 seconds. After that, the worker that has the request gets a message to stop.
- **A Done request goes to Cleared by itself** two minutes after its end, after you saw its row or read its reply. It never moves while the panel is open. All other states stay, and so does one that you brought back.
- **The wait stops** while the panel or the comment box is open.
- **Keys:** ↑ ↓ move, Space picks, Return opens, ← → change the tab, ⌘A all, ⌘↩ send, ⌘K clear, ⌘B bring back, ⌫ delete, ⌘Z undo, Esc goes back or closes. In a conversation: Return sends the reply, ⌘↩ sends a waiting request, ⌘E edits it, ⌘⌫ deletes (when the reply field is empty).

## Settings and routes
**Settings…** in the menu bar menu (⌘,) sets the Point key (click, then press the new key), Send after, Pop up replies, the picture, and the text piece. No file to edit. The Point key is the one in the Telic pages' Settings (`kit.pointKey` in `~/.telic/settings.json`, read every second). If no page set one, `point_key` here counts. Send after (`kit.sendAfter`) and Pop up replies (`kit.popReplies`) are in the same shared file, and a change counts at once. Normal is this app's own wait, `debounce_seconds`. The pages' Outlines choice has no row here: this app draws no outlines of open requests. `~/.config/telic/desktop/settings.json`: `point_key` (default `Alt+C`), `debounce_seconds` (20), `picture`, `text_excerpt`, `kit_dir`, `agent`, `agent_folder`. The top row of Settings shows who does the work: Claude, or another AI that you linked ([docs/link-an-agent.md](../../../docs/link-an-agent.md)). The page of that AI says what leaves the Mac, and you pick the one project that it gets a copy of. `routes.json` sends an app to a surface: see `../routes.example.json`. Add a surface with adapter `desktop` to `~/.config/telic/surfaces.json`.

## Test options (no real files, no real worker)
- `TELIC_DESKTOP_DIR=<folder>`: use this folder instead of `~/.config/telic/desktop`. Such a copy runs beside the real one and shows no menu bar icon; without it, a second start quits.
- `TELIC_SHARED_SETTINGS=<file>`: use this file instead of `~/.telic/settings.json`. Without it, a test copy reads and changes your real shared Settings.
- `TELIC_NO_WAKE=1`: never ring a worker.
- `--requests-check [--break]`: press the keys of the Requests panel on a made-up store, off the screen. Exit 0 is PASS. The app takes the keyboard for about 5 seconds.
- `--panels-png <folder>`: draw every panel in light and dark, with made-up data. The Requests pictures come from the real panel on a made-up store.
- `--demo`: show point mode with a made-up part and the comment box (needs no permission).
- `--pick X,Y [--send "words"]`: click once at a screen point (top-left origin), print the part as JSON, and optionally send a note at once.

## Layout
`Sources/TelicCore` holds the logic that the tests reach (geometry, AX path, routes, key, wait, store, and every rule of the Requests panel in `Requests.swift`). `Sources/TelicDesktop` holds the AppKit and SwiftUI parts.
