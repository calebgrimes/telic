"""Check for the Blender surface. Run it inside Blender, in the background, with a factory profile:

  /Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python scripts/blender_check.py
  ... --python scripts/blender_check.py -- --addon PATH/telic.py    (to check another copy, for example a broken one)

It works only in a temp folder. It does not touch your real Blender profile or any real surface config.
Exit 0: all PASS. Exit 1: a FAIL.
"""
import atexit
import http.server
import importlib
import json
import os
import pathlib
import sys
import tempfile
import threading
import time

import bpy

ROOT = pathlib.Path(__file__).resolve().parent.parent
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ADDON = pathlib.Path(argv[argv.index("--addon") + 1]) if "--addon" in argv else ROOT / "templates" / "blender" / "telic.py"
sys.path[:0] = [str(ROOT / "protocol"), str(ROOT / "mcp")]
import conformance  # noqa: E402
from adapters.blender import Blender  # noqa: E402
from adapters import registry  # noqa: E402

fails = []
finished = []


def _guard():
    # Blender exits 0 when a --python script raises. A script that did not reach its last line is a FAIL.
    if not finished:
        print("✖ FAIL the check stopped early (see the error above)")
        os._exit(1)


atexit.register(_guard)


def check(label, ok, detail=""):
    print(("✔ PASS " if ok else "✖ FAIL ") + label + ("" if ok else f"  {detail}"))
    if not ok:
        fails.append(label)


tmp = pathlib.Path(tempfile.mkdtemp(prefix="afl-blender-"))
proj, addons = tmp / "scene", tmp / "addons"
proj.mkdir()
addons.mkdir()
(addons / "telic.py").write_text(ADDON.read_text())
sys.path.insert(0, str(addons))
import addon_utils  # noqa: E402

mod = addon_utils.enable("telic", default_set=False, persistent=False)
check("the add-on enables in a factory profile", mod is not None and hasattr(bpy.ops, "afl") and hasattr(bpy.ops.afl, "send"))
afl = sys.modules["telic"]
check("the adapter registry knows 'blender'", registry().get("blender") is Blender)

# a fake doorbell
rings = []


class Bell(http.server.BaseHTTPRequestHandler):
    def do_POST(self):
        rings.append((self.path, self.headers.get("Authorization"), self.rfile.read(int(self.headers["Content-Length"]))))
        self.send_response(202)  # the real doorbell answers 202
        self.end_headers()
        self.wfile.write(b"{}")

    def log_message(self, *a):
        pass


srv = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Bell)
threading.Thread(target=srv.serve_forever, daemon=True).start()
afl.OVERRIDE.update(doorbell_url=f"http://127.0.0.1:{srv.server_address[1]}", doorbell_token="t" * 20, doorbell_name="Blender")

# an unsaved file does nothing
wm = bpy.context.window_manager
wm.afl_text = "hello"
bpy.ops.afl.send()
check("an unsaved .blend says 'Save the file first' and writes nothing", "Save the file first" in afl.S["msg"] and not afl.S["queue"] and not (tmp / ".kit").exists())

bpy.ops.wm.save_as_mainfile(filepath=str(proj / "scene.blend"))
bpy.ops.mesh.primitive_cube_add()
cube = bpy.context.active_object
cube.name = "Chair leg"
bpy.ops.mesh.primitive_uv_sphere_add()
ball = bpy.context.active_object
ball.name = "Ball"
for o in bpy.data.objects:
    o.select_set(o in (cube, ball))

# a limit refusal keeps the words
wm.afl_text = "x" * 4001
bpy.ops.afl.send()
check("a note over 4000 characters is refused with ✖ and the text is kept", afl.S["msg"].startswith("✖") and wm.afl_text == "x" * 4001 and not afl.S["queue"])

