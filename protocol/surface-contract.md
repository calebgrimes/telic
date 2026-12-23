# The surface contract

An adapter connects one kind of surface to the loop. It has two halves:
- The **sensor** runs on the surface. The person uses it.
- The **back half** runs where the worker runs. The worker uses it.

MUST is a hard rule. SHOULD is the normal rule: break it only for a reason you write down. MAY is a choice.

## The manifest
- The adapter MUST ship one `surface.json` that passes `surface.schema.json` and rules R1 and R2 of `conformance.py`.
- The manifest MUST name one worker, one project folder, one agent, the checks command, and the state file.
- The manifest MUST set `agent.confirmed` to `false` until the start and wake templates ran end to end with that agent.
- The manifest MUST NOT hold a token, a password, or a full personal path. Use `~` for the home folder.

## The sensor (on the surface)

### Hit testing
- The sensor MUST turn a point (a click, a tap, or a select box moved by keys) into one part descriptor.
- The sensor MUST give each part a plain name in human words. It MUST NOT show code to the person.
- The sensor MUST give each part an `id` that stays the same for the same part on the next visit.
- The sensor MUST store the box and the viewport it measured the box in. The box MUST lie inside that viewport (rule R4).
- The sensor MUST let the person pick a group of parts for one note. It SHOULD offer a frame drag where the surface has a pointer.
- The sensor MUST NOT treat its own controls (the point button, the chip, a card) as parts.

### Outlines
- The sensor MUST draw an outline from a part's box, or from the part it finds again with `selector`.
- If the selector no longer finds the part, the sensor SHOULD draw the outline from the stored box.
- Every state mark MUST have a shape and a word. Color is the third signal. Use blue for the person and orange for the agent or a wait. Never pair red with green.

### The wait
- The sensor MUST wait `debounce_seconds` (20) after the last note before the batch goes.
- Each new note MUST start the wait again.
- The wait MUST stop while point mode, the comment box, the notes list, or a note in edit is open. The full wait starts again when the person leaves that view.
- Send (the button and its keyboard shortcut) MUST end point mode. The wait then starts, and the note travels with no second click. The person turns point mode on again to add more notes.
- The sensor MAY make ONE quick small-model call for the batch when the wait ends (sizes and groups). It MUST NOT block a send: on any error it sends ungrouped with no sizes.
- The sensor MUST show the wait: a chip with the count and the seconds left.
- One send at a time. A failed send MUST keep the notes and MUST NOT try again by itself.

### Notes: id, size, resend
- A new note MUST have a UUID as its id (the pages use `crypto.randomUUID`). The page may also keep a short number for its own pins.
- An older note with another id (a number, or a ledger id) MUST still load, and MUST still be marked done by that id. Nothing renumbers it.
- A note MUST NOT be larger than 65,536 bytes when written as JSON. The text MUST NOT be longer than 4,000 characters. A page MUST refuse a larger note with a visible "✖" and the reason, and keep the person's words.
- A note with the same id and the same content as one that exists is that note: no duplicate, no error. The same id with other content MUST be refused as a conflict. The status, commit, assumed, and history fields are not content.
- A note MUST NOT have a top-level field that `note.schema.json` does not name. The server lists such a note in `rejected` and does not return it.

### The notes list
- The list MUST offer Edit and Delete for each note, a way to delete all of them (Delete all, or select all and Delete), and Send now.
- A deleted note MUST take its pins with it.
- A sent note SHOULD keep a "◐" mark on its part until it is DONE.

### Questions on the surface
- The sensor MUST show each open question on the surface, with its choices as buttons, or a text field when it has none.
- The sensor MUST outline the question's part. It SHOULD move the agent's arrow to the part.
- The sensor MUST write the answer and `answered_at` so that a reader never sees half a file (for example a temp file, then a rename).

### Confirm
- The sensor MUST land a "✔ DONE" stamp on each part of a note that the back half reports done.
- The sensor SHOULD show a What's new entry for each visible change, with a ring on the part.

### Thread
Each note has a thread: a back and forth between the worker and the person, kept in `<project>/.kit/threads/<note id>.json` as `{"note": id, "messages": [{"id", "from": "agent" or "person", "text", "at"}]}`.
- A thread file MUST be written whole (temp file, then rename). A message MUST have 1 to 1,000 characters. A thread MUST keep at most 200 messages; the oldest go first.
- The server writes the agent messages and the sensor writes the person messages. Each writer MUST read the file again right before it writes, and add only its own message, so the other writer's message is kept.
- The worker MUST reply only on a note id that is in `.kit/notes.json`.
- The sensor SHOULD show the latest message on the note's card, the whole thread on request, and a "NEW" mark (shape and word) for an agent message the person has not read. It MUST ring the wake with a count only, never the message text.
- The back half MUST give each person message to the worker once, through `answers`, as `{kind: "reply", note_id, text, at, id}`.

