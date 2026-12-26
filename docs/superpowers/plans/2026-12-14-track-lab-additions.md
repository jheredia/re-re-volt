# After Hours RC Club Track Lab Additions Plan

The Track Lab should let creators make forks that are understandable, worth taking, and fair to race. The first milestone prioritizes direction signs, with placeable pickup pads as a follow-on. Later milestones improve race progress, bot decisions, 3D editing, and trackside presentation. Each milestone has its own playable acceptance check.

The plan builds on the [existing Track Lab, sharing, and Unity bake workflow](../../INGAME_TRACK_EXPORT_AND_BAKE.md) and the linked Re-Volt tutorials. The five milestones reflect the decisions from the walkthrough. The checkboxes track implementation and verification.

## Shared requirements

- Keep Circuit and Point-to-Point fully supported. Mandatory checkpoints remain the authority on completed laps and finishes. Optional timing markers, AI guidance, and camera hints use their own data.
- Keep existing drafts readable. Old files retain their current gameplay, implicit pickups, and content revisions. Give new gameplay-affecting data a content revision the host and guests can verify.
- Store kit-built content using stable piece or branch IDs and allowlisted object types. Run it through the existing layout validation, local runtime, lobby sharing, and Unity bake paths. Keep Unity-authored meshes, custom jumps, lights, and cinematic assets in scene content.
- The host owns online standings, pickup collection, and bot decisions. Guests present accepted race state and apply local camera settings.
- Use [Upper Workshop Sprint](../../examples/7dccd51c7fd64d13b3e4b3810c426f7a.json) as the shared example. Use a saved legacy circuit and a circuit with a fork as regression fixtures. For a given milestone, verify save/reopen, JSON round trip, shared racing, and scene bake where the milestone affects those paths.

## 1. Placeable pickups and route signs

**Smallest playable release.** Add **Direction Sign** to the Props tools so drivers have time to choose at a fork. Start with left, straight, and right arrows. Creators place, move, and remove signs using the selected road piece and the existing map controls. **Pickup Pad** placement can follow as a separate Props increment and does not hold up the first demo.

- [ ] Extend [InGameTrackDraftStore.cs](../../../Assets/Scripts/Presentation/InGameTrackDraftStore.cs) with optional pickup placement and a sign preset. Reuse piece-relative coordinates so an object follows the correct deck through save/reload and export. Keep Auto as the default. In Manual mode, the placed pads are the complete set, and an empty set means the track has no pickups. Preserve that distinction on save, import, lobby transfer, and Unity bake.
- [ ] Reuse the selection and undo/redo behavior in [InGameTrackEditorController.cs](../../../Assets/Scripts/Presentation/InGameTrackEditorController.cs). In [InGameTrackRouteValidator.cs](../../../Assets/Scripts/Presentation/InGameTrackRouteValidator.cs), flag pads off drivable road and objects that block the grid, gate, recovery pose, or a usable lane. Keep pickup pads outside the solid-prop obstacle list.
- [ ] Have [InGameTrackRuntimeBuilder.cs](../../../Assets/Scripts/Presentation/InGameTrackRuntimeBuilder.cs) provide the pickup positions through the existing runtime contract. Have the [Unity bake command](../../../Assets/Editor/InGameTrackSceneBakeCommand.cs) produce editable pickup anchors and sign objects. Reuse current host pickup collection and guest presentation.
- [ ] Verify an older layout still produces the same four pads. Import and share a layout with a manually placed pad, collect it as a guest, then bake it. Check that a pad on a raised branch stays on that deck and a pad off the driveable surface points to an actionable editor warning. Save, import, share, and bake a Manual layout with zero pads. Start and finish a race on it without spawning pickups.

**Approved.** Creators can make pickup-free tracks by choosing Manual and leaving the layout without pads. Auto remains the default for new and existing drafts.