# a note from the selection
wm.afl_text = "Make these thinner"
bpy.ops.afl.send()
q = afl.S["queue"]
check("Send queues one note and clears the field", len(q) == 1 and wm.afl_text == "")
check("the wait shows 20 s", afl.S["wait_left"] == 20)
check("the note is not in notes.json during the wait", not (proj / ".kit" / "notes.json").exists())
afl.tick(5)
check("the wait counts down", afl.S["wait_left"] == 15)
wm.afl_text = "typing"
afl.tick(5)
check("typing pauses the wait", afl.S["wait_left"] == 15)
wm.afl_text = ""
afl.tick(1)
check("leaving the comment box restarts the full wait", afl.S["wait_left"] == 19, afl.S["wait_left"])
bpy.ops.afl.edit(note_id=q[0]["id"])
afl.tick(30)
check("a note in edit pauses the wait", afl.S["wait_left"] == 19 and wm.afl_text == "Make these thinner")
wm.afl_text = "Make these a lot thinner"
bpy.ops.afl.save_edit()
check("Edit then Save changes the text and restarts the wait", q[0]["text"] == "Make these a lot thinner" and afl.S["wait_left"] == 20)
wm.afl_text = "Second note"
bpy.ops.afl.send()
bpy.ops.afl.delete(note_id=afl.S["queue"][1]["id"])
check("Delete removes a note", len(afl.S["queue"]) == 1)

# rename keeps the id; a copy gets a new one
pid = cube["afl_id"]
cube.name = "Chair leg renamed"
dup = cube.copy()
bpy.context.collection.objects.link(dup)
check("the part id survives a rename", cube["afl_id"] == pid and afl.obj_id(cube) == pid)
check("a copied object gets a new part id", afl.obj_id(dup) != pid)
bpy.data.objects.remove(dup)
box = afl.fit_box([(-50, -20), (3000, 400)], 1000, 600)
check("the box is clamped inside the viewport (R4)", box["x"] >= 0 and box["y"] >= 0 and box["x"] + box["w"] <= 1000 and box["y"] + box["h"] <= 600, box)

# end the wait: the send
replaced = []
real_replace = os.replace
afl.os.replace = lambda a, b: (replaced.append(str(b)), real_replace(a, b))[1]
afl.tick(60)
t0 = time.time()
while not rings and time.time() - t0 < 5:
    afl.tick(0)
    time.sleep(0.05)
afl.os.replace = real_replace
check("the notes file is written with a temp file and a rename", any(r.endswith("notes.json") for r in replaced), replaced)
check("the doorbell got one ring with the surface name and a count only",
      len(rings) == 1 and rings[0][0] == "/ring" and rings[0][1] == "Bearer " + "t" * 20
      and json.loads(rings[0][2]) == {"surface": "Blender", "count": 1} and b"thinner" not in rings[0][2], rings)
afl.tick(0)
check("a good ring shows ✔ Sent", afl.S["msg"].startswith("✔ Sent"), afl.S["msg"])
saved = json.loads((proj / ".kit" / "notes.json").read_text())["notes"]
check("notes.json holds one note with status waiting", len(saved) == 1 and saved[0]["status"] == "waiting")
n = saved[0]
sf = json.loads((ROOT / "protocol" / "examples" / "blender" / "surface.json").read_text())
errs = conformance.check(sf, saved, [])
check("the saved note passes protocol/conformance.py (schema, UUID id, size, R4, R5)", not errs and conformance.note_problems(n, new=True) == [], errs)
check("the parts are the selected objects, kind object, with stable ids", {p["name"] for p in n["parts"]} == {"Chair leg", "Ball"}
      and all(p["kind"] == "object" for p in n["parts"]) and {p["id"] for p in n["parts"]} == {cube["afl_id"], ball["afl_id"]})
check("a sent note shows ◐ SENT on its objects", afl.object_state(cube) == "◐ SENT" and afl.object_state(ball) == "◐ SENT")

# the adapter
ad = Blender({"id": "blender", "name": "Blender", "project": str(proj)})
got = ad.collect()
check("the adapter's collect returns the note with its object parts",
      len(got["notes"]) == 1 and got["notes"][0]["id"] == n["id"] and len(got["notes"][0]["parts"]) == 2 and not got.get("rejected"), got)
check("collect returns each note once", ad.collect()["notes"] == [])
check("the first send makes changes.md with an empty Rows table", (proj / "changes.md").is_file() and "## Rows" in (proj / "changes.md").read_text())
(proj / "changes.md").write_text((proj / "changes.md").read_text() + f"| {n['id']} | {n['text']} | WORKING | |\n")  # the worker adds the row
afl.tick(0)
afl.refresh()
check("a WORKING row shows ◐ WORKING, not DONE", afl.object_state(cube) == "◐ WORKING")
ad.mark_done([n["id"]], "abc1234", None, "Legs are thinner")
afl.refresh()
check("after the adapter's mark_done the add-on shows ✔ DONE on both objects", afl.object_state(cube) == "✔ DONE" and afl.object_state(ball) == "✔ DONE")
for k in afl.S["done_seen"]:
    afl.S["done_seen"][k] -= afl.DONE_SHOW + 1  # as if the stamp landed long ago