### The point button
- The point button MUST show the agent's mark from `agent.mark`.

## The back half (where the worker runs)
The back half gives the worker seven operations. The MCP server (`mcp/server.py`) offers them as tools: `collect_notes`, `ask`, `answers`, `reply`, `mark_done`, `whats_new`, and `read_state` with `write_state`.

| Operation | MUST do |
|---|---|
| `collect` | Return every note with status `waiting` whose wait has ended. Mark each one `sent`. Return the full notes, parts included. SHOULD add `history` to each note: the earlier notes on the same part, newest first, at most 5 (`note.schema.json`). |
| `ask` | Put one question on the surface (`ask.schema.json`). Refuse more than 25 words. With a wait, return the answer or a timeout. |
| `answers` | Return each answer that came in and that the worker has not read yet, once. It also returns each person message in a thread that the worker has not read yet, once, as `kind: "reply"`. |
| `reply` | Add an agent message to the thread of a note (see Thread). Refuse an unknown note id and a text over 1,000 characters. The worker calls it when it starts a note, when it finishes (say what changed), and when it is unsure. |
| `done` | Mark notes `done` (with the commit or the assumed answer) or `dropped`, by note id. The surface then stamps the parts. |
| `whats_new` | Add one entry for a visible change: a title and a short text. A website or app surface MUST keep the entries in `<project>/.kit/whats-new.json` (`{entries: [{id, title, text, at}]}`, the last 50, ids that only grow). The server is the only writer, and it writes the file whole (temp file, then rename). The page reads it (rule R7). |
| `state` | Read the state file, and write it again (30 lines or fewer). |

- Each operation MUST work by note id, never by a count.
- Every `collect` call SHOULD leave `.kit/pickup.json` (`{at, ok, error}`, written whole). It is the real time of the worker's last check, also when it found no note. The page shows it: `✔ Picked up N s ago` (blue), `◐ Delayed — last pickup N min ago` (orange, when a sent note waits over 3 minutes), or `✖ Pickup failed` (orange). A failed call is recorded with `ok: false`.
- The back half MUST keep note text away from the wake. A wake carries the surface name and a count only.
- The back half SHOULD keep the worker's library, `<project>/.kit/library/`, out of git too. The worker writes it (protocol Stage 8); the adapter only reads state.
- The back half SHOULD keep questions and answers out of git (for example `ask/` in `.gitignore`).

## The worker's brief
- The brief MUST be the same text for every agent. Only the start and wake commands differ.
- The brief MUST tell the worker to:
  1. Read the state file first.
  2. Add one ledger row for each note, with the note's id (the text after "Note" in the batch) in the `#` column: WORKING, then DONE with the commit, or DROPPED. The page marks a note done only when the row with its id says DONE. A row with no id marks no note.
  3. Edit in a git worktree on a branch.
  4. Run the `checks` command, and look at the result.
  5. Ask questions only on the surface, one at a time, 10 to 20 words. When a question times out, take the most likely reading and record it in `assumed`.
  6. Report `done` by note id, and add a What's new entry for each visible change.
  7. Write the state file again before it stops.
- The brief SHOULD also say: read `intent.md` first; out-of-scope or big changes ask on the surface before building (protocol README, Scope).
- The worker MUST read `intent.md` before a change when the project has one. It MUST NOT change the scope, or accept or close an intent, without the person's answer on the surface.
- The worker MUST NOT click a permission dialog for the person.

## Meta notes
- An adapter MAY offer meta notes (notes about the loop itself).
- If it does, it MUST keep them in their own list, with `channel: "meta"`. It MUST NOT send them to the surface's worker.
- Someone applies meta notes to the adapter only between sessions.

## Wake
- If the surface can start the agent itself, it MAY push.
- If it cannot (a TV, a kiosk), it SHOULD use the doorbell (`scripts/doorbell.py`): a token, an IP allow list, one action in 30 s.
- A failed wake MUST change nothing. The notes wait on the surface.
- An agent other than claude has no attach. Its config gives `agent.start` (an argv list with `{brief}`). The server starts it once, detached, and keeps a pid file in `.kit/`. A wake while it runs MUST NOT start a second copy. Without `agent.start`, the wake is an error that names `docs/help-wanted-agents.md`.
- `agent.confirmed` stays `false` for codex and gemini until a person ran the start and quick commands end to end on their machine (see [docs/help-wanted-agents.md](../docs/help-wanted-agents.md)).
