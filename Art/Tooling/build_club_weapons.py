"""Build the editable club pickup mesh library, Unity FBX export and HUD icons.

Run with Blender --background --factory-startup --python Art/Tooling/build_club_weapons.py.
Parts use Unity's local axes in the design coordinates below, with +Z forward.
"""

import math
import sys
from pathlib import Path

from mathutils import Euler, Vector

import bpy

ROOT = Path(__file__).resolve().parents[2]

bpy.ops.wm.read_factory_settings(use_empty=True)
palette = {}
for name, rgb in {
    "Amber plastic": (1.0, .31, .025),
    "Warm foil": (1.0, .88, .57),
    "Rocket red": (.80, .028, .007),
    "Guide wood": (.58, .27, .075),
    "Satin nickel": (.68, .78, .86),
    "Violet plastic": (.62, .15, .92),
    "Blackberry oil": (.084, .028, .13),
    "Teal spinner plastic": (.045, .64, .55),
    "Blue battery wrap": (.055, .33, .93),
    "Lime charge print": (.70, 1, .16),
    "Watermelon foam": (1, .20, .37),
    "Peach foam stripe": (1, .70, .44),
}.items():
    material = bpy.data.materials.new(name)
    material.diffuse_color = (*rgb, 1.0)
    palette[name] = material


def mesh(name, vertices, faces, material, bevel=0):
    data = bpy.data.meshes.new(name)
    data.from_pydata([(x, -z, y) for x, y, z in vertices], [], faces)
    data.update()
    obj = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(obj)
    data.materials.append(palette[material])
    if bevel:
        edge = obj.modifiers.new("Molded edges", "BEVEL")
        edge.width = bevel
        edge.segments = 2
        normal = obj.modifiers.new("Weighted face normals", "WEIGHTED_NORMAL")
        normal.keep_sharp = True
    return obj


def profile(name, points, depth, material, bevel=0, upright=False):
    area = sum(x1 * z2 - x2 * z1 for (x1, z1), (x2, z2) in zip(points, points[1:] + points[:1]))
    if area < 0:
        points = points[::-1]
    n = len(points)
    vertices = [(x, h, z) for h in (-depth / 2, depth / 2) for x, z in points]
    if upright:
        vertices = [(x, z, -h) for x, h, z in vertices]
    faces = [tuple(range(n)), tuple(range(2 * n - 1, n - 1, -1))]
    faces.extend((i, i + n, (i + 1) % n + n, (i + 1) % n) for i in range(n))
    return mesh(name, vertices, faces, material, bevel)


def lathe(name, rings, material, rocket=False, sides=32):
    vertices = []
    for height, rx, rz in rings:
        for i in range(sides):
            angle = i * math.tau / sides
            x, z = rx * math.cos(angle), rz * math.sin(angle)
            vertices.append((x, -z, height) if rocket else (x, height, z))
    faces = [tuple(range(sides))]
    for row in range(len(rings) - 1):
        for i in range(sides):
            j, k = row * sides + i, row * sides + (i + 1) % sides
            faces.append((j, j + sides, k + sides, k))
    faces.append(tuple(reversed(range(len(vertices) - sides, len(vertices)))))
    obj = mesh(name, vertices, faces, material)
    for face in obj.data.polygons[1:-1]:
        face.use_smooth = True
    return obj


def rounded_box(name, center, size, material, bevel):
    x, y, z = center
    w, h, d = (v / 2 for v in size)
    points = [(x-w, z-d), (x+w, z-d), (x+w, z+d), (x-w, z+d)]
    obj = profile(name, points, h * 2, material, bevel)
    for vertex in obj.data.vertices:
        vertex.co.z += y
    return obj


