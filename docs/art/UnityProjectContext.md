# Unity project context: shared track visuals

Handoff for [Illustrated Miniature Arcade Racing](ART_DIRECTION.md). The first
section records existing code. The second is a proposal, not an implementation
or approval to change the Stage 11 schedule.

<!-- unity-onboarding:generated:start -->

## Current project and track paths

Source inspection, 2026-12-26, working tree based on `2a72094`. Paths below are
relative to the project root. See the [script index](../SCRIPT_INDEX.md) for
the wider project and [presentation guide](../AFTER_HOURS_PRESENTATION.md) for
existing lighting, VFX and accessibility settings.

- Unity 6000.6.0f1, URP 17.6, Input System, Unity Test Framework, Netcode for
  GameObjects and Multiplayer Services. Evidence: `ProjectSettings/ProjectVersion.txt`,
  `ProjectSettings/QualitySettings.asset`, `Packages/manifest.json` and
  `Packages/packages-lock.json`. Target desktop and WebGL, including local
  four-way split-screen. The PC and Mobile renderers in `Assets/Settings`
  differ; do not depend on desktop-only polish for route readability.
- `ProjectSettings/EditorBuildSettings.asset` starts at FrontEnd. In
  `Assets/Scripts/Presentation`, GameBootstrap composes local play. TrackCatalog
  combines generated definitions, the scene manifest and local drafts.
  SceneAuthoredTrackRuntime loads authored courses additively. OnlineRoundCoordinator
  also calls the bootstrap atmosphere path. Keep rendering in the Runtime
  presentation assembly, not RaceRules or Online.Contracts. Online.Unity consumes
  Runtime. Editor-only tooling belongs in `Assets/Editor`. Use existing
  Presentation namespacing, serialized private fields and explicit ownership.
- `VisualStyleController` converts registered renderers and owns Ink materials,
  outlines and restoration. It currently caches by source material and club paint.
  `GameBootstrap.ApplyTrackAtmosphere` reads the venue root. `TrackAtmosphere`
  owns venue lighting inputs. Keep [source shaders](../../Assets/Shaders/)
  and shared asset defaults separate from per-venue atmosphere.
- **Scene race:** [SceneAuthoredTrackRuntime](../../Assets/Scripts/Presentation/SceneAuthoredTrackRuntime.cs)
  reads `TrackAuthoringVisual` eligibility, source preservation and width.
  Existing packaged scenes are loaded from saved scenes. Editing a bake recipe
  alone does not update them.
- **Track Lab drive:** [InGameTrackRuntimeBuilder](../../Assets/Scripts/Presentation/InGameTrackRuntimeBuilder.cs)
  uses the draft theme for its palette but passes false for contour eligibility
  at renderer registration. It honors source preservation.
- **Track Lab 3D preview:** [InGameTrackOrbit](../../Assets/Scripts/Presentation/InGameTrackOrbit.cs)
  calls individual palette, piece and prop helpers. Updating only the final race
  registration loop misses this path. Preview selection and placement tints are
  intentionally editor-specific.
- **JSON to Unity:** [InGameTrackSceneBakeCommand](../../Assets/Editor/InGameTrackSceneBakeCommand.cs)
  builds the draft, then calls `Stage9CGeneratedTrackBakeCommand.ConfigureVisuals`
  in [PatioSweepBakeCommand](../../Assets/Editor/PatioSweepBakeCommand.cs).
  Absent explicit metadata, its non-workshop fallback considers decorations and
  a barrier name prefix. This can give a live draft and its bake different ink.
- Existing test entry points: EditMode `VisualStyleModeTests`; PlayMode
  `VisualStyleRuntimeIntegrationTests`, `SceneAuthoredTrackRuntimeTests`,
  `InGameTrackOrbitRoadTests` and `InGameTrackLocalDriveIntegrationTests`.
  Static inspection only. Unity CLI found; live Editor, profiler and Unity MCP
  unverified. No test, build or frame comparison is implied.

<!-- unity-onboarding:generated:end -->

## Proposed delivery plan

**One owner for shared rules. Split work by integration path, not by effect or
venue.** Start with one testable object before changing the art. No venue needs
a private copy of the shader. No untrusted draft chooses a shader or asset path.

### First milestone: one barrier, one road, one exception

