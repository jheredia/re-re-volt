# Sunset Patio Sweep — Piazza

[Track Lab export](examples/ab531ea247484d12af2042cba308fc59.json) · [Unity course](../Assets/Scenes/CustomTracks/sunset-patio-piazza/Track_sunset-patio-piazza.unity) · [Giardino baseline](SUNSET_PATIO_GIARDINO.md)

## Driving changes

The grid and most main roads are 16 m wide. The raised terrace is 14 m and the dining plaza opens to 24 m through tapers. The large flat corners have a 12 m centerline radius, up from 8 m. The 122 pieces retain the 16 gates and 16 authored pickups. The revised kit is required to open this draft.

| Route | Fork → merge | Driving cue |
| --- | --- | --- |
| Under the Table | #4 → #16 | Follow the 10 m café lane through the offset bends and line up between the trestles of #103. The main road also passes beneath a table at #21. |
| Planter Express | #22 → #34 | The 9 m branch climbs 3.5 m to a long raised garden edge. Set the car straight before leaving the ramp. |
| Drain Run | #42 → #55 | Look right as the main road sweeps left. The 9 m channel drops 3.5 m and has reduced grip on #116–118. Brake before descending. |

The flat approaches on #19 frame a 1.45 m timber hump. The 6 m canal gap at #65 and 8 m lock gap at #77 have separate takeoff profiles. The second descent starts 70 m from entry after a boosted test landed beyond the previous 58 m runout. Slow falls close to the lip now count as misses once the car drops below the receiving road.

## Bot racing lines for a future pass

Give each bot a reproducible preferred line and braking point for each sector. Choose an early apex, late apex or defensive inside line based on nearby traffic, grip and the next corner. Interpolate offsets along the usable lane and return to a safe shared corridor at gates, table legs, jumps and merges. Compare lateral spread, overtakes, contacts and lap-time variance across a fixed seed set. The current tests use the existing driving policy.

## Test method

Unity Editor Play Mode ran the game vehicle, wheel and recovery components with scripted input. The two Track Lab fixtures exercised the 3D preview and checked the six openings on each draft. [Draft telemetry](piazza/draft.txt) records 12 sectors at three target speeds and a separate main lap with brake-induced drifts. Each sector starts at the specified speed. The 85 and 100 km/h runs begin 2 m off center on opposite sides and allow boost. The driver brakes for high steering angles. Peak and midpoint speeds show how much pace was sustained. A contact count includes repeated physics frames during a single scrape.

The full lap follows the sampled road from #1 through #99. Completion records progress along the road. The three-lap race separately checks formal gate order. All driving here was automated.

## Unity dressing and future bakes

Keep the Piazza folder and the shared Cortile shaders. The portable kit owns the road layout, table deck and leg colliders, crest, jumps, openings, pickups, gates, recovery and AI geometry. A fresh bake requires these Unity edits again.

- Restore the five paving sections around the recessed channel, flush with the flat lanes at 0.22 m. Remove ClubGround and disable the redundant flat deck surfaces that the paving replaces. Keep the graded decks, raised roads, timber hump, jumps and recessed floor.
- Transfer Courtyard scenery with its 17 buildings, trees, dining clusters, trellises, particle effects, atmosphere, canal walls, grates and animated water. Keep the entrance screens outside both lanes. The raised water is visual. Falling vehicles recover through the jump trigger.
- Match each Street furniture group to its piece ID. Replace the stock boundary renderers and corresponding colliders where solid benches, troughs or striped masonry take their place. The seats and legs use separate boxes. Keep the open spaces clear. The elevated timber rails still use a continuous physical face to keep airborne vehicles on the bridge.
- Rebind the direction boards, check each brass arrow against its turn and refresh the CourtyardVisibility building and renderer lists. Recompute occlusion and reopen the saved scene by itself. The last bake produced 89 tiles and 587 targets.

The physical collision overlay is under **Tools → ReReVolt → Tracks → Show barrier collision**. Leave Scene Gizmos enabled. The overlay colors collision shapes, so a visual comparison is still needed.

## Player-speed results

In each environment all 36 sector passes reached the end. All 24 passes at 70 and 85 km/h were free of barrier contact. At the 100 km/h target, five of twelve were clear. The other seven touched a boundary on the drain and the main sectors #4–9, #17–22, #34–38, #43–51, #58–61 and #91–98. Reaching the end does not imply a clean lap. A separate full main lap at an 85 km/h target used late braking and brake taps while steering. The Unity run peaked at 91.7 km/h and logged 658 drifting physics ticks and 209 contact callbacks without resetting.

| Shortcut | 70 km/h target | 85 km/h target | 100 km/h target |
| --- | --- | --- | --- |
| Table | 70.4 | 85.8 | 102.8 |
| Planter | 71.4 | 83.1 | 106.9 |
| Drain | 72.9 | 86.7 | 46.0 after contact |

These are measured midpoint speeds in km/h in the dressed scene. The 100 km/h drain attempt peaked at 106.1 km/h before losing speed. The narrow, slick entry requires earlier braking than the other two routes.

### Physical edges

[Draft junctions and seams](piazza/draft-edges.txt) and [dressed-scene measurements](piazza/scene.txt) use −1 for left, +1 for right and 0 for the center control. Thirty-four adjacent pairs were tested in each environment at 18 and 85 km/h with light steering toward the boundary on both sides and a center control. Of 204 passes per environment, 148 registered containment or completed center controls, and 54 side passes did not make contact. The remaining two flags in each environment were as follows.

