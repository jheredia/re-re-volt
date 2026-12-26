# Track Lab guide

Open **Create Track** from the title screen, or press **F9** from the menu. Choose **Drafts → New Draft** to start with one grid piece. Use the track name field in **Drafts** to name it.

## Build your first track

1. Open **Route**, choose **Point-to-Point**, and set **Start L** to `1` before adding road. You can also start below zero. Each step is 3.5 m, and the default limit is a span of 100 steps from the lowest to the highest point.
2. In **Build**, choose **Straight Short**, set **Width** to **9 m**, and click **Place Preview** under the map. The cyan outline shows both upcoming road edges. Read the entry and exit levels on the preview before placing a ramp.
3. Select **Tight Right Turn** and place it at 9 m. Then place another **Straight Short**. At 9 m the tight turn uses a slightly larger footprint to give both straights room. Check the outline when working in a confined area.
4. Choose **Ramp Down**, change the width to **7 m**, and set **Align** to **Left Edge** for a direct change at the seam. Toggle **Checkpoint** and place the ramp. Turn the toggle off again before placing the next piece if you want just one manual gate.
5. Place a **Straight Long** on the lower level and choose **Route → Snap to Finish**. The finish gate snaps to the end of the main road. Check the marked gate and its recovery arrow. The arrow shows where a recovered car will face. Use **Clear Finish** to extend the road later.
6. Choose **Drafts → Save Draft**, then open the draft again from **Local Drafts**. Choose **Prepare Local Test Drive**, then start the prepared race. Cross the checkpoint and finish to see elapsed time and finishing position.

For a **Circuit**, build back toward the start at the starting level. An exact match in position, height, and travel direction closes the loop when you place the last piece. To bridge a gap, leave the open end pointing toward the start and choose **Route → Snap to Finish** to place the connector. To preview it first, choose **Close Loop**, then **Place Connector**. The editor explains what to adjust when the end is out of reach. Circuits use laps. Existing drafts with automatic checkpoints keep using them until you edit the checkpoint settings.

## Place roads in 3D

1. Open **3D View → Build** and click a labeled open socket. Each label shows the branch and its level. Use **− / +** to isolate a deck when roads overlap, or choose **All** to see every labeled socket.
2. Choose a road piece and set its width, alignment, walls, and checkpoint in **Build**. Check the cyan road edges and the entry and exit elevations below the 3D view.
3. Click **Place Preview** to commit the piece. The preview advances to the branch’s next open socket. When you place a ramp with a level isolated, the filter follows the exit level. Use **Undo** and **Redo** for edits, and switch between **2D Map** and **3D View** to keep working on the same draft.
4. Click a road surface in **Build** or **Route** to select it. In **Build**, pick a replacement from the palette and choose **Swap Selected**. Attached roads and props follow the new geometry when their connections still fit. If a fork, merge, or circuit cannot reconnect, the editor keeps the old piece and shows the reason.

## Build a gap jump

1. Select an open socket in **3D View → Build**. Scroll the road palette to **Gap Jump** and choose **Skim**, **Low**, **Short**, **Medium**, or **Long**. **Skim** fits the same sockets as **Low** and has a shallower lip for fast approaches with a short runout. **Low** uses a 3.6 m gap and a longer landing deck. **Cross Left** and **Cross Right** shift the landing to the selected side. Choose the width and walls as you would for a regular road piece.
2. Check both ramps and the flight preview. The readout shows the takeoff and landing heights, the gap length, and an estimated speed band. Use **− / +** beside **Flight** in the Build panel to preview a different speed. The car’s approach and steering affect the landing, so test the jump from a normal run-up.
3. Choose **Place Preview**. Track Lab saves the ramps and gap as one piece. Continue building from the landing exit and leave a clear runout. Cars can land farther down the receiving road. A missed jump that sends the car out of bounds uses its last recorded recovery point, or the starting grid before its first checkpoint.

The [Upper Workshop Sprint gap-jump draft](examples/584341d731a84e92aee37644360c7b13.json) has a crossover jump and a wide bypass. Import the JSON, then choose **Prepare Local Test Drive** or host it from **Track → Share a Saved Draft**. Both routes rejoin before the shared timing split.

## Place a vertical loop

