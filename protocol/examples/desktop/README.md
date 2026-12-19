# Desktop sample files

Sample files for the desktop overlay (`templates/desktop/`). Check them with `python3 protocol/conformance.py protocol/examples/desktop`.

- `surface.json`: the manifest. `kind` is `other` and the wake `method` is `push`: the overlay runs `mcp/server.py --wake`.
- `notes.json`: three notes: one done, one sent, one waiting (a group of two parts). Each part has the app, its bundle id, the window, the AX role, the display, and the name of the picture in `state`.
- `asks.json`: one question with its part.

Part ids are `ax:<bundle id>:<12 hex>`: the hash of the bundle id and the chain of roles and indexes. The selector is `ax:<bundle id>|<path>`, with the titles. Read `protocol/desktop.md`.
