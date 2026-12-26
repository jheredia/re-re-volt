"""Build reusable supermarket department signs in Blender."""
from pathlib import Path
import bpy

root = Path(__file__).resolve().parents[2]
destination = root / "Assets/Art/Models/MarketDepartments"
destination.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)

material = bpy.data.materials.new("Department sign ink")
material.use_nodes = True
image = material.node_tree.nodes.new("ShaderNodeTexImage")
image.image = bpy.data.images.load(str(root / "Assets/Art/Models/MarketFixtures/MarketPalette.png"))
image.image.pack()
material.node_tree.links.new(image.outputs["Color"], material.node_tree.nodes["Principled BSDF"].inputs["Base Color"])


def add_box(name, center, size, color_index):
    bpy.ops.mesh.primitive_cube_add(size=1, location=center)
    obj = bpy.context.object
    obj.name = name
    obj.dimensions = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    obj.data.materials.append(material)
    uv = obj.data.uv_layers.active or obj.data.uv_layers.new()
    for loop in uv.data:
        loop.uv = ((color_index + .5) / 16, .5)
    return obj


def make_sign(name, title, color_index):
    parts = [add_box(name + " panel", (0, 0, 1.2), (5, .18, 1.5), color_index),
             add_box(name + " frame", (0, .12, 1.2), (5.2, .12, 1.7), 0)]
    bpy.ops.object.text_add(location=(0, -.1, 1.0), rotation=(1.57079632679, 0, 0))
    lettering = bpy.context.object
    lettering.data.body = title
    lettering.data.align_x = "CENTER"
    lettering.data.size = .63
    lettering.data.extrude = .006
    bpy.ops.object.convert(target="MESH")
    lettering.data.materials.append(material)
    uv = lettering.data.uv_layers.active or lettering.data.uv_layers.new()
    for loop in uv.data:
        loop.uv = ((3 + .5) / 16, .5)
    parts.append(lettering)
    bpy.ops.object.select_all(action="DESELECT")
    for part in parts:
        part.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    parts[0].name = name
    parts[0].data.name = name


make_sign("ButcherSign", "BUTCHER", 5)
make_sign("ToySign", "TOYS & RC", 4)
make_sign("PetSign", "PET SUPPLIES", 6)


def make_display(name, trim, colors):
    parts = [
        add_box(name + " base", (0, 0, .18), (5, 1.8, .36), 0),
        add_box(name + " back", (0, .75, 1.5), (4.9, .15, 2.7), 2),
    ]
    for row in range(3):
        height = .5 + row * .83
        parts.append(add_box(name + " shelf", (0, 0, height), (5, 1.8, .12), 2))
        parts.append(add_box(name + " shelf trim", (0, -.885, height + .081), (4.9, .025, .065), trim))
        for index in range(6):
            x = (index - 2.5) * .76
            foot = height + .08
            color = colors[(row + index) % len(colors)]
            if name == "ButcherDisplay":
                parts.append(add_box("Foam tray", (x, -.12, foot + .05), (.66, .74, .10), 3))
                parts.append(add_box("Wrapped cut", (x, -.12, foot + .14), (.52, .58, .12), color))
                parts.append(add_box("Weight label", (x - .10, -.26, foot + .206), (.15, .21, .012), 2))
            elif name == "ToyDisplay":
                parts.append(add_box("Toy carton", (x, -.12, foot + .24), (.66, .51, .48), color))
                parts.append(add_box("Window insert", (x, -.38, foot + .28), (.55, .018, .23), 0))
                parts.append(add_box("Miniature toy car", (x, -.4, foot + .263), (.37, .04, .074), 4))
                parts.append(add_box("Miniature toy car cab", (x + .025, -.4, foot + .31), (.13, .04, .053), 9))
                for wheel in [-.122, .122]:
                    parts.append(add_box("Miniature toy car wheel", (x + wheel, -.428, foot + .224),
                                         (.083, .021, .069), 1))
            else:
                parts.append(add_box("Kibble bag", (x, -.12, foot + .23), (.58, .45, .46), color))
                parts.append(add_box("Heat-sealed lip", (x, -.12, foot + .483), (.61, .19, .05), color))
                parts.append(add_box("Brand panel", (x, -.353, foot + .32), (.43, .022, .155), 3))
                parts.append(add_box("Flavor band", (x, -.353, foot + .13), (.43, .022, .066), trim))
    bpy.ops.object.select_all(action="DESELECT")
    for part in parts:
        part.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    parts[0].name = name
    parts[0].data.name = name


make_display("ButcherDisplay", 5, [5, 5, 12])
make_display("ToyDisplay", 4, [4, 6, 10, 11])
make_display("PetDisplay", 10, [10, 7, 9])
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(root / "Art/Source/MarketDepartments.blend"))
bpy.ops.export_scene.fbx(filepath=str(destination / "MarketDepartments.fbx"),
                         object_types={"MESH"}, add_leaf_bones=False, bake_anim=False,
                         axis_forward="-Z", axis_up="Y", path_mode="AUTO")