afl.refresh()
check("a ✔ DONE frame fades out by itself after DONE_SHOW seconds", afl.object_state(cube) == "" and afl.object_state(ball) == "")
afl.S["done_seen"].clear(); afl.S["seen_for"] = None
afl.refresh()
check("a note DONE before the file opened gets no new DONE frame", bool(afl.S["done"]) and all(afl.S["done_seen"].get(i, 0) < 0 for i in afl.S["done"]), sorted(afl.S["done"]))

# questions
r = ad.ask("Thinner by half, or a quarter?", ["Half", "A quarter"], "Ball", 0)
check("the add-on shows an open question", r.get("timed_out") and (afl.refresh() or True) and len(afl.S["questions"]) == 1)
check("the question's object is marked", ball["afl_id"] in afl.S["asks"])
bpy.ops.afl.answer(qid=afl.S["questions"][0]["id"], choice="Half")
ans = ad.answers()["answers"]
check("the adapter's answers returns what the add-on wrote", len(ans) == 1 and ans[0]["answer"] == "Half" and ans[0]["answered_at"], ans)
check("an answered question leaves the panel", afl.S["questions"] == [])
check("no temp file is left behind", not list(proj.rglob("*.afl.tmp")))

# a failed ring keeps the notes
afl.OVERRIDE["doorbell_url"] = "http://127.0.0.1:1"
wm.afl_text = "Third"
bpy.ops.afl.send()
bpy.ops.afl.send_now()
t0 = time.time()
while afl.S["ring"]["state"] == "sending" or time.time() - t0 < 0.3:
    afl.tick(0)
    time.sleep(0.05)
    if time.time() - t0 > 5:
        break
afl.tick(0)
saved = json.loads((proj / ".kit" / "notes.json").read_text())["notes"]
check("a failed ring says ✖ and keeps the note in notes.json", afl.S["msg"].startswith("✖") and any(x["text"] == "Third" for x in saved), afl.S["msg"])

# ---- points, regions, WORKING (0.22.0) ----------------------------------------------------------
import bmesh  # noqa: E402
from mathutils import Vector  # noqa: E402
from adapters import blender as blender_adapter  # noqa: E402

check("the add-on's ledger seed and the adapter's seed are the same text", afl.LEDGER_SEED == blender_adapter.LEDGER_SEED)
afl.OVERRIDE["doorbell_url"] = f"http://127.0.0.1:{srv.server_address[1]}"
proj2 = tmp / "scene2"
proj2.mkdir()
bpy.ops.wm.save_as_mainfile(filepath=str(proj2 / "scene2.blend"))
afl.S.update(loaded=None, queue=[], notes=[], pins=[], wait_left=None, msg="")
afl.refresh()
bpy.ops.mesh.primitive_cube_add(location=(3, 0, 0))
pillar = bpy.context.active_object
pillar.name = "Pillar"
only = lambda *objs: [o.select_set(o in objs) for o in bpy.data.objects]
only()
wm.afl_text = "Nothing is marked"
bpy.ops.afl.send()
check("Send with no object, no pin, and no Edit Mode selection says ✖ and keeps the words",
      afl.S["msg"].startswith("✖") and "mark a point" in afl.S["msg"] and wm.afl_text == "Nothing is marked" and not afl.S["queue"], afl.S["msg"])

# a real ray cast: the pin keeps the hit in the object's local space
bpy.context.view_layer.update()
dg = bpy.context.evaluated_depsgraph_get()
got = afl.ray_pin(bpy.context.scene, dg, Vector((3.2, 0.1, 10)), Vector((0, 0, -1)))
check("a ray from above hits the Pillar top face, and the point is local (0.2, 0.1, 1)",
      got is not None and got[0] is pillar and all(abs(a - b) < 1e-4 for a, b in zip(got[2], (0.2, 0.1, 1.0))), got)
check("a ray that hits nothing gives None (the click does nothing)", afl.ray_pin(bpy.context.scene, dg, Vector((50, 50, 10)), Vector((0, 0, -1))) is None)
face, local = got[1], got[2]
pillar.location.x += 2
bpy.context.view_layer.update()
world = pillar.matrix_world @ Vector(local)
check("the pin follows the object when it moves (local point stays, world point moves)",
      abs(world.x - 5.2) < 1e-4 and tuple(round(v, 4) for v in local) == (0.2, 0.1, 1.0), world)
