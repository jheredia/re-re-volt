# Stage 10 handover — Relay foundation in progress

## Glasshouse Rooftop playtest fixes

`rooftop-v5` raises the potting wing from 2.9 m to 4.1 m, closes the storage
bays under the roof and behind the fountain, and keeps the lower crossover
open. The raised decks extend beneath their rails. The finish-side rail is
open on the descent so drivers can aim for the finish after clearing the roof
checkpoints. The U-turn runs to the parapet with wall-mounted chevrons.
Planters close the pit-table pocket and continuous flashing seals the opening
straight at the base of the walls.

The chase camera pulls in around solid geometry. Decorative suppression
requires sustained coverage of the car and leaves collidable props visible.
Oblique wall contacts preserve along-wall speed. The same weapon placement
code serves local races and online hosts. It aims Bolts uphill and places oil
closer to the rear of the car, aligned with the road and visible to the chase
camera.

Unity compiled and structurally validated the baked scene. Remaining driving
checks cover the full lap and finish jump, camera visibility and wall slides,
and Bolt and Oil on the ramps and on level ground. Check the camera and weapon
presentation on a remote client during the next online playtest.

## Glasshouse Rooftop model pass

`rooftop-v4` replaces the blockout pots, crate stacks, fountain and hose
reels with reusable mesh-based props under `Assets/Prefabs/Track/GardenDetails`.
The models include rolled clay rims, curled foliage, rounded timber edges and
recessed slats, a helical hose, a carved limestone basin and water ripples, and
an enamel watering can. The materials use authored color and height-derived
normal textures. The scene uses shared meshes and separate prop colliders.
The route, checkpoint positions, and ramp surfaces keep their previous layout.
Unity compiled the bake and rendered the same seven course views plus three
prop close-ups. Driving, prop clearances at speed, AI, and Relay remain runtime
checks.

## Glasshouse Rooftop scenery polish

`rooftop-v3` extends the outdoor straight to the parapet. Its first two gates
and finish gate cover the passing width. The outdoor hairpin has taller foam
curbs and chevron boards. The greenhouse uses lower opacity glazing, shaped
plants, tagged center pots, seed trays and shelves. The outside turn has
painted edge marks and a limestone fountain. The crate ramps and drop have
guard walls, with shaded timber grain and hazard strips on the drivable ramp
prefab and a separate dark board texture on support crates. Solar panels,
tools and planters dress the elevated and landing sections.

The original seven review cameras were retained for the new scenes. The
Unity bake and renders are authoring evidence; race completion, ramp
clearance at speed, passing on the full straight, and AI remain PlayMode checks.

## Glasshouse Rooftop scenery draft

The revised scene uses the approved outdoor opening straight and hairpin,
then enters the glasshouse through the far door. The indoor aisle has center
pots and two drive-up benches. The exit crosses under the potting wing and
turns right toward two crate ramps. The elevated loop turns right, descends
to the terrace, then turns left toward the finish stripe. The scene retains
the four-place grid, ten ordered checkpoints, recovery anchors, four pickups,
and per-checkpoint AI guidance. Its catalog revision is `rooftop-v2`.

`GlasshouseRooftopAuthoring.BakeDraft` submits one course definition to the
shared scene baker. The plywood ramp, support crate, potting bench, and
terracotta planter are reusable prefabs in `Assets/Prefabs/Track/ClubScenery`.
The retired combined showcase command and Freight Yard catalog/build entries
are removed. The supermarket is the next course to design.

The Editor bake checked the scene structure and the seven review renders use
one saved scene with temporary review lighting and cars. Driving, landing
feel, AI completion, and Relay behavior still require playtesting.

## 2026-11-19 showcase courses and Editor compile fix

The two spectator assertions that blocked Editor compilation now use constraints
supported by the project's NUnit version. The isolated Unity 6000.6.0f1 import
compiled the fix. No PlayMode suite was run.

Glasshouse Rooftop and Canal Freight Yard replace the beta template and
Neighborhood in the local and Relay catalogs and build scene list. The retired
scene assets remain available for editing, and the beta template still backs
the Editor authoring workflow. The original four fixed tracks remain playable
options. Both showcase courses are saved editable Unity scenes in
`Assets/Scenes/CustomTracks`, built with
`ShowcaseTrackBakeCommand.BakeBoth` in the isolated project. Each has a
four-place grid, a three-lap route, ordered gates, baked AI steering points,
recovery poses, four pickups, and a jump crest with a continuous landing.

Rooftop scenery includes a greenhouse, planted beds, and a city backdrop.
Freight scenery includes cranes, a barge, a warehouse, and stacked containers.
The materials include new tile, rubber, steel, and concrete surface textures.
Both scenes passed the Editor bake's structural validation. Drive feel and
jump landings, independent AI laps, in-game visual readability, and a live
Relay session on a showcase course remain pending.

## 2026-11-18 combat, collisions, and finish spectating — source checkpoint

The local Bolt and host-authoritative online Bolt now share a bounded hit response:
an accepted hit sheds up to 3 m/s of horizontal speed without reversing the
target or changing its vertical motion. The existing one-second motor/steering
disruption, fire cooldown, projectile physics, pickup slot, and ownership remain
authoritative. Local and online HUDs briefly identify a hit to the shooter and
target, and mark a Bolt stopped by world geometry as `BLOCKED`. This addresses
the owner's report that a fired Bolt/rocket appears to do nothing; live hit
registration and the perceived strength of the response still need play checks.

Static-wall grazes now retain a bounded portion of along-wall momentum for
both human and AI cars. Head-on strikes, road landings, dynamic car collisions,
recovery, and handling remain governed by their existing systems. This is a
first pass at less punitive crashes, not proof that AI no longer stalls.

When a local or online racer finishes, that player's existing chase viewport
automatically follows the leading unfinished racer, including a bot. Local
presentation motion is suspended for the finished owner's car, and returning
to the local lobby restores their own camera. The implementation adds no
spectator input, free camera, new viewport, or race authority.
Local and host spectator views also re-evaluate the leader after an accepted
checkpoint, so a lead change updates the target without snapping the camera
when the current target remains in front. The remote-client view already
re-evaluates from each accepted snapshot.

Finished players can now use Tab or their paired gamepad's right shoulder to
cycle unfinished racers in their own viewport. Local input comes from the
roster-owned `InputUser`; online input comes from the peer's existing paired
`OnlineLocalInputSender` bindings and is never sent as a host command. The
camera falls back to the leading active racer if its selected target finishes.
The HUD displays the control hint. Cycling is ignored before the owner finishes
and while the local controls are suspended. This continuation is source-only:
focused local/host/client PlayMode checks were authored, but no Unity compile,
test, build, or live device check was run under the owner's feature-first
validation preference.

Focused EditMode and PlayMode regression checks were authored but **not run**.
The owner requested notification before validation. Pending checks for this
slice are Unity compile, the two pure response test fixtures, local/online
combat-hit and spectator fixtures, and a driving check of wall grazes and
head-on impacts. The previously pending Stage 10 groups remain two-peer
loading/cleanup, split-screen/style readability, matched macOS/WebGL Relay
builds, and the integrated suite. Do not claim a playable beta from this
source checkpoint.

## 2026-11-18 baked-route AI turn anticipation — source checkpoint

