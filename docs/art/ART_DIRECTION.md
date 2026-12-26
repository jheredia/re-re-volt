# Illustrated Miniature Arcade Racing

**Working art direction for After Hours RC Club · Stage 11 review input.**
Use this guide when making or commissioning new content. The shared profile,
presets and experiments below are proposals, not implemented tools or approval
to migrate existing assets. Keep the [development plan](../agent_development_plan.md)
and its portrait and approval constraints intact.

## What a race should look like

A local RC club has turned ordinary places into miniature racecourses. The cars
look like illustrated, serviceable toys. The track should look as though the
same artist drew it, even when the venue changes. Use **ligne claire–inspired
linework, low-poly arcade forms and cel shading with a hierarchy of outlines**.
Favor clean shapes over heavy hatching or photographic detail. Reserve the
strongest marks for things the driver needs to see.

Use the Buggy from the rear chase camera as the reference: recognize the stance
and wheels first, the shell graphic second, the springs third. In shade, keep
the rubber, suspension and chassis distinguishable. Use the [car guide](CLUB_CAR_MODEL_GUIDE.md)
for proportions and the [early ink target](stage6-inked-gameplay-target.png)
for bold barriers and painted direction cues, not its density of scratches.
The market produce crates are a useful scenery reference. Start with one patio
bridge approach before restyling a venue.

### What gets ink

These are starting targets at a 1080p viewport, not current shader settings.
Judge the apparent result at speed and at each actual viewport size. Do not
treat pixels as world-space extrusion values.

| Visual role | Proposed contour | What to draw |
| --- | --- | --- |
| Hero | 2–3 px | All racers. Shape the exterior first; use finer seams or painted details inside. |
| Interactive | 1.5–2.5 px | Pickups, hazards, live weapons. Give each a distinct shape even without color. |
| Structural | 1–1.5 px | Rail tops, barriers, obstacle faces, sign silhouettes, ramp sides. Show the safe opening. |
| Decorative | 0.5–1 px | Nearby crates, pots, chairs and foliage clusters. Outline the group, not every leaf or bolt. |
| Background | 0–0.5 px | Distant buildings and trees. Reduce contrast, ink and texture detail together with distance. |
| Surface | None | Road, floor, tile, decals and grid. Use painted marks, value changes and contact shadows. |

**Example:** Give a ramp a clear painted takeoff edge and a thin contour on its
raised sides. Leave the driving plane unoutlined. Never turn a harmless floor
seam into an apparent wall. Glass and foliage cards need deliberate treatment,
not a rectangular silhouette around the transparent area.

### One club, distinct places

- **Shape and scale:** Use chunky proportions, simple bevels and a few recognizable
  scale cues: a label corner, screw head, cup handle or an awning seam. Drop details
  that turn to noise from the chase camera. Keep driving sightlines clear.
- **Color:** Share dark charcoal ink, cream highlights, club green and clear racing
  accents. Keep body colors, numbers, hazards and route symbols distinct by shape
  and brightness as well as hue. Let the patio use clay and teal, the market cool
  glass and warm packaging, the rooftop leafy greens and plaster, and Río Claro
  blue-green haze and ochre shoulders. See [venue treatments](../AFTER_HOURS_PRESENTATION.md).
- **Light:** Keep shadows in broad, tinted shapes. Soften cast edges where needed
  without losing tire contact. Reserve strong glints for shell paint, lenses
  and small hardware. Keep the racing line quieter than the car.
- **Graphics and motion:** Carry the club's flag, number plates, tape, lettering
  and arrow shapes from the HUD to signs and pickups. Use irregular drawn
  smoke shapes, distinct weapon silhouettes and short impact accents. Preserve
  the transmitter HUD, accessible feedback settings and accepted portraits.
  Do not apply the world shader to the UI.

## Make the default consistent

[Shared track visuals: project context, agent assignments and acceptance checks](UnityProjectContext.md)

**Existing foundation.** [VisualStyleController](../../Assets/Scripts/Presentation/VisualStyleController.cs)
handles registered renderers and shared Ink material conversion. Keep Clean 3D
(source), Ink Lite (banded light) and Full Ink (the visual target, with selective
outlines). Reuse [InkLit](../../Assets/Shaders/ReReVoltInkLit.shader),
[InkOutline](../../Assets/Shaders/ReReVoltInkOutline.shader) and
[TrackAtmosphere](../../Assets/Scripts/Presentation/TrackAtmosphere.cs).
Today, [TrackAuthoringVisual](../../Assets/Scripts/Presentation/TrackAuthoringVisual.cs)
can declare contour eligibility, width and source-material exceptions. The
[in-game builder](../../Assets/Scripts/Presentation/InGameTrackRuntimeBuilder.cs)
passes false for outline eligibility at registration. A shared shader alone
does not ensure consistent outlines across these authoring paths.

