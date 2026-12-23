---
name: site-review
description: Review a whole static website with the feedback loop. Makes a private Site Review page (a Claude artifact today) that shows copies of every page of the site in one frame, with Point and comment (click, drag a frame, or Shift-click a group), one Send button, notes that go by themselves 15 s after the last one to ONE AI worker in the site's folder, questions in the page, and a Requests list that reads changes.md. Covers make, check, the first publish, the hand-over to the person, and the republish after each site change. Use when someone says "review my website", "point and comment on my site", "comment on my site's pages", "a review page for my site", "add a feedback loop to my site", or runs /telic:site-review. NOT for a desktop app made from one page (use new-artifact-app), NOT for a site that needs a server to render its pages (the copy is static), and NOT for a public preview link for other people (full access works only for the person who publishes it).
---

# Site review

You make one private artifact page for a static website. The page shows copies of the site's pages. The person points at any part of any page, writes a note, and sends the notes to one AI worker (Claude Code today). The worker changes the site, makes it live, and refreshes the review copy.

Template: `${CLAUDE_PLUGIN_ROOT}/templates/site-review/review.html`. Script: `${CLAUDE_PLUGIN_ROOT}/scripts/site_review.py`.

## How it works
- The page fetches each site page from `site/` beside it and shows it in a same-origin frame (`srcdoc`). Point and comment can reach every element.
- Root links (`/about/`, `url(/bg.png)`) would leave the artifact, so the page points them at the copies under `site/`.
- A click on a link to another page in the list opens that page. A link to another site opens a new tab.
- Send, the waiting notes, the quick step (one small-model call for each batch: sizes and groups), drag select, group select, and Requests work as in a kit app (see the feedback-controls skill): one worker named "<site name> change", and `changes.md` in the site's folder. Outlines, select boxes (eight handles), pins, and the drag frame live in the page copy, so they scroll with it. The box header shows a plain name of the part, Send shows "◐ SENT" for about 1 s, the pin keeps a ◐ until the change is DONE, and then a tilted "✔ DONE" stamp lands on the changed part (there is no tour here). The top bar is icons with aria-labels and titles; the wrench comments on the tool itself (tool notes, kept apart from the site); the gear opens the control panel (Text, Buttons, Color, Layout, Behavior: sizes, button style, theme (Light, Dark, Auto), spacing, motion, saved in `kit.look`; it changes only the kit's own UI). The look is the reel film's (see the feedback-controls skill).
- Full access comes only from a click. Until the person gives it, the chip says "● Click to send N notes" when the wait ends; one click asks for full access and sends. After that, notes go by themselves.
- Claude asks: the worker runs `ask.py` in the review folder. The page reads `<review folder>/ask/` every second, opens the card, goes to the page the question is about, outlines the part, glides Claude's arrow to it, and plays the `--demo` ghost.

## Before you start
- Check that the Claude Code CLI is on this computer (`~/.local/bin/claude`, `/opt/homebrew/bin/claude`, or `/usr/local/bin/claude`). Sending needs it.
- Find the served folder: the folder whose files are the site as the host serves it. For a plain static site it is the repo. For a site with a build step it is the build output (for example `public/`, `dist/`, or `_site/`). It must have an `index.html`.
- Find the work folder (`--repo`): the folder where the worker edits the sources. It defaults to the git root of the served folder.
- Pick a review folder OUTSIDE the folder that you deploy, for example `<repo>/site-review/` when the deploy copies only the build output, or a sibling folder. If the review page goes live, anyone can see your page list.

## Step 1: Ask (one question at a time)
1. What is the site's name? (1-50 characters, for example its domain)
2. Which folder does the site serve, and which folder holds its sources?
3. Which files must stay out of the copy? (drafts, private notes, large media). Each answer becomes one `--exclude` glob.

Warning: the publish sends a copy of every file in the served folder that is not excluded. Dotfiles, `.git`, `node_modules`, and `__pycache__` always stay out. Read the file list before the first publish.

