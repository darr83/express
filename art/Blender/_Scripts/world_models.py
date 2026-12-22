"""
Supermarket Tycoon - people, vehicles and the neighbourhood.

The models that bring the store to life: the shared customer and staff figure, the shopping trolley and
basket, cars and vans, and the trees, houses and street furniture around the plot. They use the helpers
and conventions of generate_placeholders.py. Run from the repository root:

    blender -b --factory-startup -P art/Blender/_Scripts/world_models.py [-- name ...]
"""

import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import generate_placeholders as gp
from generate_placeholders import MeshBuilder, MATERIALS, finish_wall, reset_scene, root

MATERIALS.update({
    # The game recolours M_CarPaint for each vehicle.
    "M_CarPaint":     (0.80, 0.80, 0.80, 1.0, 0.25, 0.28, 0.0),
    "M_CarGlass":     (0.035, 0.05, 0.065, 1.0, 0.0, 0.08, 0.0),
    "M_HeadLight":    (0.70, 0.72, 0.74, 1.0, 0.1, 0.12, 0.0),
    "M_TailLight":    (0.62, 0.02, 0.02, 1.0, 0.0, 0.25, 0.4),
    "M_Plate":        (0.90, 0.88, 0.70, 1.0, 0.0, 0.50, 0.0),
    "M_Bark":         (0.10, 0.06, 0.035, 1.0, 0.0, 0.95, 0.0),
    "M_BarkPale":     (0.62, 0.60, 0.55, 1.0, 0.0, 0.90, 0.0),
    # The game tints these three with the seasons.
    "M_Foliage":      (0.045, 0.115, 0.022, 1.0, 0.0, 0.90, 0.0),
    "M_FoliageLight": (0.085, 0.175, 0.035, 1.0, 0.0, 0.90, 0.0),
    "M_Evergreen":    (0.022, 0.075, 0.035, 1.0, 0.0, 0.92, 0.0),
    "M_HouseBrick":   (0.27, 0.095, 0.055, 1.0, 0.0, 0.92, 0.0),
    "M_HouseRender":  (0.62, 0.57, 0.47, 1.0, 0.0, 0.90, 0.0),
    "M_RoofTile":     (0.12, 0.060, 0.045, 1.0, 0.0, 0.88, 0.0),
    "M_RoofSlate":    (0.065, 0.075, 0.095, 1.0, 0.0, 0.80, 0.0),
    "M_HouseTrim":    (0.88, 0.88, 0.85, 1.0, 0.0, 0.55, 0.0),
    "M_HouseWindow":  (0.10, 0.14, 0.18, 1.0, 0.0, 0.10, 0.0),    # lit from inside after dark
    "M_DoorRed":      (0.40, 0.04, 0.05, 1.0, 0.0, 0.45, 0.0),
    "M_DoorBlue":     (0.05, 0.13, 0.28, 1.0, 0.0, 0.45, 0.0),
    "M_LampHead":     (1.00, 0.86, 0.62, 1.0, 0.0, 0.30, 0.3),
    "M_TrolleyWire":  (0.60, 0.63, 0.66, 1.0, 0.45, 0.32, 0.0),
    "M_BasketGreen":  (0.03, 0.30, 0.16, 1.0, 0.0, 0.45, 0.0),
})


# --------------------------------------------------------------------------------------------
# People
# --------------------------------------------------------------------------------------------

# One figure stands for everybody. The people shader (godot/Assets/Shaders/person.gdshader) reads two numbers
# from each face's UV:
#   U = (limb + 16 * group + 0.5) / 256     which joint moves it, and which optional set of parts it belongs to
#   V = (part + 0.5) / 16                   what it is made of, and so how it is coloured
# Optional groups (hair styles, a skirt, a jacket, a cap, glasses, a beard) are folded away for people without them.
BODY, THIGH_L, THIGH_R, ARM_L, ARM_R, SHIN_L, SHIN_R, FORE_L, FORE_R, HEAD = range(10)
TOP, TROUSERS, SKIN, HAIR, SHOES, SLEEVE, CUFF, EYE, BROW, SKIRT, JACKET, CAP, GLASSES, SHIN, MOUTH = range(15)
ALWAYS, HAIR_SHORT, HAIR_LONG, HAIR_BUN, HAIR_CURLY, HAIR_THIN, G_SKIRT, G_JACKET, G_CAP, G_GLASSES, G_BEARD = range(11)

HIP, KNEE, SHOULDER, ELBOW = 0.88, 0.47, 1.39, 1.10


