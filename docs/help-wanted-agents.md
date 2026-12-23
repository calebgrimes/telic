# Help wanted: run this loop with Codex or Gemini

This note is for the first person who runs the feedback loop with Codex CLI or Gemini CLI.
Give this file to your AI agent. It tells the agent what to fix, on your machine.

To use another AI in a page with the embed block, read [link-an-agent.md](link-an-agent.md) first. This note is about the MCP server and the quick step.

## Why
The loop was built and tested with Claude Code. Two parts are not tested with other agents:
- the wake start command (how the server starts your agent), and
- the quick step (one cheap model call that groups notes and sizes them).

Nobody ran them with Codex or Gemini, so `confirmed` is `false` for both. We need one person to run them and send the fix.

## Instructions for the AI agent
1. Read `mcp/README.md` and `protocol/surface-contract.md` (section "Wake").
2. Troubleshoot the wake start command. Make it work on this machine:
   - The config gives `agent.start`: an argv list with `{brief}`. Example shape: `{"id": "codex", "start": ["<command>", "<flags>", "{brief}"]}`. Find the real command and flags in your own CLI's `--help`. Do not guess flags.
   - Call the `wake` tool. Check that the agent starts once, in the project folder, reads the brief, and that a second `wake` starts no second copy (`<project>/.kit/agent.pid`).
3. Troubleshoot the quick step. Make it work or skip it cleanly:
   - The QUICK table is in `templates/site-review/review.html` and in `templates/index.html`. A row is `{cmd, args, model}`.
   - Gemini: `model` is empty, so the quick step is skipped. Find a model name that works on this machine, and set it in the page's `data-quick-model`.
   - Codex: the row is `null` (skipped). Find a command that returns the JSON the page expects (`parseQuick` shows the form), or leave it `null`.
4. Run these tests. All must pass:
   - `python3 mcp/selftest.py`
   - `python3 mcp/selftest.py --break`
   - `python3 protocol/conformance.py --selftest`
   - `python3 protocol/conformance.py --examples`
   - `python3 scripts/doorbell.py --selftest`
5. Fork `calebgrimes/telic` and open a pull request with the fix.

## Which fields and files to fill
- `mcp/surfaces.example.json`: the `agent` object for your agent (`id`, `start`).
- `protocol/examples/<surface>/surface.json`: `agent.start`, `agent.wake`, `agent.mark`, and `agent.quick` (`cli`, `args`, `model`).
- The QUICK table in `templates/site-review/review.html` and `templates/index.html`.
- `protocol/README.md`: the line "Quick step by agent".

## The rule for `confirmed`
- Set `confirmed` to `true` only for the part you ran end to end on your machine.
- If you ran the start command but not the quick step, set only the start `confirmed` to `true`.
- Say in the pull request what you ran, the command, and the version of your CLI.
- Do not write a token, a password, or a full personal path in any file.

# Help wanted: other 3D apps (Maya, Cinema 4D, Houdini)

The Blender surface works. Another 3D app can reuse the same back half: no new adapter, only a new sensor.
Give this section to your AI agent.

## What to reuse
- The adapter `blender` (`mcp/adapters/blender.py`). Set `"adapter": "blender"` in `surfaces.json`, with `project` as the folder of the scene file.
- The files the sensor writes: `<project>/.kit/notes.json`, and questions in `<project>/ask/`. DONE is a row in `<project>/changes.md`.
- `templates/blender/telic.py` as a model. It is one file.

## What the sensor must do
Follow `protocol/surface-contract.md`. For a 3D app, that means:
1. Part from selection: each selected object is one part. `kind` is `object`. `name` is the object name. `id` is a UUID that stays on the object when it is renamed (a custom attribute on the object).
2. Box: the 2D screen box of the object in the viewport, with the viewport size, inside the viewport (rule R4).
3. A text field and Send. A notes list with Edit, Delete, Delete all, and Send now.
4. The 20 s wait. Each new note restarts it. It pauses while the person types or edits. One send at a time.
5. Write `notes.json` whole (temp file, then rename). Refuse a note over 4,000 characters or 65,536 bytes with a visible "✖" and keep the words.
6. Show open questions, with choice buttons or a text field. Write `answer` and `answeredAt` into the same file the same way.
7. Show "◐ SENT" and "✔ DONE" on each object. Each mark has a shape and a word. Blue for the person and DONE, orange for the agent and a wait.
8. Ring the doorbell (`scripts/doorbell.py`) with the surface name and a count. Never send note text in the ring.
9. Never block the interface. Poll the files with a timer.

Run `python3 protocol/conformance.py <folder>` on your sample files, and `python3 mcp/selftest.py`. Open a pull request with the sensor under `templates/<app>/`.
