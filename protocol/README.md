# The feedback loop protocol (version 0.2)

This protocol describes one loop. A person points at a part of a surface, writes a note, and an AI worker changes the surface. The worker asks questions on the surface, and the surface shows what changed. A surface is anything a person looks at: a website, a desktop app, a TV screen, a kiosk.

Three surfaces already run this loop: Site Review (a website), the artifact desktop app, and a TV home screen. They grew one at a time, so each one does a stage a little differently. This file names the stages, the data each stage needs, and the one form the protocol picks.

Files in this folder:
- `README.md`: this file. The stages, the channels, and where the surfaces differ.
- `surface-contract.md`: what an adapter MUST, SHOULD, and MAY do.
- `part.schema.json`, `note.schema.json`, `ask.schema.json`, `surface.schema.json`: the data (JSON Schema 2020-12).
- `conformance.py`: checks an adapter's sample files against the schemas and rules R1 to R7. See also [docs/help-wanted-agents.md](../docs/help-wanted-agents.md): a note for the first person who runs the loop with Codex or Gemini.
- `.kit/` (in the project folder, not here): `notes.json`, `collected.json`, `whats-new.json`, `worker-state.md`, and `library/` (the Grow stage).
- `desktop.md`: the shared design of the desktop overlay (Mac and Windows).
- `examples/`: one sample set for each of the surfaces, with a README that maps what the surface stores today.

The key words MUST, SHOULD, and MAY have their usual meaning (RFC 2119).

## The loop at a glance
```
 person ──▶ 1 Sense ──▶ 2 Note ──▶ 3 Wait ──(wake)──▶ 4 Act ──▶ 6 Confirm ──▶ person
                                                       │  ▲
                                                       ▼  │
                                                     5 Ask back
                                   7 Remember: the worker reads state first, writes it last
                                   8 Grow: repeats on one part give a control or a research question; the library grows in .kit/library/
```
Two channels sit beside the loop: **Wake** (how the surface reaches a sleeping worker) and **Meta** (notes about the loop itself).

## Agents
The loop does not depend on one AI. The worker can be Claude Code, OpenAI Codex CLI, Gemini CLI, or another agent that runs from a command line and edits files.
- The adapter's manifest (`surface.json`) names the agent in `agent`: its id, its command, the start and wake command templates, and its mark.
- The point button shows that agent's mark (`claude-spark`, `codex`, `gemini`, or `generic`), so the person sees who will do the work.
- The brief text is the same for every agent. Only the start and wake commands change.
- `agent.confirmed` is `false` until someone runs the templates end to end with that agent.
- `agent.quick` (optional) names the quick step of the Wait stage: `cli`, an `args` template with `{prompt}` and `{model}`, a `model`, and its own `confirmed`. An empty `model` means the surface has no small model for that agent, so it skips the quick step.

What is known today:
| Agent | Start | Wake a running worker | Status |
|---|---|---|---|
| Claude Code | `claude --bg -n {worker} {brief}` in the project folder | `claude attach {session}`, then a bracketed paste of the line and Enter | Used by all three surfaces |
| Gemini CLI | TO CONFIRM. Its help shows `-p` (headless prompt), `--session-id`, `--resume`, `-w` (worktree). It shows no named background session. | TO CONFIRM (`--resume` with `-p` is a candidate) | Not tried |
| Codex CLI | TO CONFIRM | TO CONFIRM | Not installed on the test computer |

Quick step by agent (0.8): Claude Code `claude -p --model haiku --tools "" ...` (used by Site Review and the app). Gemini CLI `gemini -p {prompt} -m {model} -o json`, with no default model: the CLI's own source (0.66.0) has a `flash-lite` alias and a `gemini-2.5-flash-lite` name, but nobody ran them end to end, so the surface skips the quick step until the page maker sets a model. Codex CLI: TO CONFIRM, skipped.

## Stage 1: Sense
**Purpose.** The person shows the part they mean, on the surface, with no code words.

**Required data.** A part descriptor for each part (`part.schema.json`): `id`, `name` (plain words), `kind`, `surface`, `location`, `box` with its viewport, and `selector` (opaque; only the adapter reads it).

**Rules.** The adapter MUST let the person point at one part and at a group. It SHOULD offer drag select (a frame over parts). It MUST draw an outline from the part's box. Its own controls are never parts.

