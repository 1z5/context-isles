"""
ContextIsles M3.9 — Deterministic Headless Blender 5.2.6 Stylized 3D Asset Generator (MIT License).
Generates sculpted, UV-unwrapped, smooth/faceted anime 3D FBX meshes into:
  unity/Assets/AssetsFree/Models/M39/

Run via:
  /Applications/Blender.app/Contents/MacOS/Blender --background --python tools/blender/generate_m39_stylized_assets.py
"""
import math
import os
import random
import bpy
import bmesh
from mathutils import Matrix, Vector, Euler

ROOT_DIR = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT_DIR = os.path.join(ROOT_DIR, "unity", "Assets", "AssetsFree", "Models", "M39")
os.makedirs(OUT_DIR, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_mat(name, rgba, roughness=0.55, metallic=0.0):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name=name)
        m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = rgba
        bsdf.inputs["Roughness"].default_value = roughness
        bsdf.inputs["Metallic"].default_value = metallic
    return m


def add_mesh_object(name, bm, smooth=True, mat=None):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    if smooth:
        mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
    else:
        mesh.polygons.foreach_set("use_smooth", [False] * len(mesh.polygons))
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    if mat is not None:
        obj.data.materials.append(mat)
    return obj


def export_objects(filename, objects):
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    path = os.path.join(OUT_DIR, filename)
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=True,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=True,
        axis_forward="-Z",
        axis_up="Y",
        mesh_smooth_type="FACE",
        use_mesh_modifiers=True,
        add_leaf_bones=False,
    )
    tri_count = sum(len(o.data.polygons) for o in objects if o.type == "MESH")
    print(f"[M3.9 Blender] Exported {filename} ({len(objects)} obj, ~{tri_count} polys)")


def add_lofted_tube(bm, points, radii, sides=12, cap_start=True, cap_end=True, uv_layer=None):
    """Loft a smooth tubular branch/body along 3D center points with per-station radius or (rx, ry)."""
    rings = []
    n = len(points)
    prev_up = Vector((0, 0, 1))
    for i, p in enumerate(points):
        if i == 0:
            tangent = (points[1] - points[0]).normalized()
        elif i == n - 1:
            tangent = (points[-1] - points[-2]).normalized()
        else:
            tangent = (points[i + 1] - points[i - 1]).normalized()
        if tangent.length < 1e-6:
            tangent = Vector((0, 0, 1))
        up = prev_up
        if abs(tangent.dot(up)) > 0.94:
            up = Vector((1, 0, 0)) if abs(tangent.x) < 0.9 else Vector((0, 1, 0))
        right = tangent.cross(up).normalized()
        up = right.cross(tangent).normalized()
        prev_up = up

        rad = radii[i]
        rx, ry = rad if isinstance(rad, tuple) else (rad, rad)
        ring = []
        for s in range(sides):
            ang = (s / sides) * math.tau
            pt = p + right * (math.cos(ang) * rx) + up * (math.sin(ang) * ry)
            ring.append(bm.verts.new(pt))
        rings.append(ring)

    faces = []
    for i in range(n - 1):
        u0 = i / max(1, n - 1)
        u1 = (i + 1) / max(1, n - 1)
        for s in range(sides):
            sn = (s + 1) % sides
            v0, v1, v2, v3 = rings[i][s], rings[i][sn], rings[i + 1][sn], rings[i + 1][s]
            try:
                f = bm.faces.new((v0, v1, v2, v3))
                faces.append(f)
                if uv_layer is not None:
                    va = s / sides
                    vb = (s + 1) / sides
                    f.loops[0][uv_layer].uv = (u0, va)
                    f.loops[1][uv_layer].uv = (u0, vb)
                    f.loops[2][uv_layer].uv = (u1, vb)
                    f.loops[3][uv_layer].uv = (u1, va)
            except ValueError:
                pass

    if cap_start and len(rings[0]) >= 3:
        try:
            bm.faces.new(list(reversed(rings[0])))
        except ValueError:
            pass
    if cap_end and len(rings[-1]) >= 3:
        try:
            bm.faces.new(rings[-1])
        except ValueError:
            pass
    return rings


def add_faceted_blob(bm, center, scale_xyz, subdiv=2, noise_amp=0.18, seed=1, flatten_bottom=False):
    rng = random.Random(seed)
    res = bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    verts = res["verts"]
    phases = [(rng.uniform(0, 6.28), rng.uniform(1.5, 3.3)) for _ in range(4)]
    for v in verts:
        p = v.co.copy()
        n = (
            math.sin(p.x * phases[0][1] + phases[0][0]) * math.cos(p.y * phases[1][1] + phases[1][0])
            + 0.6 * math.sin(p.z * phases[2][1] + p.x * phases[3][1] + phases[2][0])
        )
        r = 1.0 + n * noise_amp
        v.co = Vector((
            p.x * r * scale_xyz[0] + center[0],
            p.y * r * scale_xyz[1] + center[1],
            p.z * r * scale_xyz[2] + center[2],
        ))
        if flatten_bottom and v.co.z < center[2] - scale_xyz[2] * 0.45:
            v.co.z = center[2] - scale_xyz[2] * 0.45


def add_box(bm, center, size_xyz, rot_euler=(0, 0, 0), bevel_width=0.0):
    mat = Matrix.Translation(center) @ Euler(rot_euler, "XYZ").to_matrix().to_4x4() @ Matrix.Diagonal((size_xyz[0], size_xyz[1], size_xyz[2], 1.0))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    if bevel_width > 0.0:
        verts = res["verts"]
        edges = list({e for v in verts for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=edges, offset=bevel_width, segments=1, affect="EDGES", clamp_overlap=True)


def add_cone(bm, center, r1, r2, depth, segs=8, rot_euler=(0, 0, 0)):
    mat = Matrix.Translation(center) @ Euler(rot_euler, "XYZ").to_matrix().to_4x4()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=depth, matrix=mat)


