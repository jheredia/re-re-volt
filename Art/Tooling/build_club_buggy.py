"""Build the concept buggy in Blender and export its mesh groups for Unity.

Run Blender in background mode with --python build_club_buggy.py --
followed by the .blend and .json output paths.
"""
import json
import math
import sys
from collections import defaultdict
from pathlib import Path

import bpy
from mathutils import Vector

PARTS = defaultdict(list)
PALETTE = {
    "Body": (0.76, 0.19, 0.038),
    "Body_BuggyCockpit": (0.76, 0.19, 0.038),
    "Body_BuggyWing": (0.76, 0.19, 0.038),
    "Detail_BuggyGlass": (0.023, 0.049, 0.063),
    "Detail_BuggyChassis": (0.032, 0.034, 0.038),
    "Detail_BuggyMetal": (0.28, 0.31, 0.32),
    "Detail_BuggyShockSprings": (0.65, 0.32, 0.052),
    "Detail_ReceiverWhip": (0.17, 0.20, 0.18),
    "Detail_BuggyLivery": (0.84, 0.86, 0.77),
    "Tire": (0.033, 0.036, 0.041),
    "WheelHub": (0.14, 0.16, 0.17),
}


def blender_point(point):
    x, y, z = point
    return x, -z, y


def unity_point(point):
    return [round(point.x, 6), round(point.z, 6), round(-point.y, 6)]


def mesh_part(group, label, vertices, faces, bevel=0.0, smooth=False):
    mesh = bpy.data.meshes.new(label)
    mesh.from_pydata([blender_point(point) for point in vertices], [], faces)
    mesh.update()
    obj = bpy.data.objects.new(label, mesh)
    bpy.context.collection.objects.link(obj)
    for face in mesh.polygons:
        face.use_smooth = smooth
    if bevel:
        edge = obj.modifiers.new("Manufactured edge radius", 'BEVEL')
        edge.width = bevel
        edge.segments = 2
        edge.harden_normals = True
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier=edge.name)
    PARTS[group].append(obj)
    return obj


def shell(group, label, stations, bevel):
    vertices = []
    for z, width, bottom, shoulder, crown in stations:
        vertices.extend([
            (-width * .74, bottom, z), (-width, bottom + .038, z),
            (-width, shoulder, z), (-width * .62, crown, z),
            (width * .62, crown, z), (width, shoulder, z),
            (width, bottom + .038, z), (width * .74, bottom, z),
        ])
    # Ring winding faces toward the front. The back cap uses the reverse winding.
    faces = [tuple(range(7, -1, -1))]
    for start in range(0, len(vertices) - 8, 8):
        for index in range(8):
            a, b = start + index, start + (index + 1) % 8
            faces.append((a, b, b + 8, a + 8))
    faces.append(tuple(range(len(vertices) - 8, len(vertices))))
    return mesh_part(group, label, vertices, faces, bevel)


def tube(group, label, points, radius, sections=9):
    vertices = []
    for index, point in enumerate(points):
        center = Vector(point)
        axis = (Vector(points[min(index + 1, len(points) - 1)]) -
                Vector(points[max(index - 1, 0)])).normalized()
        reference = Vector((0, 1, 0)) if abs(axis.y) < .9 else Vector((1, 0, 0))
        side = axis.cross(reference).normalized()
        up = axis.cross(side)
        for spoke in range(sections):
            angle = 2 * math.pi * spoke / sections
            vertices.append(center + radius * (side * math.cos(angle) + up * math.sin(angle)))
    faces = [tuple(range(sections - 1, -1, -1))]
    for start in range(0, len(vertices) - sections, sections):
        for index in range(sections):
            a, b = start + index, start + (index + 1) % sections
            faces.append((a, b, b + sections, a + sections))
    faces.append(tuple(range(len(vertices) - sections, len(vertices))))
    mesh_part(group, label, vertices, faces, smooth=True)


def lathe(group, label, profile, segments):
    vertices = [(x, r * math.cos(i * math.tau / segments), r * math.sin(i * math.tau / segments))
                for x, r in profile for i in range(segments)]
    faces = []
    start_count = (len(profile) - 1) * segments
    for start in range(0, start_count, segments):
        for step in range(segments):
            a, b = start + step, start + (step + 1) % segments
            faces.append((a, b, b + segments, a + segments))
    mesh_part(group, label, vertices, faces, smooth=True)