pillar.location.x -= 2
bpy.context.view_layer.update()

# the pin box is a small square, clamped inside the viewport (R4)
class FakeRegion:
    width, height = 100, 80


real_pp = afl.project_point
afl.project_point = lambda *a: (-30.0, 5.0)
sb = afl.spot_box(pillar, local, FakeRegion, None)
afl.project_point = lambda *a: (50.0, 40.0)
mid = afl.spot_box(pillar, local, FakeRegion, None)
afl.project_point = real_pp
inside = lambda b: b["x"] >= 0 and b["y"] >= 0 and b["x"] + b["w"] <= b["viewport"]["w"] and b["y"] + b["h"] <= b["viewport"]["h"]
check("a pin near the edge has its box clamped inside the viewport", inside(sb) and inside(mid) and mid["w"] == afl.PIN_BOX, (sb, mid))

# send: one object and two pins
afl.S["pins"] = [(pillar.name, face, local, "ab12cd34"), (pillar.name, face, (0.5, 0.5, 1.0), "ef56ab78")]
only(pillar)
wm.afl_text = "Make the top flatter"
bpy.ops.afl.send()
note = afl.S["queue"][0]
pin = next(p for p in note["parts"] if p["kind"] == "point")
check("Send takes the object and both pins as parts, then clears the pins",
      [p["kind"] for p in note["parts"]] == ["object", "point", "point"] and afl.S["pins"] == [])
check("a pin part has the id <afl_id>:p:<short>, a human name, the face and the local point",
      pin["id"] == pillar["afl_id"] + ":p:ab12cd34" and pin["name"] == f"Pillar, point on face {face}" and pin["selector"] == "object:Pillar"
      and pin["state"]["face_index"] == face and pin["state"]["local"] == [0.2, 0.1, 1.0] and pin["state"]["object_name"] == "Pillar", pin)
check("a queued pin shows ◐ WAIT", afl.S["marks"][pin["id"]] == "queued")
bpy.ops.afl.send_now()
t0 = time.time()
while afl.S["ring"]["state"] == "sending" and time.time() - t0 < 5:
    afl.tick(0)
    time.sleep(0.05)
saved = json.loads((proj2 / ".kit" / "notes.json").read_text())["notes"]
sf = json.loads((ROOT / "protocol" / "examples" / "blender" / "surface.json").read_text())
errs = conformance.check(sf, saved, [])
check("a note with a pin part passes protocol/conformance.py", not errs, errs)

# feature 1: the adapter marks the note WORKING when it collects it
(proj2 / "changes.md").unlink(missing_ok=True)
ad2 = Blender({"id": "blender", "name": "Blender", "project": str(proj2)})
got2 = ad2.collect()
led = (proj2 / "changes.md").read_text()
check("collect on a folder with no changes.md seeds it and adds one WORKING row", len(got2["notes"]) == 1 and "## Rows" in led
      and led.count(f"| {note['id']} | {', '.join(p['name'] for p in note['parts'])}: \"Make the top flatter\" | WORKING | |") == 1, led)
afl.refresh()
check("the object shows ◐ WORKING after collect", afl.object_state(pillar) == "◐ WORKING", afl.S["marks"])
check("the pin shows ◐ WORKING and is a spot to draw", afl.S["marks"][pin["id"]] == "working" and any(p["id"] == pin["id"] and k == "working" for p, k in afl.S["spots"]))
ad2.add_working_rows(got2["notes"])
check("a second add of the same note makes no second row", (proj2 / "changes.md").read_text().count(note["id"]) == 1)
ad2.mark_done([note["id"]], "abc1234", None, "Top is flat")
afl.refresh()
check("after mark_done the object and the pin show ✔ DONE", afl.object_state(pillar) == "✔ DONE" and afl.S["marks"][pin["id"]] == "done")
(proj2 / "changes.md").write_text("# My own ledger\n\nSome words.\n")
ad2.add_working_rows([{"id": "n-1", "text": "A | B", "parts": [{"name": "Door"}]}])
led = (proj2 / "changes.md").read_text()
check("a changes.md with no Rows table keeps its words and gets one", led.startswith("# My own ledger") and "| n-1 | Door: \"A / B\" | WORKING | |" in led, led)
check("the row text is cell-safe and 200 characters at most", len(blender_adapter.cell("x" * 500 + "|")) > 200 and
      all(len(l) < 300 for l in (proj2 / "changes.md").read_text().split("\n") if l.startswith("| n-1")))