# ==============================================================================
# 1. STYLIZED ANIME TREE (Trunk + Sculpted Layered Canopy Cloud)
# ==============================================================================
def build_stylized_tree():
    clear_scene()
    # Trunk with flaring roots + curved bole + 3 organic boughs
    bm_t = bmesh.new()
    trunk_pts = [
        Vector((0.0, 0.0, -0.05)),
        Vector((0.02, 0.01, 0.45)),
        Vector((0.08, -0.03, 1.15)),
        Vector((0.04, 0.04, 1.95)),
        Vector((-0.02, 0.06, 2.75)),
    ]
    trunk_rads = [0.36, 0.25, 0.20, 0.16, 0.10]
    add_lofted_tube(bm_t, trunk_pts, trunk_rads, sides=10)

    # 4 flaring ground roots
    for k in range(4):
        ang = k * (math.tau / 4.0) + 0.35
        dx, dy = math.cos(ang), math.sin(ang)
        add_lofted_tube(
            bm_t,
            [Vector((dx * 0.14, dy * 0.14, 0.42)), Vector((dx * 0.36, dy * 0.36, 0.16)), Vector((dx * 0.56, dy * 0.56, -0.04))],
            [0.14, 0.10, 0.04],
            sides=7,
        )

    # 3 reaching branches
    branches = [
        ([Vector((0.06, 0.02, 1.85)), Vector((0.48, 0.25, 2.38)), Vector((0.92, 0.45, 2.78))], [0.13, 0.09, 0.05]),
        ([Vector((0.02, 0.03, 2.05)), Vector((-0.44, -0.26, 2.52)), Vector((-0.88, -0.44, 2.86))], [0.12, 0.08, 0.045]),
        ([Vector((0.00, 0.05, 2.20)), Vector((-0.20, 0.48, 2.68)), Vector((-0.36, 0.85, 2.98))], [0.11, 0.075, 0.04]),
    ]
    for pts, rads in branches:
        add_lofted_tube(bm_t, pts, rads, sides=8)

    trunk_obj = add_mesh_object("StylizedTree_Trunk", bm_t, smooth=True)
    export_objects("StylizedTree_Trunk.fbx", [trunk_obj])

    # Sculpted puffy layered anime canopy (9 asymmetric organic clusters)
    clear_scene()
    bm_c = bmesh.new()
    clusters = [
        ((0.0, 0.0, 3.45), (1.35, 1.30, 0.98), 11),
        ((0.95, 0.45, 2.92), (0.98, 0.92, 0.72), 23),
        ((-0.92, -0.42, 3.02), (0.96, 0.90, 0.74), 37),
        ((-0.42, 0.88, 2.88), (0.88, 0.86, 0.68), 53),
        ((0.48, -0.82, 2.82), (0.85, 0.82, 0.64), 71),
        ((0.22, 0.16, 4.18), (0.88, 0.84, 0.62), 89),
        ((-0.65, 0.40, 3.72), (0.76, 0.74, 0.56), 101),
        ((0.72, -0.35, 3.60), (0.78, 0.72, 0.54), 113),
        ((0.0, -0.15, 2.52), (0.72, 0.70, 0.46), 131),
    ]
    for ctr, sc, sd in clusters:
        add_faceted_blob(bm_c, ctr, sc, subdiv=2, noise_amp=0.17, seed=sd, flatten_bottom=True)
    canopy_obj = add_mesh_object("StylizedTree_Canopy", bm_c, smooth=True)
    export_objects("StylizedTree_Canopy.fbx", [canopy_obj])


# ==============================================================================
# 2. CAMP REST PAVILION (Curved Upturned East-Asian Roof + Timber Frame/Bench)
# ==============================================================================
def build_stylized_pavilion():
    clear_scene()
    # Frame: chamfered stepped deck, stone plinths, tapered posts, rafters & curved bench
    bm_f = bmesh.new()
    add_box(bm_f, (0, 0, 0.09), (5.3, 3.7, 0.18), bevel_width=0.05)
    add_box(bm_f, (0, 0, 0.21), (4.9, 3.3, 0.08), bevel_width=0.03)
    for px in (-2.15, 2.15):
        for py in (-1.38, 1.38):
            add_cone(bm_f, (px, py, 0.34), 0.28, 0.20, 0.22, segs=8)
            add_cone(bm_f, (px, py, 1.62), 0.14, 0.115, 2.45, segs=10)
            # Decorative bracket capital
            add_box(bm_f, (px, py, 2.74), (0.48, 0.48, 0.14), bevel_width=0.03)
            add_box(bm_f, (px, py, 2.86), (0.64, 0.64, 0.10), bevel_width=0.02)
    # Cross tie beams
    add_box(bm_f, (0, -1.38, 2.72), (4.6, 0.18, 0.20), bevel_width=0.03)
    add_box(bm_f, (0, 1.38, 2.72), (4.6, 0.18, 0.20), bevel_width=0.03)
    add_box(bm_f, (-2.15, 0, 2.72), (0.18, 3.0, 0.20), bevel_width=0.03)
    add_box(bm_f, (2.15, 0, 2.72), (0.18, 3.0, 0.20), bevel_width=0.03)
    # Cozy bench inside pavilion
    add_box(bm_f, (0, -0.52, 0.60), (2.75, 0.68, 0.10), bevel_width=0.025)
    add_box(bm_f, (0, -0.82, 0.96), (2.75, 0.10, 0.56), rot_euler=(-0.14, 0, 0), bevel_width=0.025)
    for bx in (-1.08, 1.08):
        add_box(bm_f, (bx, -0.52, 0.38), (0.16, 0.56, 0.36), bevel_width=0.02)

    frame_obj = add_mesh_object("StylizedPavilion_Frame", bm_f, smooth=False)
    export_objects("StylizedPavilion_Frame.fbx", [frame_obj])

    # Sweeping concave upturned pavilion roof (lofted tiered pagoda hip roof)
    clear_scene()
    bm_r = bmesh.new()
    tiers = [
        # (half_x, half_y, z_center, corner_lift)
        (3.35, 2.48, 2.88, 0.34),
        (2.85, 2.08, 3.12, 0.16),
        (2.10, 1.48, 3.48, 0.05),
        (1.25, 0.72, 3.92, 0.00),
        (0.75, 0.14, 4.18, 0.00),
    ]
    rings = []
    segs_per_edge = 4
    for hx, hy, zc, lift in tiers:
        ring = []
        corners = [(-hx, -hy), (hx, -hy), (hx, hy), (-hx, hy)]
        for ci in range(4):
            c0 = corners[ci]
            c1 = corners[(ci + 1) % 4]
            for s in range(segs_per_edge):
                t = s / segs_per_edge
                x = c0[0] + (c1[0] - c0[0]) * t
                y = c0[1] + (c1[1] - c0[1]) * t
                # Corner flare upward near t=0 or t=1
                corner_w = abs(2.0 * t - 1.0) ** 2.2
                z = zc + lift * corner_w
                ring.append(bm_r.verts.new((x, y, z)))
        rings.append(ring)

    ring_len = len(rings[0])
    for i in range(len(rings) - 1):
        for j in range(ring_len):
            jn = (j + 1) % ring_len
            bm_r.faces.new((rings[i][j], rings[i][jn], rings[i + 1][jn], rings[i + 1][j]))
    bm_r.faces.new(rings[-1])
    bm_r.faces.new(list(reversed(rings[0])))

    # Roof ridge beam + upturned ridge finials
    add_box(bm_r, (0, 0, 4.24), (1.75, 0.22, 0.20), bevel_width=0.04)
    for rx in (-0.92, 0.92):
        add_box(bm_r, (rx, 0, 4.36), (0.24, 0.24, 0.28), rot_euler=(0, 0.25 if rx > 0 else -0.25, 0), bevel_width=0.04)

    roof_obj = add_mesh_object("StylizedPavilion_Roof", bm_r, smooth=False)
    export_objects("StylizedPavilion_Roof.fbx", [roof_obj])