def curve_tube(name, controls, material):
    vertices, faces = [], []
    sides = 12
    for i, (point, radius) in enumerate(controls):
        tangent = Vector(controls[min(i + 1, len(controls) - 1)][0]) - Vector(controls[max(0, i - 1)][0])
        normal = tangent.normalized().cross(Vector((0, 0, 1)))
        for j in range(sides):
            theta = j * math.tau / sides
            vertices.append(Vector(point) + radius * (math.cos(theta) * normal + Vector((0, 0, math.sin(theta)))))
    faces.append(tuple(range(sides)))
    for row in range(len(controls) - 1):
        for i in range(sides):
            j, k = row * sides + i, row * sides + (i + 1) % sides
            faces.append((j, j + sides, k + sides, k))
    faces.append(tuple(reversed(range(len(vertices) - sides, len(vertices)))))
    obj = mesh(name, vertices, faces, material)
    for face in obj.data.polygons[1:-1]:
        face.use_smooth = True
    return obj


def lettering(name, value, size, mapping, material):
    face = bpy.data.curves.new(name, "FONT")
    face.body = value
    face.align_x = "CENTER"
    face.align_y = "CENTER"
    face.size = size
    face.space_character = 1.05
    face.extrude = .0012
    obj = bpy.data.objects.new(name, face)
    bpy.context.collection.objects.link(obj)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.convert(target="MESH")
    obj = bpy.context.object
    for vertex in obj.data.vertices:
        vertex.co = mapping(*vertex.co)
    obj.data.materials.append(palette[material])
    return obj


def assemble(name, components):
    bpy.ops.object.select_all(action="DESELECT")
    for obj in components:
        bpy.context.view_layer.objects.active = obj
        obj.select_set(True)
        for modifier in list(obj.modifiers):
            bpy.ops.object.modifier_apply(modifier=modifier.name)
    bpy.context.view_layer.objects.active = components[0]
    bpy.ops.object.join()
    obj = bpy.context.object
    obj.name = obj.data.name = name
    return obj


amber, foil, red, wood, nickel, violet, ink, teal, blue, lime, pink, peach = palette
# Paper-wrapped club firework. The long, off-center wooden guide gives it a clear silhouette.
lathe("RocketWrapper", [(-.39, .185, .185), (-.375, .213, .213), (.30, .213, .213),
                        (.321, .197, .197)], foil, rocket=True)
assemble("RocketCap", [
    lathe("Rolled red nose", [(.265, .204, .204), (.277, .237, .237), (.323, .237, .237),
                              (.343, .220, .220), (.61, .048, .048), (.640, .014, .014)],
          red, rocket=True),
    lathe("Red cuff", [(-.387, .188, .188), (-.37, .216, .216), (-.264, .216, .216),
                       (-.257, .212, .212)], red, rocket=True),
    lathe("Paper ribbon", [(.136, .213, .213), (.14, .216, .216), (.166, .216, .216),
                           (.170, .213, .213)], red, rocket=True),
])
rounded_box("RocketStick", (.11, -.144, -.733), (.077, .060, 1.02), wood, .017)
rocket_label = []
for angle in (0, math.pi):
    def map_rocket_label(x, y, z):
        height = math.sqrt(.215**2 - y**2) + z
        return (y * math.cos(angle) + height * math.sin(angle), -x + .035,
                height * math.cos(angle) - y * math.sin(angle))
    rocket_label.append(lettering("CLUB printed on wrapper", "CLUB", .126, map_rocket_label, ink))
assemble("RocketPrint", rocket_label)

def star(name, size, material, upright=False):
    return profile(name, [((size if i % 2 == 0 else size * .40) * math.cos(i * math.tau / 10),
                           (size if i % 2 == 0 else size * .40) * math.sin(i * math.tau / 10))
                          for i in range(10)], size * .20, material, size * .025, upright=upright)

star("FireworkEmber", .48, amber, upright=True)
profile("FireworkStreamer", [(-.13, -.50), (.03, -.31), (.06, -.04), (.31, .21), (.49, .49),
                             (.26, .35), (-.11, .12), (-.25, -.22), (-.07, -.10)],
        .18, amber, .01)
profile("FireworkBurst", [(-.48, -.40), (-.15, -.26), (-.16, .08), (.04, -.09),
                         (.37, .50), (.31, .12), (.48, .16), (.18, -.19), (.11, -.45),
                         (-.06, -.32)], .19, amber, .014)