def person():
    """The shared customer and staff figure, 1.74 m tall, facing -Y, arms by the sides."""
    reset_scene()
    r = root("SM_Characters_Person", 0.5, 0.5, 1.74)
    b = MeshBuilder("Person")

    def tag(limb, part, group=ALWAYS):
        b.tag = ((limb + 16 * group + 0.5) / 256.0, (part + 0.5) / 16.0)

    m = "M_Person"
    for side, thigh, shin, arm, fore in ((-1, THIGH_L, SHIN_L, ARM_L, FORE_L), (1, THIGH_R, SHIN_R, ARM_R, FORE_R)):
        x = side * 0.088
        # Shoes: a rounded toe and a flat sole.
        tag(shin, SHOES)
        b.box(x - 0.048, x + 0.048, -0.10, 0.075, 0.0, 0.085, m, bevel=0.022)
        b.blob(x, -0.115, 0.036, 0.050, 0.075, 0.036, m)
        tag(shin, SHIN)
        b.loft(x, 0.0, [(0.065, 0.047, 0.056), (0.22, 0.055, 0.062), (0.38, 0.060, 0.066), (KNEE + 0.01, 0.060, 0.066)], m, 10)
        tag(thigh, TROUSERS)
        b.blob(x, 0.0, KNEE, 0.0615, 0.0675, 0.062, m)
        b.loft(x, 0.0, [(KNEE - 0.005, 0.061, 0.067), (0.66, 0.074, 0.081), (0.80, 0.086, 0.094), (HIP + 0.02, 0.088, 0.098)], m, 10)

        ax = side * 0.232
        tag(arm, SLEEVE)
        b.blob(ax - side * 0.012, 0.0, SHOULDER - 0.004, 0.064, 0.066, 0.062, m)
        b.loft(ax, 0.0, [(1.215, 0.049, 0.053), (1.30, 0.053, 0.058), (SHOULDER, 0.056, 0.061)], m, 10)
        tag(arm, CUFF)
        b.loft(ax, 0.0, [(ELBOW - 0.005, 0.041, 0.044), (1.225, 0.045, 0.049)], m, 10)
        b.blob(ax, 0.0, ELBOW, 0.0415, 0.0445, 0.043, m, 1)
        tag(fore, CUFF)
        b.loft(ax, -0.004, [(0.90, 0.031, 0.035), (1.00, 0.037, 0.041), (ELBOW + 0.005, 0.041, 0.044)], m, 10)
        tag(fore, SKIN)
        b.loft(ax, -0.006, [(0.875, 0.026, 0.030), (0.905, 0.028, 0.032)], m, 8)
        b.blob(ax, -0.010, 0.835, 0.028, 0.042, 0.056, m)
        b.blob(ax - side * 0.018, -0.040, 0.852, 0.013, 0.018, 0.030, m, 1)      # thumb

    # Hips and trunk.
    tag(BODY, TROUSERS)
    b.loft(0.0, 0.0, [(0.80, 0.120, 0.080), (0.86, 0.168, 0.108), (0.93, 0.170, 0.110), (0.985, 0.158, 0.102)], m, 16)
    tag(BODY, TOP)
    b.loft(0.0, 0.0, [(0.945, 0.171, 0.112), (0.965, 0.172, 0.113), (1.08, 0.160, 0.104), (1.20, 0.172, 0.110), (1.32, 0.190, 0.114),
                      (1.395, 0.182, 0.102), (1.435, 0.128, 0.080), (1.462, 0.066, 0.060)], m, 16)
    # Neck and head.
    tag(BODY, SKIN)
    b.loft(0.0, 0.004, [(1.43, 0.054, 0.056), (1.54, 0.048, 0.052)], m, 10)
    tag(HEAD, SKIN)
    b.loft(0.0, -0.004, [(1.492, 0.040, 0.050), (1.512, 0.068, 0.080), (1.545, 0.088, 0.100), (1.60, 0.099, 0.111), (1.655, 0.101, 0.113),
                         (1.70, 0.090, 0.102), (1.733, 0.058, 0.066), (1.744, 0.020, 0.024)], m, 16)
    b.blob(0.0, -0.116, 1.598, 0.014, 0.019, 0.022, m, 1)                          # nose
    for side in (-1, 1):
        b.blob(side * 0.101, 0.006, 1.607, 0.012, 0.022, 0.028, m, 1)              # ears
        tag(HEAD, EYE)
        b.blob(side * 0.038, -0.1025, 1.628, 0.0125, 0.008, 0.0165, m, 1)
        tag(HEAD, BROW)
        b.box(side * 0.038 - 0.019, side * 0.038 + 0.019, -0.112, -0.094, 1.655, 1.662, m, bevel=0)
        tag(HEAD, SKIN)
    tag(HEAD, MOUTH)
    b.box(-0.022, 0.022, -0.1125, -0.09, 1.556, 1.563, m, bevel=0)

    # Hair styles. Each is a shell just outside the head, open at the face.
    def shell(group, low_back, extra=0.0):
        tag(HEAD, HAIR, group)
        b.loft(0.0, 0.020, [(low_back, 0.088, 0.086), (1.60, 0.106 + extra, 0.104 + extra), (1.665, 0.111 + extra, 0.112 + extra)], m, 14)
        b.loft(0.0, 0.004, [(1.664, 0.110 + extra, 0.124 + extra), (1.712, 0.100 + extra, 0.115 + extra), (1.748 + extra, 0.066, 0.078),
                            (1.763 + extra, 0.022, 0.028)], m, 14)

    shell(HAIR_SHORT, 1.555)
    b.blob(0.045, -0.088, 1.694, 0.052, 0.036, 0.024, m, 1)                        # a swept fringe
    shell(HAIR_LONG, 1.50, 0.004)
    b.loft(0.0, 0.062, [(1.33, 0.080, 0.030), (1.40, 0.108, 0.044), (1.52, 0.114, 0.060), (1.62, 0.112, 0.066)], m, 12)
    for side in (-1, 1):
        b.loft(side * 0.098, 0.010, [(1.42, 0.015, 0.034), (1.52, 0.021, 0.050), (1.66, 0.020, 0.060)], m, 8)
    shell(HAIR_BUN, 1.54)
    b.blob(0.0, 0.118, 1.700, 0.050, 0.048, 0.050, m)
    tag(HEAD, HAIR, HAIR_CURLY)
    curls = random.Random(4)
    for i in range(30):
        a, h = curls.uniform(0, math.tau), curls.uniform(-0.25, 1.0)
        ring = math.sqrt(max(0.0, 1 - max(h, 0) ** 2))
        y = 0.02 + 0.105 * ring * math.sin(a)
        z = 1.652 + 0.105 * h
        if y < -0.05 and z < 1.69:
            continue
        b.blob(0.105 * ring * math.cos(a), y, z, 0.043, 0.043, 0.040, m, 1)
    b.blob(0.0, 0.018, 1.668, 0.108, 0.108, 0.095, m)
    tag(HEAD, HAIR, HAIR_THIN)
    b.loft(0.0, 0.024, [(1.555, 0.086, 0.082), (1.60, 0.104, 0.099), (1.655, 0.1065, 0.103)], m, 14)

    # Clothes some people wear.
    tag(BODY, SKIRT, G_SKIRT)
    b.loft(0.0, 0.0, [(0.50, 0.215, 0.190), (0.70, 0.200, 0.160), (0.88, 0.180, 0.120), (0.975, 0.164, 0.107)], m, 18)
    tag(BODY, JACKET, G_JACKET)
    b.loft(0.0, 0.012, [(0.86, 0.186, 0.122), (0.97, 0.182, 0.118), (1.10, 0.172, 0.112), (1.22, 0.182, 0.117), (1.33, 0.199, 0.121),
                        (1.405, 0.190, 0.109), (1.445, 0.134, 0.088)], m, 16)
    tag(BODY, TOP, G_JACKET)
    b.box(-0.050, 0.050, -0.119, -0.060, 0.93, 1.425, m, bevel=0.012)              # the shirt showing between the lapels
    tag(HEAD, CAP, G_CAP)
    b.loft(0.0, 0.006, [(1.660, 0.112, 0.122), (1.705, 0.108, 0.118), (1.750, 0.076, 0.084), (1.768, 0.028, 0.030)], m, 14)
    b.box(-0.075, 0.075, -0.205, -0.090, 1.660, 1.670, m, bevel=0.004)
    tag(HEAD, GLASSES, G_GLASSES)
    for side in (-1, 1):
        b.box(side * 0.040 - 0.026, side * 0.040 + 0.026, -0.121, -0.116, 1.609, 1.647, m, bevel=0.004)
        b.box(side * 0.1005 - 0.003, side * 0.1005 + 0.003, -0.110, 0.005, 1.630, 1.637, m, bevel=0)
    b.box(-0.016, 0.016, -0.121, -0.117, 1.630, 1.636, m, bevel=0)
    tag(HEAD, HAIR, G_BEARD)
    b.loft(0.0, -0.018, [(1.487, 0.040, 0.058), (1.512, 0.072, 0.086), (1.545, 0.091, 0.099), (1.572, 0.096, 0.095)], m, 14)

    b.tag = None
    b.build(r)
    finish_wall("Characters", "person")


