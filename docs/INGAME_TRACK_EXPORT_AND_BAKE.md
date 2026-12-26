# From the in-game track editor to Unity

Start with the [Track Lab guide](INGAME_TRACK_EDITOR_GUIDE.md) for a first track, branch and bridge placement, and the 3D prop controls.

1. At the title screen, choose **Create Track** or press F9. In **Route**, choose
   **Circuit** or **Point-to-Point** and set **Start L**. In **Build**, select a road piece and check
   its road edges and elevations before placing it. Use ramps to change levels
   and tapers for gradual width changes. Centerline, left-edge and right-edge
   alignment also let you join different widths directly.
2. Select a road piece and choose **Fork Left** or **Fork Right** in **Route**.
   Build out the branch, then select the downstream road piece where it should
   reconnect and choose **Merge to Selected**. Use **Snap to Finish**
   to place the finish gate on a Point-to-Point route or connect a Circuit to
   the start once the ends line up. Mark the
   road pieces that should be checkpoints. Check the displayed gate order and
   recovery arrows, then resolve any dead end, missed gate or clearance issue.
3. Choose **Save Draft**, reload the track from Drafts and inspect the result.
   **Prepare Local Test Drive** lets you drive the saved route before packaging
   it. When ready, choose **Export JSON**. On desktop the game writes
   `<local-id>.json` under `Application.persistentDataPath/TrackExports` and
   copies its full path. The WebGL build downloads the same file in the browser.
4. In Unity choose **Tools → ReReVolt → Tracks → Import In-Game Layout and Bake
   Scene**, then select that JSON file. The command creates
   `Assets/Scenes/CustomTracks/local-<id>/Track_local-<id>.unity`, saves its meshes
   and materials, registers it in the scene manifest and enables it in Build
   Settings. Unity returns to the scene that was open before import. Use a copy
   with a fresh ID to bake another version alongside an existing scene.

## Placing scenery in the 3D view

Open **Create Track → 3D View**. Right-drag to orbit, middle-drag or
Shift-right-drag to pan, and scroll to zoom. **All** shows every deck. Use
the level buttons to isolate a deck when roads overlap.

In **Props**, choose a kit item and **Place Prop**, then click the road where
its preview should sit. Click a placed prop to select it. **Move Selected**
picks a new road anchor, and the rotate buttons or **Q/E** turn the prop in
15° steps. When placing or moving, rotation applies to the preview until you
click to confirm. Use **Undo** and **Redo** for committed edits. **2D Map**
returns to road layout editing.

**Save Draft** and **Export JSON** retain each prop's road piece, position
on that piece, and rotation. The Unity bake puts each prop under **Props**
as its own editable GameObject with its material, children, and collision
settings. For a portable edit, make the change in the draft and export it
again. Unity scene edits belong to the scene.

An exported standalone conveyor appears under **Props**. Move or rotate its GameObject and edit **Belt Speed** on its **Track Conveyor** component. A road with the **Conveyor** surface has a **Conveyor Surface** child with the belt trigger, travel path, and direction markings. Walls export as separate **Wall Left** and **Wall Right** meshes with solid colliders and a **TrackBarrier** layer.

The **Launch Ramp** and **Landing Ramp** props export under **Props** with editable drivable meshes and mesh colliders. Move or rotate their GameObjects to adjust the jump in the scene. Floor-mounted ramp props carry their coordinates in the draft, so their position is independent of the road pieces.

An exported sweeper appears under **Props → Prop_rotating-sweeper**. Move or rotate that object to set the hub and starting angle. Select **Sweeper Rotor** to edit **Speed Rpm**, **Spin Direction**, and **Maximum Push Speed** on its **Track Sweeper** component. The arm, warning bands, and trigger are editable with the rotor.

An exported pole appears under **Props → Prop_slalom-pole**. Move the base, edit the foam segments or trigger, and tune **Maximum Bend**, **Spring Strength**, **Damping**, and **Maximum Speed Loss** on **Track Slalom Pole**.