Generated-track AI now measures the sharpest horizontal bend within its
existing 3.5–8 m baked-line preview. At 28 km/h or less its command is
unchanged; above that speed, a bend of at least 65 degrees caps throttle and
requests braking before the steering target itself turns sharply. Fixed tracks
without a baked line keep the accepted checkpoint policy. This is guidance
only: ordered checkpoint triggers, lap progress, recovery, and the race-wide
handling model remain authoritative. Two focused EditMode assertions were
authored for the preview bound and conditional response, but **no Unity check
was run**. The single previously accepted generated-track AI case completed
in 84.166 s under a 90 s limit, so even this bounded extra braking must pass
the unchanged case and representative obstacle/elevated routes before any AI
reliability claim.

## 2026-11-16 validation group 2 — saved local track and AI driving

The owner approved the focused local-driving group after group 1. An isolated
Unity 6000.6.0f1 project compiled the new PlayMode fixture. It saves and
reloads a 9 m closed-loop draft with a collidable crate, then builds the real
generated runtime. Grid support, ordered checkpoints, four pickup supports,
human keyboard driving, AI recovery, and physical ordered AI crossings were
checked. The first AI run passed the support case but stalled at lap 2/3 after
17 crossings: 1/2 PlayMode. The generated racing line's one-to-two-sample
preview did not give the bot enough distance to steer around the obstacle.

`AIBakedRacingLine.LookAhead` now projects onto the nearest guide segment and
previews a bounded 3.5–8 m distance toward the next gate. The focused AI
EditMode fixture passes **10/10** and the saved-track PlayMode fixture passes
**2/2**. The three-lap AI case took 84.166 s, leaving a narrow margin under
its unchanged 90 s deadline; this is one layout and one run, not a broader AI
reliability claim. Evidence: `/private/tmp/rc-group2-20261116.GDHT6J/`
(`ai-guide-editmode.xml`, `local-drive.xml`, `local-drive-guidance.xml`, and
matching logs). The isolated run did not open the working Unity project or
change any user draft. The fixture builds the saved draft through the runtime
API; it does not exercise the editor button or visual editor interaction.
Two-peer online loading, split-screen/style readability, macOS/WebGL Relay
builds, and the integrated suite remain separate owner-approved groups.

## 2026-11-16 validation group 1 — recent in-game editor and handling source

At `ce0f38c`, Unity 6000.6.0f1 imported and compiled a clean `git archive`
copy of the committed branch. The batch command exited 0 with no C# errors.
`VehicleManager.cs:55` emitted the previously documented obsolete-API warning;
the licensing service also logged an unavailable refresh token, but the Editor
completed import and tests. The focused EditMode run passed **63/63** with no
failures, skips, or inconclusive cases: tachometer 3, demo preferences 15,
in-game editor route 10, AI driving policy 10, online lobby 10, and online
driving snapshot 15. The duplicate-local test declaration discovered before
the run was corrected and committed at `ce0f38c`. Evidence:
`/private/tmp/rc-group1-20261116.5VfhSJ/compile.log`,
`focused-editmode.xml`, and `focused-editmode-run.log` beside it. No Unity
process ran against the user's working project, and its pre-existing changes
were untouched. This proves compilation and those focused source contracts;
local editor interaction/driving, two-peer behavior, split-screen/style
readability, macOS/WebGL Relay builds, and the integrated suite remain pending
separate owner-approved validation groups.

## 2026-11-12 validation group 1 — Editor authoring

At commit `65fc5a5`, an isolated Unity 6000.6.0f1 batch project completed a
fresh import/compile and Editor command transaction with exit code 0. The
saved beta template and four editable built-in scenes reopened and passed
structural validation. A disposable custom track was created, extended with
a checkpoint/recovery pair, saved/reopened, and synchronized; a Patio scene
override was activated and deactivated back to its generated catalog entry.
Evidence: `/private/tmp/stage10-group1.JmXO9l/group1-report.md` and
`group1-unity.log` beside it. There were no compiler errors; the existing
`VehicleManager.cs:53` obsolete API warning appeared twice. The original
workspace was unchanged apart from its pre-existing `re-re-volt.slnx` edit.
Scene View appearance, local Play-start/preference restoration, driving/AI,
two-peer loading, HUD readability, player builds, and the integrated suite
remain outside this group.

## Scene View track-authoring overlay — source-only checkpoint

Selecting an authored track root now displays checkpoint order/direction,
grid and recovery poses, pickup positions, and missing/duplicate/out-of-range
index status in the Unity Scene View. It is read-only and does not alter the
runtime track contract. The Editor assembly compiled during scene asset
creation; visual inspection is deferred with the other owner-approved checks.

A separate Editor command can launch a saved, registered open course through
the real local FrontEnd while temporarily selecting its ID. It refuses dirty,
invalid, unregistered, or metadata-mismatched scenes and restores the prior
Play-start scene and local selection on exiting Play mode. Baked built-in
courses must be activated before this command can load them. The Editor
assembly compiled, but this playtest command has not been used.

## Four editable built-in course scenes — content checkpoint

Unity 6000.6 batch asset creation saved editable scenes and owned materials
for RC Club Workshop, Sunset Patio Sweep, Market Aisle Dash, and Club Bridge
Exhibition under `Assets/Scenes/CustomTracks`; Workshop also owns eight saved
surface-decal meshes. The batch command exited successfully after using a
Single temporary scene because Unity rejected activation of a new additive
scene in batch mode. No production catalog override or build scene list entry
changed. The scenes are starting assets for hand editing, not accepted playable
replacements: scene reopen, local/AI driving, visual styles, pickup/recovery,
and Relay behavior still require owner-approved validation.

An Editor-only deactivation command is now available for a previously activated
built-in bake. It removes that one override, disables its build-list entry,
and leaves the editable scene/assets intact, with rollback for manifest and
build-list changes. An isolated Unity batch check activated and deactivated a
Patio override; no production override has been switched.

## Race telemetry dials — source-only checkpoint

Offline and private online per-player HUDs now include viewport-local speed
and virtual engine tachometer dials. Offline values come from the local vehicle;
online values come from bounded host-published race snapshots. The engine
readout is presentation-only because the car has no simulated gearbox. Local
setup applies one handling model to all human and AI cars. The online host now
has a race-wide A–D handling choice in the lobby; its snapshot carries that
choice and host composition applies it to every human and bot. A change
invalidates human ready flags. This online choice is source-only and awaits
owner-approved Unity and two-peer validation. The snapshot wire version and lobby compatibility
fingerprint changed, so peers need matching builds. The source was reviewed,
but Unity compilation, one-to-four-player layout captures, snapshot tests,
and live Relay behavior remain pending owner-approved validation.

## In-game editor road-width choice — source-only checkpoint

New drafts now default to 9 m road width and the editor can toggle between
9 m and legacy 7 m. Schema-1 saved drafts load at 7 m; schema-2 drafts carry
the selected width, and layout revisions change when it changes. Preview,
road/bridge geometry, checkpoint gates, prop placement, and clearance checks
use the same width. Unity compile, saved-draft migration, actual driving and
AI behavior, and visual usability remain pending owner-approved validation.

## In-game editor AI guide — source-only checkpoint

The closed-loop draft validator now selects a deterministic, continuous
three-lane sampled route around collidable road props. A prepared Test Drive
attaches each piece's guide to its exit checkpoint. Local and host-owned online
AI drivers can steer toward that guide while the existing checkpoint triggers,
lap rules, recovery, and vehicle physics remain authoritative. Fixed tracks
without a baked guide keep their previous steering path. Focused source tests
cover deterministic baking, an obstructed center lane, and bounded look-ahead;
Unity compilation and actual AI laps on flat, elevated, and obstacle courses
remain pending the owner's validation signal. This is for the current single
loop; reconnecting branches and manual checkpoint milestones remain future
editor work.

