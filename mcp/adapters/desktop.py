"""The desktop surface: any app on the person's screen. The sensor is the Telic desktop overlay (templates/desktop/).

One surface = one store folder, ~/.config/telic/desktop/surfaces/<surface id>/ (override the base with the env var
TELIC_DESKTOP_DIR). The overlay writes there; the project folder in the config is only where the worker works.
  .kit/notes.json      the sent notes (the overlay is the only writer); .kit/threads/, .kit/whats-new.json, .kit/collected.json
  changes.md           the ledger: collect adds a WORKING row for each note, mark_done sets DONE (as the Blender surface does)
                       A person's reply on a note that ended sets its row back to WORKING when the worker gets the reply, so the
                       next mark_done is a new result for the overlay, also with the same words
  .kit/ends.json       {note id: {"at", "count"}}: the time of the last mark_done of a note, and how many there were
  ask/<id>.json        questions; the overlay writes answer and answeredAt
Everything else (collect, ask, answers, reply, mark_done, whats_new) works as in website.py and blender.py.
For ask, `part` is a part id or a note id from collect_notes: the overlay shows the question at that part.

Hand-off (the dispatcher): a worker that cannot do a note well from its own folder hands it to the worker of the project
that owns it (the forward tool). The note stays in this store, so the overlay shows its cards as before; the other worker
reads it with read_note and answers on this surface. Two more files:
  .kit/forwards.json        {note id: {"project", "worker", "at"}}: who owns a note now
  .kit/forward-routes.json  {"routes": [{"project", "bundle_id"?, "window"?, "name"?}]}: learned lines (the route tool),
                            so later notes from that app go to that project at once, without the dispatcher
Read protocol/desktop.md.
"""
import contextlib
import json
import os
import pathlib
import re
import time

from . import ToolError, now_iso, patient, write_atomic
from .blender import Blender


def desktop_dir():
    return pathlib.Path(os.environ.get("TELIC_DESKTOP_DIR") or "~/.config/telic/desktop").expanduser()


@contextlib.contextmanager
def locked(f, wait=True):
    """One holder at a time, on Mac and Windows. The system drops the lock when the process ends. Gives False when wait is off and it is taken."""
    f.parent.mkdir(parents=True, exist_ok=True)
    with open(f, "a+b") as h:
        got = False
        while not got:
            try:
                if os.name == "nt":
                    import msvcrt
                    h.seek(0)
                    msvcrt.locking(h.fileno(), msvcrt.LK_NBLCK, 1)
                else:
                    import fcntl
                    fcntl.flock(h, fcntl.LOCK_EX | fcntl.LOCK_NB)
                got = True
            except OSError:
                if not wait:
                    break
                time.sleep(0.05)
        yield got


