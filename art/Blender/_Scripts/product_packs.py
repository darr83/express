"""
Supermarket Tycoon - product packs.

Every pack shape fills a 1 m cube centred on the origin; the game scales it to the product's real size. The
product shader (godot/Assets/Shaders/product.gdshader) prints the product's own label on it. It reads two
numbers from each face's UV:
  U = (span + 0.5) / 16   which band of the pack's height the label covers (SPANS below; same table in the shader)
  V = (part + 0.5) / 16   what the face is made of

Thousands of packs are on screen at once, so each shape is kept to a few hundred triangles at most.
Run from the repository root:

    blender -b --factory-startup -P art/Blender/_Scripts/product_packs.py [-- name ...]
"""

import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from generate_placeholders import MeshBuilder, finish_wall, reset_scene, root

BODY, WRAP, CAP, METAL, TRAY, PRINT, CONTENTS, FILM, WHITE, LEAF, SLEEVE, WOOD = range(12)

SPANS = {"full": 0, "bottle": 1, "can": 2, "jar": 3, "tub": 4, "wine": 5, "pump": 6, "spray": 7, "aerosol": 8, "jug": 9, "tin": 10,
         "tube": 11, "carton": 12, "loaf": 13, "spirits": 14, "squeezy": 15}

M = "M_Person"      # the game replaces the material


class Pack(MeshBuilder):
    def part(self, index, span="full"):
        self.tag = ((SPANS[span] + 0.5) / 16.0, (index + 0.5) / 16.0)

    def turned(self, part, rings, segments=10, span="full", flat=1.0, x=0.0, y=0.0):
        """A round form from (height, radius) rings; flat squashes it front to back."""
        self.part(part, span)
        self.loft(x, y, [(z, radius, radius * flat) for z, radius in rings], M, segments)

    def slab(self, part, x0, x1, y0, y1, z0, z1, span="full", bevel=0.0):
        self.part(part, span)
        self.box(x0, x1, y0, y1, z0, z1, M, bevel=bevel)

    def pillow(self, part, z0, z1, depth, span="full", columns=6, rows=6, pinch=0.10):
        """A filled bag: two bulging faces that meet at the sides and in a flat crimp at the top and bottom."""
        self.part(part, span)
        sides = []
        for facing in (-1, 1):
            grid = []
            for j in range(rows + 1):
                v = 2 * j / rows - 1
                line = []
                for i in range(columns + 1):
                    u = 2 * i / columns - 1
                    bulge = max(0.0, 1 - abs(u) ** 3.0) ** 0.6 * max(0.0, 1 - abs(v) ** 3.5) ** 0.6
                    narrow = 1 - pinch * (1 - (1 - abs(v) ** 4)) - 0.05 * bulge
                    line.append(self.bm.verts.new((0.5 * u * narrow, facing * depth * bulge, z0 + (z1 - z0) * j / rows)))
                grid.append(line)
            for a, b in zip(grid, grid[1:]):
                for i in range(columns):
                    self.bm.faces.new((a[i], a[i + 1], b[i + 1], b[i]))
            sides.append([v for line in grid for v in line])
        self._paint(sides[0] + sides[1], M)


def box(b):
    b.slab(PRINT, -0.5, 0.5, -0.5, 0.5, -0.5, 0.5)


def bottle(b):
    """A fizzy drinks bottle: the drink shows through above and below the label."""
    b.turned(CONTENTS, [(-0.5, 0.36), (-0.47, 0.47), (-0.30, 0.49), (-0.28, 0.46), (0.10, 0.46), (0.12, 0.49), (0.22, 0.42), (0.34, 0.22), (0.41, 0.15)])
    b.turned(WRAP, [(-0.28, 0.485), (0.10, 0.485)], span="bottle")
    b.turned(CAP, [(0.41, 0.20), (0.49, 0.20), (0.5, 0.17)], 8)


def can(b):
    b.turned(METAL, [(-0.5, 0.38), (-0.46, 0.49)])
    b.turned(WRAP, [(-0.46, 0.5), (0.40, 0.5), (0.46, 0.43)], span="can")
    b.turned(METAL, [(0.46, 0.44), (0.5, 0.44)])


def tin(b):
    b.turned(METAL, [(-0.5, 0.5), (-0.44, 0.5)])
    b.turned(WRAP, [(-0.44, 0.48), (0.44, 0.48)], span="tin")
    b.turned(METAL, [(0.44, 0.5), (0.5, 0.5)])