def wire_basket(b, x0, x1, y0, y1, z0, z1, mat, bars=6, wire=0.006, taper=0.0):
    """An open-topped basket of thin bars."""
    for i in range(bars + 1):
        t = i / bars
        x = x0 + (x1 - x0) * t
        y = y0 + (y1 - y0) * t
        for yy in (y0, y1):
            b.box(x - wire, x + wire, yy - wire, yy + wire, z0, z1, mat, bevel=0)
        for xx in (x0, x1):
            b.box(xx - wire, xx + wire, y - wire, y + wire, z0, z1, mat, bevel=0)
        b.box(x - wire, x + wire, y0, y1, z0 - wire, z0 + wire, mat, bevel=0)
    for t in (0.0, 0.33, 0.66, 1.0):
        z = z0 + (z1 - z0) * t
        for yy in (y0, y1):
            b.box(x0, x1, yy - wire, yy + wire, z - wire, z + wire, mat, bevel=0)
        for xx in (x0, x1):
            b.box(xx - wire, xx + wire, y0, y1, z - wire, z + wire, mat, bevel=0)


def shopping_trolley():
    """A trolley as customers push it: handle towards +Y, nose towards -Y, origin under the handle."""
    reset_scene()
    r = root("SM_Props_ShoppingTrolley", 0.5, 1.0, 1.02)
    b = MeshBuilder("Trolley")
    wire_basket(b, -0.22, 0.22, -0.86, -0.10, 0.56, 0.92, "M_TrolleyWire", 7)
    b.cyl(0, 0.0, 0.99, 0.016, 0.50, "M_AccentGreen", "X", 10)
    for x in (-0.235, 0.235):
        b.box(x - 0.011, x + 0.011, -0.12, 0.012, 0.90, 0.925, "M_Steel", bevel=0)
        b.box(x - 0.011, x + 0.011, -0.012, 0.012, 0.91, 1.00, "M_Steel", bevel=0)
        b.box(x - 0.011, x + 0.011, -0.14, -0.115, 0.14, 0.92, "M_Steel", bevel=0)
        b.box(x - 0.011, x + 0.011, -0.80, -0.12, 0.13, 0.155, "M_Steel", bevel=0)
        for y in (-0.76, -0.14):
            b.cyl(x, y, 0.055, 0.055, 0.030, "M_PlasticBlack", "X", 12)
            b.box(x - 0.018, x + 0.018, y - 0.014, y + 0.014, 0.06, 0.14, "M_Steel", bevel=0)
    b.box(-0.20, 0.20, -0.20, -0.105, 0.80, 0.905, "M_AccentRed")                  # the child seat flap
    b.build(r)
    finish_wall("Props", "shopping_trolley")


