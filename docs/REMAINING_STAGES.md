> Host-world update (2026-10-28): lobby published as draft PR #1; host-world
> source and driving snapshot contracts are added in a separate continuation.
> See [STAGE10_HOST_WORLD_IMPLEMENTATION.md](STAGE10_HOST_WORLD_IMPLEMENTATION.md).
> Standalone contract tests pass 41/41; Unity module compilation and new
> PlayMode/offline parity gates are unrun. Start is still disabled pending wire
> routing, client replicas, paired input/cameras and presentation integration.

> Stage 10 update (2026-10-24): the owner selected Unity Relay. Initial
> connection foundations are at `3cee4b0`; the subsequent authoritative lobby
> and input-validation slice is described in
> [STAGE10_AUTHORITY_LOBBY_IMPLEMENTATION.md](STAGE10_AUTHORITY_LOBBY_IMPLEMENTATION.md).
> The snapshot below is historical where it says implementation has not begun
> or approval is pending. Online racing remains incomplete; cloud setup still
> requires the owner. Standalone 29/29 is not Unity or two-peer acceptance.

# Pinned Remaining Roadmap

Status snapshot: `codex/local-multiplayer-prototype` at `b3c2719`. Stage 9 is
accepted as **Ready with limitations** for the local playable-prototype baseline.
Compilation, EditMode 119/119, non-capture PlayMode 89/89, the retained all-track
AI/recovery/combat boundary 3/3, the final 2/2 capture run and ten-state visual
matrix, and fresh macOS/WebGL build-startup evidence are green. No Stage 9
blocker remains. Stage 10 private online friend-session architecture is next;
final integrated prototype acceptance still follows Stage 10. The separate
[Stage 10 online architecture decision](STAGE10_ONLINE_ARCHITECTURE_DECISION.md)
is **Proposed — awaiting user approval**; implementation has not begun and no
package, transport, service, or authority choice is final.

## How much remains

- **One core numbered stage remains for the expanded playable prototype:**
  Stage 10 private online friend play.
- **Stage 11 remains a post-prototype visual-direction review.**
- Every bounded implementation, content, architecture, and audit deliverable
  receives a fresh agent/task and overseer reconciliation.

## Required for the expanded playable prototype

1. **Stage 9B — Pooled, surface-aware VFX** — accepted
   - Pool bounded short-lived collision, dust, skid, pickup, and combat effects.
   - Preserve player/viewport ownership, visual-style compatibility, explicit
     capacity and overflow behavior, cleanup, and Off/Reduced/Full settings.

2. **Stage 9B — Audio expansion** — accepted after independent static audit
   - Add authored cue data, bounded variation, tire/surface layers, distinct
     combat cues, club ambience, priorities, and mix ducking.
   - Keep dense four-player sound readable without changing gameplay authority.

3. **Stage 9B — Independent accessibility and performance audit**
   - Audit one- and four-player readability, response settings, effect bounds,
     pooling, allocations, cleanup, and cross-viewport isolation.
   - Reconcile every P1/P2 issue before implementation freeze.
   - Static audit found two P2s: airborne chassis offset ignored Vehicle Motion,
     and sensory settings were displayed without player interaction. Both now
     have focused fixes/test source and passed independent static re-verification.