def jar(b):
    b.turned(CONTENTS, [(-0.5, 0.42), (-0.46, 0.49), (0.20, 0.49), (0.31, 0.40)])
    b.turned(WRAP, [(-0.34, 0.5), (0.14, 0.5)], span="jar")
    b.turned(CAP, [(0.30, 0.45), (0.49, 0.45), (0.5, 0.42)])


def tub(b):
    b.turned(WRAP, [(-0.5, 0.40), (0.38, 0.47)], 12, "tub")
    b.turned(CAP, [(0.38, 0.5), (0.48, 0.5), (0.5, 0.46)], 12)


def wine(b):
    b.turned(BODY, [(-0.5, 0.47), (-0.47, 0.49), (0.10, 0.49), (0.20, 0.38), (0.27, 0.19), (0.34, 0.16)])
    b.turned(WRAP, [(-0.36, 0.5), (0.0, 0.5)], span="wine")
    b.turned(CAP, [(0.30, 0.18), (0.49, 0.17), (0.5, 0.15)], 8)


def spirits(b):
    b.slab(CONTENTS, -0.45, 0.45, -0.45, 0.45, -0.5, 0.14, bevel=0.10)
    b.turned(CONTENTS, [(0.12, 0.30), (0.20, 0.17), (0.34, 0.15)], 8)
    b.slab(PRINT, -0.40, 0.40, -0.47, 0.47, -0.38, 0.04, "spirits")
    b.turned(CAP, [(0.34, 0.20), (0.5, 0.20)], 8)


def pump(b):
    """A flat shampoo bottle standing on its base, with a flip cap."""
    b.turned(BODY, [(-0.5, 0.42), (-0.46, 0.48), (0.22, 0.49), (0.32, 0.36)], 12, flat=0.92)
    b.turned(WRAP, [(-0.40, 0.495), (0.18, 0.495)], 12, "pump", 0.94)
    b.turned(CAP, [(0.30, 0.30), (0.48, 0.28), (0.5, 0.24)], 10)


def squeezy(b):
    b.turned(BODY, [(-0.5, 0.42), (-0.46, 0.48), (-0.05, 0.44), (0.18, 0.47), (0.30, 0.26)], 12)
    b.turned(WRAP, [(-0.36, 0.485), (0.16, 0.485)], 12, "squeezy")
    b.turned(CAP, [(0.28, 0.27), (0.38, 0.25), (0.44, 0.10), (0.5, 0.07)], 8)


def spray(b):
    b.turned(BODY, [(-0.5, 0.42), (-0.46, 0.46), (-0.02, 0.46), (0.12, 0.30), (0.24, 0.16)], 10)
    b.turned(WRAP, [(-0.38, 0.475), (0.02, 0.475)], 10, "spray")
    b.slab(CAP, -0.20, 0.20, -0.22, 0.30, 0.24, 0.40, bevel=0.04)
    b.slab(CAP, -0.16, 0.16, -0.48, 0.10, 0.38, 0.5, bevel=0.03)
    b.slab(WHITE, -0.07, 0.07, -0.36, -0.26, 0.10, 0.40)


def aerosol(b):
    b.turned(METAL, [(-0.5, 0.5), (-0.46, 0.5)])
    b.turned(WRAP, [(-0.46, 0.485), (0.26, 0.485)], span="aerosol")
    b.turned(METAL, [(0.26, 0.47), (0.31, 0.36)])
    b.turned(CAP, [(0.29, 0.42), (0.47, 0.40), (0.5, 0.34)])


def tube(b):
    """A cardboard tube with a plastic lid."""
    b.turned(WRAP, [(-0.5, 0.48), (0.43, 0.48)], 12, "tube")
    b.turned(CAP, [(0.43, 0.5), (0.5, 0.5)], 12)


def carton(b):
    """A drinks carton with a folded gable top and a screw cap."""
    b.slab(PRINT, -0.48, 0.48, -0.48, 0.48, -0.5, 0.28, "carton")
    b.part(BODY)
    v = [b.bm.verts.new(c) for c in ((-0.48, -0.48, 0.28), (0.48, -0.48, 0.28), (0.48, 0.48, 0.28), (-0.48, 0.48, 0.28), (-0.48, 0, 0.44), (0.48, 0, 0.44))]
    for f in ((0, 1, 5, 4), (2, 3, 4, 5), (1, 2, 5), (3, 0, 4)):
        b.bm.faces.new([v[i] for i in f])
    b._paint(v, M)
    b.slab(BODY, -0.48, 0.48, -0.03, 0.03, 0.42, 0.5)
    b.part(CAP)
    b.cyl(0, -0.30, 0.39, 0.16, 0.10, M, "Z", 10, bevel=0)


