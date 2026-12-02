# From the in-game track editor to Unity

1. At the title screen, choose **Create Track** or press F9. In **Route**, choose
   **Circuit** or **Point-to-Point** and set **Start L**. In **Build**, select a road piece and check
   its road edges and elevations before placing it. Use ramps to change levels
   and tapers for gradual width changes. Centerline, left-edge and right-edge
   alignment also let you join different widths directly.
2. Select a road piece and choose **Fork Left** or **Fork Right** in **Route**.
   Build out the branch, then select the downstream road piece where it should
   reconnect and choose **Merge into Selected Piece**. Use **Set Finish** for
   Point-to-Point or close a Circuit at the start. Mark the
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

## Upper Workshop Sprint example

The [example layout](examples/7dccd51c7fd64d13b3e4b3810c426f7a.json) starts at
level +1 and snaps a 9 m grid directly to a left-aligned 7 m road. Piece 2
holds the first checkpoint and forks onto a 4 m ledge at level +2. The ledge
descends and merges before piece 12. Piece 14 holds the second checkpoint
and the separate finish. In the map, each checkpoint shows a recovery
arrow pointing along the road.

For a desktop test, copy the example into `TrackDrafts` under the game's
persistent data folder and keep the JSON filename. Load it from Drafts,
save and reopen it, then drive both routes. Export the saved layout and
bake it in Unity using the steps above. Check the branch's Split and Merge
markers and the checkpoint and recovery anchors in the resulting scene.

## Editing the baked scene

The scene contains one editable GameObject per road piece under `Roads`, grouped
by main route or stable branch ID. The track root's **Track Authoring Road
Layout** records the starting piece, separate finish when present, and each
branch's split and merge. The `Split` and `Merge` transforms live alongside
the road pieces in each branch group. You can delete a span and shape a takeoff
and landing while keeping those transforms and the branch ID available in the
scene. Keep the surrounding roads and the racing line on the main route when
editing a shortcut jump.

The scene also contains the grid, checkpoint triggers, recovery anchors and
pickups. Keep their indices and positions valid as you edit. Select the track
root to see those anchors in the Scene View. Run **Validate Open Track Scene**
and synchronize the scene manifest after editing the race setup. Keep the JSON
for further editing in-game and use the Unity scene for hand-authored geometry
and scenery. Build a new player to distribute the edited scene.

## Placing the kit in another Unity scene

Choose **Tools → ReReVolt → Tracks → Generate Reusable Road Prefabs**. Unity
opens `Assets/Prefabs/Track/ClubRoadKit`, with 4, 7 and 9 m drivable road modules
and tapers between those widths. Drag a prefab beneath the target track's road
hierarchy to place it. Use the fork and merge arms with a continuing main road.

Each prefab has a travel-facing `Entry` and `Exit`. To snap a piece onto another
piece's exit, select both in the Hierarchy and select the stationary piece last.
Choose **Tools → ReReVolt → Tracks → Snap Selected Road**, then **Centerline**,
**Left Edge** or **Right Edge**. The moving piece's entry follows the chosen
alignment. Use the Scene View tools to arrange the rest of the geometry, and the
track authoring tools to place checkpoints and recovery poses for the scene.
