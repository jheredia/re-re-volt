# Sunset Patio Sweep — Giardino

[Track Lab draft](examples/6e9b7f51818d4592920997e3787d98ac.json) · [Unity scene](../Assets/Scenes/CustomTracks/sunset-patio-giardino/Track_sunset-patio-giardino.unity)

The local race menu entry is **Sunset Patio Sweep - Giardino**. Revision `layout-v8-a3a5a92f8187d9ed0dc70bf5f10efe854d61623148cefeee` keeps Cortile’s footprint, 12 m primary road, tapered 9 m terrace, 7 m shortcuts, 16 ordered gates and 16 pickups. The earlier Cortile scene and draft remain available.

## Course and scenery

- **Track Lab** has three new two-sided boundary choices in Build. Garden places a laurel trough. Terrace provides a limestone edge. Timber protects the raised approaches, gaps and runouts with open rails over a smooth continuous collision surface. The modes use the same junction openings as regular walls. The new Skim jump uses a 0.49 m rise and 0.11 launch slope over the same 3.6 m gap as Low. These new draft options need the updated editor and runtime.
- **Unity** replaces the simple preview geometry with individual groups of benches, flower boxes, stone steps, clay beds, foliage and timber posts. Furniture uses smooth collision faces so wheel contact does not catch chair legs. The road still has physical limits. Elevated rails stay visible through both jumps. The main patio pavement continues under ordinary ground lanes.
- The 17 courtyard buildings retain their footprints. Their wall heights increase by 58%. Door openings increase from 7 to 12 m high and 3.8 to 5.85 m wide, with higher awnings and larger windows. The communal table surface is about 4.4 m up. The new door-to-table ratio is about 2.7. These are the game’s units at RC scale.
- All three shortcut arrival plates were removed. The café fork leads behind a market cart to a screened dining court. The raised route threads between trellises and a lemon garden. The gallery passes behind a flowering screen and café seating. The entrances become visible from the right approach. Their original route and merge IDs are unchanged.

## Safety and test method

The first outward-steering test on the Cortile jumps reached 6.82 m from the center on a 6 m half-width deck. A boosted straight test on the second old jump was still airborne 55 m from entry. That prompted both the rail extension and the shallower takeoff.

The tests used Unity Play Mode in an isolated project with the same game sources. Inputs were scripted against real vehicle physics. Each gap was driven in Track Lab and in the Unity bake from 6 m before entry. Tests included full throttle, boost, left and right approaches at 4.35 and 4.65 m off center, outward steering and contact with another vehicle on both sides. The low-speed case coasted from 28 km/h and deliberately missed. The free-driving logger can record wheel contact with the lower courtyard on a miss. Separate tests with registered racers checked automatic checkpoint recovery while the race was active.

Both versions completed 44 powered flights out of 44. First wheel contact came 15.7–31.4 m from the piece entrance, before the earliest descent at 38 m. Peak measured centerline launch speed was 109.7 km/h. Maximum lateral excursion under outward steering was 5.44 m from center. A second moving vehicle made chassis contact on each of the eight bump passes. All four additional registered underspeed attempts recovered to the test approach. The test matrix does not guarantee containment for every vehicle or impact.

### Natural boundaries and junctions

- Tested 34 adjacent pairs in each version, on the left, on the right and down the center, at 18 and 57.6 km/h with 16% steering on the side passes. Across 408 passes, no stop or reset was observed. There were 21 side probes per version without registered contact, plus the opening case below.
- **#5 → #6, left, 18 km/h.** The single-road check flagged the car outside the main curve. Its center was 2.15 m from the café fork centerline, inside the 3.5 m half-width. No wall contact occurred.
- **#63 → #64 and #108 → #109, both sides, and #92 → #93, left, 57.6 km/h.** The car lifted at 4.1 m/s vertically around 55 km/h. All three center controls reproduced this lift. These are ramp crests, with no isolated wall kick identified.
- Both arms at all six fork and merge points were tested at 18 and 46.8 km/h in each version. All 48 passes completed without barrier contact or reset. After the final screen and furniture adjustments, all 24 dressed-scene passes were repeated without contact.

[Full physics measurements](giardino/physics.txt) · [Final dressed-scene checks](giardino/final.txt). For the boundary data, −1 means left, +1 means right and 0 means a control. The harness logged motion flags separately from test assertions. The full seam sweep preceded the final scenery adjustments. The inputs were automated, with no manual lap.

## Driver views

| Route | Approach | Inside the shortcut |
| --- | --- | --- |
| Café service | ![Café road](giardino/view4.jpg) | ![Service courtyard](giardino/view103.jpg) |
| Raised planter | ![Citrus bower](giardino/view22.jpg) | ![Herb garden](giardino/view109.jpg) |
| Covered gallery | ![Gallery entrance](giardino/view42.jpg) | ![Arcade](giardino/view118.jpg) |

[Grid](giardino/view2.jpg) · [Timber crest](giardino/view19.jpg) · [Promenade](giardino/view37.jpg) · [First jump](giardino/view64.jpg) · [Hotel](giardino/view68.jpg) · [Return jump](giardino/view77.jpg) · [West garden](giardino/view85.jpg) · [Terrace](giardino/view94.jpg)

## Rendering

