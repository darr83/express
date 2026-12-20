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
    "M_MetalWhite":   (0.88, 0.89, 0.90, 1.0, 0.1, 0.45, 0.0),
    "M_MetalGrey":    (0.48, 0.50, 0.53, 1.0, 0.6, 0.40, 0.0),
    "M_MetalDark":    (0.12, 0.13, 0.15, 1.0, 0.5, 0.50, 0.0),
    "M_Steel":        (0.72, 0.74, 0.76, 1.0, 0.9, 0.30, 0.0),
    "M_PlasticBlack": (0.05, 0.05, 0.06, 1.0, 0.0, 0.60, 0.0),
    "M_Belt":         (0.03, 0.03, 0.03, 1.0, 0.0, 0.90, 0.0),
    "M_Glass":        (0.70, 0.86, 0.92, 0.28, 0.0, 0.05, 0.0),
    "M_AccentBlue":   (0.05, 0.22, 0.55, 1.0, 0.0, 0.50, 0.0),
    "M_AccentRed":    (0.70, 0.08, 0.08, 1.0, 0.0, 0.50, 0.0),
    "M_AccentGreen":  (0.10, 0.45, 0.20, 1.0, 0.0, 0.50, 0.0),
    "M_ShelfEdge":    (0.95, 0.85, 0.30, 1.0, 0.0, 0.60, 0.0),
    "M_Wood":         (0.45, 0.30, 0.18, 1.0, 0.0, 0.70, 0.0),
    "M_Interior":     (0.80, 0.90, 0.96, 1.0, 0.0, 0.50, 0.0),
    "M_Light":        (1.00, 0.98, 0.90, 1.0, 0.0, 0.30, 2.5),
    "M_Screen":       (0.10, 0.35, 0.80, 1.0, 0.0, 0.20, 1.2),
    "M_Fabric":       (0.15, 0.16, 0.20, 1.0, 0.0, 0.95, 0.0),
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
    """Collects axis-aligned boxes into a single mesh with one material slot per material used."""

    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.slots = []

    def box(self, x0, x1, y0, y1, z0, z1, mat):
        """Adds a box spanning the given ranges, in metres."""
        size = Vector((x1 - x0, y1 - y0, z1 - z0))
        if min(size) <= 0:
            raise ValueError(f"{self.name}: box with non-positive size {tuple(size)}")
        centre = Vector(((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2))
        matrix = Matrix.Translation(centre) @ Matrix.Diagonal((size.x, size.y, size.z, 1.0))
        result = bmesh.ops.create_cube(self.bm, size=1.0, matrix=matrix, calc_uvs=True)
        if mat not in self.slots:
            self.slots.append(mat)
        index = self.slots.index(mat)
        faces = set()
        for v in result["verts"]:
            faces.update(v.link_faces)
        for f in faces:
            f.material_index = index
            f.smooth = False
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
        if parent is not None:
            obj.parent = parent
        return obj


def collision_box(name, w, d, h, parent=None):
    """A box collider. The '-convcolonly' suffix tells Godot to import it as a convex collision shape."""
    b = MeshBuilder(f"{name}_Collision-convcolonly")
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
    MeshBuilder("Wall").box(-0.5, 0.5, -WALL_T / 2, WALL_T / 2, 0, WALL_H, "M_WallPaint").build(r)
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
    MeshBuilder("Lintel").box(-half, half, -WALL_T / 2, WALL_T / 2, DOOR_H, WALL_H, "M_WallPaint").build(parent)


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
    MeshBuilder("Lintel").box(-1.0, 1.0, -WALL_T / 2, WALL_T / 2, DOOR_H + 0.2, WALL_H, "M_WallPaint").build(r)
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
    b.box(0.02, 0.10, yb + 0.10, yb + 0.18, 0.74, 1.10, "M_MetalDark")            # screen pole
    b.box(-0.14, 0.26, yb + 0.11, yb + 0.14, 1.00, 1.28, "M_Screen")              # till screen
    b.box(-0.36, -0.20, yb + 0.06, yb + 0.22, 0.74, 0.80, "M_MetalDark")          # card reader
    b.box(-0.02, 0.38, d / 2 - 0.50, d / 2 - 0.10, 0.42, 0.50, "M_Fabric")        # seat
    b.box(0.14, 0.22, d / 2 - 0.34, d / 2 - 0.26, 0, 0.42, "M_MetalDark")
    b.box(-0.02, 0.38, d / 2 - 0.14, d / 2 - 0.10, 0.50, 0.90, "M_Fabric")
    b.box(-w / 2 + 0.02, -w / 2 + 0.06, yb - 0.02, yb + 0.02, 0.82, h, "M_MetalDark")   # lane light pole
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
    b.box(-0.27, -0.23, d / 2 - 0.08, d / 2 - 0.04, 1.50, h - 0.08, "M_MetalDark")  # status light pole
    b.box(-0.30, -0.20, d / 2 - 0.11, d / 2 - 0.01, h - 0.08, h, "M_Light")
    b.build(r)
    collision_box("SelfCheckout", w, d, 1.5, r)
    empty("ATTACH_Customer", (-0.1, -d / 2 - 0.35, 0), r)
    finish("Checkout", "self_checkout_1000", w, d)


# --------------------------------------------------------------------------------------------

def main():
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
    print("[done] all placeholder assets generated")


if __name__ == "__main__":
    try:
        main()
    except Exception:
        import traceback
        traceback.print_exc()
        sys.exit(1)