**Proposed workflow.**

1. Add an `ArtDirectionProfile` ScriptableObject for line weights, distance fade,
   palette, light bands and shadow limits. A venue can change light and local
   colors without changing what a hazard or a turn cue means.
2. Keep visual role separate from material family. A terracotta pot can be a
   barrier or background decoration. Share presets for painted plastic, rubber,
   metal, wood, foliage, terracotta, glass, concrete and cardboard. Store approved
   color variants, highlight shapes, texture scale, roughness and wear masks.
3. Resolve role and family once when authoring or registering a renderer. Apply
   explicit overrides first, then prefab/kit metadata, then conservative defaults
   with a warning for unknowns. Use the same rules in editor scenes, imported
   prefabs, generated tracks, baked tracks and vehicle/weapon factories. Keep
   intentional custom shaders, masks, driver tint and property blocks intact.
4. Generate styled prefab variants without editing original imports. Share
   materials; account for profile differences when caching them. Preview all
   three modes. Validate unclassified meshes, unsupported shaders, source
   exceptions, transparent outlines, duplicate materials and missing venue setup.
   Keep explicit exceptions reviewable. Do not rewrite third-party assets on import.
5. Adopt in order: reference corner → style profiles → material presets →
   editor and runtime parity → validation → existing venues → effects and HUD.
   Review performance and readability at each step, before a broad migration.

## Technique catalog: use only when the result earns it

[Rendering audit: what exists, what to extend, and what to skip](RENDERING_AUDIT.md)
compares the proposed techniques against the shared shaders, venue exceptions,
camera, effects and platform settings. Use it before budgeting a new effect.

Choose a technique for a visible problem. Start with the simplest version that
works from the chase camera. The examples below are candidates, not global
switches. [Cortile](../SUNSET_PATIO_CORTILE.md) already documents an atlas with
worn edges, soft shadows, desktop ambient occlusion, procedural ripples, foliage
backlighting and local particles. Use it as a comparison, not proof that every
venue or platform has those features.

| Technique | Where to try it | When to simplify or skip |
| --- | --- | --- |
| Displacement mapping | Relief on a broken stone verge or a close timber edge that changes the silhouette. | Keep the driving surface aligned with collision. Use a bevel or painted relief for small grooves. |
| Procedural textures | Broad, seeded differences between tiles, cartons or planks. | Bake to a shared atlas if static. Remove detail that shimmers in motion. |
| Alpha masks | Leaf clusters, torn stickers and perforated signs. | Check the shadow and distant silhouette. Avoid outlining the backing rectangle. |
| Soft scenery shadows | Awnings and tree crowns over the patio. | Keep the tire contact patch firm and the light bands on the shell distinct. |
| Planar reflections | A single prominent canal or polished display surface. | Compare against the existing graphic sheen or a painted reflection. Count additional views before enabling. |
| Flow-map distortion | A ribbon of foam bending around bridge piers. | Keep distortion inside the water material; never distort the road, car or map. |
| Particle systems | Launch dust, fallen petals, a leaking steam valve. | Reuse bounded pools for race effects. Respect density settings and avoid covering a landing. |
| Ambient occlusion | Under a planter lip, between shelf and carton, under a bench. | Try authored vertex shading first. Avoid double-darkening the undercarriage. |
| Volumetric lighting | One shaft through greenhouse glazing or a patch of forest mist. | Compare to a shaped translucent beam. Keep the next turn visible. |
| Poisson disk sampling | Seed prop and plant groups with minimum spacing, then vary scale and orientation. | Exclude racing lines, camera clearance and recovery areas. Hand-place landmarks. |
| Fractal trees and vegetation | Generate a small set of branching silhouettes offline; group foliage into chunky crowns. | Stop at readable masses. Use simpler distant models rather than drawing every twig. |
| Texture splatting | Blend asphalt, gravel and moss along the forest shoulder. | Keep changes in grip legible and aligned to actual surface markers; avoid ambiguous decorative lanes. |
| Turbulence textures | Break up steam plumes or a dust cloud's outer edge. | Use broad, slow variation. No crawling grain on the road or full-screen distortion. |
| Edge wear | Expose a few chips at bumper height on the inside of a turn. | Mask by actual use; leave the other edges quiet. Protect numbers, arrows and hazard symbols. |
| Subsurface scattering | Test a warm translucent edge on backlit citrus or leaves. | Compare with one painted light band or existing foliage backlight first. |
| Global illumination | Try baked color bounce beneath the café awning or in a freezer aisle. | Compare with venue fill and tint. Keep cel bands and livery separation; provide a fallback for generated tracks. |