def tire_tread():
    vertices, faces = [], []
    for row, center_x in enumerate((-.064, 0., .064)):
        for block in range(20):
            angle = (block + .43 * (row % 2)) * math.tau / 20
            start = len(vertices)
            tilt = .043 * (1 if row == 0 else -1)
            for radius, width, arc in ((.230, .027, .124), (.251, .023, .102)):
                for x, delta in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                    step = angle + delta * arc + x * tilt
                    vertices.append((center_x + x * width, math.cos(step) * radius, math.sin(step) * radius))
            faces.extend(tuple(start + i for i in face) for face in (
                (0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4),
                (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)))
    mesh_part("Tire", "Staggered dirt lugs", vertices, faces)


def create_buggy():
    shell("Body", "Molded polycarbonate shell", [
        (-.71, .26, -.105, .026, .072), (-.52, .38, -.102, .125, .157),
        (-.19, .415, -.097, .137, .174), (.19, .365, -.103, .112, .155),
        (.49, .285, -.091, .083, .124), (.73, .221, -.078, .042, .083),
    ], .032)
    shell("Body_BuggyCockpit", "Cab shell and painted roof", [
        (-.42, .236, .113, .153, .192), (-.265, .263, .127, .278, .373),
        (.045, .255, .13, .267, .368), (.27, .225, .116, .157, .195),
    ], .025)
    shell("Body_BuggyWing", "Rear aerofoil", [
        (-1.012, .46, .317, .35, .356), (-.885, .46, .29, .327, .337),
        (-.745, .45, .274, .304, .312),
    ], .011)
    for side in (-1, 1):
        shell("Body_BuggyWing", f"Wing endplate {side}", [
            (-.99, .019, .278, .399, .402), (-.78, .019, .272, .372, .377),
        ], .008).location.x = side * .445
        mesh_part("Detail_BuggyGlass", f"Side window {side}", [
            (side*.258,.181,.169), (side*.263,.181,-.302),
            (side*.207,.307,-.232), (side*.197,.302,.037),
        ], [(0, 1, 2, 3), (3, 2, 1, 0)])
        tube("Detail_BuggyChassis", f"Wing mount {side}", [
            (side * .25, .068, -.61), (side * .31, .264, -.81), (side*.31,.295,-.87),
        ], .026)
    mesh_part("Detail_BuggyGlass", "Raked windshield", [
        (-.161,.323,.103), (.161,.323,.103), (.187,.207,.25), (-.187,.207,.25),
        (-.156,.320,.101), (.156,.320,.101), (.181,.204,.246), (-.181,.204,.246),
    ], [(0,1,2,3),(7,6,5,4),(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0)], .008)

    shell("Detail_BuggyChassis", "Composite skid plate", [
        (-.91, .34, -.154, -.111, -.108), (-.52, .40, -.169, -.120, -.109),
        (.56, .35, -.151, -.116, -.104), (.89, .31, -.085, -.057, -.049),
    ], .019)
    for side in (-1, 1):
        for axle in (-.55, .55):
            outer = Vector((side*.54, -.14, axle))
            inner = Vector((side*.30, .225, axle - .045))
            for offset in (-.123, .123):
                tube("Detail_BuggyChassis", f"Wishbone {side} {axle} {offset}", [
                    (side*.24,-.102,axle+offset), (side*.538,-.139,axle),
                ], .025)
            tube("Detail_BuggyMetal", f"Damper piston {side} {axle}", [outer, inner], .019)
            axis = (inner - outer).normalized()
            lateral = axis.cross(Vector((0, 0, 1))).normalized()
            cross = axis.cross(lateral)
            coil = []
            for step in range(40):
                t = step / 39
                angle = math.tau * 5.5 * t
                coil.append(outer.lerp(inner, .16 + .67*t) +
                            .041 * (lateral*math.cos(angle) + cross*math.sin(angle)))
            tube("Detail_BuggyShockSprings", f"Coil spring {side} {axle}", coil, .007, 5)
    tube("Detail_ReceiverWhip", "Curved receiver antenna", [
        (.185,.268,-.27), (.191,.401,-.295), (.203,.535,-.318), (.225,.634,-.367),
    ], .007, 6)

    for x in (-.090, .090):
        verts = [(x + side*w,y,z) for z,y,w in ((-.22,.375,.034),(.029,.370,.034),(.084,.349,.027))
                 for side in (-1,1)]
        mesh_part("Detail_BuggyLivery", f"Roof stripe {x}", verts,
                  [(1,0,2,3),(3,2,4,5)])
    for x in (-.092, .092):
        verts = [(x + side*w,y,z) for z,y,w in ((.30,.151,.024),(.48,.128,.028),(.66,.101,.026))
                 for side in (-1,1)]
        mesh_part("Detail_BuggyLivery", f"Nose stripe {x}", verts,
                  [(1,0,2,3),(3,2,4,5)])