| | Website | App | TV |
|---|---|---|---|
| Point | Point button, then a click in the page copy | Point button, then a click | Spark button, then the arrows step a select box among the parts |
| Group | Shift-click, or drag a frame | Shift-click, or drag a frame | The Menu key adds a part |
| Part identity | short CSS selector + plain name | short CSS selector + plain name | a part key (`tile:<app>`, `dock`) + name |
| Box | measured, not stored | measured, not stored | kept in memory, not stored |

**The protocol picks:** a `parts[]` array (not a " + " joined string), and the box stored with each part. The box lets the worker see where the part was, and lets the surface draw the outline again when the selector no longer resolves.

## Stage 2: Note
**Purpose.** Keep the person's words with the parts and the moment.

**Required data.** `note.schema.json`: `id`, `text`, `parts[]`, `created` (ISO 8601), `status`. Optional: `size` (small or large), `channel` (work or meta), `commit`, `assumed`.

| | Website | App | TV |
|---|---|---|---|
| Store | `localStorage` | `localStorage` | the app's settings file |
| Id | a note number | none (list order) | an integer |
| State | in `queue`, then in `sent` | in `queue`, then in `sent` | `wait`, `sent` |
| Size hint | small or large (one quick call for each batch) | small or large | none |

**The protocol picks:** a string id unique in the surface, and one status word list for the whole life of a note: `waiting`, `sent`, `working`, `done`, `dropped`. The ledger's NEEDS YOU is a `working` note with an open question.

## Stage 3: Wait
**Purpose.** Merge a burst of notes into one batch, so one worker gets one job.

**Required data.** `debounce_seconds` in the manifest (the protocol value is 20), and `pause_while` (the open views that stop the wait).

**Rules.** The wait MUST start again at each new note. The wait MUST stop while the person is in a sensor view (point mode, the comment box, the notes list, a note in edit), and the full wait starts again when the person leaves it. Send ends point mode. When the wait ends, every waiting note goes as one batch, large notes first.

**The quick step (optional).** When the wait ends, the surface MAY make ONE small-model call for the whole batch (not one for each note). The input is each waiting note: its number, its text, and the plain names of its parts. The output is JSON only: `{"notes":[{"n":1,"size":"small"}],"groups":[[1,3],[2]]}`. The surface validates it strictly: every note exactly once in `notes`, a size of `small` or `large`, and every note exactly once in `groups`. On any error, a wrong answer, a missing model, or more than 8 s, the batch goes ungrouped with no sizes. The quick step MUST NOT block a send. The brief then lists the notes by group ("Group A: notes 1 and 3 belong together; make one change."), large groups first, and a (large) group gets one question first. The surface MUST show the wait (a chip with a count and the seconds). The notes list MUST offer edit, delete, delete all, and send now. A failed send keeps the notes and MUST NOT try again by itself.

| | Website | App | TV |
|---|---|---|---|
| Wait | 15 s | 15 s | 20 s |
| Pause | point mode, list, comment box, an edit | point mode, list, comment box, Change dialog | point mode only |

**The protocol picks:** 15 s (a surface may set its own), and a pause for every sensor view (the website and the app pause for all of them since 0.8). The TV pauses only for point mode today.

Do not mix this wait with the doorbell's 30 s window. The 15 s wait merges notes on the surface. The 30 s window merges rings at the doorbell.

## Stage 4: Act
**Purpose.** One worker makes the change, proves it, and records it.

**Required data.** `worker` (one name for each surface), `project` (the folder), `checks` (the command that proves a change), and the ledger (`done.ledger`).

**Rules.**
1. There is ONE named worker for each surface. The adapter MUST NOT start a second one while one runs.
2. The worker gets the batch. The protocol default is **pull**: the wake carries only a count, and the worker calls `collect` to read the notes from the surface. A surface MAY **push** the batch text in the brief, when it runs on the same computer as the worker.
3. The worker adds one ledger row for each note, with the note's id in the `#` column, WORKING first, then DONE with the commit (or DROPPED). A surface marks a note done only by its id, never by a count.
4. The worker edits in a git worktree on a branch, never in the main folder.
5. The worker runs the surface's own checks and looks at the result (screenshots on a screen surface). Then it merges.
6. The brief is the same text for every agent.

| | Website | App | TV |
|---|---|---|---|
| Delivery | push (the brief holds the notes) | push | pull (`tv_notes.py collect`) |
| Ledger | `changes.md`, `## Rows` | `changes.md`, `## Rows` | `changes.md`, its own columns |
| Checks | the site's checks + screenshots | `verify.py --selftest`, `qa/clicks.mjs`, screenshots | `test.sh`, `--selftest`, a TV picture |
| Make live | merge, then the site's deploy | merge, then one publish | merge, then `tv_notes.py install` |