def shopping_basket():
    """A hand basket hanging from its handle. The origin is at the handle."""
    reset_scene()
    r = root("SM_Props_ShoppingBasket", 0.4, 0.3, 0.3)
    b = MeshBuilder("Basket")
    x, y, z0, z1, t = 0.115, 0.19, -0.30, -0.13, 0.010
    b.box(-x, x, -y, y, z0, z0 + t, "M_BasketGreen", bevel=0)
    for s in (-1, 1):
        b.box(s * x - t / 2, s * x + t / 2, -y, y, z0, z1, "M_BasketGreen", bevel=0)
        b.box(-x, x, s * y - t / 2, s * y + t / 2, z0, z1, "M_BasketGreen", bevel=0)
        b.box(s * x - 0.012, s * x + 0.012, -y - 0.012, y + 0.012, z1 - 0.012, z1 + 0.010, "M_BasketGreen", bevel=0.003)
        b.box(-x - 0.012, x + 0.012, s * y - 0.012, s * y + 0.012, z1 - 0.012, z1 + 0.010, "M_BasketGreen", bevel=0.003)
        b.box(-0.008, 0.008, s * y - 0.008, s * y + 0.008, z1, 0.0, "M_MetalDark", bevel=0)
    b.box(-0.012, 0.012, -y, y, -0.012, 0.012, "M_MetalDark", bevel=0.004)
    b.build(r)
    finish_wall("Props", "shopping_basket")


# --------------------------------------------------------------------------------------------
# Vehicles (front towards -Y)
# --------------------------------------------------------------------------------------------

def side_profile(b, outline, x_low, x_high, mat, tumble=0.0, waist=0.0):
    """A body pressed from a side view: outline is (y, z) pairs clockwise. Above the waist it leans in by tumble."""
    def lean(z):
        return tumble * max(0.0, z - waist)
    left = [b.bm.verts.new((x_low + lean(z), y, z)) for y, z in outline]
    right = [b.bm.verts.new((x_high - lean(z), y, z)) for y, z in outline]
    faces = [b.bm.faces.new(left), b.bm.faces.new(list(reversed(right)))]
    n = len(outline)
    for i in range(n):
        j = (i + 1) % n
        faces.append(b.bm.faces.new((left[j], left[i], right[i], right[j])))
    edges = {e for f in faces for e in f.edges}
    verts = b._chamfer(edges, 0.045)
    b._paint(list(verts) + [v for v in left + right if v.is_valid], mat)


def wheels(b, half_width, axles, radius=0.31):
    for y in axles:
        for s in (-1, 1):
            x = s * (half_width - 0.10)
            b.cyl(x, y, radius, radius, 0.21, "M_Tyre", "X", 20, bevel=0.03)
            b.cyl(x + s * 0.10, y, radius, radius * 0.66, 0.03, "M_Steel", "X", 14)
            b.cyl(x + s * 0.108, y, radius, radius * 0.18, 0.03, "M_MetalDark", "X", 8)
            b.cyl(x - s * 0.02, y, radius + 0.01, radius + 0.055, 0.20, "M_PlasticBlack", "X", 20, bevel=0)   # wheel arch


