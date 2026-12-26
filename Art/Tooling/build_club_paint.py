"""Draw the original After Hours car paint atlas using only the Python standard library."""

import math
import random
import struct
import zlib
from pathlib import Path


SIZE = 512
PANEL = 128
INK, CREAM, ACCENT = range(3)
ATLAS = Path(__file__).resolve().parents[2] / "Assets/Resources/VehicleArt/ClubPaintAtlas.png"
GLYPHS = {
    "0": (14, 17, 19, 21, 25, 17, 14), "1": (4, 12, 4, 4, 4, 4, 14),
    "2": (14, 17, 1, 2, 4, 8, 31), "5": (31, 16, 16, 30, 1, 1, 30),
    "3": (30, 1, 1, 14, 1, 1, 30), "4": (2, 6, 10, 18, 31, 2, 2),
    "6": (7, 8, 16, 30, 17, 17, 14), "7": (31, 1, 2, 4, 8, 8, 8),
    "8": (14, 17, 17, 14, 17, 17, 14), "9": (14, 17, 17, 15, 1, 2, 28),
    "A": (14, 17, 17, 31, 17, 17, 17), "B": (30, 17, 17, 30, 17, 17, 30),
    "C": (15, 16, 16, 16, 16, 16, 15), "D": (28, 18, 17, 17, 17, 18, 28),
    "E": (31, 16, 16, 30, 16, 16, 31), "F": (31, 16, 16, 30, 16, 16, 16),
    "H": (17, 17, 17, 31, 17, 17, 17), "I": (31, 4, 4, 4, 4, 4, 31),
    "K": (17, 18, 20, 24, 20, 18, 17), "L": (16, 16, 16, 16, 16, 16, 31),
    "M": (17, 27, 21, 21, 17, 17, 17), "N": (17, 25, 25, 21, 19, 19, 17),
    "O": (14, 17, 17, 17, 17, 17, 14), "P": (30, 17, 17, 30, 16, 16, 16),
    "R": (30, 17, 17, 30, 20, 18, 17), "S": (15, 16, 16, 14, 1, 1, 30),
    "T": (31, 4, 4, 4, 4, 4, 4), "U": (17, 17, 17, 17, 17, 17, 14),
    "W": (17, 17, 17, 21, 21, 27, 17), "Y": (17, 17, 10, 4, 4, 4, 4),
    " ": (0,) * 7,
}


class Atlas:
    def __init__(self):
        self.data = bytearray(SIZE * SIZE * 4)

    def tile(self, column, row):
        self.offset_x, self.offset_y = column * PANEL, row * PANEL

    def pixel(self, x, y, channel, value=255):
        if 0 <= x < PANEL and 0 <= y < PANEL:
            index = ((self.offset_y + y) * SIZE + self.offset_x + x) * 4
            if channel < 3:
                self.data[index : index + 3] = b"\x00\x00\x00"
            self.data[index + channel] = value

    def polygon(self, points, channel, value=255):
        edges = list(zip(points, points[1:] + points[:1]))
        for y in range(max(0, min(p[1] for p in points)), min(PANEL, max(p[1] for p in points))):
            mid = y + .5
            hits = sorted(x1 + (x2 - x1) * (mid - y1) / (y2 - y1) for (x1, y1), (x2, y2) in edges
                          if min(y1, y2) <= mid < max(y1, y2))
            for lo, hi in zip(hits[::2], hits[1::2]):
                for x in range(math.floor(lo + .5), math.floor(hi + .5)):
                    self.pixel(x, y, channel, value)

    def box(self, x, y, width, height, channel):
        self.polygon([(x, y), (x + width, y), (x + width, y + height), (x, y + height)], channel)

    def text(self, label, center, y, sx, sy, channel):
        x = center - ((len(label) * 6 - 1) * sx) // 2
        for letter in label:
            for row, bits in enumerate(GLYPHS[letter]):
                for col in range(5):
                    if bits & (16 >> col):
                        self.box(x + col * sx, y + row * sy, sx, sy, channel)
            x += 6 * sx

    def wear(self, column, row):
        rng = random.Random(46 + column + row * 11)
        for y in range(PANEL):
            base = 11 if column == 0 else int(10 + 35 * (y / PANEL) ** 2)
            for x in range(PANEL):
                self.pixel(x, y, 3, base + rng.randrange(26))
        for _ in range(330):
            x, y = rng.randrange(3, 125), rng.randrange(6, 122)
            value = rng.randrange(63, 121)
            self.pixel(x, y, 3, value)
            self.pixel(x + 1, y, 3, value)
        for center in (14, 36, 91, 116):
            for _ in range(13):
                x, y = center + rng.randrange(-9, 9), rng.randrange(28, 112)
                length, tilt = rng.randrange(2, 12), rng.randrange(-4, 1)
                self.polygon([(x, y), (x + length, y + tilt), (x + length, y + tilt + rng.randrange(1, 4)),
                              (x, y + 2)], 3, rng.randrange(155, 256))

    def save(self):
        def chunk(kind, data):
            return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

        rows = b"".join(b"\0" + self.data[i : i + SIZE * 4] for i in range(0, len(self.data), SIZE * 4))
        ATLAS.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", SIZE, SIZE, 8, 6, 0, 0, 0))
                          + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b""))


def draw():
    atlas = Atlas()
    for row, (number, maker) in enumerate((("12", "LAMPWICK"), ("27", "SILTLINE"),
                                            ("58", "BENCH HAUL"), ("86", "SWITCHYARD"))):
        atlas.tile(0, row)
        if row == 0:
            atlas.box(19, 5, 8, 118, ACCENT)
            atlas.box(32, 5, 3, 118, CREAM)
            atlas.box(99, 5, 7, 118, ACCENT)
            atlas.box(92, 5, 3, 118, CREAM)
        elif row == 1:
            atlas.polygon([(5, 19), (21, 19), (62, 44), (108, 19), (122, 19), (62, 58)], ACCENT)
            atlas.polygon([(5, 86), (21, 86), (62, 111), (108, 86), (122, 86), (62, 125)], ACCENT)
        elif row == 2:
            atlas.box(4, 27, 120, 63, ACCENT)
            atlas.box(4, 19, 120, 3, CREAM)
            atlas.box(4, 95, 120, 3, CREAM)
        else:
            for x in (3, 24, 50):
                atlas.polygon([(x, 116), (x + 10, 116), (x + 66, 8), (x + 55, 8)], ACCENT)
        atlas.wear(0, row)

        atlas.tile(1, row)
        atlas.polygon([(6, 63), (29, 33), (122, 33), (104, 69), (6, 92)], ACCENT)
        atlas.polygon([(6, 97), (104, 76), (123, 45), (112, 84), (6, 104)], INK)
        atlas.polygon([(42, 18), (76, 18), (71, 76), (35, 76)], INK)
        atlas.polygon([(45, 22), (73, 22), (68, 71), (39, 71)], CREAM)
        atlas.text(number, 55, 26, 1, 6, INK)
        atlas.text(maker, 67, 92, 1, 2, CREAM)
        atlas.wear(1, row)

        atlas.tile(2, row)
        atlas.box(5, 16, 118, 11, ACCENT)
        atlas.box(5, 87, 118, 10, ACCENT)
        atlas.polygon([(16, 32), (116, 32), (106, 82), (9, 82)], INK)
        atlas.text("AFTER HOURS", 63, 36, 1, 3, CREAM)
        atlas.text("RC", 62, 63, 1, 2, ACCENT)
        atlas.wear(2, row)
    atlas.save()


if __name__ == "__main__":
    draw()
