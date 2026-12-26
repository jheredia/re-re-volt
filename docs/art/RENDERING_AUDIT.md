# Rendering audit · Illustrated Miniature Arcade Racing

**Decision:** spend the next art pass on the car in shade, route readability,
and consistency between authored and player-built tracks. Use reflections,
glow and fine surface detail only where they make a specific object easier to
recognize. The target is [hierarchical ink, cel light and low-poly toy forms](ART_DIRECTION.md).

Source and asset inspection, 2026-12-26, working tree based on `2a72094`.
This is a recommendation, not a renderer change or a performance report.
The 39 rows in sections 1–6 preserve the submitted lists, including overlaps.
The two scattering entries refer to the same technique, as do the two caustics
entries. Combined entries distinguish their separate parts.

**How to read this:** “shared” means a reusable path exists, not that every
renderer uses it. “Local” means an example exists in particular content. “Off”
means the inspected default is neutral or disabled. “Not found” means no
dedicated use identified in the inspected project paths, not that Unity cannot
do it. “Test” means compare with the cheaper alternative before committing.
Evidence codes link to the [source notes](#source-notes).

## What the screenshots suggest

- **Buggy in bridge shade:** the tires, dark suspension and chassis can merge
  into one mass. Try lifting the rubber's lit band and separating the springs
  with a single warm accent. Keep the tire contact dark. Compare this before
  increasing ambient occlusion or adding a brighter outline.
- **Produce aisle:** the clean fruit silhouettes and broad facets already look
  close to the car. The application of ink is more important than finer surface
  noise. Ink the crate and barrier before every orange or label.
- **High-speed straight:** the repeated circular puffs are almost as prominent
  as the car in some views. Test two tapered, asymmetrical tire strokes with a
  short breakup instead. Do not obscure a landing, rival or pickup.
- **Framing:** the car occupies a small part of the frame. Compare the current
  pullback with half pullback, holding FOV and speed constant, before spending
  time on detail the camera cannot show. Retain the view of the next corner.

## Decision list

| Investment | What to do |
| --- | --- |
| Use what is there | Keep the speed lens, impact damping, contact patch, sun and fill, linear haze, painted reflections, slip feedback and venue color. Confirm post-processing per camera before layering more on top. |
| Do first | Match authored and draft contour rules. Separate rubber, shell and springs in shade. Simplify distant detail. Replace repetitive smoke shapes with illustrated surface feedback. Profile repeated scenery. |
| Use for a place or a shot | Selective masks and broad normals, backlit plants, wind, painted caustics, light cards, worn edges and drawn halos. Focus blur belongs to photos or introductions. |
| Leave out of the race baseline | Realistic microdetail, full clearcoat and scattering simulation, live mirror floors, volumetrics, real water optics, ACES by default, RGB split and gameplay blur. |
| Measure rather than assume | Actual Ink AO, GPU instancing, glow, viewport cost and frame-time impact. Renderer flags and material counts are not rendered frames. |

## 1. First list · surfaces and lighting

| Technique | What exists | Recommendation |
| --- | --- | --- |
| Procedural mapping | **Local.** Patio pavers use world-space placement and distance filtering; courtyard water uses position-driven patterns. [E] | **Extend.** Standardize units and mapping per surface. Use route-following coordinates on roads and world space on fixed scenery. Do not let a pattern slide over a movable prop. |
| Normal mapping | **Partial.** Tile and garden sources assign bump maps. Shared Ink shades from mesh normals, without those texture samples. [A, F] | **Selective.** Try low-frequency tile bevels or a broad molded ridge only if it reads at speed. Prefer modeled bevels on the car. Tiny normal variation can break a single cel band into speckles. |
| Roughness map | **Partial.** Ink uses one smoothness value per material, not a spatial roughness map. [A] | **Extend.** First separate glossy shell, dull tires and small bright hardware using presets. Add one painted gloss mask if the shell or floor still needs variation. Define whether white means glossy or rough. |
| Ambient occlusion | **Partial.** Desktop SSAO is configured; no equivalent Mobile renderer feature. Shared Ink has no explicit SSAO read. Car contact is separate. [A, B, D] | **Use sparingly.** Test under crates and beside shelves. Favor painted or vertex contact tints for static props. Check actual Ink coverage before raising intensity. Do not darken the tires further. |
| Soft directional shadows | **Platform-specific.** FrontEnd requests soft directional shadows. PC supports them; Mobile does not. [B] | **Keep.** Broad tinted cast shadows with a slightly soft edge on desktop. Keep the sharper fallback and short car contact patch legible. Do not soften the cel bands themselves. |
| Subsurface scattering | **Approximation only.** Cortile has a foliage backlight, not general light transport through materials. [E] | **Skip full scattering.** A single lighter band on thin leaves or an orange slice is enough. Keep opaque toy paint opaque. |
| Planar reflection | **Not found.** Venue sheen is a drawn sky or light-strip response, not a mirrored camera. [A, E] | **Defer.** Only reconsider for one large, flat hero surface where seeing the moving car reflected matters. Compare with authored sheen in four views. |
| Water caustics | **Not found.** Animated highlights on the water are not light patterns projected onto the basin. [E] | **Local test.** A slow two-color moving patch inside a fountain could sell depth. Keep it off the racing line. |
| Fresnel rim light | **Shared, selective.** Grazing-angle sheen, extra club-paint edge light and glass response exist. [A] | **Keep and tune.** Narrow the bright catch to the shell and glazing. Use value separation on rubber. Avoid a second white border fighting the black ink. |
| Volumetric fog | **Not found.** Shared venue fog is linear distance haze. [C] | **Keep the haze.** Fade distant scenery toward the sky or venue tint. Avoid full-volume fog that hides the far side of a jump. |
| Emissive bloom | **Configured.** Ink has emission. Both quality assets point to one profile with bloom at 0.25 and threshold 1. The global baseline alone is zero. [A, B] | **Keep restrained.** Compare the current setting with zero on signal lights and bright paving. A material being emissive does not guarantee a halo. Do not add a second scene-wide pass. |
| ACES filmic tone mapping | **Not selected.** The shared quality profile selects Neutral, not ACES. The global profile alone specifies None. [B] | **Keep Neutral as the reference.** ACES changes hue, saturation and contrast. Test against all four liveries and dark tire detail before considering it. [Unity tonemapping](https://docs.unity3d.com/6000.0/Documentation/Manual/urp/post-processing-tonemapping.html) |

## 2. Second list · construction, motion and atmosphere

| Technique | What exists | Recommendation |
| --- | --- | --- |
| Noise displacement | **Related only.** Vertex gusts deform selected foliage and fabric. Paver grain and water ripples change color, not the mesh. [E] | **Selective.** Change the silhouette of a distant hedge or rock at authoring time. No animated bumps on driving geometry that the wheels cannot feel. |
| Procedural modeling | **Established.** Editor scenery builders, modular geometry and runtime draft construction already exist. [F, G] | **Keep and extend.** Make the generators output bevels, surface scale, ink role and approved palette choices alongside geometry. Preserve deterministic layouts. |
| Fractal branching | **Not found as a reusable tree system.** Sculpted or generated foliage is not itself recursive branching. [E, F] | **Defer.** Use a few chunky canopy silhouettes and forked trunks. If a forest needs more variety, generate a small seeded kit offline, not a new tree per frame. |
| Instancing | **Supported, not measured.** Scenery materials request instancing, the converter copies the flag and Ink has variants. [A, F] | **Profile now.** Inspect actual draws for repeated cans, crates and plants. Compare shared meshes, batching and grouped meshes. Check the outline pass and culling too. |
| PBR materials | **Partial by design.** Some source assets use URP Lit. Ink interprets metallic and smoothness in its own stepped response. [A, F] | **Keep material differences, skip a realistic overhaul.** Specify a painted highlight shape, shadow tint and gloss range for each toy material. |
| Weathering | **Partial.** Club car scuffs and a worn-edge scenery atlas exist. [A, E] | **Extend with masks.** Chips at bumper height, paint missing around fasteners, polished ramp lips. Leave numbers, turn cues and clean faces intact. |
| Water refraction | **Not found.** Courtyard water is opaque with animated surface color. [E] | **Skip true refraction for racing.** A tinted depth band or painted basin is enough. Do not distort vehicles or route graphics. |
| Caustics | **Not found.** Same missing projection as water caustics in section 1. [E] | **One local treatment, not a second system.** Use a painted light pattern under a fountain, not general refracted-light simulation. |
| Subsurface scattering | **Local substitute only.** Same foliage backlight as section 1. [E] | **Reuse the backlight.** No second shader, skin-style diffusion or full-screen pass. |
| Wind simulation | **Local.** Cortile bends plants and cloth with vertex gusts. [E] | **Extend selectively.** One venue breeze, anchored roots and hems, small phase offsets. Keep chevrons stable and simplify distant movement. |
| Volumetric light | **Not found.** Venue fill and local particles do not integrate light through air. [C, E] | **Local test.** A tapered translucent light shape or sparse dust near one skylight. Do not use global shafts or veil a corner. |
| Global illumination | **Approximation.** Ink uses ambient harmonics, sky/ground tint and local fill. No shared baked-lightmap sampling path identified in Ink. [A, C] | **Extend the fill first.** Test vertex-painted bounce in a dark aisle. Only bake static areas if Ink can consume it and runtime tracks have an equivalent fallback. |
| Depth of field | **Off.** Default focus mode is disabled. [B] | **Photo mode only.** Use focus to frame a stationary car, not to blur the next turn, a rival or a landing. |
| Color grading | **Partial.** Venue palettes and fog already change the colors. Default color adjustments are neutral and no active lookup texture was found. [B, C] | **Extend.** Start with one palette and shadow-value reference. Give venues limited warmth and tint variation. Add a subtle grade only if needed after lighting. |

## 3. Miniature scale and camera

| Technique | What exists | Recommendation |
| --- | --- | --- |
| Tilt-shift depth of field | **Not found.** An ordinary disabled DoF component is not a screen-band or tilted focal plane effect. [B] | **Presentation only.** Try a miniature strip of focus in a high, oblique track introduction or still. Keep the chase view sharp. |
| Macro-scale proportions | **Authored.** The market shelves, café bridge, rooftop pots, RC suspension and ground clearance already establish small scale. No common size check was found. [H] | **Standardize.** Use a reference car alongside a ruler, tile, screw and cup. Keep the ratios plausible. Exaggerate a landmark, not every prop or road width. |
| Dynamic FOV boost | **Shared.** Base 65°, gain up to 11°, pullback 1.05 units at full speed response (120 km/h). Motion settings and other framing offsets also affect the result. [D] | **Keep; test less pullback.** Do not add a second speed script. Compare jump visibility and shaded car size in solo and four-way. |

## 4. Toy and track materials

| Technique | What exists | Recommendation |
| --- | --- | --- |
| Clearcoat glossy plastic | **Stylized equivalent, not a second coating layer.** Stepped specular, club-paint edge catch and venue sheen. [A] | **High priority.** Let one cream highlight travel on the shell, stop at panel seams and leave the livery readable. Separate the tire, hub and spring responses. |
| Micro-scratches and fingerprint roughness | **Not found as gloss detail.** Existing scuffs are a different, larger-scale cue. [A] | **Skip for gameplay.** One broad handling smudge on the battery cover could work in a garage close-up. A few clear scratches beat a screen of sparkling grain. |
| Triplanar grid / procedural carbon fiber | **Related only.** World XZ pavers are not three-axis mapping or a carbon weave. [E] | **Split the request.** Use length and width along a ramp for directional graphics. Test triplanar on irregular rocks only if UV stretching is visible. Skip fine carbon weave in play. |

## 5. Arcade lighting and contrast

| Technique | What exists | Recommendation |
| --- | --- | --- |
| High-contrast stadium key | **Shared controls.** Venue key, sky/ground fill, tinted shadows and fixture lighting, not a universal stadium rig. [C] | **Keep contrast selective.** The market can use cool overhead strips and a warm highlight. Let the patio stay amber. The shell must separate from both lit and shaded roads. |
| Grounded contact shadows: blob + SSAO | **Shared patch, partial AO.** A patch follows ground support, aligns to slopes and fades with lift. Desktop SSAO is separate. [B, D] | **Keep the patch.** Check takeoff, crest, banking and landing. Let it fade in the air. Do not stack a second blob or rely on SSAO for height. |
| Planar or screen-space reflections on floors | **Not found.** Sheen imitates the environment without reflecting live racers. [A, B] | **Keep the imitation.** Slide broad ceiling strips across polished Market tiles. Skip both live techniques as defaults. The floor must not look icy or wet unless grip matches. |

## 6. Speed, boost and effects

| Technique | What exists | Recommendation |
| --- | --- | --- |
| Additive boost trails and ribbons | **Partial.** Slip-driven tire marks, pooled smoke, landing dust and weapon trails exist. No dedicated boost ribbon was found. [D] | **Extend existing feedback.** Make skid marks dark. Use short ink tails for slip or acceleration. Reserve luminous ribbons for a real powered state, not normal top speed. |
| Selective emissive bloom | **No dedicated isolation found.** Existing bloom is brightness-based, not an explicit list of signal objects. [A, B] | **Try drawn halos first.** Keep a crisp shape cue for pickups and lamps with effects off. If windows or liveries also glow, test a small authored halo before a separate mask pass. |
| Speed lines / radial vignette | **Not found / related.** The quality profile has a static vignette at 0.2. The existing speed response changes the lens, not the vignette. [B, D] | **Optional.** Test a few edge dashes on a sudden acceleration per viewport, with reduced-motion support. Check the current vignette at zero first. Do not stack a second vignette or radial blur. |
| Chromatic aberration and micro screen shake on impact | **Off / shared.** RGB splitting is zero. Contact, hit and landing responses already move the camera. [B, D] | **Skip RGB split; keep damped impulses.** Preserve Off and Reduced. Do not add a second shake stack or move another player's view. |

## 7. Additions to the lists

These address problems outside the original 39 rows. They build on existing
systems where possible. The new parts are proposals, not shipped features.

| Priority | Addition | Concrete first test |
| --- | --- | --- |
| First | **Shared visual roles and contour rules** | Assign car, route edge, interactive prop, scenery or background independently of material. A wooden rail and a wooden crate can use the same paint but different lines. Preserve the existing per-view width cap. |
| First | **Shadow-value and silhouette checks** | View a grayscale freeze-frame of the car at normal chase size. Separate tire, chassis, spring and shell with one value change at a time. Test the four liveries against light and dark tarmac. |
| First | **Shape language, bevels and authored normals** | Give the shell a broad curved highlight, the bumper a squared edge, and an alloy hub a narrow bevel. Keep enough flat planes to feel molded. Fix the silhouette before adding maps. |
| First | **Club route symbols and negative space** | Match the silhouette of a folded-tape arrow, a cut shelf label and a timber marker. Keep the space behind each quiet. Reserve one distinct shape for danger, another for direction; test without the HUD and in reverse. |
| First | **Detail levels based on on-screen size** | Keep the existing outer-line clamp. Merge labels and interior edges before a crate gets small, fade road grooves and glints before they shimmer, and keep pickup and hazard silhouettes legible in a quarter screen. |
| First | **Surface-aware, illustrated motion** | Use existing slip, landing and surface events to place short tapered strokes and a two- to three-frame graphic breakup. Clay flecks on Patio, a cool streak on tile, dry leaf shapes beside the river. Retain dark marks. |
| Next | **Route-aligned UVs and material scale** | Carry accumulated road distance through seams and banking. Test one modular turn twice, once as a live draft and once baked. Preserve longitudinal stripe spacing and prevent stretch. |
| Next | **Painted contact and bounce by vertex color** | Add a warm flat lift below an awning and a restrained cool contact tint at the foot of a shelf. Keep the generated fallback and avoid multiplying several darkening effects together. |
| Next | **Layered landmarks and moving silhouettes** | Give each key bend one memorable large shape. A slowly moving awning or shelf tag can reinforce scale. Fade distant secondary lines into the atmosphere. Keep movement out of the braking zone. |
| Next | **Appearance that matches handling** | Derive ice sheen, surface particles and tire feedback from the same surface classification as grip. Check decoration cannot be mistaken for a shortcut, oil, or a slow area. Test with effects disabled. |
| Next | **Authoring report and reference captures** | Flag unknown material families, lost maps, unsupported shaders, missing role data and unnecessary contours. Keep fixed camera paths and a solo/four-player comparison for each venue. |

### Carry forward from the earlier list

- **Keep:** cutout alpha for leaf cards and labels, procedural variation at a
  legible scale, bounded particles, ambient sky/ground fill and venue palettes.
  Use a layer of cooler fill in shade rather than attaching three lights to
  each car. The current key and fill already provide a starting point.
- **Local only:** use minimum-spacing (Poisson) placement with a fixed seed,
  weighted prefab variants and exclusion zones around roads and sightlines;
  use sparse vertex masks for terrain blends. Try a small flow mask for a
  curved current, or slow noise/turbulence in steam. None needs a global pass.
- **Avoid as defaults:** true displacement on driveable surfaces, dense
  splatting on clean roads, fully recursive plants and unmasked edge wear.
  Existing procedural color, vertex wind and wear atlases are not evidence of
  dedicated displacement, scatter, flow-map or splat tools.

## One rollout for every track

**Fix the route from asset to screen before creating more shaders.** The
scene loader reads outline eligibility and width; the live builder supplies
false for eligibility at its registration loop. The 3D preview and Unity bake
also have their own paths. A shader change alone cannot fix that difference.
Use the [shared track plan and test entry points](UnityProjectContext.md).

1. **Keep an unchanged reference.** Record the buggy entering bridge shade
   and passing the produce stand. Use the same car, camera, trajectory and
   time of day for A/B. Change one thing per comparison. Select a target for
   tires, paint and effects while leaving the authored courses intact.
2. **Extend existing code once.** Resolve visual role, surface family, and
   explicitly preserved materials from the same inputs for Unity-authored
   prefabs, packaged scenes, Track Lab preview, live drive and draft-to-scene
   bake. Reuse the Ink converter and venue atmosphere. Preserve editor
   selection tints, glass, cutouts and intentional custom shaders. Do not
   turn on contours for every mesh. Keep Clean 3D and Ink Lite usable.
3. **Audit existing scenes and the kit.** Report missing roles first; migrate
   approved prefab defaults and saved scene overrides once. Changing a
   generator does not retroactively change every saved scene. Keep track files
   about content, not shader switches. A new track should need a palette,
   atmosphere and deliberate exceptions, not its own rendering scripts.
4. **Prove portability.** Take the same ramp, crate, barrier, pickup and
   transparent prop through the editor, a live draft, save/reload and baked
   race. Compare silhouette, hierarchy, palette and UV scale, not identical
   preview post-processing. Check scene changes for stale lighting and effects.
   Then apply the checks to additional manifest entries and future venue kits.

| Reference run | First comparison | Reject if… |
| --- | --- | --- |
| Sunset Patio Sweep · bridge | Same car in full sun and shade; tire and spring separation, contact patch, printed dust. | Wheels vanish into the body or the dust hides the landing. |
| Market Aisle Dash · produce to freezer | Group crate contours, simplify labels and test strip sheen across two floor types. | Decorative tile looks slippery, the freezer loses its cue or the car number disappears. |
| Glasshouse Rooftop · service bridge and jump | Keep glass edges selective; compare rooftop pots, pane highlights and the landing lip. | Glazing reads like a solid barrier or the jump exit is lost. |
| Río Claro Descent · canopy to exposed road | Use bands of colored light, broad tree groups and a clear far-corner silhouette. | Shadows flicker, dark cars disappear or a distant marker fades into haze. |
| New Unity scene and Track Lab draft | Same kit, no hand-fixing after placement. Include editor preview, local drive, reload and baked scene. | A role or essential cue changes across authoring paths or depends on a desktop-only feature. |

**Release checks:** inspect stills and moving laps at the same output size in
solo and four-way, on desktop and a WebGL build. Test Full Ink, Ink Lite and
Clean 3D, motion Off/Reduced, effects low/off and online presentation where
applicable. Confirm the same turn, rival, pickup and landing remain readable.
Use Frame Debugger to check actual draws and AO; compare frame times, extra
passes and allocation spikes with the baseline on the same device. No measured
headroom is assumed. Remove optional polish before removing driving cues.

## Source notes

### A · Material conversion and line rendering

[ReReVoltInkLit](../../Assets/Shaders/ReReVoltInkLit.shader), [ReReVoltInkOutline](../../Assets/Shaders/ReReVoltInkOutline.shader) and
[VisualStyleController](../../Assets/Scripts/Presentation/VisualStyleController.cs). Compare the source property copies with
the actual Ink fragment inputs. It retains base color and texture, emission,
metallic and smoothness values and selected render state. It does not forward
general normal, roughness, gloss or occlusion textures. A preserved shader or
Clean 3D is a different path. The shell has special paint shading. Do not
assume the same edge light exists on every prop.

### B · Renderer, platform and post-processing

[QualitySettings](../../ProjectSettings/QualitySettings.asset) maps Standalone to PC and WebGL
to Mobile by default. Compare [PC_RPAsset](../../Assets/Settings/PC_RPAsset.asset), [PC_Renderer](../../Assets/Settings/PC_Renderer.asset)
against [Mobile_RPAsset](../../Assets/Settings/Mobile_RPAsset.asset), [Mobile_Renderer](../../Assets/Settings/Mobile_Renderer.asset). Both support
main shadows (2048 vs 1024). Only PC has soft shadow support and the configured
screen-space AO feature (intensity 0.4, AfterOpaque false). Verify individual
draws: the customized Ink forward lighting does not explicitly sample AO.
The Cortile Lit path has a screen-space occlusion variant.
[Unity custom lighting and AO](https://docs.unity3d.com/6000.0/Documentation/Manual/urp/use-built-in-shader-methods-lighting.html).

| Setting | Global baseline | Shared PC and Mobile quality override |
| --- | --- | --- |
| Bloom intensity | 0 | 0.25, threshold 1 |
| Vignette intensity | 0 | 0.2, static |
| Tonemapping | None | Neutral |
| Chromatic aberration / depth of field | 0 / Off | No enabled change identified |

The global settings point at [DefaultVolumeProfile](../../Assets/Settings/DefaultVolumeProfile.asset). Both quality
assets point at [SampleSceneProfile](../../Assets/Settings/SampleSceneProfile.asset), despite its sample name.
The installed URP 17.6 source, `UniversalRenderPipeline.cs`, initializes the
volume manager with both. Core's `VolumeManager.cs` applies the quality profile
second. The chase camera requests post-processing. These are configured inputs,
not proof of the passes rendered for any camera, target or subsequent override.
Check a live frame before changing the profiles. A threshold effect is not an
object-specific glow mask.

### C · Venue lighting

[TrackAtmosphere](../../Assets/Scripts/Presentation/TrackAtmosphere.cs) applies the existing key, the sky/ground palette,
linear fog, shadow strength and Ink fixture fill. See the
[venue notes](../AFTER_HOURS_PRESENTATION.md). Ambient shading is not proof
of a baked or real-time GI solution.

### D · Camera, grounding and effects

[ChaseCamera](../../Assets/Scripts/Vehicle/ChaseCamera.cs), [CameraFeedbackTuning](../../Assets/Resources/CameraFeedbackTuning.asset),
[VehicleContactShadow](../../Assets/Scripts/Vehicle/VehicleContactShadow.cs), [ReReVoltVehicleContactShadow](../../Assets/Shaders/ReReVoltVehicleContactShadow.shader)
and [LocalRaceVfxPresentation](../../Assets/Scripts/Presentation/LocalRaceVfxPresentation.cs). Trace speed smoothing, impact
response, ground support, pooling and marks separately from camera effects.
The serialized lens values are tuning inputs, not frame measurements.

### E · Local treatments, not baseline features

[PatioPavers](../../Assets/Scripts/Presentation/PatioPavers.shader), [Cortile](../../Assets/Scenes/CustomTracks/sunset-patio-cortile/Cortile.shader),
[CourtyardWater](../../Assets/Scenes/CustomTracks/sunset-patio-cortile/CourtyardWater.shader) and the
[Cortile production notes](../SUNSET_PATIO_CORTILE.md). Cortile is a separate
example, not evidence that the base Sunset Patio Sweep or a new draft has
these effects by default.

### F · Material and geometry authoring

[GlasshouseRooftopAuthoring](../../Assets/Editor/GlasshouseRooftopAuthoring.cs), [GardenDetailLibrary](../../Assets/Editor/GardenDetailLibrary.cs), [TrackSceneryLibrary](../../Assets/Editor/TrackSceneryLibrary.cs), [VenueTrackDraft](../../Assets/Editor/VenueTrackDraft.cs).
In this snapshot, seven serialized material assets had a non-null bump texture
and 231 of 329 had the instancing flag set. These counts exclude dynamically
created materials and embedded scene data. They are neither visibility
measurements nor counts of GPU batches.

### G · Authored and live content paths

[SceneAuthoredTrackRuntime](../../Assets/Scripts/Presentation/SceneAuthoredTrackRuntime.cs), [InGameTrackRuntimeBuilder](../../Assets/Scripts/Presentation/InGameTrackRuntimeBuilder.cs), [InGameTrackOrbit](../../Assets/Scripts/Presentation/InGameTrackOrbit.cs), [TrackAuthoringVisual](../../Assets/Scripts/Presentation/TrackAuthoringVisual.cs).
Compare the renderer registration arguments, not just the shaders in the source
prefabs. The [authoring handoff](UnityProjectContext.md) also covers the scene
bake and tests.

### H · Reference content

[SceneTrackManifest](../../Assets/Resources/SceneTrackManifest.json), [vehicle guide](CLUB_CAR_MODEL_GUIDE.md),
[art direction](ART_DIRECTION.md) and supplied chase-camera screenshots.
The four named runs are reference courses, not a claim that the manifest
contains only four entries.