def lamps(b, half_width, front, back, z):
    for s in (-1, 1):
        x = s * (half_width - 0.24)
        b.box(x - 0.17, x + 0.17, front - 0.015, front + 0.10, z - 0.06, z + 0.06, "M_HeadLight", bevel=0.02)
        b.box(x - 0.13, x + 0.13, back - 0.10, back + 0.015, z + 0.02, z + 0.18, "M_TailLight", bevel=0.02)
    b.box(-0.26, 0.26, front - 0.02, front + 0.02, z - 0.26, z - 0.15, "M_HouseTrim", bevel=0)
    b.box(-0.26, 0.26, back - 0.02, back + 0.02, z - 0.16, z - 0.05, "M_Plate", bevel=0)


def windscreens(b, panes, inset, mat="M_CarGlass"):
    """Flat panes given as four corners each, pushed out a little so they sit on the body."""
    for corners in panes:
        verts = [b.bm.verts.new(c) for c in corners]
        b.bm.faces.new(verts)
        b._paint(verts, mat)


def car(name, node, length, height, roof_front, roof_back, tail_high, bonnet):
    """A family car. The roof runs from roof_front to roof_back; tail_high makes it a hatchback or an estate."""
    reset_scene()
    w = 1.76
    half, f, k = w / 2, -length / 2, length / 2
    r = root(node, w, length, height)
    b = MeshBuilder("Car")
    waist = 0.90
    # Lower body.
    side_profile(b, [(f, 0.30), (f + 0.02, 0.62), (f + 0.16, 0.74), (bonnet, waist - 0.02), (k - 0.10, waist + 0.02), (k, 0.80), (k, 0.34), (k - 0.10, 0.24), (f + 0.12, 0.22)],
                 -half, half, "M_CarPaint")
    # Glasshouse: dark all round, with a painted roof and pillars.
    base_front, base_back = bonnet - 0.02, (k - 0.10 if tail_high else k - 0.62)
    side_profile(b, [(base_front, waist - 0.05), (roof_front, height - 0.06), (roof_back, height - 0.06), (base_back, waist - 0.05)],
                 -half + 0.07, half - 0.07, "M_CarGlass", tumble=0.26, waist=waist)
    b.box(-half + 0.22, half - 0.22, roof_front - 0.04, roof_back + 0.06, height - 0.085, height, "M_CarPaint", bevel=0.03)
    mid = (roof_front + roof_back) / 2
    for s in (-1, 1):
        for y in (mid - 0.02, base_back - 0.42):
            low, high = s * (half - 0.064), s * (half - 0.064 - 0.26 * (height - 0.07 - waist))
            windscreens(b, [((low, y - 0.045, waist - 0.02), (low, y + 0.045, waist - 0.02), (high, y + 0.040, height - 0.07), (high, y - 0.040, height - 0.07))], 0.0, "M_CarPaint")
        b.box(s * half - 0.03, s * half + 0.015, mid - 0.62, mid - 0.46, 0.76, 0.79, "M_MetalDark", bevel=0)     # door handles
        b.box(s * half - 0.03, s * half + 0.015, mid + 0.30, mid + 0.46, 0.76, 0.79, "M_MetalDark", bevel=0)
        b.box(s * (half + 0.06) - 0.07, s * (half + 0.06) + 0.07, bonnet + 0.14, bonnet + 0.26, waist, waist + 0.13, "M_CarPaint", bevel=0.03)
        b.box(s * half - 0.02, s * half + 0.012, f + 1.15, k - 1.15, 0.26, 0.36, "M_PlasticBlack", bevel=0)       # sill
    b.box(-half + 0.30, half - 0.30, f - 0.012, f + 0.03, 0.38, 0.56, "M_PlasticBlack", bevel=0.01)              # grille
    lamps(b, half, f, k, 0.58)
    wheels(b, half, (f + 0.78, k - 0.74))
    b.build(r)
    finish_wall("Vehicles", name)