# feature 2b: an Edit Mode selection is one part
afl.S.update(queue=[], notes=[], pins=[])
afl.refresh()
only(pillar)
bpy.context.view_layer.objects.active = pillar
bpy.ops.object.mode_set(mode="EDIT")
bm = bmesh.from_edit_mesh(pillar.data)
for f in bm.faces:
    f.select_set(f.normal.z > 0.9)
bm.select_flush_mode()
bmesh.update_edit_mesh(pillar.data)
sel = afl.edit_selection(pillar)
check("Edit Mode: the selected face and its local centroid are found",
      sel is not None and sel[1] == "faces" and len(sel[2]) == 1 and all(abs(a - b) < 1e-4 for a, b in zip(sel[3], (0, 0, 1))), sel)
wm.afl_text = "Bevel this face"
bpy.ops.afl.send()
bpy.ops.object.mode_set(mode="OBJECT")
reg = afl.S["queue"][0]["parts"] if afl.S["queue"] else []
check("Send in Edit Mode makes one region part instead of the object part", [p["kind"] for p in reg] == ["region"], afl.S["msg"])
h = afl.hashlib.sha1(",".join(map(str, sel[2])).encode()).hexdigest()[:10]
check("a region id is <afl_id>:sel:<hash of the sorted indices> with a human name",
      reg[0]["id"] == f"{pillar['afl_id']}:sel:{h}" and reg[0]["name"] == "Pillar, 1 face" and reg[0]["state"]["indices"] == sel[2]
      and afl.region_part(pillar, "faces", sel[2], sel[3], None, None)["id"] == reg[0]["id"], reg)
big = afl.region_part(pillar, "faces", list(range(700, 0, -1)), (0, 0, 0), None, None)
check("a selection of 700 faces stores 500 indices and says 700 in the name",
      len(big["state"]["indices"]) == 500 and big["state"]["count"] == 700 and big["name"] == "Pillar, 700 faces"
      and big["id"] == afl.region_part(pillar, "faces", list(range(1, 701)), (0, 0, 0), None, None)["id"])
check("a region part passes the part schema and the selection is untouched",
      not conformance.check(sf, [{**afl.S["queue"][0], "parts": [{**reg[0], "surface": "blender"}, {**big, "surface": "blender"}]}], [])
      and pillar.select_get())

# ---- talk back threads (0.23.0) ------------------------------------------------------------------
afl.S.update(queue=[], notes=[], pins=[], threads={}, read={}, msg="")
only(pillar)
wm.afl_text = "Thread note"
bpy.ops.afl.send()
bpy.ops.afl.send_now()
t0 = time.time()
while afl.S["ring"]["state"] == "sending" and time.time() - t0 < 5:
    afl.tick(0)
    time.sleep(0.05)
tn = json.loads((proj2 / ".kit" / "notes.json").read_text())["notes"][-1]["id"]
ad3 = Blender({"id": "blender", "name": "Blender", "project": str(proj2)})
ad3.collect()
rings.clear()
ad3.reply(tn, "Started on it.")
afl.refresh()
check("the card shows the latest message with the agent name, and a count",
      afl.messages(tn)[-1]["text"] == "Started on it." and afl.who(afl.messages(tn)[-1]) == "✳ Claude" and len(afl.messages(tn)) == 1)
