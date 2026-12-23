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

## Settings and routes
**Settings…** in the menu bar menu (⌘,) sets the Point key (click, then press the new key), the wait before sending, the picture, and the text piece. No file to edit. The Point key is the one in the Telic pages' Settings (`kit.pointKey` in `~/.telic/settings.json`, read every second). If no page set one, `point_key` here counts. `~/.config/telic/desktop/settings.json`: `point_key` (default `Alt+C`), `debounce_seconds` (20), `picture`, `text_excerpt`, `kit_dir`. `routes.json` sends an app to a surface: see `../routes.example.json`. Add a surface with adapter `desktop` to `~/.config/telic/surfaces.json`.

## Test options (no real files, no real worker)
- `TELIC_DESKTOP_DIR=<folder>`: use this folder instead of `~/.config/telic/desktop`. Such a copy runs beside the real one and shows no menu bar icon; without it, a second start quits.
- `TELIC_NO_WAKE=1`: never ring a worker.
- `--demo`: show point mode with a made-up part and the comment box (needs no permission).
- `--pick X,Y [--send "words"]`: click once at a screen point (top-left origin), print the part as JSON, and optionally send a note at once.

## Layout
`Sources/TelicCore` holds the logic that the tests reach (geometry, AX path, routes, key, wait, store). `Sources/TelicDesktop` holds the AppKit and SwiftUI parts.
