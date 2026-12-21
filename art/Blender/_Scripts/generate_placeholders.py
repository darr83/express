"""
Supermarket Tycoon - placeholder asset generator.

Builds clean, correctly scaled, low-poly placeholder models with Blender's Python API, saves each one
as its own .blend under art/Blender/<Category>/ and exports it as GLB to godot/Assets/Models/<Category>/.

Run from the repository root:

    blender -b --factory-startup -P art/Blender/_Scripts/generate_placeholders.py

Conventions (see PROJECT_ARCHITECTURE.md, "Blender to Godot workflow"):
  * 1 Blender unit = 1 metre, real-world sizes.
  * +Z is up. The FRONT of every object faces Blender -Y (which becomes +Z in Godot).
  * The origin is on the floor at the centre of the footprint.
  * Footprints are exact multiples of 0.5 m, and widths are whole metres, so runs of equipment
    line up with the 1 m floor grid without gaps.
  * A simplified collision mesh is included with Godot's "-convcolonly" name suffix.
  * Empties named ATTACH_* mark shelves and the places where people stand.

These are stand-ins. A hand-modelled asset replaces a placeholder by saving over the same .blend
and re-exporting to the same GLB path: no game data or code changes.
"""

import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", "..", ".."))
BLEND_ROOT = os.path.join(REPO_ROOT, "art", "Blender")
EXPORT_ROOT = os.path.join(REPO_ROOT, "godot", "Assets", "Models")

GRID = 0.5

# name: (r, g, b, alpha, metallic, roughness, emission strength)
MATERIALS = {
    "M_WallPaint":    (0.90, 0.90, 0.88, 1.0, 0.0, 0.85, 0.0),
    "M_Person":       (0.80, 0.80, 0.80, 1.0, 0.0, 0.80, 0.0),
    "M_MetalWhite":   (0.86, 0.87, 0.87, 1.0, 0.0, 0.38, 0.0),   # powder-coated steel
    "M_MetalGrey":    (0.42, 0.45, 0.48, 1.0, 0.35, 0.42, 0.0),
    "M_MetalDark":    (0.09, 0.10, 0.12, 1.0, 0.3, 0.45, 0.0),
    "M_Steel":        (0.74, 0.76, 0.78, 1.0, 1.0, 0.28, 0.0),   # brushed stainless
    "M_PlasticBlack": (0.04, 0.04, 0.05, 1.0, 0.0, 0.55, 0.0),
    "M_Tyre":         (0.03, 0.03, 0.03, 1.0, 0.0, 0.92, 0.0),
    "M_Belt":         (0.025, 0.025, 0.03, 1.0, 0.0, 0.85, 0.0),
    "M_Glass":        (0.72, 0.88, 0.93, 0.22, 0.0, 0.04, 0.0),
    "M_GlassDark":    (0.10, 0.16, 0.20, 0.80, 0.0, 0.04, 0.0),
    "M_AccentBlue":   (0.04, 0.20, 0.52, 1.0, 0.0, 0.35, 0.0),
    "M_AccentRed":    (0.66, 0.06, 0.07, 1.0, 0.0, 0.35, 0.0),
    "M_AccentGreen":  (0.07, 0.40, 0.18, 1.0, 0.0, 0.35, 0.0),
    "M_ShelfEdge":    (0.95, 0.80, 0.16, 1.0, 0.0, 0.50, 0.0),
    "M_Wood":         (0.50, 0.33, 0.18, 1.0, 0.0, 0.62, 0.0),
    "M_Interior":     (0.84, 0.91, 0.95, 1.0, 0.0, 0.40, 0.25),
    "M_Light":        (1.00, 0.97, 0.88, 1.0, 0.0, 0.30, 3.0),
    "M_LightGreen":   (0.30, 1.00, 0.45, 1.0, 0.0, 0.30, 2.5),
    "M_Screen":       (0.12, 0.42, 0.85, 1.0, 0.0, 0.15, 1.6),
    "M_Fabric":       (0.13, 0.15, 0.20, 1.0, 0.0, 0.95, 0.0),
    "M_AccentOrange": (0.88, 0.40, 0.05, 1.0, 0.0, 0.40, 0.0),
    "M_Cardboard":    (0.60, 0.44, 0.27, 1.0, 0.0, 0.88, 0.0),
    "M_Tape":         (0.76, 0.63, 0.42, 1.0, 0.0, 0.45, 0.0),
    "M_Pallet":       (0.68, 0.53, 0.35, 1.0, 0.0, 0.90, 0.0),
    "M_GlassWarm":    (0.98, 0.66, 0.24, 0.55, 0.0, 0.05, 1.2),
    "M_Ice":          (0.86, 0.94, 0.98, 1.0, 0.0, 0.22, 0.0),
    "M_Bread":        (0.78, 0.55, 0.28, 1.0, 0.0, 0.85, 0.0),
    "M_Soil":         (0.16, 0.11, 0.08, 1.0, 0.0, 1.00, 0.0),
    "M_Terracotta":   (0.62, 0.30, 0.18, 1.0, 0.0, 0.80, 0.0),
    "M_Leaf":         (0.13, 0.42, 0.14, 1.0, 0.0, 0.65, 0.0),
    "M_LeafLight":    (0.26, 0.55, 0.18, 1.0, 0.0, 0.65, 0.0),
    "M_ProduceGreen": (0.25, 0.55, 0.18, 1.0, 0.0, 0.80, 0.0),
    "M_ProduceRed":   (0.75, 0.12, 0.10, 1.0, 0.0, 0.70, 0.0),
    "M_ProduceOrange":(0.92, 0.50, 0.08, 1.0, 0.0, 0.70, 0.0),
    "M_ProduceYellow":(0.93, 0.80, 0.18, 1.0, 0.0, 0.70, 0.0),
}


# --------------------------------------------------------------------------------------------
# Helpers
# --------------------------------------------------------------------------------------------

def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0


