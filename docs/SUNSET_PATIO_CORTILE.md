# Sunset Patio Sweep — Cortile

Open [the scene](../Assets/Scenes/CustomTracks/sunset-patio-cortile/Track_sunset-patio-cortile.unity) and choose **Tools → ReReVolt → Tracks → Play Registered Open Track Locally**. The [portable draft](examples/4b3815ca393445d6911a6f052dd6649a.json) is also saved locally as **Sunset Patio Sweep - Cortile**. The previous After Hours and Modular versions remain separate.

Revision `layout-v8-08057b23607a825c9714f9dce9437e02146ce2906585d234` was authored with Track Lab’s layout and draft-store APIs, saved, reloaded, driven with the Track Lab runtime in Play Mode and exported. The Unity editor baked the exported JSON into a new scene, dressed it, reopened it alone and validated it. Tests used scripted vehicle inputs and seeded AI. This revision has no hand-driven lap or manual 3D editor walkthrough.

## Driving

The existing pieces fit without expanding the road footprint. Of 99 main pieces, 94 use 12 m throughout including the grid and closure. Pieces 94 and 98 taper into and out of the 9 m terrace. All three shortcuts use 7 m lanes with custom 8 m mid-merge widths into the 12 m road. Café #100–106 winds through a short S, planter #107–114 climbs to the bridge and gallery #115–122 trades distance for grip. All 16 checkpoints, corresponding recovery poses, shared split, two low jumps and 16 pickup spawns remain in the course.

## Unity scenery

The hotel, tower, restaurant, workshops and guest houses break up the interior. Shuttered windows, flower boxes, clay roofs, striped awnings, orchard beds and long supper tables are grouped into local meshes under **Courtyard scenery → Cortile gardens**. Each group can be repositioned as a whole. A shared texture atlas supplies surface variation and worn edges. The custom shaders animate foliage, fabric, bulbs and water. Local particle systems add steam, fountain jets and mist, pollen, blossoms and fireflies. Roadside petals use vehicle-layer particle collision with zero force on cars. The water is decorative. There is no wet driving section.

The existing sunset lighting, soft-shadow support and PC ambient occlusion remain. No new GI bake, volumetric renderer, planar reflection camera, true displacement, tire-mark or wheel-dust system was added. The water shader uses moving procedural ripples. The foliage uses a lightweight backlight approximation.

### Rebuilding

Preserve the JSON for roads, junctions, gates, AI, timing and recovery. Transfer **Courtyard scenery**, **Continuous courtyard pavement**, atmosphere, material overrides, signs and their bindings after a new bake. Remove the overlapping generated floor. Retain the special and raised deck colliders. Keep both previous scene asset folders for shared materials and meshes. Recheck the west wall planters by #85 and the café and fountain chairs at road level.

Rebuild Unity occlusion after moving buildings. The [additional camera visibility component](../Assets/Scripts/Presentation/CourtyardVisibility.cs) caches scenery bounds at startup and uses 17 solid, axis-aligned building boxes. Keep their rotations in quarter turns and only assign opaque rectangular building interiors. Update both serialized lists after editing the scenery. Small props are grouped into 15 m cells. For cameras with occlusion enabled, the component hides distant groups only if their full bounding boxes project inside a solid facade. Nearby scenery stays available for shadows. Cars, course geometry, triggers and physics remain independent of this component.

## Wall and junction drives

The Touring vehicle approached joints 5, 18, 63, 91, 92, 94, 95, 96 and 98 in both the draft runtime and Unity scene. The probe applied 16% sustained left or right steering, with a straight control, starting at 18 and 57.6 km/h. Each build recorded 54 passes. The opening checks separately followed both approaches at all forks and merges at 18 and 46.8 km/h, 24 passes per build.

- At #5 → #6, left, 18 km/h, the single-road test flagged a boundary crossing. The vehicle entered the intentional café opening at 31.7 km/h and finished 2.15 m from the center of fork #100, within its 3.5 m half-width. No stop occurred.
- At #63 → #64 on both walls and #92 → #93 on the left, starting at 57.6 km/h, vertical speed reached 4.1 m/s at about 55 km/h. The centerline controls reproduced this crest lift. The test did not isolate a wall-specific kick.
- There were 12 side passes per build without recorded contact in addition to the café opening flag. They do not establish wall containment under load. See the raw telemetry for contact counts, speed, pitch and results. The probe logs flags for review independently of test assertions.