- **#5→6 left at 18 km/h** crossed the single-road limit at the café opening. The car remained inside the fork at 3.56 m from its center, within the 5 m half-width.
- **#108→109 center at 85 km/h** registered 5.3 m/s of upward motion at the ramp crest with no side contact.

The first Unity sweep also found stops at **#3→4 left** and **#49→50 right** at 18 km/h. The final sweep crossed at 26.5 and 24.1 km/h after seating at those locations was replaced by continuous visible planting beds. All 50 remaining bench centers cleared the chassis-height probe, all had supports on each side, and four vehicle passages traveled 5.67 m. The five striped curbs returned 90/90 ray hits on their visible faces.

Each fork and merge was driven on both paths at 18, 70, 85 and 100 km/h. All 96 final approaches completed without contact or reset with speed-dependent steering lookahead. An earlier short-lookahead approach stalled at the café fork at 100 km/h. That sensitivity to very late steering remains a risk.

### Jumps and race

The timber hump produced 0.36, 0.62 and 0.70 seconds of airtime in the three straight Track Lab passes. The canal and lock completed all 52 powered attempts across both builds, including eight side bumps and boosted edge launches. Four separate registered underspeed attempts recovered in the active race. The free-drive 28 km/h probes were deliberate misses without a registered racer.

Earlier bot runs overshot the second landing and required recovery on every lap. Linked jumps now use the authored launch speed and available braking distance to plan deceleration before the final 8 m of steering guidance. This is a shared AI change. It also applies to other linked jump courses.

| Bot | Lap 1 | Lap 2 | Lap 3 | Total |
| --- | --- | --- | --- | --- |
| CPU 1 | 2:18.08 planter | 2:19.00 main | 2:18.01 main | 6:55.09 |
| CPU 2 | 2:17.90 table + planter | 2:15.50 planter | 2:10.46 planter + drain | 6:43.86 |
| CPU 3 | 2:16.82 drain | 2:12.78 drain | 2:14.46 drain | 6:44.06 |

All three drivers crossed 48 gates in order, with 18 airborne crossings and zero recoveries. The harness applied extra braking to CPU 2 when approaching forks to exercise the slower seeded choices. These times measure coverage and completion under that setup.

### Rendering

Unity 6.6 Editor on M3 Pro, 1280×720, one camera, 24 stationary views, 18 warm-up frames followed by 45 measured intervals per view. The same views ran with occlusion off then on. The frame interval is the average of the individual view medians. The benchmark measures neither GPU time nor live race frame rate.

| Mean across views | Off | On | Change |
| --- | ---: | ---: | ---: |
| Draw calls | 374.0 | 286.2 | -23.5% |
| Triangles | 621,405 | 524,466 | -15.6% |
| Median frame interval (ms) | 2.25 | 3.00 | +33.1% |

On the 21 piece IDs shared with the Giardino benchmark, Piazza averaged 276 draws and 511,048 triangles with occlusion enabled. Giardino averaged 679 and 818,941. The mean median interval was 3.14 ms in Piazza and 1.35 ms in Giardino. The camera positions, scenery density and test sessions differ. No standalone or Web build was profiled.

### Alternating-order repeat

The [first final-scene pass](piazza/first-render.txt) ran every view with culling disabled before enabling it. To check order effects, the [repeat](piazza/paired-render.txt) ran each individual view with culling on, off, off and on again, using the same sampling windows.

| Mean across repeats | Off | On | Change |
| --- | ---: | ---: | ---: |
| Draw calls | 374.0 | 286.2 | -23.5% |
| Triangles | 621,399 | 524,466 | -15.6% |
| Median interval (ms) | 2.28 | 2.12 | -6.9% |
| P95 interval (ms) | 4.20 | 3.94 | -6.2% |

Occlusion reduced the average median interval in 15 of the 24 matched views. The median per-view change was -5.4%. Treat draw and triangle reductions as the most repeatable result. Frame pacing needs a moving-camera player build profile before drawing conclusions about race performance.

## Camera review

[Visibility measurements](piazza/visibility.txt) include the eight board positions and 48 chase camera samples. A stationary vehicle was placed at four points on each of 12 pieces, with raised poses in the jump gaps. The camera was snapped to the vehicle before each capture. These samples do not exercise every camera transition or off-center position.

| Area | Approach | Chase view |
| --- | --- | --- |
| Main dining table | ![Main table](piazza/view21.jpg) | ![Under the main table](piazza/chase21-10.jpg) |
| Café shortcut | ![Café approach](piazza/view100.jpg) | ![Between table legs](piazza/chase103-10.jpg) |
| Planter Express | ![Garden approach](piazza/view107.jpg) | ![Raised planter](piazza/chase109-58.jpg) |
| Drain Run | ![Channel entry](piazza/view115.jpg) | ![Channel floor](piazza/chase117-58.jpg) |
| Water crossings | ![Canal](piazza/chase65-58.jpg) | ![Lock](piazza/chase77-38.jpg) |

[Timber crest](piazza/view19.jpg) · [Plaza approach](piazza/view42.jpg)

The 21-test Play Mode run passed before the last two decorative sign moves. The final rendering and chase checks followed those moves. The permanent GiardinoTrackLabTests fixtures cover 3D junction previews and boosted edge launches on both layouts. The broader measurements used a temporary Unity harness.