1. Start with a straight run-up and an open socket. In **3D View → Build**, select the socket and choose **Vertical Loop**. The preview shows the road edges, crest height above the entry, and minimum entry speed. The standard loop needs about **56 km/h** at the entry with default gravity.
2. Add the loop and continue from the offset exit. Keep the approach and runout clear. Optional side walls follow the loop. A checkpoint placed on the loop goes at the exit. Put props and a timing split on the surrounding road.
3. Approach in a straight line with enough speed. The loop guides the car around the deck once it enters at speed, and steering adjusts the lane. Braking can cost enough speed to lose contact. The road returns the car to normal driving at the exit.

Import [Workshop Loop Trial](examples/68a9a35bfbf44ab38b3508316179d474.json) for a short point-to-point practice run with a straight approach, an exit checkpoint, and a timed runout. The host can share the saved draft from **Track → Share a Saved Draft**.

## Width, height, and crossings

- **Centerline** keeps the roads centered at the seam. **Left Edge** or **Right Edge** lines up that side of both roads. Choose **Width Taper** and set different entry and exit widths if you want the change to happen along the piece. A narrow straight can also be the entrance to a lane.
- **Width** cycles through 4, 7, 9, 10, 12, 14, 16, 18, 20, 22, 24, 28, 32 and 40 m. Use **Start width** in **Build** while the grid piece is the only road to choose 7, 9, 12, 16 or 24 m. For 16–20 m roads use the Boulevard corners with a 12 m centerline radius. For a 24 m road use **Court** turns (18 m radius) or **Square Left** (24 m). Taper back from a 40 m straight plaza before turning. Junction controls support branch widths up to 12 m.
- Import [Sunset Patio Sweep – Loggia](examples/0e981b7d3f694295996b0c12be88511a.json) to try **Dining Hall**, **Garden Roots**, **Plank Hop** and **Drain Sweep**. Leave a straight landing after the hop. The drain descends two levels before sweeping sideways beneath the main route. The Loggia Unity scene adds the tiled upper floor, tunnel lining, lighting and furniture.
- In **Build**, cycle **Walls** through **Off**, **Left**, **Right**, **Both**, **Garden**, **Terrace**, and **Timber** before placing a piece. The last three modes bound both sides with planted beds, low stone edges, or timber rails. On a gap jump, **Timber** continues the rails across the gap. Use it on the approach and runout as well. Vertical loops use the ordinary wall profile. To edit an existing piece, click it in **2D Map** or **3D View** and use its numbered wall button. Walls follow the road edges, and forks and merges leave openings where the roads join.
- **Ramp Up** and **Ramp Down** change elevation by one step. The curved variants turn 90° while changing height. They use a 16 m centerline radius and ease into and out of the grade so the inside lane stays drivable. Older compact ramps keep their original sockets. Use **Swap Selected** to fit the wider curve where the connected roads have room.
- Consecutive climbs and descents share their grade through the socket. The grade eases into flat roads and through crests or dips where the slope changes direction.
- **Timber Crest** is a 24 m wooden straight with a rounded 0.55 m rise. Both sockets stay at the same level, so you can add a low crest between ordinary straights or banked turns.
- **Timber Hump** has a 1.45 m rounded crest in the middle of a 36 m stretch. **Canal** and **Lock** jump 6 and 8 m respectively. Leave a long straight after each jump and test with boost before adding a descent.
- **Under the Table** spans a 24 m straight. Four solid legs leave the center open. Check the approach from both edges, especially when joining from an S-bend.
- In the Unity Scene view, enable Gizmos and **Tools → ReReVolt → Tracks → Show barrier collision** to overlay the active box, sphere and mesh barriers in cyan. Inspect empty spaces with cyan coverage and solid-looking edges with no coverage. Trigger volumes are excluded.
- **Straight · 24 m** gives a merge a longer flat runout while keeping the junction on one piece.
- Use the level buttons above the map to isolate a deck. **All** restores the full view. Scroll over the map to zoom, right-drag to pan, and use **Reset** to reframe.
- Put a **Bridge Straight** or **Bridge Turn** on the upper road at a crossing. Track Lab places posts away from the road below and leaves a clear span when the module has no room for a post. A 4 m bridge can cross a 9 m road with one full level of separation on flat decks. For sloped or offset crossings, check the map for red pieces and drive both levels. Red road pieces indicate a deck clearance problem that requires more vertical separation or a different path.
- After a 45° turn, the palette shows **Diagonal Short** and **Diagonal Long** for straight travel along the diagonal. After a 90° turn from a cardinal heading it shows **Straight Short** and **Straight Long**.
- **Banked Right Turn** and **Banked Left Turn** curve up toward the outside edge. **Banked Straight Left** and **Banked Straight Right** lean toward the named side. The surface starts gently at the low edge and steepens toward the high rim. Consecutive banked pieces share the same height across the join. When their widths differ, both pieces meet on the same slanted surface across the overlap. At a flat neighbor the bank eases down to meet it. Blue edging on the map shows the raised side.

