"""Run with Blender --background --python to rebuild the supermarket prop library."""
from math import cos, sin, pi
from pathlib import Path
import struct
import zlib

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
DEST = ROOT / "Assets/Art/Models/MarketFixtures"
DEST.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
colors = dict(ink="263238", steel="829ca6", enamel="e4d8bd", paper="fff0cb",
              gold="e7ad46", coral="c14e3a", teal="347d79", sage="91a75a",
              blue="4b7599", ice="ceedef", plum="785178", walnut="795137",
              slat="c49061", orange="e58332", green="538252", bottle="274942")
# A single shared texture keeps hundreds of packages in one draw per fixture.
def chunk(kind, data):
    return struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data))

row = b''.join(bytes.fromhex(value) * 16 for value in colors.values())
atlas = DEST / 'MarketPalette.png'
atlas.write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', 256, 16, 8, 2, 0, 0, 0))
                  + chunk(b'IDAT', zlib.compress((b'\0' + row) * 16)) + chunk(b'IEND', b''))
material = bpy.data.materials.new('Market print palette')
material.use_nodes = True
tex = material.node_tree.nodes.new('ShaderNodeTexImage')
tex.image = bpy.data.images.load(str(atlas))
tex.image.pack()
material.node_tree.links.new(tex.outputs['Color'], material.node_tree.nodes['Principled BSDF'].inputs['Base Color'])

class Fixture:
    def __init__(self, name):
        self.name = name
        self.vertices, self.faces, self.inks = [], [], []

    def part(self, verts, faces, ink):
        start = len(self.vertices)
        self.vertices.extend(verts)
        for face in faces:
            self.faces.append(tuple(start + i for i in face))
            self.inks.append(ink)

    def box(self, x, y, z, w, d, h, ink, bevel=.035):
        # Chamfered vertical edges catch the overhead lighting.
        a, b = w/2, d/2
        r = min(a*.45, b*.45, bevel)
        ring = [(-a+r,-b),(a-r,-b),(a,-b+r),(a,b-r),(a-r,b),(-a+r,b),(-a,b-r),(-a,-b+r)]
        verts = [(x+i, y+j, z+k) for k in (-h/2,h/2) for i,j in ring]
        self.part(verts, [tuple(reversed(range(8))),tuple(range(8,16))] +
                  [(i,(i+1)%8,(i+1)%8+8,i+8) for i in range(8)], ink)

    def turned(self, x, y, z, profile, ink, sides=10):
        verts = [(x+r*cos(2*pi*i/sides), y+r*sin(2*pi*i/sides), z+h)
                 for h,r in profile for i in range(sides)]
        top = len(verts)-sides
        faces = [tuple(reversed(range(sides))),tuple(range(top,top+sides))]
        for j in range(len(profile)-1):
            for i in range(sides):
                a = j*sides+i
                b = j*sides+(i+1)%sides
                faces.append((a,b,b+sides,a+sides))
        self.part(verts, faces, ink)

    def label(self, x,y,z, message, size, ink, side=-1):
        curve = bpy.data.curves.new('print', 'FONT')
        curve.body, curve.size, curve.align_x = message, size, 'CENTER'
        obj = bpy.data.objects.new('lettering', curve)
        bpy.context.collection.objects.link(obj)
        deps = bpy.context.evaluated_depsgraph_get()
        mesh = obj.evaluated_get(deps).to_mesh()
        self.part([(x-side*v.co.x,y,z+v.co.y) for v in mesh.vertices],
                  [tuple(p.vertices) for p in mesh.polygons], ink)
        bpy.data.objects.remove(obj, do_unlink=True)

    def finish(self):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.vertices, [], self.faces)
        mesh.update()
        uv = mesh.uv_layers.new()
        for face, ink in zip(mesh.polygons, self.inks):
            for i in face.loop_indices:
                uv.data[i].uv = ((list(colors).index(ink)+.5)/16, .5)
        obj = bpy.data.objects.new(self.name, mesh)
        bpy.context.collection.objects.link(obj)
        mesh.materials.append(material)
        return obj