# A squat stamped reservoir, offset pump housing, curved nickel spout and raised shop lettering.
assemble("OilCanBody", [
    lathe("Oval reservoir", [(-.344, .277, .195), (-.331, .326, .226), (-.282, .351, .244),
                            (.09, .345, .239), (.161, .306, .211), (.194, .213, .139)], violet),
    lathe("Pump housing", [(.148, .124, .09), (.188, .138, .096), (.243, .119, .088),
                           (.296, .097, .072)], violet),
])
can_trim = [
    lathe("Crimped foot", [(-.327, .329, .229), (-.31, .354, .25), (-.286, .357, .252),
                          (-.273, .351, .245)], nickel),
    lathe("Textured screw collar", [(.252, .117, .091), (.269, .126, .094), (.322, .126, .094),
                                 (.340, .085, .067)], nickel, sides=16),
    curve_tube("Swept spout", [
        ((.013, .31, 0), .055), ((.061, .37, 0), .052), ((.145, .451, 0), .045),
        ((.259, .534, 0), .037), ((.37, .576, 0), .030), ((.461, .575, 0), .027),
        ((.526, .555, 0), .030),
    ], nickel),
    curve_tube("Thumb lever loop", [
        ((-.095, .211, 0), .035), ((-.200, .292, 0), .035), ((-.283, .300, 0), .033),
        ((-.395, .240, 0), .035), ((-.430, .135, 0), .036), ((-.417, .002, 0), .035),
        ((-.357, -.065, 0), .033), ((-.308, -.076, 0), .034),
    ], nickel),
]
for side in (-1, 1):
    def map_can_label(x, y, z):
        surface = .244 * math.sqrt(1 - (x / .350)**2) + .009
        return (-side * x, side * (surface + z), y - .114)
    can_trim.append(lettering("PIT OIL stencil", "PIT OIL", .118, map_can_label, nickel))
assemble("OilCanTrim", can_trim)

points = []
for i in range(48):
    theta = i * math.tau / 48
    radius = .445 + .025 * math.sin(theta * 3 + .4) + .023 * math.cos(theta * 7 - .8)
    points.append((radius * math.cos(theta), radius * math.sin(theta)))
profile("OilPool", points, .72, ink, .014)

vertices, faces = [], []
for n in range(12):
    start = len(vertices)
    for i in range(4):
        theta = (n + .14 + i * .24) * math.tau / 12
        for radius in (.446, .5):
            vertices.append((radius * math.cos(theta), .16, radius * math.sin(theta)))
    for i in range(start, start + 6, 2):
        faces.append((i, i + 2, i + 3, i + 1))
# Narrow liquid reflections share the stencil renderer.
for offset, shift, width in ((.06, -.20, .015), (.13, -.17, .009)):
    start = len(vertices)
    for i in range(8):
        t = i / 7
        x = offset + t * .22
        z = shift - .105 * math.sin(t * 1.54)
        half_width = width * math.sin(math.pi * t) + .001
        vertices.extend(((x, .16, z - half_width), (x, .16, z + half_width)))
    for i in range(start, start + 14, 2):
        faces.append((i, i + 1, i + 3, i + 2))
mesh("OilCaution", vertices, faces, violet)

lathe("OilDroplet", [(-.48, .14, .14), (-.41, .28, .28), (-.26, .39, .39),
                     (-.04, .41, .41), (.15, .28, .28), (.32, .13, .13), (.49, .018, .018)],
      violet, sides=24)
profile("OilSplash", [(-.5, -.15), (-.22, -.37), (.31, -.3), (.5, -.05),
                       (.38, .24), (.19, .1), (.02, .4), (-.14, .16),
                       (-.32, .35), (-.28, .05)], .43, violet, .05)

# Molded three-lobe spinner, with press-fit steel weights and grippy thumb caps.
spinner_edge = []
for i in range(144):
    angle = math.tau * i / 144
    radius = .337 + .122 * math.cos(3 * angle) - .008 * math.cos(6 * angle)
    spinner_edge.append((radius * math.cos(angle), radius * math.sin(angle)))
profile("SpinnerBody", spinner_edge, .147, teal, .023)