4. **Stage 9 — Consolidated implementation-freeze acceptance — accepted,
   Ready with limitations**
   - Import and compile in Unity 6000.6.0f1.
   - Run the full EditMode and PlayMode suites, including the bounded AI race.
   - Exercise title/setup, keyboard solo play, 1–4 local players, split-screen,
     vehicles, handling models, combat, pause/recovery, results, and rematch.
   - Capture the final screenshot/readability matrix. Preserve bounded resource
     and lifecycle evidence without inventing a numerical performance gate.
   - Produce and launch the macOS test build; reassess Web feasibility.
   - Historical validation trail: import/compile passed. Full EditMode passed
     107/107 after correcting three stale vehicle-family hierarchy assertions.
     The VFX PlayMode fixture passes 6/6 after moving native MaterialPropertyBlock creation
     into `Configure`. The earlier broad target was cut off before completion by
     an undersized global budget. Subsequent bounded fixtures produced 19 passes
     and 6 failures. The three assertion-only failures are now reconciled:
     presentation passes 6/6 and AI passes 4/5. Paused settings input is now
     independently verified 8/8 through a pause-only paired-device UI path
     outside the protected `InputHandler`. The autonomous AI race then remained
     the freeze blocker after repeated recoveries. A first
     uncommitted lane-aligned turn-guidance experiment passed its EditMode fixture
     6/6 but not the authoritative PlayMode case, which remains 4/5 after a lap
     2/3 stall. Grid-side lane selection then improved progress to 22/24, and an
     earlier turn threshold kept the bot moving, but two independent PlayMode
     reruns still failed 4/5 at checkpoint 6. Instrumentation then proved every
     recovery was collision-induced: the bot learned each perpendicular turn
     only 5–6 metres before the corner while arriving at 39–45 km/h. Preparing
     one checkpoint ahead now passes policy EditMode 9/9 and the full AI fixture
     5/5; the autonomous bot completes 24/24 ordered crossings in 53.351 seconds
     within the unchanged 90-second limit. One full non-capture PlayMode run then
     executed 85 tests: 79 passed and 6 failed. AI remained green 5/5. Those
     failures were one Stage 8 combat-readability scenario, two vehicle-family
     selection scenarios, and three visual-style runtime scenarios. The run also
     exposed 117,800 duplicate-audio-listener warnings. The five
     vehicle-family/visual-style failures are now closed as stale fixture
     assumptions with production source unchanged; focused execution passes 3/3
     and 6/6. The combat scenario is also closed: a confirmed event-ordering fix
     applies the already-authoritative hit modifier before publishing `WeaponHit`,
     and independent focused execution passes 8/8 without the assertion cascade
     or JobTempAlloc diagnostics. The duplicate-listener flood is also closed:
     preserving `VehicleManager`'s discovered lobby camera prevents the main and
     first-player listeners from remaining active together. Independent focused
     execution passes 3/3 with zero duplicate-listener warnings. The one
     consolidated non-capture rerun passes 85/85 in 234.012 seconds; AI remains
     5/5 and completes three laps in 53.354 seconds, with zero listener warnings,
     JobTempAlloc diagnostics, assertion failures, or compiler/runtime errors.
     Screenshot/readability, profiling/listening, and macOS build evidence still
     remained at that checkpoint. The fresh WebGL build/startup gate is green
     after a narrowly scoped linker descriptor retained the native-created
     `SphereCollider`; focused PlayMode passed 15/15, the player registered the
     type, and one browser startup reached `[Stage3] ... ready` with no missing
     collider, null-reference, or former decal-shader exception.
   - The first seven-state screenshot audit found no P1s. A verified setup
     capture exposed clipped AI/style/control information; the bounded correction
     now passes its focused capture 1/1 and an independent visual audit closes the
     Setup P2 at 3840×2160. The four-player HUD/identity P2 is also closed with
     compact quadrant badges, persistent P-number text, and collider-disabled
     geometric roof digits; focused execution passed 17/17 and fresh Clean 3D,
     Ink Lite, and Full Ink captures are healthy. Investigation proved the prior
     Ink Lite clipping was stale Editor screenshot readback rather than a runtime
     HUD defect. Near-camera obstruction is also implemented through bounded
     per-camera render suppression with renderer restoration and unchanged
     gameplay colliders/authority. Focused combat/style, pooled lifecycle, and
     affected capture checks are green. No visual implementation P2 remained;
     boundary acceptance then waited for the consolidated Stage 9 audit after
     Stage 9C.
   - Final boundary evidence: compilation, EditMode 119/119, non-capture PlayMode
     89/89, and retained all-track AI/recovery/combat 3/3 are green. The final
     capture run passes 2/2, produces ten fresh 3840×2160 states, and has no
     remaining P1/P2 visual finding.
   - After the initial macOS player exposed only the since-fixed decal shader
     issue, focused surface-art coverage passes 6/6 and a fresh 81 MB arm64 macOS
     build succeeds.
     A 15-second player startup reaches `[Stage3] ... ready` without the former
     shader exception.
   - WebGL focused coverage passes 15/15. The fresh 13,118,467-byte build
     registers `SphereCollider`; one browser startup reaches `[Stage3] ... ready`
     with zero error-level console entries.
   - Automated audio listener/voice/routing/drop/duck/cleanup bounds are green;
     no subjective live listening session was performed. No numerical CPU, GPU,
     memory, allocation, or frame-time budget and no profiler harness were
     defined, so this acceptance makes no performance-compliance claim.
   - The arm64-only macOS artifact, deferred physical multi-controller coverage,
     and deferred Windows build/runtime coverage are explicit limitations, not
     Stage 9 blockers.
   - This is the accepted local baseline before online work. Final integrated
     acceptance still occurs after Stage 10.