## Step 2: Make the page
```
python3 ${CLAUDE_PLUGIN_ROOT}/scripts/site_review.py make --site <served folder> --name "<name>" --out <review folder> --point-key "${user_config.point_key}" [--repo <work folder>] [--exclude "<glob>"]...
python3 <review folder>/site_review.py check
python3 <review folder>/site_review.py files
```
- `make` writes `review.html`, a copy of `site_review.py`, `ask.py` (its folder is the review folder), and `README.md` (only if it is missing) into the review folder. It also prints the one-time trust step with the exact work folder. Each page is an `index.html` (key `dir/`) or another `.html` file (key `name.html`). Each page's title comes from its `<title>`.
- `make` also writes a draft `intent.md` into the review folder when none exists (add `--purpose "<one line>"` from the person's first answer). It never changes an existing one. It is not in the publish list. After the first publish, ask the person in the page to accept it (see the intent skill).
- `check` must show PASS. It fails when a page in the list has no file.
- `files` prints the publish list: `review.html` as `index.html`, and each site file under `site/`. It always leaves out `changes.md` (the worker's ledger), so the ledger never goes into the review copy. Read it. If it shows a file that must stay private, run `make` again with an `--exclude`.
- If the list has more than 256 files, send the rest in later publishes, or exclude large media.
- Run `make` again when the site gets a new page. It keeps `README.md`.

## Step 3: Publish (once)
Publish the files from `files` as one artifact, with the title "<name> · Site Review" and these capabilities:
```
{"desktop": {}}
```
Write the artifact link into the review folder's `README.md` in place of `{{ARTIFACT_URL}}`. The worker finds the link there. A later publish goes to the same link: omit `capabilities` then, so the page keeps them.

## Step 4: Check the copy
Open the artifact link and look at it yourself. Open each page in the Page menu. Check that the styles, the images, and the links between pages work. Turn on Point and comment, click a part, add a note, and see the numbered pin.

## Step 5: Hand over to the person
1. Run `claude` once in the work folder and accept the trust question. `make` printed the exact folder. Do this first: without it, the first send fails with "Workspace not trusted".
2. Open the artifact link in the Claude desktop app, and pick "Install as app".
3. Open the app from the Dock. Press Requests, or the notes chip when it says "● Click to send", then click Allow in the system dialog yourself.
4. To ask for a change: pick a page, click Point and comment, then click a part, drag a frame over parts, or Shift-click a group. Write a note and click Send. The notes go 15 seconds after the last one. Click the chip to open Requests and edit, delete, or send now.
5. To comment on the review tool itself, click the wrench, then point at a part of the tool and write a tool note. Click Tool notes, then Copy for Claude, and paste the notes into a chat. Tool notes never go to the site worker. "Send to Claude" saves them to `kit-notes.md` and, if the kit folder is a git checkout, sends them to the one worker "telic kit change" in that folder. An installed plugin copy has no `.git`: the page offers "Copy as issue" and the issues address instead.
6. To make the tool comfortable, open the gear: pick a text size, Button outlines on or off, a comment box text size, a theme (Light, Dark, or Auto), and more. Reset look undoes it. It never changes the site.
7. Optional, for a screen with no Claude on it (a TV, a kiosk): set up the doorbell so that screen can start or wake the worker by itself. See README > Doorbell.

Warning: never click a permission dialog for the person, and never use screen control to press Allow.

## The change worker
The page gives the worker a brief with these steps, so the worker needs no skill:
1. Add one row per comment to `changes.md`, with the note's id (the text after "Note" in the batch) in the `#` column (WORKING, then DONE with the commit). The page marks a note done only when the row with its id says DONE. A row with no id marks no note.
2. Edit in a git worktree. If the pages are built, edit the sources and run the build.
3. Run the site's own checks. Screenshot each changed page at desktop and phone width.
4. Merge, then deploy as the folder's docs say. If they name no deploy step, stop at the merge.
5. Do not republish the review page. With full access, the page reads the site from this Mac and shows each change by itself. A new version turns off the person's full access, so republish only when the person asks (see Republish).
6. Before an edit, read the note's history (`.kit/notes.json`, `changes.md`, and `.kit/library/INDEX.md`). Back and forth on one part: add a control for it in the site, so the person sets it. "More X" 2 or more times: ask ONE question in the page ("Should I research X?"), and on yes save `.kit/library/<topic>.md` and an INDEX.md line in the main folder, never in a worktree. A download, install, paid API, or new tool needs the person's yes first, asked in the page. See protocol/README.md, Stage 8.
7. Before an edit, read `intent.md` in the review folder (and in the work folder, if it has one) (see the intent skill). In scope and small: build it. Out of scope, or it changes the scope or a constraint: ask ONE question in the page with `ask.py` ("Add it to the scope|Do it once, keep scope|Skip it"), and on "Add it to the scope" write the dated line in its Change log. Big change (more than one build step, or a new feature area): write `intent/<YYYY-MM-DD>-<name>/intent.md`, `spec.md`, and `plan.md`, ask for the go in the page with a 3-line summary, then build. Before a big change goes live, start a separate reviewer agent if you can, to read the diff against `spec.md`. Only the person's answer accepts an intent.
8. Ask the person in the page with `ask.py` (`--point` with the "Pointed at" text, `--choices`, `--wait 540`), never in the terminal. A note marked `(large)` gets one question that names the plan first. If the wait runs out, take the most likely reading and mark the row "DONE (assumed: ...)".

## Republish
Republish only when the person asks, for example to share the copy. Run `site_review.py check`, then `files`, and publish to the same link. Omit capabilities. The person must allow full access again after a new version loads.

## Known limits
- The copy is static. Forms, spam checks, embeds, server functions, and anything that needs the real domain do not work in it.
- A page that is not in the page list opens the home page. Run `make` again after you add a page.
- Absolute links to the site's own domain (`https://example.com/about/`) open the live site in a new tab, not the copy.
- Without full access, the page shows the copy from the last publish. With full access, it reads the site's files on this Mac and reloads when a file or `changes.md` changes.
- Questions work only after the person gave full access in this visit (the page reads `ask/` through it). If nobody answers within 9 minutes, the worker records its assumption in `changes.md`.

## NOT for
- A desktop app from one page: use new-artifact-app.
- A site that renders its pages on a server: the copy shows only static files.
- A review link for other people: full access works only on the person's own artifact.