The final Unity 6.6 Editor test on M3 Pro used a single 1280×720 Metal render texture, 65° field of view, camera height 2.4 m above each road entry, soft directional shadows and sunset fog. The track was loaded additively. Each view had 18 warmup frames and 45 measured frame intervals. UnityStats supplied the draw and triangle counts. The same 21 stationary viewpoints ran first with occlusion off and then on. This tests the camera setting and courtyard visibility component together. It is not a GPU timing, Web build or live race FPS measurement.

Mean draws fell from 1,070 to 679 (36.5%). Triangles fell from 1,003,915 to 818,941 (18.4%). The average of the view medians fell from 1.56 to 1.35 ms. At #25 and #85, occlusion saved no draws. On the 12 viewpoints common to Cortile and Giardino with occlusion enabled, mean draws fell from 734 to 635 while triangles rose from 700,043 to 771,960. The two versions were measured in separate sessions.

| Piece | Draws off | Draws on | Triangles off | Triangles on | Median off (ms) | Median on (ms) | P95 on (ms) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 2 | 1,478 | 1,193 | 1,164,614 | 996,142 | 1.80 | 1.70 | 1.81 |
| 19 | 1,748 | 1,105 | 1,296,650 | 1,005,418 | 2.09 | 1.80 | 1.89 |
| 37 | 1,429 | 711 | 1,458,016 | 1,045,662 | 2.09 | 1.69 | 1.77 |
| 64 | 1,526 | 687 | 1,559,322 | 1,069,344 | 2.10 | 1.84 | 2.38 |
| 77 | 1,017 | 521 | 891,608 | 843,984 | 1.42 | 1.21 | 1.32 |
| 90 | 161 | 145 | 342,246 | 342,054 | 0.80 | 0.80 | 0.82 |
| 25 | 128 | 128 | 454,634 | 454,634 | 0.80 | 0.80 | 0.92 |
| 51 | 585 | 271 | 696,026 | 665,066 | 1.01 | 0.90 | 1.00 |
| 68 | 961 | 444 | 1,050,386 | 738,836 | 1.52 | 1.19 | 1.23 |
| 81 | 697 | 681 | 519,266 | 517,746 | 1.03 | 1.09 | 1.21 |
| 85 | 555 | 555 | 504,834 | 504,834 | 0.90 | 0.93 | 1.03 |
| 94 | 1,650 | 1,181 | 1,508,310 | 1,079,794 | 2.38 | 1.90 | 2.02 |
| 4 | 1,119 | 846 | 1,033,272 | 886,870 | 1.59 | 1.41 | 1.54 |
| 22 | 1,210 | 632 | 1,222,154 | 925,278 | 1.70 | 1.30 | 1.42 |
| 42 | 1,788 | 1,190 | 1,382,374 | 1,141,580 | 2.49 | 1.99 | 2.40 |
| 100 | 828 | 615 | 930,594 | 786,932 | 1.36 | 1.30 | 1.70 |
| 107 | 1,239 | 695 | 1,119,858 | 873,742 | 1.70 | 1.31 | 1.45 |
| 115 | 1,656 | 1,145 | 1,190,696 | 1,028,414 | 2.00 | 1.82 | 1.95 |
| 103 | 570 | 441 | 850,726 | 775,176 | 1.10 | 1.01 | 1.12 |
| 109 | 1,053 | 597 | 960,812 | 792,988 | 1.44 | 1.19 | 1.23 |
| 118 | 1,062 | 471 | 945,826 | 723,258 | 1.50 | 1.10 | 1.13 |

## Three-lap race

All three bots passed 48 gates each with zero recoveries. The log recorded 18 airborne crossings across nine laps. The test applied braking to CPU 2 on approaches 12–40 m from forks to exercise slower branch choices. This run demonstrates route coverage. It does not estimate how often unassisted bots choose shortcuts.

| Driver | Lap 1 | Lap 2 | Lap 3 | Total |
| --- | --- | --- | --- | --- |
| CPU 1 | 1:51.24 planter | 1:52.47 main | 1:50.83 main | 5:34.54 |
| CPU 2 | 1:49.42 café + planter | 1:50.35 planter | 1:46.05 planter + gallery | 5:25.82 |
| CPU 3 | 1:50.66 gallery | 1:45.13 café + gallery | 1:46.35 gallery | 5:22.14 |

The final Play Mode run passed eight checks. Two permanent tests in [GiardinoTrackLabTests](../Assets/Tests/PlayMode/GiardinoTrackLabTests.cs) exercise the Track Lab 3D preview API at all six junctions and boosted launches near both edges of both jumps. The other six checks used a temporary Unity harness for openings, pavement, rendering, flights, racing and slow recovery.

## Rebaking

1. Keep the dressed scene and its asset folders, including the shared Cortile shaders. Bake the draft to a separate scene. Use fresh roads, junctions, gates, recovery anchors and AI lines. Remove the overlapping generated ground.
2. Transfer the Unity-only Courtyard scenery hierarchy including Cortile gardens, scaled buildings, doors, roofs, materials, screens, carts, dining areas, VFX, continuous pavement, lighting and fog. Retain the sign orientations and rebind forward references to the new course.
3. Match each Street furniture ### mesh group to its road piece. Restore the smooth furniture collision faces, disable the corresponding stock renderers and replace their colliders. Recheck the rail extensions, sightlines and junction clearances if the layout changed.
4. Rebind the CourtyardVisibility arrays for static scenery and the 17 axis-aligned occluders. Bake occlusion again. Save and reopen the scene alone before repeating the driving and rendering checks.