def van():
    reset_scene()
    w, length, height = 1.96, 4.9, 2.05
    half, f, k = w / 2, -length / 2, length / 2
    r = root("SM_Vehicle_Van", w, length, height)
    b = MeshBuilder("Van")
    side_profile(b, [(f, 0.32), (f + 0.02, 0.80), (f + 0.62, 1.10), (f + 1.12, height - 0.10), (f + 1.35, height), (k - 0.05, height), (k, height - 0.12), (k, 0.34), (f + 0.10, 0.26)],
                 -half, half, "M_CarPaint", tumble=0.05, waist=1.1)
    windscreens(b, [((-half + 0.16, f + 0.625, 1.13), (half - 0.16, f + 0.625, 1.13), (half - 0.22, f + 1.055, 1.86), (-half + 0.22, f + 1.055, 1.86))], 0.0)
    for s in (-1, 1):
        x = s * (half + 0.004)
        b.box(min(x, x - s * 0.05), max(x, x - s * 0.05), f + 1.10, f + 1.85, 1.14, 1.72, "M_CarGlass", bevel=0.01)
        b.box(s * (half + 0.08) - 0.07, s * (half + 0.08) + 0.07, f + 0.98, f + 1.08, 1.12, 1.36, "M_PlasticBlack", bevel=0.02)
        b.box(s * half - 0.01, s * half + 0.010, f + 2.0, k - 0.4, 0.78, 0.82, "M_MetalDark", bevel=0)
    b.box(-half + 0.28, half - 0.28, f - 0.012, f + 0.03, 0.42, 0.66, "M_PlasticBlack", bevel=0.01)
    lamps(b, half, f, k, 0.80)
    wheels(b, half, (f + 0.86, k - 0.95), 0.34)
    b.build(r)
    finish_wall("Vehicles", "van")


# --------------------------------------------------------------------------------------------
# The neighbourhood
# --------------------------------------------------------------------------------------------

def tree(name, seed, height, spread, trunk, light=0.35, bark="M_Bark"):
    """A broad-leaved tree: a leaning trunk, a few boughs, and foliage in overlapping clumps."""
    reset_scene()
    r = root("SM_Nature_" + name.title().replace("_", ""), spread, spread, height)
    b = MeshBuilder("Tree")
    rng = random.Random(seed)
    fork = height * trunk
    b.loft(0, 0, [(0, 0.20, 0.20), (0.25, 0.14, 0.14), (fork, 0.10, 0.10), (height * 0.72, 0.04, 0.04)], bark, 8)
    crown = height - fork * 0.85
    middle = fork * 0.85 + crown * 0.48
    for i in range(15):
        a = i * 2.399963
        h = rng.uniform(-0.85, 0.95)
        ring = math.sqrt(1 - h * h) * rng.uniform(0.55, 0.85)
        size = spread * rng.uniform(0.18, 0.27)
        x, y = math.cos(a) * ring * spread * 0.40, math.sin(a) * ring * spread * 0.40
        lump(b, rng, x, y, middle + h * crown * 0.38, size, size * 0.86, "M_FoliageLight" if h > 1 - 2 * light else "M_Foliage")
    lump(b, rng, 0, 0, middle, spread * 0.33, crown * 0.42, "M_Foliage")
    b.build(r)
    finish_wall("Nature", name)


def lump(b, rng, x, y, z, radius, height, mat):
    """A clump of leaves: a ball with a rough surface."""
    before = set(b.bm.verts)
    b.blob(x, y, z, radius, radius, height, mat, 2)
    for v in b.bm.verts:
        if v not in before:
            k = rng.uniform(0.95, 1.06)
            v.co.x = x + (v.co.x - x) * k
            v.co.y = y + (v.co.y - y) * k
            v.co.z = z + (v.co.z - z) * k


def tree_oak():
    tree("tree_oak", 3, 6.4, 5.2, 0.30)


def tree_round():
    tree("tree_round", 8, 5.0, 3.6, 0.34, 0.45)


def tree_birch():
    tree("tree_birch", 5, 6.8, 2.9, 0.28, 0.6, "M_BarkPale")


def tree_pine():
    reset_scene()
    r = root("SM_Nature_TreePine", 3.0, 3.0, 7.4)
    b = MeshBuilder("Tree")
    rng = random.Random(2)
    b.loft(0, 0, [(0, 0.17, 0.17), (1.2, 0.12, 0.12), (6.4, 0.04, 0.04)], "M_Bark", 8)
    for i in range(6):
        z, rad = 0.9 + i * 1.02, 1.5 - i * 0.22
        before = set(b.bm.verts)
        b.loft(0, 0, [(z, rad, rad), (z + 0.35, rad * 0.72, rad * 0.72), (z + 1.55, 0.07, 0.07)], "M_Evergreen", 12)
        for v in b.bm.verts:
            if v not in before and v.co.z < z + 0.01:
                k = rng.uniform(0.82, 1.10)
                v.co.x *= k
                v.co.y *= k
                v.co.z -= rng.uniform(0.0, 0.18)
    b.build(r)
    finish_wall("Nature", "tree_pine")


