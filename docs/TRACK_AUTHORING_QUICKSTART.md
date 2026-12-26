# Create an original track in Unity

For prop silhouettes, surface treatment, outline priorities and venue lighting,
see [the art direction guide](art/ART_DIRECTION.md). The profile and validation
tools proposed there are not prerequisites for this workflow.

Use Unity **6000.6.0f1** on `codex/local-multiplayer-prototype`. This workflow
creates a separate editable scene from the beta template. It does not change
the four existing playable courses.

1. Exit Play mode. Choose **Tools > ReReVolt > Tracks > Create Playable Scene
   Track**. Enter a permanent **Stable ID** such as `club-rooftop`, a **Display
   name**, a one-line **Flow description**, and **Content revision** `v1`.
   The ID must start with a lowercase letter, use only lowercase letters,
   digits, or hyphens, and not end with a hyphen. A revision may use letters,
   digits, periods, underscores, or hyphens. Click **Create and register
   track**. Unity opens
   `Assets/Scenes/CustomTracks/<id>/Track_<id>.unity`, copies its materials,
   and adds it to the track menu and enabled build scenes.
2. Edit the open scene. Move or duplicate the template road pieces and
   decorations under its single `TrackAuthoringRoot`. Keep drivable colliders
   on a layer included in the root's **Drivable Mask**, with a classified
   `TrackSurfaceMarker`. Mesh scenery under the track root picks up the
   player's display style automatically. Full Ink is the default for fresh
   settings. Add a `TrackAuthoringVisual` with **Outline Eligible** to put a
   contour on a solid landmark or barrier. **Preserve Source Material** is
   available for objects that need their own shader. Keep cameras, audio
   listeners, race managers, and bootstraps in the front-end scene.
3. Lay out the race path. Keep **four Grid anchors** and **four Pickup
   anchors**. Give each ordered `RaceCheckpoint` one matching **Recovery
   anchor**; checkpoint indices must be consecutive from zero, and the
   checkpoint's recovery reference must point to that anchor. Each checkpoint
   needs a trigger collider that is **disabled in the saved scene**. Select
   `TrackAuthoringRoot` to see numbered checkpoints, route arrows, anchor
   poses, and index warnings in the Scene View. Place grid and recovery poses
   on clear drivable road, facing the intended direction. To extend the route,
   select a road piece near the new crossing (or focus the Scene View) and use
   **Tools > ReReVolt > Tracks > Add Checkpoint and Recovery Pair**. It appends
   the next index with a linked, disabled trigger and supports Undo. Move and
   rotate the new pair to the exact crossing and safe recovery pose; the
   initial placement is only a starting point. Fix any duplicate or missing
   indices before using this command.
4. Save the scene. Choose **Tools > ReReVolt > Tracks > Validate Open Track
   Scene** and fix any Console errors. If playable content, lap count, or
   checkpoint count changed, update `TrackAuthoringRoot`'s **Content Revision**
   (for example `v2`), save, then choose **Sync Open Scene Track
   Registration**. The root's ID must continue to match the scene path.
5. For a local drive, open the saved scene alone and choose **Play Registered
   Open Track Locally**. This starts from `FrontEnd.unity` with the track
   selected. Stop Play mode to restore your previous Editor Play-start scene
   and saved track preference. Pressing the regular Play button while the
   track scene is open does not use this front-end launch path.

The structural validator checks references and required objects; it cannot
prove that a human or AI can finish a lap. Before sharing a build, drive the
course, check recovery and pickups, and confirm an AI completes three laps.
Relay friends must use builds from the same commit and content revision.
An isolated Unity 6000.6 batch check created and reopened a disposable custom
track, appended a checkpoint/recovery pair, and synced its metadata. These
commands have **not yet been used interactively** in the owner's Editor. The
local Play-start command and Scene View appearance remain untested. If a
command reports an error, keep the Console message for correction. Driving,
Relay, and player-build checks remain deferred.

## Editing an existing course

The four generated courses now have editable scene copies in
`Assets/Scenes/CustomTracks`. They remain inactive. Open one to edit it, then
use **Activate Open Baked Track Scene** only after inspecting and validating
that saved course. **Deactivate Open Baked Track Scene** restores the generated
version while keeping your edited scene and assets. This is a separate path
from creating a new course with its own ID.

For the architecture and detailed scene contract, see
[Editor-authored track scenes](EDITOR_AUTHORED_TRACK_SCENES.md).

### Reverse races

To publish a reverse variant of a scene-authored circuit, set
`"supportsReverse": true` on its entry in `Assets/Resources/SceneTrackManifest.json`.
The variant shares the scene and start/finish line. It needs a complete baked
AI line, room for four cars beyond the finish line in the forward direction,
and a main route that can be driven both ways. Put any forward-facing arrows
or signs that would mislead racers in **Forward Direction Signs** on the
track root.

Use **View Reverse** in the track picker and run a race with AI before
publishing. Check approaches to jumps, checkpoint crossings, and recovery
after a crash.