def jug(b):
    """A plastic milk bottle with a moulded handle."""
    b.slab(WHITE, -0.48, 0.48, -0.48, 0.48, -0.5, 0.06, bevel=0.07)
    b.slab(PRINT, -0.485, 0.485, -0.485, 0.485, -0.36, -0.02, "jug")
    b.turned(WHITE, [(0.02, 0.485), (0.12, 0.46), (0.28, 0.30), (0.36, 0.20), (0.42, 0.17)], 8)
    b.slab(WHITE, -0.07, 0.07, 0.30, 0.44, 0.04, 0.32, bevel=0.03)
    b.slab(WHITE, -0.07, 0.07, 0.05, 0.44, 0.26, 0.36, bevel=0.03)
    b.turned(CAP, [(0.40, 0.24), (0.49, 0.24), (0.5, 0.21)])


def bag(b):
    b.pillow(PRINT, -0.5, 0.5, 0.5)


def pouch(b):
    """A pouch that stands on a wide base."""
    b.part(PRINT)
    b.loft(0, 0, [(-0.5, 0.60, 0.62), (-0.20, 0.64, 0.50), (0.30, 0.67, 0.18), (0.5, 0.67, 0.05)], M, 4)
    # Turn the diamond square.
    c = math.cos(math.pi / 4)
    for v in b.bm.verts:
        x, y = v.co.x, v.co.y
        ry = {-0.5: 0.62, -0.20: 0.50, 0.30: 0.18, 0.5: 0.05}[round(v.co.z, 2)]
        rx = {-0.5: 0.60, -0.20: 0.64, 0.30: 0.67, 0.5: 0.67}[round(v.co.z, 2)]
        ux, uy = x / rx, y / ry
        v.co.x, v.co.y = (ux - uy) * c * rx, (ux + uy) * c * ry


def tray(b):
    """A film-wrapped tray of meat or fish, with a printed sleeve across the middle."""
    b.part(TRAY)
    b.box(-0.5, 0.5, -0.5, 0.5, -0.5, 0.10, M, bevel=0)
    for x, y, rx, ry in ((-0.30, 0.02, 0.17, 0.43), (0.30, -0.02, 0.17, 0.43), (0.0, 0.0, 0.16, 0.42)):
        b.part(CONTENTS)
        b.blob(x, y, 0.10, rx, ry, 0.30, M, 1)
    b.slab(SLEEVE, -0.24, 0.24, -0.505, 0.505, 0.0, 0.46)


def meal(b):
    """A ready meal: a dark tray in a card sleeve."""
    b.slab(TRAY, -0.5, 0.5, -0.5, 0.5, -0.5, 0.5)
    b.slab(PRINT, -0.46, 0.46, -0.505, 0.505, -0.46, 0.505)


def punnet(b):
    rng = random.Random(3)
    b.slab(TRAY, -0.5, 0.5, -0.5, 0.5, -0.5, 0.0)
    for i in range(4):
        for j in range(5):
            b.part(CONTENTS)
            b.blob(-0.36 + i * 0.24, -0.40 + j * 0.20, 0.10 + rng.uniform(-0.05, 0.05), 0.13, 0.11, 0.30, M, 1)
    b.slab(SLEEVE, -0.24, 0.24, -0.505, 0.505, -0.1, 0.46)


