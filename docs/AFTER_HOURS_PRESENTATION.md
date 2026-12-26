# After Hours RC presentation pass

This pass establishes the race camera, driving response, venue atmosphere, and HUD for the beta. The visual direction is an illustrated miniature club race. Existing track textures, scenery, and vehicle silhouettes set the scale. The new cues make those places feel distinct while keeping racing information visible.

## Camera and car response

Select [CameraFeedbackTuning](../Assets/Resources/CameraFeedbackTuning.asset) in Unity's Project window. Solo, split-screen, and both online peers read the same asset. The foldouts contain chase framing and damping, speed and load response, corner and drift lead, airborne framing and landing dip, impact strength, look-back and grid shots, respawn settling, occlusion, and finish-highlight and Photo Mode framing. Start with **Speed → Field Of View Gain** for speed zoom or **Impacts → Maximum Displacement** for an overall shake cap. Each impact type also has its own strength.

- `ChaseCamera` uses a level horizon, damped yaw, and measured planar speed to change FOV and follow distance progressively through 120 km/h. The camera leads toward upcoming bends along the authored route, with a checkpoint-based fallback and less route bias during a slide. Local and host cameras use live checkpoint progress. Client cameras use the checkpoint index from accepted snapshots.
- Hold **C** or **LB/L1** during a race to look behind. Release to return to the chase view. The cut keeps the horizon level and checks obstacles on the current side of the car. Look-back belongs to each paired driver and works with Camera Motion Off.
- The camera boom retracts immediately on contact with static obstacles and extends more slowly when clear. Marked near-camera decorations use per-viewport occlusion. Online clients copy static boxes and put static mesh shapes in an isolated, unsimulated physics scene before disabling the authored colliders. The query scene unloads with the round. Authored mesh shapes and analytic box bounds also provide road support and nearby barrier checks.
- `VehiclePresentationResponseOwner` drives the existing body pivot. Acceleration and braking add pitch, and a measured descent followed by wheel support adds compression. The landing signal feeds the local audio and VFX owners. Collisions and accepted combat hits send bounded displacement to the affected driver's camera. On respawn, the camera cuts to the destination and eases from a slightly tighter frame over 0.38 seconds. Camera Motion Reduced softens the settle, and Off opens at the normal framing.
- Camera Motion and Controller Vibration can each be set to Full, Reduced, or Off in Options. `RacerRumble` uses the paired gamepad of each owned racer and resets on pause, teardown, or expiry. Remote views use the existing race clock, recovery revision, velocity, nearby racers, and static geometry to approximate landing and abrupt collision cues. These cosmetic cues can miss contacts between snapshots. WebGL builds skip motor commands.

## Driving effects and audio

- Existing tire marks and smoke reuse the per-slot VFX pool. Wheel slip controls smoke scale and mark emission. Local landings reuse the collision pool with a low, surface-colored dust spread.
- Touring, Buggy, RC Truck, and Drift each have an original electric motor loop with its own commutation and gear harmonics. Pitch and gain follow virtual RPM, speed, throttle load, and applied braking. Acceleration adds a short gear-load sound. On lift-off the motor recedes into the rolling texture. Braking adds a mechanical motor accent and has its own tire sound.
- Wheel contact selects cutting mat, wood, foam, cardboard, metal, or rubber. Unmarked road uses a neutral rolling sound. Lateral slip drives a sustained rubber scrub during drifts. The old skid onset and exit chirps were removed. Forward slip under braking drives a lower scrub. Rear suspension compression, hard landings, and wall grinding have separate cues. Light and heavy impacts change gain and pitch with severity. Track material can also color the impact pitch.
- Online host cars use their simulated inputs and wheel contacts. Client cars use accepted RPM, speed, velocity and contact events, local throttle and brake intent, and surface markers from the visual track query. Remote slip and compression cues are estimates. Audio uses the existing four motor voices and six one-shot voices in the central mix.
- The Firework launch starts with a short crack and fuse hiss. Acceleration, braking, drift, and Firework launch each alternate between two synthesized samples with deterministic pitch and gain variation. All cue sources are original synthesis.
- **Options → Race SFX** has separate persistent controls for Motors, Tires, Impacts, and Weapons. They start at 100% for existing saves and multiply Master and Effects. In Unity, edit [RaceSfxTuning](../Assets/Resources/RaceSfxTuning.asset) for each cue's gain. A gain of 1 uses the authored level, 0 mutes the cue, and 2 doubles its gain before the voice mix.