An exported foam block appears under **Props → Prop_foam-chicane-block**. Move or rotate the root to set its starting pose, edit its foam mesh and **Box Collider**, and use the **Rigidbody** to tune mass and damping.

An exported teeter bridge appears under **Props → Prop_teeter-bridge**. Its deck and two approach ramps are separate editable objects with mesh and collider settings. Use **Track Teeter Bridge** to tune **Maximum Tilt**, **Loaded Response**, and **Return Time**.

## Sharing a playable track

Open **Create Track → Drafts → Import JSON** and choose a player's exported file.
The imported layout appears in **Local Drafts** and opens for editing. If the
same ID already has different content, import saves the incoming version under
a new ID and keeps the original draft.

In a private online lobby, the host opens **Track → Share a Saved Draft** and
selects a race-ready draft. Guests receive the selected revision automatically.
Everyone readies up again after the track changes. The shared layout stays in
the lobby for rematches and late arrivals. To keep a personal copy, import the
creator's exported JSON.

Once the game version with lobby sharing is installed, hosts can share new
kit-built tracks without a Unity scene bake or a new build for each track.
Hand-authored scene geometry, scenery, and jumps are distributed through a
game build that includes the corresponding Unity scene.

## Upper Workshop Sprint example

The [example layout](examples/7dccd51c7fd64d13b3e4b3810c426f7a.json) starts at
level +1 and snaps a 9 m grid directly to a left-aligned 7 m road. Piece 2
holds the first checkpoint and forks onto a 4 m ledge at level +2. The ledge
descends and merges before piece 12. Piece 14 holds the second checkpoint
and the separate finish. In the map, each checkpoint shows a recovery
arrow pointing along the road.

The two direction signs on piece 2 point left toward the raised ledge and
straight toward the wide road. Both routes cross one timing stripe on piece 12
after they rejoin. The split reports elapsed time and, in solo play, the delta
against the split from your best completed run. Finish a run to establish that
benchmark. The timing stripe is separate from the required checkpoints.

Between a fork and its merge, live standings compare the fraction of each road
that drivers have covered. The roads share the same progress at both ends. The
position tracker uses road height and connections to distinguish stacked roads,
and required checkpoints still determine lap and finish order.

The track builder bakes the main racing line first, then the connected side
roads. On approach to a fork, each bot uses its driving temperament,
speed and a draw seeded per round, racer, fork and lap. A cautious bot usually
takes the wide road. A confident bot is more likely to take the raised ledge
when its approach speed leaves room to steer. Bots keep their choice through
recovery on the same lap. Both roads use the same checkpoints and timing
stripe. The host drives the bots in online races and guests see their motion
in the race snapshots.

Import the example with **Drafts → Import JSON**, then choose **Prepare Local
Test Drive**. Run both routes. To edit the signs, use **Props → Direction Sign**.
To move the split, select another shared main-road piece in **Route** and choose
**Set Timing Split**. The editor flags a split that any branch can bypass.

Re-export the draft and bake it with the Unity command above. The scene includes
two editable sign objects and one **Shared Timing Split** trigger and stripe,
alongside the branch's Split and Merge markers and required race gates.
If you move the split in Unity, point its forward axis along travel and set
**Next Checkpoint Index** to the upcoming gate's zero-based index.
New branched bakes also include a **Track Progress Guide** on the root. Existing
JSON drafts get this guide when loaded. A scene baked before this feature keeps
checkpoint-based standings until it has a guide.

The built-in **Upper Workshop Sprint** race uses the editable
[Unity scene](../Assets/Scenes/CustomTracks/upper-workshop-sprint/Track_upper-workshop-sprint.unity).
Its raised route launches across the wide road and lands on the opposite side
before the shared timing stripe. Track Lab also has a
[portable gap-jump version](examples/584341d731a84e92aee37644360c7b13.json) with its own draft ID.
Use **Share a Saved Draft** to race the portable layout in a private lobby.