def material(name):
    """Returns the shared material with the given name, creating it in this file if needed."""
    mat = bpy.data.materials.get(name)
    if mat is not None:
        return mat
    r, g, b, a, metallic, roughness, emission = MATERIALS[name]
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (r, g, b, 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Alpha"].default_value = a
    if emission > 0.0:
        bsdf.inputs["Emission Color"].default_value = (r, g, b, 1.0)
        bsdf.inputs["Emission Strength"].default_value = emission
    if a < 1.0:
        mat.blend_method = "BLEND"
    mat.diffuse_color = (r, g, b, a)
    return mat


class MeshBuilder:
    """Collects boxes, cylinders and rounded blobs into a single mesh with one material slot per material.

    Every hard edge gets a small chamfer and the finished mesh is shaded with face-weighted normals, so
    edges catch the light the way real sheet metal and plastic do instead of looking like paper boxes.
    """

    def __init__(self, name, bevel=True):
        self.name = name
        self.bevel = bevel
        self.boxes = 0
        self.tag = None      # when set, every new face gets this UV: the people shader reads it as (limb, part)
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.slots = []

    def _slot(self, mat):
        if mat not in self.slots:
            self.slots.append(mat)
        return self.slots.index(mat)

    def _paint(self, verts, mat):
        index = self._slot(mat)
        faces = set()
        for v in verts:
            if v.is_valid:
                faces.update(v.link_faces)
        for f in faces:
            f.material_index = index
            f.smooth = True
            if self.tag is not None:
                for loop in f.loops:
                    loop[self.uv].uv = self.tag

    def loft(self, cx, cy, rings, mat, segments=10):
        """A rounded upright form through rings of (z, radius_x, radius_y), capped at both ends."""
        loops = []
        for z, rx, ry in rings:
            loops.append([self.bm.verts.new((cx + rx * math.cos(i * math.tau / segments),
                                             cy + ry * math.sin(i * math.tau / segments), z))
                          for i in range(segments)])
        for lower, upper in zip(loops, loops[1:]):
            for i in range(segments):
                j = (i + 1) % segments
                self.bm.faces.new((lower[i], lower[j], upper[j], upper[i]))
        self.bm.faces.new(list(reversed(loops[0])))
        self.bm.faces.new(loops[-1])
        self._paint([v for loop in loops for v in loop], mat)
        return self

    def _chamfer(self, edges, offset):
        if not self.bevel or offset <= 0.0005:
            return [v for e in edges for v in e.verts]
        result = bmesh.ops.bevel(self.bm, geom=list(edges), offset=offset, offset_type="OFFSET", segments=1,
                                 profile=0.5, affect="EDGES", clamp_overlap=True)
        return result["verts"]

    def box(self, x0, x1, y0, y1, z0, z1, mat, bevel=None):
        """Adds a box spanning the given ranges, in metres. bevel overrides the chamfer width."""
        size = Vector((x1 - x0, y1 - y0, z1 - z0))
        if min(size) <= 0:
            raise ValueError(f"{self.name}: box with non-positive size {tuple(size)}")
        if self.bevel:
            # Each box is a hair bigger than the one before, so two boxes never share a face exactly
            # (which would flicker); parts added later, the details, sit on top. Nothing goes below z0.
            grow = 0.0003 * (self.boxes % 16)
            self.boxes += 1
            x0, x1, y0, y1, z1 = x0 - grow, x1 + grow, y0 - grow, y1 + grow, z1 + grow
            if z0 > grow:
                z0 -= grow
            size = Vector((x1 - x0, y1 - y0, z1 - z0))
        centre = Vector(((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2))
        matrix = Matrix.Translation(centre) @ Matrix.Diagonal((size.x, size.y, size.z, 1.0))
        result = bmesh.ops.create_cube(self.bm, size=1.0, matrix=matrix, calc_uvs=True)
        verts = list(result["verts"])
        smallest = min(size)
        offset = bevel if bevel is not None else min(max(0.005, 0.04 * smallest), 0.02, 0.3 * smallest)
        edges = set()
        for v in verts:
            edges.update(v.link_edges)
        verts += self._chamfer(edges, offset)
        self._paint(verts, mat)
        return self

    def cyl(self, cx, cy, cz, radius, length, mat, axis="Z", segments=16, bevel=None, radius2=None):
        """Adds a cylinder (or a cone frustum when radius2 is given) centred at (cx, cy, cz) along the axis."""
        if radius <= 0 or length <= 0:
            raise ValueError(f"{self.name}: cylinder with non-positive size")
        rotation = Matrix.Identity(4)
        if axis == "X":
            rotation = Matrix.Rotation(1.5707963, 4, "Y")
        elif axis == "Y":
            rotation = Matrix.Rotation(1.5707963, 4, "X")
        matrix = Matrix.Translation((cx, cy, cz)) @ rotation
        result = bmesh.ops.create_cone(self.bm, cap_ends=True, cap_tris=False, segments=segments,
                                       radius1=radius, radius2=radius if radius2 is None else radius2,
                                       depth=length, matrix=matrix, calc_uvs=True)
        verts = list(result["verts"])
        rim = set()
        for v in verts:
            for f in v.link_faces:
                if len(f.verts) > 4:
                    rim.update(f.edges)
        offset = bevel if bevel is not None else min(0.012, 0.25 * radius, 0.3 * length)
        verts += self._chamfer(rim, offset)
        self._paint(verts, mat)
        return self

    def post(self, cx, cy, z0, z1, radius, mat, segments=12):
        """An upright round post from z0 to z1."""
        return self.cyl(cx, cy, (z0 + z1) / 2, radius, z1 - z0, mat, "Z", segments)

    def blob(self, cx, cy, cz, rx, ry, rz, mat, subdivisions=2):
        """A rounded lump (foliage, fruit, loaves): an icosphere scaled to the given radii."""
        matrix = Matrix.Translation((cx, cy, cz)) @ Matrix.Diagonal((rx, ry, rz, 1.0))
        result = bmesh.ops.create_icosphere(self.bm, subdivisions=subdivisions, radius=1.0, matrix=matrix,
                                            calc_uvs=True)
        self._paint(result["verts"], mat)
        return self

    def build(self, parent=None):
        mesh = bpy.data.meshes.new(self.name)
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for slot in self.slots:
            mesh.materials.append(material(slot))
        obj = bpy.data.objects.new(self.name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        if self.bevel:
            # Face-weighted normals keep the big faces flat while the chamfers blend between them.
            mesh.use_auto_smooth = True
            mesh.auto_smooth_angle = 1.0472     # 60 degrees
            modifier = obj.modifiers.new("WeightedNormal", "WEIGHTED_NORMAL")
            modifier.mode = "FACE_AREA"
            modifier.weight = 50
            modifier.keep_sharp = True
        else:
            for polygon in mesh.polygons:
                polygon.use_smooth = False
        if parent is not None:
            obj.parent = parent
        return obj


def collision_box(name, w, d, h, parent=None):
    """A box collider. The '-convcolonly' suffix tells Godot to import it as a convex collision shape."""
    b = MeshBuilder(f"{name}_Collision-convcolonly", bevel=False)
    b.box(-w / 2, w / 2, -d / 2, d / 2, 0, h, "M_MetalGrey")
    return b.build(parent)


def empty(name, location, parent=None):
    obj = bpy.data.objects.new(name, None)
    obj.empty_display_type = "ARROWS"
    obj.empty_display_size = 0.15
    obj.location = location
    bpy.context.scene.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def root(name, w, d, h):
    """The asset's root node. Carries the footprint so tools can validate it."""
    obj = bpy.data.objects.new(name, None)
    obj.empty_display_type = "PLAIN_AXES"
    bpy.context.scene.collection.objects.link(obj)
    obj["footprint_m"] = [w, d]
    obj["height_m"] = h
    return obj


def validate(name, w, d):
    for label, value in (("width", w), ("depth", d)):
        cells = value / GRID
        if abs(cells - round(cells)) > 1e-6:
            raise ValueError(f"{name}: {label} {value} m is not a multiple of {GRID} m")
    for obj in bpy.context.scene.objects:
        if obj.type != "MESH" or "Collision" in obj.name:
            continue
        for v in obj.data.vertices:
            p = obj.matrix_world @ v.co
            if p.z < -1e-6:
                raise ValueError(f"{name}: geometry below the floor in {obj.name}")


def finish(category, name, w, d):
    """Validates, saves the .blend and exports the GLB."""
    validate(name, w, d)
    blend_dir = os.path.join(BLEND_ROOT, category)
    export_dir = os.path.join(EXPORT_ROOT, category)
    os.makedirs(blend_dir, exist_ok=True)
    os.makedirs(export_dir, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(blend_dir, name + ".blend"), compress=True)
    bpy.ops.export_scene.gltf(
        filepath=os.path.join(export_dir, name + ".glb"),
        export_format="GLB",
        export_apply=True,
        export_yup=True,
        export_extras=True,
        export_cameras=False,
        export_lights=False,
        export_animations=False,
    )
    print(f"[generated] {category}/{name}  ({w} x {d} m)")


# --------------------------------------------------------------------------------------------
# Buildings
# --------------------------------------------------------------------------------------------

WALL_H = 3.0
WALL_T = 0.12
DOOR_H = 2.1


def wall_segment():
    """A 1 m wall segment, exactly one grid edge long. The game stretches it where corners need closing."""
    reset_scene()
    name = "wall_segment"
    r = root("SM_Buildings_WallSegment", 1.0, 0.0, WALL_H)
    MeshBuilder("Wall", bevel=False).box(-0.5, 0.5, -WALL_T / 2, WALL_T / 2, 0, WALL_H, "M_WallPaint").build(r)
    finish_wall("Buildings", name)


def finish_wall(category, name):
    # Walls sit on grid lines and have no footprint, so the footprint validation is skipped.
    blend_dir = os.path.join(BLEND_ROOT, category)
    export_dir = os.path.join(EXPORT_ROOT, category)
    os.makedirs(blend_dir, exist_ok=True)
    os.makedirs(export_dir, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(blend_dir, name + ".blend"), compress=True)
    bpy.ops.export_scene.gltf(filepath=os.path.join(export_dir, name + ".glb"), export_format="GLB",
                              export_apply=True, export_yup=True, export_extras=True,
                              export_cameras=False, export_lights=False, export_animations=False)
    print(f"[generated] {category}/{name}")


def door_frame(b, half, frame_mat):
    """Posts and header of a door frame for an opening of total width 2 * half."""
    t = WALL_T / 2 + 0.01
    b.box(-half, -half + 0.05, -t, t, 0, DOOR_H, frame_mat)
    b.box(half - 0.05, half, -t, t, 0, DOOR_H, frame_mat)
    b.box(-half, half, -t, t, DOOR_H - 0.05, DOOR_H, frame_mat)


def lintel(parent, half):
    """The piece of wall above a door. A separate node so the game can hide it in cutaway view."""
    MeshBuilder("Lintel", bevel=False).box(-half, half, -WALL_T / 2, WALL_T / 2, DOOR_H, WALL_H, "M_WallPaint").build(parent)


def door_single():
    reset_scene()
    r = root("SM_Buildings_DoorSingle", 1.0, 0.0, WALL_H)
    b = MeshBuilder("Frame")
    door_frame(b, 0.5, "M_MetalGrey")
    b.box(-0.45, 0.45, -0.02, 0.02, 0.0, DOOR_H - 0.05, "M_Wood")
    b.box(0.32, 0.36, -0.07, 0.07, 0.98, 1.06, "M_Steel")          # handle, both sides
    b.box(-0.30, 0.30, -0.025, 0.025, 1.25, 1.85, "M_Glass")        # vision panel
    b.build(r)
    lintel(r, 0.5)
    empty("ATTACH_Front", (0, -0.5, 0), r)
    finish_wall("Buildings", "door_single")


def door_double():
    reset_scene()
    r = root("SM_Buildings_DoorDouble", 2.0, 0.0, WALL_H)
    b = MeshBuilder("Frame")
    door_frame(b, 1.0, "M_MetalGrey")
    for side in (-1, 1):
        x0, x1 = (-0.95, -0.005) if side < 0 else (0.005, 0.95)
        b.box(x0, x1, -0.02, 0.02, 0.0, DOOR_H - 0.05, "M_MetalWhite")
        hx = -0.10 if side < 0 else 0.06
        b.box(hx, hx + 0.04, -0.07, 0.07, 0.90, 1.20, "M_Steel")
        b.box(x0 + 0.15, x1 - 0.15, -0.025, 0.025, 1.20, 1.85, "M_Glass")
        b.box(x0, x1, -0.03, 0.03, 0.0, 0.25, "M_Steel")           # kick plate
    b.build(r)
    lintel(r, 1.0)
    empty("ATTACH_Front", (0, -0.5, 0), r)
    finish_wall("Buildings", "door_double")


def door_auto_entrance():
    """2 m automatic sliding glass entrance."""
    reset_scene()
    r = root("SM_Buildings_DoorAutoEntrance", 2.0, 0.0, WALL_H)
    b = MeshBuilder("Frame")
    t = WALL_T / 2 + 0.02
    b.box(-1.0, -0.94, -t, t, 0, DOOR_H + 0.2, "M_MetalDark")
    b.box(0.94, 1.0, -t, t, 0, DOOR_H + 0.2, "M_MetalDark")
    b.box(-1.0, 1.0, -t - 0.04, t + 0.04, DOOR_H, DOOR_H + 0.2, "M_MetalDark")   # operator housing
    b.box(-0.08, 0.08, -t - 0.06, -t - 0.04, DOOR_H + 0.06, DOOR_H + 0.14, "M_Screen")  # sensor
    for x0, x1 in ((-0.94, -0.01), (0.01, 0.94)):
        b.box(x0, x1, -0.015, 0.015, 0.06, DOOR_H - 0.04, "M_Glass")
        b.box(x0, x1, -0.025, 0.025, 0.0, 0.06, "M_MetalDark")
        b.box(x0, x1, -0.025, 0.025, DOOR_H - 0.04, DOOR_H, "M_MetalDark")
        b.box(x0, x0 + 0.04, -0.025, 0.025, 0.06, DOOR_H - 0.04, "M_MetalDark")
        b.box(x1 - 0.04, x1, -0.025, 0.025, 0.06, DOOR_H - 0.04, "M_MetalDark")
    b.build(r)
    MeshBuilder("Lintel", bevel=False).box(-1.0, 1.0, -WALL_T / 2, WALL_T / 2, DOOR_H + 0.2, WALL_H, "M_WallPaint").build(r)
    empty("ATTACH_Front", (0, -0.5, 0), r)
    finish_wall("Buildings", "door_auto_entrance")


# --------------------------------------------------------------------------------------------
# Shelving
# --------------------------------------------------------------------------------------------

def gondola_shelves(b, r, x0, x1, y_front, y_back, heights, base_h, prefix):
    """Shelves facing -Y between y_front and y_back, with price strips and attach points."""
    for i, z in enumerate(heights):
        front = y_front if i == 0 else y_front + 0.05     # base shelf is slightly deeper
        b.box(x0, x1, front, y_back, z - 0.03, z, "M_MetalWhite")
        b.box(x0, x1, front - 0.012, front, z - 0.045, z, "M_ShelfEdge")
        empty(f"ATTACH_{prefix}Shelf_{i}", ((x0 + x1) / 2, (front + y_back) / 2, z), r)
    b.box(x0, x1, y_front, y_back, 0, base_h - 0.03, "M_MetalGrey")   # plinth


def gondola_single_1000():
    reset_scene()
    w, d, h = 1.0, 0.5, 1.8
    r = root("SM_Shelving_GondolaSingle_1000", w, d, h)
    b = MeshBuilder("Gondola")
    b.box(-w / 2, w / 2, d / 2 - 0.04, d / 2, 0, h, "M_MetalWhite")                       # back panel
    for x0, x1 in ((-w / 2, -w / 2 + 0.03), (w / 2 - 0.03, w / 2)):
        b.box(x0, x1, d / 2 - 0.10, d / 2, 0, h + 0.02, "M_MetalGrey")                    # uprights
    gondola_shelves(b, r, -w / 2 + 0.03, w / 2 - 0.03, -d / 2 + 0.012, d / 2 - 0.04,
                    [0.18, 0.55, 0.90, 1.25, 1.58], 0.18, "")
    b.build(r)
    collision_box("Gondola", w, d, h, r)
    empty("ATTACH_Customer", (0, -d / 2 - 0.5, 0), r)
    finish("Shelving", "gondola_single_1000", w, d)


def gondola_double_1000():
    reset_scene()
    w, d, h = 1.0, 1.0, 1.6
    r = root("SM_Shelving_GondolaDouble_1000", w, d, h)
    b = MeshBuilder("Gondola")
    b.box(-w / 2, w / 2, -0.02, 0.02, 0, h, "M_MetalWhite")                               # spine
    for x0, x1 in ((-w / 2, -w / 2 + 0.03), (w / 2 - 0.03, w / 2)):
        b.box(x0, x1, -0.08, 0.08, 0, h + 0.02, "M_MetalGrey")
    heights = [0.18, 0.52, 0.86, 1.20]
    gondola_shelves(b, r, -w / 2 + 0.03, w / 2 - 0.03, -d / 2 + 0.012, -0.02, heights, 0.18, "Front")
    # Mirror for the back side: build shelves facing +Y.
    for i, z in enumerate(heights):
        front = d / 2 - 0.012 if i == 0 else d / 2 - 0.062
        b.box(-w / 2 + 0.03, w / 2 - 0.03, 0.02, front, z - 0.03, z, "M_MetalWhite")
        b.box(-w / 2 + 0.03, w / 2 - 0.03, front, front + 0.012, z - 0.045, z, "M_ShelfEdge")
        empty(f"ATTACH_BackShelf_{i}", (0, (0.02 + front) / 2, z), r)
    b.box(-w / 2 + 0.03, w / 2 - 0.03, 0.02, d / 2 - 0.012, 0, 0.15, "M_MetalGrey")
    b.build(r)
    collision_box("Gondola", w, d, h, r)
    empty("ATTACH_Customer", (0, -d / 2 - 0.5, 0), r)
    empty("ATTACH_CustomerBack", (0, d / 2 + 0.5, 0), r)
    finish("Shelving", "gondola_double_1000", w, d)


def gondola_end_1000():
    """End-of-aisle promotional bay with a header board."""
    reset_scene()
    w, d, h = 1.0, 0.5, 1.9
    r = root("SM_Shelving_GondolaEnd_1000", w, d, h)
    b = MeshBuilder("Gondola")
    b.box(-w / 2, w / 2, d / 2 - 0.04, d / 2, 0, 1.6, "M_MetalWhite")
    for x0, x1 in ((-w / 2, -w / 2 + 0.03), (w / 2 - 0.03, w / 2)):
        b.box(x0, x1, d / 2 - 0.10, d / 2, 0, h, "M_MetalGrey")
    gondola_shelves(b, r, -w / 2 + 0.03, w / 2 - 0.03, -d / 2 + 0.012, d / 2 - 0.04, [0.18, 0.55, 0.92, 1.28], 0.18, "")
    b.box(-w / 2, w / 2, d / 2 - 0.08, d / 2 - 0.04, 1.6, h, "M_AccentRed")                # promotional header
    b.build(r)
    collision_box("Gondola", w, d, h, r)
    empty("ATTACH_Customer", (0, -d / 2 - 0.5, 0), r)
    finish("Shelving", "gondola_end_1000", w, d)


# --------------------------------------------------------------------------------------------
# Refrigeration
# --------------------------------------------------------------------------------------------

def chiller_multideck_1000():
    """Open-fronted multideck chiller for dairy, drinks and chilled food."""
    reset_scene()
    w, d, h = 1.0, 1.0, 2.0
    r = root("SM_Refrigeration_ChillerMultideck_1000", w, d, h)
    b = MeshBuilder("Chiller")
    b.box(-w / 2, w / 2, -d / 2, d / 2, 0, 0.30, "M_MetalWhite")                            # base
    b.box(-w / 2, w / 2, -d / 2, -d / 2 + 0.02, 0.02, 0.26, "M_MetalDark")            # kick grille
    b.box(-w / 2, w / 2, d / 2 - 0.08, d / 2, 0.30, h, "M_MetalWhite")                      # back
    b.box(-w / 2, -w / 2 + 0.03, -d / 2 + 0.10, d / 2, 0.30, h, "M_MetalWhite")             # sides
    b.box(w / 2 - 0.03, w / 2, -d / 2 + 0.10, d / 2, 0.30, h, "M_MetalWhite")
    b.box(-w / 2, w / 2, -d / 2 + 0.05, d / 2, h - 0.18, h, "M_MetalWhite")                 # canopy
    b.box(-w / 2, w / 2, -d / 2 + 0.03, -d / 2 + 0.05, h - 0.18, h, "M_AccentBlue")         # fascia
    b.box(-w / 2 + 0.05, w / 2 - 0.05, -d / 2 + 0.08, -d / 2 + 0.12, h - 0.20, h - 0.18, "M_Light")
    b.box(-w / 2 + 0.03, w / 2 - 0.03, d / 2 - 0.10, d / 2 - 0.08, 0.30, h - 0.18, "M_Interior")
    b.box(-w / 2 + 0.03, w / 2 - 0.03, -d / 2 + 0.03, d / 2 - 0.08, 0.30, 0.33, "M_Interior")    # deck
    b.box(-w / 2, w / 2, -d / 2, -d / 2 + 0.03, 0.30, 0.42, "M_MetalWhite")                 # front lip
    empty("ATTACH_Shelf_0", (0, 0, 0.33), r)
    for i, z in enumerate((0.72, 1.07, 1.42)):
        b.box(-w / 2 + 0.03, w / 2 - 0.03, -d / 2 + 0.20, d / 2 - 0.10, z - 0.025, z, "M_MetalWhite")
        b.box(-w / 2 + 0.03, w / 2 - 0.03, -d / 2 + 0.188, -d / 2 + 0.20, z - 0.04, z, "M_ShelfEdge")
        empty(f"ATTACH_Shelf_{i + 1}", (0, 0.05, z), r)
    b.build(r)
    collision_box("Chiller", w, d, h, r)
    empty("ATTACH_Customer", (0, -d / 2 - 0.5, 0), r)
    finish("Refrigeration", "chiller_multideck_1000", w, d)


def glass_door_cabinet(name, node, w, d, h, doors, accent, category="Refrigeration"):
    """An upright cabinet with glass doors: drinks chillers and upright freezers share this shape."""
    reset_scene()
    r = root(node, w, d, h)
    b = MeshBuilder("Cabinet")
    b.box(-w / 2, w / 2, -d / 2, d / 2, 0, 0.18, "M_MetalDark")                             # plinth and grille
    b.box(-w / 2, w / 2, d / 2 - 0.05, d / 2, 0.18, h, "M_MetalWhite")
    b.box(-w / 2, -w / 2 + 0.04, -d / 2 + 0.04, d / 2 - 0.05, 0.18, h, "M_MetalWhite")
    b.box(w / 2 - 0.04, w / 2, -d / 2 + 0.04, d / 2 - 0.05, 0.18, h, "M_MetalWhite")
    b.box(-w / 2 + 0.04, w / 2 - 0.04, -d / 2 + 0.04, d / 2 - 0.05, h - 0.22, h, "M_MetalWhite")
    b.box(-w / 2, w / 2, -d / 2, -d / 2 + 0.04, h - 0.22, h, accent)                        # header
    b.box(-w / 2 + 0.04, w / 2 - 0.04, -d / 2 + 0.04, d / 2 - 0.05, 0.18, 0.22, "M_Interior")
    b.box(-w / 2 + 0.04, w / 2 - 0.04, d / 2 - 0.07, d / 2 - 0.05, 0.22, h - 0.22, "M_Interior")
    b.box(-w / 2 + 0.06, w / 2 - 0.06, -d / 2 + 0.06, -d / 2 + 0.09, h - 0.24, h - 0.22, "M_Light")
    empty("ATTACH_Shelf_0", (0, 0, 0.22), r)
    for i, z in enumerate((0.58, 0.92, 1.26, 1.58)):
        if z > h - 0.35:
            continue
        b.box(-w / 2 + 0.04, w / 2 - 0.04, -d / 2 + 0.08, d / 2 - 0.07, z - 0.02, z, "M_MetalWhite")
        empty(f"ATTACH_Shelf_{i + 1}", (0, 0, z), r)
    door_w = w / doors
    for i in range(doors):
        x0 = -w / 2 + i * door_w
        x1 = x0 + door_w
        y0, y1 = -d / 2, -d / 2 + 0.04
        b.box(x0, x0 + 0.04, y0, y1, 0.18, h - 0.22, "M_MetalDark")
        b.box(x1 - 0.04, x1, y0, y1, 0.18, h - 0.22, "M_MetalDark")
        b.box(x0 + 0.04, x1 - 0.04, y0, y1, 0.18, 0.22, "M_MetalDark")
        b.box(x0 + 0.04, x1 - 0.04, y0, y1, h - 0.26, h - 0.22, "M_MetalDark")
        b.box(x0 + 0.04, x1 - 0.04, y0 + 0.012, y0 + 0.028, 0.22, h - 0.26, "M_Glass")
        hx = x1 - 0.09 if i % 2 == 0 else x0 + 0.06
        b.box(hx, hx + 0.03, y0 - 0.04, y0, 0.85, 1.25, "M_Steel")                          # handle
    b.build(r)
    collision_box("Cabinet", w, d, h, r)
    empty("ATTACH_Customer", (0, -d / 2 - 0.5, 0), r)
    finish(category, name, w, d)


def freezer_chest_island_2000():
    """Open-top island freezer with sliding glass lids, shopped from both long sides."""
    reset_scene()
    w, d, h = 2.0, 1.0, 0.9
    r = root("SM_Refrigeration_FreezerChestIsland_2000", w, d, h)
    b = MeshBuilder("Freezer")
    b.box(-w / 2 + 0.02, w / 2 - 0.02, -d / 2 + 0.02, d / 2 - 0.02, 0, 0.10, "M_MetalDark")       # plinth
    b.box(-w / 2, w / 2, -d / 2, -d / 2 + 0.07, 0.10, 0.80, "M_MetalWhite")                       # walls
    b.box(-w / 2, w / 2, d / 2 - 0.07, d / 2, 0.10, 0.80, "M_MetalWhite")
    b.box(-w / 2, -w / 2 + 0.07, -d / 2 + 0.07, d / 2 - 0.07, 0.10, 0.80, "M_MetalWhite")
    b.box(w / 2 - 0.07, w / 2, -d / 2 + 0.07, d / 2 - 0.07, 0.10, 0.80, "M_MetalWhite")
    b.box(-w / 2 + 0.07, w / 2 - 0.07, -d / 2 + 0.07, d / 2 - 0.07, 0.10, 0.40, "M_Interior")     # well floor
    for y0, y1 in ((-d / 2, -d / 2 + 0.03), (d / 2 - 0.03, d / 2)):
        b.box(-w / 2, w / 2, y0, y1, 0.45, 0.53, "M_AccentBlue")                                  # bumper rail
    for x0, x1, z in ((-w / 2 + 0.03, 0.02, 0.86), (-0.02, w / 2 - 0.03, 0.88)):
        b.box(x0, x1, -d / 2 + 0.04, d / 2 - 0.04, z, z + 0.012, "M_Glass")                       # sliding lids
    b.box(-w / 2, w / 2, -d / 2, -d / 2 + 0.05, 0.80, h, "M_MetalGrey")                           # top frame
    b.box(-w / 2, w / 2, d / 2 - 0.05, d / 2, 0.80, h, "M_MetalGrey")
    b.box(-w / 2, -w / 2 + 0.05, -d / 2 + 0.05, d / 2 - 0.05, 0.80, h, "M_MetalGrey")
    b.box(w / 2 - 0.05, w / 2, -d / 2 + 0.05, d / 2 - 0.05, 0.80, h, "M_MetalGrey")
    b.build(r)
    collision_box("Freezer", w, d, h, r)
    empty("ATTACH_Shelf_0", (0, 0, 0.40), r)
    empty("ATTACH_Customer", (0, -d / 2 - 0.5, 0), r)
    empty("ATTACH_CustomerBack", (0, d / 2 + 0.5, 0), r)
    finish("Refrigeration", "freezer_chest_island_2000", w, d)


# --------------------------------------------------------------------------------------------
# Checkout
# --------------------------------------------------------------------------------------------

def checkout_belt_3000():
    """Staffed belted checkout lane. Customers pass along the front, the cashier sits behind."""
    reset_scene()
    w, d, h = 3.0, 1.5, 1.3
    r = root("SM_Checkout_CheckoutBelt_3000", w, d, h)
    b = MeshBuilder("Checkout")
    yf, yb = -d / 2, -0.05                       # customer-side counter depth
    b.box(-w / 2, 0.35, yf, yb, 0, 0.82, "M_MetalWhite")                          # belt unit
    b.box(-w / 2, 0.35, yf, yf + 0.02, 0.10, 0.70, "M_AccentBlue")                # front panel
    b.box(-w / 2 + 0.05, -0.10, yf + 0.08, yb - 0.06, 0.82, 0.84, "M_Belt")       # conveyor belt
    b.box(-w / 2, 0.35, yf, yf + 0.06, 0.82, 0.88, "M_Steel")                     # side rails
    b.box(-w / 2, 0.35, yb - 0.04, yb, 0.82, 0.88, "M_Steel")
    b.box(-0.10, 0.35, yf + 0.08, yb - 0.06, 0.82, 0.835, "M_Steel")              # scanner plate
    b.box(0.00, 0.25, yf + 0.16, yb - 0.14, 0.835, 0.84, "M_Glass")               # scanner window
    b.box(0.35, w / 2, yf, yb, 0, 0.62, "M_MetalWhite")                           # bagging area
    b.box(0.35, w / 2, yf, yf + 0.03, 0.62, 0.74, "M_Steel")
    b.box(0.35, w / 2, yb - 0.03, yb, 0.62, 0.74, "M_Steel")
    b.box(w / 2 - 0.03, w / 2, yf, yb, 0.62, 0.74, "M_Steel")
    # Cashier side
    b.box(-0.45, 0.35, yb, yb + 0.30, 0, 0.74, "M_MetalGrey")                     # till desk
    b.post(0.06, yb + 0.14, 0.74, 1.10, 0.025, "M_MetalDark")                     # screen pole
    b.box(-0.14, 0.26, yb + 0.11, yb + 0.14, 1.00, 1.28, "M_Screen")              # till screen
    b.box(-0.36, -0.20, yb + 0.06, yb + 0.22, 0.74, 0.80, "M_MetalDark")          # card reader
    b.box(-0.02, 0.38, d / 2 - 0.50, d / 2 - 0.10, 0.42, 0.50, "M_Fabric")        # seat
    b.post(0.18, d / 2 - 0.30, 0.03, 0.42, 0.03, "M_Steel")
    b.post(0.18, d / 2 - 0.30, 0, 0.03, 0.20, "M_MetalDark", 16)
    b.box(-0.02, 0.38, d / 2 - 0.14, d / 2 - 0.10, 0.50, 0.90, "M_Fabric")
    b.post(-w / 2 + 0.04, yb, 0.82, h - 0.12, 0.018, "M_Steel")                         # lane light pole
    b.box(-w / 2, -w / 2 + 0.16, yb - 0.04, yb + 0.04, h - 0.12, h, "M_Light")
    b.build(r)
    collision_box("Checkout", w, d, 0.9, r)
    empty("ATTACH_Customer", (0.1, yf - 0.4, 0), r)
    empty("ATTACH_Staff", (0.18, d / 2 - 0.30, 0), r)
    finish("Checkout", "checkout_belt_3000", w, d)


def checkout_kiosk_2000():
    """Small counter till as used in convenience stores. Staff stand behind it."""
    reset_scene()
    w, d, h = 2.0, 1.0, 1.3
    r = root("SM_Checkout_CheckoutKiosk_2000", w, d, h)
    b = MeshBuilder("Checkout")
    b.box(-w / 2, w / 2, -d / 2 + 0.03, d / 2, 0, 0.90, "M_MetalWhite")
    b.box(-w / 2, w / 2, -d / 2, -d / 2 + 0.03, 0.08, 0.80, "M_AccentBlue")
    b.box(-w / 2, w / 2, -d / 2, d / 2, 0.90, 0.94, "M_Wood")                     # counter top
    b.box(0.20, 0.28, 0.05, 0.13, 0.94, 1.08, "M_MetalDark")
    b.box(0.04, 0.44, 0.06, 0.09, 1.02, 1.28, "M_Screen")                         # till screen
    b.box(-0.10, 0.06, -0.20, -0.06, 0.94, 0.99, "M_MetalDark")                   # card reader
    b.box(-0.60, -0.25, -0.22, 0.12, 0.94, 0.955, "M_Steel")                      # scanner plate
    b.box(-0.55, -0.30, -0.16, 0.06, 0.955, 0.96, "M_Glass")
    b.build(r)
    collision_box("Checkout", w, d, 0.95, r)
    empty("ATTACH_Customer", (0, -d / 2 - 0.4, 0), r)
    empty("ATTACH_Staff", (0, d / 2 + 0.35, 0), r)
    finish("Checkout", "checkout_kiosk_2000", w, d)


def self_checkout_1000():
    reset_scene()
    w, d, h = 1.0, 1.0, 1.75
    r = root("SM_Checkout_SelfCheckout_1000", w, d, h)
    b = MeshBuilder("SelfCheckout")
    b.box(-w / 2, 0.05, -d / 2 + 0.10, d / 2, 0, 0.92, "M_MetalWhite")            # main cabinet
    b.box(-w / 2, 0.05, -d / 2 + 0.08, -d / 2 + 0.10, 0.05, 0.86, "M_AccentGreen")
    b.box(-w / 2 + 0.05, 0.0, -d / 2 + 0.14, d / 2 - 0.25, 0.92, 0.935, "M_Steel")  # scanner plate
    b.box(-w / 2 + 0.10, -0.05, -d / 2 + 0.20, d / 2 - 0.32, 0.935, 0.94, "M_Glass")
    b.box(-w / 2 + 0.02, 0.03, d / 2 - 0.22, d / 2, 0.92, 1.50, "M_MetalGrey")    # screen tower
    b.box(-w / 2 + 0.07, -0.02, d / 2 - 0.235, d / 2 - 0.22, 1.08, 1.42, "M_Screen")
    b.box(-0.12, 0.00, d / 2 - 0.28, d / 2 - 0.22, 0.95, 1.06, "M_MetalDark")     # card reader
    b.box(0.05, w / 2, -d / 2 + 0.10, d / 2, 0, 0.55, "M_MetalGrey")              # bagging shelf
    b.box(0.07, w / 2 - 0.02, -d / 2 + 0.12, d / 2 - 0.02, 0.55, 0.57, "M_Steel")
    b.post(-0.25, d / 2 - 0.06, 1.50, h - 0.08, 0.015, "M_Steel")                   # status light pole
    b.post(-0.25, d / 2 - 0.06, h - 0.08, h, 0.05, "M_LightGreen", 12)
    b.build(r)
    collision_box("SelfCheckout", w, d, 1.5, r)
    empty("ATTACH_Customer", (-0.1, -d / 2 - 0.35, 0), r)
    finish("Checkout", "self_checkout_1000", w, d)



# --------------------------------------------------------------------------------------------
# Windows and structure
# --------------------------------------------------------------------------------------------

SILL_H = 0.9


def window(name, node, span):
    """A window set into a wall. Apron = wall below the glass, Lintel = wall above it."""
    reset_scene()
    half = span / 2
    r = root(node, float(span), 0.0, WALL_H)
    b = MeshBuilder("Frame")
    t = WALL_T / 2 + 0.01
    b.box(-half, -half + 0.05, -t, t, SILL_H, DOOR_H, "M_MetalWhite")
    b.box(half - 0.05, half, -t, t, SILL_H, DOOR_H, "M_MetalWhite")
    b.box(-half, half, -t, t, DOOR_H - 0.05, DOOR_H, "M_MetalWhite")
    b.box(-half, half, -t - 0.03, t + 0.03, SILL_H, SILL_H + 0.04, "M_MetalWhite")         # sill
    for i in range(1, span):
        b.box(-half + i - 0.025, -half + i + 0.025, -t, t, SILL_H + 0.04, DOOR_H - 0.05, "M_MetalWhite")
    b.box(-half + 0.05, half - 0.05, -0.012, 0.012, SILL_H + 0.04, DOOR_H - 0.05, "M_Glass")
    b.build(r)
    MeshBuilder("Apron", bevel=False).box(-half, half, -WALL_T / 2, WALL_T / 2, 0, SILL_H, "M_WallPaint").build(r)
    lintel(r, half)
    finish_wall("Buildings", name)


def column_500():
    reset_scene()
    w = d = 0.5
    r = root("SM_Buildings_Column_500", w, d, WALL_H)
    b = MeshBuilder("Column")
    b.box(-0.2, 0.2, -0.2, 0.2, 0, WALL_H, "M_WallPaint")
    b.box(-0.25, 0.25, -0.25, 0.25, 0, 0.12, "M_MetalGrey")
    b.box(-0.21, 0.21, -0.21, 0.21, 0.12, 1.2, "M_ShelfEdge")                              # impact guard
    b.build(r)
    collision_box("Column", w, d, WALL_H, r)
    finish("Buildings", "column_500", w, d)


# --------------------------------------------------------------------------------------------
# Warehouse
# --------------------------------------------------------------------------------------------

def carton(b, x0, x1, y0, y1, z0, z1):
    b.box(x0, x1, y0, y1, z0, z1, "M_Cardboard")
    b.box((x0 + x1) / 2 - 0.03, (x0 + x1) / 2 + 0.03, y0 - 0.002, y1 + 0.002, z0, z1 + 0.002, "M_Tape")


def pallet_boards(b, w, d, z=0.0):
    for y in (-d / 2 + 0.05, 0.0, d / 2 - 0.05):
        b.box(-w / 2, w / 2, y - 0.05, y + 0.05, z, z + 0.10, "M_Pallet")
    n = 5
    for i in range(n):
        x = -w / 2 + 0.07 + i * (w - 0.14) / (n - 1)
        b.box(x - 0.07, x + 0.07, -d / 2, d / 2, z + 0.10, z + 0.125, "M_Pallet")


def pallet_racking_2000():
    reset_scene()
    w, d, h = 2.0, 1.0, 2.9
    r = root("SM_Warehouse_PalletRacking_2000", w, d, h)
    b = MeshBuilder("Racking")
    for x in (-w / 2, w / 2 - 0.08):
        for y in (-d / 2, d / 2 - 0.08):
            b.box(x, x + 0.08, y, y + 0.08, 0, h, "M_AccentBlue")
        b.box(x + 0.02, x + 0.06, -d / 2 + 0.08, d / 2 - 0.08, 0.3, 0.36, "M_AccentBlue")
        b.box(x + 0.02, x + 0.06, -d / 2 + 0.08, d / 2 - 0.08, 1.6, 1.66, "M_AccentBlue")
    for i, z in enumerate((1.3, 2.3)):
        for y in (-d / 2, d / 2 - 0.05):
            b.box(-w / 2 + 0.08, w / 2 - 0.08, y, y + 0.05, z - 0.10, z, "M_AccentOrange")
        b.box(-w / 2 + 0.08, w / 2 - 0.08, -d / 2 + 0.05, d / 2 - 0.05, z - 0.03, z, "M_MetalGrey")
        empty(f"ATTACH_Shelf_{i + 1}", (0, 0, z), r)
    empty("ATTACH_Shelf_0", (0, 0, 0), r)
    # A loaded pallet on the first beam level so the placeholder reads as racking.
    for px in (-0.48,):
        carton(b, px - 0.40, px + 0.40, -0.40, 0.40, 1.3, 1.9)
    b.build(r)
    collision_box("Racking", w, d, h, r)
    empty("ATTACH_Staff", (0, -d / 2 - 0.5, 0), r)
    finish("Warehouse", "pallet_racking_2000", w, d)


def industrial_shelving_1000():
    reset_scene()
    w, d, h = 1.0, 0.5, 2.0
    r = root("SM_Warehouse_IndustrialShelving_1000", w, d, h)
    b = MeshBuilder("Shelving")
    for x in (-w / 2, w / 2 - 0.04):
        for y in (-d / 2, d / 2 - 0.04):
            b.box(x, x + 0.04, y, y + 0.04, 0, h, "M_MetalGrey")
    for i, z in enumerate((0.15, 0.65, 1.15, 1.65)):
        b.box(-w / 2, w / 2, -d / 2, d / 2, z - 0.04, z, "M_Steel")
        empty(f"ATTACH_Shelf_{i}", (0, 0, z), r)
    carton(b, -0.40, -0.05, -0.18, 0.18, 0.65, 0.95)
    carton(b, 0.05, 0.42, -0.20, 0.20, 1.15, 1.40)
    b.build(r)
    collision_box("Shelving", w, d, h, r)
    empty("ATTACH_Staff", (0, -d / 2 - 0.5, 0), r)
    finish("Warehouse", "industrial_shelving_1000", w, d)


def pallet_1000():
    reset_scene()
    w, d, h = 1.0, 1.0, 0.125
    r = root("SM_Warehouse_Pallet_1000", w, d, h)
    b = MeshBuilder("Pallet")
    pallet_boards(b, w, d)
    b.build(r)
    collision_box("Pallet", w, d, h, r)
    empty("ATTACH_Shelf_0", (0, 0, h), r)
    finish("Warehouse", "pallet_1000", w, d)


def roll_cage_1000():
    """Roll cage (real size about 0.8 x 0.7 m) centred in a 1 x 1 m space."""
    reset_scene()
    w, d, h = 1.0, 1.0, 1.7
    cw, cd = 0.8, 0.7
    r = root("SM_Warehouse_RollCage_1000", w, d, h)
    b = MeshBuilder("RollCage")
    b.box(-cw / 2, cw / 2, -cd / 2, cd / 2, 0.14, 0.18, "M_Steel")
    for x in (-cw / 2 + 0.03, cw / 2 - 0.09):
        for y in (-cd / 2 + 0.03, cd / 2 - 0.09):
            b.cyl(x + 0.03, y + 0.03, 0.05, 0.05, 0.035, "M_PlasticBlack", "X", 12)        # castors
            b.box(x + 0.015, x + 0.045, y + 0.015, y + 0.045, 0.05, 0.14, "M_Steel")
    for x in (-cw / 2, cw / 2 - 0.025):
        for y in (-cd / 2, 0.0 - 0.0125, cd / 2 - 0.025):
            b.box(x, x + 0.025, y, y + 0.025, 0.18, h, "M_Steel")
        for z in (0.6, 1.1, h - 0.025):
            b.box(x, x + 0.025, -cd / 2, cd / 2, z, z + 0.025, "M_Steel")
    for z in (0.6, 1.1, h - 0.025):
        b.box(-cw / 2, cw / 2, cd / 2 - 0.025, cd / 2, z, z + 0.025, "M_Steel")
    carton(b, -0.34, 0.34, -0.30, 0.30, 0.18, 0.58)
    b.build(r)
    collision_box("RollCage", cw, cd, h, r)
    empty("ATTACH_Shelf_0", (0, 0, 0.18), r)
    finish("Warehouse", "roll_cage_1000", w, d)


def cold_store(name, node, accent):
    """Back-of-house refrigerated cabinet with solid doors, for chilled or frozen back stock."""
    reset_scene()
    w, d, h = 2.0, 1.0, 2.2
    r = root(node, w, d, h)
    b = MeshBuilder("ColdStore")
    b.box(-w / 2, w / 2, -d / 2 + 0.04, d / 2, 0, 0.12, "M_MetalDark")                      # plinth
    b.box(-w / 2, w / 2, -d / 2 + 0.04, d / 2, 0.12, h - 0.25, "M_Steel")                   # body
    b.box(-w / 2, w / 2, -d / 2 + 0.04, d / 2, h - 0.25, h, "M_MetalGrey")                  # compressor housing
    b.box(-w / 2 + 0.10, w / 2 - 0.10, -d / 2 + 0.02, -d / 2 + 0.04, h - 0.21, h - 0.04, "M_MetalDark")   # grille
    b.box(-w / 2, w / 2, -d / 2 + 0.01, -d / 2 + 0.04, h - 0.29, h - 0.25, accent)          # colour band
    for i in range(2):
        x0 = -w / 2 + 0.04 + i * (w / 2 - 0.02)
        x1 = x0 + w / 2 - 0.06
        b.box(x0, x1, -d / 2, -d / 2 + 0.04, 0.16, h - 0.33, "M_MetalWhite")                # door
        hx = x1 - 0.10 if i == 0 else x0 + 0.06
        b.box(hx, hx + 0.04, -d / 2 - 0.04, -d / 2, 0.90, 1.35, "M_MetalDark")              # handle
    b.build(r)
    collision_box("ColdStore", w, d, h, r)
    empty("ATTACH_Staff", (0, -d / 2 - 0.5, 0), r)
    finish("Warehouse", name, w, d)


# --------------------------------------------------------------------------------------------
# Department equipment
# --------------------------------------------------------------------------------------------

def bakery_oven_1000():
    reset_scene()
    w, d, h = 1.0, 1.0, 2.0
    r = root("SM_Departments_BakeryOven_1000", w, d, h)
    b = MeshBuilder("Oven")
    b.box(-w / 2, w / 2, -d / 2 + 0.05, d / 2, 0, h, "M_Steel")
    b.box(-w / 2 + 0.08, w / 2 - 0.30, -d / 2 + 0.02, -d / 2 + 0.05, 0.25, 1.75, "M_MetalDark")  # door
    b.box(-w / 2 + 0.14, w / 2 - 0.36, -d / 2 + 0.01, -d / 2 + 0.02, 0.60, 1.60, "M_GlassWarm")
    b.box(w / 2 - 0.33, w / 2 - 0.30, -d / 2 - 0.03, -d / 2 + 0.02, 0.80, 1.30, "M_MetalDark")   # handle
    b.box(w / 2 - 0.24, w / 2 - 0.06, -d / 2 + 0.04, -d / 2 + 0.05, 1.20, 1.60, "M_Screen")      # controls
    b.build(r)
    collision_box("Oven", w, d, h, r)
    empty("ATTACH_Staff", (0, -d / 2 - 0.5, 0), r)
    finish("Departments", "bakery_oven_1000", w, d)


def bakery_mixer_1000():
    reset_scene()
    w, d, h = 1.0, 1.0, 1.4
    r = root("SM_Departments_BakeryMixer_1000", w, d, h)
    b = MeshBuilder("Mixer")
    b.box(-0.35, 0.35, -0.40, 0.40, 0, 0.12, "M_MetalWhite")
    b.box(-0.20, 0.20, 0.10, 0.40, 0.12, 1.25, "M_MetalWhite")                             # column
    b.box(-0.22, 0.22, -0.35, 0.40, 1.05, h, "M_MetalWhite")                               # head
    b.cyl(0, -0.14, 0.45, 0.22, 0.50, "M_Steel", "Z", 24, radius2=0.28)                    # bowl
    b.post(0, -0.14, 0.69, 0.72, 0.29, "M_Steel", 24)                                      # bowl rim
    b.post(0, -0.14, 0.60, 1.05, 0.025, "M_Steel", 8)                                      # hook
    b.post(0, -0.14, 0.98, 1.06, 0.09, "M_MetalGrey", 16)
    b.box(0.22, 0.24, 0.15, 0.30, 1.10, 1.25, "M_AccentRed")                               # stop button
    b.build(r)
    collision_box("Mixer", 0.7, 0.8, h, r)
    empty("ATTACH_Staff", (0, -d / 2 - 0.5, 0), r)
    finish("Departments", "bakery_mixer_1000", w, d)


def prep_table_2000():
    reset_scene()
    w, d, h = 2.0, 1.0, 0.9
    r = root("SM_Departments_PrepTable_2000", w, d, h)
    b = MeshBuilder("Table")
    b.box(-w / 2, w / 2, -d / 2 + 0.1, d / 2 - 0.1, h - 0.04, h, "M_Steel")
    b.box(-w / 2, w / 2, d / 2 - 0.12, d / 2 - 0.1, h, h + 0.10, "M_Steel")                # upstand
    b.box(-w / 2 + 0.05, w / 2 - 0.05, -d / 2 + 0.15, d / 2 - 0.15, 0.18, 0.21, "M_Steel")  # undershelf
    for x in (-w / 2 + 0.03, w / 2 - 0.08):
        for y in (-d / 2 + 0.13, d / 2 - 0.18):
            b.box(x, x + 0.05, y, y + 0.05, 0, h - 0.04, "M_Steel")
    b.box(-0.55, -0.15, -0.20, 0.10, h, h + 0.02, "M_Wood")                                # chopping board
    b.build(r)
    collision_box("Table", w, d - 0.2, h, r)
    empty("ATTACH_Staff", (0, -d / 2 - 0.3, 0), r)
    finish("Departments", "prep_table_2000", w, d)


def serve_counter(name, node, accent, bed):
    """Glass-fronted serve-over counter: customers at the front, staff behind."""
    reset_scene()
    w, d, h = 2.0, 1.0, 1.3
    r = root(node, w, d, h)
    b = MeshBuilder("Counter")
    b.box(-w / 2, w / 2, -d / 2 + 0.05, d / 2, 0, 0.75, "M_MetalWhite")
    b.box(-w / 2, w / 2, -d / 2 + 0.03, -d / 2 + 0.05, 0.10, 0.70, accent)
    b.box(-w / 2, w / 2, -d / 2 + 0.02, -d / 2 + 0.06, 0, 0.10, "M_MetalDark")
    b.box(-w / 2 + 0.04, w / 2 - 0.04, -d / 2 + 0.10, 0.20, 0.75, 0.80, bed)               # display bed
    b.box(-w / 2, w / 2, -d / 2 + 0.05, -d / 2 + 0.07, 0.75, 1.22, "M_Glass")              # front glass
    b.box(-w / 2, w / 2, -d / 2 + 0.05, 0.05, 1.22, 1.24, "M_Glass")                       # top glass
    for x0, x1 in ((-w / 2, -w / 2 + 0.03), (w / 2 - 0.03, w / 2)):
        b.box(x0, x1, -d / 2 + 0.05, 0.25, 0.75, 1.24, "M_MetalWhite")
    b.box(-w / 2, w / 2, 0.05, 0.10, 1.20, 1.26, "M_Steel")
    b.box(-w / 2, w / 2, 0.25, d / 2, 0.75, 0.90, "M_Steel")                               # staff worktop
    b.box(0.45, 0.75, 0.30, 0.45, 0.90, 1.05, "M_MetalDark")                               # scales
    b.box(0.50, 0.70, 0.33, 0.35, 1.05, 1.22, "M_Screen")
    b.build(r)
    collision_box("Counter", w, d, 1.25, r)
    empty("ATTACH_Shelf_0", (0, -0.15, 0.80), r)
    empty("ATTACH_Customer", (0, -d / 2 - 0.5, 0), r)
    empty("ATTACH_Staff", (0, d / 2 + 0.4, 0), r)
    finish("Departments", name, w, d)


def produce_display_2000():
    reset_scene()
    w, d, h = 2.0, 1.0, 1.3
    r = root("SM_Departments_ProduceDisplay_2000", w, d, h)
    b = MeshBuilder("Display")
    b.box(-w / 2, w / 2, -d / 2 + 0.03, d / 2, 0, 0.45, "M_Wood")
    b.box(-w / 2, w / 2, d / 2 - 0.05, d / 2, 0.45, h, "M_Wood")
    for tier, (y0, y1, z) in enumerate(((-0.47, -0.17, 0.50), (-0.17, 0.13, 0.75), (0.13, 0.43, 1.00))):
        b.box(-w / 2, w / 2, y0, y1, 0.45, z, "M_Wood")
        b.box(-w / 2, w / 2, y0, y0 + 0.02, z, z + 0.10, "M_Wood")                         # crate lip
        empty(f"ATTACH_Shelf_{tier}", (0, (y0 + y1) / 2, z), r)
    b.box(-w / 2, w / 2, d / 2 - 0.07, d / 2 - 0.05, 1.12, h, "M_AccentGreen")             # header
    b.build(r)
    collision_box("Display", w, d, h, r)
    empty("ATTACH_Customer", (0, -d / 2 - 0.5, 0), r)
    finish("Departments", "produce_display_2000", w, d)


def bakery_display_1000():
    reset_scene()
    w, d, h = 1.0, 1.0, 1.7
    r = root("SM_Departments_BakeryDisplay_1000", w, d, h)
    b = MeshBuilder("Display")
    b.box(-w / 2, w / 2, d / 2 - 0.05, d / 2, 0, h, "M_Wood")
    b.box(-w / 2, -w / 2 + 0.04, -d / 2 + 0.2, d / 2, 0, h, "M_Wood")
    b.box(w / 2 - 0.04, w / 2, -d / 2 + 0.2, d / 2, 0, h, "M_Wood")
    b.box(-w / 2, w / 2, -d / 2 + 0.03, d / 2, 0, 0.30, "M_Wood")
    for i, z in enumerate((0.55, 0.90, 1.25)):
        y0 = -d / 2 + 0.10 + i * 0.12
        b.box(-w / 2 + 0.04, w / 2 - 0.04, y0, d / 2 - 0.05, z - 0.03, z, "M_Wood")
        empty(f"ATTACH_Shelf_{i}", (0, (y0 + d / 2) / 2, z), r)
    b.box(-w / 2, w / 2, d / 2 - 0.08, d / 2 - 0.05, 1.50, h, "M_AccentOrange")
    b.build(r)
    collision_box("Display", w, d, h, r)
    empty("ATTACH_Customer", (0, -d / 2 - 0.5, 0), r)
    finish("Departments", "bakery_display_1000", w, d)


# --------------------------------------------------------------------------------------------
# Staff and customer facilities
# --------------------------------------------------------------------------------------------

def staff_lockers_1000():
    reset_scene()
    w, d, h = 1.0, 0.5, 1.8
    r = root("SM_Facilities_StaffLockers_1000", w, d, h)
    b = MeshBuilder("Lockers")
    b.box(-w / 2, w / 2, -d / 2 + 0.02, d / 2, 0, h, "M_MetalGrey")
    for i in range(3):
        x0 = -w / 2 + 0.02 + i * (w - 0.04) / 3
        x1 = x0 + (w - 0.04) / 3 - 0.02
        for z0, z1 in ((0.10, 0.92), (0.95, h - 0.03)):
            b.box(x0, x1, -d / 2, -d / 2 + 0.02, z0, z1, "M_AccentBlue")
            b.box(x1 - 0.05, x1 - 0.02, -d / 2 - 0.015, -d / 2, (z0 + z1) / 2, (z0 + z1) / 2 + 0.08, "M_Steel")
    b.build(r)
    collision_box("Lockers", w, d, h, r)
    empty("ATTACH_Staff", (0, -d / 2 - 0.5, 0), r)
    finish("Facilities", "staff_lockers_1000", w, d)


def staff_table_2000():
    """Break-room table with a bench on each long side."""
    reset_scene()
    w, d, h = 2.0, 1.5, 0.75
    r = root("SM_Facilities_StaffTable_2000", w, d, h)
    b = MeshBuilder("Table")
    b.box(-0.9, 0.9, -0.35, 0.35, h - 0.04, h, "M_Wood")
    for x in (-0.82, 0.76):
        b.box(x, x + 0.06, -0.28, 0.28, 0, h - 0.04, "M_MetalDark")
    for y0, y1 in ((-0.72, -0.45), (0.45, 0.72)):
        b.box(-0.85, 0.85, y0, y1, 0.41, 0.45, "M_Fabric")
        for x in (-0.78, 0.72):
            b.box(x, x + 0.06, y0 + 0.03, y1 - 0.03, 0, 0.41, "M_MetalDark")
    b.build(r)
    collision_box("Table", w - 0.2, d, h, r)
    empty("ATTACH_Staff", (-0.4, -0.58, 0.45), r)
    empty("ATTACH_Staff_1", (0.4, 0.58, 0.45), r)
    finish("Facilities", "staff_table_2000", w, d)


def office_desk_2000():
    reset_scene()
    w, d, h = 2.0, 1.0, 1.2
    r = root("SM_Facilities_OfficeDesk_2000", w, d, h)
    b = MeshBuilder("Desk")
    b.box(-0.9, 0.9, -0.45, 0.15, 0.70, 0.74, "M_Wood")
    b.box(-0.9, -0.86, -0.45, 0.15, 0, 0.70, "M_MetalGrey")
    b.box(0.86, 0.9, -0.45, 0.15, 0, 0.70, "M_MetalGrey")
    b.box(0.40, 0.86, -0.42, 0.12, 0.10, 0.70, "M_MetalGrey")                              # drawers
    b.box(-0.25, 0.25, -0.38, -0.35, 0.82, 1.16, "M_Screen")                               # monitor (faces the chair)
    b.box(-0.04, 0.04, -0.40, -0.34, 0.74, 0.84, "M_MetalDark")
    b.box(-0.22, 0.22, -0.15, -0.02, 0.74, 0.76, "M_MetalDark")                            # keyboard
    b.box(-0.25, 0.25, 0.22, 0.48, 0.42, 0.50, "M_Fabric")                                 # chair
    b.box(-0.25, 0.25, 0.44, 0.50, 0.50, 0.98, "M_Fabric")
    b.post(0, 0.35, 0.04, 0.42, 0.03, "M_Steel")
    b.post(0, 0.35, 0, 0.04, 0.24, "M_MetalDark", 16)
    b.build(r)
    collision_box("Desk", w - 0.2, d, 0.75, r)
    empty("ATTACH_Staff", (0, 0.35, 0.5), r)
    finish("Facilities", "office_desk_2000", w, d)


def basket_stack_500():
    reset_scene()
    w, d, h = 0.5, 0.5, 0.9
    r = root("SM_Facilities_BasketStack_500", w, d, h)
    b = MeshBuilder("Baskets")
    b.box(-0.24, 0.24, -0.18, 0.18, 0, 0.10, "M_MetalDark")
    for i in range(8):
        z = 0.10 + i * 0.07
        b.box(-0.22, 0.22, -0.15, 0.15, z, z + 0.05, "M_AccentRed" if i % 2 == 0 else "M_AccentBlue")
    b.box(-0.02, 0.02, 0.16, 0.19, 0.10, h, "M_MetalDark")
    b.box(-0.15, 0.15, 0.16, 0.19, h - 0.14, h, "M_AccentGreen")
    b.build(r)
    collision_box("Baskets", w, d, 0.7, r)
    empty("ATTACH_Customer", (0, -d / 2 - 0.4, 0), r)
    finish("Facilities", "basket_stack_500", w, d)


def trolley(b, x, y0):
    """One simplified shopping trolley at x, nose at y0, pointing towards -Y."""
    b.box(x - 0.24, x + 0.24, y0, y0 + 0.75, 0.50, 0.53, "M_Steel")
    b.box(x - 0.24, x - 0.22, y0, y0 + 0.75, 0.53, 0.95, "M_Steel")
    b.box(x + 0.22, x + 0.24, y0, y0 + 0.75, 0.53, 0.95, "M_Steel")
    b.box(x - 0.24, x + 0.24, y0, y0 + 0.02, 0.53, 0.85, "M_Steel")
    b.box(x - 0.24, x + 0.24, y0 + 0.73, y0 + 0.75, 0.53, 0.95, "M_Steel")
    b.box(x - 0.26, x + 0.26, y0 + 0.78, y0 + 0.82, 0.98, 1.02, "M_AccentBlue")            # handle
    b.box(x - 0.22, x + 0.22, y0 + 0.10, y0 + 0.80, 0.14, 0.17, "M_Steel")
    for wx in (x - 0.22, x + 0.16):
        for wy in (y0 + 0.08, y0 + 0.74):
            b.cyl(wx + 0.03, wy + 0.03, 0.05, 0.05, 0.03, "M_PlasticBlack", "X", 12)
            b.box(wx + 0.02, wx + 0.04, wy + 0.02, wy + 0.04, 0.05, 0.14, "M_Steel")
    b.box(x - 0.20, x - 0.17, y0 + 0.70, y0 + 0.78, 0.17, 0.98, "M_Steel")
    b.box(x + 0.17, x + 0.20, y0 + 0.70, y0 + 0.78, 0.17, 0.98, "M_Steel")


def trolley_bay_2000():
    reset_scene()
    w, d, h = 2.0, 1.5, 1.1
    r = root("SM_Facilities_TrolleyBay_2000", w, d, h)
    b = MeshBuilder("TrolleyBay")
    for x in (-w / 2, -0.03, w / 2 - 0.06):
        b.box(x, x + 0.06, -d / 2, d / 2, 0.55, 0.61, "M_MetalGrey")                       # guide rails
        for y in (-d / 2, d / 2 - 0.06):
            b.box(x, x + 0.06, y, y + 0.06, 0, 0.55, "M_MetalGrey")
    for x in (-0.5, 0.5):
        for k in range(3):
            trolley(b, x, -d / 2 + 0.05 + k * 0.22)
    b.build(r)
    collision_box("TrolleyBay", w, d, h, r)
    empty("ATTACH_Customer", (0, -d / 2 - 0.5, 0), r)
    finish("Facilities", "trolley_bay_2000", w, d)


def bench_2000():
    reset_scene()
    w, d, h = 2.0, 0.5, 0.85
    r = root("SM_Facilities_Bench_2000", w, d, h)
    b = MeshBuilder("Bench")
    b.box(-0.95, 0.95, -0.22, 0.18, 0.42, 0.47, "M_Wood")
    b.box(-0.95, 0.95, 0.16, 0.21, 0.47, h, "M_Wood")
    for x in (-0.88, 0.82):
        b.box(x, x + 0.06, -0.20, 0.20, 0, 0.42, "M_MetalDark")
    b.build(r)
    collision_box("Bench", w, d, h, r)
    empty("ATTACH_Customer", (0, -0.05, 0.47), r)
    finish("Facilities", "bench_2000", w, d)


# --------------------------------------------------------------------------------------------
# Decorations and external
# --------------------------------------------------------------------------------------------

def plant_pot_500():
    reset_scene()
    w, d, h = 0.5, 0.5, 1.4
    r = root("SM_Decorations_PlantPot_500", w, d, h)
    b = MeshBuilder("Plant")
    b.cyl(0, 0, 0.21, 0.15, 0.42, "M_Terracotta", "Z", 20, radius2=0.20)
    b.post(0, 0, 0.38, 0.44, 0.215, "M_Terracotta", 20)                                    # rim
    b.post(0, 0, 0.40, 0.445, 0.18, "M_Soil", 16)
    b.post(0, 0, 0.44, 0.95, 0.022, "M_Wood", 8)
    for cx, cy, cz, rx, rz, mat in ((0.0, 0.0, 1.00, 0.22, 0.20, "M_Leaf"), (0.06, -0.05, 1.22, 0.17, 0.17, "M_LeafLight"),
                                    (-0.12, 0.06, 0.82, 0.13, 0.11, "M_LeafLight"), (0.13, 0.04, 0.80, 0.12, 0.10, "M_Leaf"),
                                    (-0.03, -0.12, 0.86, 0.12, 0.10, "M_Leaf")):
        b.blob(cx, cy, cz, rx, rx, rz, mat)
    b.build(r)
    collision_box("Plant", 0.4, 0.4, h, r)
    finish("Decorations", "plant_pot_500", w, d)


def litter_bin_500():
    reset_scene()
    w, d, h = 0.5, 0.5, 0.95
    r = root("SM_Decorations_LitterBin_500", w, d, h)
    b = MeshBuilder("Bin")
    b.post(0, 0, 0, 0.72, 0.20, "M_MetalDark", 20)
    for z in (0.12, 0.60):
        b.post(0, 0, z, z + 0.03, 0.205, "M_Steel", 20)                                    # bands
    b.post(0, 0, 0.72, 0.76, 0.17, "M_PlasticBlack", 20)                                   # opening
    b.post(0, 0, 0.76, 0.80, 0.03, "M_MetalGrey", 8)
    b.cyl(0, 0, 0.87, 0.22, 0.14, "M_MetalGrey", "Z", 20, radius2=0.14)                    # hood
    b.build(r)
    collision_box("Bin", 0.44, 0.44, h, r)
    finish("Decorations", "litter_bin_500", w, d)


def promo_stand_1000():
    """Free-standing promotional display bin."""
    reset_scene()
    w, d, h = 1.0, 1.0, 1.5
    r = root("SM_Shelving_PromoStand_1000", w, d, h)
    b = MeshBuilder("Stand")
    b.box(-0.45, 0.45, -0.45, 0.45, 0, 0.10, "M_MetalDark")
    for x0, x1, y0, y1 in ((-0.45, 0.45, -0.45, -0.42), (-0.45, 0.45, 0.42, 0.45), (-0.45, -0.42, -0.42, 0.42), (0.42, 0.45, -0.42, 0.42)):
        b.box(x0, x1, y0, y1, 0.10, 0.80, "M_AccentRed")
    b.box(-0.42, 0.42, -0.42, 0.42, 0.10, 0.55, "M_MetalWhite")
    b.post(0, 0, 0.55, 1.20, 0.018, "M_Steel", 8)
    b.box(-0.30, 0.30, -0.015, 0.015, 1.20, h, "M_ShelfEdge")                              # price sign
    b.build(r)
    collision_box("Stand", 0.9, 0.9, 0.8, r)
    empty("ATTACH_Shelf_0", (0, 0, 0.55), r)
    empty("ATTACH_Customer", (0, -d / 2 - 0.5, 0), r)
    finish("Shelving", "promo_stand_1000", w, d)


def bollard_500():
    reset_scene()
    w, d, h = 0.5, 0.5, 1.0
    r = root("SM_External_Bollard_500", w, d, h)
    b = MeshBuilder("Bollard")
    b.post(0, 0, 0, h - 0.02, 0.08, "M_MetalDark", 16)
    b.blob(0, 0, h - 0.04, 0.08, 0.08, 0.04, "M_MetalDark")
    b.post(0, 0, 0.70, 0.85, 0.084, "M_ShelfEdge", 16)
    b.post(0, 0, 0, 0.03, 0.12, "M_MetalGrey", 16)
    b.build(r)
    collision_box("Bollard", 0.2, 0.2, h, r)
    finish("External", "bollard_500", w, d)


def goods_in_point_500():
    """The sign that marks where deliveries are left. The lorry pulls up at the nearest edge of the plot."""
    reset_scene()
    w, d, h = 0.5, 0.5, 2.2
    r = root("SM_External_GoodsInPoint_500", w, d, h)
    b = MeshBuilder("Sign")
    b.post(0, 0, 0, h, 0.035, "M_MetalGrey")
    b.box(-0.22, 0.22, -0.05, 0.05, 1.55, 2.15, "M_AccentBlue")
    b.box(-0.18, 0.18, -0.055, 0.055, 1.90, 2.08, "M_MetalWhite")
    b.box(-0.18, 0.18, -0.055, 0.055, 1.62, 1.84, "M_ShelfEdge")
    b.post(0, 0, 0, 0.05, 0.15, "M_MetalDark", 16)
    b.build(r)
    collision_box("Sign", 0.3, 0.3, h, r)
    finish("External", "goods_in_point_500", w, d)


def delivery_lorry():
    """A rigid box lorry, 2.5 m wide and 8 m long, cab towards +Y. Drawn by the game beside the plot; not placeable."""
    reset_scene()
    w, d, h = 2.5, 8.0, 3.4
    r = root("SM_Vehicle_DeliveryLorry", w, d, h)
    b = MeshBuilder("Lorry")
    # Chassis and wheels.
    b.box(-0.9, 0.9, -3.9, 3.9, 0.45, 0.75, "M_MetalDark")
    for y in (-2.9, -1.9, 2.6):
        for x in (-1.03, 1.03):
            b.cyl(x, y, 0.48, 0.48, 0.34, "M_Tyre", "X", 24, bevel=0.05)
            b.cyl(x + (0.16 if x > 0 else -0.16), y, 0.48, 0.26, 0.04, "M_Steel", "X", 16)
            b.box(x - 0.20, x + 0.20, y - 0.58, y + 0.58, 1.00, 1.06, "M_MetalDark")       # mudguard
    # The box body with a coloured band and a roller door at the back.
    b.box(-1.22, 1.22, -3.95, 1.75, 0.80, 3.40, "M_MetalWhite", bevel=0.05)
    b.box(-1.23, 1.23, -3.95, 1.75, 1.55, 2.05, "M_AccentGreen")
    b.box(-1.05, 1.05, -3.97, -3.94, 0.90, 3.20, "M_MetalGrey")
    b.box(-1.22, 1.22, -3.99, -3.60, 0.62, 0.80, "M_MetalDark")
    # The cab.
    b.box(-1.15, 1.15, 1.90, 3.90, 0.75, 2.70, "M_AccentGreen", bevel=0.12)
    b.box(-1.16, 1.16, 2.75, 3.92, 1.60, 2.50, "M_GlassDark", bevel=0.10)
    b.box(-1.05, 1.05, 2.05, 3.60, 2.70, 2.95, "M_MetalWhite", bevel=0.10)                 # wind deflector
    for x in (-1.32, 1.24):
        b.box(x, x + 0.08, 3.55, 3.62, 1.75, 2.25, "M_MetalDark")                          # mirrors
    b.box(-1.18, 1.18, 3.86, 3.98, 0.45, 0.80, "M_MetalDark", bevel=0.04)                  # bumper
    b.box(-1.05, 1.05, 3.90, 3.95, 0.80, 1.30, "M_MetalDark")
    b.box(-1.05, -0.70, 3.92, 3.96, 0.95, 1.20, "M_Light")
    b.box(0.70, 1.05, 3.92, 3.96, 0.95, 1.20, "M_Light")
    b.build(r)
    finish("Vehicles", "delivery_lorry", w, d)


def trolley_shelter_3000():
    reset_scene()
    w, d, h = 3.0, 2.0, 2.3
    r = root("SM_External_TrolleyShelter_3000", w, d, h)
    b = MeshBuilder("Shelter")
    for x in (-w / 2, w / 2 - 0.08):
        for y in (-d / 2 + 0.3, d / 2 - 0.08):
            b.box(x, x + 0.08, y, y + 0.08, 0, 2.1, "M_MetalGrey")
        b.box(x + 0.03, x + 0.05, -d / 2 + 0.38, d / 2 - 0.08, 0.15, 1.9, "M_Glass")
    b.box(-w / 2, w / 2, d / 2 - 0.05, d / 2 - 0.03, 0.15, 1.9, "M_Glass")
    b.box(-w / 2 - 0.1, w / 2 + 0.1, -d / 2, d / 2, 2.1, 2.16, "M_Glass")
    b.box(-w / 2 - 0.1, w / 2 + 0.1, -d / 2, -d / 2 + 0.06, 2.1, h, "M_AccentBlue")
    for x in (-0.9, 0.0, 0.9):
        for k in range(2):
            trolley(b, x, -d / 2 + 0.45 + k * 0.22)
    b.build(r)
    collision_box("Shelter", w, d, h, r)
    empty("ATTACH_Customer", (0, -d / 2 - 0.5, 0), r)
    finish("External", "trolley_shelter_3000", w, d)


def cycle_rack_2000():
    reset_scene()
    w, d, h = 2.0, 1.0, 0.85
    r = root("SM_External_CycleRack_2000", w, d, h)
    b = MeshBuilder("Rack")
    for i in range(4):
        x = -0.75 + i * 0.5
        b.box(x - 0.025, x + 0.025, -0.35, -0.30, 0, 0.80, "M_Steel")
        b.box(x - 0.025, x + 0.025, 0.30, 0.35, 0, 0.80, "M_Steel")
        b.box(x - 0.025, x + 0.025, -0.35, 0.35, 0.80, h, "M_Steel")
    b.build(r)
    collision_box("Rack", w, d, h, r)
    finish("External", "cycle_rack_2000", w, d)


# --------------------------------------------------------------------------------------------
# People
# --------------------------------------------------------------------------------------------

# The people shader (godot/Assets/Shaders/person.gdshader) colours and animates one shared figure. It reads
# each face's UV as two numbers: U = limb / 8 (0 body, 1 left leg, 2 right leg, 3 left arm, 4 right arm) and
# V = part / 8 (0 top, 1 trousers, 2 skin, 3 hair, 4 shoes, 5 sleeves). A hand-modelled figure that keeps
# this UV convention, the 1.72 m height and the -Y facing drops in with no code changes.
LIMB_BODY, LIMB_LEG_L, LIMB_LEG_R, LIMB_ARM_L, LIMB_ARM_R = 0, 1, 2, 3, 4
PART_TOP, PART_TROUSERS, PART_SKIN, PART_HAIR, PART_SHOES, PART_SLEEVES = 0, 1, 2, 3, 4, 5
HIP_HEIGHT = 0.86
SHOULDER_HEIGHT = 1.40


def person():
    """The shared customer and staff figure, 1.72 m tall, facing -Y, standing with arms by the sides."""
    reset_scene()
    r = root("SM_Characters_Person", 0.5, 0.5, 1.72)
    b = MeshBuilder("Person")

    def tag(limb, part):
        b.tag = ((limb + 0.5) / 8.0, (part + 0.5) / 8.0)

    for side, leg, arm in ((-1, LIMB_LEG_L, LIMB_ARM_L), (1, LIMB_LEG_R, LIMB_ARM_R)):
        x = side * 0.088
        tag(leg, PART_SHOES)
        b.box(x - 0.052, x + 0.052, -0.165, 0.075, 0.0, 0.075, "M_Person", bevel=0.02)
        tag(leg, PART_TROUSERS)
        b.loft(x, 0.0, [(0.06, 0.052, 0.062), (0.46, 0.060, 0.068), (HIP_HEIGHT, 0.082, 0.092)], "M_Person")
        ax = side * 0.228
        tag(arm, PART_SLEEVES)
        b.loft(ax, 0.0, [(1.04, 0.040, 0.044), (1.24, 0.048, 0.054), (SHOULDER_HEIGHT, 0.055, 0.062),
                         (SHOULDER_HEIGHT + 0.035, 0.035, 0.040)], "M_Person", 8)
        tag(arm, PART_SKIN)
        b.loft(ax, -0.005, [(0.80, 0.030, 0.038), (0.86, 0.036, 0.042), (1.05, 0.036, 0.040)], "M_Person", 8)
    tag(LIMB_BODY, PART_TROUSERS)
    b.loft(0.0, 0.0, [(0.78, 0.150, 0.095), (0.86, 0.168, 0.105), (0.97, 0.160, 0.100)], "M_Person", 12)
    tag(LIMB_BODY, PART_TOP)
    b.loft(0.0, 0.0, [(0.94, 0.166, 0.106), (1.10, 0.158, 0.100), (1.30, 0.185, 0.112), (1.41, 0.180, 0.100),
                      (1.455, 0.075, 0.062)], "M_Person", 12)
    tag(LIMB_BODY, PART_SKIN)
    b.loft(0.0, 0.0, [(1.44, 0.048, 0.050), (1.53, 0.046, 0.050)], "M_Person", 8)
    b.blob(0.0, -0.005, 1.605, 0.098, 0.108, 0.122, "M_Person")
    tag(LIMB_BODY, PART_HAIR)
    b.blob(0.0, 0.022, 1.635, 0.104, 0.108, 0.108, "M_Person")
    b.tag = None
    b.build(r)
    finish("Characters", "person", 0.5, 0.5)


# --------------------------------------------------------------------------------------------
# Product packs
# --------------------------------------------------------------------------------------------

# Every pack shape fills a 1 m cube centred on the origin; the game scales it to the product's real size.
# The product shader (godot/Assets/Shaders/product.gdshader) colours the parts from the product's own colour.
# It reads V of each face's UV as part / 8.
PACK_BODY, PACK_LABEL, PACK_CAP, PACK_METAL, PACK_TRAY, PACK_PRINTED = 0, 1, 2, 3, 4, 5


def pack(name, shape):
    reset_scene()
    r = root("SM_Products_" + name.title().replace("_", ""), 1.0, 1.0, 1.0)
    b = MeshBuilder("Pack")

    def part(index):
        b.tag = (0.5 / 8.0, (index + 0.5) / 8.0)

    shape(b, part)
    b.tag = None
    b.build(r)
    finish_wall("Products", name)      # no footprint to validate: packs are scaled by the game


def _profile(b, part, spans, segments):
    """A round pack from (part, [(z, radius), ...]) spans, kept to very few triangles: thousands are on screen."""
    for index, rings in spans:
        part(index)
        b.loft(0, 0, [(z, radius, radius) for z, radius in rings], "M_Person", segments)


def pack_box(b, part):
    part(PACK_PRINTED)
    b.box(-0.5, 0.5, -0.5, 0.5, -0.5, 0.5, "M_Person", bevel=0)


def pack_bottle(b, part):
    _profile(b, part, [(PACK_BODY, [(-0.5, 0.47), (-0.22, 0.49)]),
                       (PACK_LABEL, [(-0.22, 0.5), (0.08, 0.5)]),
                       (PACK_BODY, [(0.08, 0.49), (0.26, 0.30), (0.40, 0.15)]),
                       (PACK_CAP, [(0.40, 0.19), (0.50, 0.19)])], 6)


def pack_can(b, part):
    _profile(b, part, [(PACK_LABEL, [(-0.5, 0.5), (0.46, 0.5)]), (PACK_METAL, [(0.46, 0.5), (0.5, 0.44)])], 8)


def pack_jar(b, part):
    _profile(b, part, [(PACK_BODY, [(-0.5, 0.48), (-0.28, 0.49)]),
                       (PACK_LABEL, [(-0.28, 0.5), (0.12, 0.5)]),
                       (PACK_BODY, [(0.12, 0.49), (0.30, 0.42)]),
                       (PACK_CAP, [(0.28, 0.46), (0.5, 0.46)])], 8)


def pack_tub(b, part):
    _profile(b, part, [(PACK_LABEL, [(-0.5, 0.38), (0.36, 0.48)]), (PACK_CAP, [(0.36, 0.5), (0.5, 0.5)])], 8)


def pack_bag(b, part):
    part(PACK_PRINTED)
    b.blob(0, 0, -0.04, 0.5, 0.5, 0.46, "M_Person", subdivisions=1)
    part(PACK_BODY)
    b.box(-0.40, 0.40, -0.08, 0.08, 0.30, 0.5, "M_Person", bevel=0)       # crimped top


def pack_tray(b, part):
    part(PACK_TRAY)
    b.loft(0, 0, [(-0.5, 0.60, 0.60), (-0.05, 0.70, 0.70)], "M_Person", 4)
    part(PACK_BODY)
    b.box(-0.36, 0.36, -0.36, 0.36, -0.05, 0.34, "M_Person", bevel=0)
    part(PACK_LABEL)
    b.box(-0.20, 0.20, -0.20, 0.20, 0.34, 0.40, "M_Person", bevel=0)


def pack_round(b, part):
    part(PACK_BODY)
    b.blob(0, 0, 0, 0.5, 0.5, 0.5, "M_Person", subdivisions=1)


PACKS = {"product_box": pack_box, "product_bottle": pack_bottle, "product_can": pack_can, "product_jar": pack_jar,
         "product_tub": pack_tub, "product_bag": pack_bag, "product_tray": pack_tray, "product_round": pack_round}


def packs():
    for name, shape in PACKS.items():
        pack(name, shape)


# --------------------------------------------------------------------------------------------

def main():
    # "blender -b --factory-startup -P this_file -- name [name...]" regenerates only the named assets.
    only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if only:
        for name in only:
            globals()[name]()
        print("[done] " + ", ".join(only))
        return

    wall_segment()
    door_single()
    door_double()
    door_auto_entrance()
    gondola_single_1000()
    gondola_double_1000()
    gondola_end_1000()
    chiller_multideck_1000()
    glass_door_cabinet("chiller_drinks_glassdoor_1000", "SM_Refrigeration_ChillerDrinksGlassDoor_1000", 1.0, 1.0, 2.0, 2, "M_AccentRed")
    glass_door_cabinet("freezer_upright_glassdoor_1000", "SM_Refrigeration_FreezerUprightGlassDoor_1000", 1.0, 1.0, 2.0, 2, "M_AccentBlue")
    freezer_chest_island_2000()
    checkout_belt_3000()
    checkout_kiosk_2000()
    self_checkout_1000()
    window("window_1000", "SM_Buildings_Window_1000", 1)
    window("window_2000", "SM_Buildings_Window_2000", 2)
    column_500()
    pallet_racking_2000()
    industrial_shelving_1000()
    pallet_1000()
    roll_cage_1000()
    cold_store("cold_store_2000", "SM_Warehouse_ColdStore_2000", "M_AccentBlue")
    cold_store("freezer_store_2000", "SM_Warehouse_FreezerStore_2000", "M_Ice")
    bakery_oven_1000()
    bakery_mixer_1000()
    prep_table_2000()
    serve_counter("counter_meat_2000", "SM_Departments_CounterMeat_2000", "M_AccentRed", "M_Steel")
    serve_counter("counter_fish_2000", "SM_Departments_CounterFish_2000", "M_AccentBlue", "M_Ice")
    serve_counter("counter_deli_2000", "SM_Departments_CounterDeli_2000", "M_AccentGreen", "M_MetalWhite")
    produce_display_2000()
    bakery_display_1000()
    staff_lockers_1000()
    staff_table_2000()
    office_desk_2000()
    basket_stack_500()
    trolley_bay_2000()
    bench_2000()
    plant_pot_500()
    litter_bin_500()
    promo_stand_1000()
    bollard_500()
    goods_in_point_500()
    delivery_lorry()
    trolley_shelter_3000()
    cycle_rack_2000()
    person()
    packs()
    print("[done] all placeholder assets generated")


if __name__ == "__main__":
    try:
        main()
    except Exception:
        import traceback
        traceback.print_exc()
        sys.exit(1)