## In-game editor prop revision — source-only checkpoint

The map now supports selecting an existing prop, moving it to another road
anchor, and removing that specific prop. Failed moves leave the original
placement intact; a successful edit changes the saved layout revision. Draft
storage format and Test Drive validation are unchanged. Focused source tests
were added, while Unity compile and player interaction remain pending the
owner's validation signal.

## In-game editor draft library — source-only checkpoint

The in-game library now offers Copy and a five-second second-click Delete for
saved drafts. Copy creates a new local ID with the same route, surfaces, props,
theme, and road width; Delete removes the local save and its recovery backup
without touching a portable export or another copy. The editor refuses these
operations when current unsaved edits would be lost. Focused draft-store tests
were authored but not run. Unity compile, controls, and persistence still await
the owner's validation signal.

## In-game editor map diagnostics — source-only checkpoint

The map now paints invalid road/support pairs, individually invalid props, and
the first road piece with no car-width lane in red before Test Drive. The
validator returns the same indexed prop and lane errors used by the existing
Test Drive gate; its checkpoint, road, and obstacle rules are unchanged. Route
diagnostics are cached until a piece, prop, or road width changes. A focused
source test covers an obstacle-blocked piece and a prop beyond the road edge.
Unity compile and editor interaction remain pending the owner's validation
signal.

The editor can also toggle a thin green overlay of the currently baked AI
guide on a valid closed draft. It uses the same cached lane samples that Test
Drive attaches to checkpoints, so moving an obstacle updates the preview.
The overlay is top-down and does not convey height; elevated routes still need
player inspection. This presentation change is source-only and unvalidated.

## In-game editor placed-surface revision — source-only checkpoint

After selecting a numbered road piece, the editor can apply the currently
chosen Standard, Slick, or High Grip surface to that piece. It keeps sockets,
topology, and props in place and updates the saved layout revision. The start
grid remains Standard as required by the existing saved schema. A focused
source test covers invalid indices, unchanged sockets, save/load, and revision
change; Unity compile and actual driving/grip checks remain pending the owner's
validation signal.

## In-game editor raised-road map filter — source-only checkpoint

The map can cycle through ALL and each configured road level. Other decks fade
behind the selected deck; road numbers, props, and the green AI guide show only
on that level. Clicking a ramp or placing a prop uses the sample's height, so
the lower and upper halves select with their respective decks. Changing levels
clears the current piece/prop selection and cancels a pending prop move without
changing the draft. A focused source test covers flat roads and both ends of a
ramp with a raised maximum-level setting. Unity compile and in-player editing
readability remain pending the owner's validation signal.

The map also offers FIND RED when an overlap, invalid prop, or blocked lane
marks a road piece. It centers the first affected piece, switches to its level,
and selects it without editing the draft. This navigation control is source-only
and awaits in-player readability checks.

## Stage 9C generated-to-scene bake — implementation checkpoint

Editor commands now prepare durable editable RC Club Workshop, Sunset Patio
Sweep, Market Aisle Dash, and Club Bridge Exhibition scenes from their
generated layouts without changing the playable catalog or build scene list.
They persist generated material/mesh assets and translate grid, checkpoint,
recovery, pickup, surface, visual-style, and decoration
markers. The commands produced saved assets in Unity, but no generated scene
has been accepted. Later owner-approved validation must inspect and compare each saved
scene before its stable catalog ID is switched to scene loading. RC Club
Workshop's extra surface-decal meshes and exact style flags are included in
the command; saved-scene and player behavior remain unverified.

## Opt-in built-in scene overrides — Editor transaction checkpoint

The catalog can now replace any of its four generated courses with a
scene-backed definition under the same stable ID and selection slot. An Editor
activation command accepts only a saved, structurally valid bake with matching
lap/checkpoint counts and a new explicit content revision; it updates the
scene, manifest, and build list with rollback. Startup retains the generated
Workshop shell while an overridden default scene loads, and Start remains
locked unless the selected ID and runtime type match the active circuit.
The online compatibility fingerprint includes scene-vs-generated source and
revision. An isolated Editor transaction passed, but no production override
has been activated or driven.

## Scene-track authoring workflow — Editor transaction checkpoint

A scene-track manifest and two Unity Editor commands now let a designer copy
the beta template into a registered custom course, then synchronize saved lap,
checkpoint, and revision metadata after editing. Custom entries follow the
four generated courses and beta template in deterministic ID order for local
and private online selection. The scene remains geometry authority; the
manifest holds selection and race-setup metadata. This slice has received
source review and an isolated Unity 6000.6 batch transaction covering creation,
checkpoint pairing, scene reopen, and metadata sync. Interactive local
selection and online player behavior remain unverified.

## 2026-11-10 scene-authored online loading checkpoint

The editable `custom-beta-track` template is selectable in the private online
lobby. A scene-only `Loading` phase waits for host and client load reports that
match the locked track ID and `beta-template-v1` revision before Countdown.
Host authority binds the authored course; the client binds a collider-free
visual copy. Timeout, mismatch, leave, peer loss, and rematch release scenes.
The four generated tracks retain their prior synchronous composition. The
focused local UDP PlayMode fixture passed **4/4** at
`/private/tmp/scene-online-final-four-results.xml`. The authored scene path
has not yet been tested in a fresh macOS/WebGL pair through Relay, and the
template has not been proven as a completed three-lap course. The revision is
explicit metadata, not an asset hash; bump root and catalog revisions together
after editing track content. Conversion of the four generated tracks to
editable scenes is still planned.

## 2026-11-12 FrontEnd startup check

Commit `04c268f` adds `FrontEnd.unity` as the first enabled build scene and
keeps `SampleScene.unity` disabled as a migration/test scene. In Unity
6000.6.0f1, an Editor Play Mode check opened the FrontEnd title, entered and
left the private lobby with F8/Escape, joined one keyboard player, and reached
a running three-lap local race with HUD and timer. The final Console had zero
warnings and errors. This establishes front-end startup and local flow, not a
Relay host/join or authored-track player-build check. The current FrontEnd
still composes code-built courses at runtime; those courses have not been
migrated to separate editable scenes.

The owner selected Unity Relay for private online friend sessions. A player
still hosts the race; online AI must be simulated by that host, with at most
four human and AI racers combined. Offline local play remains supported.

The initial connection adapter and independent peer-to-racer roster contract
are implementation foundations, not an online game. Unity 6000.6 compiled
with Netcode for GameObjects 2.13.3
and Multiplayer Services 2.4.0. The former is a pre-release and requires
ongoing compatibility evaluation. Earlier proposed versions NGO 2.7.0 and
MPS 1.2.0 failed compilation on this editor. Focused EditMode results:
Relay guard 1/1 and roster 6/6, under
`/private/tmp/stage10-relay-foundation-check/`. No real service session has
been created, and these tests do not validate actual connections or racing.

An opt-in connection-only screen is available from the empty title with F8;
it supports keyboard host, join code and leave, and explicitly says racing is
not yet implemented. Unity compiled and its isolated lobby state tests passed
3/3 (`/private/tmp/stage10-lobby-validate.TnQIIU/results-rerun.xml`). The
screen itself has not been runtime-validated and requires a keyboard; controller
navigation, cancellation and a genuine connection remain outstanding.