## Add a branch, gates, and a split

1. In **Route**, click the piece you want to split from. Choose **Fork Left** or **Fork Right**, set the branch width in **Build**, and choose **Place Fork**. The newly opened branch is the active road. Use regular pieces and ramps to build it. Click the **Build · …** button in **Route** to cycle through the roads, or click an open end on the map to switch directly.
2. Continue the main road before merging. Activate the side branch, select a downstream piece to join in 2D or 3D, and cycle **Join** to **Road**, **Drop**, or **Jump**. Choose **Merge to Selected → Place Merge**. **Road** adds a solid connection and can change height with enough room for the grade. **Drop** and **Jump** join the race route across an open span with an aligned receiving deck. The preview explains any limits. Walls leave openings across the merge path.
3. Put required **Checkpoints** on pieces every route crosses. Use the toggle when placing, or click an existing piece and choose **Route → Checkpoint** to change it. Check the order and the recovery arrows. For a shared intermediate time, choose a common piece after the merge and select **Set Timing Split**.
4. Finish the main route and resolve any dead end, bypassed gate, or red overlap. Use **Find Red** to focus a problem when available. **Undo** reverses the latest edit. **Remove Last** takes the last piece off the active road, even when the latest placement was on another road. Test-drive both roads and compare their times through the shared split.

In **3D View → Route**, choose a fork or road merge and switch **Standard** to **Custom** beneath the preview. A fork's angle and forward length move its branch socket while keeping the entry snapped. On a road merge, sweep angle, middle width, and blend length shape the road between the two fixed sockets. Cyan marks the road edges. Amber marks sections of wall the join opens. **Drop** and **Jump** keep their existing controls.

To change a placed join, click its deck in 3D and choose **Adjust Junction**, then **Apply Junction**. Track Lab re-snaps connected pieces and shows an error if another connection can no longer reach. Save or export the draft to keep the settings. A Unity scene export includes the shaped decks and walls, their socket transforms, and the junction settings on the editable road objects.

Import the [Upper Workshop Sprint example JSON](examples/7dccd51c7fd64d13b3e4b3810c426f7a.json) from **Drafts → Import JSON** to inspect a complete elevated route with a direct width change, a fork and merge, signs, required checkpoints, and a shared split. Its raised ledge is continuous and ready to drive in Track Lab.

[Conveyor Corner Sprint](examples/84317e143940472c9bba640ff12c79a1.json) is a three-lap demo with a conveyor on the 12 m approach, a walled banked turn, a sweeper along the inside of the flat exit, a banked straight, a three-pole slalom on the return, a foam chicane, and a teeter bridge on the short straight before the final turn.

[Sunset Patio Sweep Modular](examples/294ec0cb8821486884bf6b6be678a0b3.json) is a three-lap circuit with a timber crest, three alternate routes, and two raised jumps on the garden return. Its **Courtyard** theme makes standard flat road at ground level share the patio's continuous collision surface. Elevated pieces and special surfaces keep their own decks. Use road walls to define the legal course and keep the area beyond them driveable if a car gets out.

Each cut saves roughly 25–30 m and rejoins before the next required checkpoint. The café service cut has the tightest lane and two direction changes. The planter cut adds a climb and descent. The covered gallery has lower grip. Import the draft to edit these routes in Track Lab. The registered Unity scene includes the scenery and route boards.

## Place scenery

Choose **Props → Pickup Spawn**, click **Place Spawn**, then click a road to set the pickup position. The **P** marker on the 2D map is selectable. Use **Move Selected** or **Remove** as you would for scenery. Keep the pad inside the road edges and leave space between spawns. The draft and the Unity export use the same positions.

**Automatic pickups** adds the standard four pads. Switch it off to use just the pads you placed. A draft with automatic pickups off and no placed spawns runs pickup-free.

1. Choose **3D View**. Right-drag to orbit, middle-drag or Shift-right-drag to pan, and scroll to zoom. If decks overlap, isolate the intended level before picking a surface.
2. In **Props**, open the prop list and choose an item, select **Place Prop**, and click a road to confirm the preview. Click an existing prop to select it, then use **Move Selected** and click its new position. Use **Q/E** or the rotate buttons to turn it in 15° steps. The rotate controls adjust the preview during placement or moving.
3. Return to **Build** to continue placing road. Save and test-drive after placing collidable props so each route keeps a lane wide enough for the car.

