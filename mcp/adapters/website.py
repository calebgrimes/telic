"""The website surface (Site Review): the ledger changes.md in the work folder, and questions in <review folder>/ask/.

Config fields: project (the work folder, where changes.md lives) and review (the review folder with ask.py and
ask/; default: project).
With full access the review page saves its notes to <project>/.kit/notes.json (the page is the only writer).
collect returns the notes there that are waiting or sent and not yet in .kit/collected.json (the server is the
only writer), then adds their ids to it. Each note gets "history": the earlier notes on the same part (see history_of). If notes.json does not exist, collect returns the OPEN rows of
changes.md (every row that is not DONE or DROPPED), and changes nothing. The question files use the ask.py form, and answers shares ask.py's ask/.seen list, so both tools agree.
"""
import json
import pathlib
import re
import secrets
import sys
import time
from datetime import datetime

from . import Adapter, ToolError, now_iso, patient, unknown_box, write_atomic

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[2] / "protocol"))
import conformance  # noqa: E402  (the note rules: id form, size, unknown fields, safe resend)

THREAD_TEXT = 1000  # characters in one thread message
THREAD_KEEP = 200   # messages kept in one thread file; the oldest go first
VIEWPORT = (1280, 720)  # nominal: the page does not store the size of its frame


def history_of(note, saved, row_status):
    """Earlier notes on the same part (same part id or selector), newest first, at most 5, as {id, text, status}.
    A changes.md row for the same id sets the status. shortcut: "earlier" means created before, or at the same time with a lower id; a UUID counts as 0, so the created time decides; upgrade if two notes can share a created time."""
    keys = {k for p in note.get("parts", []) for k in (p.get("id"), p.get("selector")) if k}
    def order(n):
        i = str(n.get("id"))
        return (str(n.get("created", "")), int(i) if i.isdigit() else 0)
    same = [n for n in saved if isinstance(n, dict) and n.get("id") != note.get("id") and order(n) < order(note)
            and keys & {k for p in n.get("parts", []) for k in (p.get("id"), p.get("selector")) if k}]
    return [{"id": str(n["id"]), "text": str(n.get("text", ""))[:300], "status": row_status.get(str(n["id"]), n.get("status", "waiting"))}
            for n in sorted(same, key=order, reverse=True)[:5]]


def thread_ok(ids, note_id, text):
    """The guards of reply: a known note id and 1 to 1,000 characters."""
    if note_id not in ids:
        raise ToolError(f"No note {note_id!r} in .kit/notes.json. collect_notes gives the note ids.")
    if not text or len(text) > THREAD_TEXT:
        raise ToolError(f"text needs 1 to {THREAD_TEXT} characters.")


def cell(text):
    """One table cell: no pipe and no line break can break the row."""
    return " ".join(str(text).replace("|", "/").split())