The host-driving transport slice is now also in place: `OnlineRaceMessageRouting`
uses bounded NGO named messages for validated peer input and host-only snapshots
at an explicit 20 Hz, post-physics cadence. A client validates and observes
defensive snapshot copies only; it cannot own the host world or submit a
snapshot. Unity 6000.6 compiled this slice and the focused PlayMode wire tests
passed 3/3 (`/private/tmp/stage10-ngo-routing/results-final.xml`). It is still
not evidence of a live Relay connection, a second peer, client vehicle
presentation, race UI, combat, or a complete online race.

Client snapshot presentation now creates visual-only vehicle proxies and
peer-local split-screen chase cameras for the authenticated local human racers.
It never creates a Rigidbody, wheel collider, controller, local input device,
race manager, or audio listener. Unity 6000.6 ran the focused presentation
PlayMode coverage 1/1 (`/private/tmp/online-client-presentation-results.xml`).
This validates presentation ownership in-process only; a real peer connection,
snapshot interpolation under latency, start composition, and complete game
flow remain next.

The online round coordinator now owns lobby-to-round composition: validated
Start builds the host world plus routing, clients build only routing and visual
presentation, and disconnect/lobby return tears those resources down. Results
return through the lobby/rematch boundary. Focused Unity PlayMode coverage
passed 4/4 (`/private/tmp/stage10-round-composition-results-final.xml`). This
is an in-process lifecycle test, not a real Relay session or two-peer race.

Next: integrate the roster with authenticated transport identities, online
setup and host authority; add cancellation, disconnect handling, simulation,
state replication, AI, and results/rematch. Validate with two real peers and
across separate networks. Cloud project selection, service activation, terms,
and any billing configuration require the owner; no cloud setup was performed.

Preserve the owner's existing uncommitted architecture-document change and
protected InputHandler and feedback files. Unity generated a default network
prefabs asset and solution-file changes during compilation; do not assume
either is approved for inclusion. The package lock was resolved by Unity.

## Cloud continuation — 2026-10-24

The next authoritative-lobby slice is implemented from pushed baseline
`3cee4b0`. See [implementation and validation](STAGE10_AUTHORITY_LOBBY_IMPLEMENTATION.md)
for exact scope, controls, validation, and remaining integration.

The host now assigns transport-derived peer/racer ownership and controls
ready state, tracks and 0–3 bot slots. Controller lobby navigation and join-code
entry, cancellation/late cleanup, protocol compatibility and disconnect paths
are implemented. Pure authority/input/session/roster coverage passes 29/29 in
standalone Mono/NUnitLite. This cloud environment has no Unity Editor: the new
Unity adapter/UI has not compiled or run here, and no real peer/Relay connection
was attempted. Online world simulation is still absent and Start is disabled
in both UI and adapter. Bots are selected only, not simulated online yet.

The architecture proposal file and protected input/feedback files are untouched.
The owner's unpushed local changes are not part of this checkout. No service,
terms, or billing setup was performed.

## Host-world source continuation — 2026-10-28

The lobby is published in draft PR #1 (GitHub `1d5d20e`, tree identical to local
`37312b2`). A separate worktree now contains a host-only world owner using the
existing race/vehicle/track/recovery/AI systems and a validated driving-snapshot
contract. See [host-world implementation](STAGE10_HOST_WORLD_IMPLEMENTATION.md).
Standalone contract/state compilation and tests pass 41/41. Three PlayMode
fixtures are source-only: Unity is unavailable, so the host module and shared
RaceManager isolation seam are uncompiled/unrun in Unity. Start remains gated
because input/snapshot transport, client replicas, pairing/cameras and gameplay
UI are not integrated. No claim of playable online racing or offline parity is
made. Owner-local asset changes remain untouched in the original checkout.

## Local branch continuation — 2026-10-28

The Cloud draft-PR work was reconciled onto `codex/local-multiplayer-prototype`.
The local branch now contains the authoritative lobby, isolated host race world,
NGO input/snapshot routing, client car proxies/split cameras, and a round
coordinator. Focused Unity evidence before this continuation: online contract
EditMode 25/25, lobby EditMode 11/11, host world PlayMode 3/3, routing 3/3,
client presentation 1/1, and coordinator host-world 4/4. These are local
in-process checks, not live Relay proof.

The local-input/view slice binds a peer's locked human roster to unpaired
physical devices for the duration of a round. Keyboard takes the first local
racer; remaining racers use distinct gamepads. A solo racer may also use the
first gamepad as a fallback. Device users are released on teardown, and a
disconnect produces neutral controls rather than reassigning another player's
controller. The sender emits 30 Hz quantized throttle, steering and brake
commands plus a one-shot recovery edge. The host input authority still
validates epoch, round, owner, sequence and rate before physics. Fire and pause
were not yet wired to online gameplay at this checkpoint.

Host-local chase views follow real authoritative cars; clients build the
selected course only as non-colliding scenery and follow host-accepted proxy
cars. The offline circuit and HUD are hidden during an online round and
restored on teardown. Focused Unity 6000.6 PlayMode checks pass client
presentation 1/1 (`/private/tmp/stage10-online-local-input-smoke.xml`) and
host-local view 1/1 (`/private/tmp/stage10-host-local-view-smoke-fixed.xml`).
Compilation completed in those runs. This slice has not been exercised with
two live peers or Relay; device binding still needs dedicated runtime testing
for four local slots, disconnect and rematch.

Before calling Stage 10 playable: verify a real two-machine Relay session and
cross-network joining; add online race HUD/results, online combat and pickup
authority/presentation, input-device assignment/error guidance in the lobby,
snapshot interpolation and latency checks, disconnect/rematch flows, and full
stage-end tests/builds. Keep the protected InputHandler edit and all feedback
files untouched. Cloud service activation/terms/billing remain with the owner.

## Online HUD source slice — 2026-10-28

The next source slice adds a peer-local countdown/lap/position/time/results
HUD driven by the existing authoritative host snapshot and client-accepted
snapshot events. Its owned files are `Assets/Scripts/Online/Unity/OnlineRaceMessageRouting.cs`,
`OnlineRoundCoordinator.cs`, new `OnlineRaceHud.cs` and `.meta`, and new
`Assets/Tests/PlayMode/Online/OnlineRaceHudTests.cs` and `.meta`. The initial
test-assembly-only `TMPro` reference failure was removed by exercising the
read-only HUD diagnostic API. On 2026-10-29, Unity 6000.6 compiled and the
focused `OnlineRaceHudTests` PlayMode fixture passed **1/1** at
`/private/tmp/stage10-focus-20261029-hud.xml`. The former Safe Mode Editor
process 2907 had exited before this run; no Editor was force-quit. This is
in-process HUD ownership/formatting/cleanup evidence, not live Relay evidence.

## Local device preflight source slice — 2026-10-28

A narrow source change makes the online lobby refuse Add Human, Ready, and
host Start when the local peer lacks enough unpaired keyboard/gamepad devices
for its human roster.
It displays local device capacity and keeps a failed round-composition reason
visible. A client that cannot compose its locked round leaves the session on
the following Update, so it cannot remain a ghost racer on the host. This
changes only `OnlineLocalInputSender`, `OnlineLobbyEntry`, and the coordinator's
error text; it does not alter racer ownership or race authority. Unity 6000.6
compiled these sources. A new isolated Input System PlayMode test proves
unpaired/enabled device counting, paired-device exclusion, and the four-racer
cap (**1/1**, `/private/tmp/stage10-focus-20261029-input-retry.xml`). The
online test assembly now references the Input System and its test framework.
The lobby's button actions and real disconnected-device UX have not been
exercised in a live Relay session, so the preflight remains provisional there.

