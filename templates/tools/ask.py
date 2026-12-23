"""Ask the person a short question inside the running {{APP_NAME}} app, and read the answer.

The channel is a folder: <app folder>/ask/. Each question is one JSON file. The app reads the folder every second,
shows the question in its "Claude asks" card, and writes the answer back into the same file.

  ask.py ask "QUESTION" [--point "#css"] [--choices "A|B"] [--demo dx,dy,dw,dh] [--row ID] [--wait SECS]
      Write a question (at most 25 words; aim for 10 to 20). --point outlines that part of the app (a CSS selector,
      or a name as Point and comment records it). --choices gives 2 to 4 buttons; without it the app shows a text box.
      --demo "dx,dy,dw,dh" adds a small animation: a ghost of the pointed part moves right and down and grows by
      those pixels, to show the idea (for example "0,0,0,40" = 40 px taller). Use it with --point.
      --row is the # column of the changes.md row (the note's id, or a row number): the question then shows in that
      request's conversation. Prints the answer if --wait gets one, else the question id.
      Exit 2 when --wait runs out of time (the id is printed; read the answer later with `answers`).
  ask.py answers
      List answers that came in since the last call (an answer that --wait printed is not listed again).
  ask.py show "#css" ["LABEL"] [--secs N]
      Outline a part now (the same as app_drive.py mark). Mac app only; needs Python with Playwright.

ask and answers need only the standard library (any python3).
"""
import json, os, re, secrets, sys, time
from datetime import datetime, timezone
from pathlib import Path

APP_DIR = "{{APP_DIR}}"
APP = Path(os.path.expanduser(APP_DIR))  # from APP_DIR, not this file: a change worker runs this from a worktree copy
DIR = APP / "ask"
SEEN = DIR / ".seen"  # ids already reported, one per line


def write_json(path, data):
    tmp = path.with_name(path.name + ".tmp")  # a temp file, then a rename: the app never reads half a file
    tmp.write_text(json.dumps(data, ensure_ascii=False, indent=1))
    os.replace(tmp, path)


def seen():
    try:
        return set(SEEN.read_text().split())
    except OSError:
        return set()


def mark_seen(ids):
    with open(SEEN, "a") as f:
        f.write("".join(i + "\n" for i in ids))


def opt(args, name):
    if name not in args:
        return None
    i = args.index(name)
    if i + 1 >= len(args):
        sys.exit(f"✖ {name} needs a value")
    v = args[i + 1]
    del args[i:i + 2]
    return v


def ask(args):
    point, choices, row, wait = opt(args, "--point"), opt(args, "--choices"), opt(args, "--row"), opt(args, "--wait")
    demo = opt(args, "--demo")
    if len(args) != 1:
        sys.exit("✖ Give one question in quotes.\n" + __doc__)
    text = " ".join(args[0].split())
    n = len(text.split())
    if not n or n > 25:
        sys.exit(f"✖ The question has {n} words. Use 1 to 25 (best: 10 to 20).")
    q = {"id": datetime.now().strftime("q-%Y%m%d-%H%M%S-") + secrets.token_hex(2), "text": text}
    if point:
        q["point"] = point
    if choices is not None:
        c = [x.strip() for x in choices.split("|") if x.strip()]
        if not 2 <= len(c) <= 4 or any(len(x) > 40 for x in c):
            sys.exit("✖ --choices needs 2 to 4 short choices (40 characters each at most), split by |")
        q["choices"] = c
    if demo is not None:
        try:
            dx, dy, dw, dh = (float(v) for v in demo.split(","))
        except ValueError:
            sys.exit("✖ --demo needs four numbers in pixels: dx,dy,dw,dh (move right, move down, wider, taller)")
        q["demo"] = {"dx": dx, "dy": dy, "dw": dw, "dh": dh}
    if row is not None:
        if not re.fullmatch(r"[\w-]{1,80}", row):
            sys.exit("✖ --row is the # column of a changes.md row: the note's id, or a row number")
        q["request"] = int(row) if row.isdigit() else row
    q["created"] = datetime.now(timezone.utc).isoformat(timespec="seconds")
    DIR.mkdir(parents=True, exist_ok=True)
    path = DIR / (q["id"] + ".json")
    write_json(path, q)
    if wait is None:
        print(q["id"])
        return
    end = time.time() + float(wait)
    while time.time() < end:
        try:
            a = json.loads(path.read_text()).get("answer")
        except (OSError, ValueError):
            a = None
        if a is not None:
            mark_seen([q["id"]])
            print(a)
            return
        time.sleep(0.5)
    print(q["id"])
    sys.exit(2)


def answers():
    old, new = seen(), []
    for p in sorted(DIR.glob("*.json")) if DIR.is_dir() else []:
        try:
            q = json.loads(p.read_text())
        except (OSError, ValueError):
            continue
        if isinstance(q, dict) and q.get("answer") is not None and p.stem not in old:
            new.append(p.stem)
            row = f" [row {q['request']}]" if q.get("request") is not None else ""
            print(f"{p.stem}{row}\n  Q: {q.get('text', '')}\n  A: {q['answer']}")
    if new:
        mark_seen(new)


def main(argv):
    if not argv:
        sys.exit(__doc__)
    cmd, args = argv[0], argv[1:]
    if cmd == "ask":
        ask(args)
    elif cmd == "answers":
        answers()
    elif cmd == "show":
        sys.path.insert(0, str(Path(__file__).resolve().parent))
        import app_drive  # needs Playwright: imported only here
        app_drive.main(["mark", *args])
    else:
        sys.exit(__doc__)


if __name__ == "__main__":
    main(sys.argv[1:])