def bush():
    reset_scene()
    r = root("SM_Nature_Bush", 1.4, 1.4, 1.0)
    b = MeshBuilder("Bush")
    rng = random.Random(6)
    for x, y, z, s in ((0, 0, 0.42, 0.52), (0.38, 0.12, 0.34, 0.38), (-0.36, 0.10, 0.36, 0.40), (0.05, -0.34, 0.32, 0.36), (-0.08, 0.36, 0.34, 0.36)):
        lump(b, rng, x, y, z, s, min(s * 0.9, z), "M_FoliageLight" if s < 0.38 else "M_Foliage")
    for v in b.bm.verts:
        v.co.z = max(0.0, v.co.z)
    b.build(r)
    finish_wall("Nature", "bush")


def hedge():
    """Two metres of clipped hedge, to be laid end to end along X."""
    reset_scene()
    r = root("SM_Nature_Hedge", 2.0, 0.6, 1.1)
    b = MeshBuilder("Hedge")
    rng = random.Random(9)
    b.box(-1.0, 1.0, -0.26, 0.26, 0.0, 1.0, "M_Foliage", bevel=0.08)
    for i in range(16):
        lump(b, rng, rng.uniform(-0.9, 0.9), rng.uniform(-0.18, 0.18), rng.uniform(0.35, 0.92), 0.15, 0.13, "M_FoliageLight" if i % 3 == 0 else "M_Foliage")
    b.build(r)
    finish_wall("Nature", "hedge")


def gable_roof(b, x0, x1, y0, y1, z, rise, mat, over=0.35, thick=0.14):
    """A pitched roof with its ridge along X, and the walls of the gables filled in by the caller."""
    ym = (y0 + y1) / 2
    slope = rise / (ym - y0)
    for s in (-1, 1):
        edge = y0 - over if s < 0 else y1 + over
        low = z - over * slope
        pts = [(edge, low), (ym, z + rise), (ym, z + rise + thick), (edge, low + thick)]
        verts = [[b.bm.verts.new((x, y, zz)) for y, zz in pts] for x in (x0 - over, x1 + over)]
        for i in range(4):
            j = (i + 1) % 4
            b.bm.faces.new((verts[0][i], verts[0][j], verts[1][j], verts[1][i]))
        b.bm.faces.new(verts[0])
        b.bm.faces.new(verts[1])
        b._paint(verts[0] + verts[1], mat)
    b.box(x0 - over, x1 + over, ym - 0.09, ym + 0.09, z + rise + thick - 0.05, z + rise + thick + 0.07, mat)


def gable_wall(b, x0, x1, y0, y1, z, rise, mat):
    ym = (y0 + y1) / 2
    ends = [[b.bm.verts.new(c) for c in ((x, y0, z), (x, y1, z), (x, ym, z + rise))] for x in (x0, x1)]
    b.bm.faces.new(ends[0])
    b.bm.faces.new(ends[1])
    for i in range(3):
        j = (i + 1) % 3
        b.bm.faces.new((ends[0][i], ends[0][j], ends[1][j], ends[1][i]))
    b._paint(ends[0] + ends[1], mat)


def house_window(b, x, y, z, w, h, facing=-1):
    """A casement window on a wall that faces -Y (facing = -1) or +Y."""
    out = facing
    def slab(x0, x1, depth0, depth1, z0, z1, mat):
        ya, yb = y + out * depth0, y + out * depth1
        b.box(x0, x1, min(ya, yb), max(ya, yb), z0, z1, mat, bevel=0)
    slab(x - w / 2 - 0.06, x + w / 2 + 0.06, -0.02, 0.04, z - 0.06, z + h + 0.06, "M_HouseTrim")
    slab(x - w / 2, x + w / 2, 0.0, 0.05, z, z + h, "M_HouseWindow")
    slab(x - 0.025, x + 0.025, 0.0, 0.065, z, z + h, "M_HouseTrim")
    slab(x - w / 2, x + w / 2, 0.0, 0.065, z + h * 0.68, z + h * 0.68 + 0.04, "M_HouseTrim")
    slab(x - w / 2 - 0.12, x + w / 2 + 0.12, -0.02, 0.12, z - 0.12, z - 0.05, "M_HouseTrim")