## Client visual interpolation source slice — 2026-10-28

Client-only presentation now interpolates visual proxy transforms between
accepted snapshots over the observed bounded arrival interval (35–120 ms).
The first state, a recovery revision, or a correction of at least 8 m snaps
immediately. It never extrapolates beyond the latest host state or writes
Rigidbody, wheel, race, or input authority. Presentation executes before chase
cameras in LateUpdate. Unity 6000.6 compiled this change and the focused
`OnlineRaceClientPresentationTests` PlayMode fixture passed **1/1**, covering
ordinary easing and recovery snap behavior
(`/private/tmp/stage10-focus-20261029-client.xml`). Do not infer live-network
smoothness from this in-process test.

## Next Stage 10 integration boundary — 2026-10-29

The three focused fixtures above are green; no full online/offline suite or
player build was run for these source slices. The next implementation gap is
host-authoritative online combat and pickups (including inventory, cooldowns,
projectile/hit effects, and snapshot/event presentation) without changing
offline combat authority. A follow-up source slice now emits the already-
validated `Fire` input edge from Space or gamepad X/Square; Unity 6000.6
compiled it and the adjacent device fixture passed 1/1
(`/private/tmp/stage10-focus-20261029-fire-compile.xml`). This is only intent
wiring: the host's `ActionRequested` event has no combat subscriber yet, and
the mapping itself has no dedicated input-injection test. A retained host-world
test now proves an owner-validated `Fire` edge is forwarded exactly once and a
foreign peer is rejected; the focused host fixture passes **5/5**
(`/private/tmp/stage10-focus-20261029-host-fire.xml`). Pause input and live
two-peer Relay validation also remain. Unity service activation, terms, and
billing still require the owner. Keep the protected `InputHandler`, feedback
files, unrelated architecture draft, generated network-prefabs asset, solution
file, and `.DS_Store` untouched.

## Host combat-inventory contract — 2026-10-29

`OnlineCombatInventoryAuthority` now binds one round's stable human racer IDs
to the existing `CombatInventory` and four `PickupCycle` rules. It admits no
pickup or fire before Racing or after Results/abort, excludes driving-only bots,
retains the one-slot inventory and 0.35-second fire cooldown, and rotates a
consumed pickup only after a successful collection. The host world creates it
after the locked roster is composed and clears it on teardown. Unity 6000.6
EditMode passes the focused authority fixture **2/2**
(`/private/tmp/stage10-combat-inventory-editmode-final.xml`); PlayMode host-world
composition passes **5/5** across the four fixed tracks
(`/private/tmp/stage10-combat-inventory-host.xml`). A batch EditMode invocation
exited before producing XML and is not counted as a test pass.

This is an engine-independent rule/lifecycle foundation, not player-visible
online combat. Physical pickup triggers, host projectile/oil simulation and
hits, snapshot/event replication, client VFX/HUD, and live Relay validation are
still required. Do not consume the held slot on Fire until the host has
validated a legal weapon spawn and live-weapon capacity.

## Host pickup collection and held-item display — 2026-10-29

The host now builds exactly four trigger-only pickup sites from each selected
track's authored positions. Only a real host racer collider during Racing can
collect, through the one-slot authority above. A full slot leaves the other
pickup available. The host markers have collider-disabled Bolt/Oil shapes,
register with the active visual style, and release with the round. The host's
20 Hz driving snapshot now includes each human's held item, validates the enum
and countdown state on clients, and paints it only in that peer's local HUD.
The race wire version and lobby compatibility fingerprint were bumped so older
clients cannot silently accept the changed snapshot schema.

Focused Unity 6000.6 results: authoritative snapshot EditMode **13/13**
(`/private/tmp/stage10-pickup-snapshot-editmode.xml`), online HUD PlayMode **1/1**
(`/private/tmp/stage10-pickup-hud-playmode.xml`), and host-world PlayMode **6/6**
(`/private/tmp/stage10-host-pickup-suite.xml`), including physical collection
and all-track composition. The changed wire codec passes **3/3** PlayMode
(`/private/tmp/stage10-pickup-wire-playmode.xml`). This is not complete online
combat: clients do not yet render pickup sites or availability, Fire does not
spawn a weapon, and hits, oil, VFX/audio and two-peer Relay behavior remain
unverified.

## Host-authoritative Bolt and Oil simulation — 2026-10-29

The host now consumes an owner-validated Fire edge only after a legal spawn
check, then simulates bounded Bolt sweeps or armed Oil hazards against the
authoritative car colliders. Hit modifiers, recovery grace, finishing and round
cleanup remain host-owned; driving-only bots can be hit but cannot collect or
fire. This reuses the existing inventory/cooldown contract without changing
offline combat. The host has no online weapon presentation yet, and no combat
state beyond the held slot is replicated to clients. This slice must not be
described as player-visible online combat.

Unity 6000.6 focused evidence: the full expanded host-world PlayMode fixture
passes **9/9**, including owner rejection, Bolt hit, Oil hit, and invalid Oil
spawn (`/private/tmp/stage10-host-combat-complete.xml`). The inventory
EditMode fixture passes **2/2** (`/private/tmp/stage10-host-combat-contract.xml`).
No live Relay/two-peer, results/rematch combat, or latency evidence exists.

Next: replicate bounded weapon spawn/motion/expiry, pickup availability, and
hit events or state without giving clients authority; render per-peer online
VFX/audio and pickup markers; then verify combat end-to-end over real Relay.

## Snapshot combat repair and peer-local visuals — 2026-10-29

The 20 Hz host snapshot now carries four indexed pickup offerings/availability
states and at most 16 live Bolt/Oil states (stable round-local IDs, shooter,
position, direction and age). The receiving contract rejects invalid counts,
foreign/bot shooters, nonfinite values, invalid phases and malformed directions,
and copies the arrays defensively. A snapshot-only presentation owner paints
client pickup markers and interpolated weapon shapes; the host uses the same
weapon view, while retaining its existing physical pickup markers. All new
visual colliders are disabled and destroyed. Wire version 3 and lobby
compatibility fingerprint 3 prevent older peers silently reading this schema.

Unity 6000.6 focused results: snapshot EditMode **14/14**
(`/private/tmp/stage10-combat-snapshot-editmode.xml`), client presentation
PlayMode **2/2** (`/private/tmp/stage10-combat-client-presentation.xml`),
wire codec PlayMode **3/3** (`/private/tmp/stage10-combat-wire.xml`), and
host-world PlayMode **9/9** (`/private/tmp/stage10-combat-repair-host.xml`).
This remains in-process evidence. Effects have no replicated hit/impact event,
online audio or polished VFX; the rough weapon shapes and pickup readability
still need visual review across split-screen/style modes. The protocol change
has not been tested over live Relay or latency, and Stage 10 is not accepted.

## Host hit events and bounded impact pulses — 2026-10-29

Host Bolt collisions now record accepted racer hits or world impacts, and Oil
records accepted hits. A sliding 16-event repair history travels with the
host snapshot; the client validates event order/owner/target/position and
renders each new event once as a short colliderless pulse. This is a minimal
visual cue, not final VFX or audio. Wire version and lobby fingerprint are now
4; version-3 peers cannot join this changed schema.

