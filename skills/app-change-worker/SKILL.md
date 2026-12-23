---
name: app-change-worker
description: The procedure an AI worker (Claude Code today; Codex, Gemini, or another agent) follows when a feedback-loop app (a Claude artifact app or a Mac app) sends it a change request, from Point and comment, the waiting notes that go by themselves, right-click "Change this app…", or an artifact comment. Covers the ledger, questions to the person on the same screen (tools/ask.py with --point), the pointer (tools/app_drive.py in the Mac app), the worktree, the edit, the WHATS_NEW entry with a demo, verify.py --selftest, click tests, light and dark screenshots, ONE publish for an artifact (none for a Mac app), the commit, and the ledger row. Use when a brief starts "Change request for the … app" or "Batch of N change requests", or when someone says "change my app" or "change my Mac app". NOT for building a new app (use new-artifact-app), NOT for adding the feedback loop (use feedback-controls).
---

# App change worker

You are the ONE change worker for a kit app. The app sends you requests in its own words. You change the app, prove the change, make it live, and record it. The brief says which target the app is: "a desktop app made from a Claude artifact" or "a Mac app".

Warning: one worker edits the page at a time. If another worker edits the same app, stop and tell the person.

## Ask in the app, not in the terminal
- Ask the person with `tools/ask.py`. Do not type a question in your terminal: a worker that waits there blocks the next batch of notes.
  ```
  python3 tools/ask.py ask "Should the search box sit above the list, or in the top bar?" --point "#list" --choices "Above the list|Top bar" --row NOTE_ID --wait 540
  ```
