"""The desktop surface: any app on the person's screen. The sensor is the Telic desktop overlay (templates/desktop/).

One surface = one store folder, ~/.config/telic/desktop/surfaces/<surface id>/ (override the base with the env var
TELIC_DESKTOP_DIR). The overlay writes there; the project folder in the config is only where the worker works.
  .kit/notes.json      the sent notes (the overlay is the only writer); .kit/threads/, .kit/whats-new.json, .kit/collected.json
  changes.md           the ledger: collect adds a WORKING row for each note, mark_done sets DONE (as the Blender surface does)
  ask/<id>.json        questions; the overlay writes answer and answeredAt
Everything else (collect, ask, answers, reply, mark_done, whats_new) works as in website.py and blender.py.
For ask, `part` is a part id or a note id from collect_notes: the overlay shows the question at that part.
Read protocol/desktop.md.
"""
import os
import pathlib

from .blender import Blender


def desktop_dir():
    return pathlib.Path(os.environ.get("TELIC_DESKTOP_DIR") or "~/.config/telic/desktop").expanduser()


class Desktop(Blender):
    name = "desktop"

    @property
    def store(self):
        return desktop_dir() / "surfaces" / self.s["id"]

    @property
    def kit(self):
        return self.store / ".kit"

    @property
    def ledger(self):
        return self.store / "changes.md"

    @property
    def askdir(self):
        return self.store / "ask"

    def _collect(self):
        if not (self.kit / "notes.json").is_file():  # the overlay has sent nothing yet: an empty list, not the ledger rows
            self.kit.mkdir(parents=True, exist_ok=True)
            return {"notes": [], "delivery": "pull: .kit/notes.json in the store folder, written by the overlay"}
        return super()._collect()


ADAPTER = Desktop