check("an unread agent message shows ● NEW", afl.has_new(tn))
afl.toggle_thread(wm, tn)
check("opening the thread clears NEW and sets the open note id", wm.afl_thread == tn and not afl.has_new(tn))
# NEW survives a restart: the read list is kept in .kit/blender-read.json
rd = afl.kit() / "blender-read.json"
check("opening a thread saves what was read", rd.is_file() and any(json.loads(rd.read_text()).values()))
saved_read = {k: set(v) for k, v in afl.S["read"].items()}
afl.S["read"] = {}; afl.S["loaded"] = None
afl.refresh()
check("after a reload the read list comes back from the file", afl.S["read"] == saved_read)
ad3.reply(tn, "Done, it is flat.")
afl.refresh()
check("a new agent message while the thread is open counts as read", not afl.has_new(tn))
afl.toggle_thread(wm, tn)
check("the Thread toggle closes the thread again", wm.afl_thread == "")
ad3.reply(tn, "One more thing.")
afl.refresh()
check("a message after the thread was closed shows ● NEW again", afl.has_new(tn))
# the add-on writes a person message; the server wrote one just before it (read again before write)
tf = proj2 / ".kit" / "threads" / f"{tn}.json"
afl.S["threads"] = {}  # an add-on that has not seen the last agent message yet
wm.afl_reply = "Make it blue."
ok = afl.reply_to(tn, wm.afl_reply)
msgs = json.loads(tf.read_text())["messages"]
check("a person reply is appended and the agent messages written before it are kept",
      ok and [m["from"] for m in msgs] == ["agent", "agent", "agent", "person"] and msgs[-1]["text"] == "Make it blue." and msgs[-1]["at"].endswith("Z"), msgs)
t0 = time.time()
while afl.S["ring"]["state"] == "sending" and time.time() - t0 < 5:
    afl.tick(0)
    time.sleep(0.05)
afl.tick(0)
check("the reply rang the doorbell with a count and no text",
      len(rings) == 1 and json.loads(rings[0][2]) == {"surface": "Blender", "count": 1} and b"blue" not in rings[0][2], rings)
got_c = ad3.collect()
check("the person reply reaches the worker through collect_notes (the wake says collect), as kind reply",
      [(x["kind"], x["note_id"], x["text"]) for x in got_c.get("replies", [])] == [("reply", tn, "Make it blue.")], got_c)
check("a reply is handed over once in total: answers does not repeat it", ad3.answers()["answers"] == [] and "replies" not in ad3.collect())
big = "x" * 1001
bad_ok = afl.reply_to(tn, big)
check("a reply over 1,000 characters is refused with ✖ and nothing is written", not bad_ok and afl.S["msg"].startswith("✖") and len(json.loads(tf.read_text())["messages"]) == 4, afl.S["msg"])
check("an empty reply is refused with ✖", not afl.reply_to(tn, "  ") and afl.S["msg"].startswith("✖"))
tf.write_text("{not json")
check("a damaged thread file refuses the reply with ✖ and does not overwrite it", not afl.reply_to(tn, "Hello") and afl.S["msg"].startswith("✖") and tf.read_text() == "{not json", afl.S["msg"])
tf.write_text(json.dumps({"note": tn, "messages": [{"id": f"p{i}", "from": "person", "text": f"m{i}", "at": now} for i, now in enumerate(["2026-12-10T10:00:00Z"] * 200)]}))
afl.reply_to(tn, "newest")
m200 = json.loads(tf.read_text())["messages"]
check("a thread keeps 200 messages at most: the oldest one goes", len(m200) == 200 and m200[-1]["text"] == "newest" and m200[0]["id"] == "p1")
afl.refresh()
f0 = afl.S["threads"][tn][0]
afl.S["threads"][tn] = (f0, [{"id": "x", "from": "agent", "text": "cached", "at": "2026-12-10T09:00:00Z"}])
afl.refresh()
check("the poll reads a thread file again only when its mtime changed", afl.messages(tn)[0]["text"] == "cached")
afl.S["notes"] = []
afl.S["threads"] = afl.read_threads(proj2, [])
check("threads of notes that are not in the list are not read", afl.S["threads"] == {})
bpy.ops.afl.thread(note_id=tn)
check("the Thread operator opens the thread", wm.afl_thread == tn)
bpy.ops.afl.thread(note_id=tn)
(proj2 / "changes.md").write_text((proj2 / "changes.md").read_text())
ad3.mark_done([tn], "abc1234", None, "ok")
afl.refresh()
check("a DONE note still has its thread", tn in afl.S["done"] and tn in afl.S["threads"] and len(afl.messages(tn)) == 200)

srv.shutdown()
# the notes list: a sub-panel that collapses, short wrapped lines, done notes hidden until asked
check("the notes list is its own sub-panel under Feedback (it collapses)",
      getattr(bpy.types, "AFL_PT_notes", None) is not None and bpy.types.AFL_PT_notes.bl_parent_id == "AFL_PT_panel")
w = afl.wrap("one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen", 20, 3)
check("a long note wraps to at most 3 short lines and ends in ...", len(w) == 3 and all(len(x) <= 24 for x in w) and w[-1].endswith("..."), w)
check("done notes are hidden until 'Show done' is on", bpy.context.window_manager.afl_show_done is False)

