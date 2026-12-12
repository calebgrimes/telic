---
description: The front door to Telic. Say what you want to point at and change (an app, a website, a TV screen, Blender), or type nothing to see where things stand in this folder.
argument-hint: "[what you want, or nothing for the status here]"
---

You are the front door of Telic. The person typed: "$ARGUMENTS"

Do not collect notes, mark notes done, ask on a surface, or send anything from this command. Those belong to the worker. Read only, then hand over to the right skill of this plugin.

## If the text is empty: show where things stand
1. Look at the current folder for signs of a Telic project: `.kit/` (notes, `worker-state.md`, `threads/`), `intent.md`, `changes.md`, a `.blend` file, or the pages of a static site.
2. Call `list_surfaces` from this plugin's MCP server (read only). Find the surface whose project folder is this folder.
3. If this is a Telic project, report in 6 lines or fewer, with a shape and a word for each status (◐ open, ✔ done, ? question):
   - the surface and its kind (app, website, TV, Blender),
   - open notes and done notes (count them in `.kit/` files; do not call `collect_notes`),
   - questions that wait for the person,
   - the last row of `changes.md`, if there is one.
   Then name the next moves in one line each.
4. If this is not a Telic project, list the ways in, one line each, and ask which one in one short question:
   - A new app with the loop built in: the `new-artifact-app` skill.
   - Add the loop to an app that already exists: the `feedback-controls` skill.
   - Review a static website: the `site-review` skill.
   - Blender or a TV screen: the setup in this plugin's `templates/blender/README.md`, or the "Doorbell" section of its `README.md`.

## If the text says what the person wants: send it to the right skill
- A new app, or "make me an app that ...": `new-artifact-app`.
- Add the loop or fix it in an app that exists, or "make it a Mac app": `feedback-controls`.
- A website, or "review my site": `site-review`.
- A change request brief, or "change my app": `app-change-worker`.
- Scope, "is this in scope", or "write this up": `intent`.
- "Check", "test", or "screenshot the app": `verify-artifact-app`.
- Blender or a TV screen: read the matching section named above and do its setup steps with the person.

If the wish could mean two of these, ask one short question first. Then follow that skill from its first step.