def produce(b):
    """A clear bag of loose produce, tied at the neck, with a label on the front."""
    rng = random.Random(7)
    for i in range(11):
        a = i * 2.4
        ring = 0.30 * math.sqrt((i % 6 + 0.3) / 6)
        b.part(CONTENTS)
        b.blob(ring * math.cos(a), ring * math.sin(a), -0.28 + 0.26 * (i // 5) + rng.uniform(-0.03, 0.03), 0.21, 0.20, 0.23, M, 1)
    b.turned(FILM, [(0.34, 0.16), (0.40, 0.05), (0.5, 0.14)], 6)
    b.slab(PRINT, -0.27, 0.27, -0.49, -0.46, -0.32, 0.10, "squeezy")


def round_(b):
    b.part(CONTENTS)
    b.blob(0, 0, 0, 0.5, 0.5, 0.5, M, 2)
    b.slab(WOOD, -0.03, 0.03, -0.03, 0.03, 0.44, 0.5)


def leafy(b):
    """A lettuce or cauliflower: a pale heart in a nest of leaves."""
    b.part(CONTENTS)
    b.blob(0, 0, 0.06, 0.40, 0.40, 0.42, M, 1)
    for i in range(7):
        a = i * math.tau / 7
        b.part(LEAF)
        b.blob(0.30 * math.cos(a), 0.30 * math.sin(a), -0.14, 0.20, 0.20, 0.34, M, 1)


def broccoli(b):
    b.turned(LEAF, [(-0.5, 0.13), (-0.1, 0.17), (0.1, 0.28)], 7)
    for i in range(7):
        a = i * math.tau / 6
        ring = 0.0 if i == 6 else 0.28
        b.part(CONTENTS)
        b.blob(ring * math.cos(a), ring * math.sin(a), 0.16 + (0.10 if i == 6 else 0), 0.22, 0.22, 0.24, M, 1)


def bananas(b):
    """A hand of five bananas lying on its side, curving up at the ends."""
    for i in range(5):
        spread = (i - 2) * 0.17
        previous = None
        b.part(CONTENTS)
        rings = []
        for j in range(6):
            t = j / 5
            y = 0.46 - 0.94 * t
            z = -0.22 + 0.55 * (2 * t - 1) ** 2 + 0.03 * (i % 2)
            x = spread * (0.35 + 0.95 * t)
            thick = 0.10 * (0.45 if j == 0 else 0.35 if j == 5 else 1.0)
            rings.append([b.bm.verts.new((x + thick * math.cos(k * math.tau / 6), y, z + 1.7 * thick * math.sin(k * math.tau / 6))) for k in range(6)])
        for lo, hi in zip(rings, rings[1:]):
            for k in range(6):
                m = (k + 1) % 6
                b.bm.faces.new((lo[k], lo[m], hi[m], hi[k]))
        b.bm.faces.new(rings[0])
        b.bm.faces.new(rings[-1])
        b._paint([v for ring in rings for v in ring], M)
    b.slab(WOOD, -0.10, 0.10, 0.40, 0.5, 0.24, 0.5)


def log(b):
    """A long round thing lying front to back: a cucumber."""
    b.part(CONTENTS)
    b.cyl(0, 0, 0, 0.46, 0.98, M, "Y", 10, bevel=0.12)


def biscuits(b):
    """A roll of biscuits in a printed wrapper, lying front to back."""
    b.part(PRINT)
    b.cyl(0, 0, 0, 0.49, 0.90, M, "Y", 12, bevel=0.03)
    for y in (-0.47, 0.47):
        b.part(BODY)
        b.cyl(0, y, 0, 0.30, 0.06, M, "Y", 8, bevel=0)


def loaf(b):
    """A sliced loaf in a waxed bag, tied at the back."""
    b.slab(PRINT, -0.48, 0.48, -0.48, 0.34, -0.5, 0.30, "loaf")
    b.part(PRINT, "loaf")
    b.cyl(0, -0.07, 0.24, 0.48, 0.82, M, "Y", 12, bevel=0)
    for v in b.bm.verts:
        if v.co.z > 0.31:
            v.co.z = 0.31 + (v.co.z - 0.31) * 0.46
    b.part(BODY)
    b.cyl(0, 0.42, 0.0, 0.34, 0.16, M, "Y", 8, bevel=0, radius2=0.10)


def buns(b):
    """Rolls in a clear printed bag."""
    for x in (-0.25, 0.25):
        for y in (-0.31, 0.0, 0.31):
            b.part(CONTENTS)
            b.blob(x, y, -0.06, 0.25, 0.19, 0.42, M, 1)
    b.slab(SLEEVE, -0.24, 0.24, -0.5, 0.5, -0.30, 0.42)


def eggs(b):
    """A moulded egg box with a printed label over the lid."""
    b.slab(BODY, -0.5, 0.5, -0.5, 0.5, -0.5, 0.0, bevel=0.05)
    b.slab(BODY, -0.47, 0.47, -0.45, 0.45, 0.0, 0.44, bevel=0.10)
    b.slab(SLEEVE, -0.24, 0.24, -0.505, 0.505, -0.20, 0.5)


def sandwich(b):
    """A card wedge with the cut face of the sandwich showing in its window."""
    b.part(PRINT)
    v = [b.bm.verts.new(c) for c in ((-0.5, -0.5, -0.5), (-0.5, 0.5, -0.5), (-0.5, 0.5, 0.5), (0.5, -0.5, -0.5), (0.5, 0.5, -0.5), (0.5, 0.5, 0.5),
                                     (-0.5, -0.5, -0.38), (0.5, -0.5, -0.38))]
    for f in ((0, 6, 2, 1), (3, 4, 5, 7), (6, 7, 5, 2), (0, 3, 7, 6), (1, 2, 5, 4), (0, 1, 4, 3)):
        b.bm.faces.new([v[i] for i in f])
    b._paint(v, M)


def herb(b):
    """A pot of growing herbs in a printed cone."""
    b.turned(WRAP, [(-0.5, 0.30), (0.05, 0.46)], 10, "spray")
    rng = random.Random(5)
    for i in range(8):
        a = i * 2.4
        b.part(LEAF)
        b.blob(0.26 * math.cos(a) * (i % 3) / 2, 0.26 * math.sin(a) * (i % 3) / 2, 0.20 + rng.uniform(-0.05, 0.16), 0.20, 0.20, 0.14, M, 1)


def sixpack(b):
    """Six bottles under printed film."""
    for x in (-0.33, 0.0, 0.33):
        for y in (-0.25, 0.25):
            b.turned(CONTENTS, [(0.0, 0.16), (0.24, 0.15), (0.38, 0.07), (0.42, 0.06)], 8, x=x, y=y, flat=1.5)
            b.turned(CAP, [(0.42, 0.07), (0.5, 0.07)], 6, x=x, y=y, flat=1.5)
    b.slab(PRINT, -0.5, 0.5, -0.5, 0.5, -0.5, 0.06, bevel=0.08)


def cans(b):
    """Cans held in a printed card wrap, their tops showing."""
    for x in (-0.25, 0.25):
        for y in (-0.25, 0.25):
            b.turned(METAL, [(0.30, 0.24), (0.44, 0.24), (0.47, 0.20)], 8, x=x, y=y)
            b.turned(TRAY, [(0.47, 0.06), (0.5, 0.05)], 6, x=x, y=y)
    b.slab(PRINT, -0.5, 0.5, -0.5, 0.5, -0.5, 0.34, bevel=0.03)


def rolls(b):
    """Paper rolls stacked two high in printed film."""
    for x in (-0.25, 0.25):
        for y in (-0.25, 0.25):
            b.turned(WHITE, [(-0.5, 0.245), (0.49, 0.245)], 10, x=x, y=y)
            b.turned(WOOD, [(0.488, 0.08), (0.5, 0.08)], 6, x=x, y=y)
    b.slab(PRINT, -0.5, 0.5, -0.5, 0.5, -0.38, 0.38, bevel=0.09)


def folded(b):
    """Folded clothes or towels with a printed band."""
    for i in range(3):
        b.slab(CONTENTS, -0.5, 0.5, -0.5, 0.5, -0.5 + i * 0.32, -0.20 + i * 0.32, bevel=0.10)
    b.slab(SLEEVE, -0.24, 0.24, -0.51, 0.51, -0.5, 0.49)


def card(b):
    """Goods on a printed hanging card."""
    b.slab(PRINT, -0.5, 0.5, 0.30, 0.42, -0.5, 0.5)
    b.slab(CONTENTS, -0.34, 0.34, -0.45, 0.30, -0.42, -0.06, bevel=0.10)


SHAPES = {"box": box, "bottle": bottle, "can": can, "tin": tin, "jar": jar, "tub": tub, "wine": wine, "spirits": spirits, "pump": pump,
          "squeezy": squeezy, "spray": spray, "aerosol": aerosol, "tube": tube, "carton": carton, "jug": jug, "bag": bag, "pouch": pouch,
          "tray": tray, "meal": meal, "punnet": punnet, "produce": produce, "round": round_, "leafy": leafy, "broccoli": broccoli,
          "bananas": bananas, "log": log, "biscuits": biscuits, "loaf": loaf, "buns": buns, "eggs": eggs, "sandwich": sandwich,
          "herb": herb, "sixpack": sixpack, "cans": cans, "rolls": rolls, "folded": folded, "card": card}


def pack(name):
    reset_scene()
    r = root("SM_Products_Product" + name.title(), 1.0, 1.0, 1.0)
    b = Pack("Pack")
    SHAPES[name](b)
    b.tag = None
    triangles = sum(len(f.verts) - 2 for f in b.bm.faces)
    outside = max(max(abs(v.co.x), abs(v.co.y), abs(v.co.z)) for v in b.bm.verts)
    b.build(r)
    finish_wall("Products", f"product_{name}")
    print(f"[pack] {name}: {triangles} triangles, reaches {outside:.3f}")


if __name__ == "__main__":
    try:
        only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
        for shape in only or SHAPES:
            pack(shape)
    except Exception:
        import traceback
        traceback.print_exc()
        sys.exit(1)