## Venue atmosphere and HUD

| Venue | Authored treatment |
| --- | --- |
| Glasshouse Rooftop | Warm plaster, cooler sky fill, and clear greenhouse glazing with off-angle sheen. Patterned tiles at the fountain court and herb labels at the potting shelves give the rooftop recognizable points of scale. |
| Market Aisle Dash | Terrazzo, visible grout and wear, and overhead strip-light sheen. Freezer cases are cool and frosted, with distinct packaging and fixture colors in produce, pantry, butcher, checkout, and toys. |
| Sunset Patio Sweep | Low amber sun, long shadows, and warm haze behind the course. Glazed terracotta, wicker, and porcelain coffee settings reinforce the café scale. |
| Río Claro Descent | Canopy light patterns follow the asphalt, warmer exposed stretches open into blue-green distance haze, and ferns and gravel give the road shoulder texture. |

Edit `TrackAtmosphere` on the root of each packaged scene. The front end applies it when the venue becomes current and restores the offline venue after an online race. The component reuses the front-end key light and limits fixture tint to five existing lights. It also controls Ink shadow color and smooth-surface sheen. Full Ink softens toon band edges, preserves source alpha masks through lighting and shadows, and caps outline width per viewport. The painted car contours receive a small highlight to help separate them from scenery. Outline fog follows the same distance as lit surfaces. If you regenerate a venue from an editor recipe, retain the atmosphere component, its fixture references, and the scene-authored art details.

## Race HUD

- The transmitter-style speed and RPM instrument shares the club menu palette. The timing card shows position, lap count, current lap and session best. Point-to-point races use the elapsed clock. Four-way split-screen keeps both lap clocks and the segmented tachometer in each viewport.
- The grid slate shows the venue, format and start lamps. Driver plates are text-only at the start. Portraits stay in the lobby. Camera Motion controls the grid sequence.
- The compact course map draws the baked racing lines, with ordered gates as the fallback. Amber marks the focused car and smaller cream markers show other active racers. Sustained motion against the current route segment triggers the wrong-way warning, which uses accepted state online.
- A new pickup pulses the weapon indicator and names the item. Combat hit and block messages take precedence. Ordered checkpoint thirds provide intermediate sector splits and sustained position gains get a short cue. Lap comparisons stay on the timing card so the final-lap and finish banners have their own space.
- Completed local solo rounds save the best lap, or the finish time for a sprint, by course revision, car family, and handling model. The previous record is the benchmark for a new run. Split-screen and online drivers compare against their own best lap in the current round.
- Spectator views show the watched driver’s name, position and lap, move the map focus to that car, and show a next-racer hint.

## Club details and sound

- The club posts event notices on a rooftop growers' sign at Glasshouse, a stockroom count board at Market, a café chalkboard at Sunset, and a Spanish trail notice at Río Claro. The signs use original low-poly Ink-lit artwork and a shared flag motif. Planter leaves, a stock ticket, a terrace lantern, and a trail ribbon respond to air and passing cars, alongside the existing pennants, bunting, and parasol fabric.
- `TracksideClubDetails` exposes the placard style, size, placement, accent, and optional decorative renderers on the track root. The renderer list excludes static-batched objects and physics hierarchies. The sway respects VFX Density and uses the racers' displayed positions in local and online races.
- The venue ambience accents distinguish rooftop gusts and passing traffic, compressor ventilation and a relay click at Market, patio crockery, and forest birds and rustling foliage. The sounds are original synthesis and reuse the existing one-shot voices and Ambience mix control.
- Touring and RC Truck brake lenses brighten from the applied brake state of simulated cars. The Buggy's receiver whip flexes while its exposed coils track individual wheel travel. The Truck’s bed-mounted fan spins in response to motor RPM. Simulated wheels keep their measured rotation and steering throughout body lean. Client wheels estimate rotation and steering from accepted telemetry while the chassis and wheel mounts remain independent.
- The four liveries identify Touring #12 Lampwick, Buggy #27 Siltline, RC Truck #58 Bench Haul, and Drift #86 Switchyard. The shared Ink atlas matches the modeled roof and rear numbers and adds side sponsor marks. Dust uses wheel contact or the client’s visible road query. Scuffs follow wall and collision contact. The contact shadow uses the existing ground sample and fades as the chassis rises. Wear resets with the race. See the [car model guide](art/CLUB_CAR_MODEL_GUIDE.md) for future family art and animation setup.
- The original eight-bar, 138 BPM *Workbench Break* uses synthesized percussion, bass, and keys. One mono music voice follows menu, countdown, race, final lap, and results. It ducks under gameplay cues and starts at 50% in Options. Master, Music, Effects, and Ambience settings persist locally. The score uses no samples or external assets.
- The music loop holds about 222,600 mono samples at 16 kHz. Each venue notice uses two small Ink meshes, one shared 8×1 palette, and one lettering renderer. Sway updates cap at 25 Hz and 12 decorative transforms per active venue.