5. **Stage 9C — Four-track roster and selection menu — accepted**
   - The stable selection/session/runtime contract and all four genuine fixed
     tracks are implemented; no placeholder duplicates were added.
   - Keep the existing circuit as Track 1 and author three distinct original,
     fixed, learnable tracks.
   - Add a controller/keyboard pre-race selector with preview, lap count, saved
     choice, rematch behavior, and explicit session track identity.
   - Validate every track with selectable 0–3 AI opponents, combat,
     checkpoints, recovery, split-screen, visual modes, and bounded resource
     lifecycle checks before networking consumes the contract. AI competition is
     a prototype gate, not optional test tooling.
   - The retained boundary fixture passes 3/3: Patio in 72.90 seconds,
     Bridge in 77.64 seconds, and Market in 84.23 seconds. Each proves authored
     pickup support and collection, paired human fire, deterministic recovery,
     and a bot completing three authoritative ordered laps within the unchanged
     90-second contract. The Stage 9 boundary is now accepted with the limitations
     recorded above.

6. **Stage 10 — Online multiplayer — now required for prototype acceptance**
   - The owner selected Unity Relay private sessions with a player-hosted,
     authoritative race. The implementation is in progress; see the
     [Stage 10 handover](HANDOVER_STAGE10.md). The separate architecture draft
     remains owner-edited and must not be overwritten.
   - Local NGO host loopback verifies countdown-to-Racing publication, owned
     driving input, and neutral input while the leave menu is open. Two-peer
     local-UDP fixtures now pass four-human ownership and split viewports,
     client admission/ready/start/input/snapshots, host-authoritative pickup,
     Fire and hit presentation, and disconnect cleanup. A separate Patio
     fixture passes one human per peer plus two host-owned driving AI and
     client visual-only bot snapshots. A local two-peer Results/rematch fixture
     also passes stable ownership, cleanup, and a fresh second-round input/HUD
     path. The retained four-track mixed-peer fixture passes 4/4: one host bot
     physically completes three ordered laps on every course within 90 seconds,
     while the client receives bot motion and Results without AI ownership.
     Its parked human racers are finished through the checkpoint API, so this
     remains local-UDP validation. A first same-Mac native-player/Editor smoke
     has now hosted and joined through real Unity Relay, started a two-human
     Workshop race, and
     shown a remotely driven car on the host. A later same-Mac smoke added one
     host-owned AI to the two-human roster and launched a three-racer race;
     the client drove, collected a Bolt, and host leave returned the client
     to the online menu with an explicit host-loss message. The native player
     magenta-car material defect is corrected and visually checked. A second
     live two-human Relay race showed client Fire consuming the acquired Bolt
     (`BOLT` to `NO ITEM`) and again propagated host leave. These
     checks still do not prove cross-machine or cross-network friend-session
     acceptance, complete race/results/rematch, or a live combat hit (see
     handover).
   - Implement private host/join, ready and track selection, up-to-four-racer
     race/combat synchronization, results/rematch, disconnect handling, and
     actionable errors for internet friend tests.
   - Include host-selected driving-only AI opponents on all four tracks in
     online races, sharing the four-racer limit with humans; AI weapon use is
     a later enhancement. Validate mixed human/AI results and rematches.
     A host-selected race-wide handling model is now source-wired to the
     shared lobby snapshot and each host-owned human/bot vehicle; it still
     needs owner-approved compile and two-peer runtime validation.
   - Preserve local split-screen as an independent first-class mode. Public
     matchmaking, accounts, ranked play, and persistent servers are excluded.
   - A source-only gameplay pass now adds bounded Bolt hit slowdown and hit/
     blocked-shot HUD cues, forgiving shallow static-wall glances for human
     and AI cars, and automatic per-viewport finish spectating. See the
     [Stage 10 handover](HANDOVER_STAGE10.md). Unity and live driving checks
     are still pending owner approval; AI stall reliability is not yet proven.
   - Before the online beta handoff, provide a Unity Editor workflow for one
     hand-authored track that local and Relay sessions can select. Use the same
     track identity/runtime contract for the existing four tracks, then migrate
     those code-built courses to editable scenes one at a time without changing
     their IDs or accepted race behavior. See the
     [editor-authored track scene plan](EDITOR_AUTHORED_TRACK_SCENES.md).
     The editable template and local/online selection/loading seam are now
     implemented; focused two-peer local UDP coverage passes 4/4. A finished
     hand-authored course, live Relay player-build check, separate front-end
     scene, and migration of the four generated courses remain.
   - Before acceptance, prove host and remote client over Relay (join code,
     race/combat, 0–3 host AI across four tracks, results/rematch, disconnect
     and recovery), then complete the stage-end visual/audio/performance and
     platform build gates. Keep Windows and physical-controller runtime checks
     deferred as directed by the owner.

