"""Telic for Blender: select objects or nodes, write a note, and the worker gets it with their names.

A single-file add-on. It is the sensor of the "blender" surface (see README.md next to this file).
It writes <folder of the .blend>/.kit/notes.json in the form every surface writes, reads questions from
<folder>/ask/, and reads DONE from <folder>/changes.md (the row whose # column holds the note id).
Python standard library plus bpy only. Nothing here blocks the interface: one timer polls the files.
"""
bl_info = {
    "name": "Telic",
    "author": "telic",
    "version": (0, 27, 0),
    "blender": (4, 2, 0),
    "location": "3D Viewport or Shader / Geometry Node Editor > Sidebar (N) > Telic",
    "description": "Select objects or nodes, mark points, or select part of a mesh. Write a note, send it to an AI worker. See its questions and DONE stamps.",
    "category": "Interface",
}

import datetime
import hashlib
import json
import os
import pathlib
import re
import threading
import time
import urllib.request
import uuid

import bpy
import gpu
from bpy.app.handlers import persistent

ADDON = __name__
WAIT = 20.0            # seconds after the last note (surface contract: debounce_seconds)
TEXT_MAX = 4000        # characters in one note
NOTE_MAX = 65536       # bytes of one note as JSON
PARTS_MAX = 30         # parts in one note (note.schema.json)
BLUE = (0.0, 0.447, 0.698, 1.0)    # #0072B2: the person, DONE
ORANGE = (0.902, 0.624, 0.0, 1.0)  # #E69F00: the agent, a wait
DEFAULTS = {"surface_id": "blender", "doorbell_url": "http://127.0.0.1:8787", "doorbell_name": "Blender",
            "doorbell_token": "", "agent": "claude"}
OVERRIDE = {}  # tests set values here; they win over the add-on preferences

DONE_SHOW = 8.0  # seconds a "✔ DONE" frame stays in the viewport, then it fades out by itself
THREAD_TEXT = 1000     # characters in one thread message
THREAD_KEEP = 200      # messages kept in one thread file (the oldest go first)
THREAD_SHOW = 20       # messages shown in the panel
PIN_BOX = 12.0         # side of the small square around a projected point, in pixels
INDEX_MAX = 500        # face or vertex indices kept in one region part
S = {"done_seen": {}, "queue": [], "notes": [], "done": set(), "working": set(), "spots": [], "nodes": [], "pins": [], "point_mode": False,
     "questions": [], "threads": {}, "read": {}, "marks": {}, "asks": set(), "edit": None,
     "wait_left": None, "paused": False, "last": 0.0, "n": 0, "msg": "", "ring": {"state": "idle"},
     "unrung": 0, "draw_err": None, "err": None, "loaded": None}


# ---- small helpers ------------------------------------------------------------------------------

def cfg(name):
    if name in OVERRIDE:
        return OVERRIDE[name]
    try:
        return getattr(bpy.context.preferences.addons[ADDON].preferences, name)
    except (KeyError, AttributeError):
        return DEFAULTS[name]


def now_iso():
    return datetime.datetime.now(datetime.timezone.utc).isoformat(timespec="seconds").replace("+00:00", "Z")


def project():
    """The folder of the .blend file, or None when the file is not saved."""
    return pathlib.Path(bpy.data.filepath).parent if bpy.data.filepath else None


def write_atomic(path, text):
    """A temp file, then a rename: a reader never sees half a file."""
    path = pathlib.Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_name(path.name + ".afl.tmp")
    tmp.write_text(text, encoding="utf-8")
    os.replace(tmp, path)