# ==============================================================================
# 3. STYLIZED ARCHWAY (Tide Departure Arch, Meadow Gate & Ruins Arch)
# ==============================================================================
def build_stylized_arch():
    clear_scene()
    bm_s = bmesh.new()
    # Unit span = 4.6m, height = 4.4m (scalable for Ruins/Meadow arches)
    for sx in (-2.3, 2.3):
        add_box(bm_s, (sx, 0, 0.24), (0.92, 0.92, 0.48), bevel_width=0.06)
        add_cone(bm_s, (sx, 0, 2.28), 0.34, 0.28, 3.65, segs=8)
        add_box(bm_s, (sx, 0, 4.12), (0.86, 0.86, 0.28), bevel_width=0.05)

    # Curved arched upper lintel with sweeping upturned winged ends
    arch_pts = []
    for i in range(11):
        t = (i / 10.0) * 2.0 - 1.0  # -1..1
        x = t * 3.15
        # Graceful torii-fantasy curve: rises gently at outer tips, slightly vaulted in middle
        z = 4.42 + 0.28 * (t * t) ** 1.6 + 0.10 * math.cos(t * math.pi * 0.5)
        arch_pts.append(Vector((x, 0.0, z)))
    add_lofted_tube(bm_s, arch_pts, [(0.34, 0.28)] * len(arch_pts), sides=8)

    # Secondary lower tie-beam + sculpted keystone
    add_box(bm_s, (0, 0, 3.92), (5.0, 0.34, 0.26), bevel_width=0.04)
    add_box(bm_s, (0, 0, 4.55), (0.62, 0.72, 0.68), bevel_width=0.06)

    stone_obj = add_mesh_object("StylizedArch_Stone", bm_s, smooth=False)
    export_objects("StylizedArch_Stone.fbx", [stone_obj])

    clear_scene()
    bm_r = bmesh.new()
    add_box(bm_r, (0, 0, 4.74), (4.8, 0.16, 0.14), bevel_width=0.02)
    add_cone(bm_r, (0, 0, 5.15), 0.26, 0.0, 0.45, segs=6)
    add_cone(bm_r, (0, 0, 4.80), 0.0, 0.26, 0.25, segs=6)
    rune_obj = add_mesh_object("StylizedArch_Runes", bm_r, smooth=False)
    export_objects("StylizedArch_Runes.fbx", [rune_obj])


