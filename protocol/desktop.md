# The desktop surface (Mac and Windows)

One design, two builds. The person points at any part of any app on the screen, writes a note, and the note reaches a Claude session. The answer comes back as a card next to the part. This file is the shared design. The Mac build is `templates/desktop/mac`. The Windows build follows this file and uses the Windows tools named in each "Windows" line.

MUST, SHOULD and MAY mean what they mean in `surface-contract.md`. A line marked **Mac only** or **Windows only** is not shared. Every other line is shared and the two builds MUST match it.

Home folder: `~` on the Mac, `%USERPROFILE%` on Windows. Config folder `<cfg>`: `~/.config/telic/desktop` on the Mac, `%USERPROFILE%\.config\telic\desktop` on Windows. The test variable `TELIC_DESKTOP_DIR` replaces `<cfg>` on both. The Python server reads `~/.config/telic/surfaces.json` (the same file for every surface) on both.

## 1. Local only
- The app MUST NOT open a network connection or a listener. It MUST NOT send telemetry.
- The app MUST NOT call a permission request. It shows one card that names the exact pane and opens it on a click. The person grants.
- The app MUST NOT install itself, add a login item, or change a system setting.

## 2. The Point key
- The shared key comes first: `kit.pointKey` in `~/.telic/settings.json` (the file the Telic pages share; the value is JSON text, for example `"\"Ctrl+Alt+K\""`). An empty value means none. Read it again at least once a second.
- Then the settings file `<cfg>/settings.json`, key `point_key`. Default `Alt+C` (Option+C on the Mac).
- Valid: Ctrl, Alt (Option) or Meta (Cmd, the Windows key on Windows) with a letter or digit, or F1 to F12. Shift MAY be added to a valid combination. Anything else is refused with a plain message and the default is used. This is the rule of `point_key()` in `scripts/embed_feedback.py`.
- A Telic page (an app page, Site Review, the feedback block) has the same key, but the global key takes it first. So the app looks for the page's own Point button in the front window (`pointBtn` or `aflPoint`; `aflFab` opens a closed block). If the page covers at least half of the window, the key presses that button and does not start point mode. While the person types in a field of that page, the key does nothing. The menu command always points on the whole screen. **Mac now; Windows does not do this yet.**
- **Mac only:** Carbon `RegisterEventHotKey` (needs no permission).
- **Windows only:** `RegisterHotKey` on a message-only window.
- Other keys of `settings.json`: `debounce_seconds` (default 20, from 1 to 600), `picture` (false = never take a picture), `text_excerpt` (false = never copy part text), `kit_dir` (the kit folder, to find `mcp/server.py`).

## 3. Point mode
- The key turns point mode on and off. Esc leaves.
- The app puts a see-through, click-capturing panel over every display. It draws a blue edge and a hint with glyphs (a click, a frame, Shift to add, Esc to leave).
- A click picks one part. A drag of 5 points or more picks a frame, which is a group. Shift+click adds a part to the group. A group holds at most 30 parts.
- The app MUST NOT treat its own windows as parts. A hit that lands on one of its own windows is skipped.
- A picked part shows a dashed blue outline and a numbered pin. A comment box opens next to it.
- **Mac only:** a borderless `NSPanel` at a window level above the other apps, one per `NSScreen`, on all Spaces.
- **Windows only:** a topmost, layered, tool-window popup (`WS_EX_TOPMOST | WS_EX_LAYERED | WS_EX_TOOLWINDOW`) per monitor, with the window text kept out of the Alt+Tab list.

## 4. Hit test: the part descriptor
The app asks the system for the element under the point, skipping its own windows and screen-sized see-through system windows.
- **Mac only:** Accessibility (`AXUIElementCopyElementAtPosition` on the app that owns the front window at that point).
- **Windows only:** UI Automation (`IUIAutomation::ElementFromPoint`, then `TreeWalker` for the path).

Each part follows `part.schema.json`. Fields that the schema has no place for go in `state`.