**The protocol picks:** pull. It works for a surface on another device, and it is the form the worker's tool set (collect, ask, answers, done) will use.

## Stage 5: Ask back
**Purpose.** The worker asks the person on the surface, not in a terminal, so later notes still reach it.

**Required data.** `ask.schema.json`: `id`, `text` (25 words or fewer), `created`, `timeout` (seconds). Optional: `choices` (2 to 4), `part` (the surface outlines it), `note` (the note id), `answer`, `answered_at`.

**Rules.** The surface MUST show the question on the surface, with the choices as buttons and the part outlined. It SHOULD move the agent's arrow to the part. When the timeout ends with no answer, the worker MUST take the most likely reading, write it in `note.assumed`, and go on. One question at a time.

| | Website | App | TV |
|---|---|---|---|
| Channel | one JSON file for each question in `ask/` | the same | the app's settings file, over adb |
| Timeout | 540 s | 540 s | 300 s |
| On timeout | the row says "DONE (assumed: ...)" | the row goes to NEEDS YOU, the answer is read later | the answer is read later |
| Answer time | `answeredAt` | `answeredAt` | none |

**The protocol picks:** a timeout in each ask, and an assumed answer recorded on the note. A late answer still counts: the worker reads it with `answers` and corrects the change if needed.

## Stage 6: Confirm
**Purpose.** The person sees what changed, on the part they pointed at.

**Required data.** The note id and its status `done`. The `parts[]` of that note.

**Rules.** The surface MUST land a "✔ DONE" stamp on each changed part (or in the middle, when the part is gone). It SHOULD show a What's new entry for each visible change: a tour with a ring on the part and a short text. The stamp MUST use a shape and a word, not only a color.

| | Website | App | TV |
|---|---|---|---|
| Stamp | yes | yes | yes |
| Matched by | a count of DONE rows | a count of DONE rows | the note id |
| What's new | none | `WHATS_NEW` tour | `News.java` tour |

**The protocol picks:** match by note id. A count is a known shortcut in the two web surfaces.

## Stage 7: Remember
**Purpose.** The next worker knows what the last one did.

**Required data.** `state_file` in the manifest (default `<project>/.kit/worker-state.md`).

**Rules.** The worker MUST read the state file first and rewrite it last, in 30 lines or fewer: what it did, what is open, the person's decisions, and the last note ids. Git ignores the file.

| | Website | App | TV |
|---|---|---|---|
| State | none: one long session | none: one long session | `.kit/worker-state.md` |

**The protocol picks:** a state file for every surface. A long session ends some day, and the file costs little.

## Stage 8: Grow
**Purpose.** The worker gets better at the person's field over time. It keeps what it learns in files next to the project, so each later worker starts further ahead.

**Two cues.** Before the worker edits a part, it reads that part's `history` (the earlier notes on the same part, newest first). If there is no `history`, it reads `.kit/notes.json` and `changes.md`.
1. **Back and forth.** The person changes one part or one property again and again: bigger, then smaller, then bigger; or a flip between two choices. The worker MUST NOT guess a third time. It adds a control for that property in the surface (a slider, a number with steppers, a toggle, or a picker), so the person sets it.
2. **More of the same.** The person asks for "more X" on the same part two or more times ("still not enough", "make it more Y"). The worker assumes it lacks the skills, the words, or the resources for X. It asks ONE question on the surface (Stage 5), never only in a terminal. Example: "It seems you want more of X. I do not seem able to get there. Should I research X: the terms, tools, and resources people in that field use?" Choices: "Yes, research it", "No, keep trying", "Something else".

**On yes.** The worker researches on the web and in local files. It saves what it learns in the project, in plain files:
- `.kit/library/<topic>.md`: the terms with plain meanings, the tools, frameworks, and methods of that field, sources with links, and what to try next.
- `.kit/library/INDEX.md`: one line for each topic file, with the file name and a short phrase.
- When a procedure can be used again, a project skill: `.claude/skills/<name>/SKILL.md`.
It records the library entry in the state file (Stage 7), then goes back to the change and uses what it learned. A later worker reads `.kit/library/INDEX.md` before it starts.

**Rules.** A download, an install, a paid API, or a new tool needs the person's yes first, asked on the surface. If the person says "No, keep trying", the worker does not ask again about the same part and topic. The library holds notes and procedures, not private data. Write the library in the main project folder, never in a git worktree copy: Git ignores `.kit/`, so a worktree copy is lost when the worktree goes. The same holds for `.claude/skills/`: write the skill in the main folder, and commit it there. The library stays on this computer unless the person moves it.

