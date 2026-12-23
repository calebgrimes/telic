# {{APP_NAME}}: change ledger

One list of every change the person asked for. Each request gets one row, one status, and one owner at a time. The app's Requests button shows the Rows table below.

## Rules for every worker
1. Read this file and intent.md first. Do only the rows your brief names.
2. One worker edits the page at a time. Do not start a second change worker while one runs.
<!-- artifact -->
3. Merge main into your branch and read the live artifact before publishing. Someone may have published since you started.
<!-- /artifact -->
<!-- mac -->
3. Do not publish. This is a Mac app: it reloads by itself when index.html on main changes.
<!-- /mac -->
4. Add a WHATS_NEW entry in index.html for every visible change, with a demo that moves Claude's arrow to the new part. The person learns about changes in the app, not in chat.
<!-- artifact -->
5. Batch changes into one publish, because each publish re-asks the desktop permission. Never publish twice for one batch.
<!-- /artifact -->
<!-- mac -->
5. Merge one finished change into main at a time. Each merge reloads the person's window.
<!-- /mac -->
6. Run `python3 verify.py --selftest` and `node qa/clicks.mjs` before you finish. Both must show 0 FAIL.
7. Name the part the person means in plain words. Quote their words in the Request column. Put the note id from the batch (the text after "Note") in the # column: the app marks a note done only when the row with its id says DONE. A row with no id marks no note.
8. Edit this file in the app's own folder, never a copy inside a git worktree: the app reads only this one. When you finish a row, set its status to DONE and add the version and the commit in Where.
9. Never click a permission dialog for the person. They click Allow themselves.
10. Ask the person questions inside the app, not in the terminal: `python3 tools/ask.py ask "QUESTION" --point "#css" --choices "A|B" --row NOTE_ID --wait 540`. Ask one question at a time, 10 to 20 words. While you wait, set the row to NEEDS YOU.

Status words: QUEUED, WORKING, NEEDS YOU, DONE, FAILED, DROPPED. Requests in the app shows each with a shape and a word.

## Rows
| # | Request (the person's words, short) | Status | Where |
|---|---|---|---|
| 1 | Build the first version | DONE | v1, scaffold from Telic |
