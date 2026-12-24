# The MCP server

`mcp/server.py` gives any AI worker the same tools for the worker's half of the feedback loop. The worker can be Claude Code, Gemini CLI, Codex CLI, or another client that speaks MCP. Each surface (a website, a TV, an app, Blender) has one adapter file, so the worker uses one tool set for every surface.

It is a local stdio server: the AI client starts it as a child process and talks to it over standard input and output. Python 3.9 or newer, standard library only. Nothing to install.

## The tools
| Tool | Stage | What it does |
|---|---|---|
| `list_surfaces()` | | The surfaces in the config: id, name, adapter, agent, and worker name. Never a token. |
| `collect_notes(surface)` | 4 Act | The ready notes, as protocol notes (`protocol/note.schema.json`) with their parts. A website or app note also has `history`: the earlier notes on the same part, newest first, at most 5. |
| `ask(surface, question, choices[], part?, wait_seconds?)` | 5 Ask back | Shows one question on the surface (25 words at most, 2 to 4 choices or none for a text field). Returns `{id, answer}`, or `{id, timed_out: true}` when the wait ends first. The default wait is 0, the most is 600 s. |
| `answers(surface)` | 5 Ask back | Answers that came in and were not read yet, each one once. Use it for a question that timed out. It also gives the person's thread replies, each once, as `{kind: "reply", note_id, text, at, id}`. |
| `reply(surface, note_id, text)` | 5 Ask back | Talk back: adds your message to the note's thread (`<project>/.kit/threads/<note id>.json`). The note id must be in `.kit/notes.json`; the text is 1 to 1,000 characters. Call it when you start a note, when you finish it (say what changed), and when you are unsure. Website, app, Blender, and TV surfaces (on the TV: `tv_notes.py reply`; the note id is a number). |
| `mark_done(surface, note_ids[], commit?, assumed?, summary?)` | 6 Confirm | Marks notes DONE by note id. The surface shows DONE on their parts. `commit` must be a git hash. |
| `whats_new(surface, title, text)` | 6 Confirm | Adds a What's new entry where the surface has a store for it. Else it returns `{supported: false}` and says where the entry goes. |
| `read_state(surface)` | 7 Remember | Reads the state file (default `<project>/.kit/worker-state.md`). Call it first. |
| `write_state(surface, text)` | 7 Remember | Rewrites the state file. More than 30 lines is refused, and the old file stays. Call it last. |
| `read_note(surface, note_id)` | Hand-off | Desktop surface: one note with its thread, its picture files, its ledger status, and its owner. A worker that got a note by hand-off reads it here. |
| `forward(surface, note_ids[], project)` | Hand-off | Desktop surface: hands notes to the worker of the project that owns them (see below). |
| `route(surface, ask_id, project, bundle_id, window?, name?)` | Hand-off | Desktop surface: learns a line, so later notes from that app go straight to the project. Only after the person picked the first choice of an `ask`; a host app (Finder, Claude, a browser, a terminal) also needs `window` or `name`. |
| `wake(surface, message)` | Wake | ONE step: if the surface's worker runs, it types the message into it; else it starts the worker with the message and the state-file rules. The same code as the doorbell (`scripts/doorbell.py`). A worker that waits on a question gets nothing typed (`action: held`). A message that starts with `-` is refused. |

A failure comes back as a tool error with a plain sentence (`isError: true`), never as a crash. An unknown tool name is a JSON-RPC error (-32602).

## The website notes file (0.10)
With full access, the Site Review page saves its notes to `<project>/.kit/notes.json` (`{surface, updated, notes}`, written whole, at most once in 500 ms). Each part has its real box, measured in the page frame when the person pointed. The page is the only writer of that file. `collect_notes` returns each waiting or sent note once, and writes its id to `.kit/collected.json` (the server is the only writer). The page reads that file and shows a collected note as "◐ with the worker". The page still sends its brief too, so a worker with no MCP tools works as before. If the project is a git repo, the brief asks the worker to add `.kit/` to `.gitignore`.

## The What's new file
`whats_new` appends `{id, title, text, at}` to `<project>/.kit/whats-new.json` (`{"entries": [...]}`). The server is the only writer and writes the file whole (temp file, then rename). Ids are `w1`, `w2`, and so on, and only grow. The file keeps the last 50 entries. A damaged file is a tool error, and the server does not overwrite it. The tool returns `{id, path, shown}`. The page reads the file.