## Combat and finish presentation

- The six weapons use distinct launch cues within the existing pools. Firework and Spinner have different motion trails. Oil displays a dashed arming ring. Accepted hits follow the target, while ordinary world contacts use lighter effects and a quieter cue. Pickups burst upward and scale back in on respawn. Online peers use the accepted live set and impact events. Availability-only pickup events use a neutral cue. A weapon that appears and resolves between snapshots can show its impact alone.
- Single-player results offer a short, slow-motion finish highlight and a photo camera. The highlight replays a bounded buffer of the winner's recent poses with a visual-only copy of the car. Photo Mode opens on the finish pose. Use arrows or the right stick to orbit, Q/E or the triggers to zoom, J/X to hide the help, and Esc/B to return to results. K/Y saves a PNG in the desktop player's persistent data folder. WebGL uses the browser or system capture controls. Results in other modes retain the existing spectator flow.

## Validation and playtest route

The results below are from the previous presentation pass. The additions above still need the three validation groups listed here. Wait for approval before launching them.

### Unity integration

In Unity 6000.6.0f1, the focused EditMode suite passed 32 cases. The latest result for each of 51 focused PlayMode cases passed, including local and two-peer transport, rematch, viewport HUDs, audio and VFX, authored scenes, and the temporary venue capture. The proxy camera fixtures compare 40, 80, and 120 km/h, exercise Camera Motion Off, and check clearance against a copied box with client physics disabled.

For this pass, compile and import the new assets and run the focused suites. Check isolated mesh queries, scene unload on rematch, pooled combat effects, vehicle paint through family switches, per-driver look-back input, corner sampling across a checkpoint, the post-respawn camera settle, and the packaged camera tuning asset. Check Ink cutouts, audio cue routing, active-voice muting, Race SFX save migration, and the proxy wheel and chassis separation during landing and recovery. Check portrait-free starts, owned pickup feedback, wrong-way timing, and the spectator HUD target.

### Race playtest and capture

The four authored venues accepted controller input from their grids. The Glasshouse capture also exercised four active local views and confirmed that compact driver and lap labels fit after the sizing fix. For a longer playtest, drive the Glasshouse bridge, Market freezer and checkout aisles, Sunset timber crest, and Río Claro canopy and bridge. Compare camera response across jumps, braking, wall contact, weapon hits, and recovery. Try Reduced and Off for camera motion and vibration. Complete at least two laps to check the best-lap display, and repeat a pass near a reactive prop with VFX Off.

For this pass, check the grid sequence, sector and position cues, each weapon, the four venue signs and ambience cues, wear reset, and the highlight and photo controls. Try look-back in a tunnel or near a barrier, approach a fast bend, and recover while looking back. Check track-edge clarity and car silhouettes at speed through greenhouse glazing, freezer aisles, terrace shadows, and the forest canopy. Listen for acceleration, throttle lift, braking, road changes, low and high slip, Firework launch, a suspension bump, a landing, and a glancing or heavy hit. Compare the four motors and repeat with split-screen, an owned remote view, and a physical gamepad. Turn each Race SFX group down and back up during the relevant cue.

For vehicle art, compare the four liveries in Clean 3D and Full Ink. Drive the Buggy over an asymmetric bump, brake with Touring and RC Truck, and watch the fan after a throttle change. Check the contact shadow on slopes, landings, and recovery, and compare the client view with the simulated car.

For the HUD, read speed, both lap clocks, and the minimap at four-view size. Pass a nearby racer, turn against the route, then recover in the correct direction. Verify pickup and hit priority, lap comparisons alongside final-lap feedback, personal bests across solo rematches, and target cycling after the first finisher in local and online races.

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

Build macOS and WebGL from the current revision, drive a full WebGL race in Chrome, and profile equivalent split-screen runs on target hardware. Check render timings, splits, memory, and audio voices against the baseline before tuning effect budgets.