# ==============================================================================
# 4. STONE LANTERN, BOULDER, UNDERSPIRE, GRASS, FLOWERS, PLANTER, PILLARS, OBELISK, HEARTH
# ==============================================================================
def build_environment_props():
    # --- Stone Lantern ---
    clear_scene()
    bm = bmesh.new()
    add_cone(bm, (0, 0, 0.12), 0.38, 0.26, 0.24, segs=8)
    add_cone(bm, (0, 0, 0.92), 0.17, 0.13, 1.42, segs=8)
    add_cone(bm, (0, 0, 1.70), 0.34, 0.36, 0.16, segs=6)
    for k in range(4):
        ang = k * (math.tau / 4.0) + math.pi * 0.25
        add_box(bm, (math.cos(ang) * 0.22, math.sin(ang) * 0.22, 2.02), (0.07, 0.07, 0.48), bevel_width=0.01)
    # Pagoda cap
    add_cone(bm, (0, 0, 2.38), 0.56, 0.14, 0.30, segs=6)
    add_cone(bm, (0, 0, 2.58), 0.10, 0.0, 0.16, segs=6)
    export_objects("StylizedLantern_Stone.fbx", [add_mesh_object("StylizedLantern_Stone", bm, smooth=False)])

    clear_scene()
    bm = bmesh.new()
    add_cone(bm, (0, 0, 2.12), 0.15, 0.0, 0.24, segs=6)
    add_cone(bm, (0, 0, 1.90), 0.0, 0.15, 0.20, segs=6)
    export_objects("StylizedLantern_Core.fbx", [add_mesh_object("StylizedLantern_Core", bm, smooth=False)])

    # --- Faceted Anime Boulder ---
    clear_scene()
    bm = bmesh.new()
    add_faceted_blob(bm, (0, 0, 0.42), (0.95, 0.80, 0.58), subdiv=2, noise_amp=0.26, seed=42, flatten_bottom=True)
    # Shift so lowest vertex sits cleanly at z=0
    min_z = min(v.co.z for v in bm.verts)
    for v in bm.verts:
        v.co.z -= min_z
    export_objects("StylizedBoulder.fbx", [add_mesh_object("StylizedBoulder", bm, smooth=False)])

    # --- Floating Island Craggy Inverted Under-Spire (Top at z=0, tip at z=-1.0, radius ~0.5) ---
    clear_scene()
    bm = bmesh.new()
    rng = random.Random(99)
    levels = [
        (0.00, 0.50, 0.04),
        (-0.22, 0.46, 0.10),
        (-0.48, 0.34, 0.16),
        (-0.75, 0.19, 0.14),
        (-1.00, 0.03, 0.04),
    ]
    sides = 12
    rings = []
    for z, rad, jitter in levels:
        ring = []
        for s in range(sides):
            ang = (s / sides) * math.tau
            r = rad * (1.0 + rng.uniform(-jitter, jitter))
            ring.append(bm.verts.new((math.cos(ang) * r, math.sin(ang) * r, z)))
        rings.append(ring)
    for i in range(len(rings) - 1):
        for s in range(sides):
            sn = (s + 1) % sides
            bm.faces.new((rings[i][s], rings[i][sn], rings[i + 1][sn], rings[i + 1][s]))
    bm.faces.new(rings[0])
    bm.faces.new(list(reversed(rings[-1])))
    # 3 hanging jagged rock stalactites around underside
    for k in range(3):
        ang = k * (math.tau / 3.0) + 0.6
        add_cone(bm, (math.cos(ang) * 0.27, math.sin(ang) * 0.27, -0.45), 0.01, 0.11, 0.48, segs=6)
    export_objects("StylizedUnderSpire.fbx", [add_mesh_object("StylizedUnderSpire", bm, smooth=False)])

    # --- Stylized Multi-Blade Grass Tuft ---
    clear_scene()
    bm = bmesh.new()
    rng = random.Random(7)
    for b in range(11):
        ang = (b / 11.0) * math.tau + rng.uniform(-0.18, 0.18)
        r_out = rng.uniform(0.06, 0.24)
        h = rng.uniform(0.32, 0.64)
        lean = rng.uniform(0.14, 0.34)
        w = rng.uniform(0.055, 0.085)
        dx, dy = math.cos(ang), math.sin(ang)
        px, py = -dy, dx
        # 3-segment gracefully arching tapered blade
        v0l = bm.verts.new((dx * r_out - px * w, dy * r_out - py * w, 0.0))
        v0r = bm.verts.new((dx * r_out + px * w, dy * r_out + py * w, 0.0))
        v1l = bm.verts.new((dx * (r_out + lean * 0.38) - px * w * 0.72, dy * (r_out + lean * 0.38) - py * w * 0.72, h * 0.52))
        v1r = bm.verts.new((dx * (r_out + lean * 0.38) + px * w * 0.72, dy * (r_out + lean * 0.38) + py * w * 0.72, h * 0.52))
        v2 = bm.verts.new((dx * (r_out + lean), dy * (r_out + lean), h))
        bm.faces.new((v0l, v0r, v1r, v1l))
        bm.faces.new((v1l, v1r, v2))
    export_objects("StylizedGrassTuft.fbx", [add_mesh_object("StylizedGrassTuft", bm, smooth=True)])

    # --- Stylized 5-Petal Anime Wildflower Cluster ---
    clear_scene()
    bm = bmesh.new()
    blossoms = [
        (0.0, 0.0, 0.44, 0.16),
        (0.22, 0.14, 0.36, 0.13),
        (-0.20, 0.16, 0.38, 0.13),
        (0.12, -0.22, 0.32, 0.11),
        (-0.18, -0.16, 0.34, 0.12),
    ]
    for fx, fy, fz, rad in blossoms:
        ctr = bm.verts.new((fx, fy, fz - rad * 0.12))
        for p in range(5):
            ang = p * (math.tau / 5.0)
            a1 = ang - 0.46
            a2 = ang + 0.46
            p_l = bm.verts.new((fx + math.cos(a1) * rad * 0.78, fy + math.sin(a1) * rad * 0.78, fz + rad * 0.18))
            p_tip = bm.verts.new((fx + math.cos(ang) * rad * 1.18, fy + math.sin(ang) * rad * 1.18, fz + rad * 0.28))
            p_r = bm.verts.new((fx + math.cos(a2) * rad * 0.78, fy + math.sin(a2) * rad * 0.78, fz + rad * 0.18))
            bm.faces.new((ctr, p_l, p_tip, p_r))
    export_objects("StylizedFlowerCluster.fbx", [add_mesh_object("StylizedFlowerCluster", bm, smooth=True)])

    # --- Molded Stone Planter + Leafy Shrub ---
    clear_scene()
    bm = bmesh.new()
    add_box(bm, (0, 0, 0.10), (3.36, 1.96, 0.20), bevel_width=0.05)
    add_box(bm, (0, 0, 0.28), (3.12, 1.72, 0.24), bevel_width=0.04)
    add_box(bm, (0, 0, 0.44), (3.30, 1.90, 0.10), bevel_width=0.03)
    for cx in (-1.52, 1.52):
        for cy in (-0.82, 0.82):
            add_box(bm, (cx, cy, 0.28), (0.32, 0.32, 0.54), bevel_width=0.04)
    export_objects("StylizedPlanter_Stone.fbx", [add_mesh_object("StylizedPlanter_Stone", bm, smooth=False)])

    clear_scene()
    bm = bmesh.new()
    add_faceted_blob(bm, (-0.58, 0.08, 0.64), (0.68, 0.56, 0.42), subdiv=2, noise_amp=0.22, seed=19, flatten_bottom=True)
    add_faceted_blob(bm, (0.56, -0.06, 0.60), (0.64, 0.54, 0.38), subdiv=2, noise_amp=0.22, seed=29, flatten_bottom=True)
    add_faceted_blob(bm, (0.02, 0.04, 0.72), (0.58, 0.50, 0.42), subdiv=2, noise_amp=0.20, seed=41, flatten_bottom=True)
    export_objects("StylizedShrub.fbx", [add_mesh_object("StylizedShrub", bm, smooth=True)])

    # --- Sculpted Fluted Cover Pillar (2.4m x 3.6m x 2.4m, centered at origin to match existing CombatCover collider!) ---
    clear_scene()
    bm = bmesh.new()
    add_box(bm, (0, 0, -1.62), (2.56, 2.56, 0.36), bevel_width=0.08)
    add_cone(bm, (0, 0, -1.32), 1.24, 1.05, 0.28, segs=8)
    # Octagonal fluted shaft
    add_cone(bm, (0, 0, 0.0), 1.02, 0.94, 2.40, segs=8)
    for k in range(8):
        ang = k * (math.tau / 8.0)
        add_box(bm, (math.cos(ang) * 0.96, math.sin(ang) * 0.96, 0.0), (0.20, 0.20, 2.30), rot_euler=(0, 0, ang), bevel_width=0.03)
    add_cone(bm, (0, 0, 1.32), 1.04, 1.26, 0.28, segs=8)
    add_box(bm, (0, 0, 1.62), (2.56, 2.56, 0.34), bevel_width=0.08)
    export_objects("StylizedCoverPillar.fbx", [add_mesh_object("StylizedCoverPillar", bm, smooth=False)])

    # --- Carved Octagonal Obelisk Pedestal + Faceted Crystal Spire ---
    clear_scene()
    bm = bmesh.new()
    add_cone(bm, (0, 0, 0.14), 1.10, 0.96, 0.28, segs=8)
    add_cone(bm, (0, 0, 0.36), 0.88, 0.72, 0.18, segs=8)
    for k in range(4):
        ang = k * (math.tau / 4.0) + math.pi * 0.25
        add_box(bm, (math.cos(ang) * 0.78, math.sin(ang) * 0.78, 0.42), (0.22, 0.22, 0.56), rot_euler=(0, 0, ang), bevel_width=0.03)
    export_objects("StylizedObelisk_Stone.fbx", [add_mesh_object("StylizedObelisk_Stone", bm, smooth=False)])

    clear_scene()
    bm = bmesh.new()
    add_cone(bm, (0, 0, 0.80), 0.0, 0.42, 0.72, segs=6)
    add_cone(bm, (0, 0, 1.56), 0.42, 0.30, 0.82, segs=6)
    add_cone(bm, (0, 0, 2.48), 0.30, 0.0, 1.04, segs=6)
    export_objects("StylizedObelisk_Crystal.fbx", [add_mesh_object("StylizedObelisk_Crystal", bm, smooth=False)])

    # --- Sculpted Campfire Hearth Base & Star Crystal Core ---
    clear_scene()
    bm = bmesh.new()
    add_cone(bm, (0, 0, 0.14), 1.38, 1.24, 0.28, segs=12)
    add_cone(bm, (0, 0, 0.36), 1.02, 0.90, 0.20, segs=12)
    for k in range(6):
        ang = k * (math.tau / 6.0)
        add_box(bm, (math.cos(ang) * 1.12, math.sin(ang) * 1.12, 0.32), (0.28, 0.18, 0.36), rot_euler=(0, 0, ang), bevel_width=0.03)
    export_objects("StylizedHearth_Base.fbx", [add_mesh_object("StylizedHearth_Base", bm, smooth=False)])

    clear_scene()
    bm = bmesh.new()
    add_cone(bm, (0, 0, 0.36), 0.32, 0.0, 0.72, segs=6)
    add_cone(bm, (0, 0, -0.30), 0.0, 0.32, 0.60, segs=6)
    for k in range(3):
        ang = k * (math.tau / 3.0)
        add_cone(bm, (math.cos(ang) * 0.28, math.sin(ang) * 0.28, 0.06), 0.12, 0.0, 0.48, segs=4, rot_euler=(0.35, 0.2, ang))
    export_objects("StylizedHearth_Core.fbx", [add_mesh_object("StylizedHearth_Core", bm, smooth=False)])