def create_wheels():
    lathe("Tire", "Rounded rubber carcass", [
        (-.104,.116), (-.109,.169), (-.102,.204), (-.079,.235), (-.028,.240),
        (.028,.240), (.079,.235), (.102,.204), (.109,.169), (.104,.116), (-.104,.116),
    ], 24)
    tire_tread()
    lathe("WheelHub", "Recessed alloy rim", [
        (-.115,.020), (-.12,.04), (-.100,.083), (-.109,.112), (-.12,.133),
        (-.107,.148), (.107,.148), (.12,.133), (.109,.112), (.100,.083), (.12,.04), (.115,.020),
    ], 20)
    for side in (-1, 1):
        for spoke in range(6):
            angle = spoke * math.tau / 6
            y, z = math.cos(angle), math.sin(angle)
            tube("WheelHub", f"Raised spoke {side} {spoke}", [
                (.123*side, .037*y, .037*z), (.111*side, .086*y, .086*z),
                (.115*side, .127*y, .127*z),
            ], .010, 5)


def join_and_export():
    output = []
    for group, objects in PARTS.items():
        bpy.ops.object.select_all(action='DESELECT')
        for obj in objects:
            obj.select_set(True)
        combined = objects[0]
        bpy.context.view_layer.objects.active = combined
        if len(objects) > 1:
            bpy.ops.object.join()
        combined.name = group
        combined.data.name = group
        material = bpy.data.materials.new(group)
        material.diffuse_color = (*PALETTE[group], 1.0)
        combined.data.materials.clear()
        combined.data.materials.append(material)

        # Recalculate closed surfaces, preserve authored normals on flat livery patches.
        if group != "Detail_BuggyLivery":
            bpy.ops.object.mode_set(mode='EDIT')
            bpy.ops.mesh.select_all(action='SELECT')
            bpy.ops.mesh.normals_make_consistent(inside=False)
            bpy.ops.object.mode_set(mode='OBJECT')
        mesh = combined.data
        mesh.calc_loop_triangles()
        positions, normals, indices = [], [], []
        vertices = {}
        for tri in mesh.loop_triangles:
            for corner in tri.loops:
                loop = mesh.loops[corner]
                normal = unity_point(mesh.corner_normals[corner].vector)
                key = (loop.vertex_index, *normal)
                if key not in vertices:
                    vertices[key] = len(positions) // 3
                    positions.extend(unity_point(combined.matrix_world @ mesh.vertices[loop.vertex_index].co))
                    normals.extend(normal)
                indices.append(vertices[key])
        r, g, b = PALETTE[group]
        output.append(dict(name=group, positions=positions, normals=normals, triangles=indices,
                           color=dict(r=r, g=g, b=b, a=1),
                           tintWithDriver=group.startswith("Body")))
    bpy.ops.object.select_all(action='DESELECT')
    return {"meshes": output}


def export_model(folder, build, blend_path, mesh_path):
    PARTS.clear()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version = 0
    build()
    create_wheels()
    dump = join_and_export()
    dump["folder"] = folder
    # Keep the authored source recognizable when opening the file in Blender.
    wheels = bpy.data.objects.new("Wheel placement reference", None)
    bpy.context.collection.objects.link(wheels)
    wheels.empty_display_type = 'PLAIN_AXES'
    for x in (-.6, .6):
        for z in (-.55, .55):
            for name in ("Tire", "WheelHub"):
                master = bpy.data.objects[name]
                copy = master.copy()
                copy.name = f"{name} {x:+.2f} {z:+.2f}"
                copy.parent = wheels
                copy.location = blender_point((x, -.1, z))
                bpy.context.collection.objects.link(copy)
    for name in ("Tire", "WheelHub"):
        bpy.data.objects[name].hide_set(True)
    if folder != "ClubBuggy":
        dump["meshes"] = [mesh for mesh in dump["meshes"] if mesh["name"] not in ("Tire", "WheelHub")]
    bpy.ops.wm.save_as_mainfile(filepath=str(blend_path), compress=True)
    mesh_path.write_text(json.dumps(dump, separators=(",", ":")))
    print([(x["name"], len(x["triangles"]) // 3) for x in dump["meshes"]])


def main():
    blend_path, mesh_path = map(Path, sys.argv[sys.argv.index("--") + 1:])
    export_model("ClubBuggy", create_buggy, blend_path, mesh_path)


if __name__ == "__main__":
    main()
