"""Export one editable Club car to ClubCarArtImport's mesh JSON format.

Run Blender with: --background <ClubFamily.blend> --python export_club_car.py -- <ClubFamily.json>
An object joins its named Unity mesh group through the club_mesh_group custom property.
Objects without that property (including the assembled wheel previews) stay in Blender.
"""

import json
import sys
from pathlib import Path

import bpy


def unity_vector(vector):
    return tuple(round(value, 6) for value in (vector.x, vector.z, -vector.y))


def export(source, output):
    groups = {}
    depsgraph = bpy.context.evaluated_depsgraph_get()
    for obj in sorted(bpy.context.scene.objects, key=lambda item: item.name):
        group = obj.get("club_mesh_group")
        if not group:
            continue

        evaluated = obj.evaluated_get(depsgraph)
        mesh = evaluated.to_mesh()
        try:
            material, = mesh.materials
            color = dict(zip("rgba", material.diffuse_color))
            part = groups.setdefault(group, dict(name=group, positions=[], normals=[], triangles=[],
                                                color=color, tintWithDriver=group.startswith("Body")))
            if part["color"] != color:
                raise ValueError(f"{group} contains conflicting material colors at {obj.name}")

            transform = evaluated.matrix_world
            normal_transform = transform.to_3x3().inverted().transposed()
            flip_winding = transform.to_3x3().determinant() < 0
            vertices = {}
            mesh.calc_loop_triangles()
            for triangle in mesh.loop_triangles:
                loops = tuple(triangle.loops)
                if flip_winding:
                    loops = (loops[0], loops[2], loops[1])
                for corner in loops:
                    vertex_index = mesh.loops[corner].vertex_index
                    normal = unity_vector((normal_transform @ mesh.corner_normals[corner].vector).normalized())
                    key = (vertex_index, normal)
                    if key not in vertices:
                        vertices[key] = len(part["positions"]) // 3
                        part["positions"].extend(unity_vector(transform @ mesh.vertices[vertex_index].co))
                        part["normals"].extend(normal)
                    part["triangles"].append(vertices[key])
        finally:
            evaluated.to_mesh_clear()

    if not groups or any(not mesh["triangles"] for mesh in groups.values()):
        raise ValueError(f"{source} must contain nonempty export mesh groups")
    output.write_text(json.dumps(dict(folder=source, meshes=[groups[name] for name in sorted(groups)]),
                                 separators=(",", ":")))


if __name__ == "__main__":
    destination, = sys.argv[sys.argv.index("--") + 1:]
    export(Path(bpy.data.filepath).stem, Path(destination))
