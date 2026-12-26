# ReReVolt script index

Start with the table when you know what you want to change. The file-by-file index below also covers editor commands, art utilities, shaders, and test fixtures. File links open the source in the repository.

## Where to make a change

| I want to change… | Start here |
| --- | --- |
| Main menu, local lobby, track or car picker, options, or rematch | [ClubMenuPresentation.cs](../Assets/Scripts/Presentation/ClubMenuPresentation.cs) routes the front-end screens. [ClubMenuView.cs](../Assets/Scripts/Presentation/ClubMenuView.cs) draws the shared pickers and owns focus. [GameBootstrap.cs](../Assets/Scripts/Presentation/GameBootstrap.cs) composes the local session and activates tracks. |
| Online menus, join codes, or lobby settings | [OnlineLobbyEntry.ClubMenu.cs](../Assets/Scripts/Online/Unity/OnlineLobbyEntry.ClubMenu.cs) draws the private lobby and calls the shared pickers. [OnlineLobbyEntry.cs](../Assets/Scripts/Online/Unity/OnlineLobbyEntry.cs) manages the online entry lifecycle. [OnlineLobbyAuthority.cs](../Assets/Scripts/Online/Contracts/OnlineLobbyAuthority.cs) owns the host's rules. [RelaySessionConnection.cs](../Assets/Scripts/Online/Unity/RelaySessionConnection.cs) handles the service connection. |
| Lap order, progress, finish, or race time | [RaceSession.cs](../Assets/Scripts/RaceRules/RaceSession.cs) owns the rules and clocks. [RaceManager.cs](../Assets/Scripts/Core/RaceManager.cs) drives them in Unity. [RaceCheckpoint.cs](../Assets/Scripts/Core/RaceCheckpoint.cs) reports crossings. |
| HUD, lap counter, speedometer, or tachometer | [LocalRacePresentation.cs](../Assets/Scripts/Presentation/LocalRacePresentation.cs) and [OnlineRaceHud.cs](../Assets/Scripts/Online/Unity/OnlineRaceHud.cs) supply data to [RaceHudView.cs](../Assets/Scripts/Presentation/RaceHudView.cs). Display RPM comes from [ArcadeEngineTachometer.cs](../Assets/Scripts/Vehicle/ArcadeEngineTachometer.cs). |
| Acceleration, steering, drifting, air control, wall scrapes, or traction | [VehicleController.cs](../Assets/Scripts/Vehicle/VehicleController.cs) applies physics, [HandlingModel.cs](../Assets/Scripts/Vehicle/HandlingModel.cs) defines Models C and D, [ArcadeGlancingCollision.cs](../Assets/Scripts/Vehicle/ArcadeGlancingCollision.cs) handles wall contact, and [RoadGripSurface.cs](../Assets/Scripts/Vehicle/RoadGripSurface.cs) controls surface grip. |
| Car size, hitboxes, or visual models | [PrototypeVehicleFactory.cs](../Assets/Scripts/Vehicle/PrototypeVehicleFactory.cs) owns the shared chassis and wheels. [VehicleFamilyVisual.cs](../Assets/Scripts/Vehicle/VehicleFamilyVisual.cs), [VehicleArtDefinition.cs](../Assets/Scripts/Vehicle/VehicleArtDefinition.cs), and [the art tools](#art-tools-and-shaders) handle the body models. |
| AI speed or an AI line through a particular corner | [AIDriverController.cs](../Assets/Scripts/AI/AIDriverController.cs) owns the driving policy. [AIBakedRacingLine.cs](../Assets/Scripts/AI/AIBakedRacingLine.cs) stores track-specific guidance. [TrackRaceAuthoring.cs](../Assets/Editor/TrackRaceAuthoring.cs) writes that guidance during a venue bake. |
| Camera placement, disappearing props, or post-finish spectating | [ChaseCamera.cs](../Assets/Scripts/Vehicle/ChaseCamera.cs) follows the car, [NearCameraPresentationOcclusion.cs](../Assets/Scripts/Presentation/NearCameraPresentationOcclusion.cs) handles blocking scenery, and [LocalRaceSpectator.cs](../Assets/Scripts/Presentation/LocalRaceSpectator.cs) selects local spectator targets. Online targets are managed by [OnlineHostLocalPresentation.cs](../Assets/Scripts/Online/Unity/OnlineHostLocalPresentation.cs) and [OnlineRaceClientPresentation.cs](../Assets/Scripts/Online/Unity/OnlineRaceClientPresentation.cs). |
| A beta track's layout, lane width, scenery, checkpoints, or recovery anchors | Edit the [packaged track scene](#packaged-tracks) and its authored components. For changes to the source recipe used for a fresh bake, use the corresponding script in [Unity Editor tools](#unity-editor-tools). [TrackAuthoringRoot.cs](../Assets/Scripts/Presentation/TrackAuthoringRoot.cs) gathers scene data, and [VehicleRecovery.cs](../Assets/Scripts/Vehicle/VehicleRecovery.cs) owns recovery behavior. |
| The in-game track editor or export | [InGameTrackEditorController.cs](../Assets/Scripts/Presentation/InGameTrackEditorController.cs) owns the interface, [InGameTrackLayout.cs](../Assets/Scripts/Presentation/InGameTrackLayout.cs) owns pieces and snapping, [InGameTrackRouteValidator.cs](../Assets/Scripts/Presentation/InGameTrackRouteValidator.cs) checks routes, and [InGameTrackSceneBakeCommand.cs](../Assets/Editor/InGameTrackSceneBakeCommand.cs) imports exports into Unity scenes. |
| Bolt, oil, pickups, or inventory | [WeaponManager.cs](../Assets/Scripts/Weapons/WeaponManager.cs) and [PickupSpawner.cs](../Assets/Scripts/Core/PickupSpawner.cs) own the local flow. [OnlineHostCombat.cs](../Assets/Scripts/Online/Unity/OnlineHostCombat.cs) and [OnlineHostPickup.cs](../Assets/Scripts/Online/Unity/OnlineHostPickup.cs) own their online counterparts. [CombatWeaponPlacement.cs](../Assets/Scripts/Weapons/CombatWeaponPlacement.cs) and [BoltImpactResponse.cs](../Assets/Scripts/Weapons/BoltImpactResponse.cs) contain shared behavior. |
| Drift smoke, sparks, hit feedback, or player audio | [LocalRaceVfxPresentation.cs](../Assets/Scripts/Presentation/LocalRaceVfxPresentation.cs) and [OnlineCombatPresentation.cs](../Assets/Scripts/Online/Unity/OnlineCombatPresentation.cs) turn gameplay events into effects. [RcAudioPresentation.cs](../Assets/Scripts/Audio/RcAudioPresentation.cs) owns the mix, and [OnlineAudioPresentation.cs](../Assets/Scripts/Online/Unity/OnlineAudioPresentation.cs) supplies online events. |
| Full Ink, textures, outlines, or FPS and debug overlays | [VisualStyleController.cs](../Assets/Scripts/Presentation/VisualStyleController.cs) owns renderer registration and material conversion. [ReReVoltInkLit.shader](../Assets/Shaders/ReReVoltInkLit.shader) and [ReReVoltInkOutline.shader](../Assets/Shaders/ReReVoltInkOutline.shader) render Full Ink. [PlaytestDiagnostics.cs](../Assets/Scripts/Presentation/PlaytestDiagnostics.cs) shows frame timing and owned driving input. [RaceDebugGeometry.cs](../Assets/Scripts/Presentation/RaceDebugGeometry.cs) draws debug geometry. |
| Online loading, snapshots, or synchronization | [OnlineRoundCoordinator.cs](../Assets/Scripts/Online/Unity/OnlineRoundCoordinator.cs) coordinates loading and rematch. [OnlineRaceHostWorld.cs](../Assets/Scripts/Online/Unity/OnlineRaceHostWorld.cs) simulates the race. [OnlineDrivingSnapshot.cs](../Assets/Scripts/Online/Contracts/OnlineDrivingSnapshot.cs) defines replicated state and validation. [OnlineRaceMessageRouting.cs](../Assets/Scripts/Online/Unity/OnlineRaceMessageRouting.cs) defines the wire format. |
| macOS or WebGL build options | [PrototypeBuildCli.cs](../Assets/Editor/PrototypeBuildCli.cs) controls scripted player builds. [Editor build settings](../ProjectSettings/EditorBuildSettings.asset) list the bundled scenes. |

## How the game is wired

- [FrontEnd.unity](../Assets/Scenes/FrontEnd.unity) is the startup scene. `GameBootstrap` composes the local game from code, and `OnlineLobbyEntry` initializes the online entry point. Playable track scenes load additively through `SceneAuthoredTrackRuntime`.
- `RaceSession` owns race progress for local and hosted races. `RaceManager` hands it time and checkpoint reports. The online host runs vehicle physics, AI, combat, and race rules. Remote clients send input and render accepted snapshots.
- [ReReVolt.RaceRules](../Assets/Scripts/RaceRules/ReReVolt.RaceRules.asmdef) and [ReReVolt.Online.Contracts](../Assets/Scripts/Online/Contracts/ReReVolt.Online.Contracts.asmdef) contain engine-independent rules and contracts. [ReReVolt.Runtime](../Assets/Scripts/ReReVolt.Runtime.asmdef) adapts gameplay to Unity. [ReReVolt.Online.Unity](../Assets/Scripts/Online/Unity/ReReVolt.Online.Unity.asmdef) connects those layers to Netcode, Relay, and online presentation.
- The project uses [Unity 6000.6.0f1](../ProjectSettings/ProjectVersion.txt), Universal Render Pipeline, Input System, Netcode for GameObjects, Unity Multiplayer Services, and Unity Test Framework. [Package manifest](../Packages/manifest.json)

Older notes may use `Stage3Bootstrap`, `Stage3RacePresentation`, and `Stage9BVfxPresentation` for today's `GameBootstrap`, `LocalRacePresentation`, and `LocalRaceVfxPresentation`.

### Packaged tracks

| Track | Playable scene | Editor source used to generate the scene |
| --- | --- | --- |
| Glasshouse Rooftop | [Scene](../Assets/Scenes/CustomTracks/glasshouse-rooftop/Track_glasshouse-rooftop.unity) | [Route and scenery](../Assets/Editor/GlasshouseRooftopAuthoring.cs), [detail props](../Assets/Editor/GlasshouseSceneryDetails.cs) |
| Market Aisle Dash | [Scene](../Assets/Scenes/CustomTracks/market-aisle-dash/Track_market-aisle-dash.unity) | [Route and scenery](../Assets/Editor/MarketAisleDashAuthoring.cs) |
| Sunset Patio Sweep | [Scene](../Assets/Scenes/CustomTracks/sunset-patio-sweep/Track_sunset-patio-sweep.unity) | [Route and scenery](../Assets/Editor/SunsetPatioSweepAuthoring.cs) |
| Río Claro Descent | [Scene](../Assets/Scenes/CustomTracks/rio-claro-descent/Track_rio-claro-descent.unity) | [Route notes](art/rio-claro-descent/route.md) |

The game reads the saved scene for these tracks. Changing a bake script affects a subsequent bake. After editing a scene's race rules or registration, follow the sync workflow so the scene, manifest, and online content revision agree. [Scene track manifest](../Assets/Resources/SceneTrackManifest.json) · [Track authoring quickstart](TRACK_AUTHORING_QUICKSTART.md) · [In-game track export workflow](INGAME_TRACK_EXPORT_AND_BAKE.md)

## File-by-file index

The index covers first-party Unity runtime and editor C#, EditMode and PlayMode fixtures, custom shaders, and Blender scripts in `Art/Tooling`.

- **Gameplay** · [Game flow and race rules](#game-flow-and-race-rules) · [Local input, vehicle physics, and AI](#local-input-vehicle-physics-and-ai) · [Combat, effects, and audio](#combat-effects-and-audio)
- **Presentation and content** · [HUD, cameras, style, and diagnostics](#hud-cameras-style-and-diagnostics) · [Track runtimes and in-game editor](#track-runtimes-and-in-game-editor) · [Unity Editor tools](#unity-editor-tools) · [Art tools and shaders](#art-tools-and-shaders)
- **Multiplayer** · [Online rules and network state](#online-rules-and-network-state) · [Online Unity and Relay](#online-unity-and-relay)
- **Tests** · [EditMode](#editmode-tests) · [Local PlayMode](#local-playmode-tests) · [Online PlayMode](#online-playmode-tests)

### Game flow and race rules

- [GameBootstrap.cs](../Assets/Scripts/Presentation/GameBootstrap.cs) — Creates local managers and presentation at startup, then coordinates track selection, additive loading, rebinding, and teardown.
- [GameManager.cs](../Assets/Scripts/Core/GameManager.cs) — Publishes the global game state used by the local menu, loading, race, pause, and results flows.
- [RaceManager.cs](../Assets/Scripts/Core/RaceManager.cs) — Registers Unity racers, runs countdown and the race clock, submits progress to RaceSession, and publishes race events.
- [RaceCheckpoint.cs](../Assets/Scripts/Core/RaceCheckpoint.cs) — Maps trigger entries to racer IDs and ordered checkpoint reports.
- [RaceSession.cs](../Assets/Scripts/RaceRules/RaceSession.cs) — Updates ordered crossing and lap state, race and lap clocks, standings, finish times, and race reset.
- [SaveManager.cs](../Assets/Scripts/Core/SaveManager.cs) — Loads and writes versioned save data with best lap times keyed by track ID.
- [DemoFlowPreferences.cs](../Assets/Scripts/Presentation/DemoFlowPreferences.cs) — Persists and migrates local choices such as track, slot presentation, handling, and motion preferences.
- [RaceTester.cs](../Assets/Scripts/Utils/RaceTester.cs) — Retains a serialized marker used by legacy scene content. The component has no runtime logic.

### Local input, vehicle physics, and AI

- [InputHandler.cs](../Assets/Scripts/Core/InputHandler.cs) — Connects paired-device commands to vehicle controls and player actions such as firing, recovery, and pause.
- [LocalPlayerRules.cs](../Assets/Scripts/RaceRules/LocalPlayerRules.cs) — Defines seat limits and viewport geometry for one to four local players.
- [LocalPlayer.cs](../Assets/Scripts/Vehicle/LocalPlayer.cs) — Holds the owned seat's device, vehicle, camera, input, and presentation references.
- [VehicleManager.cs](../Assets/Scripts/Vehicle/VehicleManager.cs) — Manages local seat pairing, vehicle spawning, split-screen layouts, race resets, and shared handling selection.
- [PrototypeVehicleFactory.cs](../Assets/Scripts/Vehicle/PrototypeVehicleFactory.cs) — Builds the shared physics rig, wheel colliders, and visual pivots, and stages car family visual replacements.
- [VehicleController.cs](../Assets/Scripts/Vehicle/VehicleController.cs) — Applies wheel torque, braking, steering, grip, air control, drift assistance, and collision and combat responses.
- [HandlingModel.cs](../Assets/Scripts/Vehicle/HandlingModel.cs) — Defines the Model C balanced yaw and Model D deliberate drift policies and the shared direction-aware drive decision.
- [ArcadeGlancingCollision.cs](../Assets/Scripts/Vehicle/ArcadeGlancingCollision.cs) — Classifies wall contacts as grind, pivot, or stop and computes the corresponding velocity and yaw response.
- [RoadGripSurface.cs](../Assets/Scripts/Vehicle/RoadGripSurface.cs) — Carries the authored grip multiplier used where wheels contact a road surface.
- [VehicleRecovery.cs](../Assets/Scripts/Vehicle/VehicleRecovery.cs) — Detects recovery conditions and searches track anchors for supported, clear placement without advancing race progress.
- [VehicleFamily.cs](../Assets/Scripts/Vehicle/VehicleFamily.cs) — Defines the four selectable visual families, their stable identifiers, and catalog order.
- [VehicleFamilyVisual.cs](../Assets/Scripts/Vehicle/VehicleFamilyVisual.cs) — Owns family liveries, brake lights, wear, chassis motion for bots and proxies, and proxy wheel animation.
- [VehicleMechanicalDetails.cs](../Assets/Scripts/Vehicle/VehicleMechanicalDetails.cs) — Animates the Buggy's receiver whip and spring coils and the RC Truck's fan rotor.
- [VehicleContactShadow.cs](../Assets/Scripts/Vehicle/VehicleContactShadow.cs) — Draws a soft patch on the support plane under each car.
- [VehicleArtDefinition.cs](../Assets/Scripts/Vehicle/VehicleArtDefinition.cs) — Stores imported family mesh parts, material assignments, and their local transforms.
- [ArcadeEngineTachometer.cs](../Assets/Scripts/Vehicle/ArcadeEngineTachometer.cs) — Derives display RPM from driving telemetry with virtual rev bands and bounded throttle and drift response.
- [AIDriverController.cs](../Assets/Scripts/AI/AIDriverController.cs) — Turns checkpoint and racing-line guidance into steering, throttle, braking, and recovery requests.
- [AIBakedRacingLine.cs](../Assets/Scripts/AI/AIBakedRacingLine.cs) — Stores the path samples for a checkpoint segment and derives look-ahead and corner speed guidance.
- [AIManager.cs](../Assets/Scripts/AI/AIManager.cs) — Manages bot selection, grid occupancy, spawning, race registration, and track rebinding.
- [HandlingBakeOffCoordinator.cs](../Assets/Scripts/Vehicle/HandlingBakeOffCoordinator.cs) — Captures per-run handling telemetry and writes a report at race completion.
- [HandlingMetrics.cs](../Assets/Scripts/RaceRules/HandlingMetrics.cs) — Defines motion samples and calculations for slip, yaw, turns, and direction changes.
- [HandlingBakeOffReport.cs](../Assets/Scripts/RaceRules/HandlingBakeOffReport.cs) — Aggregates handling metrics by speed band and exports report rows in a stable CSV format.

### HUD, cameras, style, and diagnostics

- [ClubMenuPresentation.cs](../Assets/Scripts/Presentation/ClubMenuPresentation.cs) and [ClubMenuView.cs](../Assets/Scripts/Presentation/ClubMenuView.cs) — Route the front end, draw the workshop menus, and handle shared navigation and previews.
- [ClubMenuPreview.cs](../Assets/Scripts/Presentation/ClubMenuPreview.cs) — Renders the menu’s authored cars and rotating racing lines on a shared offscreen stage.
- [LocalRacePresentation.cs](../Assets/Scripts/Presentation/LocalRacePresentation.cs) — Owns the local race HUD, pause, reconnect and results state, and hands race startup and rematch to the existing race manager.
- [RaceHudView.cs](../Assets/Scripts/Presentation/RaceHudView.cs) — Composes the shared viewport instruments, timing, start lamps, inventory, and spectator state.
- [RaceHudMapGraphic.cs](../Assets/Scripts/Presentation/RaceHudMapGraphic.cs) — Draws the route and racer markers and presents wrong-way warnings.
- [UIManager.cs](../Assets/Scripts/UI/UIManager.cs) — Binds a scene-assigned HUD and panels to position, lap, time, weapon, countdown, pause, and results updates.
- [DriverPersona.cs](../Assets/Scripts/Presentation/DriverPersona.cs) — Defines driver identities, slot assignment, and portrait atlas loading.
- [RaceHudView.cs](../Assets/Scripts/Presentation/RaceHudView.cs) — Lays out grid, sector and position cues, race announcements, combat feedback, and instruments for one driver's viewport.
- [RaceTimingDisplay.cs](../Assets/Scripts/Presentation/RaceTimingDisplay.cs) — Formats elapsed, lap, and finish times, and derives the race-best lap for each owned timing card.
- [RaceTelemetryDisplay.cs](../Assets/Scripts/Presentation/RaceTelemetryDisplay.cs) — Renders digital speed and the segmented RPM strip.
- [LocalRaceSpectator.cs](../Assets/Scripts/Presentation/LocalRaceSpectator.cs) — Selects unfinished racers for a finished local player's viewport and handles target cycling.
- [RaceFinishCamera.cs](../Assets/Scripts/Presentation/RaceFinishCamera.cs) — Plays the winner's last poses as a single-player finish highlight and frames the finish pose for Photo Mode.
- [ChaseCamera.cs](../Assets/Scripts/Vehicle/ChaseCamera.cs) — Owns speed framing, look-back, a constrained chase boom, recovery framing, and directional impulses for local and online cameras.
- [CameraFeedbackTuning.cs](../Assets/Scripts/Vehicle/CameraFeedbackTuning.cs) — Loads the [shared camera tuning asset](../Assets/Resources/CameraFeedbackTuning.asset) for chase, motion, impacts, occlusion, and finish shots.
- [CameraCourseGuide.cs](../Assets/Scripts/Vehicle/CameraCourseGuide.cs) — Samples authored racing lines or ordered gates ahead of the current checkpoint for camera framing.
- [CameraObstacleMap.cs](../Assets/Scripts/Vehicle/CameraObstacleMap.cs) — Queries static track boxes and an isolated mesh physics scene for remote camera clearance and road support.
- [VehiclePresentationResponseOwner.cs](../Assets/Scripts/Vehicle/VehiclePresentationResponseOwner.cs) — Turns motion, impact, and landing signals into per-player camera and body-pivot responses.
- [RacerRumble.cs](../Assets/Scripts/Vehicle/RacerRumble.cs) — Delivers bounded pulses to an owned player’s paired gamepad.
- [PresentationResponseLevel.cs](../Assets/Scripts/Vehicle/PresentationResponseLevel.cs) — Defines the available intensity levels for motion and impact presentation.
- [NearCameraPresentationOcclusion.cs](../Assets/Scripts/Presentation/NearCameraPresentationOcclusion.cs) — Evaluates track scenery against the owning camera's line of sight and handles temporary renderer suppression.
- [NearCameraPresentationOccludable.cs](../Assets/Scripts/Presentation/NearCameraPresentationOccludable.cs) — Tags scenery renderers that qualify for camera occlusion handling.
- [VisualStyleController.cs](../Assets/Scripts/Presentation/VisualStyleController.cs) — Registers renderers, preserves alpha masks during Ink conversion, manages outlines, and restores source materials on cleanup.
- [VisualStyleMode.cs](../Assets/Scripts/Presentation/VisualStyleMode.cs) — Defines the style modes retained by the rendering and comparison code.
- [TrackAuthoringVisual.cs](../Assets/Scripts/Presentation/TrackAuthoringVisual.cs) — Supplies authored-scene renderer options for style registration and outline treatment.
- [TrackAtmosphere.cs](../Assets/Scripts/Presentation/TrackAtmosphere.cs) — Stores venue lighting, haze, Ink fixture and shadow color, smooth-surface sheen, and ambience selection. [Tuning and playtest notes](AFTER_HOURS_PRESENTATION.md)
- [TracksideClubDetails.cs](../Assets/Scripts/Presentation/TracksideClubDetails.cs) — Places venue notices and animates select decorative renderers in response to nearby cars.
- [VenuePlacardArt.cs](../Assets/Scripts/Presentation/VenuePlacardArt.cs) — Builds original Ink-lit notices and decorative details from each venue's palette and everyday equipment.
- [TrackSurfaceMarker.cs](../Assets/Scripts/Presentation/TrackSurfaceMarker.cs) — Labels track surfaces for presentation consumers such as audio and effects.
- [Stage8SurfaceArtBuilder.cs](../Assets/Scripts/Presentation/Stage8SurfaceArtBuilder.cs) — Adds generated-circuit surface textures and decals and manages their runtime materials.
- [PlaytestDiagnostics.cs](../Assets/Scripts/Presentation/PlaytestDiagnostics.cs) — Controls frame timing (`P` or `F10`) and the race geometry and local driving input overlays (`H` or backtick).
- [RaceDebugGeometry.cs](../Assets/Scripts/Presentation/RaceDebugGeometry.cs) — Draws diagnostic lines for vehicle and track geometry, checkpoints, and AI guidance.

### Combat, effects, and audio

- [CombatRules.cs](../Assets/Scripts/RaceRules/CombatRules.cs) — Defines weapon kinds, the one-slot inventory, and the pickup offer and respawn cycle.
- [PickupSpawner.cs](../Assets/Scripts/Core/PickupSpawner.cs) — Handles local pickup placement, collection, respawn, and visible weapon offers.
- [WeaponManager.cs](../Assets/Scripts/Weapons/WeaponManager.cs) — Owns local inventories, weapon firing, Bolt and Oil lifecycles, hit resolution, and combat cleanup.
- [LiveCombatWeapon.cs](../Assets/Scripts/Weapons/LiveCombatWeapon.cs) — Stores the spawned local weapon's shooter, kind, direction, and arming age.
- [CombatWeaponPlacement.cs](../Assets/Scripts/Weapons/CombatWeaponPlacement.cs) — Computes Bolt muzzle clearance and probes for supported Oil placement behind the car.
- [BoltImpactResponse.cs](../Assets/Scripts/Weapons/BoltImpactResponse.cs) — Defines bounded speed loss and motor disruption when a Bolt hits another vehicle.
- [CombatPresentationPayloads.cs](../Assets/Scripts/Weapons/CombatPresentationPayloads.cs) — Describes weapon spawn, resolution, and pickup events for audio and visual consumers.
- [CombatPickupVisual.cs](../Assets/Scripts/Weapons/CombatPickupVisual.cs) — Animates the shared pickup crate when offline or accepted online state makes it available again.
- [LocalRaceVfxPresentation.cs](../Assets/Scripts/Presentation/LocalRaceVfxPresentation.cs) — Presents pooled drift smoke, landing dust, impact and grind effects, combat feedback, pickups, and recovery effects.
- [VfxDensityLevel.cs](../Assets/Scripts/Presentation/VfxDensityLevel.cs) — Defines effect-density settings used to scale presentation.
- [RcAudioCueData.cs](../Assets/Scripts/Audio/RcAudioCueData.cs) — Defines cue recipes, variants, priority, volume, and split-screen mix policy.
- [RaceSfxTuning.cs](../Assets/Scripts/Audio/RaceSfxTuning.cs) — Provides editable gain for each cue through [RaceSfxTuning](../Assets/Resources/RaceSfxTuning.asset).
- [ProceduralAudioBank.cs](../Assets/Scripts/Audio/ProceduralAudioBank.cs) — Synthesizes the four family motor loops, driving and race cues, and deterministic alternate samples.
- [ClubMusicScore.cs](../Assets/Scripts/Audio/ClubMusicScore.cs) — Synthesizes the original Workbench Break loop for the single music voice.
- [RcAudioPresentation.cs](../Assets/Scripts/Audio/RcAudioPresentation.cs) — Routes motor telemetry, venue ambience, and race, surface, impact, recovery, and combat cues through a bounded voice mix.
- [VehicleImpactAudioEmitter.cs](../Assets/Scripts/Audio/VehicleImpactAudioEmitter.cs) — Turns vehicle contacts into directional impact events with collider and surface context.

### Track runtimes and in-game editor

- [TrackCatalog.cs](../Assets/Scripts/Presentation/TrackCatalog.cs) — Defines ITrackRuntime, available track metadata and builders, and TrackSession's selected-track state.
- [SceneTrackManifest.cs](../Assets/Scripts/Presentation/SceneTrackManifest.cs) — Parses and validates packaged track IDs, scene paths, content revisions, lap counts, and checkpoint counts.
- [SceneAuthoredTrackRuntime.cs](../Assets/Scripts/Presentation/SceneAuthoredTrackRuntime.cs) — Preloads, binds, and unloads additive scenes for local or host authority and visual-only online clients.
- [TrackAuthoringRoot.cs](../Assets/Scripts/Presentation/TrackAuthoringRoot.cs) — Collects track scene identity, ordered checkpoints, grid and recovery anchors, pickup poses, and drivable layers.
- [TrackAuthoringAnchor.cs](../Assets/Scripts/Presentation/TrackAuthoringAnchor.cs) — Marks the kind and ordered slot of a scene-authored grid, recovery, or pickup pose.
- [PrototypeCircuitBuilder.cs](../Assets/Scripts/Presentation/PrototypeCircuitBuilder.cs) — Generates the RC Club Workshop circuit with surfaces, checkpoints, grid, recovery anchors, and combat pickup positions.
- [RcClubVenueBuilder.cs](../Assets/Scripts/Presentation/RcClubVenueBuilder.cs) — Dresses the generated workshop course with toy-scale scenery and shared materials.
- [Stage9CAuthoredTrackBuilder.cs](../Assets/Scripts/Presentation/Stage9CAuthoredTrackBuilder.cs) — Builds generated Patio, Market, and Bridge layouts retained for fixtures and editable-scene baking.
- [InGameTrackEditorController.cs](../Assets/Scripts/Presentation/InGameTrackEditorController.cs) — Runs the in-game editor UI, map and placement previews, draft actions, export, and local test drive setup.
- [InGameTrackLayout.cs](../Assets/Scripts/Presentation/InGameTrackLayout.cs) — Defines the road piece kit, sockets, headings, levels, surface choices, and snapped layout geometry.
- [InGameTrackProps.cs](../Assets/Scripts/Presentation/InGameTrackProps.cs) — Defines the selectable prop kit and per-draft placement data.
- [InGameTrackRouteValidator.cs](../Assets/Scripts/Presentation/InGameTrackRouteValidator.cs) — Checks closure, piece overlap, height clearance, supports, and prop conflicts and reports invalid pieces.
- [InGameTrackDraftStore.cs](../Assets/Scripts/Presentation/InGameTrackDraftStore.cs) — Reads, writes, and exports versioned drafts with layout, props, and settings.
- [InGameTrackRuntimeBuilder.cs](../Assets/Scripts/Presentation/InGameTrackRuntimeBuilder.cs) — Turns a draft into driveable geometry, race anchors, pickups, props, style registrations, and AI guidance.

### Online rules and network state

- [OnlineRacerRoster.cs](../Assets/Scripts/RaceRules/OnlineRacerRoster.cs) — Assigns stable racer identities to peer-owned seats and host-owned bots and locks the combined grid for a round.
- [OnlineLobbyAuthority.cs](../Assets/Scripts/Online/Contracts/OnlineLobbyAuthority.cs) — Validates host and peer lobby actions, readiness, track and handling choices, bot count, and phase changes.
- [OnlineInputAuthority.cs](../Assets/Scripts/Online/Contracts/OnlineInputAuthority.cs) — Accepts sequential, rate-limited commands for the sender's owned racers in the current round.
- [OnlineCombatInventoryAuthority.cs](../Assets/Scripts/Online/Contracts/OnlineCombatInventoryAuthority.cs) — Validates authoritative pickup, inventory, cooldown, and fire state for an online round.
- [OnlineDrivingSnapshot.cs](../Assets/Scripts/Online/Contracts/OnlineDrivingSnapshot.cs) — Defines the replicated race, racer, and combat data and validates accepted snapshots against round identity and ordering.

### Online Unity and Relay

- [OnlineLobbyEntry.cs](../Assets/Scripts/Online/Unity/OnlineLobbyEntry.cs) — Builds the private lobby UI, connects local setup to host or join, and hands control to online round composition.
- [OnlineLobbySession.cs](../Assets/Scripts/Online/Unity/OnlineLobbySession.cs) — Tracks the asynchronous host, join, cancel, leave, and connection-loss lifecycle for the lobby.
- [RelayLobbyConnection.cs](../Assets/Scripts/Online/Unity/RelayLobbyConnection.cs) — Adapts the Unity Relay connection to the lobby session interface.
- [RelaySessionConnection.cs](../Assets/Scripts/Online/Unity/RelaySessionConnection.cs) — Initializes Unity services and anonymous authentication and establishes or tears down the Relay-backed Netcode session.
- [OnlineLobbyProtocol.cs](../Assets/Scripts/Online/Unity/OnlineLobbyProtocol.cs) — Checks build and protocol compatibility, exchanges lobby messages, and handles peer track-load reports.
- [OnlineRoundCoordinator.cs](../Assets/Scripts/Online/Unity/OnlineRoundCoordinator.cs) — Coordinates both peers' track preparation, round startup, countdown, return to lobby, rematch, and cleanup.
- [OnlineRaceHostWorld.cs](../Assets/Scripts/Online/Unity/OnlineRaceHostWorld.cs) — Creates the host physics world, binds authoritative racers and bots to the selected track, and captures snapshots.
- [OnlineLocalInputSender.cs](../Assets/Scripts/Online/Unity/OnlineLocalInputSender.cs) — Pairs local devices and packages owned racer commands for the host.
- [OnlineRaceMessageRouting.cs](../Assets/Scripts/Online/Unity/OnlineRaceMessageRouting.cs) — Routes input and snapshot messages and encodes their versioned binary formats.
- [OnlineHostCombat.cs](../Assets/Scripts/Online/Unity/OnlineHostCombat.cs) — Simulates Bolt and Oil on the host and publishes weapon and impact state for replication.
- [OnlineHostPickup.cs](../Assets/Scripts/Online/Unity/OnlineHostPickup.cs) — Forwards host pickup volume contacts into online combat authority.
- [OnlineHostLocalPresentation.cs](../Assets/Scripts/Online/Unity/OnlineHostLocalPresentation.cs) — Creates host-local split-screen cameras, motion responses, and spectator views for simulated racers.
- [OnlineRaceClientPresentation.cs](../Assets/Scripts/Online/Unity/OnlineRaceClientPresentation.cs) — Creates remote racer visual proxies and local follow views from accepted snapshots.
- [OnlineRaceHud.cs](../Assets/Scripts/Online/Unity/OnlineRaceHud.cs) — Presents owned online racers' standings, timing, telemetry, inventory, and results.
- [OnlineCombatPresentation.cs](../Assets/Scripts/Online/Unity/OnlineCombatPresentation.cs) — Repairs and presents the online pickup, weapon, and impact visuals from host snapshots.
- [OnlineAudioPresentation.cs](../Assets/Scripts/Online/Unity/OnlineAudioPresentation.cs) — Feeds accepted online movement, race, and combat state into the per-peer audio presentation.

### Unity Editor tools

- [SceneTrackCreationWindow.cs](../Assets/Editor/SceneTrackCreationWindow.cs) — Creates and registers a new playable track scene from the track template.
- [TrackAuthoringEditorTools.cs](../Assets/Editor/TrackAuthoringEditorTools.cs) — Builds the editable scene template and runs authored-track validation in the Editor.
- [TrackAuthoringSceneOverlay.cs](../Assets/Editor/TrackAuthoringSceneOverlay.cs) — Shows track anchors and checkpoint helpers in Scene View.
- [TrackCheckpointPairCommand.cs](../Assets/Editor/TrackCheckpointPairCommand.cs) — Adds an ordered checkpoint and its paired recovery anchor to the open track.
- [OpenAuthoredTrackPlaytestCommand.cs](../Assets/Editor/OpenAuthoredTrackPlaytestCommand.cs) — Opens the front end and selects the registered open track for a local Play Mode run.
- [SceneTrackManifestSyncCommand.cs](../Assets/Editor/SceneTrackManifestSyncCommand.cs) — Syncs the open track scene's registration and includes the activation tool for baked track overrides.
- [BakedTrackDeactivationCommand.cs](../Assets/Editor/BakedTrackDeactivationCommand.cs) — Deactivates the selected baked override and updates its packaged scene registration.
- [InGameTrackSceneBakeCommand.cs](../Assets/Editor/InGameTrackSceneBakeCommand.cs) — Imports a saved in-game track export and bakes it into an editable Unity scene with saved assets.
- [BetaTrackBakeCommand.cs](../Assets/Editor/BetaTrackBakeCommand.cs) — Dispatches the registered beta track builders and saves their scenes and assets into fresh destinations.
- [PatioSweepBakeCommand.cs](../Assets/Editor/PatioSweepBakeCommand.cs) — Provides the older generated-track bake commands for Workshop, Patio, Market, and Bridge.
- [VenueTrackDraft.cs](../Assets/Editor/VenueTrackDraft.cs) — Provides common scene drafting for routes, props, lighting, and race anchors used by the beta venue builders.
- [TrackRaceAuthoring.cs](../Assets/Editor/TrackRaceAuthoring.cs) — Samples straights and curves and uses the route to build checkpoints, recovery anchors, and baked AI guidance.
- [GlasshouseRooftopAuthoring.cs](../Assets/Editor/GlasshouseRooftopAuthoring.cs) — Defines the rooftop route, elevation changes, greenhouse, jump and return, and base environment.
- [GlasshouseSceneryDetails.cs](../Assets/Editor/GlasshouseSceneryDetails.cs) — Adds the rooftop's garden, greenhouse, ramp, fountain, and roof dressing through the partial authoring class.
- [MarketAisleDashAuthoring.cs](../Assets/Editor/MarketAisleDashAuthoring.cs) — Defines Market's produce route, shelf chicanes, freezer grip and obstacles, and store scenery.
- [SunsetPatioSweepAuthoring.cs](../Assets/Editor/SunsetPatioSweepAuthoring.cs) — Defines Patio's terrace, planter shortcut, pergola route, and café and garden scenery.
- [TrackSceneryLibrary.cs](../Assets/Editor/TrackSceneryLibrary.cs) — Provides reusable scenery, track props, and materials used during the Editor bake.
- [GardenDetailLibrary.cs](../Assets/Editor/GardenDetailLibrary.cs) — Builds and shares garden details such as plants, pots, planters, and their materials.
- [GardenPropMeshes.cs](../Assets/Editor/GardenPropMeshes.cs) — Generates meshes for reusable garden and rooftop props.
- [ClubCarArtImport.cs](../Assets/Editor/ClubCarArtImport.cs) — Imports Blender car mesh groups, writes welded outline normals, and updates vehicle art definitions. See the [car model guide](art/CLUB_CAR_MODEL_GUIDE.md).
- [PrototypeBuildCli.cs](../Assets/Editor/PrototypeBuildCli.cs) — Runs scripted macOS and WebGL player builds with the project's configured scenes.
- [OnlineRelaySmokeCommands.cs](../Assets/Editor/OnlineRelaySmokeCommands.cs) — Provides the Editor-only command for completing an online race during a Relay smoke run.

### Art tools and shaders

- [build_market_fixtures.py](../Art/Tooling/build_market_fixtures.py) — Models and exports the supermarket fixtures, grocery packaging, signs, lamps, carts, and produce in Blender.
- [build_market_floor.py](../Art/Tooling/build_market_floor.py) — Bakes grocery tile, corner tyre marks, and freezer frost into the Market floor texture from the authored route.
- [build_club_buggy.py](../Art/Tooling/build_club_buggy.py) — Models and exports the club buggy and reusable wheel meshes from Blender.
- [build_club_cars.py](../Art/Tooling/build_club_cars.py) — Exports all four club car families using the shared Blender modeling and export helpers.
- [build_club_paint.py](../Art/Tooling/build_club_paint.py) — Draws the four original club liveries and the shared wear masks into one texture atlas.
- [ReReVoltInkLit.shader](../Assets/Shaders/ReReVoltInkLit.shader) — Applies banded URP lighting, projects the optional club paint atlas, and supplies shadow and depth passes.
- [ReReVoltInkOutline.shader](../Assets/Shaders/ReReVoltInkOutline.shader) — Renders expanded ink silhouettes for eligible meshes.
- [PlaytestDebugLines.shader](../Assets/Resources/PlaytestDebugLines.shader) — Draws colored debug geometry for the playtest overlay.

### EditMode tests

- [AIDrivingPolicyTests.cs](../Assets/Tests/EditMode/AIDrivingPolicyTests.cs) — Verifies AI steering, corner anticipation, gate approach, and overshoot handling.
- [ArcadeEngineTachometerTests.cs](../Assets/Tests/EditMode/ArcadeEngineTachometerTests.cs) — Checks rev bands, shifts, redline, bounded drift response, and invalid input.
- [ArcadeGlancingCollisionTests.cs](../Assets/Tests/EditMode/ArcadeGlancingCollisionTests.cs) — Checks retained speed and heading during grinds, oblique hits, and stronger wall contact.
- [BoltImpactResponseTests.cs](../Assets/Tests/EditMode/BoltImpactResponseTests.cs) — Verifies Bolt speed loss without reversing the target or changing its vertical velocity.
- [CombatRulesTests.cs](../Assets/Tests/EditMode/CombatRulesTests.cs) — Covers one-slot inventory, pickup cycling and independence, and pickup clearance on the generated circuit.
- [DemoFlowPreferencesTests.cs](../Assets/Tests/EditMode/DemoFlowPreferencesTests.cs) — Covers local preference persistence, migrations, invalid choices, and failed writes.
- [DriverPersonaCatalogTests.cs](../Assets/Tests/EditMode/DriverPersonaCatalogTests.cs) — Checks persona identifiers, deterministic assignment, and portrait atlas assets.
- [HandlingBakeOffReportTests.cs](../Assets/Tests/EditMode/HandlingBakeOffReportTests.cs) — Checks metric aggregation, report reset, CSV escaping, and file export.
- [HandlingBakeOffTests.cs](../Assets/Tests/EditMode/HandlingBakeOffTests.cs) — Covers handling model selection, policy decisions, and motion metric boundaries.
- [InGameTrackEditorRouteTests.cs](../Assets/Tests/EditMode/InGameTrackEditorRouteTests.cs) — Covers piece geometry and placement, height filters, route diagnostics, and saved draft selection.
- [LocalPlayerRulesTests.cs](../Assets/Tests/EditMode/LocalPlayerRulesTests.cs) — Checks seat bounds and gap-free viewport layouts.
- [OnlineAuthorityTests.cs](../Assets/Tests/EditMode/Online/Contracts/OnlineAuthorityTests.cs) — Tests lobby ownership and capacity, phase transitions, and input validation and limits.
- [OnlineCombatInventoryAuthorityTests.cs](../Assets/Tests/EditMode/Online/Contracts/OnlineCombatInventoryAuthorityTests.cs) — Checks authoritative pickup and fire updates for valid human racers in the active round.
- [OnlineDrivingSnapshotTests.cs](../Assets/Tests/EditMode/Online/Contracts/OnlineDrivingSnapshotTests.cs) — Tests snapshot sequencing, rejected states, state isolation, and round transitions.
- [OnlineLobbySessionTests.cs](../Assets/Tests/EditMode/Online/OnlineLobbySessionTests.cs) — Exercises host and join state, cancellation, failure, disconnect, and cleanup through a fake connection.
- [RelaySessionConnectionTests.cs](../Assets/Tests/EditMode/Online/RelaySessionConnectionTests.cs) — Checks that invalid join input leaves services and connection state untouched.
- [OnlineRacerRosterTests.cs](../Assets/Tests/EditMode/OnlineRacerRosterTests.cs) — Checks peer and bot ownership, stable IDs, capacity, and roster locking.
- [RaceSessionTests.cs](../Assets/Tests/EditMode/RaceSessionTests.cs) — Covers racer registration, ordered checkpoints, standings, finishing, and reset.
- [Stage3PresentationTests.cs](../Assets/Tests/EditMode/Stage3PresentationTests.cs) — Checks the generated workshop grid and route contract and race clock formatting.
- [Stage9BAudioPolicyTests.cs](../Assets/Tests/EditMode/Stage9BAudioPolicyTests.cs) — Checks deterministic cue recipes, surface mapping, voice priority, and player-count mix policy.
- [TrackSelectionContractTests.cs](../Assets/Tests/EditMode/TrackSelectionContractTests.cs) — Covers track definitions, selected-track rules, and idle reconfiguration for the generated track contract.
- [VehicleFamilyTests.cs](../Assets/Tests/EditMode/VehicleFamilyTests.cs) — Checks stable family order and staged visual swaps that preserve the physics rig.
- [VisualStyleModeTests.cs](../Assets/Tests/EditMode/VisualStyleModeTests.cs) — Covers low-level visual style order, change notifications, and invalid modes.

### Local PlayMode tests

- [DriverPersonaPresentationIntegrationTests.cs](../Assets/Tests/PlayMode/DriverPersonaPresentationIntegrationTests.cs) — Checks portraits, names, persistence, and teardown across local slots.
- [HandlingBakeOffIntegrationTests.cs](../Assets/Tests/PlayMode/HandlingBakeOffIntegrationTests.cs) — Checks one report per race, new measurements after rematch, and isolated write failures.
- [InGameTrackLocalDriveIntegrationTests.cs](../Assets/Tests/PlayMode/InGameTrackLocalDriveIntegrationTests.cs) — Exercises saved drafts with wide roads, props, pickup anchors, recovery, and ordered bot laps.
- [KeyboardIntegrationTests.cs](../Assets/Tests/PlayMode/KeyboardIntegrationTests.cs) — Checks keyboard race actions, mixed device ownership, reset behavior, and teardown.
- [LocalPlayerIntegrationTests.cs](../Assets/Tests/PlayMode/LocalPlayerIntegrationTests.cs) — Checks local gamepad ownership, split-screen participation, disconnect, and checkpoint recovery.
- [LocalSceneTrackSelectionIntegrationTests.cs](../Assets/Tests/PlayMode/LocalSceneTrackSelectionIntegrationTests.cs) — Exercises starting and switching scene-authored races and canceling a scene load.
- [RcClubVenueIntegrationTests.cs](../Assets/Tests/PlayMode/RcClubVenueIntegrationTests.cs) — Checks generated workshop scenery, material bounds, and style cleanup.
- [SceneAuthoredTrackRuntimeTests.cs](../Assets/Tests/PlayMode/SceneAuthoredTrackRuntimeTests.cs) — Checks authoritative and visual-only track binding, unloading, and repeat loading.
- [Stage3PresentationIntegrationTests.cs](../Assets/Tests/PlayMode/Stage3PresentationIntegrationTests.cs) — Exercises local setup, split-screen HUD, pause, results, and visual capture.
- [Stage4CombatIntegrationTests.cs](../Assets/Tests/PlayMode/Stage4CombatIntegrationTests.cs) — Exercises local pickup, Bolt, Oil, AI recipients, suspension, and combat visual capture.
- [Stage8AudioIntegrationTests.cs](../Assets/Tests/PlayMode/Stage8AudioIntegrationTests.cs) — Checks bounded audio and listener ownership, race cues, clip caching, and cleanup.
- [Stage8CombatReadabilityIntegrationTests.cs](../Assets/Tests/PlayMode/Stage8CombatReadabilityIntegrationTests.cs) — Checks recognizable pickup and inventory visuals across styles and flow changes.
- [Stage8SurfaceArtIntegrationTests.cs](../Assets/Tests/PlayMode/Stage8SurfaceArtIntegrationTests.cs) — Checks generated surface assets, decal material ownership, and preserved track authority.
- [Stage9AIOpponentIntegrationTests.cs](../Assets/Tests/PlayMode/Stage9AIOpponentIntegrationTests.cs) — Checks bot selection, grid capacity, authoritative laps, and local spectator controls.
- [Stage9BPresentationResponseIntegrationTests.cs](../Assets/Tests/PlayMode/Stage9BPresentationResponseIntegrationTests.cs) — Checks per-viewport camera and child-visual motion responses, impact context, and resets.
- [Stage9BVfxIntegrationTests.cs](../Assets/Tests/PlayMode/Stage9BVfxIntegrationTests.cs) — Checks bounded VFX pools, density choices, renderer registration, and cleanup.
- [Stage9CStageBoundaryValidationTests.cs](../Assets/Tests/PlayMode/Stage9CStageBoundaryValidationTests.cs) — Checks off-track recovery, combat collection, and three-lap completion on the generated Patio, Market, and Bridge layouts.
- [Stage9CTrackRosterIntegrationTests.cs](../Assets/Tests/PlayMode/Stage9CTrackRosterIntegrationTests.cs) — Checks generated track rebinding and zero-to-three AI grid occupancy.
- [Stage9DemoFlowIntegrationTests.cs](../Assets/Tests/PlayMode/Stage9DemoFlowIntegrationTests.cs) — Exercises local setup and resume flow, preferences, results, and controller reconnect.
- [TrackSelectionIntegrationTests.cs](../Assets/Tests/PlayMode/TrackSelectionIntegrationTests.cs) — Checks owned-device track selection, unavailable entries, and selection persistence through rematch.
- [VehicleFamilySelectionIntegrationTests.cs](../Assets/Tests/PlayMode/VehicleFamilySelectionIntegrationTests.cs) — Checks owned-device family selection, persistent choices, style registration, and color.
- [VisualStyleIntegrationTests.cs](../Assets/Tests/PlayMode/VisualStyleIntegrationTests.cs) — Checks shader-backed materials, renderer registration, cached conversions, and exact source restoration.
- [VisualStyleRuntimeIntegrationTests.cs](../Assets/Tests/PlayMode/VisualStyleRuntimeIntegrationTests.cs) — Checks runtime Full Ink, style inheritance, combat presentation, and bootstrap cleanup.

### Online PlayMode tests

- [OnlineAllTrackAiCompletionTransportTests.cs](../Assets/Tests/PlayMode/Online/OnlineAllTrackAiCompletionTransportTests.cs) — Checks a host-owned bot finishes on each of the three beta scenes in a mixed-peer race.
- [OnlineAudioPresentationTests.cs](../Assets/Tests/PlayMode/Online/OnlineAudioPresentationTests.cs) — Checks online snapshot cues reuse the bounded audio mix and relinquish it on cleanup.
- [OnlineLocalInputSenderTests.cs](../Assets/Tests/PlayMode/Online/OnlineLocalInputSenderTests.cs) — Checks pairing capacity and exclusion of already paired devices.
- [OnlineRaceClientPresentationTests.cs](../Assets/Tests/PlayMode/Online/OnlineRaceClientPresentationTests.cs) — Checks snapshot-driven visuals, peer-local viewports, combat proxies, and spectator targets.
- [OnlineRaceHostWorldTests.cs](../Assets/Tests/PlayMode/Online/OnlineRaceHostWorldTests.cs) — Checks authoritative AI and player handling, race progress, host views, results, and rematch.
- [OnlineRaceHudTests.cs](../Assets/Tests/PlayMode/Online/OnlineRaceHudTests.cs) — Checks owned racer HUDs, snapshot updates, and teardown.
- [OnlineRaceMessageRoutingTests.cs](../Assets/Tests/PlayMode/Online/OnlineRaceMessageRoutingTests.cs) — Checks wire round trips, invalid versions and lengths, and the combat snapshot size budget.
- [OnlineRoundLoopbackIntegrationTests.cs](../Assets/Tests/PlayMode/Online/OnlineRoundLoopbackIntegrationTests.cs) — Exercises host countdown, first owned input, and transport cleanup on loopback.
- [OnlineTwoPeerCombatTransportTests.cs](../Assets/Tests/PlayMode/Online/OnlineTwoPeerCombatTransportTests.cs) — Exercises peer pickup, fire, hit, and combat presentation over a local two-peer transport.
- [OnlineTwoPeerLocalTransportTests.cs](../Assets/Tests/PlayMode/Online/OnlineTwoPeerLocalTransportTests.cs) — Checks two-peer scene readiness, mismatch handling, device ownership, rematch, and disconnect.
- [OnlineTwoPeerMixedAiTransportTests.cs](../Assets/Tests/PlayMode/Online/OnlineTwoPeerMixedAiTransportTests.cs) — Checks host-owned AI movement replication in a mixed human and bot race.
- [OnlineTwoPeerRematchTransportTests.cs](../Assets/Tests/PlayMode/Online/OnlineTwoPeerRematchTransportTests.cs) — Checks two-peer results, retained racer ownership, and release of round resources on rematch.