def shelf():
    f = Fixture('PantryGondola')
    f.box(0,0,.16,8,2.6,.32,'ink')
    f.box(0,0,1.56,7.85,.16,2.8,'walnut')
    for x in [-3.86,0,3.86]:
        f.box(x,0,1.68,.11,.32,3.24,'steel')
    for row in range(3):
        z = .44+row*1.02
        f.box(0,0,z,8,2.65,.14,'enamel')
        for side in [-1,1]:
            for i in range(12):
                x = (i-5.5)*.635
                color = ['coral','sage','gold','teal','plum','orange'][(i//3+row*2)%6]
                if row == 0:
                    f.turned(x,side*.88,z+.075,[(0,.21),(.035,.24),(.58,.24),(.61,.21)],'steel',8)
                    f.turned(x,side*.88,z+.075,[(.10,.245),(.49,.245)],color,8)
                    f.turned(x,side*.88,z+.075,[(.25,.249),(.34,.249)],'paper',8)
                elif row == 1:
                    f.turned(x,side*.88,z+.08,[(0,.20),(.08,.24),(.44,.24),(.53,.12),(.66,.1)],'bottle')
                    f.turned(x,side*.88,z+.08,[(.18,.245),(.39,.245)],color)
                    f.turned(x,side*.88,z+.735,[(0,.113),(.085,.113)],'gold')
                else:
                    f.box(x,side*.88,z+.40,.55,.53,.66,color)
                    f.box(x,side*1.151,z+.46,.43,.016,.16,'paper')
                    f.box(x,side*1.151,z+.24,.42,.016,.15,'ink')
                    word = ['OAT','FIG','RICE','TEA'][(i//3)%4]
                    f.label(x,side*1.165,z+.421,word,.115,'ink',side)
                    f.box(x,side*.88,z+.746,.075,.50,.026,'enamel')
                if i%3==1:
                    f.box(x,side*1.332,z,.46,.02,.12,'paper')
    return f.finish()

def produce(name,skin,accent,word,profile):
    f = Fixture(name)
    f.box(0,0,.42,3.9,2.1,.78,'walnut')
    for side in [-1,1]:
        for row in range(3):
            f.box(0,side*1.1,.33+row*.33,4.1,.12,.25,'slat')
        for x in [-1.92,0,1.92]:
            f.box(x,side*1.18,.64,.14,.1,1.25,'walnut')
    for i in range(7):
        for j in range(4):
            x = (i-3)*.53 + .033*sin(i*5+j*9)
            y = (j-1.5)*.48 + .037*cos(i*7+j*3)
            f.turned(x,y,.96,profile,
                     accent if (i+2*j)%5==0 else skin)
            f.turned(x,y,1.40,[(0,.026),(.08,.018)],'bottle',5)
            if (i+j)%3==0:
                f.part([(x,y,1.43),(x+.10,y-.05,1.44),(x+.19,y+.025,1.465),(x+.095,y+.06,1.45)],
                       [(0,1,2,3),(0,3,2,1)],'green')
    f.box(0,-1.26,.69,1.95,.06,.52,'ink')
    f.label(0,-1.298,.59,word,.33,'paper')
    return f.finish()

def freezer():
    f = Fixture('PolarFreezer')
    f.box(0,0,.26,4.5,1.72,.52,'steel')
    f.box(0,.77,1.77,4.48,.16,2.9,'blue')
    for x in [-2.19,2.19]:
        f.box(x,0,1.72,.13,1.75,2.99,'enamel')
    for row in range(3):
        z=.54+row*.76
        f.box(0,0,z,4.38,1.63,.1,'steel')
        f.box(0,-.81,z+.016,4.36,.032,.033,'ice')
        for i in range(7):
            x=(i-3)*.594
            color = ['ice','blue','sage','plum'][(row+i//3)%4]
            f.box(x,-.2,z+.24,.49,.64,.38,color)
            f.box(x,-.527,z+.28,.36,.014,.12,'paper')
            f.box(x,-.527,z+.16,.33,.014,.04,'ink')
            if i == 3:
                word = ['PEAS','BERRIES','FISH'][row]
                f.label(x,-.536,z+.256,word,.076,'ink')
    f.box(0,0,3.04,4.53,1.8,.42,'teal')
    f.label(0,-.908,2.95,'POLAR   /   FROZEN',.26,'paper')
    f.box(0,-.83,2.796,4.40,.055,.028,'ice')
    for i in range(20):
        f.box((i-9.5)*.19,-.87,.24,.11,.016,.14,'ink')
    # Framed sliding glass door parked at one end of the open case.
    for x in [-2.12,-.93]:
        f.box(x,-.89,1.63,.065,.065,2.19,'steel')
    for z in [.54,2.72]:
        f.box(-1.525,-.89,z,1.25,.065,.065,'ice')
    f.box(-1,-.98,1.56,.06,.12,.54,'ink')
    return f.finish()

def checkout():
    f=Fixture('CheckoutBelt')
    f.box(0,0,.18,5.7,2.65,.36,'ink')
    f.box(0,0,1.05,5.95,2.82,1.6,'coral',.16)
    f.box(0,0,1.83,6.15,2.96,.23,'steel',.18)
    f.box(0,-1.411,1.51,5.55,.020,.092,'paper')
    f.box(0,1.411,1.51,5.55,.020,.092,'paper')
    f.box(-.48,0,1.98,4.35,2.28,.14,'ink',.18)
    for x in [-2.46,-1.9,.72,1.4]:
        f.box(x,0,2.052,.045,2.11,.01,'steel')
    f.box(2.1,.11,2.03,1.14,1.58,.15,'steel')
    f.box(2.13,.33,2.42,.18,.22,.73,'ink')
    f.box(2.08,.32,2.89,1.36,.18,.91,'ink')
    f.box(2.08,.22,2.9,1.17,.022,.67,'blue')
    f.label(2.08,.201,2.79,'08.95',.30,'ice')
    f.label(0,-1.424,.98,'AFTER HOURS   /   MARKET',.34,'paper')
    f.label(0,1.424,.98,'MARKET',.34,'paper',1)
    return f.finish()

def lamp():
    f=Fixture('MarketPendant')
    f.box(0,.85,1.06,.09,1.75,.10,'ink')
    f.turned(0,0,0,[(0,.70),(.08,.72),(.48,.30),(.55,.11),(.96,.055)],'ink',20)
    f.turned(0,0,-.035,[(0,.54),(.04,.67)],'gold',20)
    return f.finish()

def pallet():
    f=Fixture('DeliveryPallet')
    for x in [-1.45,0,1.45]:
        f.box(x,0,.18,.28,2.5,.36,'walnut')
    for i in range(7):
        f.box((i-3)*.53,0,.40,.46,2.65,.12,'slat')
    for row in range(2):
        for i in range(3):
            for j in range(2):
                x,y=(i-1)*1.14,(j-.5)*1.16
                f.box(x,y,.92+row*.94,1.1,1.12,.91,'slat' if (i+j)%2 else 'walnut')
                f.box(x,y,1.39+row*.94,.15,1.12,.02,'paper')
                f.box(x,y-.563,1+row*.94,.48,.02,.23,'enamel')
    return f.finish()

def trolley():
    f = Fixture('WireTrolley')

    def rod(start, end, radius, ink='steel'):
        a, b = Vector(start), Vector(end)
        direction = (b-a).normalized()
        u = direction.orthogonal().normalized()*radius
        v = direction.cross(u)
        ring = [u*cos(i*pi/3)+v*sin(i*pi/3) for i in range(6)]
        f.part([point+offset for point in [a,b] for offset in ring],
               [(i,(i+1)%6,6+(i+1)%6,6+i) for i in range(6)], ink)

    for side in [-1,1]:
        x = side*.64
        rod((x,-.9,.34),(x,1.1,.34),.064)
        rod((x,-.9,.34),(x,.87,1.50),.066)
        rod((x,.87,1.50),(x,1.13,2.05),.06)
        for j in range(9):
            y = -1.02+j*.245
            rod((side*.56,y*.85,1.03),(side*.72,y,1.80),.023)
        for z in [1.03,1.32,1.58,1.8]:
            t=(z-1.03)/.77
            xx=side*(.56+.16*t)
            rod((xx,-1.02*(.85+.15*t),z),(xx,.94*(.85+.15*t),z),.035)
        for y in [-.78,.88]:
            rod((x-.09,y,.21),(x+.09,y,.21),.20,'ink')
    for y in [-1.02,.94]:
        for z in [1.06,1.38,1.8]:
            rod((-.68,y,z),(.68,y,z),.033)
    for x in [-.46,-.22,0,.22,.46]:
        rod((x,-.88,1.04),(x,.85,1.04),.025)
    rod((-.73,1.13,2.05),(.73,1.13,2.05),.089,'coral')
    return f.finish()

def bunting():
    f=Fixture('ClubBunting')
    for i in range(12):
        x=i-5.5
        z= -.43*(1-(x/6)**2)
        f.box(x,0,z,1.03,.036,.042,'ink')
        f.part([(x-.39,0,z),(x+.39,0,z),(x+.06,.04,z-.62)],
               [(0,2,1),(0,1,2)], ['gold','coral','teal'][i%3])
    return f.finish()

def department(name, title, subtitle, color):
    f=Fixture(name)
    for x in [-2.3,2.3]:
        f.box(x,0,1.5,.16,.2,3,'walnut')
    f.box(0,0,3.28,5.65,.21,1.56,'ink',.14)
    f.box(0,-.115,3.28,5.45,.05,1.37,color)
    f.label(0,-.15,3.26,title,.71,'paper')
    f.label(0,-.151,2.90,subtitle,.22,'paper')
    return f.finish()

def planter():
    f=Fixture('DoorstepPalm')
    f.turned(0,0,0,[(0,.48),(.10,.53),(1.10,.68),(1.12,.74),(1.27,.74)],'walnut',16)
    f.turned(0,0,1.25,[(0,.60),(.05,.6)],'ink',16)
    for i in range(21):
        a = i*2.40
        radius = .72+(i%4)*.16
        h = .95+(i%5)*.31
        forward=Vector((cos(a),sin(a),0))
        across=Vector((-sin(a),cos(a),0))
        start=Vector((0,0,1.25))
        elbow=start+forward*(radius*.58)+Vector((0,0,h))
        tip=start+forward*radius+Vector((0,0,h*.72))
        verts=[start,elbow+across*.21,elbow+Vector((0,0,.12)),elbow-across*.21,tip]
        faces=[(0,1,2),(0,2,3),(1,4,2),(2,4,3)]
        f.part(verts,faces+[tuple(reversed(face)) for face in faces],['green','sage','bottle'][i%3])
    return f.finish()

models=[shelf(),
        produce('CitrusBin','orange','gold','CITRUS',[(0,.12),(.07,.19),(.21,.25),(.34,.22),(.45,.07)]),
        produce('OrchardBin','sage','green','PEARS',[(0,.13),(.10,.24),(.23,.21),(.31,.13),(.45,.055)]),
        produce('AppleBin','coral','orange','APPLES',[(0,.14),(.07,.21),(.28,.255),(.39,.22),(.45,.105)]),
        freezer(),checkout(),lamp(),pallet(),trolley(),bunting(),planter(),
        department('HarvestBoard','HARVEST','ORCHARD   /   FRESH DAILY','green'),
        department('PolarBoard','POLAR','FROZEN GOODS   /   03','blue'),
        department('TillBoard','CHECKOUT','AFTER HOURS MARKET   /   01','teal')]
bpy.ops.object.select_all(action='DESELECT')
for obj in models:
    obj.select_set(True)
bpy.ops.export_scene.fbx(filepath=str(DEST/'MarketFixtures.fbx'),use_selection=True,axis_forward='-Z',
                        axis_up='Y',bake_space_transform=True,add_leaf_bones=False, bake_anim=False)
for index,obj in enumerate(models):
    obj.location=(index%4*10,index//4*6,0)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'Art/Source/MarketFixtures.blend'),compress=True)