# ==============================================================================
# 5. ABYSSAL WHALE MESH (DeepSeek Q Ultimate Showstopper — 18-Station Sculpted Whale!)
# ==============================================================================
def build_abyssal_whale():
    clear_scene()
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # Whale swims along +Y in Blender -> +Z in Unity (axis_forward='-Z', axis_up='Y' maps +Y -> +Z!).
    # Wait: let's verify standard Blender FBX (-Z forward, Y up): Blender (0, +1, 0) maps to Unity (0, 0, +1)?
    # Actually in Blender: Front view is -Y, Up is +Z. With axis_forward='-Z', axis_up='Y',
    # Blender -Y -> Unity -Z, so Blender +Y -> Unity +Z! Let's orient snout at +Y (so snout leads +Z in Unity!).
    stations = [
        # (y_along_spine, z_arch, half_width_x, half_height_z)
        (3.45, 0.08, 0.05, 0.05),
        (3.25, 0.14, 0.42, 0.28),
        (2.85, 0.20, 0.78, 0.52),
        (2.30, 0.26, 0.98, 0.68),
        (1.65, 0.30, 1.06, 0.76),
        (0.95, 0.30, 1.04, 0.78),
        (0.25, 0.26, 0.94, 0.72),
        (-0.45, 0.18, 0.78, 0.62),
        (-1.15, 0.08, 0.60, 0.48),
        (-1.80, -0.02, 0.42, 0.34),
        (-2.38, -0.06, 0.28, 0.22),
        (-2.85, -0.02, 0.18, 0.15),
        (-3.25, 0.06, 0.12, 0.10),
    ]
    sides = 16
    rings = []
    for idx, (y, zc, rx, rz) in enumerate(stations):
        ring = []
        for s in range(sides):
            ang = (s / sides) * math.tau
            ca, sa = math.cos(ang), math.sin(ang)
            # Slightly fuller dorsal back, gently grooved sleek belly
            z_mod = rz * (1.08 if sa > 0 else 0.92)
            # Subtle ventral pleat ribs on underside of chest
            if sa < -0.25 and 0.4 < y < 2.6:
                z_mod *= 1.0 + 0.03 * math.sin(ca * 10.0)
            ring.append(bm.verts.new((ca * rx, y, zc + sa * z_mod)))
        rings.append(ring)

    n = len(rings)
    for i in range(n - 1):
        u0 = i / (n - 1)
        u1 = (i + 1) / (n - 1)
        for s in range(sides):
            sn = (s + 1) % sides
            f = bm.faces.new((rings[i][s], rings[i][sn], rings[i + 1][sn], rings[i + 1][s]))
            f.loops[0][uv].uv = (u0, s / sides)
            f.loops[1][uv].uv = (u0, (s + 1) / sides)
            f.loops[2][uv].uv = (u1, (s + 1) / sides)
            f.loops[3][uv].uv = (u1, s / sides)
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])

    # Sweeping curved humpback pectoral fins (left & right hydrofoils)
    for side in (-1.0, 1.0):
        fin_pts = [
            Vector((side * 0.85, 1.25, -0.08)),
            Vector((side * 1.55, 0.82, -0.22)),
            Vector((side * 2.28, 0.15, -0.34)),
            Vector((side * 2.82, -0.52, -0.36)),
            Vector((side * 3.05, -0.92, -0.32)),
        ]
        fin_rads = [(0.44, 0.10), (0.38, 0.075), (0.28, 0.055), (0.16, 0.035), (0.04, 0.015)]
        add_lofted_tube(bm, fin_pts, fin_rads, sides=10, uv_layer=uv)

    # Sweeping crescent tail flukes (left & right graceful wings)
    for side in (-1.0, 1.0):
        fluke_pts = [
            Vector((side * 0.06, -3.12, 0.05)),
            Vector((side * 0.65, -3.38, 0.14)),
            Vector((side * 1.32, -3.76, 0.24)),
            Vector((side * 1.88, -4.18, 0.30)),
            Vector((side * 2.15, -4.42, 0.32)),
        ]
        fluke_rads = [(0.34, 0.075), (0.42, 0.06), (0.34, 0.045), (0.18, 0.025), (0.04, 0.012)]
        add_lofted_tube(bm, fluke_pts, fluke_rads, sides=10, uv_layer=uv)

    # Swept dorsal fin crest along upper spine
    dorsal_pts = [
        Vector((0.0, 0.15, 0.92)),
        Vector((0.0, -0.35, 1.28)),
        Vector((0.0, -0.82, 1.46)),
        Vector((0.0, -1.08, 1.38)),
    ]
    add_lofted_tube(bm, dorsal_pts, [(0.08, 0.28), (0.06, 0.24), (0.035, 0.14), (0.015, 0.05)], sides=8, uv_layer=uv)

    whale_obj = add_mesh_object("AbyssalWhale_Mesh", bm, smooth=True)
    export_objects("AbyssalWhale_Mesh.fbx", [whale_obj])