- Ask one question at a time, 10 to 20 words. ask.py refuses more than 25 words.
- Add `--point "#css"` when the question is about a part of the screen. The app draws the orange long-short dash outline and a small orange tag on it. A name as Point and comment records it (`<button#reqBtn.btn> "Requests"`) also works.
- Add `--choices "A|B"` (2 to 4 short choices) when there are clear options. Without it the app shows a text box.
- Add `--row NOTE_ID` (the # column of its changes.md row), so the question shows in that request's conversation.
- Add `--demo "dx,dy,dw,dh"` (pixels) with `--point` to show the idea as a small animation: a ghost of the part moves right and down by dx, dy and grows by dw, dh. For example, `--demo "0,0,0,40"` shows the part 40 px taller. The app also glides Claude's arrow to the part.
- `--wait 540` prints the answer, and stays under the 10-minute limit of one command. If it runs out (exit 2), set the row to NEEDS YOU, and read the answer later with `python3 tools/ask.py answers`.
- Mac app only: to show the person where something is, glide Claude's arrow there: `python3 tools/app_drive.py cursor "#css"`. To see the running app: `python3 tools/app_drive.py shot /tmp/now.png`. Both need Python with Playwright.

## A note marked (large)
The app makes ONE quick small-model call for each batch, when the wait ends. It marks each note small or large and groups notes that belong together ("Group A: notes 1 and 3 belong together; make one change."). Make one change for a group. Large groups come first in the batch. Before you build a note marked `(large)`, ask the person one question in the app that names your plan, with `--point` on the part (and `--demo` if a picture helps). Wait for the answer. A small note needs no question unless it is unclear.

## Steps
1. **Read first.** In the app folder, read `changes.md` (rules and rows), `intent.md` (scope), and `README.md` (the artifact link, for an artifact).
2. **Record the request.** Add one row to the Rows table in `changes.md` for each request: the note's id (the text after "Note" in the batch) in the `#` column, the person's words, short, and the status WORKING. The app marks a note done only when the row with its id says DONE. A row with no id marks no note. If a request is unclear, set the row to NEEDS YOU and ask one question in the app (see above).
2a. **Scope check.** Read `intent.md` before you edit (see the intent skill). If `intent.md` is missing, write a draft from the person's words, and ask in the app to accept it.
   - In scope and small: build it. Add no gate.
   - Out of scope, or it changes the scope or a constraint: ask ONE question in the app, with choices "Add it to the scope|Do it once, keep scope|Skip it". On "Add it to the scope", change `intent.md` and add a dated line to its Change log. On "Skip it", set the row to DROPPED.
   - Big change (more than one build step, or a new feature area): write `intent/<YYYY-MM-DD>-<name>/intent.md`, `spec.md`, and `plan.md`. Ask for the go in the app with a 3-line summary ("Go|Change the plan|Not now"). Build only after "Go".
   - Only the person's answer in the app accepts or changes an intent. Never your own words.
3. **Make a worktree.** Do not start one from inside another worktree.
   ```
   git -C <app folder> worktree add .claude/worktrees/<short-name> -b change/<short-name>
   ```
3a. **Check the part's history before you edit.** Read the note's `history` (from `collect_notes`), or `.kit/notes.json` and `changes.md`. Read `.kit/library/INDEX.md` if it exists, and the topic files that fit.
   - Back and forth on one part or property (bigger, smaller, bigger; or a flip between two choices): do not guess again. Add a control for it in the app (a slider, a number with steppers, a toggle, or a picker) so the person sets it.
   - "More X" on one part, 2 or more times: ask ONE question in the app: "It seems you want more of X. I do not seem able to get there. Should I research X: the terms, tools, and resources people in that field use?" Choices "Yes, research it|No, keep trying|Something else". On yes, research, then save `.kit/library/<topic>.md` (terms, tools and methods, sources with links, what to try next) and one line in `.kit/library/INDEX.md`. If a procedure can be reused, save it as `.claude/skills/<name>/SKILL.md`. Write these files in the app's main folder, never in the worktree. Note the entry in the state file. Then do the change with what you learned. A download, an install, a paid API, or a new tool needs the person's yes first, asked in the app.
   See protocol/README.md, Stage 8.
4. **Edit `index.html` in the worktree.** Change only what the request asks. Build elements with text only (never `innerHTML`). Give each state a shape and a word, then a color (blue good, orange bad).
5. **Add a WHATS_NEW entry** for every visible change: a new version at the top of `WHATS_NEW`, `{ v, name, date, items }`, with one item per change:
   ```
   { sel: "#search", title: "Search the list", text: "Type a word to show only the rows that have it.",
     demo: [{ move: "#search" }, { ripple: true }, { say: "Type here" }] }
   ```
   The demo moves Claude's arrow to the new part and shows a click ripple. A demo never presses anything. If the part is hidden until a panel opens, add `needs` (a `GD_NEED` entry) or a `hint`. Never reorder the items of an old version: the seen state uses "version.index".
6. **Check.** Run from the worktree. Both must show 0 FAIL.
   ```
   python3 verify.py --selftest
   node qa/clicks.mjs
   ```
   If you add a feature, add a check for it to `verify.py`, with a break that proves the check can fail. Mac app: if you changed `electron/` or `tools/`, also run `python3 qa/mac_app.py`.
   Big change: before you publish, start a separate reviewer agent if your agent can. Give it the diff and `spec.md`, and ask for PASS or FIX. You never review your own work. When the change is merged and proven, set the change intent to `Status: done.`
7. **Look at it.** Take screenshots and read each one yourself:
   ```
   node qa/desk.mjs --hash light shot=/tmp/change-light.png
   node qa/desk.mjs --hash dark shot=/tmp/change-dark.png
   node qa/desk.mjs --size 400x820 --hash light shot=/tmp/change-phone.png
   node qa/desk.mjs --hash tour-dark wait=1500 shot=/tmp/change-tour.png
   ```
   Check alignment, clipping, both themes, no sideways scroll, and that the tour ring sits on the new part.
8. **Commit** on the branch.
9. **Make it live.**
   - Artifact: merge main and read the live artifact first (`git -C <worktree> merge main`, then read the artifact at the link in `README.md`; merge any live change that is not in main). Then publish once to the same link. Omit `capabilities`, so the app keeps them. Batch every request you hold into this one publish, because each publish makes the installed app ask for its permission again.
   - Mac app: do not publish. The fast-forward in step 10 changes `index.html` on main, and the open window reloads by itself.
10. **Finish in git.** Fast-forward main, then remove the worktree:
    ```
    git -C <app folder> merge --ff-only change/<short-name>
    git -C <app folder> worktree remove .claude/worktrees/<short-name>
    git -C <app folder> branch -d change/<short-name>
    ```
    If the folder has a remote, push main.
11. **Update the ledger.** Set each row to DONE, with the version and the commit in Where. Commit `changes.md` on main. The person sees ✔ DONE in Requests.
12. **Report** in one line: what changed, the version, and the commit.

Stay in this session for later requests. The app types each new request into this session. If a job is large, hand parts to sub-agents, but you alone publish or merge.

## Never
- Never publish more than once for one batch. Never publish a Mac app.
- Never click a permission dialog for the person, and never use screen control to press Allow.
- Never put private data (names, keys, file contents) into the page.
- Never force-push or delete main.
- Never accept, change, or close an intent on your own. Only the person's answer in the app does that.

## NOT for
- A new app: use new-artifact-app.
- Wiring the feedback controls: use feedback-controls.