weights, seals, marks = [], [], []
for i in range(3):
    angle = i * math.tau / 3
    x, z = .307 * math.cos(angle), .307 * math.sin(angle)
    for side in (-1, 1):
        weight = lathe("Steel rim", [(.055, .115, .115), (.071, .119, .119),
                                    (.087, .111, .111), (.091, .097, .097)], nickel, sides=28)
        seal = lathe("Recessed bearing seal", [(.055, .083, .083), (.093, .083, .083),
                                              (.095, .068, .068)], ink, sides=24)
        for obj in (weight, seal):
            for v in obj.data.vertices:
                v.co.x += x
                v.co.y -= z
                v.co.z *= side
            if side == -1:
                obj.data.flip_normals()
        weights.append(weight)
        seals.append(seal)
        mark = profile("Pad-printed dash", [(.113, -.024), (.173, -.024), (.189, -.008),
                                            (.129, -.008)], .003, foil)
        for v in mark.data.vertices:
            vx, vz = v.co.x, -v.co.y
            v.co.x = vx * math.cos(angle) - vz * math.sin(angle)
            v.co.y = -(vx * math.sin(angle) + vz * math.cos(angle))
            v.co.z = side * .076 + v.co.z
        marks.append(mark)

seals.append(lathe("Thumb grip rims", [(-.106, .09, .09), (-.097, .112, .112),
                                       (.097, .112, .112), (.106, .09, .09)], ink))
marks.append(lathe("Concave thumb caps", [(-.121, .071, .071), (-.115, .087, .087),
                                          (-.104, .091, .091), (.104, .091, .091),
                                          (.115, .087, .087), (.121, .071, .071)], foil, sides=24))
# The shallow stamping is modeled so the icon and Full Ink prop share the same details.
seals.append(lettering("Club monogram", "RC", .082, lambda x, y, z: (x, y, .122 + z), ink))
assemble("SpinnerWeights", weights)
assemble("SpinnerSeals", seals)
assemble("SpinnerCaps", marks)
profile("RicochetChip", [(-.38, -.36), (-.16, -.37), (.28, .52), (.08, .22),
                        (.15, .48), (-.03, .36)], .13, teal, .012)

# A single sealed parts box marks every pickup site.
crate = [(-.37, -.5), (.37, -.5), (.5, -.37), (.5, .37),
         (.37, .5), (-.37, .5), (-.5, .37), (-.5, -.37)]
assemble("PickupShell", [
    profile("Crate body", crate, .78, amber, .045),
    rounded_box("Raised lid", (0, .403, 0), (.92, .09, .92), amber, .05),
])
questions = []
for side in (-1, 1):
    questions.append(lettering("Crate mark", "?", .65,
        lambda x, y, z: (-side * x, side * (.506 + z), y), ink))
    questions.append(lettering("Crate side mark", "?", .65,
        lambda x, y, z: (side * (.506 + z), side * x, y), ink))
questions.append(lettering("Crate lid mark", "?", .72,
    lambda x, y, z: (x, y, .453 + z), ink))
assemble("PickupQuestion", questions)

# A twin-cell RC pack, shrink-wrap ribs, a capped plug and a big charge stencil.
pack = [rounded_box("Shrink-wrapped cells", (0, 0, 0), (.54, .25, .62), blue, .081)]
for x in (-.115, .115):
    cell = lathe("Cell end under wrap", [(.245, .123, .112), (.302, .123, .112),
                                        (.329, .102, .093)], blue, rocket=True, sides=24)
    for vertex in cell.data.vertices:
        vertex.co.x += x
    pack.append(cell)
assemble("BatteryBody", pack)
assemble("BatteryTrim", [
    rounded_box("Front wrap rib", (0, 0, .225), (.552, .266, .062), ink, .026),
    rounded_box("Rear wrap rib", (0, 0, -.216), (.552, .266, .068), ink, .026),
    rounded_box("Power plug neck", (.08, .012, -.328), (.093, .096, .12), ink, .020),
    rounded_box("Capped power plug", (.09, .010, -.415), (.174, .134, .156), ink, .026),
    rounded_box("Cap pull tab", (.09, .079, -.429), (.107, .034, .072), ink, .012),
])
bolt = [(-.112, -.16), (-.011, .013), (-.067, .013), (.059, .16),
        (.025, .050), (.094, .050), (-.024, -.16), (-.010, -.058)]
