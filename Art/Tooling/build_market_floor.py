"""Bake the supermarket's terrazzo, aisle borders, frost and wear into one albedo map.

Run with Blender's bundled Python (NumPy). Coordinates match the Market authoring drawing.
"""
from pathlib import Path
import re
import struct
import zlib
import numpy as np

root = Path(__file__).resolve().parents[2]
source = (root / 'Assets/Editor/MarketAisleDashAuthoring.cs').read_text()
dest = root / 'Assets/Art/Models/MarketFixtures/MarketFloor.png'
height, width = 1024, 1536
y, x = np.mgrid[0:height, 0:width]
x = 47 + (x + .5) * 882 / width
y = 151 + (y + .5) * 579 / height
rng = np.random.default_rng(527)
tile = 18
col, row = (x // tile).astype(int), (y // tile).astype(int)
tile_x, tile_y = (col + .5) * tile, (row + .5) * tile
grout = np.minimum.reduce([x % tile, (-x) % tile, y % tile, (-y) % tile])
shine_edge = np.minimum(x % tile, y % tile)
chips = rng.random((height, width))
tone = (rng.normal(0, 2.6, (50, 55))[row, col] +
        1.7 * np.cos(x*.039+y*.029) + rng.normal(0, .9, (height, width)) +
        8 * (chips > .985) - 11 * (chips < .017))
tone += 10 * np.exp(-((shine_edge - 1.05) / .47) ** 2)
tone -= 34 * np.clip(1 - grout / .83, 0, 1)
base = np.array([204., 194., 173.]) + tone[:, :, None]


def tint(color, amount):
    base[:] += (np.array(color) + tone[:, :, None] - base) * amount[:, :, None]


# The departments use colored edge tiles and inset strips. The central racing
# paths stay relatively quiet so the existing checkpoint stripes and tape read.
checkout = (tile_y >= 576) & (tile_x >= 198) & (tile_x < 882)
produce = (tile_x >= 828) & (tile_y >= 198) & (tile_y < 576)
butcher = (tile_x < 198) & (tile_y < 306)
toy = (tile_x >= 306) & (tile_x < 414) & (tile_y < 198)
pet = (tile_x < 432) & (tile_y >= 684)
tint([191, 170, 150], .64 * checkout)
tint([161, 173, 133], .67 * produce)
tint([174, 142, 135], .54 * butcher)
tint([194, 172, 129], .54 * toy)
tint([166, 164, 179], .52 * pet)
tint([143, 79, 63], .65 * checkout * np.clip(1 - abs(y - 581) / 2.1, 0, 1))
tint([92, 120, 68], .72 * produce * np.clip(1 - abs(x - 833) / 2.4, 0, 1))

# Mist the freezer aisle with blue-grey terrazzo first, then build up frost at
# the cabinet toes. A narrower, less frosted line retains a readable path.
cold_tiles = (tile_x < 198) & (tile_x >= 54) & (tile_y >= 306) & (tile_y < 522)
tint([141, 174, 184], .88 * cold_tiles)
chill = np.minimum.reduce([(x - 64) / 12, (201 - x) / 13, (y - 304) / 14, (521 - y) / 16])
cloud = np.sin(x*.18+y*.13)*.16 + np.cos(y*.29-x*.07)*.12
bank = np.maximum(np.exp(-((x - 80) / 20)**2), np.exp(-((x - 185) / 17)**2))
frost = np.clip(chill + cloud, 0, 1) * (.21 + .66 * bank)
crystal = np.maximum(0, np.cos(x*.46 + y*.35 + np.sin(y*.04)*2.5))**26
tint([178, 204, 211], frost)
base += (crystal * frost)[:, :, None] * np.array([15, 9, 7])

# Trace the same authored route and stamp paired, broken tyre sweeps through bends.
finish = re.search(r'Vector3 finish = P\((\d+),\s*(\d+)\);', source)
last = np.array([float(value) for value in finish.groups()])
wear = np.zeros((height,width))
for kind, args in re.findall(r'^        (Line|Curve)\((.*)\);', source, re.M):
    points = [np.array([float(a),float(b)]) for a,b in re.findall(r'P\((\d+),\s*(\d+)\)', args)]
    if not points:
        continue
    if kind == 'Curve':
        a,b,c = points
        for t in np.linspace(.015,.985,110):
            d=1-t
            p = d**3*last + 3*d*d*t*a + 3*d*t*t*b + t**3*c
            vel = d*d*(a-last)+2*d*t*(b-a)+t*t*(c-b)
            normal = np.array([-vel[1],vel[0]]) / max(np.linalg.norm(vel),.01)
            for offset in [-9,-5,4,8]:
                sx,sy = p + normal*(offset+1.5*np.sin(t*2.9+offset))
                j,k = int((sx-47)*width/882), int((sy-151)*height/579)
                sl = np.s_[max(0,k-5):k+6,max(0,j-5):j+6]
                stamp = np.exp(-((x[sl]-sx)**2+(y[sl]-sy)**2)/2.6)
                wear[sl] = np.maximum(wear[sl], stamp*np.sin(t*np.pi)**.6)
    last = points[-1]
base -= wear[:, :, None] * (12 + 2 * np.cos(x*.17+y*.22))[:, :, None]
def chunk(kind,data):
    return struct.pack('>I',len(data))+kind+data+struct.pack('>I',zlib.crc32(kind+data))
pixels = np.clip(base,0,255).astype('uint8')
dest.write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR',struct.pack('>IIBBBBB',width,height,8,2,0,0,0)) +
                 chunk(b'IDAT',zlib.compress(b''.join(b'\0'+r.tobytes() for r in pixels))) + chunk(b'IEND',b''))