Unity 6000.6 focused evidence: snapshot contract EditMode **14/14**
(`/private/tmp/stage10-combat-event-editmode-final.xml`), client presentation
PlayMode **2/2** (`/private/tmp/stage10-combat-event-client.xml`), routing/codec
PlayMode **4/4**, including the full 16-weapon/16-event wire-budget check
(`/private/tmp/stage10-combat-event-wire-final.xml`), and host-world PlayMode
**9/9** (`/private/tmp/stage10-combat-event-host.xml`). No actual Relay peer
has received this event history yet. Impact audio, stronger VFX, network
latency, disconnect/rematch and full-stage validation remain open.

## Countdown-to-Racing protocol publication — 2026-10-29

Source review found a functional phase handoff gap: the host world advanced
its lobby authority to Racing after countdown, but the coordinator only
broadcast Results. `OnlineLocalInputSender` intentionally sends no controls
while its protocol snapshot still says Countdown, so the previous path could
leave all online racers without input. The coordinator now publishes the
host-owned Racing transition as well as Results, after the world authority's
state-change handler runs. The adjacent input-device PlayMode smoke compiled
and passed **1/1** (`/private/tmp/stage10-racing-phase-input-smoke.xml`). That
fixture does not exercise a live protocol broadcast; a two-peer Relay race
must prove this transition and the first accepted driving command end-to-end.

## In-race leave confirmation — 2026-10-29

During an active online round, B/Escape now opens a private leave-confirmation
panel; A/Enter leaves, and B/Escape resumes. While the panel is open, the
local peer sends neutral controls and clears pending Fire/Recover edges, but
does not pause the host or other peers. The existing leave path tears down
the round and transport, so a departed peer cannot keep a ghost local input
owner. Unity 6000.6 compiled the change and the adjacent input-device fixture
passed **1/1** (`/private/tmp/stage10-online-leave-input-smoke.xml`). The
prompt, neutral-frame behavior and peer disconnect have not been exercised in
a live two-peer session; this is still a required Stage 10 test.

## Local NGO host loopback evidence — 2026-10-29

A retained Unity PlayMode fixture now starts a real NGO host on local UTP,
composes the online round through `OnlineRoundCoordinator`, waits for countdown,
and proves the host protocol publishes Racing. Its paired keyboard sends an
owned input frame; held throttle reaches the authoritative car, becomes zero
while local controls are suspended, and resumes afterward. The fixture passed
**1/1** (`/private/tmp/stage10-loopback-input-neutral.xml`). It does not use
Unity Relay, create a remote client, prove join-code admission, measure
latency, or exercise two-machine disconnect/rematch. Those remain required
before Stage 10 or the integrated prototype can be accepted.

## Peer-local online audio reuse — 2026-10-29

An online round now borrows the existing `RcAudioPresentation` central 2D mix
instead of leaving offline race audio active or creating a second listener or
voice pool. Each peer hears its local human racers' snapshot-derived engine,
pickup, weapon launch, hit, recovery, countdown, go and finish cues. Accepted
combat-event history is deduplicated by event ID; remote-only shots do not
claim a local player cue. Teardown restores the offline audio subscriptions
and bounded source ownership. Audio does not write gameplay or network state.

Unity 6000.6 focused PlayMode results: online audio adapter **1/1**
(`/private/tmp/stage10-online-audio-accepted.xml`, including local-slot order, results,
and session rejection) and the existing offline audio
regression fixture **6/6**
(`/private/tmp/stage10-online-audio-offline-regression.xml`). These checks
verify source limits, cue routing and cleanup in-process, not what two friends
hear over Relay. General collision/tire audio for online clients, listening
balance across one-to-four local racers, latency, live connection, and the
Stage 10 end-stage audit remain open.

The lobby's `SimulationUnavailable` message now describes a failed host-round
composition rather than incorrectly telling players online racing is not
implemented. This is copy-only; it adds no Relay validation.

## Two-peer local transport and snapshot delivery repair — 2026-10-30

A retained two-NGO-peer PlayMode fixture exposed a real network send failure:
the first ordinary two-racer host snapshot was 1,270 bytes, exceeding NGO's
1,264-byte non-fragmented named-message limit on `UnreliableSequenced`. The
previous codec's 8 KiB upper bound did not imply that transport delivery could
carry that payload. The routing bridge now keeps small snapshots on the
unreliable sequenced path and selects `ReliableFragmentedSequenced` for bounded
snapshots above a conservative 1,000-byte payload ceiling. No wire schema,
host authority, or race rule changed. The failed baseline and first exception
are in `/private/tmp/stage10-two-peer-local-v2.xml` and `.log`.

After the correction, the **1/1** two-peer local UDP fixture passes
(`/private/tmp/stage10-two-peer-local-v3.xml`): client admission, both peers'
ready/start path, client countdown-to-Racing transition, visual-only client
round and local camera, a host-acknowledged client-owned input frame, the
client's snapshot-fed lap HUD, and host round teardown on client disconnect.
Nearby routing tests pass **4/4**
(`/private/tmp/stage10-two-peer-wire-regression.xml`), and the existing host
loopback passes **1/1** (`/private/tmp/stage10-two-peer-host-regression.xml`).
The failed run's teardown `ObjectDisposedException` did not recur when the
snapshot send no longer threw; it is not treated as an independently confirmed
transport defect.

This is meaningful two-peer evidence, but both peers were in one Unity test
process on local UDP. It does **not** prove Unity Relay admission, cross-network
play, WebGL/native interop, full four-racer load, packet-loss/latency behavior,
or player-build usability. Fragmented reliable snapshots can queue under loss;
latency profiling and a possible compact state/event transport remain Stage 10
acceptance work, not an assumed performance pass.

## Four-racer and combat local transport evidence — 2026-10-30

Two retained Unity 6000.6 PlayMode fixtures now exercise real NGO peers over
local UDP rather than only in-process routing. The expanded two-peer fixture
passes **2/2** (`/private/tmp/stage10-four-racer-v2-20261030.xml`), including
four human racers split two per peer, independent ready/input ownership and
host acknowledgments, two peer-local viewports on each machine, client HUD
snapshots, and cleanup after a peer owning two racers disconnects. The new
combat fixture passes **1/1**
(`/private/tmp/stage10-two-peer-combat-v2-20261030.xml`): a client racer
physically collects a host pickup, receives inventory/availability in its HUD
and visual view, fires a host-authorized Oil hazard, and receives the host hit
event and visual pulse. A first combat run encountered a same-frame NGO
shutdown exception in test teardown; the fixture now disconnects and waits
for host abort before teardown, matching the previously passing peer fixture.

These are local-UDP tests in one Editor process. They do **not** establish a
live Unity Relay allocation/join-code session, separate-machine or cross-
network compatibility, packet-loss behavior, four-racer performance, mixed
human/AI results/rematch, or build usability. Do not call Stage 10 or the
integrated prototype accepted until those gates are covered.

## Mixed human/AI local transport evidence — 2026-10-30

A separate two-peer local-UDP Patio fixture passes **1/1**
(`/private/tmp/stage10-mixed-ai-v2-20261030.xml`). It selects two host-owned,
driving-only bots alongside one human on each peer; confirms the four-racer
cap and locked-round roster; checks that the host alone owns AI drivers while
the client has visual-only bot proxies, no bot-local camera or input owner;
and observes both bots move or make ordered progress with snapshot-fed proxy
positions. Client disconnect aborts the host round. The first run was invalid
because the fixture provided too few distinct controllers for both human
peers; the retained test supplies separate devices and passes.

This does not prove AI race completion or results/rematch over a network,
nor mixed AI on all four tracks over Relay. The host-world composition test
already covers three host bots on each of the four tracks in-process, but
the live service, separate-machine, latency and stage-end gates remain open.

