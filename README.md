# Telic

<img src="docs/images/telic-logo.svg" alt="Telic logo: an upright triangle and an upside-down triangle that interlock" width="160">

**Point at any part of what you are making, say what you want, and an AI worker changes it there, asks there, and marks it done.**

https://github.com/user-attachments/assets/7fc4ad2b-f765-4dd8-8b0a-62a632fdaea0

The 30-second film. The apps in it are made up. The loop below shows the real panels:

![Telic Desktop on a sample app: point at the Book button, write "make it wider and say Book trip", the note waits, Claude answers on a card at the button, and the button changes](docs/images/desktop-loop.gif)

Telic was called `ai-feedback-loops`, and before that `artifact-app-kit`. Old links to the GitHub repo still work. If you installed the plugin under an old name, see [Moved from ai-feedback-loops](#moved-from-ai-feedback-loops).

Telic is an AI feedback loop for any surface: a website, an app, a TV screen, a CAD view, anything a person can look at. A person points at a part, leaves a note, and an AI worker makes the change. If the worker has a question, it asks on the same screen and points at the part. When the change lands, it marks the note done.

The loop is a small protocol, not a product tied to one tool. Each kind of surface gets an adapter that speaks the protocol. Each kind of AI gets a setting that says which command to run. Today the kit ships these:

- **Surfaces:** any app on your Mac screen (Telic Desktop, a menu bar overlay; also a [Windows build](templates/desktop/windows/README.md) with limits), a Claude artifact app, a Mac app of its own, a static website (Site Review), a TV home screen through the doorbell, and Blender (an add-on in the 3D viewport; see [templates/blender/README.md](templates/blender/README.md)). A new kind of surface needs one adapter ([protocol/surface-contract.md](protocol/surface-contract.md)).
- **Agents:** Claude Code is the first supported agent. Any agent that speaks MCP can use the same tools through `mcp/server.py`. You can also [choose Codex, Gemini or another AI](#choose-the-ai-that-does-the-work). Gemini is tested in small test projects. Codex is not tested ([docs/help-wanted-agents.md](docs/help-wanted-agents.md)).

Three surfaces are ready to use today:
- **Any app on your Mac screen.** Telic Desktop puts a Point key on your whole screen. See [Point at anything on your screen (Mac)](#point-at-anything-on-your-screen-mac).
- **An app** that changes itself (the sections below).
- **Review a website.** A private Site Review page shows copies of every page of a static site. You point at any part of any page, and one worker changes the site. See [Review a website](#review-a-website).

![Point at a part, type the change, send it](docs/images/loop.gif)

![Drag across three cards to comment on all of them at once](docs/images/group-select.png)

## The protocol
The website, the app, and a TV home screen all run the same loop in eight stages: Sense, Note, Wait, Act, Ask back, Confirm, Remember, and Grow. [protocol/README.md](protocol/README.md) names each stage, the data it needs, and the one form the protocol picks where the surfaces differ today. The loop does not depend on one AI: the surface's manifest names its agent (Claude Code, Codex CLI, Gemini CLI, or another). [protocol/surface-contract.md](protocol/surface-contract.md) says what an adapter for a new kind of surface must do. Run `python3 protocol/conformance.py --selftest` to check the schemas, and `python3 protocol/conformance.py <folder>` to check an adapter's sample files.

## Scope (intent.md)
Each project that uses the loop keeps an `intent.md`. It says what the project is, why, and what is out of scope. The worker reads it before each change.
- A small note that is in scope: the worker builds it at once. There is no extra gate.
- A note that is out of scope: the worker asks ONE question in the app. You pick "Add it to the scope", "Do it once, keep scope", or "Skip it".
- A big change (more than one build step, or a new feature area): the worker writes a short intent, spec, and plan in `intent/<date>-<name>/`, asks for your go in the app, then builds. A separate reviewer agent reads the diff against the spec before it goes live.
- Only your answer in the app accepts or changes an intent. The worker never approves its own work.
- A new app or a new Site Review gets a draft `intent.md` from your first description. The worker asks you to accept it the first time. It never overwrites an existing one.
- `python3 scripts/intents.py` lists the open intents. `--all` adds done and closed. `--check` fails on a missing status or an intent that has not changed for 14 days.

The skill is `intent`. The protocol part is in [protocol/README.md](protocol/README.md), section Scope.

## The MCP server
`mcp/server.py` gives any AI worker the same tools for the worker's half of the loop: `collect_notes`, `ask`, `answers`, `mark_done`, `whats_new`, `read_state`, `write_state`, and `wake`. Each tool works on any surface through a one-file adapter (website, TV, an app stub, and Blender today). It is a local stdio server with no network listener and no dependencies. The plugin starts it for Claude Code by itself (`.mcp.json`). [mcp/README.md](mcp/README.md) lists the tools, the config (`~/.config/telic/surfaces.json`), the adapter interface, and the setup for Gemini CLI and Codex CLI (TO CONFIRM). Run `python3 mcp/selftest.py` to check it.

## The loop (60 seconds)
1. **Point and comment.** Click the point button ("Point and comment"; it shows the mark of the AI that does the work), then click a part of the app, drag a frame over several parts, or Shift-click a group. A click gives the part a dashed outline and a pin; a drag gives each part a select box with eight handles. A dark pill counts the parts ("1 part", "Group of 2", "4 selected"), and the comment box header names the part in plain words ("coin", "3 buttons"), not code. Send shows "◐ SENT" for about a second, the pin keeps a ◐ until the change is DONE, and then a tilted "✔ DONE" stamp lands on the changed part. The top bar shows icons only (starburst, ?, notes chip, checklist, gear); every icon has its words in its tooltip and aria-label, and Settings > Show word labels puts the words beside them. Write a note and click **Send**, or press Command+Enter (Ctrl+Enter on Windows and Linux). Plain Enter makes a new line.
2. **The notes go by themselves.** 15 seconds after your last note, every note goes to one background AI worker on your computer as one batch. Until then, click the countdown chip to open Requests and change a note, delete it, or send now. When the wait ends, ONE quick small-model call marks each note small or large and groups notes that one change can do together. The worker asks you before it builds a large one. The wait does not run while Point is on, or while the comment box or Requests is open: it starts again when you stop. Settings > Send after changes the wait (5 to 60 s, or only when you press Send). Send ends Point, so the wait starts at once. A line in Requests shows the last pickup: ✔ Picked up, ◐ Delayed, or ✖ Pickup failed.
3. **The worker asks.** If the worker needs a choice from you, a small card opens at the bottom left of the app. An arrow glides to the part it asks about, which gets an orange long-short dash outline with a light orange fill. The arrow is orange and carries a small tag with the AI's name (Claude by default); the choices are pills side by side, and the one you pick turns blue with a check. A short animation can show the idea, for example the part a little larger. You answer with a button or a few words, and the worker reads your answer at once.
4. **The change lands live.** The worker edits the page in a git worktree, runs the checks, and looks at screenshots. An artifact app gets one publish; a Mac app reloads its window by itself.
5. **What's new.** A short tour starts: a glowing blue ring around each new part, and the arrow glides to it. ← and → move through the steps.
6. **✔ DONE.** Requests is a ticket queue. It lists every change you asked for, with a shape and a word for its state, in six views: All, For you, Waiting, Working, Finished, Cleared. Pick one, some, or all, then Send, Clear, or Delete (with Undo). Click one to read its conversation and to reply; a reply on a finished one opens it again. A Done request goes to Cleared by itself two minutes after you saw it. Your app, Site Review, the embedded block, and Telic Desktop for the Mac and for Windows all have this panel.

The gear also has Look settings: a text size and a theme (Light, Dark, or Auto) for the kit's own tools.

## Install
You need an agent that can run the worker. Claude Code is the first one supported, so the install lines below are Claude Code commands. In Claude Code:

```
/plugin marketplace add calebgrimes/telic
/plugin install telic@telic
```

Then type `/telic:start` to see where things stand, or `/telic:start <what you want>`. You can also start a new app with `/telic:new`, or just say "make me a desktop app that …" or "add a feedback loop to my app". The AI asks if you want a Claude artifact app or a Mac app.

### The Point key
One key turns Point mode on and off: **Alt+C** (Option+C on a Mac). It works in an app, in Site Review (also with the focus inside the page copy), and in the small feedback block on any artifact. On the small block, the key also opens the bar. The key does nothing while you type in a field.
- **Pick it in the plugin settings.** The plugin has one setting, `point_key`, with the default Alt+C, so the install asks you nothing. Change it any time with `/plugin configure telic@telic`, in `/config`, or with `claude plugin install telic@telic --config point_key=Ctrl+Alt+K` from a shell. Use Ctrl, Alt (Option) or Cmd with a letter or digit (for example `Ctrl+Alt+K`), or F1 to F12. A plain letter is refused, so the key never eats your typing.
- **New pages take the setting.** `scaffold.py`, `site_review.py make` and `embed_feedback.py` write the key into the page; each takes `--point-key` too. A page made before you changed the setting keeps its key until it is made again.
- **Change it in Settings.** Click the key under Point key and press the new key (Esc cancels). Default (Reset on the small block) goes back to the page's own key.

### One set of Settings
Your Settings are the same in every Telic page: the Point key, Word labels, App zoom, App colors, and Look. Change one in any app, and the others show it when you go back to their window. Notes, the queue, and the choice of the AI stay with each page.
- **Installed apps share one file:** `~/.telic/settings.json`. Every app with full access (an installed app, the Mac app, Site Review, and the small block in the desktop app) reads and writes it.
- **The desktop overlay uses the same Point key.** It reads `kit.pointKey` from that file every second. If the app in front shows a Telic page with its own Point button, and the page fills at least half of the window, the key turns on that page's Point mode (Mac). The key does nothing while you type in a field of that page. In every other app it points on the whole screen. To point on the whole screen in such an app too, use "Point on the screen" in the menu bar.
- **Keys from before 0.30 carry over.** A key set for one page before 0.30 joins the shared file the next time that page starts, unless the file already has one.
- **A browser tab cannot read files.** There, Settings use the browser's own storage, which may be kept apart for each artifact. Set the key in the plugin settings, so each new page starts with it.

## Choose the AI that does the work
Claude is the start choice. You can choose Codex, Gemini, or any AI that you [link](docs/link-an-agent.md). Open Settings and click the AI in the top row. **Check link** proves the link. Telic signs nobody in: you sign in to each AI in its own app. This works in your app, Site Review, the embedded block, and Telic Desktop for the Mac and for Windows.

![The page of the AI in Telic Desktop, in light and dark, with sample data: Gemini is linked and does the work. Three rows say what goes to Google: your notes and replies, the picture of the part, and a copy of one project. Claude checks each change](docs/images/desktop-choose-ai.png)

- **Another AI works in a copy.** Claude checks each change before it goes in. Your app, Site Review and the embedded block need Claude for this step.
- **In Telic Desktop you pick ONE project.** A folder with many projects is refused. With no Claude on the computer, a card asks you before a change goes in.
- **From Telic Desktop, this goes to the AI's company, on your own account:** your notes and replies (with the app, window, page address and text of the part), the picture of the part, and every file of the project's last commit.
- **From a page:** your notes and replies, and a copy of the page. Site Review sends every file of the site's last commit.
- **Do not use another AI on a project or a site with private client files, unless you want them to go to that company.**
- **A review page made before version 0.35.1:** use only Claude there, or make the page again. The older page tells Claude to run git in the folder where the other AI worked, and that is not safe.
- **Limits:** Gemini was tested in small test projects. Codex was not tested. On Windows, only a made-up AI was tested, not a real one, and a link must start an `.exe` file.

## Review a website
Use the same loop on a whole static website, not only on an app.

1. Run `/telic:site-review <served folder>`, or say "make a review page for my site".
2. The AI runs `scripts/site_review.py make`. It writes a review folder with `review.html`, a copy of the script, and `README.md`. Each `index.html` and each other `.html` file in the site becomes a page in the Page menu.
3. The AI runs `site_review.py check` (it must show PASS) and `site_review.py files` (the publish list), and publishes one private artifact: `review.html` as the page, and the site's files under `site/`.
4. You run `claude` once in the site's folder (to trust it; `make` prints the folder), install the artifact as an app, and allow full access. Then pick a page, point at parts, write a note, and click Send.
5. One worker named "<site name> change" works in the site's folder. It records each note in `changes.md`, edits in a git worktree, runs the site's checks, and deploys as the folder's docs say. With full access, the page reads the site from your Mac, so each change shows at once and no republish turns full access off.

![The Requests panel: six requests, each with a shape and a word for its state, and buttons to send the waiting ones or clear the finished ones](docs/images/notes-list.png)

![One request opened as a conversation: your words, the two answers from Claude, Done, and a field to reply](docs/images/request-talk.png)

When the worker needs a decision, it asks in the page and points at the part:

![The worker asks a question about a part, with two choices](docs/images/claude-asks.png)

<img src="docs/images/phone.png" width="260" alt="The same tools at phone width">

**Comment on the tool itself.** Click the wrench on the bar to switch from the page to the tool. Then point at a part of the tool (the bar, a button, the notes chip, the comment box) and write a tool note. Each note records the part, what was open, the window size, and the kit version. Tool notes stay in their own list. They never go to the site's worker and never change the tool while you use it. Click "Tool notes", then "Send to Claude": with full access the notes are saved to `kit-notes.md` in the review folder. If the kit folder is a git checkout (the kit author's copy), they also go to ONE worker named "telic kit change" there, started or messaged the same way as site notes; the list says "✔ Sent to the kit worker (started)" or "✖ Not sent" and why. An installed plugin copy has no `.git`: nothing starts, and the page offers "Copy as issue" and the issues address for the kit's authors. "Copy for Claude" copies them as text to paste into a Claude chat. Inside a popover, point at one control (a button, a switch, a slider); Shift-click or drag a frame to pick a group. Press Esc or click the wrench again to stop. Only the Site Review page has the wrench now.

![A tool note on the notes chip, with the wrench on](docs/images/tool-note.png)

**Look.** Open the gear to get the control panel, a compact inspector with one label column and one value column, in five sections: Text (size as one number with steppers, and Comment box text, 12 to 28 px, set only here; the app also has App zoom), Buttons (size and roundness sliders; switches for word labels, button outlines, and shadows), Color (Theme: Light, Dark, or Auto, with a real dark set of colors), Layout (spacing and bar height sliders), and Behavior (a switch for motion). The top row shows who does the work: click it to choose Claude, Codex, Gemini or another AI that you linked ([docs/link-an-agent.md](docs/link-an-agent.md)). Every control shows at once and is saved on this computer. The bar is one thin hairline strip of borderless icon buttons, true circles at every size: a selected button shows a soft tint and a dot under its icon. The Requests list has one line for each request, with a shape and a word for its state, and it opens as a conversation. Settings > Behavior also has Send after, Pop up replies (the card that opens when a reply comes), and Outlines (the outlines and numbers on the parts that have an open request). The panel changes only the kit's own tools, never your site or your app, and Reset look puts every control back. An older saved look still loads (an old Teal or Graphite theme becomes Light, an old Outline style becomes Button outlines On, any other style becomes Off). The app and Site Review have the same panel (0.17).

| | App | Website |
|---|---|---|
| What you comment on | The app itself | Copies of the site's pages, in a frame |
| Starts with | `/telic:new` | `/telic:site-review` |
| The worker asks | Yes | Yes, in the page, after you allow full access in that visit |
| What's new tour | Yes | No |
| A change goes live | One publish (artifact) or a merge (Mac app) | The site's own deploy; the page reads the change from your Mac |

Limits: the app template still publishes a new version for each change, and a new version asks for full access again, so after a change click the chip once to send the next notes. The website copy is static. Forms, spam checks, embeds, and server functions do not work in it. A site that renders its pages on a server is not a fit. Put the review folder outside the folder that you deploy.

## Every artifact gets the loop
A page you publish as a Claude artifact (a report, a doc, a one-off page) can carry a **minimized** feedback loop: one small, quiet circle in the corner. One click opens the bar (Point and comment, notes, Requests, Settings, Collapse). It remembers open or collapsed for each page.
- **The block.** `templates/embed/feedback-embed.html` is one self-contained block (one style, markup, one script, all under `#aflKit`). It never restyles the page. `python3 scripts/embed_feedback.py PAGE.html` puts it before `</body>` (or at the end of a fragment), and replaces an older block. `--check PAGE.html` exits 0 when the page has the current block or opted out. Another AI, such as Gemini or Codex, can make the changes: see [docs/link-an-agent.md](docs/link-an-agent.md).
- **How a note travels.** (a) If the page runs as an installed desktop app with full access, the note waits 15 s, the page writes `.kit/notes.json` in `~/telic/<page name>/` (or the folder in `<meta name="telic-dir" content="...">`), and ONE worker "<page title> page change" starts or is messaged. (b) Else, on an artifact that also declares `sample` and `artifact` (`{"comments": {}, "sample": {}, "artifact": {}}`), the **quick path** runs: the Point click opens the kit's box, and Send asks Haiku (on your own Claude account) for a small text or style edit to the page's stored source. The page checks the edit (at most 6 find-and-replace edits, each found once, no scripts, links, URLs or handlers, the kit block untouched) and publishes it; the page reloads with the change, usually within seconds. If Haiku says the ask is not small, or the edit fails a check, the button turns to Send to Claude, which opens Claude's comment box with your words copied. A quick change makes the live artifact newer than any local copy: a session must read the live artifact before it publishes the page again. Without `sample` and `artifact`, a Point click opens Claude's own comment box on that part. You write the note there and press **Send to Claude**. The note must go this way: a comment that the page's code posts does not count as your own send, so a Claude session that watches the artifact does not act on it. If the comment box does not open, the kit's box shows; its Send tries again and copies your words, so you can paste them. (c) Only if the page cannot open the comment box but has `sendToClaude`, the kit sends the notes itself, as in 0.24.2. (d) Else Send shows "✖ Cannot send here" and a Copy button.
- **The hook.** The plugin has a PostToolUse hook (`scripts/artifact_hook.py`). After `publish_files`, `publish_version`, or `edit_version` of an artifact (or a tool named `Artifact`), it checks the published page. If the page has no current block and did not opt out, it tells Claude, in plain words, to run `embed_feedback.py` on the page and publish the same artifact once more, declaring the comments capability as the feedback-controls skill says. If the page has the block or opted out, it prints nothing. It never blocks a publish. Pages made from an artifact type (a deck, a doc) cannot take raw HTML: the hook says so and skips them.
- **Replies.** On the desktop route, the block reads `.kit/threads/<note id>.json` (the files that the worker's `reply` tool writes) about every 6 s. When a note has a Claude message that you have not marked as read, a small window shows the last 3 messages. You can answer in it (Reply) or close it (Got it). A page that has its own reader sets `window.__afl_threads = false`, and the block then reads no thread and shows no window.
- **Opt out for one page:** put `<meta name="telic" content="off">` in its `<head>`. The hook and the script then leave it alone.
- **Turn the hook off for everyone:** disable the plugin, or remove the `PostToolUse` entry from `hooks/hooks.json` in your copy of the plugin. The block itself is only a page file: delete the text between the two `<!-- telic:embed v1 -->` comments to take it out of one page.
- **Check it:** `python3 scripts/embed_feedback.py --selftest`, `python3 scripts/artifact_hook.py --selftest`, `node scripts/embed_clicks.mjs` (each also has `--break`).

## Point at anything on your screen (Mac)
Telic Desktop is a small menu bar app that puts a see-through layer over your screens, so you can point at any app, not only a review page.

### Get the Mac app
**[Download Telic Desktop for the Mac](https://github.com/calebgrimes/telic/releases/latest/download/Telic-Desktop-mac.zip)** (macOS 14 or newer, Apple silicon and Intel)

**The download is still version 0.30.22.** It does not have the new Requests panel, the [choice of the AI](#choose-the-ai-that-does-the-work), or the other newer features. To get them, [build the app from the repo](#build-it-yourself). The text and pictures below are about the newer version, not the download.

The app takes your notes. An AI worker on your Mac answers them, so you also need Claude Code and the Telic plugin.

1. **Install the plugin.** See [Install](#install). The app finds it by itself.
2. **Give the notes a worker.** Open Claude Code in the folder that holds your project. Accept the trust question. Then type: `Add this folder as the "desktop" surface in ~/.config/telic/surfaces.json, as the Telic README says`. If you prefer to do it by hand, see [Set up the worker by hand](#set-up-the-worker-by-hand). Without this step the app keeps your notes, but no one answers them.
3. **Open the app.** Open the zip and move Telic Desktop to your Applications folder. Double-click it.
4. **Let it past the first-open block.** Apple has not checked (notarized) this app, so macOS stops it the first time. Click Done on the warning, not Move to Trash. Open System Settings > Privacy & Security, scroll down, and click Open Anyway next to Telic Desktop. If you do not want to do this, [build it yourself](#build-it-yourself): the source is all here.
5. **Turn on Accessibility.** Telic shows one card with a button that opens the right pane. Screen Recording is optional: it adds a picture of the part.
6. Press Option+C and click something.

### How it works
1. **Point.** Press the Point key (Option+C). Click a part of any app: a button, a window, a file on the desktop. Drag a frame to pick one whole area (a widget, a panel), with its picture and the names of the parts inside it. Hold Shift to add more parts; each one gets a number. Shift-click a picked part, or its ✕ in the comment box, to take it out.
2. **Write.** Type what should change and press Command+Return. The note waits 20 seconds in the Requests panel, so you can make several notes in one pass, edit them, or send now: all of them, or only the ones you pick.
![Claude answers on a card next to the button it is changing](docs/images/desktop-answer-light.gif)

3. **The worker answers at the part.** The note goes to the AI worker for that app. Its answer comes back on a card next to the part: what it will do (working), a question with choices (asks), or what changed (done). Reply on the card, type an answer, or dictate one. If the app is closed when the answer comes, the answer waits: the menu bar icon shows a count, and Requests > For you lists it. Every request keeps its conversation there, also after you clear it.

![The whole loop in dark mode: point, write, wait, Claude answers at the button, done](docs/images/desktop-loop-dark.gif)

Every panel, in light and in dark:

![Telic Desktop in light mode: the Requests panel, one request opened as a conversation with two choices, the comment box with three numbered parts, three answer cards, and Settings](docs/images/desktop-light.png)

![The same panels in dark mode](docs/images/desktop-dark.png)

**Choose what Telic sees, app by app (0.30.19).** Each app gets one of four levels. Each level adds to the one before it.

| Level | What goes with your note |
|---|---|
| ⊘ Off | Nothing: Telic cannot point at the app |
| ◔ Name only | The part's name |
| ◑ Name and text | The name and a short piece of the part's text |
| ● Full | The name, the text and a picture of the part (the default) |

Set them in Settings > Apps: "Other apps" is the level for every app with no rule, and "Add app" gives one open app its own level. The menu bar menu also shows the app in front with its level, one click to change. The Picture and Text switches still turn those off for every app. `TelicDesktop --access-check` runs the real pick code at each level and prints PASS or FAIL.

![Settings > Apps in light and dark: Other apps at Full, Mail at Off, Notes at Name only](docs/images/desktop-apps.png)

**The look (0.30.18).** Every panel uses one look, a frosted surface with the Mac's own blur, in light or dark. Settings > Appearance picks System, Light or Dark. Telic draws its own icon set. Each state has its own shape and a word beside it, so color is never the only signal (blue for good, orange for needs you). Hover over any control, icon, row or menu item to see what it does.

![The Telic icon set: waiting, working, asks, done, no picture, point, send, cancel, delete, edit, reply, dictate, settings, notes, back, next, pause](docs/images/desktop-icons.svg)

The icons are path data in [`templates/desktop/icons.json`](templates/desktop/icons.json) (a 24-point grid), so every Telic surface can draw the same set.

| Spec | Telic Desktop for the Mac |
|---|---|
| Version | 0.36.1 when you build it from the repo. The download is 0.30.22: it has none of the newer features (no new Requests panel, no choice of the AI) |
| Runs on | macOS 14 (Sonoma) or newer, Apple silicon and Intel. The Intel part was tested only through Rosetta on an Apple silicon Mac |
| Signature | Signed with the project's own key, not notarized by Apple. macOS blocks the first open |
| Size | About 6 MB, one menu bar app, no Dock icon |
| Built with | Swift, SwiftUI and AppKit. Command Line Tools are enough; no Xcode |
| Permissions | Accessibility (required). Screen Recording (optional: a picture of the part). The app never asks by itself; it shows one card that names the pane. Per app: Off, Name only, Name and text, or Full |
| Point key | Option+C by default. Ctrl, Alt or Cmd with a letter or digit, or F1 to F12. The same key as the Point key in every Telic page |
| Send after | Normal (20 s, or `debounce_seconds` in the app's `settings.json`), 5, 15, 30 or 60 s, or only when you press Send. The same choice as in every Telic page |
| Settings | Point key, Send after, Pop up replies, picture, text excerpt, Appearance (System, Light, Dark), who does the work (Claude or a linked AI, with one project), card text size, dictation app (Superwhisper or Wispr Flow) and its key, a level for each app |
| Network | No listener, no telemetry. The app rings the worker with `python3 mcp/server.py --wake`. If you choose another AI, your notes, the picture of the part and a copy of the project go to its company |
| Tests | `swift test`: 115 tests (geometry, AX paths, routes, the Point key, the wait, the store, the rules of the Requests panel, the icon path reader, the app levels) |

### Set up the worker by hand
Write `~/.config/telic/surfaces.json`. Set `project` to the folder where the worker works. If the file exists, add only the `desktop` entry to its list.

```json
{
  "surfaces": [
    { "id": "desktop", "name": "Desktop", "adapter": "desktop", "agent": "claude",
      "worker": "Desktop change", "model": "sonnet", "project": "~/code/my-project" }
  ]
}
```

Run `claude` once in that folder and accept the trust question. The app also needs a working `python3`. If the Mac has none, `xcode-select --install` adds it.

### Build it yourself
- **Build it:** `cd templates/desktop/mac && swift build`. `scripts/make-app.sh` makes `.build/Telic Desktop.app`. It installs nothing and adds no login item. Run `scripts/make-signing-key.sh` once per Mac, so a rebuild keeps the permission switches.
- **Routes:** `~/.config/telic/desktop/routes.json` says which app goes to which surface (by bundle id, window title or localhost port). An app with no route goes to the surface `desktop`. Add a surface with adapter `desktop` to `~/.config/telic/surfaces.json` (see `mcp/surfaces.example.json`).
- **Pictures for a review:** `TelicDesktop --panels-png DIR` draws every panel in light and dark, with sample data and no permission.
- **Windows:** a Windows build exists. See [templates/desktop/windows/README.md](templates/desktop/windows/README.md). In `templates/desktop/windows`, run `build.cmd`. It writes `build\TelicDesktop.exe`. It has the Requests panel of the Mac build and the screen to choose the AI. Limits: it does not have the levels for each app or the Point key that turns on an app's own picker. The automatic start of the AI worker is not proven on Windows (see "Known gaps" in the Windows README). The design is in `protocol/desktop.md` (UI Automation and a topmost layered window).
- **Check it:** `cd templates/desktop/mac && swift test`, `python3 mcp/selftest.py`, `python3 mcp/other_selftest.py`, `python3 protocol/conformance.py protocol/examples/desktop`.

## Artifact or Mac app?
| | Artifact | Mac app |
|---|---|---|
| What it is | A Claude artifact (today's first surface). You pick "Install as app" in the Claude desktop app | A Mac app of its own, made with Electron |
| A change goes live | With one publish to the same artifact link | When the worker merges it: the window reloads by itself |
| Pick it when | You want the simplest path | The app needs the **mic or the camera**, it must run **without claude.ai**, or you want a **native window** of its own |
| Extras | Artifact comments go to the worker | The worker can see and point at the running app (`tools/app_drive.py`); your own Claude can connect to the app (Connect Claude, optional) |

## What is inside
| Part | What it does |
|---|---|
| Skill `new-artifact-app` | Builds a new app with the feedback loop. Asks for the target (Claude artifact app or Mac app), interviews you, scaffolds the app folder, checks it, and publishes it or starts the Mac app |
| Skill `feedback-controls` | Adds or repairs the feedback loop in an app that already exists, adds the 0.2 parts to a 0.1 app, or turns an artifact app into a Mac app |
| Skill `app-change-worker` | The steps the change worker follows for each request: ask in the app with `tools/ask.py`, point with `tools/app_drive.py`, add a What's new item with a demo, check, and make the change live |
| Skill `verify-artifact-app` | Page and file checks (each proven to fail on a broken copy), preview screenshots in light and dark, click tests, and the real Mac app with a temp HOME |
| Command `/telic:start` | The front door: with nothing after it, shows where things stand in this folder; with a wish, sends it to the right skill |
| Command `/telic:new` | Starts `new-artifact-app` |
| Command `/telic:feedback` | Starts `feedback-controls` |
| `templates/index.html` | The starter page: feedback controls, the asks card, the pointer arrow (`#claude-cursor`), the What's new tour (fixed nav bar, blue ring, demos, Show it, catch-up list, Guide, reduced motion), and the Connect Claude panel |
| `templates/tools/` | `ask.py` (questions in the app), `app_drive.py` (Mac app: shot, eval, click, mark, cursor), `mcp_server.py` (Mac app, optional: Connect Claude) |
| `templates/electron/` | The Mac app shell: a frameless window with its own close, minimize, and full-screen buttons, a `window.claude` desktop shim, live reload, a debug port on 127.0.0.1, and `npm run package` |
| `templates/qa/` | A fake desktop layer, a preview, click tests, and `mac_app.py` (the real Mac app, end to end) |
| Agent marks | The point button shows the mark of the AI that does the work: a plain shape with two letters, not the logo of the company. |
| Skill `site-review` | Makes a Site Review artifact for a static website: asks for the folders and excludes, runs `site_review.py`, publishes once, and hands over |
| Command `/telic:site-review` | Starts `site-review` |
| `templates/site-review/review.html` | The Site Review page: the Page menu, a same-origin frame that rewrites root links to `site/`, Point and comment with drag and group select and numbered pins, the waiting notes with Send, Claude asks, and Requests as a ticket queue |
| `scripts/site_review.py` | `make` (fill the page from a site folder, copy `ask.py`, print the trust step), `check` (every page has its file), `files` (the publish list, never `changes.md`), and `--selftest` |
| `scripts/site_clicks.mjs` | Click tests for the Site Review page in headless Google Chrome, and `--break` to prove they can fail |
| `templates/blender/`, `scripts/blender_check.py` | The Blender add-on (the sensor of the `blender` surface), its README, and its headless check |
| `scripts/doorbell.py`, `scripts/doorbell-install.sh` | The doorbell for screens that cannot run an AI worker (see Doorbell), its `--selftest` and `--break`, and its launchd install |
| `mcp/server.py`, `mcp/adapters/`, `.mcp.json` | The MCP server: the worker's tools for any AI and any surface (see The MCP server), its `selftest.py` and `--break` |
| Skill `intent` | The scope system: the root `intent.md`, and `intent/<date>-<name>/` with `intent.md`, `spec.md`, and `plan.md` for a big change. The worker's scope check follows it |
| `scripts/intents.py` | The intent board: lists and checks the `intent.md` files of a project; `--selftest` |
| `templates/embed/feedback-embed.html` | The minimized feedback loop for any artifact page: one block, all under `#aflKit`, one small circle until one click opens the bar (see Every artifact gets the loop) |
| `scripts/embed_feedback.py` | Puts the block into a page, replaces an older block, honors the opt-out meta; `--check`, `--selftest`, `--break` |
| `scripts/artifact_hook.py`, `hooks/hooks.json` | The PostToolUse hook that reminds Claude to add the block after an artifact publish; `--selftest`, `--break` |
| `scripts/embed_clicks.mjs` | Click tests for the block in headless Google Chrome, and `--break`; `SHOTS=<folder>` saves screenshots |
| `scripts/scaffold.py` | Copies the templates into a new folder: `--target artifact` or `--target mac`, and `--connect` for Connect Claude |

Each app you make has:
- `intent.md`: the app's scope: purpose, audience, in scope, out of scope, constraints, how we will know it works, and a change log.
- `changes.md`: the change ledger. Every request is a row. The app's Requests button shows it.
- `verify.py --selftest`: page checks, each proven to fail on a broken page. Done means 0 FAIL.
- `qa/`: a fake desktop layer, so the app runs in headless Chrome for screenshots and click tests.
- `tools/ask.py`: the worker's way to ask you a question inside the app.

## Doorbell (for screens that cannot run the AI)
Some screens cannot run an AI worker: a TV, a kiosk, a wall tablet. The doorbell lets such a screen start or wake its change worker on your Mac by itself, with no timer and no person in the chat.

**How it works.** `scripts/doorbell.py` is a small listener on your Mac. When a note on the screen is ready, the screen sends one short request ("ring"). The doorbell then does one of two things:
- If the screen's worker runs, it types one line into it: "N new notes are waiting on <screen>. Collect them as your brief says." It uses `claude attach`, like the review page.
- If no worker runs, it starts one with `claude --bg -n "<worker name>"` in the project folder.

The notes stay on the screen. The worker collects them in the way the project's docs say.

**Memory between workers.** Each worker reads a state file first (default `<project>/.kit/worker-state.md`). Before it stops, it writes the file again in 30 lines or fewer: what it did, what is open, the person's decisions, and the last note ids. The next worker starts from there.

**Config.** Write `~/.config/telic/doorbell.json` and make it private (`chmod 600`):

```json
{
  "port": 8787,
  "bind": "0.0.0.0",
  "surfaces": [
    {
      "name": "Living room TV",
      "worker": "Living room TV change",
      "project": "~/code/tv-home",
      "allow": ["192.168.1.50"],
      "token": "<long random text>",
      "brief_file": "docs/worker-brief.md",
      "state": "~/code/tv-home/.kit/worker-state.md"
    }
  ]
}
```

- `brief` (text) or `brief_file` (a path in the project folder) tells the worker how to collect and handle the notes. The doorbell always adds the state-file rules.
- `state` is optional.
- `model` is optional: the model a NEW worker starts on (for example `"opus"`), passed as `claude --model`. Without it the worker starts on your default model. A worker that already runs keeps its model.
- Make a token with `python3 -c "import secrets; print(secrets.token_urlsafe(32))"`. Give the same token to the screen.

**Approve a screen (`"pair": true`).** Use this for a screen you can put your own code on, such as a TV app. It needs no `token` and no `allow`, and it still works when your router gives the screen or the Mac a new address.
1. Put `"pair": true` on the surface. Then restart the doorbell, because it reads the config only at its start (Mac: `launchctl kickstart -k gui/$(id -u)/com.telic.doorbell`). The screen makes a device id and a 6-digit code, shows the code, and sends `POST /knock` with `{"surface"}`. The Mac shows a notification. Nothing else happens.
2. Get the device id and the code from the screen in a way you trust (for a Fire TV: `adb`). Approve only if the code on the screen is the same.
3. Run `python3 scripts/doorbell.py --pair "<surface>" <device id>`. It prints a new key. Give the key to the screen in the same trusted way. `--unpair "<surface>"` takes the approval back at once.
4. To ring, the screen sends `POST /hello` with `{"surface", "device", "n1"}` (`n1` is 32 random hex digits). The answer is `{"n2", "proof"}`. The proof is HMAC-SHA256 with the key over `computer|n1|n2`. If it is wrong, the screen stops: that is not your computer.
5. Then it sends `POST /ring` with `{"surface", "device", "count", "n2", "sig"}`, where `sig` is the HMAC over `screen|n2|count`. Each `n2` works one time, for 30 seconds. The answer is 202 with `{"ok", "proof"}`. This proof is the HMAC over `taken|n2`. If it is missing or wrong, your computer did not take the ring: a device in the middle can pass on step 4. Try the next address.

To find the Mac after an address change, the screen can try each address on its own network with step 4. The keys are in `doorbell-paired.json` beside the config, and only you can read it.

**The ring with a token.** A surface without `pair` sends:

```
POST http://<mac address>:8787/ring
Authorization: Bearer <token>
Content-Type: application/json

{"surface": "Living room TV", "count": 2}
```

`GET /health` answers `{"ok": true, "version": "..."}` with no token, for a quick check.

**Install on Windows.** Put the doorbell config in `%USERPROFILE%\.config\telic\doorbell.json` (set `"log"`, for example `"~/.config/telic/doorbell.log"`). Make a shortcut in the Startup folder (`shell:startup`) to `pythonw.exe -X utf8 "<kit>\scripts\doorbell.py"`, and start it once by hand. The worker runs in the background with no one to answer prompts, so give its project folder a `.claude/settings.json` that allows the Telic tools and the tools the worker needs (for Blender: `mcp__blender__execute_blender_code`, `look`, `get_scene_info`), and denies paid tools.

**Install.** Run `sh scripts/doorbell-install.sh` from the kit folder you keep. It writes the launchd agent `~/Library/LaunchAgents/com.telic.doorbell.plist` (it starts at login and starts again if it stops). It prints the `launchctl bootstrap` command. If a doorbell from before the rename (`com.artifact-app-kit.doorbell`) is there, it also prints the command that stops it, so two doorbells do not fight for one port. Run that command yourself. `--python <path>` picks another Python 3. `--uninstall` prints the stop command and removes the file. Run `python3 scripts/doorbell.py --selftest` to check it with a fake `claude`.

**Security.**
- Use it on your home network only. Do not forward the port on your router.
- Best: approve the screen (`"pair": true`). The key never goes over the network with a ring. The step that gives the key to the screen must be private: `adb` over Wi-Fi is not encrypted, so do it on your home network only.
- Without that, each screen has its own token. A wrong token gets 403.
- Each screen with a token has an allow list of IP addresses. A ring from another address gets 403, even with the right token. An unknown screen gets 403 too.
- The doorbell never runs text from a ring. The message to the worker is made from the config and a number only. The note text stays on the screen until the worker collects it.
- At most one action per screen in 30 seconds. More rings in that time are merged into one action at the end of the 30 seconds.
- If the worker waits on a question, the doorbell types nothing (Enter could answer the question). It writes "held" in the log.
- The token is in the screen's app too. Anyone with that app file and a place on your network can ring. A ring can only start or wake the named worker.

**The log.** `~/Library/Logs/telic/doorbell.log` has one line for each ring and each action: the time, the address, the screen, and what happened (started, sent, held, 403, error). It has no note text and no token.

**Limits.** The Mac must be awake to hear a ring. For a surface with a token, give the Mac and the screen fixed addresses in your router, or update the config when they change. The macOS firewall can ask once to let Python take connections. A new worker has the normal permission mode, so it can stop at its first permission question until you answer it.

## Requirements
Both targets:
- An AI agent on the same computer to run the worker. Claude Code (the `claude` command) is the default. Your app, Site Review, the embedded block and Telic Desktop for the Mac can also start another AI that you linked ([docs/link-an-agent.md](docs/link-an-agent.md)). Claude Code then checks each change and puts it in. Telic Desktop can also work with no Claude Code: it asks you before a change goes in.
- `python3` and `node` 22 or newer for the checks. Google Chrome for screenshots.
- Before the first change, run `claude` once in the app's folder and accept the trust question. Otherwise Claude Code refuses to start the worker there ("Workspace not trusted").
- macOS first. The starter app runs its commands through `/bin/zsh`, so it does not work on Windows as is. On Windows, the MCP server, the Blender add-on, and the doorbell work (0.27.2; see Doorbell > Install on Windows), and `python3` must be a real Python (not the Microsoft Store alias). Telic Desktop also has a Windows build, with limits (see below).

Artifact:
- The Claude desktop app, with "Install as app" for artifacts.
- Each person publishes their own copy of their app. The "full access" permission works only on an artifact from the person's own organization.

Telic Desktop (the screen overlay):
- Mac: macOS 14 or newer, `python3`, Claude Code, and the Telic plugin. An app that you build from the repo can also use another AI with no Claude Code. You need the Xcode Command Line Tools only to build the app yourself.
- Windows: Windows 10 or 11, and Python 3.9 or newer on the PATH. Build it with the C# compiler that ships with Windows. See the [Windows build](templates/desktop/windows/README.md) and its limits.

Mac app:
- `npm`. `npm install` fetches Electron (about 250 MB) from the npm registry. The versions are pinned exactly: `electron` 45.5.0 and `@electron/packager` 20.3.1.
- Apple silicon for `npm run package` (it builds an arm64 app, signed ad hoc).
- Python with Playwright (`pip install playwright`) for `tools/app_drive.py` and `qa/mac_app.py`. `tools/ask.py` and `tools/mcp_server.py` need only `python3`.

## What the kit runs, reads, and sends
- **The plugin itself** runs only local commands: `python3 scripts/scaffold.py` (copies the templates into a folder you name), `git` in your app's folder, and the checks below. It sends nothing anywhere.
- **The artifact publish** is the one send for an artifact app: Claude publishes your app's `index.html` as an artifact on your own Claude account, with the `desktop` and `comments` capabilities. It happens only when you ask for it.
- **A Site Review publish** sends a copy of every file in the site's served folder, except dotfiles, `.git`, `node_modules`, `__pycache__`, and the `--exclude` globs, to your own Claude account as one private artifact, with the `desktop` capability. It happens only when you ask for it. The page runs the same `claude` commands as an app, in the site's folder, reads `changes.md` there, and reads and answers questions in the review folder's `ask/`. `changes.md` is never in the publish list.
- **The Mac app install**: `npm install` in `electron/` downloads Electron and the packager from the npm registry. A Mac app publishes nothing.
- **The artifact hook** (`scripts/artifact_hook.py`) runs after each artifact publish tool call. It reads the published page (the file you published, or the content in the call), makes no network call, writes nothing, and prints at most one message to Claude.
- **The embedded block** in a page runs, only on the desktop route, the same commands as your app (below), in `~/telic/<page name>/`. On the comments route it opens Claude's own comment box (`openComposer`, see above). It keeps its state in the page's own `localStorage`. Settings > who does the work reads the linked AIs from `~/.telic/agents.json` ([docs/link-an-agent.md](docs/link-an-agent.md)). It signs nobody in, and it reads no password, key or account. Check link starts that AI one time with a small test. If you choose another AI than Claude, the page starts its command in `~/telic/<page name>/` on a copy of the page, so your notes and the page go to the maker of that AI, on your own account. Claude then checks the change and publishes it.
- **Your app** runs, through `/bin/zsh -lc`, the `claude` command: `claude agents --json` (to find its change worker), `claude --bg -n "<App name> change" "<brief>"` (to start the worker in the app's folder), `claude attach <id>` (to type a new batch into that worker), and, once for each batch, `claude -p --model haiku --tools "" --no-session-persistence --strict-mcp-config --setting-sources "" "<prompt>"` (the quick step: the notes' text and the plain names of what they point at go to Claude, on your own account, with no tools). If you choose another AI than Claude, the page starts its command from `~/.telic/agents.json` in `~/telic/ai-work/<app or site>/`, on a copy of the app's page (Site Review: a git worktree of the site's last commit), so your notes and that copy go to the maker of that AI, on your own account. Claude then checks the change and puts it in. Check link starts that AI one time with a small test. The page signs nobody in, and it reads no password, key or account. It reads `changes.md`, the `ask/` folder, and your app's own data files in the app's folder, and `~/.claude/sessions/<pid>.json` (to see if the worker waits on a question). It writes your answers into `ask/`. The starter page loads no external script or font.
- **Telic Desktop for the Mac** rings `mcp/server.py --wake` after each send. If you choose another AI than Claude in Settings, it starts that AI's command from `~/.telic/agents.json` on a copy of the one project that you picked. Your note, its picture, your replies, the app, window, page address and text of the part, and every file of the project's last commit go to the maker of that AI, on your own account there.
- **The Mac app** also opens a debug port on 127.0.0.1 (for `tools/app_drive.py`), and, with Connect Claude, a second local port with a token in `.connect.json`. Neither listens on the network.
- **The doorbell** (only if you install it) listens on the port in its config, on your network. A ring runs `claude agents --json`, then `claude attach <id>` or `claude --bg -n "<worker name>" "<brief>"` in the project folder. It writes `~/Library/Logs/telic/doorbell.log`. It sends nothing out.
- **The MCP server** (`mcp/server.py`) runs only when an AI client starts it, over stdio, with no port. It reads the surfaces config, and it reads and writes `changes.md`, the `ask/` folder, and the state file of each surface there. The TV adapter runs `python3 <project>/tools/tv_notes.py`. `wake` runs the same `claude` commands as the doorbell. It sends nothing out by itself. If you picked another AI in Telic Desktop, it starts that AI.
- **The update check** (a SessionStart hook, `scripts/update_check.py`) sends one GET for the public `plugin.json` on GitHub, at most once a day, with a 3 s timeout. It sends no id and no user data. It prints one line if a newer version exists. Turn it off with `TELIC_NO_UPDATE_CHECK=1`.
- **The checks** run `node`, `python3`, and headless Google Chrome on a local debugging port, with a fake desktop layer. They start no real worker and read no real data. `verify.py` also runs `claude agents --json` once, read only. `qa/mac_app.py` starts the Mac app with a temp HOME and a stub `claude`.
- **The change worker** (Claude Code) edits your app's folder in a git worktree, runs the checks, and publishes the page to the same artifact link (artifact only).

## Safety
- **The app gets full access to your computer.** With it, the app can read and change files and run commands. Nothing asks you again before each command. Read what the app runs (the feedback code is short and marked) before you click Allow.
- **Notes send by themselves.** 15 seconds after your last note, the app sends the notes and starts or reuses the worker with no second click. Open Requests (click the chip) to stop the wait, edit, or delete. A failed send is not tried again by itself.
- **The change worker edits your app.** It works in a git worktree and commits each change, so you can see and undo every change with git.
- **Never let an AI click a permission dialog.** You click Allow yourself. The skills tell the AI never to click Allow, Install, or Don't Allow for you.
- **Keep private data out of the page.** The page is the app's code. The app reads your data from your computer when it runs. Sample data for previews must be invented. Questions and answers in `ask/` stay on your computer (git ignores the folder).
- **One worker at a time.** The app reuses one worker by name, so two workers do not edit the page at once.
- **Mac app debug port.** While the Mac app runs, any program on your computer can use its debug port (127.0.0.1 only) to drive the app. Start the app with `APP_DEBUG_PORT=off` to close it.
- **Connect Claude is off until you add it, and read-only until you allow changes.** The channel listens on 127.0.0.1 only, on a random port, with a random token in a file only you can read (mode 600). A wrong token or a call from a web page is refused. "Allow changes" starts off. The app never edits a Claude config file.
- **A Site Review publish copies the site's files.** Read the `site_review.py files` list before the first publish, and exclude drafts and private files. The page asks for full access, like an app.
- **The doorbell listens on your network.** It is off until you install it. A ring needs your approval of the screen (or the screen's token and an allowed address), and it never runs text from the ring. See Doorbell.
- **A tour demo presses nothing.** The arrow only moves and shows a ripple; it cannot change your data.

## FAQ
**Does my data go to the artifact?** No. The page holds only code. It reads files on your computer at run time.

**Why does the artifact app ask for permission again after a change?** Each new published version asks once more. That is why a worker batches changes into one publish. A Mac app does not ask again.

**Where do my comments go?** To one background worker session (Claude Code) named "<App name> change". See it with `claude agents`. Talk to it with `claude attach <id>`. If you [chose another AI](#choose-the-ai-that-does-the-work), they go to that AI.

**Where do the worker's questions come from?** The worker runs `python3 tools/ask.py ask "…" --point "#part" --wait 540`. It writes one file in `ask/`, and the app shows it within a second. Your answer goes into the same file.

**A send says "Workspace not trusted".** Run `claude` once in the app's folder and accept the question. Then send again.

**The worker waits on a question and my note did not go.** The app does not type into a worker that waits on a terminal question, because Enter would pick an answer. Your note stays in the list ("✖ 1 note not sent"). Answer the question with `claude attach <id>`, then click the chip and Send. Workers that follow the kit ask in the app instead, so this is rare.

**How do I see a tour again?** ⚙ › What's new. It lists what you have not seen, and it can replay the newest version. ? opens the Guide.

**Can other people use my app?** They can open your artifact, but full access works only inside your own organization. People outside it should install this plugin and make their own app.

**Can I test without installing?** Yes. `python3 qa/build_preview.py` builds `qa/preview.html` with a fake desktop layer. `node qa/desk.mjs shot=/tmp/app.png` takes a screenshot.

## Forks and updates
1. **Get new versions.** Auto-update is off by default for plugin marketplaces. Turn it on once: `/plugin` > Marketplaces > select `telic` > enable auto-update.
2. **Or update by hand.** Run `/plugin marketplace update telic`, then `/reload-plugins`.
3. **You will see it.** A new version shows "Plugin updated ... Run /reload-plugins". You see a new version only when the `version` in `plugin.json` changes.

The kit also checks once a day, at session start, if a newer version exists (see the line in "What the kit runs, reads, and sends"). Opt out with `TELIC_NO_UPDATE_CHECK=1`.

If you fork the kit and change it, the owner's weekly fork watch (`scripts/forks.py`, run by `.github/workflows/fork-watch.yml`) finds your commits. Good changes may come back into the kit with credit to you. A pull request is still the fastest way.

## Moved from ai-feedback-loops
If you installed the plugin as `ai-feedback-loops`, remove it and install it again under the new name. In Claude Code:

```
/plugin uninstall ai-feedback-loops@ai-feedback-loops
/plugin marketplace remove ai-feedback-loops
/plugin marketplace add calebgrimes/telic
/plugin install telic@telic
```

What still works with no change:
- Pages that have the embed block under the old name. The kit sees the old block and the old opt-out meta, and it does not add a second block.
- Notes in `~/ai-feedback-loops/<page>/`. A page uses that folder if it is there. New pages use `~/telic/<page>/`.
- Config in `~/.config/ai-feedback-loops/` or `~/.config/artifact-app-kit/`. The newest folder that exists wins. New installs use `~/.config/telic/`.

What needs a step:
- The doorbell. Run `sh scripts/doorbell-install.sh` again, then run the commands it prints.
- The Blender add-on. Its file is now `telic.py`. In Blender, turn off and remove "AI Feedback Loops", then install `templates/blender/telic.py`. Type the doorbell settings into its preferences again.
- The MCP server name is now `telic`. If you added it by hand, remove `ai-feedback-loops` and add `telic` (see [mcp/README.md](mcp/README.md)).

## For people who change the kit
- Check the plugin: `claude plugin validate .`
- Check for personal data before you publish: search the files for your own names, paths, and links.
- Test the templates with a dry run: `python3 scripts/scaffold.py --name "Test App" --dir /tmp/test-app`, then `python3 /tmp/test-app/verify.py --selftest` and `node /tmp/test-app/qa/clicks.mjs`.
- Test the fork watch and the update check: `python3 scripts/forks.py --selftest` and `python3 scripts/update_check.py --selftest` (each also with `--break`).
- Test the intent board: `python3 scripts/intents.py --selftest`.
- Test the embed: `python3 scripts/embed_feedback.py --selftest`, `python3 scripts/artifact_hook.py --selftest`, and `node scripts/embed_clicks.mjs` (each also with `--break`). When you change `templates/embed/feedback-embed.html`, change its marker version (`v1`) so old pages upgrade.
- Test the Site Review: `python3 scripts/site_review.py --selftest`. It builds a fake site, checks it, then breaks it and expects each check to fail. Then `node scripts/site_clicks.mjs` (click tests in headless Google Chrome, 0 FAIL) and `node scripts/site_clicks.mjs --break` (one run for each feature, with that feature broken; each must fail its check; set `BREAK_FROM` and `BREAK_TO` to run a slice). The ticket queue is one block of code that the app page and Site Review share (`ticket queue: start` to `end`): change both. Its checks are in `templates/qa/queue_steps.mjs`; both suites run them, and `ONLY=q` (app) or `ONLY=7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,22,23,24,25` (Site Review) runs only those. The same look checks have a `node templates/qa/clicks.mjs --break` for the app (six runs).
- Test the Mac target: `python3 scripts/scaffold.py --name "Test Mac" --dir /tmp/test-mac --target mac --connect`, then `npm install --prefix /tmp/test-mac/electron`, `node /tmp/test-mac/electron/node_modules/electron/install.js`, and `python3 /tmp/test-mac/qa/mac_app.py`.