# ==============================================================================
# 6. ANIME CRESCENT SLASH ARC MESH (Claude Q & Combat Slashes Showstopper!)
# ==============================================================================
def build_slash_arc_mesh():
    clear_scene()
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # Swept 170-degree curved crescent ribbon with razor-tapered ends and subtle arch camber
    segs = 28
    arc_rad = math.radians(170.0)
    outer_r = 2.65
    inner_r_mid = 1.65
    rings = []
    for i in range(segs + 1):
        u = i / segs
        ang = -arc_rad * 0.5 + u * arc_rad
        # Taper thickness smoothly to 0 at both tips (u=0 and u=1)
        taper = math.sin(u * math.pi) ** 0.72
        band_w = (outer_r - inner_r_mid) * taper
        r_out = outer_r
        r_in = outer_r - max(0.03, band_w)
        r_mid = 0.5 * (r_out + r_in)

        ca, sa = math.cos(ang), math.sin(ang)
        z_camber = 0.16 * taper
        v_in = bm.verts.new((sa * r_in, ca * r_in, -z_camber * 0.4))
        v_mid = bm.verts.new((sa * r_mid, ca * r_mid, z_camber))
        v_out = bm.verts.new((sa * r_out, ca * r_out, 0.0))
        rings.append((v_in, v_mid, v_out, u))

    for i in range(segs):
        a_in, a_mid, a_out, u0 = rings[i]
        b_in, b_mid, b_out, u1 = rings[i + 1]
        f1 = bm.faces.new((a_in, b_in, b_mid, a_mid))
        f1.loops[0][uv].uv = (u0, 0.0)
        f1.loops[1][uv].uv = (u1, 0.0)
        f1.loops[2][uv].uv = (u1, 0.55)
        f1.loops[3][uv].uv = (u0, 0.55)

        f2 = bm.faces.new((a_mid, b_mid, b_out, a_out))
        f2.loops[0][uv].uv = (u0, 0.55)
        f2.loops[1][uv].uv = (u1, 0.55)
        f2.loops[2][uv].uv = (u1, 1.0)
        f2.loops[3][uv].uv = (u0, 1.0)

    slash_obj = add_mesh_object("SlashArc_Mesh", bm, smooth=True)
    export_objects("SlashArc_Mesh.fbx", [slash_obj])