## Two-peer Results and rematch lifecycle — 2026-10-30

A retained two-peer local-UDP PlayMode fixture passes **1/1**
(`/private/tmp/stage10-rematch-20261030.xml`). It finishes both racers
through the host's ordered `RaceManager.ReportCheckpoint` authority, then
checks that the remote peer receives Results in the lobby and driving HUD.
Host Rematch returns both peers to Lobby with stable racer ownership, releases
round cameras and device pairings, and allows a new ready/start cycle. Round
two receives fresh client-owned input acknowledgment and a non-stale lap HUD;
client departure aborts it and removes the remote racer. This fixture does
not grant the client authority to set laps or results.

It remains a single-process local UDP test. A live Relay friend session,
separate-machine startup and join, network impairment, player-build UX,
online AI completion across all tracks, and the consolidated Stage 10
validation gate are still required for prototype acceptance.

## First live Relay player/Editor smoke — 2026-10-30

Unity 6000.6 produced a successful 85 MB arm64 macOS player build at
`/private/tmp/stage10-macos-20261030/ReReVoltStage10.app`; its native startup
reached `[Stage3] ready` in the player log. In a real UI session, that player
hosted a private Unity Services/Relay session and displayed a share code. A
second peer running the same project in Editor Play mode joined by that code.
Both lobbies showed the same two-racer roster and ready states. With one
keyboard-owned human on each peer, the host started a two-racer Workshop race;
the client showed its own countdown, lap/position/item HUD and chase view.
The client drove ahead, collected a Bolt, and its changed position appeared
on the host's screen. This is the first actual Relay allocation/join/race and
host-accepted remote-driving evidence, beyond local UDP fixtures.

Limits: both peers were on the *same Mac* (native player plus Editor), not two
machines or networks. Combat hits, all four tracks, mixed AI, results/rematch,
leave/disconnect, latency/loss and WebGL interop were not exercised in this
session. The lobby retained the stale line “Transport connected. Negotiating
the private lobby...” after admission; the connection-status copy is now
corrected in source to describe a connected private lobby; its focused
EditMode fixture passes **10/10** (`/private/tmp/stage10-lobby-copy-20261030.xml`).
Editor Play mode emitted
one `DontDestroyOnLoad only works for root GameObjects` warning from
GameManager on teardown; root cause is not established.

The native player rendered both cars bright magenta while the Editor rendered
their normal gray URP materials. Inspection found that code-built vehicle
primitives kept Unity's default material, unlike the authored track. A
player-safe candidate now assigns an explicitly retained opaque URP Lit
material to generated body/detail/wheel renderers. A new assertion caught an
initial Unlit shader reference (2/3 fixture), which was corrected to the URP
Lit asset GUID; the full focused vehicle-family fixture then passed **3/3**
(`/private/tmp/stage10-vehicle-material-fixture-20261030-v2.xml`). Unity 6000.6
built the corrected macOS player successfully at
`/private/tmp/stage10-vehicle-lit-20261030.app`.
**Visual resolution is not yet accepted:** the Mac locked before the corrected
player could be inspected. Resume by visually checking this *Lit* build.
The earlier Unlit test player may still be open on the locked Mac; close it
normally when access resumes. Do not count the first test invocation, which
exited zero without result XML, as a pass.

## Consolidated online PlayMode checkpoint — 2026-10-30

At commit `ada56cf`, Unity 6000.6 ran the complete
`ReReVolt.Tests.Online` PlayMode namespace once in batch mode: **24/24
passed**, 0 failed/skipped/inconclusive, 46.813 seconds
(`/private/tmp/stage10-online-consolidated-20261030.xml`). Its log contains no
`AssertionException`, `JobTempAlloc`, duplicate `AudioListener`, compiler
error, or reported `Exception:` line. This covers the retained in-process
host/client transport, four-human split viewports, combat, mixed AI, results/
rematch, local device ownership, HUD, audio and loopback fixtures. It does not
replace the live Relay/cross-machine, player-build visual, latency/loss, or
full offline-regression gates. No gameplay source changed during this pass.

## Consolidated EditMode checkpoint — 2026-10-30

Unity 6000.6 ran the complete EditMode suite on the current Stage 10 branch:
**165/165 passed**, with no failures, skips, or inconclusive cases
(`/private/tmp/stage10-editmode-20261030.xml`). Its log is
`/private/tmp/stage10-editmode-20261030.log`; it contains no
`AssertionException`, `JobTempAlloc`, native-collection leak, duplicate
`AudioListener`, C# compiler error, or reported `Exception:` line. This adds
broad static/logic regression evidence, but does not replace the remaining
player visual, separate-machine Relay, impairment, or broad PlayMode checks.

## Full non-capture PlayMode and native visual checkpoint — 2026-10-31

Unity 6000.6 ran the full PlayMode suite with only the two previously authored
screenshot methods excluded via the Test Framework's explicit exclusion
filter: **117/117 passed**, 0 failed/skipped/inconclusive, 514.777 seconds
(`/private/tmp/stage10-full-noncapture-playmode-20261030.xml`; log beside it).
The log has no `AssertionException`, `JobTempAlloc`, native-collection leak,
duplicate `AudioListener`, or C# compiler error. Its one
`InvalidOperationException` line is the intentionally expected malformed
renderer rollback case in `VisualStyleRuntimeIntegrationTests`, covered by
`LogAssert.Expect`; it is not an unexpected runtime exception. The exclusion
preserved the older screenshot artifacts instead of overwriting them.

After the Mac was unlocked, the corrected arm64 player at
`/private/tmp/stage10-vehicle-lit-20261030.app` was visually inspected in a
one-player Workshop race. The generated car body, details, and wheels rendered
with their intended opaque red/dark colors instead of the previous bright
magenta, both at the grid and after keyboard driving. This accepts the
specific player-material regression fix; it does not validate every vehicle
family/style, online peer view, or other platform. Both test-owned player
processes (the obsolete material build and corrected Lit build) were then
closed normally and confirmed absent.

## Live mixed-human/AI Relay smoke — 2026-10-31

On the same Mac, the corrected arm64 player
`/private/tmp/stage10-vehicle-lit-20261030.app` hosted a private Relay lobby;
Unity 6000.6 Editor Play mode joined by share code. The host selected one AI
opponent, producing a three-racer roster: one local human on each peer and one
host-owned AI. Changing the AI count reset both human ready flags; both peers
re-readied, then the host launched the Workshop race. Both screens entered
their own countdown and race views. The client drove forward, acquired a Bolt,
and the host view showed the remote car in a changed position while the HUDs
reported positions out of three. This extends the earlier two-human live
Relay smoke to a mixed roster and live client input; it does not prove a
complete AI race or combat hit.

The native player was built before the lobby-status copy correction above,
so it still displayed the stale “Negotiating the private lobby...” line even
after admission. That does not change the observed connection outcome.

The host used the in-race Leave Session command. The client returned to the
online menu with the explicit “Host connection lost. Host migration is
unavailable” message. During cleanup, the Editor also logged the Unity
Multiplayer Services warning
`GameObjectsNetcodeNetworkHandler.StopAsync: Failed to stop session: session was never started`.
The session had functioned, so classify this as a teardown/lifecycle warning
to investigate, not proof of a failed join. The test player closed normally,
and Editor Play mode stopped without changing the scene.