class Desktop(Blender):
    name = "desktop"

    def ledger_lock(self):
        """changes.md is written whole, and more than one process writes it: read it and write it inside this lock."""
        return locked(self.kit / "ledger.lock")

    def add_working_rows(self, notes):
        with self.ledger_lock():
            return super().add_working_rows(notes)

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

    def replies(self):
        new = super().replies()
        again = self.reopen({r["note_id"] for r in new})
        for r in new:
            if r["note_id"] in again:
                r["row"] = "WORKING again. Call mark_done when you end, also if the reply needed only words."
        return new

    def mark_done(self, ids, commit, assumed, summary):
        """Also record each end. ends.json goes first, so the overlay never sees a DONE row without its entry."""
        f = self.kit / "ends.json"
        try:
            old = self._json("ends.json", {})
        except ToolError:
            old = {}  # damaged: start again, a lost count must not stop the worker
        old = old if isinstance(old, dict) else {}
        def count(i):
            e = old.get(i)
            return e["count"] if isinstance(e, dict) and isinstance(e.get("count"), int) else 0
        now = now_iso()
        write_atomic(f, json.dumps({**old, **{i: {"at": now, "count": count(i) + 1} for i in ids}}, indent=1))
        try:
            with self.ledger_lock():
                return super().mark_done(ids, commit, assumed, summary)
        except Exception:
            write_atomic(f, json.dumps(old, indent=1))
            raise

    def reopen(self, ids):
        """Set the ended rows of these notes back to WORKING. Not for a note that the person deleted. Returns the ids set."""
        if not ids or not self.ledger.is_file():
            return set()
        try:
            gone = {str(n.get("id")) for n in self.saved() if isinstance(n, dict) and n.get("status") == "dropped"}
            with self.ledger_lock():
                rows, lines = self.rows()
                got = set()
                for i, c in rows:
                    if c[0] in ids - gone and c[2].upper().startswith(("DONE", "FAIL", "DROPPED")):
                        c[2] = "WORKING"
                        lines[i] = "| " + " | ".join(c) + " |"
                        got.add(c[0])
                if got:
                    write_atomic(self.ledger, "\n".join(lines))
            return got
        except (OSError, ToolError):
            return set()  # the reply is marked as read already, so the worker must still get it

    # ---- hand-off ------------------------------------------------------------------

    def _json(self, name, empty):
        f = self.kit / name
        try:
            return json.loads(patient(f.read_text)) if f.is_file() else empty
        except (OSError, ValueError):
            raise ToolError(f"{f} is damaged. Fix or delete it, then try again. Nothing was written.")

    def saved(self):
        """The overlay's sent notes, as they are on disk."""
        return self._json("notes.json", {"notes": []}).get("notes") or []

    def note(self, note_id):
        """One note with its thread, its pictures, and who owns it now."""
        n = next((x for x in self.saved() if isinstance(x, dict) and str(x.get("id")) == note_id), None)
        if n is None:
            raise ToolError(f"No note {note_id!r} in .kit/notes.json of {self.s['name']}.")
        th = self.threads / (note_id + ".json")
        msgs = self.read_thread(th, note_id)["messages"] if th.is_file() else []
        shots = [str(self.store / p["state"]["picture"]) for p in n.get("parts", [])
                 if isinstance(p.get("state"), dict) and isinstance(p["state"].get("picture"), str)
                 and (self.store / p["state"]["picture"]).is_file()]
        row = next((c for _, c in self.rows()[0] if c[0] == note_id), None) if self.ledger.is_file() else None
        return {"note": n, "thread": msgs, "pictures": shots, "ledger": row[2] if row and len(row) > 2 else None,
                "owner": self.forwards().get(note_id)}

    def forwards(self):
        return self._json("forwards.json", {})

    def change_forwards(self, change):
        """More than one process writes this file: read it and write it inside one lock."""
        with locked(self.kit / "forwards.lock"):
            fw = self.forwards()
            change(fw)
            write_atomic(self.kit / "forwards.json", json.dumps(fw, ensure_ascii=False, indent=1))

    def record_forward(self, ids, project, worker):
        self.change_forwards(lambda fw: fw.update({i: {"project": project, "worker": worker, "at": now_iso()} for i in ids}))

    def drop_forward(self, nid):
        self.change_forwards(lambda fw: fw.pop(nid, None))

    def claim(self, ids):
        """Take notes the dispatcher has not collected (a learned route sends them on): mark them collected and add their
        WORKING rows, so collect_notes does not return them again. Returns the ids taken."""
        seen = set(self._json("collected.json", {"ids": []}).get("ids") or [])
        notes = [n for n in self.saved() if str(n.get("id")) in ids and str(n.get("id")) not in seen]
        if notes:
            write_atomic(self.kit / "collected.json", json.dumps({"ids": sorted(seen | {str(n["id"]) for n in notes}), "updated": now_iso()}))
            self.add_working_rows(notes)
        return [str(n["id"]) for n in notes]

    def new_notes(self):
        """Sent notes not collected yet (read only)."""
        seen = set(self._json("collected.json", {"ids": []}).get("ids") or [])
        return [n for n in self.saved() if isinstance(n, dict) and n.get("status") in ("waiting", "sent") and str(n.get("id")) not in seen]

    def take_replies(self, note_ids):
        """The person's unread thread messages on these notes: mark them read here (the owner reads the thread with
        read_note) and return the note ids that had one."""
        seen_f = self.threads / ".seen"
        seen = set(patient(seen_f.read_text).split()) if seen_f.is_file() else set()
        got, new = set(), []
        for nid in note_ids:
            f = self.threads / (nid + ".json")
            for m in (self.read_thread(f, nid)["messages"] if f.is_file() else []):
                if isinstance(m, dict) and m.get("from") == "person" and f"{nid}/{m.get('id')}" not in seen:
                    got.add(nid)
                    new.append(f"{nid}/{m.get('id')}")
        if new:
            with open(seen_f, "a") as h:
                h.write("".join(x + "\n" for x in new))
        self.reopen(got)
        return sorted(got)

    def replies_waiting(self, stops=False):
        """True if any person message in a thread is unread (read only). The stop message of a deleted note counts only with stops: it must reach a worker that runs, and start none."""
        gone = set() if stops else {str(n.get("id")) for n in self.saved() if isinstance(n, dict) and n.get("status") == "dropped"}
        seen_f = self.threads / ".seen"
        seen = set(patient(seen_f.read_text).split()) if seen_f.is_file() else set()
        for f in sorted(self.threads.glob("*.json")) if self.threads.is_dir() else []:
            if f.stem in gone or f.stem in self.held:
                continue
            try:
                msgs = json.loads(patient(f.read_text))["messages"]
            except (OSError, ValueError, KeyError, TypeError):
                continue
            if any(isinstance(m, dict) and m.get("from") == "person" and f"{f.stem}/{m.get('id')}" not in seen for m in msgs):
                return True
        return False

    def routes(self):
        r = self._json("forward-routes.json", {"routes": []}).get("routes")
        return r if isinstance(r, list) else []

    def add_route(self, line):
        rs = [r for r in self.routes() if r != line]
        rs.insert(0, line)   # newest first: a more exact line learned later wins over an older broad one
        write_atomic(self.kit / "forward-routes.json", json.dumps({"routes": rs}, ensure_ascii=False, indent=1))
        return rs


def route_match(line, note):
    """The project of the first part that matches every key the line names (bundle_id exact; window and name regexes)."""
    for p in note.get("parts", []):
        st = p.get("state") if isinstance(p.get("state"), dict) else {}
        if line.get("bundle_id") and st.get("bundle_id") != line["bundle_id"]:
            continue
        try:
            if line.get("window") and not re.search(line["window"], str(st.get("window") or "")):
                continue
            if line.get("name") and not re.search(line["name"], str(p.get("name") or "")):
                continue
        except re.error:
            continue
        return True
    return False


ADAPTER = Desktop