charge = profile("Charge bolt stencil", bolt, .005, lime, .001)
for vertex in charge.data.vertices:
    vertex.co.x -= .085
    vertex.co.z += .127
charge_marks = [charge, rounded_box("Plug cap pinstripe", (.09, .079, -.472),
                                    (.115, .009, .016), lime, .003)]
for i in range(3):
    charge_marks.append(rounded_box("Charge meter bar", (.089 + .046 * i, .127, .008),
                                    (.033, .005, .078 + .056 * i), lime, .002))
assemble("BatteryMark", charge_marks)
profile("BatterySpark", [(-.12, -.53), (.157, -.177), (.040, -.170), (.209, .12),
                         (.114, .089), (.282, .53), (-.078, .193), (.028, .173),
                         (-.237, -.123), (-.111, -.143)], .063, lime, .009)

# A bent foam noodle with a round cross section and compressed join bands.
def foam_ring(name, material, start, stop, segments, closed=False, extra_radius=0):
    vertices, faces = [], []
    sides = 16
    rows = segments if closed else segments + 1
    for row in range(rows):
        angle = start + (stop - start) * row / segments
        sin_angle, cos_angle = math.sin(angle), math.cos(angle)
        radius = .157 + .008 * math.cos(4 * angle + .2) + extra_radius
        for i in range(sides):
            section = i * math.tau / sides
            shoulder = radius * (math.cos(section) + .021 * math.cos(6 * section))
            height = radius * .89 * math.sin(section) + .023 * math.sin(2 * angle + .45)
            vertices.append(((.81 + shoulder) * cos_angle, height, (.88 + shoulder) * sin_angle))
    for row in range(segments):
        for i in range(sides):
            j, k = row * sides + i, row * sides + (i + 1) % sides
            faces.append((j, k, (k + sides) % len(vertices), (j + sides) % len(vertices)))
    if not closed:
        faces.extend((tuple(reversed(range(sides))), tuple(range(len(vertices) - sides, len(vertices)))))
    obj = mesh(name, vertices, faces, material)
    for face in obj.data.polygons[:segments * sides]:
        face.use_smooth = True
    return obj


foam_ring("NoodleBody", pink, 0, math.tau, 96, closed=True)
assemble("NoodleTrim", [
    foam_ring("Foam join collar", peach, angle - width, angle + width, 6,
              extra_radius=extra_radius)
    for angle, width, extra_radius in ((-2.02, .102, .012), (-1.73, .075, .010),
                                       (.39, .095, .010), (2.20, .085, .010))
])
profile("NoodleFleck", [(-.30, -.29), (.04, -.35), (.26, -.18), (.23, .12),
                        (.06, .31), (-.09, .23), (-.34, -.03)], .29, pink, .083)

# The familiar crate silhouette has a warped lid and a shallow trapdoor seam.
lid_rotation = Euler((math.radians(5), math.radians(-4), math.radians(7))).to_matrix()
lid_center = Vector((.021, .018, .416))
lid = rounded_box("Bent decoy lid", (0, 0, 0), (.91, .076, .91), amber, .043)
lid_question = lettering("Decoy lid mark", "?", .72, lambda x, y, z: (x, y, .049 + z), ink)
for obj in (lid, lid_question):
    for vertex in obj.data.vertices:
        vertex.co = lid_rotation @ vertex.co + lid_center
assemble("DecoyShell", [profile("Decoy carton", crate, .745, amber, .045), lid])
decoy_marks = [lid_question]
for side in (-1, 1):
    decoy_marks.append(lettering("Decoy front mark", "?", .65,
        lambda x, y, z: (-side * x, side * (.519 + z), y), ink))
    decoy_marks.append(lettering("Decoy side mark", "?", .65,
        lambda x, y, z: (side * (.519 + z), side * x, y), ink))
assemble("DecoyQuestion", decoy_marks)
scrap = profile("CardboardScrap", [(-.43, -.32), (-.12, -.30), (.15, -.42), (.45, -.112),
                                   (.30, .15), (.39, .32), (.14, .29), (-.15, .43),
                                   (-.19, .22), (-.37, .29)], .044, wood, .008)
