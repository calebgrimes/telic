# The Blender surface

Select objects in the 3D viewport, mark a point on a mesh, select part of a mesh, or select nodes in the Shader or Geometry Node Editor. Write a note, and an AI worker gets it with the object names and the spot. The worker asks questions that show in Blender. It makes changes and marks the notes done. Blender then shows "✔ DONE" on those objects.

Needs Blender 4.2 or newer (tested in 5.3).

## Install
1. In Blender: Edit > Preferences > Add-ons > the menu (top right) > Install from Disk. Pick `telic.py` from this folder. Turn it on.
2. Open the add-on's preferences. Set the doorbell token and the doorbell surface name (see Doorbell below).
3. Save your .blend file. The add-on works in the folder of that file, and it does nothing in an unsaved file ("✖ Save the file first").
4. Add the surface to `~/.config/telic/surfaces.json`:
   ```json
   {"id": "blender", "name": "Blender", "adapter": "blender", "agent": "claude",
    "worker": "Blender change", "project": "~/3d/my-scene"}
   ```
   `project` is the folder of the .blend file. The worker uses the Blender MCP server it already has to change the scene.

## Doorbell
The add-on rings the doorbell (`scripts/doorbell.py`) when notes go. The doorbell does not read `surfaces.json`, so add the surface to `~/.config/telic/doorbell.json` too:
```json
{"name": "Blender", "worker": "Blender change", "project": "~/3d/my-scene",
 "allow": ["127.0.0.1"], "token": "<long random text>"}
```
Put the same `name` and `token` in the add-on's preferences. The ring carries the surface name and a count. It never carries note text.

## Use it
1. Press N in the 3D viewport. Open the "Telic" tab.
2. Select one or more objects. Write the note. Press Send.
   - To mark a spot on a mesh, hold Option (Alt) and click it. Each click adds a pin. This works at any time in Object Mode.
   - Or press Ctrl+Alt+N (or the Point button) to start Point mode, where a plain click adds a pin. Esc ends it.
   - Change both keys in Edit > Preferences > Add-ons > Telic.
3. Wait 20 s, or press Send now. A new note restarts the wait. Typing or editing pauses it.
4. The panel shows "◐ SENT" until the worker marks the note DONE. Then it shows "✔ DONE". The same marks show on the objects in the viewport.
5. A question from the worker shows in the panel. Press a choice, or type an answer.
6. The panel shows "◐ WORKING" when the worker has picked the note up. The order is WAIT, SENT, WORKING, DONE.

### Talk back: read and reply in a thread
Each note card shows the last message under the note text ("✳ Claude: ..." or "You: ...") and a count ("3 messages"). The worker writes to the note when it starts, when it finishes, and when it is unsure. A new worker message shows "● NEW" on the card until you open the thread. Press **Thread** on the card to see the whole thread (the newest at the bottom; at most 20 shown, with an "N earlier" line). Type in the box, then press **Reply**. The worker is rung (a count only, never your words) and reads your reply. One thread is open at a time. Threads work on DONE notes too (press "Show N done"). A reply is at most 1,000 characters.

### Mark a point
Press **Point** in the Feedback panel. Click on a mesh in the viewport: a pin (a diamond) goes on the spot. Click again for more pins. A click on empty space does nothing. Press Esc, or the Point button again, to end point mode. Point mode does not change your selection or your scene. The panel shows "2 points on Pillar" and a **Clear pins** button. Send puts all the pins in the note. The pin sticks to the object, so it moves with it. A pin can be the only thing in the note.

### Mark part of a mesh
Go into Edit Mode on a mesh and select faces (or vertices). Write the note and press Send. The selection is sent as one part, like "Pillar, 14 faces". It replaces the whole-object part of that mesh. The overlay shows its mark at the middle of the selection.

### Mark nodes
Open a material in the Shader Editor, or a Geometry Nodes tree. Press N and open the "Telic" tab there. Select one or more nodes, write the note, and press Send. Each node is one part, like "Shimmer noise node, Material Stone". A node of an open note gets a frame and its mark word in the node editor ("◐ WAIT", "◐ SENT", "◐ WORKING", "✔ DONE").

### For the worker
A part of kind `tool-part` is a node. Its `state` has `tree_key` ("material:Stone", "world:World", or "nodegroup:Ripples"), `tree_type` ("ShaderNodeTree" or "GeometryNodeTree"), `tree_name`, `owner` (for example "Material Stone" or "Object Cube"), `group_path` (the groups opened inside the top tree), `node_name` (unique in its tree), `node_type` (the bl_idname), `node_label`, `inputs`, and `linked_inputs`. To change it with the Blender MCP server, find the tree from `tree_key` (`bpy.data.materials["Stone"].node_tree`, or `bpy.data.node_groups["Ripples"]`), then `tree.nodes[node_name]`. Change the tree with `execute_blender_code`, then check the result with the `look` tool in `material` or `rendered` mode.

A part of kind `point` has `state.object_name`, `state.face_index`, and `state.local` (x, y, z in the object's own space: multiply by the object's `matrix_world` to get the scene position). A part of kind `region` has `state.element` ("faces" or "vertices"), `state.indices` (the first 500, sorted), `state.count`, and `state.local` (the middle of the selection, same space).

## Files the add-on writes
- `<folder>/.kit/blender-queue.json`: notes that wait.
- `<folder>/.kit/notes.json`: sent notes, in the same form as Site Review.
- `<folder>/.kit/threads/<note id>.json`: the thread of a note. The add-on adds your replies; the worker adds its own.
- `<folder>/ask/<id>.json`: it adds `answer` and `answeredAt` to a question.
When the worker collects a note, the adapter adds the row `| <note id> | <parts>: "<text>" | WORKING | |` to `<folder>/changes.md` (it makes the file if it is missing). The worker marks a note done with the `mark_done` tool, which changes that row to `DONE`.

## Check it
```
/Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python scripts/blender_check.py
```
It uses a temp folder and a temp profile. It does not touch your real Blender settings.

## Limits
- The part id is the custom property `afl_id` on the object. A copied object gets a new id.
- "● NEW" is a shape and a word, with no color icon (Blender's color swatch icons hold red). What you have read is kept in `.kit/blender-read.json`, so NEW stays correct after a restart.
- One send at a time. A failed ring keeps the notes saved. Press Send now to ring again.
- Edit works for a note that has not gone yet. Delete works for any note.
- The overlay draws only in a visible 3D viewport or node editor.
- A node part is found by its node name. A renamed node loses its mark. A material part is found by the material name.
- A pin stores the face index of the shown mesh. If the object has modifiers, that index can differ from the base mesh. The local point is still right.
- A pin is found by the object's `afl_id`, so a rename is fine. A deleted object has no overlay mark.