1. The integration owner defines one resolver used by the existing renderer
   registration flow. Inputs: visual role, material family, permitted venue/theme
   values and explicit exceptions. Output: a material preset, outline policy and
   source-preservation decision, applied through the existing style modes.
   Separate visual intent from surface grip and collision. Make the same inputs
   resolve identically without editing source assets or allocating per frame.
2. Define defaults for a flat road, raised barrier and special-material prop.
   In Full Ink the barrier has structural linework, the road has no contour and
   the prop retains its required source shader. Compare role, family, contour
   eligibility and width, source preservation and theme across the four paths.
   Change the shared barrier treatment once and repeat **without rebaking**.
   Prove old drafts and existing renderer overrides still work. Registration
   must be reversible and repeated preview rebuilds must release owned resources.
3. If the profile affects converted material values, include the relevant
   variation in the material cache or bind it separately. Keep per-renderer
   widths out of unique material instances. Do not store resolved colors or
   line weights in drafts or bakes. Preserve the original source material for
   Clean 3D, special shaders and property blocks. Leave selection/ghost overlays
   separate. Track Lab should use known kit IDs and its existing theme ID;
   unknown legacy metadata gets a safe default and an authoring warning.

### Work assignments once the inputs and tests are agreed

| Owner | Deliverable | Boundary |
| --- | --- | --- |
| Lead / integration | Resolver, profile, palette and material caching, shared rendering changes, review of reference captures. | Sole owner of the controller, shader interfaces and global presets. |
| Unity authoring | Existing scene and new-prefab defaults, metadata, scene validation and bake parity. | Preserve authored exceptions and hand dressing. Audit first; no blind rebakes or bulk writes. |
| Track Lab | Assign roles at piece/prop creation. Use shared material rules in preview, draft drive, reload, shared races and export. | Keep preview overlays and gameplay state separate. Coordinate bake changes with Unity authoring. |
| Validation | Small parity fixture, catalog coverage, captured drives, performance comparisons. | Report discrepancies independently; do not tune presets to make tests pass. |

These are responsibilities, not a requirement for four concurrent agents. The
lead can own validation for a small pass. Give a specialist a separate effect
only if the work has an isolated asset or code boundary and a comparison scene.

### What future authors supply

- **Unity:** a styled prefab or an explicit role/family on unusual geometry;
  optional venue atmosphere. Resolve untagged legacy content conservatively.
  Warn at scene validation about ambiguous assets, not during every frame.
- **Track Lab:** a known kit piece and theme. Roles belong in the shared kit,
  not in each player's draft. Preserve those roles through export and let
  scene overrides remain explicit. No re-export for an ordinary profile change.
- **Both:** same ink and lighting rules; different scenery and palette. Emit
  dust from existing surface cues. Supply a mask only where wear, water or a
  local feature needs it. An absent effect mask means a safe plain surface.
  A style update cannot invent missing geometry, material masks or a good layout.

### Rollout and proof

- First compare a short draft in the 3D preview, local test drive, saved/reloaded
  draft and a disposable Unity bake. Add an equivalent hand-placed Unity prefab.
  Compare resolved settings automatically; compare captures with matched camera
  and light, excluding editor overlays. Include a style switch, unload and rematch.
- Review the existing four reference venues: **Sunset Patio Sweep** (bridge into
  shade), **Market Aisle Dash** (produce to freezer), **Glasshouse Rooftop**
  (glazing and foliage), **Río Claro Descent** (canopy to bridge). Keep their
  authored lighting distinct. Do not hard-code those four into runtime logic.
- Discover all scene entries from [the manifest](../../Assets/Resources/SceneTrackManifest.json)
  for structural checks. Include new scenes, variants and generated kit fixtures
  automatically. Exercise reverse where supported, online visual-only loading,
  a legacy draft and a new kit prop. Keep camera and gameplay state unchanged.
- Review moving solo and four-way captures, Clean 3D / Ink Lite / Full Ink,
  desktop and WebGL. Record readability, frame time, material and outline
  counts and allocations against baseline. Do not depend on optional effects
  for hazards. Start with warnings for unknown old content and require classification
  or a documented exception for newly published content.
- After parity, try one shared effect at a time. Compare the same clips before
  and after. Keep, revise or discard it before repeating across the catalog.
