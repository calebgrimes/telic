# Plan: Point at anything on the screen (a desktop overlay for Mac and Windows) (from intent.md and spec.md)
Status: accepted by the owner on 2026-12-19 (his words are in intent.md). Built in this change.

## Files that change
- `protocol/desktop.md` (new): the shared design.
- `protocol/examples/desktop/` (new): sample files that pass conformance.
- `templates/desktop/mac/` (new): the Swift package, `scripts/make-app.sh`, README, `routes.example.json`.
- `mcp/adapters/desktop.py` (new); `mcp/adapters/__init__.py`, `website.py` (changed: shared `kit` property).
- `mcp/server.py` (changed: `--wake`), `mcp/selftest.py` (changed: desktop rows), `mcp/surfaces.example.json`, `mcp/README.md`.
- `README.md`, `CHANGELOG.md`, `.claude-plugin/plugin.json`, `.claude-plugin/marketplace.json`, `.gitignore`.

## Order of work
1. Shared design and sample files (R14, R3, R4, R5).
2. Back half and its self-test rows (R10).
3. Swift core: geometry, AX path, routes, key, wait, store, with tests (R1, R3, R4, R5, R6, R7, R8).
4. App: overlay, comment box, chip, list, cards, permission card (R2, R7, R9, R11, R12, R13).
5. Docs, version 0.29.0.

## Risks
- The AX tree differs between apps. The AX path uses roles and index, not titles, for the id, so a changed title keeps the id.
- Two displays with different scales. The box is stored in points, local to the display; tests cover the flip.
- A wake that fails. The notes stay in the store; the chip says "not rung".

## Proof
- `swift test` (26+ tests). A broken flip formula makes it fail.
- `python3 mcp/selftest.py` (desktop rows) and `--break`.
- `python3 protocol/conformance.py protocol/examples/desktop`, and its `--selftest`.
- A run of the built app with `--pick X,Y --send` in a scratch folder: the notes file is valid.
- A screenshot of point mode with the comment box.
