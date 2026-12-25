"""The Blender surface: the website surface, with the folder of the .blend file as the project.

The Blender add-on (templates/blender/) writes <folder>/.kit/notes.json in the Site Review form, with one part for
each selected object (kind "object"), each pin (kind "point"), each Edit Mode selection (kind "region"), and each
selected node in a Shader or Geometry Node Editor (kind "tool-part", with state.tree_key and state.node_name).
Questions use <folder>/ask/ and DONE is the row in <folder>/changes.md, so ask, answers, mark_done, and whats_new
work as in website.py.

One change: collect adds a row "WORKING" to changes.md for each new note. The add-on reads that row and shows
"◐ WORKING" on the object as soon as the worker has the note, and mark_done then needs no setup by the worker.
"""
import re

from . import patient, write_atomic
from .website import Website, cell

# The same text is LEDGER_SEED in templates/blender/telic.py (the add-on cannot import this file).
# scripts/blender_check.py fails if the two copies differ.
LEDGER_SEED = """# Blender change ledger

One row for each note from the Blender add-on. The worker adds the row when it collects the note,
with the note id in the # column, and calls the mark_done tool when the change is made.
The add-on shows "✔ DONE" on the objects of each row whose Status starts with DONE.

## Rows
| # | Request | Status | Where |
|---|---|---|---|
"""
ROWS_HEAD = LEDGER_SEED[LEDGER_SEED.index("## Rows"):]


class Blender(Website):
    name = "blender"

    def _collect(self):
        out = super()._collect()
        if out["notes"]:
            try:
                self.add_working_rows(out["notes"])
            except OSError as e:  # the notes are already marked as collected, so hand them over and say what failed
                out["warning"] = f"The notes are yours, but changes.md was not updated: {e}. Add the rows yourself before mark_done."
        return out

    def add_working_rows(self, notes):
        """One row '| id | parts: "text" | WORKING | |' for each note that has no row yet. The file is written whole."""
        try:
            text = patient(self.ledger.read_text)
        except OSError:
            text = LEDGER_SEED
        if not re.search(r"^##\s+Rows", text, re.I | re.M):
            text = text.rstrip("\n") + "\n\n" + ROWS_HEAD
        lines = text.split("\n")
        start = next(i for i, l in enumerate(lines) if re.match(r"^##\s+Rows", l, re.I))
        end = next((i for i in range(start + 1, len(lines)) if re.match(r"^##\s", lines[i])), len(lines))
        table = [i for i in range(start + 1, end) if lines[i].strip().startswith("|")]
        if not table:  # a Rows heading with no table under it
            lines[start + 1:start + 1] = ROWS_HEAD.split("\n")[1:3]
            table = [start + 1, start + 2]
            end += 2
        have = {re.sub(r"^\||\|$", "", lines[i].strip()).split("|")[0].strip() for i in table}
        rows = []
        for n in notes:
            if str(n["id"]) in have:
                continue
            names = ", ".join(p["name"] for p in n.get("parts", [])[:3])
            rows.append(f'| {n["id"]} | {cell(names + ": " + chr(34) + cell(n["text"])[:200] + chr(34))} | WORKING | |')
        if rows:
            lines[table[-1] + 1:table[-1] + 1] = rows
            write_atomic(self.ledger, "\n".join(lines))


ADAPTER = Blender