7. **In-game block editor — prioritized before remaining online beta checks**
   - The owner chose a local in-game editor as the next feature. The agreed
     [editor design](INGAME_TRACK_EDITOR_DESIGN_DRAFT.md) uses snap-to-end road
     pieces, cardinal and 45-degree diagonal sockets, one closed loop, ground
     plus three initially exposed raised levels, ramps/bridges, simple props,
     route-validated free placement of collidable obstacles, visual-only themes,
     and explicit road surfaces for grip. Mouse and keyboard are the first
     editing controls. Existing fixed tracks and the Unity Editor scene path stay.
   - Implement the kit/compiler, workspace and local saves, props/validation/AI,
     then local Test Drive and track selection. Custom-track Relay transfer is a
     separate later deliverable. Source now includes the route kit, local draft
     persistence, an initial runtime compiler, conservative clearance and prop
     checks, and a title-accessible editing workspace. A local Test Drive
     preparation command is wired to the existing race composition, but
     a deterministic prop-aware AI guide is now source-wired to generated
     checkpoints for local and host-owned AI; group-1 Unity compilation and
     focused EditMode contracts pass. Group-2 focused validation passed saved
     draft reload, human driving, recovery, collidable prop, and ordered AI
     three-lap completion on one generated 9 m loop (2/2 PlayMode). The AI
     guide preview was corrected after the first run stalled. The successful
     AI case took 84.166 s under its unchanged 90 s deadline, so other layouts
     and the editor-button path remain unverified. Explicit road grip
     markers are now source-wired independently of visual themes. An Editor-only
     import command can bake exported JSON into a registered `.unity` scene for
     a subsequent player build. New AI guidance and individual prop revision
     have group-1 compile/EditMode evidence; the focused generated-track run
     covers one physical AI route, while broader player behavior remains pending.
     Saved draft Copy and second-click Delete are also source-wired and pending
     player validation.
     Map diagnostics now mark support conflicts, invalid props, and a fully
     blocked road piece red before Test Drive; player readability remains pending.
     The editor can now revise a placed non-start piece's grip surface without
     rebuilding the route; that specific editor interaction remains pending.
     A top-down ALL/level filter now separates stacked decks for road and prop
     targeting; ramp targeting follows sampled height. FIND RED centers the
     first invalid piece. Player readability is pending validation.
   New local drafts now offer a 9 m road width while schema-1 saved drafts
   retain their original 7 m width; the editor exposes a width toggle. This
   choice compiled, its focused route tests pass, and one saved wide-loop
   driving and AI fixture passes; representative variety remains unchecked.
   - The owner approved validation group 1 on 2026-11-16: Unity compilation and
     six focused EditMode fixtures pass 63/63. Group 2 focused saved-track
     driving/AI validation passes 2/2 PlayMode and AI policy passes 10/10
     EditMode. Ask before starting each remaining group: two-peer online
     loading, HUD/style readability, macOS/WebGL Relay builds, and the
     integrated suite. Resume the remaining
     fixed-track online beta checks after local editor implementation.