class Website(Adapter):
    name = "website"

    @property
    def ledger(self):
        return pathlib.Path(self.s["project"]) / "changes.md"

    @property
    def askdir(self):
        return pathlib.Path(self.s.get("review") or self.s["project"]) / "ask"

    def rows(self):
        """[(line index, [cells])] of the table under '## Rows', and all lines."""
        try:
            lines = patient(self.ledger.read_text).split("\n")
        except OSError:
            raise ToolError(f"There is no changes.md in {self.s['project']}.")
        rows, on = [], False
        for i, line in enumerate(lines):
            if re.match(r"^##\s+Rows", line, re.I):
                on = True
                continue
            if on and re.match(r"^##\s", line):
                break
            if not on or not line.strip().startswith("|"):
                continue
            c = [x.strip() for x in re.sub(r"^\||\|$", "", line.strip()).split("|")]
            if len(c) < 3 or c[0] == "#" or re.fullmatch(r"-+", re.sub(r"[:\s]", "", c[0])):
                continue
            rows.append((i, c))
        return rows, lines

    def collect(self):
        """Every call leaves .kit/pickup.json ({at, ok, error}): the page shows it as the last pickup. A failed call is recorded as ok: false, then raised again."""
        try:
            out = self._collect()
        except ToolError as e:
            self.pickup(False, str(e))
            raise
        self.pickup(True)
        return out

    def pickup(self, ok, error=""):
        rec = {"at": now_iso(), "ok": ok}
        if error:
            rec["error"] = error[:300]
        try:
            write_atomic(self.kit / "pickup.json", json.dumps(rec))
        except OSError:
            pass  # best effort: with no .kit folder the page has no notes either, so it has nothing to show

    def _collect(self):
        """Notes the review page saved in <project>/.kit/notes.json (with their real boxes), once each. Without that file: the ledger rows.
        A note that breaks the note rules (unknown field, over 65,536 bytes, bad id, same id with other content) is not returned; it is listed in "rejected" with the reason."""
        f = self.kit / "notes.json"
        if not f.is_file():
            return self.collect_rows()
        try:
            saved = json.loads(patient(f.read_text))["notes"]
            seen = set(json.loads(patient((self.kit / "collected.json").read_text))["ids"]) if (self.kit / "collected.json").is_file() else set()
        except (OSError, ValueError, KeyError, TypeError):
            raise ToolError(f"{f} or collected.json is damaged. Ask the person to open the review page again.")
        saved, rejected = conformance.merge_notes([], saved)
        new = [n for n in saved if n.get("status") in ("waiting", "sent") and n.get("id") not in seen]
        try:
            row_status = {c[0]: s for _, c in self.rows()[0] for s in [self.row_state(c[2])] if s}
        except ToolError:
            row_status = {}
        for n in new:
            n["history"] = history_of(n, saved, row_status)
            for p in n.get("parts", []):
                p["surface"] = self.s["id"]  # the config id is the surface id; the page only knows a slug of the site name
        if new:
            write_atomic(self.kit / "collected.json", json.dumps({"ids": sorted(seen | {n["id"] for n in new}), "updated": now_iso()}))
        out = {"notes": new, "delivery": "pull: .kit/notes.json, written by the review page; each note is returned once"}
        replies = self.replies()  # the person's thread replies, once each (shared with answers)
        if replies:
            out["replies"] = replies
        if rejected:
            out["rejected"] = rejected
        return out

    @staticmethod
    def row_state(text):
        t = text.upper()
        return "done" if t.startswith("DONE") else "dropped" if t.startswith("DROPPED") else \
            "working" if t.startswith(("WORKING", "NEEDS", "BLOCKED")) else None

    def collect_rows(self):
        notes = []
        for _, c in self.rows()[0]:
            status = c[2].upper()
            if status.startswith(("DONE", "DROPPED")) or not c[0] or not c[1]:
                continue
            notes.append({
                "id": c[0][:80], "text": c[1][:4000], "created": now_iso(),
                "status": "working" if status.startswith(("WORKING", "NEEDS", "BLOCKED")) else "waiting",
                "history": [],  # shortcut: ledger rows carry no part, so none can be matched; upgrade when rows name a part
                "parts": [{"id": "page", "name": "The page", "kind": "page", "surface": self.s["id"], "location": "/",
                           "box": unknown_box(*VIEWPORT, "css-px"), "selector": "body",
                           "state": {"from": "changes.md row", "box_stored": False, "created_stored": False}}],
            })
        return {"notes": notes, "delivery": "push: no .kit/notes.json yet; this is the ledger's open rows"}

    def ask(self, question, choices, part, wait):
        q = {"id": datetime.now().strftime("q-%Y%m%d-%H%M%S-") + secrets.token_hex(2), "text": question}
        if part:
            q["point"] = part
        if choices:
            q["choices"] = choices
        q["created"] = now_iso()
        self.askdir.mkdir(parents=True, exist_ok=True)
        path = self.askdir / (q["id"] + ".json")
        write_atomic(path, json.dumps(q, ensure_ascii=False, indent=1))
        end = time.time() + wait
        while True:
            try:
                got = json.loads(patient(path.read_text))
            except (OSError, ValueError):
                got = {}
            if got.get("answer") is not None:
                self.mark_seen([q["id"]])
                return {"id": q["id"], "answer": got["answer"], "answered_at": got.get("answeredAt")}
            if time.time() >= end:
                return {"id": q["id"], "timed_out": True}
            time.sleep(0.5)

    def seen(self):
        try:
            return set(patient((self.askdir / ".seen").read_text).split())
        except OSError:
            return set()

    def mark_seen(self, ids):
        with open(self.askdir / ".seen", "a") as f:
            f.write("".join(i + "\n" for i in ids))

    @property
    def threads(self):
        return self.kit / "threads"

    def read_thread(self, f, note_id):
        try:
            d = json.loads(patient(f.read_text)) if f.is_file() else {"note": note_id, "messages": []}
            if not isinstance(d, dict) or not isinstance(d.get("messages"), list):
                raise TypeError
        except (OSError, ValueError, TypeError):
            raise ToolError(f"{f} is damaged. Fix or delete it, then try again. Nothing was written.")
        return d

    def reply(self, note_id, text, by=None):
        """Add an agent message to the thread of a note in notes.json. The file is read again right before it is written,
        so a person message written a moment ago is kept. shortcut: the add-on can still write between our read and our
        rename, and its message is then lost; upgrade to a lock file if that shows up."""
        text = text.strip()
        try:
            ids = {str(n.get("id")) for n in json.loads(patient((self.kit / "notes.json").read_text))["notes"] if isinstance(n, dict)}
        except (OSError, ValueError, KeyError, TypeError):
            ids = set()
        thread_ok(ids, note_id, text)
        f = self.threads / (note_id + ".json")
        msgs = self.read_thread(f, note_id)["messages"]
        new = {"id": "a" + secrets.token_hex(4), "from": "agent", "text": text, "at": now_iso(), **({"by": by} if by else {})}
        f.parent.mkdir(parents=True, exist_ok=True)
        write_atomic(f, json.dumps({"note": note_id, "messages": (msgs + [new])[-THREAD_KEEP:]}, ensure_ascii=False, indent=1))
        return {"id": new["id"], "note_id": note_id, "messages": min(len(msgs) + 1, THREAD_KEEP), "shown": "the page or add-on reads .kit/threads/"}

    held = frozenset()  # notes that are for another AI: Claude does not get their replies (mcp/other_ai.py)

    def replies(self):
        """The person's thread messages not read yet, once each, as {kind: "reply", note_id, text, at, id}. Unreadable files are skipped."""
        seen_f = self.threads / ".seen"
        seen = set(patient(seen_f.read_text).split()) if seen_f.is_file() else set()
        new = []
        for f in sorted(self.threads.glob("*.json")) if self.threads.is_dir() else []:
            if f.stem in self.held:
                continue
            try:
                msgs = json.loads(patient(f.read_text))["messages"]
            except (OSError, ValueError, KeyError, TypeError):
                continue
            for m in msgs if isinstance(msgs, list) else []:
                if isinstance(m, dict) and m.get("from") == "person" and f"{f.stem}/{m.get('id')}" not in seen:
                    new.append({"kind": "reply", "note_id": f.stem, "text": str(m.get("text", "")), "at": m.get("at"), "id": str(m.get("id"))})
                    seen.add(f"{f.stem}/{m.get('id')}")
        if new:
            with open(seen_f, "a") as h:
                h.write("".join(f"{x['note_id']}/{x['id']}\n" for x in new))
        return new

    def answers(self):
        old, new = self.seen(), []
        for p in sorted(self.askdir.glob("*.json")) if self.askdir.is_dir() else []:
            try:
                q = json.loads(patient(p.read_text))
            except (OSError, ValueError):
                continue
            if isinstance(q, dict) and q.get("answer") is not None and p.stem not in old:
                new.append({"id": p.stem, "question": q.get("text", ""), "answer": q["answer"],
                            "answered_at": q.get("answeredAt")})
        if new:
            self.mark_seen([a["id"] for a in new])
        return {"answers": new + self.replies()}

    def mark_done(self, ids, commit, assumed, summary):
        rows, lines = self.rows()
        by_id = {c[0]: (i, c) for i, c in rows}
        missing = [x for x in ids if x not in by_id]
        if missing:
            raise ToolError(f"changes.md has no row {', '.join(missing)}. Nothing was changed.")
        status = "DONE" + (f" {commit}" if commit else "") + (f" (assumed: {cell(assumed)})" if assumed else "")
        for x in ids:
            i, c = by_id[x]
            c = c + [""] * (4 - len(c))
            c[2] = status
            if summary:
                c[3] = cell(summary)
            lines[i] = "| " + " | ".join(c) + " |"
        write_atomic(self.ledger, "\n".join(lines))
        return {"done": ids, "status": status, "shown": "the review page stamps DONE when it reads changes.md"}


ADAPTER = Website
