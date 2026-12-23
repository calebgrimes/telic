"""Scaffold a new app folder from the Telic templates.

Usage:
  python3 scaffold.py --name "Reading List" --dir ~/apps/reading-list [--target artifact|mac] [--connect] \
      --purpose "One line on why the app exists." --users "Who uses it." --data "What data it shows." [--point-key Alt+C]

--target artifact (the default): one Claude artifact that the person installs with "Install as app".
--target mac: the same page in a Mac app of its own (electron/), with tools/app_drive.py for Claude's pointer.
--connect (mac only): adds tools/mcp_server.py, so the person's own Claude can connect to the app (off until then).

It copies templates/ into --dir and fills the placeholders. It refuses a folder that already has an
index.html (pass --force to replace the template files there). It never publishes anything.
{{ARTIFACT_URL}} stays in README.md until the first publish gives the link.
"""
import argparse, datetime, os, re, shutil, sys, zlib
from pathlib import Path

TEMPLATES = Path(__file__).resolve().parent.parent / "templates"
sys.path.insert(0, str(Path(__file__).resolve().parent))
from embed_feedback import point_key_or_exit  # one rule for the Point key in every script
FILES = ["index.html", "verify.py", "changes.md", "intent.md", "README.md", "tools/ask.py",
         "qa/fake.js", "qa/build_preview.py", "qa/desk.mjs", "qa/clicks.mjs", "qa/look_steps.mjs", "qa/quick_steps.mjs", "qa/queue_steps.mjs", "qa/ai_steps.mjs", "gitignore"]
MAC_FILES = ["electron/main.js", "electron/preload.js", "electron/package.json", "electron/package.mjs", "tools/app_drive.py", "qa/mac_app.py"]
CONNECT_FILES = ["tools/mcp_server.py"]
RENAME = {"gitignore": ".gitignore"}  # kept without the dot in the kit, so it does not act on the kit's own repo


def tilde(p: Path) -> str:
    home = Path.home().resolve()
    return "~/" + str(p.relative_to(home)) if p == home or home in p.parents else str(p)


def for_target(text, target):
    """Keep the <!-- mac --> blocks for the Mac app and the <!-- artifact --> blocks for the artifact; drop the other kind."""
    drop = "artifact" if target == "mac" else "mac"
    text = re.sub(rf"<!-- {drop} -->.*?<!-- /{drop} -->\n?", "", text, flags=re.S)
    return re.sub(r"<!-- /?(mac|artifact) -->\n?", "", text)


def main(argv=None):
    a = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    a.add_argument("--name", required=True, help="the app's name, also its window title")
    a.add_argument("--dir", required=True, help="the new app folder")
    a.add_argument("--target", choices=["artifact", "mac"], default="artifact", help="artifact (Install as app in the Claude desktop app) or mac (a Mac app of its own)")
    a.add_argument("--connect", action="store_true", help="mac only: add tools/mcp_server.py (Connect Claude)")
    a.add_argument("--purpose", default="(Say in one line why this app exists.)")
    a.add_argument("--users", default="(Say who uses it.)")
    a.add_argument("--data", default="(Say what data it shows and where that data lives.)")
    a.add_argument("--point-key", default="", help="the key that turns Point mode on (default: the plugin setting point_key, else Alt+C)")
    a.add_argument("--force", action="store_true")
    o = a.parse_args(argv)

    name = o.name.strip()
    if not name or len(name) > 50 or re.search(r'["\\<>{}`$]', name):
        sys.exit('✖ The name must be 1-50 characters, without " \\ < > { } ` $.')
    if o.connect and o.target != "mac":
        sys.exit("✖ --connect needs --target mac (the channel runs in the Mac app).")
    dest = Path(os.path.expanduser(o.dir)).resolve()
    if (dest / "index.html").exists() and not o.force:
        sys.exit(f"✖ {dest} already has an index.html. Use another folder, or pass --force.")
    clean = lambda s: s.replace("\\", "/").replace('"', "'").replace("`", "'").replace("$", "").replace("<", "(").replace(">", ")").strip()
    slug = re.sub(r"[^a-z0-9]+", "-", name.lower()).strip("-") or "app"
    values = {
        "APP_NAME": name,
        "APP_DIR": tilde(dest),
        "APP_SLUG": slug,
        "DEBUG_PORT": str(9400 + zlib.crc32(slug.encode()) % 500),  # one port per app, so two kit apps can run at once
        "APP_PURPOSE": clean(o.purpose), "APP_USERS": clean(o.users), "APP_DATA": clean(o.data),
        "DATE": datetime.date.today().isoformat(),
        "POINT_KEY": point_key_or_exit(o.point_key),
    }
    files = FILES + (MAC_FILES if o.target == "mac" else []) + (CONNECT_FILES if o.connect else [])
    for rel in files:
        text = for_target((TEMPLATES / rel).read_text(), o.target)
        for k, v in values.items():
            text = text.replace("{{" + k + "}}", v)
        out = dest / RENAME.get(rel, rel)
        out.parent.mkdir(parents=True, exist_ok=True)
        out.write_text(text)
        if rel.endswith(".py"):
            shutil.copymode(TEMPLATES / rel, out)
    print(f"✔ Scaffold written to {dest} (target: {o.target}{', Connect Claude' if o.connect else ''})")
    for rel in files:
        print("  " + RENAME.get(rel, rel))
    if o.target == "mac":
        print("Next: git init, commit, run python3 verify.py --selftest, then npm install in electron/ and start it (see the new-artifact-app skill).")
    else:
        print("Next: git init, commit, run python3 verify.py --selftest, then publish (see the new-artifact-app skill).")


if __name__ == "__main__":
    main()