8. **Final integrated prototype acceptance**
   - Run the consolidated test/build/profile/screenshot matrix after online
     integration, covering local and internet friend sessions across all four
     tracks.
   - Physical multi-controller and Windows build/runtime checks remain deferred
     by user direction. They are not Stage 9 blockers and remain outside current
     validation coverage; do not imply them in any future release claim.

## Post-prototype numbered stage

8. **Stage 11 — Post-development visual-style review**
   - Compare the accepted comic baseline with more elastic 1990s cartoon
     directions in actual play, while keeping Clean 3D and ink modes as controls.
   - No wholesale or irreversible art migration before user approval.

## Other ideas already discussed — not counted above

- A later in-game track editor should approach Unity scene-authoring capability:
  place and revise scenery, assemble richer props, and attach a curated set of
  safe prop behaviors. This is not required for the current prototype. Until
  then, exported JSON is the editable road source and the baked Unity scene is
  the place for detailed scenery and custom prop work.
- One lore-driven modular/randomized exhibition track; fixed tracks remain the norm.
- Cosmetic car customization, club paint, and decals.
- Give the current RC car families more detailed, distinctive body models.
  Keep each silhouette readable from the chase camera.
- Investigate slow acceleration after uphill crashes. On the same ramp,
  compare restarting after a collision with restarting from a clean stop.
- More vehicle families and original special/novelty cars.
- Expanded selectable drivers and heterogeneous South American club stories.
- AI weapon use and stronger opponent personalities; basic driving competition
  is already required and implemented pending full Unity/all-track validation.
- Progression, unlocks, challenges, and best-lap records.
- Demo → Early Access → Full release packaging and later Steam-readiness work.
- Reproducible step-by-step implementation tutorial.
- Broader car, character, track, music, and club-content production.
- Race HUD flair: the speed dial is measured and the engine tachometer is a
  presentation-only virtual rev display because no gearbox is simulated.
  Both are wired for one to four split-screen views and private online play;
  Unity compilation and visual readability still need owner-approved checks.
  Keep essential lap, position, and held-item information legible. Further
  motion/audio polish remains optional.
- The local setup now selects one handling model for all humans and driving
  bots in a race. Models C and D remain candidates for high-speed/drift tuning;
  Models A and B remain available until that comparison is complete. Future
  editor routes may branch and reconnect, with manual checkpoint milestones,
  no dead ends, and baked AI racing lines for every passable branch.

## Current implementation boundary

Stage 9 is closed as **Ready with limitations** for the local prototype. No
Stage 9 blocker remains. Its limitations are arm64-only macOS coverage, no
numerical performance budget or profiler-harness compliance result, no
subjective live listening session, and deferred physical multi-controller and
Windows runtime coverage. Stage 10 now begins with a separate architecture
decision for private online friend sessions. Final integrated prototype
acceptance remains after Stage 10 and must cover the combined local/online flow;
the Stage 9 closeout does not pre-accept that work.