def read_json(path, default):
    try:
        return json.loads(pathlib.Path(path).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return default


def say(text):
    S["msg"] = text


# ---- parts --------------------------------------------------------------------------------------

def obj_id(obj):
    """A UUID in a custom property: it survives renames. A copy has the same value; the older object keeps it, the copy gets a new one."""
    cur = obj.get("afl_id")
    if cur and not any(o.get("afl_id") == cur and o.session_uid < obj.session_uid for o in bpy.data.objects):
        return cur
    obj["afl_id"] = str(uuid.uuid4())
    return obj["afl_id"]


def fit_box(points, vw, vh):
    """The 2D box of region points (origin bottom left), clamped into the region, as x, y (top left), w, h."""
    if not points:
        return None
    cl = lambda v, hi: min(max(v, 0.0), hi)
    x0, x1 = cl(min(p[0] for p in points), vw), cl(max(p[0] for p in points), vw)
    y0, y1 = cl(min(p[1] for p in points), vh), cl(max(p[1] for p in points), vh)
    return {"x": round(x0, 1), "y": round(vh - y1, 1), "w": round(x1 - x0, 1), "h": round(y1 - y0, 1)}


def screen_box(obj, region, rv3d):
    from bpy_extras.view3d_utils import location_3d_to_region_2d
    from mathutils import Vector
    pts = []
    for c in obj.bound_box:
        p = location_3d_to_region_2d(region, rv3d, obj.matrix_world @ Vector(c))
        if p is not None:
            pts.append((p.x, p.y))
    return fit_box(pts, region.width, region.height)


def part_of(obj, region, rv3d):
    box = screen_box(obj, region, rv3d) if region is not None else None
    vw, vh = (region.width, region.height) if region is not None else (1920, 1080)
    box = box or {"x": 0, "y": 0, "w": 0, "h": 0}  # shortcut: no 3D view (or off screen) gives a zero box; upgrade if workers need it
    return {"id": obj_id(obj), "name": obj.name[:80], "kind": "object", "surface": cfg("surface_id"),
            "location": bpy.context.scene.name, "selector": "object:" + obj.name,
            "box": {**box, "unit": "surface-px", "viewport": {"w": vw, "h": vh}},
            "state": {"object_type": obj.type, "box_stored": region is not None and bool(box["w"] or box["h"])}}


def project_point(obj, local, region, rv3d):
    """The 2D point (origin bottom left) of a local-space point of obj, or None when it is behind the view."""
    from bpy_extras.view3d_utils import location_3d_to_region_2d
    from mathutils import Vector
    p = location_3d_to_region_2d(region, rv3d, obj.matrix_world @ Vector(local))
    return (p.x, p.y) if p is not None else None


def spot_box(obj, local, region, rv3d):
    """A small square around the projected point, clamped inside the viewport (R4), and the viewport size."""
    vw, vh = (region.width, region.height) if region is not None else (1920, 1080)
    p = project_point(obj, local, region, rv3d) if region is not None else None
    box = fit_box([(p[0] - PIN_BOX / 2, p[1] - PIN_BOX / 2), (p[0] + PIN_BOX / 2, p[1] + PIN_BOX / 2)], vw, vh) if p else None
    return {**(box or {"x": 0, "y": 0, "w": 0, "h": 0}), "unit": "surface-px", "viewport": {"w": vw, "h": vh}}


def spot_part(obj, pid, name, kind, local, state, region, rv3d):
    box = spot_box(obj, local, region, rv3d)
    return {"id": pid, "name": name[:80], "kind": kind, "surface": cfg("surface_id"), "location": bpy.context.scene.name,
            "selector": "object:" + obj.name, "box": box,
            "state": {"object_name": obj.name, "object_type": obj.type, "local": [round(v, 5) for v in local], **state,
                      "box_stored": bool(box["w"] or box["h"])}}


def pin_part(obj, face, local, short, region, rv3d):
    """A pin: the object, the face it sits on, and the hit point in the object's own space (it follows the object when it moves)."""
    return spot_part(obj, f"{obj_id(obj)}:p:{short}", f"{obj.name[:50]}, point on face {face}", "point", local,
                     {"face_index": face}, region, rv3d)


def region_part(obj, element, indices, centroid, region, rv3d):
    """An Edit Mode selection as one part. The id comes from all the indices; the stored list stops at INDEX_MAX."""
    idx = sorted(indices)
    h = hashlib.sha1(",".join(map(str, idx)).encode()).hexdigest()[:10]
    return spot_part(obj, f"{obj_id(obj)}:sel:{h}", f"{obj.name[:50]}, {len(idx)} {element if len(idx) > 1 else element[:-1] if element == 'faces' else 'vertex'}", "region", centroid,
                     {"element": element, "indices": idx[:INDEX_MAX], "count": len(idx)}, region, rv3d)


def ray_pin(scene, depsgraph, origin, direction):
    """Cast one ray. Returns (object, face index, hit point in the object's local space), or None when it hits nothing."""
    hit, loc, _n, face, obj, _m = scene.ray_cast(depsgraph, origin, direction)
    if not hit or obj is None:
        return None
    obj = obj.original  # shortcut: the face index is from the evaluated mesh; with modifiers it can differ from the base mesh
    return obj, face, tuple(obj.matrix_world.inverted() @ loc)


def edit_selection(obj):
    """(object, 'faces' or 'vertices', indices, local centroid) for the selection of a mesh in Edit Mode, or None."""
    import bmesh
    from mathutils import Vector
    if obj is None or obj.type != "MESH" or obj.mode != "EDIT":
        return None
    bm = bmesh.from_edit_mesh(obj.data)
    faces = [f for f in bm.faces if f.select]
    element, items = ("faces", faces) if faces else ("vertices", [v for v in bm.verts if v.select])
    if not items:
        return None
    verts = {v.index: v.co for f in faces for v in f.verts} if faces else {v.index: v.co for v in items}
    c = sum(verts.values(), Vector()) / len(verts)
    return obj, element, [i.index for i in items], tuple(c)


def tree_key(tree, owner):
    """A stable key for a node tree. A material's own tree is embedded and always named 'Shader Nodetree', so it goes by
    its owner (material:Stone, world:World). A node group goes by its own name (nodegroup:Ripples)."""
    if getattr(tree, "is_embedded_data", False) and owner is None:  # a pinned editor can show a tree with no owner set
        owner = next((d for c in (bpy.data.materials, bpy.data.worlds, bpy.data.lights)
                      for d in c if getattr(d, "node_tree", None) == tree), None)
    if getattr(tree, "is_embedded_data", False) and owner is not None:
        return f"{type(owner).__name__.lower()}:{owner.name}"
    return "nodegroup:" + tree.name


def node_view(space):
    """(tree, key, owner words, group path) of the tree open in a node editor, or None when it shows no tree."""
    tree = getattr(space, "edit_tree", None)
    if tree is None:
        return None
    owner = getattr(space, "id", None)
    path = [p.node_tree.name for p in getattr(space, "path", [])][1:]  # the groups opened inside the top tree
    key = tree_key(tree, owner)
    words = f"{type(owner).__name__} {owner.name}" if owner is not None else key.replace(":", " ", 1).capitalize()
    return tree, key, words, path


def node_box(node, region):
    """The 2D box of a node in its editor region (origin bottom left) as x0, y0, x1, y1, or None.
    Node location is the top left corner in view space; dimensions are in pixels at zoom 1 (with the UI scale)."""
    if region is None or not hasattr(region, "view2d"):
        return None
    ui = bpy.context.preferences.system.ui_scale or 1.0
    loc = getattr(node, "location_absolute", node.location)
    w = (node.dimensions.x / ui) or node.width
    h = (node.dimensions.y / ui) or 100.0  # shortcut: a node never drawn (background run) has no height; 100 is a guess
    x0, y1 = region.view2d.view_to_region(loc.x, loc.y, clip=False)
    x1, y0 = region.view2d.view_to_region(loc.x + w, loc.y - h, clip=False)
    return x0, y0, x1, y1


def node_part(node, view, region):
    """A node as one part (kind tool-part). Its id is the tree key and the node name: node names are unique in a tree."""
    tree, key, words, path = view
    vw, vh = (region.width, region.height) if region is not None else (1920, 1080)
    b = node_box(node, region)
    box = fit_box([(b[0], b[1]), (b[2], b[3])], vw, vh) if b else None
    box = box or {"x": 0, "y": 0, "w": 0, "h": 0}
    label = node.label or node.name
    where = words if getattr(tree, "is_embedded_data", False) else tree.name  # "Material Stone", not "Shader Nodetree"
    return {"id": f"{key}:node:{node.name}", "name": f"{label} node, {where}"[:80], "kind": "tool-part",
            "surface": cfg("surface_id"), "location": words, "selector": f"node:{key}/{node.name}",
            "box": {**box, "unit": "surface-px", "viewport": {"w": vw, "h": vh}},
            "state": {"tree_key": key, "tree_type": tree.bl_idname, "tree_name": tree.name, "owner": words, "group_path": path,
                      "node_name": node.name, "node_type": node.bl_idname, "node_label": node.label,
                      "inputs": [i.name for i in node.inputs if i.enabled][:30],
                      "linked_inputs": [i.name for i in node.inputs if i.is_linked][:30],
                      "box_stored": bool(box["w"] or box["h"])}}


def selected_nodes(space):
    """(view, selected nodes) in a node editor, or (None, [])."""
    v = node_view(space)
    return (v, [n for n in v[0].nodes if n.select]) if v else (None, [])


# ---- stores -------------------------------------------------------------------------------------

def kit():
    return project() / ".kit"


def save_queue():
    write_atomic(kit() / "blender-queue.json", json.dumps({"queue": S["queue"]}, ensure_ascii=False, indent=1))


def read_ledger(p):
    """Two sets of ids from the changes.md rows (table under '## Rows'): status starts with DONE, and with WORKING, NEEDS, or BLOCKED."""
    try:
        lines = (p / "changes.md").read_text(encoding="utf-8").split("\n")
    except OSError:
        return set(), set()
    out, work, on = set(), set(), False
    for line in lines:
        if re.match(r"^##\s+Rows", line, re.I):
            on = True
        elif on and re.match(r"^##\s", line):
            break
        elif on and line.strip().startswith("|"):
            c = [x.strip() for x in re.sub(r"^\||\|$", "", line.strip()).split("|")]
            if len(c) >= 3 and c[2].upper().startswith("DONE"):
                out.add(c[0])
            elif len(c) >= 3 and c[2].upper().startswith(("WORKING", "NEEDS", "BLOCKED")):
                work.add(c[0])
    return out, work


def read_threads(p, notes):
    """{note id: (mtime, messages)} for the listed notes. A file is read again only when its mtime changed."""
    old, out = S["threads"], {}
    for n in notes:
        nid = str(n.get("id"))
        f = p / ".kit" / "threads" / (nid + ".json")
        try:
            m = f.stat().st_mtime_ns
        except OSError:
            continue
        if nid in old and old[nid][0] == m:
            out[nid] = old[nid]
            continue
        d = read_json(f, {})
        msgs = d.get("messages", []) if isinstance(d, dict) else []
        out[nid] = (m, [x for x in msgs if isinstance(x, dict) and x.get("from") in ("agent", "person") and isinstance(x.get("text"), str)])
    return out


def messages(nid):
    return S["threads"].get(str(nid), (0, []))[1]


def ids_of(nid):
    return {str(m.get("id")) for m in messages(nid)}


def has_new(nid):
    """An agent message the person has not seen: its id is not in the set kept when the thread was last open."""
    seen = S["read"].get(str(nid), set())
    return any(m["from"] == "agent" and str(m.get("id")) not in seen for m in messages(nid))


def who(m):
    a = cfg("agent")
    return ("✳ Claude" if a.lower() == "claude" else a) if m["from"] == "agent" else "You"


def read_questions(p):
    out = []
    for f in sorted((p / "ask").glob("*.json")) if (p / "ask").is_dir() else []:
        q = read_json(f, None)
        if isinstance(q, dict) and q.get("text") and q.get("answer") is None:
            out.append({**q, "id": f.stem})
    return out


def refresh():
    """Read every store once. Called by the timer and after each operator."""
    p = project()
    if p is None:
        S.update(queue=[], notes=[], threads={}, done=set(), working=set(), spots=[], nodes=[], pins=[], questions=[], marks={}, asks=set(), loaded=None)
        return
    if S["loaded"] != str(p):
        S["queue"] = read_json(p / ".kit" / "blender-queue.json", {}).get("queue", [])
        S["loaded"] = str(p)
        S["wait_left"] = WAIT if S["queue"] else None
        S["read"] = {k: set(v) for k, v in read_json(p / ".kit" / "blender-read.json", {}).items() if isinstance(v, list)}
    S["notes"] = read_json(p / ".kit" / "notes.json", {}).get("notes", [])
    S["threads"] = read_threads(p, S["notes"])
    open_id = getattr(bpy.context.window_manager, "afl_thread", "")
    if open_id in S["threads"] and S["read"].get(open_id) != ids_of(open_id):  # a thread that is open counts as read
        mark_read(open_id)
    S["done"], S["working"] = read_ledger(p)
    if S.get("seen_for") != str(p):  # notes that were DONE before this file opened get no new stamp
        S["seen_for"] = str(p)
        for i in S["done"]:
            S["done_seen"].setdefault(i, -1e9)
    S["questions"] = read_questions(p)
    marks, now, rank = {}, time.monotonic(), {"done": 0, "sent": 1, "working": 2}
    for n in S["notes"]:  # a later open note beats an earlier DONE one; working beats sent
        st = "done" if n.get("id") in S["done"] else "working" if n.get("id") in S["working"] else "sent"
        if st == "done" and now - S["done_seen"].setdefault(n["id"], now) > DONE_SHOW:
            continue  # the stamp has shown; the note stays in the panel list
        for part in n.get("parts", []):
            if rank[st] > rank.get(marks.get(part["id"]), -1):
                marks[part["id"]] = st
    for n in S["queue"]:
        for part in n["parts"]:
            marks[part["id"]] = "queued"
    S["spots"] = list({part["id"]: (part, marks[part["id"]]) for n in [*S["notes"], *S["queue"]] for part in n.get("parts", [])
                       if part.get("kind") in ("point", "region") and part["id"] in marks}.values())
    S["nodes"] = list({part["id"]: (part, marks[part["id"]]) for n in [*S["notes"], *S["queue"]] for part in n.get("parts", [])
                       if part.get("kind") == "tool-part" and part.get("state", {}).get("tree_key") and part["id"] in marks}.values())
    if marks != S["marks"]:
        redraw()
    S["marks"] = marks
    keys = {x for q in S["questions"] for x in [q.get("point")] if x}
    S["asks"] = {obj_id(o) for o in bpy.data.objects if o.name in keys or o.get("afl_id") in keys}


WORDS = {"queued": "◐ WAIT", "sent": "◐ SENT", "working": "◐ WORKING", "done": "✔ DONE"}


def redraw():
    """Ask every 3D view to draw again (a mark changed)."""
    for w in bpy.context.window_manager.windows:
        for a in w.screen.areas:
            if a.type in ("VIEW_3D", "NODE_EDITOR"):
                a.tag_redraw()


def object_state(obj):
    """The mark for one object: '◐ WAIT', '◐ SENT', '◐ WORKING', '✔ DONE', or ''."""
    return WORDS.get(S["marks"].get(obj.get("afl_id")), "")


def note_word(n):
    return "◐ WAIT" if n in S["queue"] else "✔ DONE" if n.get("id") in S["done"] else \
        "◐ WORKING" if n.get("id") in S["working"] else "◐ SENT"


# ---- actions ------------------------------------------------------------------------------------

def refuse(reason):
    say("✖ " + reason)
    return False


def add_note(text, objs, region=None, rv3d=None, pins=(), sel=None, nodes=()):
    """Put one note in the queue. A refusal keeps the text (the caller leaves the field alone).
    pins: (object name, face, local point, short id) for each pin. sel: edit_selection() of the mesh in Edit Mode.
    nodes: node parts made by node_part()."""
    if project() is None:
        return refuse("Save the file first")
    text = text.strip()
    if not text:
        return refuse("Write a note first")
    if not objs and not pins and not sel and not nodes:
        return refuse("Select an object or a node, mark a point, or select part of a mesh first")
    if len(text) > TEXT_MAX:
        return refuse(f"The note has {len(text)} characters. {TEXT_MAX} at most. Your words are kept")
    if len(objs) + len(pins) + bool(sel) + len(nodes) > PARTS_MAX:
        return refuse(f"{len(objs) + len(pins) + bool(sel) + len(nodes)} parts are marked. {PARTS_MAX} at most. Your words are kept")
    gone = [name for name, *_ in pins if name not in bpy.data.objects]
    if gone:
        return refuse(f"The object of a pin is gone or renamed: {gone[0]}. Clear the pins and mark again")
    parts = [part_of(o, region, rv3d) for o in objs]
    parts += [pin_part(bpy.data.objects[name], face, local, short, region, rv3d) for name, face, local, short in pins]
    if sel:
        parts.append(region_part(*sel[:4], region, rv3d))
    parts += list(nodes)
    note = {"id": str(uuid.uuid4()), "text": text, "parts": parts,
            "created": now_iso(), "status": "waiting"}
    size = len(json.dumps(note, ensure_ascii=False).encode("utf-8"))
    if size > NOTE_MAX:
        return refuse(f"The note is {size} bytes. {NOTE_MAX} at most. Your words are kept")
    S["queue"].append(note)
    try:
        save_queue()
    except OSError as e:
        S["queue"].pop()
        return refuse(f"The note was not saved: {e}. Your words are kept")
    S["wait_left"] = WAIT
    say("◐ Note added. It goes after a short wait")
    refresh()
    return True


# The same text is LEDGER_SEED in mcp/adapters/blender.py (this file cannot import it); scripts/blender_check.py compares them.
LEDGER_SEED = """# Blender change ledger

One row for each note from the Blender add-on. The worker adds the row when it collects the note,
with the note id in the # column, and calls the mark_done tool when the change is made.
The add-on shows "✔ DONE" on the objects of each row whose Status starts with DONE.

## Rows
| # | Request | Status | Where |
|---|---|---|---|
"""


def send_now():
    """Write the queued notes to notes.json whole (status waiting, wait ended), then ring the doorbell."""
    if project() is None:
        return refuse("Save the file first")
    if S["ring"]["state"] == "sending":
        return refuse("A send is still running. Wait for it")
    if not S["queue"]:
        if S["unrung"]:
            return ring(S["unrung"])
        return refuse("No note is waiting")
    f = kit() / "notes.json"
    cur = read_json(f, {"notes": []})
    notes = cur.get("notes", []) if isinstance(cur, dict) else []
    try:
        write_atomic(f, json.dumps({"surface": cfg("surface_id"), "updated": now_iso(), "notes": notes + S["queue"]},
                                   ensure_ascii=False, indent=1))
    except OSError as e:
        return refuse(f"Not sent: {e}. The notes are kept")
    led = project() / "changes.md"
    if not led.exists():  # mark_done needs this ledger; without it the worker must invent one
        try:
            write_atomic(led, LEDGER_SEED)
        except OSError:
            pass  # the notes are sent; the worker can still make the ledger
    n = len(S["queue"])
    S["queue"], S["wait_left"] = [], None
    try:
        save_queue()
    except OSError:
        pass  # the notes are in notes.json already; a stale queue file only repeats them as a conflict-free resend
    refresh()
    return ring(n)


def reply_to(nid, text):
    """Add the person's message to the note's thread, then ring the doorbell (a count only, never the text).
    The file is read again right before it is written, so an agent message written a moment ago is kept.
    shortcut: the server can still write between our read and our rename, and its message is then lost; upgrade to a lock file if that shows up."""
    p = project()
    if p is None:
        return refuse("Save the file first")
    text = text.strip()
    if not text:
        return refuse("Write a reply first")
    if len(text) > THREAD_TEXT:
        return refuse(f"The reply has {len(text)} characters. {THREAD_TEXT} at most. The text is kept")
    f = p / ".kit" / "threads" / (str(nid) + ".json")
    try:
        cur = json.loads(f.read_text(encoding="utf-8")) if f.exists() else {"note": nid, "messages": []}
    except (OSError, ValueError):
        cur = None
    if not isinstance(cur, dict) or not isinstance(cur.get("messages"), list):
        return refuse(f"{f.name} is damaged. The text is kept. Fix or delete the file")
    msgs = cur["messages"] + [{"id": "p" + uuid.uuid4().hex[:8], "from": "person", "text": text, "at": now_iso()}]
    try:
        write_atomic(f, json.dumps({"note": nid, "messages": msgs[-THREAD_KEEP:]}, ensure_ascii=False, indent=1))
    except OSError as e:
        return refuse(f"Not sent: {e}. The text is kept")
    refresh()
    return ring(1, "reply")


def toggle_thread(wm, nid):
    """Open the thread of this note (one at a time), or close it when it is open. Opening clears NEW."""
    wm.afl_thread = "" if wm.afl_thread == nid else nid
    if wm.afl_thread:
        mark_read(nid)


def mark_read(nid):
    """Remember what the person has seen, in .kit/blender-read.json, so NEW survives a Blender restart."""
    S["read"][nid] = ids_of(nid)
    try:
        write_atomic(kit() / "blender-read.json", json.dumps({k: sorted(v) for k, v in S["read"].items()}))
    except OSError:
        pass  # best effort: NEW shows again after a restart


def ring(count, what="note(s)"):
    """Ring the doorbell in a thread: the surface id and a count only, never note text."""
    token = cfg("doorbell_token")
    if not token:
        S["unrung"] = 0
        say(f"◐ {count} {what} saved in .kit. No doorbell token in the add-on settings, so the worker is not rung")
        return True
    S["ring"], S["unrung"] = {"state": "sending", "what": what}, count
    body = json.dumps({"surface": cfg("doorbell_name"), "count": count}).encode()
    req = urllib.request.Request(cfg("doorbell_url").rstrip("/") + "/ring", data=body, method="POST",
                                 headers={"Authorization": "Bearer " + token, "Content-Type": "application/json"})

    def run():
        try:
            with urllib.request.urlopen(req, timeout=8) as r:
                S["ring"] = {"state": "ok" if 200 <= r.status < 300 else "fail", "err": f"HTTP {r.status}"}
        except Exception as e:  # any failure shows in the panel; the notes stay saved
            S["ring"] = {"state": "fail", "err": str(e)[:120]}
    threading.Thread(target=run, daemon=True).start()
    say(f"◐ {count} {what} sent. Ringing the worker")
    return True


def finish_ring():
    r = S["ring"]
    if r["state"] == "ok":
        S["unrung"] = 0
        say("✔ Sent. The worker was rung")
    elif r["state"] == "fail":
        say(f"✖ The doorbell did not answer: {r['err']}. Your {r.get('what', 'note(s)')} saved. Click Send now to ring again")
    else:
        return
    S["ring"] = {"state": "idle"}


def delete_note(nid):
    p = project()
    if p is None:
        return refuse("Save the file first")
    S["queue"] = [n for n in S["queue"] if n["id"] != nid]
    if S["edit"] == nid:
        S["edit"] = None
    f = p / ".kit" / "notes.json"
    cur = read_json(f, None)
    try:
        save_queue()
        if isinstance(cur, dict) and any(n.get("id") == nid for n in cur.get("notes", [])):
            cur["notes"] = [n for n in cur["notes"] if n.get("id") != nid]
            write_atomic(f, json.dumps(cur, ensure_ascii=False, indent=1))
    except OSError as e:
        return refuse(f"Not deleted: {e}")
    refresh()
    if not S["queue"]:
        S["wait_left"] = None
    return True


def delete_all():
    """Every note that is not DONE, with its marks."""
    for n in [*S["queue"], *[n for n in S["notes"] if n.get("id") not in S["done"]]]:
        if not delete_note(n["id"]):
            return False
    say("◐ All open notes deleted")
    return True


def answer(qid, text):
    p = project()
    if p is None:
        return refuse("Save the file first")
    text = text.strip()
    f = p / "ask" / (qid + ".json")
    q = read_json(f, None)
    if not text or not isinstance(q, dict):
        return refuse("Write an answer first" if not text else "The question is gone")
    q["answer"], q["answeredAt"] = text[:400], now_iso()
    try:
        write_atomic(f, json.dumps(q, ensure_ascii=False, indent=1))
    except OSError as e:
        return refuse(f"The answer was not saved: {e}")
    say("✔ Answer sent")
    refresh()
    return True


# ---- the timer ----------------------------------------------------------------------------------

def tick(dt=1.0):
    """Called every second: the wait, the ring result, and (every 2 s) the files. Never raises."""
    try:
        finish_ring()
        S["n"] += 1
        if S["n"] % 2 == 0 or S["loaded"] is None:
            refresh()
        paused = S["edit"] is not None or bool(getattr(bpy.context.window_manager, "afl_text", ""))
        if S["paused"] and not paused and S["queue"]:
            S["wait_left"] = WAIT  # the full wait starts again when the person leaves that view
        S["paused"] = paused
        if S["queue"] and S["wait_left"] is not None and not paused and S["ring"]["state"] != "sending":
            S["wait_left"] -= dt
            if S["wait_left"] <= 0:
                send_now()
        S["err"] = None
    except Exception as e:
        S["err"] = str(e)
    for w in bpy.context.window_manager.windows:
        for a in w.screen.areas:
            a.tag_redraw()
    return 1.0


def timer():
    return tick()


# ---- the overlay --------------------------------------------------------------------------------

def draw_spot(shader, blf, p, kind, word):
    """A diamond at the 2D point p (shape) and the mark word beside it. Blue for DONE and a pending pin, orange for the rest."""
    from gpu_extras.batch import batch_for_shader
    if p is None:
        return
    col = BLUE if kind in ("done", "pin") else ORANGE
    x, y = p
    shader.bind()
    shader.uniform_float("color", col)
    gpu.state.line_width_set(2.0)
    batch_for_shader(shader, "LINE_LOOP", {"pos": [(x, y - 7), (x + 7, y), (x, y + 7), (x - 7, y)]}).draw(shader)
    blf.size(0, 14)
    blf.color(0, *col)
    blf.position(0, x + 11, y - 5, 0)
    blf.draw(0, word)


def draw_cb():
    try:
        import blf
        from gpu_extras.batch import batch_for_shader
        ctx = bpy.context
        region, rv3d = ctx.region, ctx.region_data
        if rv3d is None or not S["marks"] and not S["asks"] and not S["pins"]:
            return
        shader = gpu.shader.from_builtin("UNIFORM_COLOR")
        for o in bpy.data.objects:
            aid = o.get("afl_id")
            kind = "ask" if aid in S["asks"] else S["marks"].get(aid)
            if not kind or not o.visible_get():
                continue
            b = screen_box(o, region, rv3d)
            if not b:
                continue
            x0, y0, x1, y1 = b["x"], region.height - b["y"] - b["h"], b["x"] + b["w"], region.height - b["y"]
            col = BLUE if kind == "done" else ORANGE
            word = {**WORDS, "ask": "? ASKS"}[kind]
            shader.bind()
            shader.uniform_float("color", col)
            gpu.state.line_width_set(2.0)
            for prim, pts in (("LINE_LOOP", [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]),
                              ("LINE_STRIP", [(x0 + 4, y1 + 9), (x0 + 9, y1 + 3), (x0 + 18, y1 + 16)]) if kind == "done" else
                              ("LINE_LOOP", [(x0 + 11, y1 + 3), (x0 + 18, y1 + 10), (x0 + 11, y1 + 17), (x0 + 4, y1 + 10)])):
                batch_for_shader(shader, prim, {"pos": pts}).draw(shader)
            blf.size(0, 14)
            blf.color(0, *col)
            blf.position(0, x0 + 24, y1 + 6, 0)
            blf.draw(0, f"{word}  {o.name}")
        by_id = {o.get("afl_id"): o for o in bpy.data.objects if o.get("afl_id")}
        for part, kind in S["spots"]:  # a pin or an Edit Mode selection: a diamond at its point, and the mark word
            o = by_id.get(part["id"].split(":")[0])
            if o is not None and o.visible_get():
                draw_spot(shader, blf, project_point(o, part["state"]["local"], region, rv3d), kind, WORDS[kind])
        for name, face, local, _short in S["pins"]:  # pins not sent yet: blue, "◇ PIN"
            o = bpy.data.objects.get(name)
            if o is not None and o.visible_get():
                draw_spot(shader, blf, project_point(o, local, region, rv3d), "pin", "◇ PIN")
    except Exception as e:
        S["draw_err"] = str(e)[:120]  # shown in the panel; one bad frame must not spam the console


def draw_node_cb():
    """In a node editor: a frame and the mark word on each node of an open or recent note, as in the 3D view."""
    try:
        import blf
        from gpu_extras.batch import batch_for_shader
        ctx = bpy.context
        v = node_view(ctx.space_data) if S["marks"] else None
        if v is None:
            return
        shader = gpu.shader.from_builtin("UNIFORM_COLOR")
        for part, kind in S["nodes"]:
            if part["state"].get("tree_key") != v[1]:
                continue
            node = v[0].nodes.get(part["state"].get("node_name", ""))
            b = node_box(node, ctx.region) if node is not None else None
            if not b:
                continue
            x0, y0, x1, y1 = b[0] - 4, b[1] - 4, b[2] + 4, b[3] + 4
            col = BLUE if kind == "done" else ORANGE
            shader.bind()
            shader.uniform_float("color", col)
            gpu.state.line_width_set(2.0)
            batch_for_shader(shader, "LINE_LOOP", {"pos": [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]}).draw(shader)
            blf.size(0, 14)
            blf.color(0, *col)
            blf.position(0, x0, y1 + 6, 0)
            blf.draw(0, WORDS[kind])
    except Exception as e:
        S["draw_err"] = str(e)[:120]


# ---- the interface ------------------------------------------------------------------------------

def hotkey_text(op=None):
    """A key as the person has it now (from their key config), like 'Ctrl+Alt+N', or ''. Default: the start key."""
    op = op or HOTKEY_OP
    kcs = bpy.context.window_manager.keyconfigs
    for kc in (kcs.user, kcs.addon):  # the user copy has the person's edits; the add-on copy is the fallback
        km = kc.keymaps.get("3D View") if kc else None
        for k in (km.keymap_items if km else []):
            if k.idname == op and k.active:
                return "+".join([n for n, on in (("Ctrl", k.ctrl), ("Alt", k.alt), ("Shift", k.shift), ("Cmd", k.oskey)) if on] + [k.type])
    return ""


def view_ctx(context):
    a = context.area
    if a is not None and a.type == "VIEW_3D" and context.space_data is not None:
        for r in a.regions:
            if r.type == "WINDOW":
                return r, context.space_data.region_3d
    return None, None


class AFL_OT_send(bpy.types.Operator):
    bl_idname = "afl.send"
    bl_label = "Send"
    bl_description = "Add a note about the selected objects. It goes after the wait"

    def execute(self, context):
        wm = context.window_manager
        if context.area is not None and context.area.type == "NODE_EDITOR":
            view, chosen = selected_nodes(context.space_data)
            reg = next((r for r in context.area.regions if r.type == "WINDOW"), None)
            parts = [node_part(n, view, reg) for n in chosen]
            if not parts:
                refuse("Select one or more nodes first")
            elif add_note(wm.afl_text, [], nodes=parts):
                wm.afl_text, S["paused"] = "", False
            return {"FINISHED"}
        region, rv3d = view_ctx(context)
        sel = edit_selection(context.object)
        objs = [o for o in context.selected_objects if not (sel and o is sel[0])]  # the selection replaces its object
        if add_note(wm.afl_text, objs, region, rv3d, S["pins"], sel):
            # Only the text and the sent pins clear. Point mode (S["point_mode"]) stays on for the next note.
            wm.afl_text = ""
            S["paused"], S["pins"] = False, []
        return {"FINISHED"}


class AFL_OT_point(bpy.types.Operator):
    bl_idname = "afl.point"
    bl_label = "Point"
    bl_description = "Click on a mesh in the viewport to put a pin on it. Esc, or this button again, ends it"

    def invoke(self, context, event):
        if S["point_mode"]:  # the button again: the running modal sees the flag and ends
            S["point_mode"] = False
            return {"FINISHED"}
        if view_ctx(context)[0] is None:
            say("✖ Point mode needs a 3D viewport")
            return {"CANCELLED"}
        S["point_mode"] = True
        say("◐ Point mode: click on a mesh. Esc ends it")
        context.window.cursor_modal_set("CROSSHAIR")
        context.window_manager.modal_handler_add(self)
        return {"RUNNING_MODAL"}

    def end(self, context):
        S["point_mode"] = False
        context.window.cursor_modal_restore()
        say("◐ Point mode ended")
        return {"FINISHED"}

    def modal(self, context, event):
        if not S["point_mode"] or event.type == "ESC":
            return self.end(context)
        region, rv3d = view_ctx(context)
        if event.type != "LEFTMOUSE" or region is None:
            return {"PASS_THROUGH"}
        x, y = event.mouse_x - region.x, event.mouse_y - region.y
        if not (0 <= x < region.width and 0 <= y < region.height):
            return {"PASS_THROUGH"}  # a click on the sidebar still works its buttons
        if event.value == "PRESS":
            self.click(context, region, rv3d, (x, y))
        return {"RUNNING_MODAL"}  # the click never reaches the selection tool

    def click(self, context, region, rv3d, xy):
        from bpy_extras.view3d_utils import region_2d_to_origin_3d, region_2d_to_vector_3d
        if len(S["pins"]) >= PARTS_MAX:
            return refuse(f"{PARTS_MAX} pins at most. Send the note or clear the pins")
        got = ray_pin(context.scene, context.evaluated_depsgraph_get(), region_2d_to_origin_3d(region, rv3d, xy),
                      region_2d_to_vector_3d(region, rv3d, xy))
        if got is None:
            say("◐ Nothing under that click. No pin added")
        else:
            obj, face, local = got
            S["pins"].append((obj.name, face, local, uuid.uuid4().hex[:8]))
            say(f"◐ Pin on {obj.name}, face {face}")
        redraw()


class AFL_OT_pin_here(bpy.types.Operator):
    bl_idname = "afl.pin_here"
    bl_label = "Pin here"
    bl_description = "Hold Alt and click on a mesh to put a pin on it. No mode to start or end"

    @classmethod
    def poll(cls, context):
        return context.mode == "OBJECT"  # in Edit Mode Alt+click stays Blender's own loop select

    def invoke(self, context, event):
        region, rv3d = view_ctx(context)
        if region is None:
            return {"PASS_THROUGH"}
        x, y = event.mouse_x - region.x, event.mouse_y - region.y
        if not (0 <= x < region.width and 0 <= y < region.height):
            return {"PASS_THROUGH"}
        AFL_OT_point.click(self, context, region, rv3d, (x, y))  # the same code as a Point mode click
        return {"FINISHED"}


class AFL_OT_clear_pins(bpy.types.Operator):
    bl_idname = "afl.clear_pins"
    bl_label = "Clear pins"
    bl_description = "Remove the pins that are not sent yet"

    def execute(self, context):
        S["pins"] = []
        redraw()
        return {"FINISHED"}


class AFL_OT_send_now(bpy.types.Operator):
    bl_idname = "afl.send_now"
    bl_label = "Send now"
    bl_description = "End the wait and send the notes at once"

    def execute(self, context):
        send_now()
        return {"FINISHED"}


class AFL_OT_edit(bpy.types.Operator):
    bl_idname = "afl.edit"
    bl_label = "Edit"
    note_id: bpy.props.StringProperty()

    def execute(self, context):
        n = next((n for n in S["queue"] if n["id"] == self.note_id), None)
        if n is None:
            refuse("Only a note that has not gone yet can be edited")
        else:
            S["edit"], context.window_manager.afl_text = n["id"], n["text"]
        return {"FINISHED"}


class AFL_OT_save_edit(bpy.types.Operator):
    bl_idname = "afl.save_edit"
    bl_label = "Save edit"

    def execute(self, context):
        wm = context.window_manager
        n = next((n for n in S["queue"] if n["id"] == S["edit"]), None)
        text = wm.afl_text.strip()
        if n is None or not text or len(text) > TEXT_MAX:
            refuse("The edit was not saved. Write 1 to %d characters. Your words are kept" % TEXT_MAX)
            return {"FINISHED"}
        n["text"] = text
        try:
            save_queue()
        except OSError as e:
            refuse(f"The edit was not saved: {e}")
            return {"FINISHED"}
        S["edit"], wm.afl_text, S["wait_left"] = None, "", WAIT
        say("◐ Note changed")
        return {"FINISHED"}


class AFL_OT_cancel_edit(bpy.types.Operator):
    bl_idname = "afl.cancel_edit"
    bl_label = "Cancel"

    def execute(self, context):
        S["edit"], context.window_manager.afl_text, S["wait_left"] = None, "", WAIT
        return {"FINISHED"}


class AFL_OT_delete(bpy.types.Operator):
    bl_idname = "afl.delete"
    bl_label = "Delete"
    note_id: bpy.props.StringProperty()

    def execute(self, context):
        delete_note(self.note_id)
        return {"FINISHED"}


class AFL_OT_delete_all(bpy.types.Operator):
    bl_idname = "afl.delete_all"
    bl_label = "Delete all"
    bl_description = "Delete every note that is not DONE"

    def execute(self, context):
        delete_all()
        return {"FINISHED"}


class AFL_OT_answer(bpy.types.Operator):
    bl_idname = "afl.answer"
    bl_label = "Answer"
    qid: bpy.props.StringProperty()
    choice: bpy.props.StringProperty()  # empty: use the text field

    def execute(self, context):
        wm = context.window_manager
        if answer(self.qid, self.choice or wm.afl_answer) and not self.choice:
            wm.afl_answer = ""
        return {"FINISHED"}


class AFL_OT_thread(bpy.types.Operator):
    bl_idname = "afl.thread"
    bl_label = "Thread"
    bl_description = "Show or hide the back and forth with the worker on this note"
    note_id: bpy.props.StringProperty()

    def execute(self, context):
        toggle_thread(context.window_manager, self.note_id)
        return {"FINISHED"}


class AFL_OT_reply(bpy.types.Operator):
    bl_idname = "afl.reply"
    bl_label = "Reply"
    note_id: bpy.props.StringProperty()

    def execute(self, context):
        wm = context.window_manager
        if reply_to(self.note_id, wm.afl_reply):
            wm.afl_reply = ""
        return {"FINISHED"}


class AFL_Prefs(bpy.types.AddonPreferences):
    bl_idname = ADDON
    surface_id: bpy.props.StringProperty(name="Surface id", default=DEFAULTS["surface_id"],
                                         description="The id in surfaces.json")
    doorbell_url: bpy.props.StringProperty(name="Doorbell address", default=DEFAULTS["doorbell_url"])
    doorbell_name: bpy.props.StringProperty(name="Doorbell surface name", default=DEFAULTS["doorbell_name"],
                                            description="The name field of this surface in doorbell.json")
    doorbell_token: bpy.props.StringProperty(name="Doorbell token", subtype="PASSWORD",
                                             description="The token of this surface in doorbell.json")
    agent: bpy.props.StringProperty(name="AI agent", default=DEFAULTS["agent"])

    def draw(self, context):
        for k in ("surface_id", "doorbell_url", "doorbell_name", "doorbell_token", "agent"):
            self.layout.prop(self, k)
        import rna_keymap_ui  # the person changes the start key here
        kc = context.window_manager.keyconfigs.user
        km = kc.keymaps.get("3D View") if kc else None
        for kmi in (km.keymap_items if km else []):
            if kmi.idname in (HOTKEY_OP, "afl.pin_here"):
                rna_keymap_ui.draw_kmi([], kc, km, kmi, self.layout, 0)


class AFL_PT_panel(bpy.types.Panel):
    bl_label = "Telic"
    bl_idname = "AFL_PT_panel"
    bl_space_type = "VIEW_3D"
    bl_region_type = "UI"
    bl_category = "Telic"

    def draw_header(self, context):
        a = cfg("agent")
        self.layout.label(text=("✳ Claude" if a.lower() == "claude" else a))

    def draw(self, context):
        lay, wm = self.layout, context.window_manager
        if project() is None:
            lay.label(text="✖ Save the file first")
            return
        if S["err"]:
            lay.label(text="✖ Add-on error: " + S["err"])
        if S["draw_err"]:
            lay.label(text="✖ Overlay failed: " + S["draw_err"])
        if context.area is not None and context.area.type == "NODE_EDITOR":
            return panel_nodes(context, lay, wm)
        sel = [o.name for o in context.selected_objects]
        lay.label(text=("Selected: " + ", ".join(sel[:3]) + (f" +{len(sel) - 3}" if len(sel) > 3 else "")) if sel
                  else "Select objects, or press Point")
        ob = context.object
        if ob is not None and ob.type == "MESH" and ob.mode == "EDIT":
            m = ob.data
            lay.label(text=f"Edit selection: {m.total_face_sel} faces" if m.total_face_sel else
                      f"Edit selection: {m.total_vert_sel} vertices" if m.total_vert_sel else "Edit Mode: select faces or vertices to mark them")
        if S["pins"]:
            names = {}
            for name, *_ in S["pins"]:
                names[name] = names.get(name, 0) + 1
            row = lay.row(align=True)
            row.label(text="◇ " + ", ".join(f"{c} point{'s' if c > 1 else ''} on {n}" for n, c in list(names.items())[:3]))
            row.operator("afl.clear_pins", text="Clear pins")
        lay.prop(wm, "afl_text", text="")
        if hotkey_text():
            lay.label(text=f"Key to start: {hotkey_text()} · Pin anytime: {hotkey_text('afl.pin_here').replace('LEFTMOUSE', 'click')}")
        row = lay.row(align=True)
        if S["edit"]:
            row.operator("afl.save_edit", text="Save edit")
            row.operator("afl.cancel_edit", text="Cancel")
        else:
            row.operator("afl.send", text="Send")
            row.operator("afl.point", text="Point (Esc ends)" if S["point_mode"] else "Point", depress=S["point_mode"])
        panel_tail(lay, wm)


def panel_nodes(context, lay, wm):
    view, chosen = selected_nodes(context.space_data)
    if view is None:
        lay.label(text="Open a material or a Geometry Nodes tree")
    else:
        names = [n.label or n.name for n in chosen]
        lay.label(text=("Nodes: " + ", ".join(names[:3]) + (f" +{len(names) - 3}" if len(names) > 3 else "")) if names
                  else f"Select nodes in {view[2]}")
    lay.prop(wm, "afl_text", text="")
    row = lay.row(align=True)
    if S["edit"]:
        row.operator("afl.save_edit", text="Save edit")
        row.operator("afl.cancel_edit", text="Cancel")
    else:
        row.operator("afl.send", text="Send")
    panel_tail(lay, wm)


def panel_tail(lay, wm):
    if S["queue"]:
        lay.label(text=f"◐ {len(S['queue'])} note(s) wait" + (", paused" if S["paused"] else ""))  # no seconds shown on purpose
    if S["msg"]:
        lay.label(text=S["msg"])
    for q in S["questions"]:
        box = lay.box()
        box.label(text="? " + q["text"])
        choices = q.get("choices") or []
        for c in choices:
            op = box.operator("afl.answer", text=c)
            op.qid, op.choice = q["id"], c
        if not choices:
            box.prop(wm, "afl_answer", text="")
            op = box.operator("afl.answer", text="Answer")
            op.qid, op.choice = q["id"], ""


def wrap(text, width=34, lines=3):
    """Short lines for the narrow sidebar; the last line ends in ... when text is cut."""
    words, out, cur = text.split(), [], ""
    for w in words:
        if len(cur) + len(w) + 1 > width and cur:
            out.append(cur)
            cur = ""
        cur = (cur + " " + w).strip()
    out.append(cur)
    return out[:lines - 1] + [out[lines - 1] + " ..."] if len(out) > lines else out


class AFL_PT_notes(bpy.types.Panel):
    """The notes list as its own sub-panel, so it collapses with its header arrow."""
    bl_label = ""
    bl_idname = "AFL_PT_notes"
    bl_space_type = "VIEW_3D"
    bl_region_type = "UI"
    bl_category = "Telic"
    bl_parent_id = "AFL_PT_panel"

    @classmethod
    def poll(cls, context):
        return project() is not None

    def draw_header(self, context):
        open_n = len(S["queue"]) + sum(1 for n in S["notes"] if n.get("id") not in S["done"])
        done_n = sum(1 for n in S["notes"] if n.get("id") in S["done"])
        self.layout.label(text=f"Notes · {open_n} open · {done_n} done")

    def draw(self, context):
        lay, wm = self.layout, context.window_manager
        open_notes = [*S["queue"], *[n for n in S["notes"] if n.get("id") not in S["done"]]]
        done = [n for n in S["notes"] if n.get("id") in S["done"]]
        if open_notes:
            row = lay.row(align=True)
            row.operator("afl.send_now")
            row.operator("afl.delete_all")
        else:
            lay.label(text="No open notes")
        for n in open_notes:
            note_box(lay, n)
        if done:
            lay.prop(wm, "afl_show_done", text=f"Show {len(done)} done", toggle=True)
            if wm.afl_show_done:
                for n in done:
                    note_box(lay, n)


def note_box(lay, n):
    box = lay.box()
    col = box.column(align=True)
    row = col.row(align=True)
    names = ", ".join(p["name"] for p in n.get("parts", [])[:2]) + (" +" if len(n.get("parts", [])) > 2 else "")
    row.label(text=f"{note_word(n)}  {names}")
    if n in S["queue"]:
        row.operator("afl.edit", text="", icon="GREASEPENCIL").note_id = n["id"]
    row.operator("afl.delete", text="", icon="X").note_id = n["id"]
    for line in wrap(n["text"]):
        col.label(text=line)
    nid, msgs = str(n["id"]), messages(n["id"])
    if msgs:
        for line in wrap(f"{who(msgs[-1])}: {msgs[-1]['text']}", 34, 2):
            col.label(text=line)
        col.label(text=f"{len(msgs)} message{'s' if len(msgs) > 1 else ''}")
    if n not in S["queue"]:
        wm = bpy.context.window_manager
        row = col.row(align=True)
        row.operator("afl.thread", text="Thread", depress=wm.afl_thread == nid).note_id = nid
        if has_new(nid):  # shape + word
            row.label(text="● NEW")  # no theme color icon: its swatch holds red
        if wm.afl_thread == nid:
            tb = box.box()
            shown = msgs[-THREAD_SHOW:]
            if len(msgs) > len(shown):
                tb.label(text=f"{len(msgs) - len(shown)} earlier")
            for m in shown:
                for line in wrap(f"{who(m)}: {m['text']}", 34, 8):
                    tb.label(text=line)
            tb.prop(wm, "afl_reply", text="")
            tb.operator("afl.reply", text="Reply").note_id = nid

class AFL_PT_node_panel(bpy.types.Panel):
    """The same panel in the Shader and Geometry Node editors."""
    bl_label = "Telic"
    bl_idname = "AFL_PT_node_panel"
    bl_space_type = "NODE_EDITOR"
    bl_region_type = "UI"
    bl_category = "Telic"
    draw_header, draw = AFL_PT_panel.draw_header, AFL_PT_panel.draw


class AFL_PT_node_notes(bpy.types.Panel):
    bl_label = ""
    bl_idname = "AFL_PT_node_notes"
    bl_space_type = "NODE_EDITOR"
    bl_region_type = "UI"
    bl_category = "Telic"
    bl_parent_id = "AFL_PT_node_panel"
    poll, draw_header, draw = AFL_PT_notes.poll, AFL_PT_notes.draw_header, AFL_PT_notes.draw


CLASSES = (AFL_Prefs, AFL_OT_send, AFL_OT_point, AFL_OT_pin_here, AFL_OT_clear_pins, AFL_OT_send_now, AFL_OT_edit, AFL_OT_save_edit, AFL_OT_cancel_edit,
           AFL_OT_delete, AFL_OT_delete_all, AFL_OT_answer, AFL_OT_thread, AFL_OT_reply, AFL_PT_panel, AFL_PT_notes,
           AFL_PT_node_panel, AFL_PT_node_notes)
_handle = None
_node_handle = None
HOTKEY_OP = "afl.point"   # the key starts Point mode, the same as the Point button
_keys = []                # (keymap, item) pairs we added; unregister removes them


@persistent
def on_load(_):
    S["loaded"] = None
    S["msg"] = ""


def register():
    global _handle, _node_handle
    for c in CLASSES:
        bpy.utils.register_class(c)
    bpy.types.WindowManager.afl_text = bpy.props.StringProperty(name="Note", description="Your note about the selected objects")
    bpy.types.WindowManager.afl_answer = bpy.props.StringProperty(name="Answer")
    bpy.types.WindowManager.afl_thread = bpy.props.StringProperty(name="Open thread", description="The note whose thread is open")
    bpy.types.WindowManager.afl_reply = bpy.props.StringProperty(name="Reply", description="Your reply to the worker on this note")
    bpy.types.WindowManager.afl_show_done = bpy.props.BoolProperty(name="Show done notes", default=False)
    kc = bpy.context.window_manager.keyconfigs.addon
    if kc:  # no add-on key config in some background runs: then there is no key, and the button still works
        km = kc.keymaps.new(name="3D View", space_type="VIEW_3D")
        _keys.append((km, km.keymap_items.new(HOTKEY_OP, "N", "PRESS", ctrl=True, alt=True)))  # Ctrl+Alt+N: free in 3D View
        _keys.append((km, km.keymap_items.new("afl.pin_here", "LEFTMOUSE", "PRESS", alt=True)))  # hold Alt (Option) and click
    bpy.app.handlers.load_post.append(on_load)
    bpy.app.timers.register(timer, first_interval=1.0, persistent=True)
    try:
        _handle = bpy.types.SpaceView3D.draw_handler_add(draw_cb, (), "WINDOW", "POST_PIXEL")
        _node_handle = bpy.types.SpaceNodeEditor.draw_handler_add(draw_node_cb, (), "WINDOW", "POST_PIXEL")
    except Exception as e:
        S["draw_err"] = str(e)[:120]


def unregister():
    global _handle, _node_handle
    if _handle is not None:
        bpy.types.SpaceView3D.draw_handler_remove(_handle, "WINDOW")
        _handle = None
    if _node_handle is not None:
        bpy.types.SpaceNodeEditor.draw_handler_remove(_node_handle, "WINDOW")
        _node_handle = None
    if bpy.app.timers.is_registered(timer):
        bpy.app.timers.unregister(timer)
    for km, kmi in _keys:
        km.keymap_items.remove(kmi)
    _keys.clear()
    if on_load in bpy.app.handlers.load_post:
        bpy.app.handlers.load_post.remove(on_load)
    del bpy.types.WindowManager.afl_text, bpy.types.WindowManager.afl_answer, bpy.types.WindowManager.afl_show_done, \
        bpy.types.WindowManager.afl_thread, bpy.types.WindowManager.afl_reply
    for c in reversed(CLASSES):
        bpy.utils.unregister_class(c)


if __name__ == "__main__":
    register()
