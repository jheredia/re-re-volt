# Sunset Patio Sweep – After Hours playtest

The [Track Lab draft](examples/cacbbb542e224c0d8b1f501cf0a9f074.json) and [editable Unity scene](../Assets/Scenes/CustomTracks/sunset-patio-sweep-after-hours/Track_sunset-patio-sweep-after-hours.unity) share revision `layout-v8-ffd4826eb5fc7b5fb296bfad16265c8c5c9fe35fc99b0596`. The original Modular draft and scene passed a byte-for-byte check against the starting files.

## Course

The 122-piece circuit adds a flat S-bend on the north patio and a raised service terrace on the southwest return. The terrace climbs through a full level, narrows from 9 m to 7 m, then descends and widens before the start. The timber crest and both low garden gaps remain. Four high-grip sections give the car more purchase on the jump run-ups and landings. The 16 hand-placed pickups are distributed across the main road and all three shortcuts, with the jump landings clear. The course retains its required gate order, recovery stations and shared timing split.

| Shortcut | Fork → merge | Tradeoff |
| --- | --- | --- |
| Café service | 100 → 106 | 4.2 m fork leading to a 4 m lane with two direction changes |
| Raised planter | 107 → 114 | 5.15 m entry and a climb, bridge and descent |
| Covered gallery | 115 → 122 | 5.5 m lane with three low-grip straights and a flat runout |

Each merge leads back to the shared road before the next ordered gate. Track Lab's route model validated all three reshaped forks and road merges.

## Three-lap bot race

Unity 6.6 Play Mode used the dressed scene with the normal vehicle physics and seeded AI drivers. CPU 2 received a brake input ahead of the forks to exercise the lower-speed branch choices. The table records physical route traversal through the merge.

| Bot | Lap 1 | Lap 2 | Lap 3 | Finish |
| --- | --- | --- | --- | --- |
| CPU 1 | 1:54.18 · Main | 1:51.91 · Main | 1:51.69 · Main | 5:37.78 |
| CPU 2 | 1:49.92 · Café, planter | 1:51.53 · Planter | 1:46.75 · Planter, gallery | 5:28.20 |
| CPU 3 | 1:51.19 · Gallery | 1:49.16 · Gallery | 1:52.56 · Main | 5:32.91 |

All bots cleared both gaps on every lap, recorded all 48 gates in sequence, and finished with zero recoveries. A separate pavement test drove across the off-road patio and recovered to the recorded checkpoint. The dressed scene passed **Validate Open Track Scene** and launched through **Play Registered Open Track Locally**.

## Wall and junction passes

The Touring car ran nine closed joints in each build. At each joint the harness ran left and right passes with 16% steering into the wall and a centerline control. Initial speeds were 18.0 and 57.6 km/h. The exact same results were observed in Track Lab and in the dressed scene.

| Joint | Side | Initial speed | Result in both builds |
| --- | --- | --- | --- |
| 5 → 6, straight-long → corner-left-wide, level 0 | Left | 18.0 km/h | Snag at or just before the seam. The car stopped and made no forward progress across it with steering held. The race-speed left pass crossed at 59.0 km/h. |
| 63 → 64, ramp-up → straight-24m, level 1 | Left and right | 57.6 km/h | The car crossed at 55.2 km/h on both sides. Upward velocity peaked at 4.1 m/s near the join, including on the contact-free centerline control. |
| 92 → 93, ramp-up → corner-left-wide, level 1 | Left | 57.6 km/h | The car crossed at 55.2 km/h with the same 4.1 m/s upward velocity seen on the centerline. The right pass crossed without wall contact. |

The closed-joint runs showed no through-wall escape or reset. Per build, 37 passes were contained without a flagged kick or snag. Five runs showed upward motion at ramp joins, including two clean centerline controls. One run snagged and 11 side runs crossed without touching the wall. The other tested joints were 18→19, 91→92, 94→95, 95→96, 96→97 and 98→99, covering the two tapers and the terrace descent.

Each build also ran 24 directed fork and merge passes at 18.0 and 46.8 km/h. These covered the main and shortcut approach at every junction. All crossed the intended opening without wall contact or recovery.

The keyboard shakedown covered the dressed opening straight and café court bends. The junction and sustained-contact checks used scripted steering through the same vehicle physics. Full-circuit timing and complete shortcut traversals come from the bot race.

## Unity edits to carry forward after another bake

- Copy the `Courtyard scenery` and `Continuous courtyard pavement` hierarchies and the root `TrackAtmosphere`. Remove the new bake’s overlapping `ClubGround`. Keep the new bake’s elevated and special-surface colliders.
- Reapply the courtyard curb and deck materials, including shared materials and meshes from the Modular scenery folder. Copy `Service terrace furnishings and wayfinding`, including the benches, glazed troughs and brass arrow boards.
- Position the service, planter and gallery plates from the rebuilt fork exits. Rebind the new turn boards in the root’s forward-direction sign list. Verify clearance and orientation against the next bake’s geometry.
- Keep the new bake’s roads, junction cutouts, gates, recovery anchors, pickups, progress guide and AI lines together. Use a fresh layout ID for a separate bake.