Source-level narrowing: this exact warning is emitted by Multiplayer Services
2.4.0 when its NGO network handler's current-session field is already null at
`StopAsync`. The client handles a host-disconnect terminal event by calling
`OnlineLobbySession.ConnectionLostAsync`, which in turn invokes the service
session's `LeaveAsync`. The service can also stop its network after the host
removes network metadata. A double-stop during that transition is plausible,
but the package call sequence was not instrumented, so root cause is *not*
confirmed. Do not suppress the warning or skip service leave without proving
cleanup safety first. A repeatable host-leave/client-cleanup fixture and a
package-version compatibility check are the next discriminating steps.

Additional package-source evidence after the repeat smoke: in Multiplayer
Services 2.4.0, the network module's `IModule.LeaveAsync` unconditionally calls
`ResetAsync`, while a client observing removed host network metadata can also
call `StopNetworkAsync` and thus `ResetAsync`. Each reset calls the NGO
handler's `StopAsync`; its second call logs the observed warning when the
current-session field is already null. This is a concrete duplicate-stop path,
but its exact runtime ordering still needs a focused trace. No package or
application cleanup behavior was changed on this evidence alone.

Scope limits: this was still two processes on one Mac, not two devices or
networks. Full race completion/results/rematch, actual weapon hits, all-track
AI, latency/loss, and WebGL interop remain unverified live. Do not publish the
ephemeral Relay share code in reports or commits.

## Second live Relay race and client Fire smoke — 2026-10-31

The corrected arm64 player again hosted a private Relay session on the same
Mac, with Unity 6000.6 Editor Play mode joining as the second human peer. Both
players readied and the host started a two-racer Workshop race. The Editor
client drove forward and acquired a Bolt; its HUD showed `BOLT`. Pressing the
client's keyboard Fire key (Space) changed that HUD to `NO ITEM` during the
shared race. The host screen showed the remote car moving and reported the
complementary race position. This directly exercises live client-owned pickup
and inventory consumption/Fire input over Relay, but does **not** establish a
projectile hit, damage modifier, or remote combat VFX/audio: the peers were not
in a position to observe a hit.

The host used the in-race Leave Session command. The client returned to the
online menu with the explicit host-loss message. The same Multiplayer Services
`StopAsync: Failed to stop session: session was never started` warning appeared
in the Editor on teardown, confirming the earlier lifecycle observation. The
native player quit normally and Editor Play mode was stopped. The remaining
live acceptance gaps are separate-machine/cross-network connection, full
race/results/rematch, a directly observed combat hit, mixed AI completion on
all tracks, latency/loss, and WebGL interop.

## Editor-only Relay Results/rematch smoke aid — 2026-11-09

`Tools/ReReVolt/Online Smoke/Complete Host Race` is available only while the
Editor is in Play mode and owns a Racing online host world. It reports every
registered racer's ordered checkpoints through the host `RaceManager` API, so
an actual second Relay peer can observe the host-published Results phase and
then exercise Rematch without two people manually driving six laps. This
command is excluded from player builds and does not alter runtime race rules.
It deliberately bypasses vehicle movement and physical checkpoint triggers;
those remain covered by separate gameplay fixtures. A Unity 6000.6 batch import
compiled the Editor assembly, but the Test Framework did not produce XML and
the command has **not** yet been run in a live Relay session. No Results/rematch
acceptance claim follows from this source-only aid.

## Four-track mixed-AI runtime fixture — 2026-11-09

`OnlineAllTrackAiCompletionTransportTests` adds a two-peer local-UDP boundary
for each fixed track. It requires one host-owned bot to physically finish three
ordered laps within the existing 90-second limit, while the remote client
receives the bot proxy and Results state without owning a bot controller,
Rigidbody, device, or viewport. The first complete run reached test teardown
on every track, but all four cases failed when the fixture destroyed NGO peers
before deferred transport shutdown had finished. The fixture now takes the
supported Results-to-Rematch cleanup path and awaits each network shutdown
before destroying its peer root. A focused Workshop case passed 1/1, followed
by a complete Unity 6000.6 PlayMode run passing **4/4** in 311.647 seconds:
Bridge 84.922, Market 82.396, Patio 86.050, and Workshop 58.252 seconds per
case (`/private/tmp/stage10-all-track-ai-complete.xml`; log beside it). The
final log has no `ObjectDisposedException`, duplicate disconnect warning,
`AssertionException`, `JobTempAlloc`, or C# compiler error. The tests use real
local NGO/UDP transport and physical bot checkpoint crossings, but they report
the parked humans' checkpoints through RaceManager to finish the round. This
proves neither human driving nor Unity Relay behavior on four tracks.

The [private Relay friend-test runbook](STAGE10_FRIEND_TEST_RUNBOOK.md) gives a
short manual checklist for cross-machine racing, combat, Results/rematch, and
disconnect evidence. It distinguishes observed same-Mac behavior from the
remaining unverified internet and WebGL paths.

## Live Results/rematch smoke attempt — 2026-11-10

The fresh arm64 macOS player build at
`/private/tmp/stage10-relay-20261109.app` completed successfully from the
current Stage 10 branch (`/private/tmp/stage10-relay-macos-build-20261109.log`;
Unity reported `Build Finished, Result: Success` and exited normally). The
Editor opened `SampleScene`, entered Play mode, and displayed the private
online lobby with `HOST PRIVATE SESSION` selected. The computer-use automatic
review rejected the subsequent confirm key because it could not verify that
selection and the resulting network action from its available UI state. No
Relay session was hosted, no player peer was launched, and Results/rematch were
not exercised in this attempt. Editor Play mode and the Editor were closed
normally; the app inventory showed Unity no longer running. A later test needs
a UI control surface the action review can verify, or explicit user approval
for the network action after the risk and target are presented. Do not count
this attempt as a live Relay pass.

## WebGL Relay wait compatibility — 2026-11-10

Unity Multiplayer Services 2.4.0 selects WSS for WebGL and DTLS for native
players through its default Relay protocol. The project-owned
`RelaySessionConnection.WaitForTransportAsync` still used `Task.Delay(50)`,
which Unity lists among WebGL threading limitations. It now switches to the
Unity main thread and awaits the next frame between transport checks, retaining
the existing 15-second monotonic timeout and destroyed-network failure path.
Unity 6000.6 compiled the change and focused EditMode
`RelaySessionConnectionTests` passed **1/1**
(`/private/tmp/stage10-webgl-relay-await-editmode-run.xml`; log beside it).
That test covers invalid-code state handling, not the frame-wait path; the
successful compile is the only direct validation of the new await calls.
No WebGL player build or browser-to-macOS Relay session was run for this
correction; cross-platform online play remains unverified.

## Same-Mac macOS/WebGL Relay smoke — 2026-11-10

Matching macOS and WebGL players from commit `3e7f26a` were run on the same
Mac. The macOS player hosted a private Unity Relay session; the WebGL player,
served over local HTTP in Brave, joined with the temporary share code. Both
lobbies showed two racers, both local racers were marked ready, and the host
started the RC Club Workshop race. Both players rendered the two-car grid and
their own race HUD. A brief WebGL throttle input visibly moved its local car.
The macOS host then left through the in-race Leave Session panel; the WebGL
client returned to the online menu with the expected host-loss message.

This is a live native-to-WebGL Relay join/start and graceful disconnect smoke,
not a complete online acceptance run. The brief check did not directly prove
remote movement interpolation on the host, a combat hit, Results/rematch,
other tracks, multiple local players, latency/loss, or a separate-machine and
cross-network connection. The temporary share code is intentionally omitted.
The test-owned native player, browser tab, and local HTTP server were closed
normally. No source, build, or test files changed for this smoke.