The scene's **AI Branch Course** stores the jump's branch entry piece, open
span, travel-facing **Takeoff** and **Landing** markers, minimum fork approach
speed, and target launch speed. Confident bots can commit when they meet the
approach speed. A bot that misses the jump recovers at its last legal gate and
follows the wide road without another draw. The host simulates the car and
replicates its movement.

An exported Track Lab gap jump has separate **Takeoff Ramp** and **Landing Ramp**
meshes and colliders under the same road piece. The Unity bake includes the
takeoff and landing markers and the AI route link. The layout ID,
piece ID, branch ID, and split and merge points travel in the JSON.

A **Vertical Loop** exports as an editable road module with its own deck mesh,
entry and exit sockets, optional walls, and a **Track Vertical Loop** component.
Move or rotate the module as a unit to keep its deck, sockets, and driving path
together. If you change the deck shape, update the component's local path to
match. The scene loader activates the loop trigger on the race authority.

After a single-player race, choose **Finish Highlight** to watch the winner
through the fork, takeoff and crossing, landing, and finish cameras. A winner
on the wide road gets the fork and finish shots. In Unity, select **Trackside
Replay Cameras** to see the recording bounds. Move the named camera markers
to reframe a shot, or edit each shot's recording zone and field of view on the
**Trackside Replay** component.

The built-in scene's **Workshop conveyor** sits on the shared straight after
the merge and timing stripe. Its moving yellow chevrons point toward the
finish. Select the conveyor under road piece 14 in Unity to edit its trigger,
acceleration, and belt speed. Its forward axis sets the push direction.
The host applies the push to grounded racers in online play. Guests animate
the arrows locally and receive car motion from the normal race snapshots.

## Editing the baked scene

The scene contains one editable GameObject per road piece under `Roads`, grouped
by main route or stable branch ID. The track root's **Track Authoring Road
Layout** records the starting piece, separate finish when present, and each
branch's split and merge. The `Split` and `Merge` transforms live alongside
the road pieces in each branch group. You can delete a span and shape a takeoff
and landing while keeping those transforms and the branch ID available in the
scene. Keep the surrounding roads and the racing line on the main route when
editing a shortcut jump. New bakes store the ground racing lines on the
**AI Branch Course** component.

The scene also contains the grid, checkpoint triggers, recovery anchors and
pickups. Keep their indices and positions valid as you edit. Select the track
root to see those anchors in the Scene View. Run **Validate Open Track Scene**
and synchronize the scene manifest after editing the race setup. Keep the JSON
for further editing in-game and use the Unity scene for hand-authored geometry
and scenery. Build a new player to distribute the edited scene.

## Placing the kit in another Unity scene

Choose **Tools → ReReVolt → Tracks → Generate Reusable Road Prefabs**. Unity
opens `Assets/Prefabs/Track/ClubRoadKit`, with 4, 7, 9 and 12 m drivable road modules
and tapers between those widths. Drag a prefab beneath the target track's road
hierarchy to place it. Use the fork and merge arms with a continuing main road.

The reusable kit includes banked turns and straights. The deck curves up toward the high rim and eases back to level at free sockets. Optional walls follow the edge of the bank. For a straight, the named side is the side it leans toward.

Each prefab has a travel-facing `Entry` and `Exit`. To snap a piece onto another
piece's exit, select both in the Hierarchy and select the stationary piece last.
Choose **Tools → ReReVolt → Tracks → Snap Selected Road**, then **Centerline**,
**Left Edge** or **Right Edge**. The moving piece's entry follows the chosen
alignment. Use the Scene View tools to arrange the rest of the geometry, and the
track authoring tools to place checkpoints and recovery poses for the scene.

Snapping two banked prefabs also shapes both decks and their colliders to share
one cross-section. This supports the three snap alignments at width changes.
Keep the same vertical scale on both pieces. The snap can be undone in one step.
Run the snap again after moving a joined piece. Include
`Assets/Prefabs/Track/ClubBankMeshes` when sharing a Unity project or scene with
these joins, since the scene references the generated deck meshes there.
