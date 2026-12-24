# Link an AI agent to Telic

Give the text below to your AI agent, on the computer where you use Telic. In Telic, **Settings > the AI at the top > Copy instructions** copies the same text.

Telic signs nobody in. You sign in to your AI in its own app. Telic keeps only the command that starts it.

```text
Link an AI agent to Telic on this computer. Link yourself, or the AI that the person names.

A person points at a part of a page with Telic and leaves a note. Telic then starts an AI agent with a command, and the agent makes the change. Set up the link, so that Telic can start this AI.

1. Find the command line tool of this AI, and its full path. If it is not installed, or if it is signed out, tell the person what to do and stop. Do not write a password, a key or a token in any file.
2. Find the command that does one task and then ends, with no person there to answer. Read the help text of the tool. Do not guess. The command must be able to change files in the folder where it starts. Do not use an option that skips all permission checks.
   This works for Gemini: ["<full path of agy>", "-p", "{brief}", "--mode", "accept-edits"]
   Not tested, for Codex: ["<full path of codex>", "exec", "--skip-git-repo-check", "--sandbox", "workspace-write", "{brief}"]
3. Open the file ~/.telic/agents.json, or make it. Keep the entries that are there. Add the entry of this AI:
   {"<id>": {"name": "<name of the AI>", "start": ["<full path of the tool>", "<option>", "{brief}"]}}
   The id has only small letters, digits and hyphens: codex for Codex, gemini for Gemini. Telic puts the task in the place of {brief}. Each option is its own item in the list.
   On Windows, use the .exe file of the tool, never a .cmd or .bat file. Write each backslash in the path two times, and save the file as UTF-8 with no BOM.
4. Test it. Make an empty folder, and run the command there with this task: Write the file test.txt with the word telic. Look at the file, then remove the folder.
5. Tell the person: "The link is ready. In Telic, open Settings, click the AI at the top, click the name of the new AI, and click Check link."
```

## What Telic does with the link
- **Check link** runs the command one time with a small test. The agent must write a word that only this check knows. The result is in `~/.telic/agent-checks.json`. If the command changes, Telic asks for a new check.
- You pick the AI for each page. Claude is the default, and its link is built in.
- Another AI always works in a copy, never in the live page or folder. Claude then checks the change and puts it in.
  - A page with the embed block: a copy of the page in `~/telic/<page name>/page.html`. Claude publishes it, because only Claude can publish a Claude artifact.
  - An app: a copy of its `index.html` in `~/telic/ai-work/app-<name>/`.
  - Site Review: a git worktree of the site's last commit in `~/telic/ai-work/site-<name>/files`. The AI can read every file of that commit. A site whose files are not in a git commit keeps Claude.
- A page with its own worker, such as a game with its own app, uses only Claude.
  - Telic Desktop: you pick one project, and the AI gets a git worktree of its last commit in `~/telic/ai-work/desktop-<surface>/`. A folder that is not the top of one git project is refused, so a folder with many projects cannot go out. The AI also gets the note, its picture and the replies. With no Claude on the computer, a card asks you before a change goes in. The Mac app has the screen; the Windows app does not have it yet.
- For the MCP server, see `agent.start` in [mcp/README.md](../mcp/README.md).