# ==============================================================================
# 7. STYLIZED ENEMIES & BOSS (Slime404, DriftDrone, RuinElite, Boss OOM Construct)
# ==============================================================================
def build_enemies_and_boss():
    # --- 404 Slime (Cute sculpted mochi jelly teardrop with crown sprout, base at Z=0) ---
    clear_scene()
    bm = bmesh.new()
    profile = [
        (0.00, 0.56), (0.08, 0.64), (0.24, 0.63), (0.46, 0.54),
        (0.68, 0.39), (0.84, 0.22), (0.94, 0.08),
    ]
    sides = 16
    rings = []
    for z, rad in profile:
        ring = []
        for s in range(sides):
            ang = (s / sides) * math.tau
            # Cute gentle 4-lobe jelly skirt ripple near base
            wobble = 1.0 + (0.055 * math.cos(ang * 4.0) if z < 0.35 else 0.0)
            ring.append(bm.verts.new((math.cos(ang) * rad * wobble, math.sin(ang) * rad * wobble, z)))
        rings.append(ring)
    for i in range(len(rings) - 1):
        for s in range(sides):
            sn = (s + 1) % sides
            bm.faces.new((rings[i][s], rings[i][sn], rings[i + 1][sn], rings[i + 1][s]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    # Cute ahoge/glitch sprout crest on top
    add_lofted_tube(
        bm,
        [Vector((0, 0, 0.90)), Vector((0.08, -0.05, 1.12)), Vector((0.18, -0.10, 1.24))],
        [0.06, 0.045, 0.015],
        sides=7,
    )
    export_objects("Enemy_Slime404.fbx", [add_mesh_object("Enemy_Slime404", bm, smooth=True)])

    # --- Drift Drone (Sleek beveled cyber-prism + swept twin wing blades) ---
    clear_scene()
    bm = bmesh.new()
    add_cone(bm, (0, 0, 0.26), 0.48, 0.0, 0.52, segs=6)
    add_cone(bm, (0, 0, -0.26), 0.0, 0.48, 0.52, segs=6)
    # Swept aerodynamic wing blades
    for sx in (-1.0, 1.0):
        wing_pts = [
            Vector((sx * 0.42, 0.05, 0.0)),
            Vector((sx * 0.88, -0.18, 0.14)),
            Vector((sx * 1.22, -0.46, 0.02)),
        ]
        add_lofted_tube(bm, wing_pts, [(0.18, 0.06), (0.22, 0.045), (0.04, 0.02)], sides=6)
    # Rear thruster ring
    add_cone(bm, (0, -0.46, 0.0), 0.22, 0.14, 0.24, segs=8, rot_euler=(math.pi * 0.5, 0, 0))
    export_objects("Enemy_DriftDrone.fbx", [add_mesh_object("Enemy_DriftDrone", bm, smooth=False)])

    # --- Ruin Elite (Armored floating sentinel with winged pauldrons + floating curved blades) ---
    clear_scene()
    bm = bmesh.new()
    # Tapered hexagonal armored torso
    add_cone(bm, (0, 0, 1.10), 0.36, 0.64, 1.28, segs=6)
    add_cone(bm, (0, 0, 1.92), 0.64, 0.26, 0.44, segs=6)
    # Winged armored shoulder pauldrons
    for sx in (-1.0, 1.0):
        add_box(bm, (sx * 0.88, 0.0, 1.78), (0.58, 0.68, 0.46), rot_euler=(0.0, sx * -0.32, 0.0), bevel_width=0.06)
        # Floating curved arm-blade
        blade_pts = [
            Vector((sx * 1.18, 0.08, 1.38)),
            Vector((sx * 1.32, 0.22, 0.86)),
            Vector((sx * 1.05, 0.48, 0.38)),
        ]
        add_lofted_tube(bm, blade_pts, [(0.16, 0.05), (0.14, 0.04), (0.02, 0.015)], sides=6)
    # Sculpted floating rune crown ring
    bmesh.ops.create_cone(bm, cap_ends=False, segments=12, radius1=0.66, radius2=0.66, depth=0.14, matrix=Matrix.Translation((0, 0, 2.45)))
    export_objects("Enemy_RuinElite.fbx", [add_mesh_object("Enemy_RuinElite", bm, smooth=False)])

    # --- Summit Boss · OOM Construct (Sculpted Icosahedral Crystal Core + Toroidal Armillary Halo + Crystal Obelisk Shards) ---
    clear_scene()
    bm = bmesh.new()
    res = bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1.08)
    edges = list({e for v in res["verts"] for e in v.link_edges})
    bmesh.ops.bevel(bm, geom=edges, offset=0.09, segments=1, affect="EDGES", clamp_overlap=True)
    # Elongated vertical crystal crown/keel spikes on core
    add_cone(bm, (0, 0, 1.32), 0.42, 0.0, 0.85, segs=6)
    add_cone(bm, (0, 0, -1.32), 0.0, 0.42, 0.85, segs=6)
    export_objects("Boss_OOMConstruct_Core.fbx", [add_mesh_object("Boss_OOMConstruct_Core", bm, smooth=False)])

    clear_scene()
    bm = bmesh.new()
    # Sculpted toroidal armillary ring (radius 1.45, tube radius 0.11, 24 segments) + 8 cardinal runic teeth
    ring_segs = 24
    tube_segs = 6
    R = 1.45
    r_tube = 0.11
    t_rings = []
    for i in range(ring_segs):
        ang = (i / ring_segs) * math.tau
        ca, sa = math.cos(ang), math.sin(ang)
        c = Vector((ca * R, sa * R, 0.0))
        rad_dir = Vector((ca, sa, 0.0))
        tr = []
        for j in range(tube_segs):
            ja = (j / tube_segs) * math.tau
            pt = c + rad_dir * (math.cos(ja) * r_tube) + Vector((0, 0, math.sin(ja) * r_tube))
            tr.append(bm.verts.new(pt))
        t_rings.append(tr)
    for i in range(ring_segs):
        inext = (i + 1) % ring_segs
        for j in range(tube_segs):
            jn = (j + 1) % tube_segs
            bm.faces.new((t_rings[i][j], t_rings[inext][j], t_rings[inext][jn], t_rings[i][jn]))
    for k in range(8):
        ang = k * (math.tau / 8.0)
        add_box(bm, (math.cos(ang) * (R + 0.16), math.sin(ang) * (R + 0.16), 0.0), (0.28, 0.14, 0.14), rot_euler=(0, 0, ang), bevel_width=0.02)
    export_objects("Boss_OOMConstruct_Ring.fbx", [add_mesh_object("Boss_OOMConstruct_Ring", bm, smooth=False)])

    clear_scene()
    bm = bmesh.new()
    # Faceted double-pointed crystal obelisk shard (replaces OrbitShard cubes!)
    add_cone(bm, (0, 0, 0.45), 0.24, 0.0, 0.90, segs=6)
    add_cone(bm, (0, 0, -0.35), 0.0, 0.24, 0.70, segs=6)
    export_objects("Boss_OOMConstruct_Shard.fbx", [add_mesh_object("Boss_OOMConstruct_Shard", bm, smooth=False)])


# ==============================================================================
# 8. PUBLIC FALLBACK ANIME FIGURINES (Replaces Blue/Orange Capsules in Public Build!)
# ==============================================================================
def build_public_figurine(filename, is_claude):
    clear_scene()
    mat_skin = make_mat("Fig_Skin", (0.99, 0.89, 0.83, 1.0), roughness=0.45)
    mat_hair = make_mat("Fig_Hair", (0.95, 0.56, 0.26, 1.0) if is_claude else (0.18, 0.52, 0.96, 1.0), roughness=0.4)
    mat_dress = make_mat("Fig_Dress", (0.98, 0.94, 0.86, 1.0) if is_claude else (0.14, 0.24, 0.58, 1.0), roughness=0.5)
    mat_accent = make_mat("Fig_Accent", (0.92, 0.68, 0.22, 1.0) if is_claude else (0.40, 0.86, 1.0, 1.0), roughness=0.35)
    mat_eye = make_mat("Fig_Eye", (0.14, 0.12, 0.18, 1.0), roughness=0.2)

    objs = []
    # Legs & shoes (Z=0..0.42)
    bm_legs = bmesh.new()
    for sx in (-0.11, 0.11):
        add_cone(bm_legs, (sx, 0.0, 0.22), 0.065, 0.055, 0.44, segs=10)
    objs.append(add_mesh_object("Legs", bm_legs, smooth=True, mat=mat_skin))

    # Stylized flared skirt & bodice (Z=0.34..1.08)
    bm_dress = bmesh.new()
    add_cone(bm_dress, (0, 0, 0.58), 0.40 if is_claude else 0.36, 0.14, 0.50, segs=16)
    add_cone(bm_dress, (0, 0, 0.94), 0.15, 0.17, 0.28, segs=14)
    # Sleeves / arms
    for sx in (-1.0, 1.0):
        add_lofted_tube(
            bm_dress,
            [Vector((sx * 0.18, 0.0, 1.02)), Vector((sx * 0.27, 0.04, 0.82)), Vector((sx * 0.25, 0.06, 0.66))],
            [0.065, 0.055, 0.045],
            sides=8,
        )
    objs.append(add_mesh_object("Dress", bm_dress, smooth=True, mat=mat_dress))

    # Accent collar / apron / whale tail
    bm_acc = bmesh.new()
    add_cone(bm_acc, (0, 0, 1.06), 0.22, 0.10, 0.10, segs=12)
    if not is_claude:
        # Sweeping sapphire whale tail behind DeepSeek figurine!
        add_lofted_tube(
            bm_acc,
            [Vector((0, -0.18, 0.48)), Vector((0.06, -0.45, 0.38)), Vector((0.18, -0.72, 0.46))],
            [0.10, 0.07, 0.035],
            sides=8,
        )
        add_box(bm_acc, (0.20, -0.82, 0.50), (0.34, 0.18, 0.05), rot_euler=(0.25, 0.1, -0.2), bevel_width=0.015)
    else:
        # Golden waist sash ribbon
        add_cone(bm_acc, (0, 0, 0.82), 0.18, 0.16, 0.08, segs=14)
    objs.append(add_mesh_object("Accent", bm_acc, smooth=True, mat=mat_accent))

    # Anime head (Z=1.28)
    bm_head = bmesh.new()
    bmesh.ops.create_icosphere(bm_head, subdivisions=3, radius=0.22, matrix=Matrix.Translation((0, 0, 1.29)) @ Matrix.Diagonal((0.96, 0.94, 1.02, 1.0)))
    objs.append(add_mesh_object("Head", bm_head, smooth=True, mat=mat_skin))

    # Cute eyes facing +Y (which maps to +Z forward in Unity!)
    bm_eyes = bmesh.new()
    for sx in (-0.075, 0.075):
        bmesh.ops.create_icosphere(bm_eyes, subdivisions=2, radius=0.032, matrix=Matrix.Translation((sx, 0.195, 1.28)) @ Matrix.Diagonal((0.85, 0.45, 1.25, 1.0)))
    objs.append(add_mesh_object("Eyes", bm_eyes, smooth=True, mat=mat_eye))

    # Stylized anime hair cap + flowing locks / twin-tails
    bm_hair = bmesh.new()
    bmesh.ops.create_icosphere(bm_hair, subdivisions=3, radius=0.245, matrix=Matrix.Translation((0, -0.025, 1.32)) @ Matrix.Diagonal((1.02, 1.04, 1.02, 1.0)))
    # Front bangs
    for bx in (-0.10, 0.0, 0.10):
        add_lofted_tube(
            bm_hair,
            [Vector((bx, 0.14, 1.46)), Vector((bx * 1.1, 0.22, 1.37)), Vector((bx * 1.15, 0.225, 1.29))],
            [0.055, 0.045, 0.012],
            sides=6,
        )
    # Long side/back flowing locks
    if is_claude:
        for sx in (-1.0, 1.0):
            add_lofted_tube(
                bm_hair,
                [Vector((sx * 0.21, -0.02, 1.34)), Vector((sx * 0.26, -0.10, 1.05)), Vector((sx * 0.28, -0.16, 0.72))],
                [0.085, 0.095, 0.03],
                sides=8,
            )
        add_lofted_tube(
            bm_hair,
            [Vector((0, -0.18, 1.34)), Vector((0, -0.26, 1.02)), Vector((0, -0.32, 0.68))],
            [0.18, 0.20, 0.07],
            sides=8,
        )
    else:
        # Twin-tails for DeepSeek figurine!
        for sx in (-1.0, 1.0):
            add_lofted_tube(
                bm_hair,
                [Vector((sx * 0.22, -0.08, 1.36)), Vector((sx * 0.36, -0.16, 1.10)), Vector((sx * 0.42, -0.22, 0.78))],
                [0.08, 0.10, 0.025],
                sides=8,
            )
    objs.append(add_mesh_object("Hair", bm_hair, smooth=True, mat=mat_hair))

    export_objects(filename, objs)


# ==============================================================================
# 9. M3.10a ORIGINAL MIT CLAUDE STYLIZED RAPIER (Extends along Blender +Y -> Unity +Z)
# ==============================================================================
def build_claude_rapier():
    # Hilt: grip centered at origin (0,0,0), pommel at y=-0.16..-0.09, handguard & crescent cross-prongs at y=0.0..0.11
    clear_scene()
    bm_h = bmesh.new()
    # Slightly oval wrapped leather/ivory grip along Y (-0.095..0.045)
    add_lofted_tube(
        bm_h,
        [Vector((0, -0.10, 0)), Vector((0, -0.05, 0)), Vector((0, 0.0, 0)), Vector((0, 0.045, 0))],
        [(0.017, 0.020), (0.019, 0.022), (0.019, 0.022), (0.017, 0.020)],
        sides=10,
    )
    # Spherical faceted counterbalance pommel + collar ring
    bmesh.ops.create_icosphere(
        bm_h, subdivisions=2, radius=0.032,
        matrix=Matrix.Translation((0, -0.132, 0)) @ Matrix.Diagonal((0.92, 1.15, 0.92, 1.0))
    )
    add_cone(bm_h, (0, -0.102, 0), 0.022, 0.017, 0.022, segs=10, rot_euler=(math.pi * 0.5, 0, 0))
    add_cone(bm_h, (0, 0.052, 0), 0.020, 0.034, 0.026, segs=10, rot_euler=(math.pi * 0.5, 0, 0))

    # Swept anime cup/collar guard at y=0.068
    add_cone(bm_h, (0, 0.072, 0), 0.058, 0.030, 0.036, segs=12, rot_euler=(math.pi * 0.5, 0, 0))
    # Twin curved crescent cross-prongs flanking the blade base (aligned vertically along +/-Z so visible in profile)
    for sz in (-1.0, 1.0):
        add_lofted_tube(
            bm_h,
            [
                Vector((0, 0.060, sz * 0.022)),
                Vector((0, 0.064, sz * 0.078)),
                Vector((0, 0.095, sz * 0.125)),
                Vector((0, 0.128, sz * 0.138)),
            ],
            [0.013, 0.011, 0.008, 0.003],
            sides=8,
        )
    # Slender knuckle bow curving backward over the palm side (+X -> -Y)
    add_lofted_tube(
        bm_h,
        [
            Vector((0, 0.062, -0.045)),
            Vector((0, 0.025, -0.088)),
            Vector((0, -0.045, -0.092)),
            Vector((0, -0.105, -0.065)),
            Vector((0, -0.126, -0.022)),
        ],
        [0.008, 0.007, 0.007, 0.007, 0.006],
        sides=7,
    )
    export_objects("Claude_Rapier_Hilt.fbx", [add_mesh_object("Claude_Rapier_Hilt", bm_h, smooth=True)])

    # Blade: sleek tapered diamond-section crystalline refactor blade along Blender +Y (0.08..1.10 -> Unity +Z)
    clear_scene()
    bm_b = bmesh.new()
    stations = [
        (0.08, 0.013, 0.032),  # strong ricasso near guard
        (0.22, 0.012, 0.028),
        (0.45, 0.010, 0.024),
        (0.72, 0.008, 0.018),
        (0.95, 0.005, 0.011),
        (1.06, 0.003, 0.005),
    ]
    rings = []
    for y, rx, rz in stations:
        v_r = bm_b.verts.new((rx, y, 0.0))
        v_t = bm_b.verts.new((0.0, y, rz))
        v_l = bm_b.verts.new((-rx, y, 0.0))
        v_b = bm_b.verts.new((0.0, y, -rz))
        rings.append((v_r, v_t, v_l, v_b))
    for i in range(len(rings) - 1):
        a = rings[i]
        b = rings[i + 1]
        for s in range(4):
            sn = (s + 1) % 4
            bm_b.faces.new((a[s], a[sn], b[sn], b[s]))
    # Base cap & sharp crystalline needle tip at y=1.12
    bm_b.faces.new(list(reversed(rings[0])))
    tip = bm_b.verts.new((0.0, 1.12, 0.0))
    last = rings[-1]
    for s in range(4):
        sn = (s + 1) % 4
        bm_b.faces.new((last[s], last[sn], tip))
    # Subtle raised diamond fuller wing near ricasso for anime silhouette pop
    for sz in (-1.0, 1.0):
        add_box(bm_b, (0.0, 0.16, sz * 0.026), (0.014, 0.14, 0.012), bevel_width=0.002)
    export_objects("Claude_Rapier_Blade.fbx", [add_mesh_object("Claude_Rapier_Blade", bm_b, smooth=False)])


def main():
    print(f"[M3.9/M3.10a Blender] Generating stylized anime 3D assets -> {OUT_DIR}")
    build_stylized_tree()
    build_stylized_pavilion()
    build_stylized_arch()
    build_environment_props()
    build_abyssal_whale()
    build_slash_arc_mesh()
    build_enemies_and_boss()
    build_public_figurine("PublicFallback_DeepSeek.fbx", is_claude=False)
    build_public_figurine("PublicFallback_Claude.fbx", is_claude=True)
    build_claude_rapier()
    print("[M3.9/M3.10a Blender] ALL stylized FBX meshes generated successfully!")


if __name__ == "__main__":
    main()
