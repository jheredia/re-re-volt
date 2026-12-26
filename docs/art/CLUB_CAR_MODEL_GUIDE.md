# After Hours RC car model guide

Build each car as a club member’s miniature RC machine. Give it a silhouette you can recognize from the low rear chase camera, a colored polycarbonate shell, and hardware that looks small enough to service with a screwdriver. Tire profiles, body clips, shock towers, receiver whips, grilles, and cooling modules establish the scale.

## The four reference cars

![Four Club RC cars from the rear three-quarter view, with Touring and Buggy above RC Truck and Drift](club-car-lineup.jpg)

The lineup uses the Blender source models. The game adds driver paint, Ink graphics, and moving hardware.

| Family | Number and fictional sponsor | What reads at racing speed |
| --- | --- | --- |
| Touring | **12 · Lampwick** | Rounded saloon, smooth low-profile tires, a short trunk lip, amber accents, and wide red brake lenses. [Blender source](../../Art/Source/ClubTouring.blend) |
| Buggy | **27 · Siltline** | Cab-forward shell, open wheels with knobby tread, raised rear wing, wound springs, a flexible receiver whip, and yellow-green accents. [Blender source](../../Art/Source/ClubBuggy.blend) |
| RC Truck | **58 · Bench Haul** | Upright cab, tall tires, flared wheel arches, a visible pickup bed and cooling module, turquoise accents, and red corner lenses. [Blender source](../../Art/Source/ClubRcTruck.blend) |
| Drift | **86 · Switchyard** | Low fastback, long hood, flared rear quarters, broad wing, and diagonal rose graphics. The shell stays more composed over bumps. [Blender source](../../Art/Source/ClubDrift.blend) |

Give a new family a different roofline, stance, and rear silhouette. Start with one distinctive shape and one or two visible mechanical details. Keep the same level of beveling, stylized material separation, tire construction, and livery hierarchy as the reference cars. Read the profile and the rear three-quarter view at split-screen size before adding smaller details.

## Shape, scale, and materials

- Build around the shared wheel centers, approximately **±0.60 X** and **±0.55 Z** in the Unity design coordinates. Wheel radius is about **0.25** before the visual scale. Match wheel arches and bumpers to the reference assets. The road-facing clearance matters as much as the silhouette.
- Use **+Z forward, +Y up, and +X right** in Unity. In Blender that maps to **−Y forward and +Z up**. Keep the same body origin as the reference source. The shipped model prefabs apply a uniform **0.5625** visual scale and a ground offset to align the stylized models with the shared chassis.
- Use broad paint areas, dark glazing, charcoal rubber, and muted anodized hardware. Let cutlines and narrow bevels carry highlights. Keep tread large enough to read as a profile without serrating the silhouette from a distance.
- Give each family a stable accent color and graphic shape. Leave a broad colorable shell area for driver identification. The shared art should still read if two drivers pick the same family and use different body colors.
- Use an original club number and fictional sponsor. Put the large number on the roof and rear panel or wing. Use the same number on the Ink side markings. Keep sponsor lettering secondary to the number and leave space around window seams, vents, fasteners, and rear lights.
- Check surfaces under warm rooftop or patio light, cool supermarket light, and forest shade. Preserve dark tires against the road and light numbers against the shell across those conditions. Reserve material gloss for paint, lenses, and hardware where it establishes the material.

## Mesh groups and Unity handoff

1. Start from the closest reference `.blend`. Keep the wheel placement references and assembled wheel previews for scale checks. Put the tire and hub in groups named `Tire` and `WheelHub`, centered at the axle origin so the runtime can spin them around **+X**.
2. Give exported objects a `club_mesh_group` property. Use `Body` and `Body_*` for driver-tinted shell panels. Use `Detail_*` for glazing, hardware, trim, fixed lettering, and lamp lenses. Meshes in a group share one material color. Give a moving part its own group and identify its hinge or shaft in the Blender source. Keep spring coils separate from towers and wishbones.
3. Export the editable `.blend` with [export_club_car.py](../../Art/Tooling/export_club_car.py). In Unity, use **Tools → RC Club → Import Club Car Meshes** to update the named mesh assets and `Parts.asset`. The importer accepts folders registered in [VehicleFamilyCatalog](../../Assets/Scripts/Vehicle/VehicleFamily.cs). Work on a scratch copy when using the procedural Blender generators to explore concepts. Use the tracked `.blend` files for production exports.
4. The generated model reads `Assets/Resources/VehicleArt/Club<Family>/Model.prefab` and its `Parts` definition. Match the names of the prefab children to the mesh groups. Retain the asset `.meta` files during updates so references stay stable. The importer also writes smoothed outline normals in the fourth UV channel.
5. The shared Ink atlas is generated by [build_club_paint.py](../../Art/Tooling/build_club_paint.py). Keep the row order aligned with `VehicleFamilyId` and the atlas sampling in [ReReVoltInkLit.shader](../../Assets/Shaders/ReReVoltInkLit.shader). The paint helper projects roof graphics from the top, side numbers outward from the doors, and rear graphics from the tail. Keep the main roof and rear numbers in the model so they read in Clean 3D as well.

## Movement and presentation ownership

The car root is controlled by the simulation or the accepted online pose. Put the shell and its hardware under `PresentationVisualPivot`. Put wheel renderers on the existing wheel paths, outside that pivot. That separation lets the body compress and lean while the wheels keep their contact positions. Author only the visual parts in the model. The common physics prefab supplies colliders, suspension, wheel travel, and handling.

- **Simulated wheels** take position and rotation from `WheelCollider.GetWorldPose`. The Buggy’s coils follow the measured wheel travel. Adjust how much a visual spring stretches without changing `WheelCollider.suspensionDistance` or spring settings.
- **Online wheels** estimate rolling speed and front steer from accepted linear and yaw velocity. Proxy spring compression and chassis pitch are cosmetic estimates. Reset movement on recovery and keep the network pose authoritative.
- **Secondary motion** should be small and damped. The Buggy whip bends from its seated base and settles after a landing. The Truck fan spins around its vertical shaft at a readable speed. Use [VehicleMechanicalDetails](../../Assets/Scripts/Vehicle/VehicleMechanicalDetails.cs) for moving parts and adapt the mesh pivots when their positions differ. Check that moving parts clear their housings at both extremes.
- **Brake lamps** use separate rear lenses, driven by applied braking on simulated cars. Keep lamps and their color out of the driver tint. Use accepted brake telemetry if a future model needs lamps on a remote peer.
- **Contact and surfaces** use shared support and surface samples. The contact patch fades as the wheels leave the road. Surface marks and dust belong to the shared presentation systems. Preserve the paint and glass property blocks when adding another effect.

## Model review before adding a family

- Compare a rear chase view, a side view, and the garage turntable against the reference cars. The silhouette, number, driver color, and main mechanical detail should read at solo and four-view sizes.
- Turn the wheels both ways, reverse, brake, ride a curb, land from a jump, and recover to the grid. Check tire clearance, coil travel, fan clearance, brake-lens color, and the shadow on banked road.
- Review Clean 3D and Full Ink. Switch families in the lobby and verify that the previous model’s moving parts disappear. Check Reduced and Off under Vehicle Motion. Compare a host view and a client view for stable wheel placement and a clean recovery.
