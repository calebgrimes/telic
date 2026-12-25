"""Surface adapters for the MCP server. One file in this folder = one kind of surface.

A new surface: copy app.py, set ADAPTER to your class, give the class a `name` (the config's `adapter` value),
and fill in the methods your surface supports. The server finds the file by itself.
Each method returns a plain dict (JSON). Raise ToolError with a plain sentence when the surface fails.
The server checks every input before it calls a method (word limits, ids, commit form), and it owns
the state file and the wake, so an adapter does only the surface's own I/O.
"""
import contextlib
import datetime
import importlib
import json
import os
import pathlib
import pkgutil
import re
import shutil
import time

WHATS_NEW_KEEP = 50  # entries kept in .kit/whats-new.json


class ToolError(Exception):
    """A failure the worker should read: the server returns it as a tool error, not a crash."""


def now_iso():
    return datetime.datetime.now(datetime.timezone.utc).isoformat(timespec="seconds").replace("+00:00", "Z")


def patient(do):
    """Windows refuses to replace a file while another process reads it, and to open a file at the moment of its replace.
    That lasts some milliseconds, so try again for 5 seconds. On a Mac and on Linux this never waits."""
    end = time.monotonic() + 5
    while True:
        try:
            return do()
        except PermissionError:
            if os.name != "nt" or time.monotonic() > end:
                raise
            time.sleep(0.01)


def write_atomic(path, text):
    """A temp file, then a rename: a reader never sees half a file."""
    path = pathlib.Path(path)
    tmp = path.with_name(path.name + ".mcp.tmp")
    tmp.write_text(text)
    patient(lambda: os.replace(tmp, path))


def remove(folder):
    """Delete a folder. Windows does not delete a read-only file, and git and an AI can make one: there, make it writable first."""
    def again(do, p, _):
        if os.name == "nt" and do in (os.unlink, os.rmdir) and not os.path.islink(p):  # a chmod on a link would change a file outside
            with contextlib.suppress(OSError):
                os.chmod(p, 0o700)
                do(p)
    shutil.rmtree(folder, onerror=again)


def unknown_box(w, h, unit):
    """The protocol needs a box, but this surface does not store one: a zero box at the top left, marked in state."""
    return {"x": 0, "y": 0, "w": 0, "h": 0, "unit": unit, "viewport": {"w": w, "h": h}}


class Adapter:
    name = "base"

    def __init__(self, surface):
        self.s = surface  # the config entry: id, name, worker, project, state, and the adapter's own fields

    @property
    def kit(self):
        """The folder of the surface's .kit files (notes, threads, whats-new). A surface may keep it elsewhere."""
        return pathlib.Path(self.s["project"]) / ".kit"

    def unsupported(self, what):
        return {"supported": False, "adapter": self.name, "message": f"The {self.name} surface has no {what} today."}

    def collect(self):
        """The ready notes as protocol note objects: {"notes": [...]}."""
        return self.unsupported("note store the worker can read")

    def ask(self, question, choices, part, wait):
        """Show one question on the surface. Return {"id", "answer"} or {"id", "timed_out": True}."""
        return self.unsupported("question channel")

    def answers(self):
        """Answers that came in and were not read yet, once each: {"answers": [...]}."""
        return self.unsupported("question channel")

    def reply(self, note_id, text):
        """Add an agent message to the note's thread (.kit/threads/<note id>.json)."""
        return self.unsupported("thread")

    def mark_done(self, ids, commit, assumed, summary):
        """Show DONE for these note ids on the surface."""
        return self.unsupported("DONE channel")

    def whats_new(self, title, text):
        """Add one entry to <project>/.kit/whats-new.json. The server is the only writer; the surface's page reads it."""
        f = self.kit / "whats-new.json"
        try:
            entries = json.loads(f.read_text())["entries"] if f.is_file() else []
            if not isinstance(entries, list):
                raise TypeError
        except (OSError, ValueError, KeyError, TypeError):
            raise ToolError(f"{f} is damaged. Fix or delete it, then try again. Nothing was written.")
        ids = [int(e["id"][1:]) for e in entries if isinstance(e, dict) and re.fullmatch(r"w\d+", str(e.get("id")))]
        new = {"id": f"w{max(ids, default=0) + 1}", "title": title.strip(), "text": text.strip(), "at": now_iso()}
        f.parent.mkdir(parents=True, exist_ok=True)
        write_atomic(f, json.dumps({"entries": (entries + [new])[-WHATS_NEW_KEEP:]}, ensure_ascii=False, indent=1))
        return {"id": new["id"], "path": str(f),
                "shown": "the page reads .kit/whats-new.json and shows the entry in its What's new list"}


def registry():
    """{adapter name: class}, from every module in this folder that sets ADAPTER."""
    found = {}
    for m in pkgutil.iter_modules(__path__):
        cls = getattr(importlib.import_module(f"{__name__}.{m.name}"), "ADAPTER", None)
        if cls is not None:
            found[cls.name] = cls
    return found
