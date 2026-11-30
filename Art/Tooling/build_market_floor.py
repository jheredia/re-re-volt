"""Bake the supermarket's tile, refrigeration frost and corner wear into one albedo map.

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
joints = np.minimum.reduce([x%tile, tile-x%tile, y%tile, tile-y%tile])
tone = (rng.normal(0, 2.2, (50, 55))[row, col] +
        2.3*np.cos(x*.039+y*.029) + rng.normal(0, 1.2, (height, width)))
tone -= np.clip(1-joints/.65, 0, 1)*27
base = np.array([183.,164.,136.]) + tone[:,:,None]
# Brush frost out from both open cabinet banks with a broken, feathered edge.
chill = np.minimum.reduce([(x-65)/11,(201-x)/12,(y-307)/19,(516-y)/19])
cloud = np.sin(x*.13+y*.16)*.12 + np.cos(y*.27-x*.07)*.10
ice = np.clip(chill + cloud,0,1)
crystal = np.maximum(0,np.cos(x*.46 + y*.35 + np.sin(y*.04)*2.5))**20
frozen = np.array([145.,183.,190.]) + (tone + 9*crystal + 6*np.sin(y*.06+x*.035))[:,:,None]
base += (frozen-base)*ice[:,:,None]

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
base -= wear[:,:,None]*(15+3*np.cos(x*.17+y*.22))[:,:,None]
def chunk(kind,data):
    return struct.pack('>I',len(data))+kind+data+struct.pack('>I',zlib.crc32(kind+data))
pixels = np.clip(base,0,255).astype('uint8')
dest.write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR',struct.pack('>IIBBBBB',width,height,8,2,0,0,0)) +
                 chunk(b'IDAT',zlib.compress(b''.join(b'\0'+r.tobytes() for r in pixels))) + chunk(b'IEND',b''))