## Original treatments to prototype

**Design test:** if the HUD and text were hidden, what would identify this as
a race organized by this particular RC club? Start with the first three ideas.
Keep the examples that read in motion, not just in a close-up.

| Experiment | In-game example | Test it against |
| --- | --- | --- |
| **Club-made route graphics** — a shared decal atlas with venue-specific supports | Make the same bent flag/chevron out of folded tape on the patio, a cut shelf label in Market and a painted timber offcut at Río Claro. Repeat the shape in the HUD. | Can a driver recognize the turn without reading? Check reverse variants. Never reuse the cue on decorative packaging. |
| **Printed motion accents** — hand-drawn flipbooks and short tapered mesh strokes | On a hard landing, two asymmetric ink curls kick out beneath the tires, then break into terracotta flecks, leaf shapes or cutting-mat dust. On a drift, strokes follow the outside rear wheel. | Use existing contact, slip and surface cues. No vehicle freeze, full-screen flash or occlusion of the next pickup. Retain basic feedback with optional effects off. |
| **Toy-shell glints** — painted highlight masks and a stepped reflection | Let one cream stripe sweep over the curved shell beneath market lights. Break it at a panel seam. Leave tires matte and give shock coils a separate narrow accent. | Compare with existing venue sheen and contour catch. In shade, can the viewer separate all four tires from the chassis without bleaching the number? |
| **RC-scale surface storytelling** — local decal stamps and vertex-painted masks | Half-peeled club inspection stickers, aligned screw slots, two tiny tire arcs through flour, tape lifting off the outer rail. Use one object of familiar size per landmark. | Do the details establish scale without looking like playable oil, skid warnings or a route arrow? Reuse the [surface atlas approach](stage8-surface-art-prompts.md). |
| **Selective print shadows** — object-anchored halftone or two-tone hatching | Put large sparse dots only in the deepest underside of an awning or the shaded face of a cardboard ramp. Leave the lit side, car and road clean. | Fade to solid tint at distance. Reject if the pattern crawls, moirés or makes a four-way view busy. |
| **Light shapes as landmarks** — stylized light cookies and painted gradients | Use one bold striped awning shadow before a patio bend, broad leaf gaps in the forest and rectangular bands in the market. | Does each corner remain recognizable on the second lap? Avoid rapid flicker, especially in split-screen. |
| **Distance simplification** — authored detail levels and grouped outlines | Let individual produce labels disappear before the crate silhouette; merge distant shutters into a single teal shape before dropping façade detail. | Compare slow pans and high-speed approaches for popping. Never fade a navigational cue as decoration. |

### First comparison and decision

1. Record an unchanged Buggy run from the patio bridge approach into shade,
   then a market produce turn under strip lights. Match lens, speed, car paint,
   lighting and camera path for each comparison. Use one original and one
   modified version of the same corner, not different scenes as before/after.
2. Compare **A** current Full Ink, **B** the same view with role-based contours,
   quieter paving and club graphics, **C** B plus one glint or one landing effect.
   Change only one effect between subsequent clips. Repeat in Clean 3D and Ink Lite
   to catch broken materials. Check a generated track against its scene counterpart.
3. In solo and four-way split-screen, check the moving silhouette, turn opening,
   pickup and hazard identities, shadow readability, color-independent cues, HUD,
   camera and VFX reduction controls. Watch for line shimmer, texture crawl and
   merged blacks. Test at speed rather than judging a zoomed still.
4. Compare frame times, draw calls, material counts, extra cameras, overdraw and
   allocations on desktop and WebGL. Record platform, resolution, view count and
   quality settings. Prefer a cheaper fallback to losing a race cue.
5. Save captures and a short decision: **keep / revise / drop**, what changed,
   where it applies and what it costs. Keep the profile reversible. Do not
   modify handling, track collision, race authority or existing portraits as
   part of an art experiment.
