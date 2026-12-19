# Spec: Point at anything on the screen (a desktop overlay for Mac and Windows)
From: intent.md (accepted by the owner, 2026-12-19). Status: ready for the person's go.

## Requirements
- R1. Point key: a settings file sets the key; the rule is the same as the Point key of the web pages (Ctrl, Alt or Cmd with a letter or digit, or F1 to F12). A bad key gives a plain message and the default Alt+P.
- R2. Point mode puts a see-through panel over every display. A click picks one part. A drag of 5 points or more picks a frame (a group, at most 30 parts). Esc leaves. The app's own windows are never a part.
- R3. A part has a stable id, a plain name, a box in screen points on one display, an AX path as `selector`, and the app, bundle id, window, role and display in `state`.
- R4. The box lies inside the viewport. The viewport is the display size, and the box is local to that display.
- R5. A note keeps the protocol limits: UUID id, at most 65,536 bytes, text at most 4,000 characters, at most 30 parts.
- R6. Notes are written whole and atomically. A failed write keeps the person's words and says so.
- R7. The wait is 20 s (setting `debounce_seconds`). It stops while point mode, the comment box or the notes list is open. Send ends point mode. The chip shows the count and the seconds, with a glyph.
- R8. A note goes to the surface that the routes file names for its app. An app with no route goes to the default surface.
- R9. After a send the app rings the worker once per surface with the existing server wake (`mcp/server.py --wake`). The message holds the surface name and a count, never note text. A failed ring shows "✖ not rung" and keeps the notes.
- R10. The back half (`mcp/adapters/desktop.py`) reads the notes, replies, answers, asks and ledger from the per-surface store, and supports `collect_notes`, `reply`, `answers`, `ask`, `mark_done`, `whats_new`.
- R11. A reply, a question or a DONE shows as a card next to the part. The part is found again by its AX path; if that fails, the stored box is used. A question shows as buttons (choices) or a text field. DONE shows the stamp "✔ DONE". A new item also posts a macOS notice.
- R12. Without Accessibility the app shows one card that names the exact pane and opens it on a click. Without Screen Recording the note goes with "◐ no picture". The app asks for neither by itself.
- R13. Every state has a glyph and a word. Detail is in hover or accessibility text. No eyebrow text. Color is the third signal.
- R14. Mac and Windows share `protocol/desktop.md`: same files, same fields, same routes.

## Design
- Mac app: Swift package `templates/desktop/mac` (library `TelicCore` for the testable logic, executable `TelicDesktop` for AppKit and SwiftUI).
- Files: `~/.config/telic/desktop/` (`settings.json`, `routes.json`, `surfaces/<id>/`). `TELIC_DESKTOP_DIR` moves it for tests.
- Back half: `Desktop` adapter, a `Blender` child that keeps its store outside the project folder.
- Wake: `mcp/server.py --wake <surface> --count N` (one run, no listener).

## How each constraint in the intent is met
| Constraint | Met by |
|---|---|
| Local only | No network code. The wake runs the local server file. R9 |
| Public kit | `privacy-check.sh` and a diff grep before the commit |
| No permission by itself | R12. The app never calls a request API |
| Not installed | `scripts/make-app.sh` builds in `.build/` only |
| Same states and colors | R13 |

## Open questions from the intent
None.

## Areas of concern
1. An ad-hoc signed rebuild can lose a granted permission. Owner: the person grants again after a rebuild.
2. Some apps draw their own content and expose little to Accessibility (games, some web canvases). The part is then a big region. Owner: accepted; the picture and the box still reach the worker.
3. The Windows build must follow the same `protocol/desktop.md`. Owner: the PC session.