To turn a whole road into a belt, cycle **Build → Surface** to **Conveyor**. Place the piece or select an existing road and choose **Apply Conveyor**. The 2.5 m/s belt follows the travel direction through curves and grades. For a smaller, aimable belt, use **Props → Conveyor**, set its speed from 0 to 8 m/s, and use **Q/E** or **Align Road**. The host simulates both types in shared races.

For standalone jump features, choose **Launch Ramp** or **Landing Ramp** from the **Props** list. Click the workshop floor for a free-standing ramp or click a road to attach it there. Use **Q/E** to aim it and **Move Selected** to reposition it. These are drivable obstacles with their own colliders. Use the **Gap Jump** road pieces when you want a linked takeoff and landing in the course route.

For a sweeper, choose **Props → Rotating Sweeper**. Set the speed from **5 to 60 rpm** and click **Spin · CW** or **Spin · CCW** to reverse it. Use **Q/E** to set the starting angle relative to the road. Click the fixed hub to select a placed sweeper. Place it on a wide section with room to pass the hub, then test-drive past the padded arm. In online races the host applies the bump, and guests see the arm move with the race clock.

For a slalom, choose **Props → Spring-back Slalom Pole**. Space the poles apart and alternate sides of the driving line so cars have room to weave. A hit bends the pole in the direction of travel and scrubs a little speed before the pole springs upright. In a shared race the host handles the hit and guests see the bend.

For a chicane, choose **Props → Foam Chicane Block**. Place staggered rows with room for a car to pass each one. Cars can shove the blocks with their bumpers. The blocks stay where they settle and reset for the next race. In a shared race the host simulates collisions and guests see the same block positions.

For a teeter bridge, choose **Props → Teeter Bridge**. Click a level straight with room for both ramps. The bridge snaps to the centerline and follows the road heading. The deck tips as cars cross, the ramps follow the ends, and the deck levels itself when the cars leave. Keep the length of the bridge clear of other props and race markers.

See the [interactive prop ideas](TRACK_LAB_INTERACTIVE_PROPS.md) for other RC course obstacles and track equipment.

## Design for reverse races

Circuits can be offered in reverse. Plan the main route so racers can complete a full lap in either direction, including after a crash or missed jump.

- Leave room for a four-car starting grid on both sides of the start/finish line. Keep checkpoints accessible from both directions, and leave clear road for recovery after each checkpoint.
- Drive ramps, gaps, and junctions from the opposite approach. A landing may need a longer run-up to work as a takeoff. Give any one-way drop or shortcut a drivable bypass that rejoins before the next required checkpoint.
- Check walls, scenery, and signs from both approaches. Keep the route readable and clear wherever a merge becomes a fork.

Before baking a circuit, click **Reverse** beside **Prepare Local Test Drive** in Track Lab. This saves the draft, then opens race setup with the circuit running backwards. Choose a car and optionally add AI before starting. Drive a full lap, check that the gates count in reverse order, and try recovering after a crash. Jumps and obstacles keep their authored layout, so you can see which approaches need work.

