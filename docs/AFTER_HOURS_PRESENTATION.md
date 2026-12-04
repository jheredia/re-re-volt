# After Hours RC presentation pass

This pass establishes the race camera, driving response, venue atmosphere, and HUD for the beta. The visual direction is an illustrated miniature club race. Existing track textures, scenery, and vehicle silhouettes set the scale. The new cues make those places feel distinct while keeping racing information visible.

## Camera and car response

- `ChaseCamera` uses a level horizon, damped yaw, and measured planar speed to change FOV and follow distance progressively through 120 km/h. A short lateral lead combines steering and sideways velocity. Drag on the camera position is bounded so the car stays legible at speed. The inspector exposes the speed reference, pullback, FOV gain, response rates, and impulse cap.
- The camera boom retracts immediately on contact with static obstacles and extends more slowly when clear. Marked near-camera decorations use per-viewport occlusion. Online client views copy authored static box bounds before disabling their colliders. The shared camera probes these read-only bounds and uses host velocity and recovery revisions for framing and reset. Sections supported only by mesh colliders still rely on the host-side clearance path.
- `VehiclePresentationResponseOwner` drives the existing body pivot. Acceleration and braking add pitch, and a measured descent followed by wheel support adds compression. The landing signal feeds the local audio and VFX owners. Collisions and accepted combat hits send bounded displacement to the affected driver's camera. Recovery cuts to the new position and adds a short settling impulse.
- Camera Motion and Controller Vibration can each be set to Full, Reduced, or Off in Options. `RacerRumble` uses the paired gamepad of each owned racer and resets on pause, teardown, or expiry. Offline and host views observe their cars directly. Remote views derive scrub, grinding, weapon hits, and recovery from existing snapshots. WebGL builds skip motor commands.

## Driving effects and audio

- Existing tire marks and smoke reuse the per-slot VFX pool. Wheel slip controls smoke scale and mark emission. Local landings reuse the collision pool with a low, surface-colored dust spread.
- The original procedural motor loop now follows virtual RPM, speed, load, and braking. Touring, Buggy, RC Truck, and Drift have separate pitch trims. Online audio uses accepted RPM and speed telemetry with the same family trims.
- Wheel contact drives surface audio and scrub gain. Landing, scrape, and final-lap cues use the existing six one-shot voices. The mix also retains four engine voices. The venue ambience is a sparse, low-priority set of original procedural accents. All motor, landing, scrape, race, and venue sounds added in this pass are synthesized by `ProceduralAudioBank`. There are no external sound assets or attribution requirements for this work.

## Venue atmosphere and HUD

| Venue | Authored treatment |
| --- | --- |
| Glasshouse Rooftop | Warm key, cooler sky fill, and distant rooftop haze |
| Market Aisle Dash | Cool base, soft shadows, and an Ink vertex tint from the existing produce, freezer, pantry, checkout, and toy fixtures |
| Sunset Patio Sweep | Low amber key and warmer distance haze around the terrace |
| Río Claro Descent | Golden key, green shade fill, and blue-green haze across the descent |

Edit `TrackAtmosphere` on the root of each packaged scene. The front end applies it when the venue becomes current and restores the offline venue after an online race. The component reuses the front-end key light and limits fixture tint to five existing lights. Outline fog follows the same distance as lit surfaces. If a venue is regenerated from its editor recipe, carry the atmosphere component and its fixture references into the regenerated scene.

The existing per-viewport HUD adds a venue title and three start lamps during countdown, a final-lap or finish message, and warm upper-range lamps on the RPM strip. Camera Motion also controls a short offset grid view that settles during the countdown. The timing card derives a race-best lap from completed lap boundaries in the existing race clock or accepted snapshot. Local and online results recognize that time. Split-screen keeps compact instruments and a narrower title.

## Club details and sound

- Each venue has an original After Hours RC Club timing placard. `TracksideClubDetails` builds a panel from a small Ink-lit mesh and uses the existing TMP font. The Glasshouse pennants, two Market bunting pieces, one Sunset parasol, and the placards react to passing racers. The authorable list accepts renderer-only props. The same fixed budget and visual settings apply across peers, with no new collision objects or synchronization.
- The Touring's authored rear lamps brighten from the applied brake state of simulated cars. Proxies do not infer that state from network speed. The other families keep their authored lamp and trim treatments.
- The original eight-bar, 138 BPM *Workbench Break* uses synthesized percussion, bass, and keys. One mono music voice follows menu, countdown, race, final lap, and results. It ducks under gameplay cues and starts at 50% in Options. Master, Music, Effects, and Ambience settings persist locally. The score uses no samples or external assets.
- The music loop holds about 222,600 mono samples at 16 kHz. Placards add one Ink mesh and one lettering renderer per active authored venue. Sway updates cap at 25 Hz per venue and use existing race positions.

## Validation and playtest route

### Unity integration

In Unity 6000.6.0f1, the focused EditMode suite passed 32 cases. The latest result for each of 51 focused PlayMode cases passed, including local and two-peer transport, rematch, viewport HUDs, audio and VFX, authored scenes, and the temporary venue capture. The proxy camera fixtures compare 40, 80, and 120 km/h, exercise Camera Motion Off, and check clearance against a copied box with client physics disabled.

### Race playtest and capture

The four authored venues accepted controller input from their grids. The Glasshouse capture also exercised four active local views and confirmed that compact driver and lap labels fit after the sizing fix. For a longer playtest, drive the Glasshouse bridge, Market freezer and checkout aisles, Sunset timber crest, and Río Claro canopy and bridge. Compare camera response across jumps, braking, wall contact, weapon hits, and recovery. Try Reduced and Off for camera motion and vibration. Complete at least two laps to check the best-lap display, and repeat a pass near a reactive prop with VFX Off.

### macOS and WebGL builds and performance

The macOS player built successfully and reached the front-end bootstrap. The 4K Editor comparison uses the same two-second driving input from the grid on commit `679d33a` and the working tree. The ranges cover two working-tree captures around the compact HUD fix. These samples establish a frame-pacing concern for further profiling.

| Venue and views | Baseline median / p95 | Current median / p95 |
| --- | ---: | ---: |
| Glasshouse, one view | 16.2 / 24.4 ms | 18.5–21.5 / 41.7–67.5 ms |
| Glasshouse, four views | 18.8 / 22.4 ms | 37.0–54.1 / 64.1–293.4 ms |
| Market, one view | 14.4 / 21.3 ms | 20.4–22.4 / 37.9–44.7 ms |
| Sunset Patio, one view | 13.7 / 20.6 ms | 15.3–15.6 / 32.7–33.5 ms |
| Río Claro, one view | 15.4 / 20.0 ms | 29.3–30.8 / 45.3–87.3 ms |

The Editor samples include gameplay, rendering, and Editor overhead. The draw-call recorder returned no usable data. A longer target-resolution race with GPU and audio profiling is still needed before evaluating the WebGL performance budget. Historical M4 Editor timings in [Stage 6](HANDOVER_STAGE6.md) provide context for earlier comparisons.

The next art pass can extend the club identity to liveries and richer venue stories. Broader combat feedback, cosmetic wear, cinematic capture, and replay remain open. Remote mesh-only geometry needs camera-specific proxies or a separate query solution. Remote landing and ordinary collision require presentation signals beyond the current snapshots.