# ---- stay in the flow, no timer on screen, a start key ------------------------------------------
import re  # noqa: E402
afl.S.update(point_mode=True)
afl.S["queue"] = []
wm.afl_text = "Next note one"
for o in bpy.data.objects:
    o.select_set(False)
bpy.ops.mesh.primitive_cube_add()
keep = bpy.context.active_object
keep.select_set(False)
afl.S["pins"] = [(keep.name, 0, (0.0, 0.0, 1.0), "keep0001")]
bpy.ops.afl.send()
check("after a send the mode stays on and the note field is empty and ready",
      afl.S["point_mode"] is True and wm.afl_text == "" and afl.S["pins"] == [] and len(afl.S["queue"]) == 1, (afl.S["point_mode"], wm.afl_text, afl.S["msg"]))
afl.S["point_mode"] = False

# the drawn panel text, while a wait runs
seen = []


class Rec:
    def __getattr__(self, n):
        return lambda *a, **k: (seen.append(k["text"]) if n == "label" and "text" in k else None) or self


me = type("Me", (), {"layout": Rec()})()
afl.S["wait_left"] = 12.0
afl.AFL_PT_panel.draw(me, bpy.context)
check("the drawn panel shows the wait without a seconds count",
      any("wait" in t for t in seen) and not any(re.search(r"\d+\s*s\b|left", t) for t in seen), seen)

# the start key
kmi_of = lambda: [k for km in bpy.context.window_manager.keyconfigs.addon.keymaps if km.name == "3D View" for k in km.keymap_items if k.idname == "afl.point"]
ks = kmi_of()
check("a 3D View key for afl.point exists after register (Ctrl+Alt+N)",
      len(ks) == 1 and ks[0].type == "N" and ks[0].ctrl and ks[0].alt and not ks[0].shift and ks[0].value == "PRESS", [(k.idname, k.type) for k in ks])
clash = [k for k in bpy.context.window_manager.keyconfigs.default.keymaps["3D View"].keymap_items if k.type == "N" and k.ctrl and k.alt]
check("that key does not clash with a default 3D View key", not clash, [k.idname for k in clash])
seen.clear()
afl.AFL_PT_panel.draw(me, bpy.context)
check("the panel shows the start key as a short hint", any("Ctrl+Alt+N" in t for t in seen), seen)
kmi_pin = lambda: [k for km in bpy.context.window_manager.keyconfigs.addon.keymaps if km.name == "3D View" for k in km.keymap_items if k.idname == "afl.pin_here"]
kp = kmi_pin()
check("an Alt+click key for afl.pin_here exists after register", len(kp) == 1 and kp[0].type == "LEFTMOUSE" and kp[0].alt and not kp[0].ctrl and kp[0].value == "PRESS", [(k.idname, k.type) for k in kp])
check("the panel hint also shows the pin key", any("Alt+click" in t for t in seen), seen)

# Alt+click: one pin, no mode, on a mesh in Object Mode (a real 3D area from the factory screen)
area = next(a for a in bpy.data.screens["Layout"].areas if a.type == "VIEW_3D")
reg = next(r for r in area.regions if r.type == "WINDOW")
for o in list(bpy.data.objects):
    bpy.data.objects.remove(o)