| Field | Content |
|---|---|
| `id` | `ax:<bundle or exe>:<12 hex of SHA-1>`. The hash is over the app id and the chain of `Role[index]` steps from the window down. Titles are NOT in the hash, so a new title keeps the id. At most 200 characters. |
| `name` | A plain name, for example "Save button" or "Search field". At most 80 characters. No code. |
| `kind` | `control`, `text`, `image`, `list`, `region`, `window` or `other`. |
| `surface` | The surface id from the routes file (section 6). Every part of a note has the same one. |
| `location` | "App: window title", at most 120 characters. |
| `box` | `{x, y, w, h, unit: "surface-px", viewport: {w, h}}`. Screen points (not pixels). Local to the display that holds most of the part: the origin is that display's top-left. The viewport is that display's size. The box MUST lie inside the viewport. |
| `selector` | `ax:<bundle>\|AXWindow[0]"Title"/AXGroup[2]/AXButton[1]"Save"`. Role, index, and the title where there is one. On Windows use the same shape with the UIA `ControlType` in place of the role (`Window[0]"Title"/Group[2]/Button[1]"Save"`) and the prefix `uia:`. |
| `text` | A short excerpt (at most 200 characters) of the title, description or value. A secure field gives none. |
| `state.app`, `state.bundle_id` | App name, and bundle id (Mac) or exe name (Windows). |
| `state.window` | Window title, at most 120 characters. |
| `state.role`, `state.subrole` | The system's role words. |
| `state.description` | The accessibility description, if any. |
| `state.display` | `{index, origin: {x, y}, scale}`. The origin is the display's top-left in global screen points. |
| `state.picture` | `shots/<note id>-<n>.png`, set only when a picture was taken. |
| `state.url` | The page address, when the part is in a browser that gives one. |

Coordinates:
- **Mac only:** AppKit is bottom-left origin, y up. Accessibility and Core Graphics are top-left, y down. The app flips with `y' = H - (y + h)`, where H is the height of the primary display. The tests cover the flip for 2 displays.
- **Windows only:** UI Automation uses physical pixels on the virtual desktop. The app divides by the monitor's scale so a box is in points (1 point = 1/96 inch at 100%), local to its monitor.

Finding a part again (for a card): read the `selector`, walk the window tree from the app's windows, pick each step by index and title, then by title, then by index. If it fails, draw from the stored box on the stored display.

## 5. The note, the wait, the files
Notes follow `note.schema.json` and the limits of rule R8: a UUID `id`, at most 65,536 bytes, text at most 4,000 characters, at most 30 parts.

Files, all under `<cfg>`:

| File | Writer | Content |
|---|---|---|
| `settings.json` | the person | section 2 |
| `routes.json` | the person | section 6 |
| `app-state.json` | the app | `{"seen": [...]}`: cards the person has answered or closed |
| `surfaces/<id>/queue.json` | the app | `{surface, updated, notes}`: notes in the wait, not yet sent. The worker MUST NOT read it. |
| `surfaces/<id>/.kit/notes.json` | the app | `{surface, updated, notes}`: sent notes. This is what `collect_notes` reads. |
| `surfaces/<id>/.kit/collected.json`, `pickup.json` | the server | which notes the worker took |
| `surfaces/<id>/.kit/threads/<note id>.json` | the server (agent) and the app (person) | the messages on a note: `{from: "agent"\|"person", text, at, id}`. At most 200 kept. Text at most 1,000 characters. |
| `surfaces/<id>/changes.md` | the worker | the ledger: rows `\| <note id> \| <request> \| <status> \| <where> \|` |
| `surfaces/<id>/ask/<id>.json` | the server (question) and the app (answer) | the `ask.py` form: `question`, `choices`, `point`, `answer`, `answeredAt` |
| `surfaces/<id>/shots/<note id>-<n>.png` | the app | the picture of a part, at most 1,600 pixels wide |

Rules:
- The app MUST write each JSON file whole and atomically: write a temporary file in the same folder, then rename. A failed write keeps the person's words and shows "✖" with the reason.
- The wait: `debounce_seconds` after the last note. A new note starts it again. It stops while point mode, the comment box, the notes list or a note in edit is open. Send (the button, or Cmd+Return / Ctrl+Enter) ends point mode, and the wait starts. A chip shows the glyph, the count and the seconds left.
- When the wait ends, the app moves the notes of each surface from `queue.json` to `.kit/notes.json` and rings the worker (section 7). A failed send keeps the notes and does not try again by itself.
- Notes in the wait can be edited (the words only), deleted one at a time, deleted all, or sent now.
- A picture is optional. If the system gives no permission or the capture fails, the note goes with "◐ no picture" and no `state.picture`. **Mac only:** ScreenCaptureKit, cropped to the part, the app's own windows excluded. **Windows only:** `Windows.Graphics.Capture` or `BitBlt` of the monitor, cropped.