for vertex in scrap.data.vertices:
    vertex.co.z += .46 * max(0, vertex.co.x + .23 * vertex.co.y)

# Export around each part's neutral pivot before laying out the source for inspection.
export = ROOT / "Assets/Resources/WeaponArt/ClubWeapons.fbx"
export.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.export_scene.fbx(filepath=str(export), object_types={"MESH"},
                         axis_forward="-Z", axis_up="Y", bake_space_transform=True,
                         use_triangles=True, add_leaf_bones=False, path_mode="STRIP")

scene = bpy.context.scene
effect_locations = {
    "BatterySpark": (4.4, -6.35, .11),
    "NoodleFleck": (5.5, -6.35, .20),
    "CardboardScrap": (6.6, -6.35, .11),
}
for i, obj in enumerate(scene.objects):
    if obj.name.startswith("Rocket"):
        obj.location = (-1.4, 0, .22)
    elif obj.name.startswith("OilCan"):
        obj.location = (1.4, 0, .37)
    elif obj.name.startswith("Pickup"):
        obj.location = (0, 0, .42)
    elif obj.name.startswith("Spinner"):
        obj.location = (2.6, 0, .18)
    elif obj.name in effect_locations:
        obj.location = effect_locations[obj.name]
    elif obj.name.startswith("Battery"):
        obj.location = (4.4, 0, .18)
    elif obj.name.startswith("Noodle"):
        obj.location = (5.5, -2.45, .20)
    elif obj.name.startswith("Decoy"):
        obj.location = (5.5, -4.52, .43)
    else:
        obj.location = (-3.1 + 1.12 * (i % 6), -2.6 - 1.22 * (i // 6), .10)
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type == "VIEW_3D":
            space = area.spaces.active
            space.shading.color_type = "MATERIAL"
            space.region_3d.view_location = (1.4, -2.5, .2)
            space.region_3d.view_distance = 11
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT / "Art/Source/ClubWeapons.blend"))

# Keep HUD silhouettes in sync with the Blender props.
scene.render.engine = "BLENDER_WORKBENCH"
scene.render.film_transparent = True
scene.render.image_settings.file_format = "PNG"
scene.render.image_settings.color_mode = "RGBA"
scene.render.resolution_x = scene.render.resolution_y = 160
scene.render.resolution_percentage = 100
shading = scene.display.shading
shading.color_type = "MATERIAL"
shading.show_object_outline = True
shading.show_cavity = True
shading.cavity_type = "BOTH"
camera_data = bpy.data.cameras.new("Pickup icon")
camera_data.type = "ORTHO"
camera = bpy.data.objects.new("Pickup icon", camera_data)
scene.collection.objects.link(camera)
scene.camera = camera

requested_icons = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
for name, prefix, center, position, size, roll in (
    ("FireworkIcon", "Rocket", (-1.4, .30, .22), (-.45, 0, 3), 2.24, -52),
    ("OilCanIcon", "OilCan", (1.45, 0, .50), (0, 3, 1.04), 1.28, 0),
    ("SpinnerIcon", "Spinner", (2.6, 0, .18), (0, -.68, 3), 1.08, -15),
    ("BatteryIcon", "Battery", (4.4, .05, .19), (.55, 1.40, 2.75), .94, -24),
    ("PoolNoodleIcon", "Noodle", (5.5, -2.45, .20), (.3, -1.45, 2.65), 2.43, 0),
    ("DecoyBoxIcon", "Decoy", (5.5, -4.52, .48), (1.8, -2.9, 2.47), 1.60, 0),
):
    if requested_icons and name not in requested_icons:
        continue
    for obj in scene.objects:
        if obj.type == "MESH":
            obj.hide_render = not obj.name.startswith(prefix) or obj.name in effect_locations
    camera.location = Vector(center) + Vector(position)
    camera.rotation_euler = (Vector(center) - camera.location).to_track_quat("-Z", "Y").to_euler()
    camera.rotation_euler.rotate_axis("Z", math.radians(roll))
    camera_data.ortho_scale = size
    scene.render.filepath = str(export.parent / f"{name}.png")
    bpy.ops.render.render(write_still=True)