**The protocol picks:** plain files in `.kit/library/`, no new tool. The `history` field on a collected note (`note.schema.json`) shows the repeats without a search.

## Scope: intent.md
**Purpose.** The project stays scoped while the person builds. One file, `intent.md`, says what the project is, why, and inside which limits. It does not say how.

**Where it sits.** The loop is one turn of a larger chain: intent, spec, plan, build, test, review, release, monitor, then a new intent. The loop's stages touch `intent.md` in four places:
- Stage 4 Act: the worker MUST read `intent.md` before a change (when the file exists). In scope and small: build. Out of scope, or it changes the scope or a constraint: ask ONE question on the surface (Stage 5) with the choices "Add it to the scope", "Do it once, keep scope", and "Skip it". Big change (more than one build step, or a new feature area): write a change intent, a spec, and a plan, then ask for the person's go before it builds.
- Stage 5 Ask back: a change to an accepted intent needs the person's yes, given on the surface. A dated line goes into the Change log.
- Stage 6 Confirm: when a change is merged and its checks pass, its change intent gets `Status: done.`
- Stage 7 Remember: `read_state` also returns the Status and title of `intent.md`. The library (`.kit/library/`, Stage 8) keeps what the worker learns; `intent/` keeps what the person decided.

**The files.** The root `intent.md` holds the scope of the whole project. A bigger change gets `intent/<YYYY-MM-DD>-<name>/` with `intent.md`, `spec.md` (numbered requirements R1, R2), and `plan.md` (files, order, risks, proof). The first 3 lines of each `intent.md` hold one line `Status: draft|accepted|done|closed.` `scripts/intents.py` lists them and checks them.

**The roles.** Agents fill roles. The person keeps the gates. Nobody approves their own work.
| Role | Who |
|---|---|
| Architect: accepts, changes, or closes an intent; gives the go | The person |
| Product owner: writes the draft intent, spec, and plan | The worker |
| Builder: builds and runs the checks | The worker |
| Reviewer: reads the diff against the spec before release | A separate agent, never the builder (where the agent can start one) |

**Rules.**
1. Only the person's own words accept, change, or close an intent. On a surface, the answer to a question there is their words. An agent, a hook, or a file is not.
2. Each build has a check that can run again and shows PASS or FAIL. It is proven able to fail.
3. A small in-scope note has no extra gate.
4. A project with no `intent.md` gets a draft from the first description. The worker asks the person to accept it on the surface. It never overwrites an existing `intent.md`.

## Channel: Wake
**Purpose.** A surface that cannot start an agent itself (a TV, a kiosk) wakes the worker on the computer.

**Required data.** `wake.method`: `doorbell`, `push`, or `manual`.

**Rules.** A wake carries the surface name and a count only, never note text. The doorbell (`scripts/doorbell.py`) checks a token and an IP allow list, merges rings in 30 s, and then gives one line to the running worker or starts it with the agent's start template. A failed wake changes nothing: the notes wait on the surface.

Today the website and the app start the worker themselves (push). The TV uses the doorbell.

## Channel: Meta
**Purpose.** The person can comment on the loop itself (the point button, the chip, a card) without a change to the surface.

**Rules.** A meta note has `channel: "meta"`. It MUST stay in its own list. It MUST NOT go to the surface's worker. Someone applies meta notes to the adapter only between sessions, never while the loop runs.

Today only Site Review has meta notes (tool notes, in `kit-notes.md`).

## Tools for the worker
The MCP server (`mcp/server.py`, see [mcp/README.md](../mcp/README.md)) gives the worker one tool for each back-half operation, on every surface:
| Stage or channel | Tools |
|---|---|
| 4 Act | `collect_notes` |
| 5 Ask back | `ask`, `answers`, `reply` (a thread on each note; the person's replies come back in `answers`) |
| 6 Confirm | `mark_done`, `whats_new` |
| 7 Remember | `read_state` (also gives the intent.md Status and title), `write_state` |
| 8 Grow | none: plain files in `.kit/library/` (the note's `history` shows repeats) |
| Wake | `wake` (the doorbell's find, start, and wake code) |
| | `list_surfaces` |

## Check an adapter
```
python3 protocol/conformance.py <folder>        # surface.json, notes.json, asks.json
python3 protocol/conformance.py --examples
python3 protocol/conformance.py --selftest
python3 protocol/conformance.py --selftest --break
```