[Re-Volt Objects](https://re-volt.gitlab.io/content-tutorial/makeitgood/index.html) · [Direction triggers](https://re-volt.gitlab.io/content-tutorial/makeitgood/triggers/index.html#c-track-dir)

## 2. Branch-aware standings and sector timing

**Playable result.** Cars on different branches compare progress within the same split-to-merge interval. Time Trial shows a sector delta at a common point after the merge. This phase uses route data that the bot guidance can depend on later.

- [x] Bake a directed progress guide from each road piece, its connections, and its height. Assign matching progress anchors to both sides of every split and merge. Interpolate by distance along the occupied branch between those anchors. Track deck and segment continuity so an X/Z overlap alone cannot move a car to another branch.
- [x] Feed normalized progress within the current required-gate interval into [RaceManager.cs](../../../Assets/Scripts/Core/RaceManager.cs) and [RaceSession.cs](../../../Assets/Scripts/RaceRules/RaceSession.cs). Keep the host-owned ranking and the current gate-count fallback for tracks without a compatible progress guide. Reseed course position from the actual recovery pose after a reset.
- [ ] Add optional timing markers on shared road in the Route tab and expose them as editable anchors in Unity. Place the example marker after the merge. Use the same sector and personal-best comparison regardless of the branch taken. Show a delta against the player's best complete run for the same track revision. Handle circuit lap boundaries and a single point-to-point run.
- [ ] Test cars side by side on unequal branches and on vertically stacked roads. Assert that a car on the longer branch earns no lead purely from extra distance and that the correct deck is retained. Verify that both routes report the same sector ID at the post-merge marker. Test a missed required checkpoint, recovery on a branch, and a sector crossed on the next lap.

**Approved.** The first release uses a shared split after the merge, with one personal-best comparison across both routes.

[POS Nodes](https://re-volt.gitlab.io/content-tutorial/makeitgood/pos-nodes/) · [Track Zones](https://re-volt.gitlab.io/content-tutorial/makeitgood/track-zones/) · [Split triggers](https://re-volt.gitlab.io/content-tutorial/makeitgood/triggers/index.html#b-split)

## 3. Branch AI and authored jumps

**Playable result.** Bots take different roads for understandable reasons and can complete either route in the required checkpoint order. This phase uses the stable branches and progress guide from milestone 2.

- [ ] Bake and validate the main AI line first. Extend [AIBakedRacingLine.cs](../../../Assets/Scripts/AI/AIBakedRacingLine.cs) and [AIDriverController.cs](../../../Assets/Scripts/AI/AIDriverController.cs) with optional per-branch guidance and speed hints. Start with one conservative branch profile and one shortcut profile. Retain the baked main route when a branch has incomplete guidance.
- [ ] Let Unity authors add a takeoff marker, landing marker, and minimum entry speed to an exported branch. Validate the guide through the approach and exit. An under-speed bot uses a valid ground option if it has yet to commit. A missed jump uses ordinary recovery to a legal pose.
- [ ] Choose once per fork traversal on the host. Base the seeded choice on round, racer, fork, and traversal identity. Weight cautious and confident bot profiles by approach speed and route risk. Keep the selection through the branch until the merge or a legal recovery takes the racer outside it.
- [ ] Verify reproducible choices with a fixed seed, no mid-branch switching, and correct finish order on both formats. Drive a Unity-authored jump with a bot and verify that recovery preserves the required checkpoint order. Keep a flat ground branch in the sample so the shared JSON workflow is testable on its own.

**Approved.** The first version uses driving traits, approach speed, route risk, and a seeded choice. Item possession and pickup placement have no effect on the bot's decision at the fork.

[AI Nodes](https://re-volt.gitlab.io/content-tutorial/makeitgood/ai-nodes/)

## 4. 3D inspection and scenery placement

**First release.** Add an optional read-only orbit view for inspecting the current draft and placement preview. Keep authoring in the map and handle scenery through the existing Unity scene workflow. The orbit view can proceed independently of standings and AI.

- [ ] Add a read-only orbit, pan, and zoom view in [InGameTrackEditorController.cs](../../../Assets/Scripts/Presentation/InGameTrackEditorController.cs). Use the kit's existing road geometry and props in a preview-owned scene or render layer. Show the active deck, ghost piece, split and merge, checkpoint, and recovery direction. Refresh on draft or preview changes and release resources when leaving the editor.
- [ ] Verify opening, editing, toggling views, and closing on WebGL. Record frame time and memory with the sample, a dense layout, and repeated opens. Compare against the same layouts in the current map before agreeing on a performance target.
- [ ] Verify that authors can switch back to the 2D map to make edits and see those edits reflected in the orbit view. Include a ramp, an elevated branch, and a road piece preview in the walkthrough. Verify that the exported scene still opens for scenery placement in Unity.

**Approved.** The first 3D release is read-only. In-game 3D scenery placement is a later increment. That increment can reuse the existing prop model and will need selection on the correct deck, snapping, transforms, and undo.

[Re-Volt Instances, Objects, and Lights](https://re-volt.gitlab.io/content-tutorial/makeitgood/index.html)

## 5. Camera zones and interactive scenery

**First release.** A Unity-authored zone keeps the chase view readable under a low bridge. Trackside replay shots and physics-driven scenery are follow-on work.

- [ ] Add a Unity-authorable chase-camera zone with visible scene bounds and an adjustable close-view distance. Blend in on entry and restore the normal chase distance on exit. Feed the preset into the existing camera and [obstruction handling](../../../Assets/Scripts/Vehicle/CameraObstacleMap.cs). Show which deck the bounds cover so the zone can be sized to affect the lower road alone.
- [ ] Verify normal camera recovery when leaving a zone, at overlapping decks, and while spectating or racing in split-screen. Keep the preset local to the camera following the current car. After the Unity presets work, decide whether a bounded, shareable chase preset fits the Track Lab.
- [ ] If interactive scenery is approved, prototype one preset in Unity. A conveyor is a candidate. The host applies its physics and publishes the resulting race state. Show the direction in the scene and verify that bots, checkpoint order, and recovery still work. Bring a preset into JSON only after its dimensions and effects can be validated.

**Approved.** Start with the Unity-authored under-bridge chase camera. Leave trackside replay shots for later.

[Camera and event triggers](https://re-volt.gitlab.io/content-tutorial/makeitgood/triggers/index.html) · [Force Fields](https://re-volt.gitlab.io/content-tutorial/makeitgood/force-fields/)

## First playable demo

[Upper Workshop Sprint](../../examples/7dccd51c7fd64d13b3e4b3810c426f7a.json) uses two direction signs on piece 2 and one timing split on piece 12 after the branches rejoin. The demo covers sign placement and a shared sector. For the camera milestone, use a Unity scene with a low bridge and verify that the view closes in on the lower road and returns smoothly to the normal distance after the car exits.