After baking and enabling reverse for a scene-authored circuit, choose **View Reverse** in the track picker to repeat the check with the finished scenery. [Enable reverse for a Unity scene](TRACK_AUTHORING_QUICKSTART.md#reverse-races)

## Share your track or finish it in Unity

| Goal | What to do |
| --- | --- |
| Send an editable track to a friend | **Drafts → Export JSON**. Your friend opens **Drafts → Import JSON**. On desktop the game copies the exported path. In WebGL the browser downloads the file. |
| Race a finished draft online | Save it, then as host open **Track → Share a Saved Draft** in a private lobby. Select the race-ready draft. Guests receive that layout when it is selected, and everyone readies again. |
| Edit the layout in Unity | Export JSON, then in Unity choose **Tools → ReReVolt → Tracks → Import In-Game Layout and Bake Scene**. Open the new scene under `Assets/Scenes/CustomTracks`. Road pieces, props, branch markers, gates, and recovery anchors are editable objects. |

For editor menu names, prefab snapping, and the scene publishing workflow, see [From the in-game track editor to Unity](INGAME_TRACK_EXPORT_AND_BAKE.md). The built-in Upper Workshop Sprint has its own Unity-authored jump, conveyor, and replay cameras.

## Refine an existing track (agent workflow)

### Work from the current draft

1. Locate the latest Track Lab JSON and its matching Unity scene. Keep both as a baseline. If the draft is outside the game, use **Drafts → Import JSON**. In **Drafts → Local Drafts**, choose **Copy** on the source entry for a working draft with a new layout ID.
2. In **3D View → Build**, select the deck on the correct level and use **Swap Selected** where possible. Use **Route → Adjust Junction** for existing forks and road merges. Check the cyan road edges and amber wall openings before applying a join. Keep existing branch IDs, required checkpoint order, recovery poses, and timing splits unless the change calls for updating them. Walk every branch through its merge and confirm that it crosses the required gates in order.
3. **Save Draft**, reopen it from **Local Drafts**, and check the edited sections again. Use **Prepare Local Test Drive** and drive the main road and affected branches before exporting the working draft with **Export JSON**.

### Carry Unity scenery into the new bake

1. In Unity, use **Tools → ReReVolt → Tracks → Import In-Game Layout and Bake Scene** on the working JSON. The bake creates and registers a separate scene under `Assets/Scenes/CustomTracks`. An existing layout ID is rejected, so make a fresh draft copy for another bake. Keep the existing dressed scene available for comparison.
2. Use the new bake as the source for the roads and their matching race data, including branch connections, checkpoint gates, recovery anchors, pickup spawns, progress, and AI lines. Open the original scene additively and copy its Unity-authored scenery and any dependent objects into the new scene. Preserve their world transforms, materials, layers, and colliders. Reconnect any references to rebuilt roads and gates, including targets for signs, props, or replay cameras where applicable. Reapply any Unity-authored changes to the road, such as a hand-shaped jump, and verify them against the new route. Save and reopen the new scene on its own to check for missing references.
3. On Sunset Patio Sweep, carry over **Courtyard scenery**, **Continuous courtyard pavement**, and the track atmosphere. Check that the authored pavement provides continuous support across the patio and replaces any overlapping generated floor. Elevated decks and special surfaces still need their own colliders. Check that planters, signs, and scenery colliders clear the revised road and both ends of each shortcut. [Source draft](examples/294ec0cb8821486884bf6b6be678a0b3.json) · [Dressed Unity scene](../Assets/Scenes/CustomTracks/sunset-patio-sweep-modular/Track_sunset-patio-sweep-modular.unity)
4. Use **Tools → ReReVolt → Tracks → Validate Open Track Scene**, then **Play Registered Open Track Locally** to test the dressed bake. When it is ready to replace a shipped track, preserve the canonical scene path, `.unity.meta` GUID, and registered track ID. Keep the scene and manifest in sync for the content revision, race format, lap count, and checkpoint count. Verify the canonical scene opens with its mesh and material assets, and keep the temporary test entry out of the release roster. [Scene publishing workflow](INGAME_TRACK_EXPORT_AND_BAKE.md)

### Test wall joints under sustained contact

1. In both the Track Lab test drive and the dressed Unity scene, approach the reported seam from several car lengths back. Drive nearly parallel to the wall with light steering into it and hold that input across the joint. Repeat at low speed and race speed, and do a clean pass away from the wall for comparison. Test both walled sides where present and cover straight-to-curve, width-change, and elevation-change joins affected by the edit.
2. At a closed wall joint, the car should stay inside the course and slide across the seam without clipping through, snagging on an end, or being kicked or reset. At a fork or merge, drive through the intended opening from each legal approach. Check that the remaining wall still contains cars and that scenery leaves the opening clear.
3. If a pass fails, use Unity’s Physics Debugger to inspect the `TrackBarrier` colliders around the seam. Look for a gap, a protruding end cap, or a collider that differs from the visible wall. If it reproduces in both versions, trace the shared wall builder and junction cutouts. If it only happens in the dressed scene, compare the baked colliders and the pavement or scenery colliders there. [Runtime wall builder](../Assets/Scripts/Presentation/InGameTrackRuntimeBuilder.cs) · [Junction wall openings](../Assets/Scripts/Presentation/InGameTrackRouteValidator.cs)
4. Record the draft and scene revision, adjacent piece IDs or types, branch and level, wall side, car, approach speed, and outcome. Attach a clip or replay when possible. After a fix, repeat the same contact passes in both versions. Follow with a race that exercises each affected route and its gates. A bot run can check race flow alongside the deliberate wall-contact passes.