def house(name, wall, roof, door, semi):
    """A two-storey British house, front towards -Y. semi makes it a pair sharing a wall."""
    reset_scene()
    units = 2 if semi else 1
    unit = 5.6 if semi else 7.2
    w, d, eaves, rise = unit * units, 7.0, 4.9, 2.1
    r = root("SM_Nature_" + name.title().replace("_", ""), w, d, eaves + rise)
    b = MeshBuilder("House")
    x0, x1, y0, y1 = -w / 2, w / 2, -d / 2, d / 2
    b.box(x0, x1, y0, y1, 0, eaves, wall, bevel=0.0)
    b.box(x0 - 0.03, x1 + 0.03, y0 - 0.03, y1 + 0.03, 0, 0.35, "M_MetalGrey", bevel=0.0)
    gable_wall(b, x0, x1, y0, y1, eaves, rise, wall)
    gable_roof(b, x0, x1, y0, y1, eaves, rise, roof)
    b.box(x0 - 0.36, x1 + 0.36, y0 - 0.42, y0 - 0.32, eaves - 0.32, eaves - 0.18, "M_HouseTrim", bevel=0)
    b.box(x0 - 0.36, x1 + 0.36, y1 + 0.32, y1 + 0.42, eaves - 0.32, eaves - 0.18, "M_HouseTrim", bevel=0)
    for u in range(units):
        mirror = -1 if u == 0 and semi else 1
        cx = x0 + unit * (u + 0.5)
        dx = cx + mirror * unit * 0.30
        bay = cx - mirror * unit * 0.16
        # A bay window with its own little roof, and the front door under a porch.
        b.box(bay - 1.15, bay + 1.15, y0 - 0.65, y0 + 0.1, 0, 2.45, wall, bevel=0.0)
        b.box(bay - 1.28, bay + 1.28, y0 - 0.80, y0 + 0.1, 2.45, 2.62, roof, bevel=0.03)
        house_window(b, bay, y0 - 0.65, 0.85, 1.9, 1.3)
        b.box(dx - 0.52, dx + 0.52, y0 - 0.05, y0 + 0.05, 0.05, 2.20, "M_HouseTrim", bevel=0)
        b.box(dx - 0.43, dx + 0.43, y0 - 0.09, y0 + 0.05, 0.05, 2.08, door, bevel=0)
        b.box(dx - 0.24, dx + 0.24, y0 - 0.10, y0, 1.45, 1.85, "M_HouseWindow", bevel=0)
        b.box(dx - 0.72, dx + 0.72, y0 - 0.85, y0 + 0.05, 2.30, 2.42, roof, bevel=0.02)
        b.box(dx - 0.60, dx + 0.60, y0 - 0.60, y0, 0, 0.12, "M_MetalGrey", bevel=0)
        house_window(b, bay, y0, 3.05, 1.6, 1.15)
        house_window(b, dx, y0, 3.05, 0.95, 1.15)
        house_window(b, bay, y1, 0.95, 1.8, 1.25, 1)
        house_window(b, dx, y1, 3.05, 0.95, 1.15, 1)
        house_window(b, bay, y1, 3.05, 1.5, 1.15, 1)
    for cx in ((0.0,) if semi else (x1 - 0.8,)):
        b.box(cx - 0.42, cx + 0.42, -0.30, 0.30, eaves + 0.9, eaves + rise + 0.95, "M_HouseBrick", bevel=0.0)
        for s in (-0.2, 0.2):
            b.post(cx + s, 0, eaves + rise + 0.95, eaves + rise + 1.25, 0.11, "M_Terracotta", 10)
    b.build(r)
    finish_wall("Nature", name)


def house_semi():
    house("house_semi", "M_HouseBrick", "M_RoofTile", "M_DoorBlue", True)


def house_detached():
    house("house_detached", "M_HouseRender", "M_RoofSlate", "M_DoorRed", False)


def street_lamp():
    """A street light, its arm reaching towards -Y."""
    reset_scene()
    r = root("SM_Street_Lamp", 0.3, 1.4, 5.6)
    b = MeshBuilder("Lamp")
    b.post(0, 0, 0, 0.9, 0.075, "M_MetalGrey", 10)
    b.post(0, 0, 0.9, 5.5, 0.045, "M_MetalGrey", 10)
    b.box(-0.03, 0.03, -1.0, 0.03, 5.44, 5.50, "M_MetalGrey", bevel=0)
    b.box(-0.12, 0.12, -1.35, -0.72, 5.42, 5.53, "M_MetalGrey", bevel=0.03)
    b.box(-0.09, 0.09, -1.30, -0.78, 5.40, 5.425, "M_LampHead", bevel=0)
    b.build(r)
    finish_wall("Nature", "street_lamp")


ALL = {
    "person": person, "shopping_trolley": shopping_trolley, "shopping_basket": shopping_basket,
    "car_hatch": lambda: car("car_hatch", "SM_Vehicle_CarHatch", 3.95, 1.47, -0.42, 1.22, True, -0.98),
    "car_saloon": lambda: car("car_saloon", "SM_Vehicle_CarSaloon", 4.55, 1.44, -0.40, 0.86, False, -1.05),
    "car_estate": lambda: car("car_estate", "SM_Vehicle_CarEstate", 4.60, 1.52, -0.52, 1.72, True, -1.15),
    "van": van,
    "tree_oak": tree_oak, "tree_round": tree_round, "tree_birch": tree_birch, "tree_pine": tree_pine, "bush": bush, "hedge": hedge,
    "house_semi": house_semi, "house_detached": house_detached, "street_lamp": street_lamp,
}


if __name__ == "__main__":
    try:
        only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
        for asset in only or ALL:
            ALL[asset]()
    except Exception:
        import traceback
        traceback.print_exc()
        sys.exit(1)