## What each surface does today
| | website | fire-tv | app |
|---|---|---|---|
| `collect_notes` | the notes in `<project>/.kit/notes.json` that are waiting or sent and not yet in `.kit/collected.json`, each once (see below). A note that breaks the note rules (unknown field, over 65,536 bytes, bad id, same id with other content) is not returned: it is listed in `rejected` with the reason. Every call leaves `.kit/pickup.json` (`{at, ok, error}`), which the page shows as the last pickup. Without notes.json: the OPEN rows of `changes.md` (not DONE or DROPPED), and it changes nothing. | runs `tools/tv_notes.py collect` and reads the batch file it saves. The notes are then `sent`. | the same as website, from `<app folder>/.kit/notes.json` (the app writes it) |
| `ask`, `answers` | one JSON file for each question in `<review>/ask/`, the `ask.py` form; shares `ask/.seen` with `ask.py` | `tv_notes.py ask` and `answers`; `part` is a part key from a note. `answers` and `collect_notes` also give the person's thread replies (`✔ REPLY` lines, each once); `reply` runs `tv_notes.py reply` | the same as website, in `<app folder>/ask/` |
| `mark_done` | sets the rows to `DONE <commit> (assumed: ...)`, and `summary` goes in Where. An unknown id changes nothing. | `tv_notes.py done <ids>`; ids must be numbers | the same as website, in `<app folder>/changes.md` |
| `whats_new` | writes `<project>/.kit/whats-new.json` (see below) | `supported: false` (the tour is in the app's code, `News.java`) | writes `<app folder>/.kit/whats-new.json` |
| state, wake | yes | yes | yes |

Boxes: the protocol needs a box for each part, but the website ledger rows and the TV do not store one. Those parts get a zero box in a nominal viewport, and `part.state.box_stored` is `false`. A website note also gets the time of the collect as `created` (`created_stored: false`).

## The config
The server reads the first file that exists:
1. the `--config PATH` argument,
2. `~/.config/telic/surfaces.json`,
3. the doorbell config `~/.config/artifact-app-kit/doorbell.json` (the same surface entries).

See `surfaces.example.json`. Each surface needs `name`, `worker`, and `project`. Optional fields:
- `id`: default, the name in lower case with dashes.
- `adapter`: `website`, `fire-tv`, `app`, `blender`, or `desktop` (set it by hand for Blender and desktop). If it is missing, a project with `tools/tv_notes.py` or a name with the word "TV" gets `fire-tv`, a name with the word "app" gets `app`, and all others get `website`.
- `agent`: the AI name that `list_surfaces` shows (default `claude`). It can also be an object `{id, start, confirmed}`; see `wake` below. Codex and Gemini stay `confirmed: false` until a person tests them: [docs/help-wanted-agents.md](../docs/help-wanted-agents.md).
- `review`: the website's review folder, where `ask/` is (default: `project`).
- `state`: the state file (default `<project>/.kit/worker-state.md`).
- `brief` or `brief_file`: the start brief for `wake`, as in the doorbell.

The doorbell's `token` and `allow` fields are not used here, and no tool returns them. The server reads the config again for each call, so a change needs no restart.

## Add it to an AI client
- **Claude Code, as a plugin user:** nothing to do. The plugin's `.mcp.json` starts `python3 ${CLAUDE_PLUGIN_ROOT}/mcp/server.py`.
- **Claude Code, by hand:** `claude mcp add telic -- python3 /path/to/kit/mcp/server.py`
- **Gemini CLI:** `gemini mcp add -s user telic python3 /path/to/kit/mcp/server.py`. The command form comes from `gemini mcp add --help` (it writes `mcpServers` in Gemini's `settings.json`). TO CONFIRM: nobody ran the tools end to end in Gemini yet.
- **Codex CLI:** TO CONFIRM (Codex is not installed on the test computer). The expected form, in `~/.codex/config.toml`:
  ```
  [mcp_servers.telic]
  command = "python3"
  args = ["/path/to/kit/mcp/server.py"]
  ```

`wake` starts and wakes a Claude Code worker (`claude --bg`, `claude attach`), whatever client calls the tool. For a surface whose `agent` is another agent, the config needs `agent.start`: an argv list with `{brief}`, for example `{"id": "codex", "start": ["<command>", "<flags>", "{brief}"]}`. The server starts it once in the project folder, detached, and keeps its pid in `.kit/agent.pid`. A wake while it runs sends nothing (there is no attach) and starts no second copy. With no `agent.start`, `wake` is an error that names [docs/help-wanted-agents.md](../docs/help-wanted-agents.md). The other tools do not depend on the agent.

## Desktop surface and `--wake`
The `desktop` adapter reads the notes that the Mac desktop overlay (`templates/desktop/mac`) writes. It keeps each surface in its own store, `~/.config/telic/desktop/surfaces/<surface id>/` (`TELIC_DESKTOP_DIR` moves it), not in the project folder. The file list is in `protocol/desktop.md`.

`python3 mcp/server.py --wake <surface id> --count <n>` rings that surface's worker once with the `wake` tool's own path, prints one JSON line, and exits (exit 1 and `{"error": ...}` if it fails). The message holds the surface name and a count, never note text. The overlay runs it after each send. There is no listener. `--if-running` rings only a worker that runs and starts none (`{"action": "not-running"}`); the overlay uses it when the person deletes a note. A person's reply on an ended note sets its row back to WORKING when the worker gets it. `mark_done` records the time and the count of each end in `.kit/ends.json`.

### Another AI than Claude
If the person picked another AI in Settings of Telic Desktop, `--wake` gives the new notes to `mcp/other_ai.py`, not to the desktop worker. That AI works in a git worktree of the one project that the person picked. Its change becomes a commit under `refs/telic/<note id>`, and then goes to the worker of that project by hand-off, which checks it and puts it in. With no Claude on the computer, an ask card asks the person. The rules are in `protocol/desktop.md`, section 7a. Check it with `python3 mcp/other_selftest.py` (add `--break` to prove each check).

### Hand-off: the dispatcher
One desktop worker gets every note from an app with no route. Its folder is often a parent folder (all of the person's projects), so it may lack a project's own rules, memory, skills, and tools. It can act as a dispatcher: it reads each note, picks the project that owns it, and calls `forward`. The server then rings that project's worker in the project's own folder: the surface whose `project` is that folder, else a worker made for the folder (`<folder> change (Telic)`, with the dispatcher's `model` and `forward_brief`, its state and worker record in the store's `forwards/`). The ring holds note ids only, never note text. The note stays in the desktop store, so the overlay shows its cards as before, and the owner answers on the desktop surface. `.kit/forwards.json` records each owner. A project must be a folder inside the dispatcher's folder, or another surface's project.

Before the dispatcher sees anything (`--wake`, `collect_notes`, `answers`), the server sends two things to their owner at once: the person's new replies on handed-off notes, and new notes that match a learned line in `.kit/forward-routes.json`. If nothing else waits, `--wake` prints `{"action": "handed-off"}` and does not ring the dispatcher.

## The adapter interface
An adapter is one file in `mcp/adapters/`. The server finds each file that sets `ADAPTER` by itself.
```python
from . import Adapter, ToolError

class Kiosk(Adapter):
    name = "kiosk"                      # the config's "adapter" value
    def collect(self): ...              # {"notes": [protocol notes]}
    def ask(self, question, choices, part, wait): ...   # {"id", "answer"} or {"id", "timed_out": True}
    def answers(self): ...              # {"answers": [...]}, each once
    def mark_done(self, ids, commit, assumed, summary): ...
    def whats_new(self, title, text): ...

ADAPTER = Kiosk
```
- `self.s` is the surface's config entry (`id`, `name`, `project`, and your own fields).
- A method you leave out returns `{supported: false}`, except `whats_new`: the base class writes `.kit/whats-new.json`.
- Raise `ToolError("plain sentence")` when the surface fails.
- The server checks the inputs before it calls a method: the 25-word limit, the choices, the note id form, the commit form, and the 30-line state cap. It also owns `read_state`, `write_state`, and `wake`. An adapter does only the surface's own reads and writes.
- Run every child process with `stdin=subprocess.DEVNULL` and captured output: the server's stdin and stdout carry the MCP messages.

## Safety
- Local stdio only. The server opens no port and no network listener.
- It never runs note text, a question, or a message as a command. A child process gets each one as a single argument that no shell parses.
- It never returns a token from the config. `list_surfaces` gives a fixed list of fields.
- It writes only the files the config names: `changes.md`, the `ask/` folder, and the state file. `write_state` cannot write a path that the worker gives.
- The TV adapter accepts only number ids and part keys of letters, digits, `:`, `.`, and `-`, because `tv_notes.py` puts them in a TV shell line.
- stdout carries only JSON-RPC lines. Logs and stray prints go to stderr.
- Keep `ask` waits shorter than the client's tool timeout. If the client closes the server during a wait, the answer stays unread and `answers` gives it later. If the client only cancels the call, the server does not see it (it does not act on `notifications/cancelled` yet): the wait goes on and takes the answer, so `answers` does not give it again. The answer stays in the question file in `ask/`.

## Check it
```
python3 mcp/selftest.py           # MCP over stdio against a fake website folder, a fake TV project, and a fake claude
python3 mcp/selftest.py --break   # takes out 4 guards one at a time; each one's check must fail
```
The selftest uses a temp HOME and a temp config. It never reads your real config, never touches a TV, and never starts a real worker.