bpy.ops.mesh.primitive_cube_add(size=2)
bpy.context.view_layer.update()
afl.S.update(pins=[], point_mode=False)
ev = type("Ev", (), {"mouse_x": reg.x + reg.width // 2, "mouse_y": reg.y + reg.height // 2})()
with bpy.context.temp_override(window=bpy.context.window, area=area, region=reg, space_data=area.spaces.active):
    res = afl.AFL_OT_pin_here.invoke(object(), bpy.context, ev)
check("Alt+click on a mesh in Object Mode adds one pin and Point mode stays OFF",
      res == {"FINISHED"} and len(afl.S["pins"]) == 1 and afl.S["point_mode"] is False, (res, afl.S["pins"], afl.S["msg"]))
with bpy.context.temp_override(window=bpy.context.window, area=area, region=reg, space_data=area.spaces.active):
    ok_obj = afl.AFL_OT_pin_here.poll(bpy.context)
    bpy.ops.object.mode_set(mode="EDIT")
    ok_edit = afl.AFL_OT_pin_here.poll(bpy.context)
    bpy.ops.object.mode_set(mode="OBJECT")
check("the Alt+click operator polls True in Object Mode and False in Edit Mode", ok_obj is True and ok_edit is False, (ok_obj, ok_edit))
# node editors: select nodes in a Shader or Geometry Nodes tree, write a note, send it
mat = bpy.data.materials.new("Stone")
mat.use_nodes = True
bsdf = mat.node_tree.nodes.get("Principled BSDF")
gn = bpy.data.node_groups.new("Ripples", "GeometryNodeTree")
gn.nodes.new("NodeGroupInput")
wave = gn.nodes.new("ShaderNodeTexWave")
wave.label = "Ring waves"
narea = next(a for a in bpy.data.screens["Layout"].areas if a != area and a.type != "VIEW_3D")
old_type = narea.type
narea.type = "NODE_EDITOR"


def node_editor(kind, tree):
    narea.ui_type = kind
    sp = narea.spaces.active
    sp.pin = True
    sp.node_tree = tree
    return bpy.context.temp_override(window=bpy.context.window, area=narea, region=next(r for r in narea.regions if r.type == "WINDOW"), space_data=sp)


for nd in mat.node_tree.nodes:
    nd.select = nd == bsdf
n0 = len(afl.S["queue"])
wm.afl_text = "Make the stone tops shimmer"
with node_editor("ShaderNodeTree", mat.node_tree):
    bpy.ops.afl.send()
sp_ = afl.S["queue"][-1]["parts"][0] if len(afl.S["queue"]) == n0 + 1 else {"state": {}}
check("Send in a Shader Editor queues one note with the selected node as a tool-part",
      sp_.get("kind") == "tool-part" and sp_["state"].get("node_name") == "Principled BSDF" and sp_["state"].get("tree_key") == "material:Stone"
      and sp_.get("id") == "material:Stone:node:Principled BSDF" and wm.afl_text == "", (afl.S["msg"], sp_))
check("the node part lists the node's inputs for the worker", "Base Color" in sp_["state"].get("inputs", []), sp_["state"].get("inputs"))
for nd in gn.nodes:
    nd.select = nd == wave
wm.afl_text = "Slow the rings down"
with node_editor("GeometryNodeTree", gn):
    bpy.ops.afl.send()
gp = afl.S["queue"][-1]["parts"][0]
check("Send in a Geometry Nodes editor keys the part by the group and names it by the node label",
      gp["state"].get("tree_key") == "nodegroup:Ripples" and gp["name"].startswith("Ring waves node") and gp["state"].get("tree_type") == "GeometryNodeTree", gp)
for nd in gn.nodes:
    nd.select = False
wm.afl_text = "No node here"
with node_editor("GeometryNodeTree", gn):
    bpy.ops.afl.send()
check("Send with no node selected says ✖ and keeps the words", afl.S["msg"].startswith("✖") and wm.afl_text == "No node here", afl.S["msg"])
wm.afl_text = ""
seen.clear()
with node_editor("GeometryNodeTree", gn):
    afl.AFL_PT_node_panel.draw(me, bpy.context)
check("the node editor panel asks for nodes, not objects", any("Select nodes in" in t for t in seen) and not any(t.startswith("Selected:") for t in seen), seen)
errs = conformance.check(json.loads((ROOT / "protocol" / "examples" / "blender" / "surface.json").read_text()), afl.S["queue"][-2:], [])
check("notes with node parts pass protocol/conformance.py", not errs, errs)
afl.refresh()
check("a queued node part is in the node overlay list as ◐ WAIT", any(p["id"] == gp["id"] and k == "queued" for p, k in afl.S["nodes"]), afl.S["nodes"])
nb = afl.node_box(wave, next(r for r in narea.regions if r.type == "WINDOW"))
check("node_box gives a box with a width and a height in the editor", nb is not None and nb[2] > nb[0] and nb[3] > nb[1], nb)
check("the node editor draw handler is registered", afl._node_handle is not None)
narea.type = old_type

addon_utils.disable("telic", default_set=False)
check("the key is gone after unregister", not kmi_of() and not afl._keys, len(kmi_of()))
check("the Alt+click key is gone after unregister", not kmi_pin(), len(kmi_pin()))

print(f"\n{'✖ FAIL' if fails else '✔ PASS'}: {len(fails)} failed")
finished.append(1)
sys.exit(1 if fails else 0)
