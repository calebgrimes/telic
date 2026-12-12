# Example: a TV home screen

A sample set in protocol form for a home screen app on a TV, changed with a remote. The surface is a separate project: an Android home screen with a Point and comment layer (`Feedback.java`, `Ask.java`, `News.java`, `Doorbell.java`) and a collector on the computer (`tools/tv_notes.py`). The names, ids, and text here are samples.

## What the surface stores today
- **Notes:** in the app's settings file, `fb_notes`: `{id, text, key, name, state, at}`. `id` is an integer. `key` and `name` join a group with " + " (`"tile:com.example.video + tile:com.example.music"`). `state` is only `wait` or `sent`. `at` is epoch milliseconds.
- **Parts:** the app finds parts at run time, each with a `key`, a `name`, and a box (`l, t, r, b` in screen pixels). The box is kept in memory only, not in the note.
- **Asks:** `fb_asks`: `{id, q, choices, key}`, then `answer`. `tv_notes.py ask` sends them over adb. Answers come back with `tv_notes.py answers` and go into `tv-notes/answers.jsonl` as `{id, answer}`.
- **Done:** `tv_notes.py done <ids>` sends the ids. The app stamps each part by key. The ledger is `changes.md` with `| Date | Note id | Part | Request | Status | Commit |` and the words OPEN, DONE, DROPPED.
- **What's new:** entries in `News.java` (`{version, name}`, then `{part key, title, text}`).
- **Threads:** `tv_notes.py reply <note id> <text>` adds an agent message to the note's thread on the TV (the notes list shows it under Thread). The person's replies come back as `✔ REPLY <note id> <msg id> | <text>` lines from `tv_notes.py answers` and `collect`, each once.
- **Wake:** the app rings the doorbell (`POST /ring`, `{"surface", "count"}`), and the worker collects.
- **Memory:** `.kit/worker-state.md`, read first and rewritten last.

## How it maps
| Protocol field | Today |
|---|---|
| note.id | `id`, as a string |
| note.created | `at`, from epoch ms to ISO 8601 |
| note.parts[] | `key` and `name`, split on " + " |
| part.id, part.selector | the part `key` (the app resolves the key again) |
| part.box | NOT in the note today. From the in-memory part: `x=l, y=t, w=r-l, h=b-t`, unit `surface-px`, viewport 1920 x 1080 |
| note.status | `wait` = `waiting`; `sent` = `sent`; `working` / `done` / `dropped` from the `changes.md` row |
| ask.text | `q` |
| ask.part | from `key` |
| ask.answered_at | NOT stored today. The collector can stamp the time it took the answer. |
| thread message (agent) | `reply` runs `tv_notes.py reply`; 1 to 1,000 characters |
| thread message (person) | a `✔ REPLY` line, returned as `{kind: "reply", note_id, text, at, id}`; `at` is the time the collector read the line |
| ask.timeout | the worker's `--wait 300` |

## Where it differs from the protocol
- The wait stops only while point mode is open, not while the notes list is open.
- No size hint (left out on purpose for the TV). `agent.quick` has an empty `model`, so the TV skips the quick step.
- No meta channel (no tool notes).