## 6. The routes file
`<cfg>/routes.json` maps an app to a surface. A surface is an entry of `~/.config/telic/surfaces.json` (adapter `desktop`; each surface has its own worker and project folder).

```json
{
  "routes": [
    { "surface": "my-app",  "bundle_id": "com.example.myapp" },
    { "surface": "my-site", "app": "Safari", "title": "^My site" },
    { "surface": "my-site", "port": 3000 }
  ],
  "default": "desktop"
}
```

- Each route has `surface` and at least one of `bundle_id` (exact; the exe name on Windows), `app` (exact name), `title` (a regular expression on the window title), `port` (a `localhost:<port>` or `127.0.0.1:<port>` address in the part's `url`).
- All the fields that a route names MUST match. The first route that matches wins.
- If no route matches, or the file is missing or damaged, the part goes to `default`. If `default` is missing, it is `desktop`.
- All parts of one note go to the surface of the first part.

## 7. The wake
After a send, the app rings each surface that got notes, once:

`python3 <kit>/mcp/server.py --wake <surface id> --count <n>`

- This is the server's own `wake` path: the same worker, the same start and attach commands as the MCP tool. The app starts no daemon and opens no listener.
- The message holds the surface name and a count. It MUST NOT hold note text.
- The app finds `<kit>` from `kit_dir` in `settings.json`, then the `TELIC_KIT` variable, then by walking up from its own file to a folder that holds `mcp/server.py`.
- If the command is missing or fails, the chip shows "✖ not rung" and the reason. The notes stay in `.kit/notes.json`; the worker finds them at the next `collect_notes`.
- `TELIC_NO_WAKE=1` turns the ring off (tests).

## 8. The answer: cards
The app reads the threads, the ask files and the ledger of each surface about once a second.
- A new agent message shows as a card pinned at the part of its note: a Claude glyph (✳), the text, a field "Reply" and a close button. A reply adds a `person` message to the thread file, and the app rings the worker.
- A question (an open ask file) shows as a card with a `?` glyph: buttons for each choice, or a text field. The answer is written into the ask file (`answer`, `answeredAt`).
- A ledger row `done` shows "✔ DONE" with the one-line summary, and a "Got it" button. "Got it" stores the card in `app-state.json`.
- A new card also posts a system notice, once. The first read after the app starts posts none.
- A card sits next to the part, found again as in section 4. It stays inside the display. Cards for one note do not cover each other.

## 9. Looks
- Every state has a glyph and a word: `◐ WAIT`, `◐ SENT`, `◐ WORKING`, `✔ DONE`, `✖` with the reason. Color is the third signal.
- Blue is the person (point mode, outlines, the Send button, DONE). Orange is the agent and the wait (the chip, a question card). Never red with green.
- Detail goes in hover text and accessibility text. No eyebrow text above a heading.

## 10. First run and permissions
- **Mac only:** Accessibility is needed. The app asks the system if it is trusted (`AXIsProcessTrusted`, the form that does not prompt). If not, it shows one card: "System Settings > Privacy & Security > Accessibility", a button that opens that pane, and the words "Switch Telic on, then press the Point key again". Screen Recording is optional (a picture). The pane is "Privacy & Security > Screen & System Audio Recording". The app never calls `CGRequestScreenCaptureAccess`.
- **Windows only:** UI Automation needs no permission for normal apps. It cannot read a window of an app that runs as administrator when Telic does not. The app then shows one card that says so, with the name of the app, and the part is a plain window region. Screen capture needs no permission.
- A rebuilt, ad-hoc signed Mac app has a new signature, and macOS may ask for the permissions again.

## 11. Checks the Windows build MUST pass
- `python3 protocol/conformance.py protocol/examples/desktop` (the same sample files).
- A box in the 2-display case lies inside its viewport.
- The same `routes.json` gives the same surface for the same input (the Mac test file `PathRouteKeyTests.swift` has the cases).
- A note written by the Windows app loads in `python3 mcp/selftest.py`'s desktop rows (the adapter reads the same files).