## Rendered views

The same camera looked down the raised jump approach before and after dressing.

| Wider road with previous scenery | Cortile |
| --- | --- |
| ![Earlier jump approach](cortile/before64.jpg) | ![Orchard and workshop](cortile/view64.jpg) |

[Grid](cortile/view2.jpg) · [Timber crest](cortile/view19.jpg) · [North promenade](cortile/view37.jpg) · [Fountain turn](cortile/view51.jpg) · [Garden hotel](cortile/view68.jpg) · [Return jump](cortile/view77.jpg) · [West patio](cortile/view85.jpg) · [Service terrace](cortile/view94.jpg)

## Performance

Unity 6000.6.0f1 Play Mode on Apple M3 Pro, Metal, one 1280×720 render texture, 65° field of view, camera 2.4 m above each entry, directional light with soft shadows and sunset fog. The scene was loaded additively. At each stationary view, the test waited 18 frames then recorded 45 unscaled frame intervals and sampled UnityStats at the end. It ran the same views first with camera occlusion off, then on. These are editor timings with no live race, HUD or split screen. This comparison includes both the camera occlusion setting and the courtyard component. It does not isolate GPU time or predict Web player FPS.

Across 12 views, mean draw calls fell from 1,059 to 734 (30.6%) and triangles from 816,056 to 700,043 (14.2%). Mean of the median intervals fell from 2.56 to 2.17 ms. The largest measured reduction in draws was 738 at #64. At #25 and #85 no draws were saved. At #25 and #90 median frame intervals increased.

Compared with the six initial views of the same wider track before dressing (#2, 19, 37, 64, 77, 90), the culled final scenery averaged 860 draws versus 1,319. Triangles rose from 388,001 to 799,308. Mean of the six median intervals increased from 2.26 to 2.62 ms. The denser scene still costs more in those views. Distant foliage and window-detail LODs are good candidates for further work.

| Piece | Draws off | Draws on | Triangles off | Triangles on | Median off (ms) | Median on (ms) | P95 on (ms) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 2 | 1,580 | 1,330 | 939,088 | 867,612 | 4.33 | 3.62 | 6.97 |
| 19 | 1,850 | 1,268 | 1,080,458 | 892,242 | 3.31 | 3.35 | 4.24 |
| 37 | 1,560 | 914 | 1,247,780 | 951,244 | 3.45 | 3.22 | 3.92 |
| 64 | 1,656 | 918 | 1,264,010 | 996,778 | 3.34 | 2.48 | 3.06 |
| 77 | 1,073 | 591 | 807,948 | 769,616 | 2.43 | 1.90 | 2.54 |
| 90 | 153 | 140 | 318,510 | 318,354 | 1.00 | 1.13 | 1.53 |
| 25 | 127 | 127 | 356,642 | 356,642 | 0.87 | 1.10 | 1.71 |
| 51 | 614 | 302 | 655,866 | 625,126 | 1.77 | 1.36 | 1.80 |
| 68 | 1,057 | 585 | 912,920 | 682,712 | 2.41 | 1.88 | 2.65 |
| 81 | 690 | 674 | 537,714 | 536,194 | 1.93 | 1.72 | 2.23 |
| 85 | 570 | 570 | 400,058 | 400,058 | 1.94 | 1.34 | 2.02 |
| 94 | 1,775 | 1,393 | 1,271,674 | 1,003,940 | 3.95 | 2.98 | 3.82 |

## Final Play Mode run

All seven tests passed, including off-road pavement and recovery. The three bots each crossed 48 gates in order, cleared both gaps on every lap and finished without recovery. CPU 2 received approach braking to exercise alternative AI choices. Branch entries and merges were measured physically. The [test telemetry](cortile/telemetry.txt) includes all 108 joint probes, 48 directed junction passes, 24 render samples and the race log. Side −1 is left, 0 is the control, and +1 is right. All junction passes reached their destination without wall contact or recovery.

| Driver | Lap 1 | Lap 2 | Lap 3 | Total |
| --- | --- | --- | --- | --- |
| CPU 1 | 1:51.73 planter | 1:52.74 main | 1:51.02 main | 5:35.49 |
| CPU 2 | 1:49.71 café + planter | 1:50.82 planter | 1:46.46 planter + gallery | 5:26.99 |
| CPU 3 | 1:50.91 gallery | 1:45.46 café + gallery | 1:46.62 gallery | 5:22.99 |
