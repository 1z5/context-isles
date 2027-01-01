"""
ContextIsles M3.10b Stage 1 — Deterministic Headless Blender 5.2.6 Observatory Asset Generator (MIT License).
Generates sculpted, anime-proportioned architectural, organic cliff-shell, cloud-bank, and landmark FBX meshes into:
  unity/Assets/AssetsFree/Models/M310b/

Run via:
  /opt/homebrew/bin/blender --background --python tools/blender/generate_m310b_observatory_assets.py

Coordinate mapping (matches generate_m39_stylized_assets.py):
  Export uses axis_forward='-Z', axis_up='Y', bake_space_transform=True.
  Blender (bx, by, bz) -> Unity (-bx, bz, -by):
    - Blender +Z is Unity +Y (Up)
    - Blender -Y is Unity +Z (Forward)
    - Blender -X is Unity +X (Right)
  Every exported FBX contains a single clean Mesh object so M39StylizedAssetBinder.LoadMesh() loads it cleanly.
"""
import math
import os
import random
import bpy
import bmesh
from mathutils import Matrix, Vector, Euler

ROOT_DIR = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT_DIR = os.path.join(ROOT_DIR, "unity", "Assets", "AssetsFree", "Models", "M310b")
os.makedirs(OUT_DIR, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def add_mesh_object(name, bm, smooth=False):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    mesh.polygons.foreach_set("use_smooth", [smooth] * len(mesh.polygons))
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def compute_unity_bounds(obj):
    verts = [v.co for v in obj.data.vertices]
    bx_min = min(v.x for v in verts)
    bx_max = max(v.x for v in verts)
    by_min = min(v.y for v in verts)
    by_max = max(v.y for v in verts)
    bz_min = min(v.z for v in verts)
    bz_max = max(v.z for v in verts)
    # Blender (bx, by, bz) -> Unity (-bx, bz, -by)
    ux = (-bx_max, -bx_min)
    uy = (bz_min, bz_max)
    uz = (-by_max, -by_min)
    return ux, uy, uz


def export_single_mesh(filename, bm, smooth=False):
    name = os.path.splitext(filename)[0]
    obj = add_mesh_object(name, bm, smooth=smooth)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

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
    ux, uy, uz = compute_unity_bounds(obj)
    polys = len(obj.data.polygons)
    verts = len(obj.data.vertices)
    print(
        f"[M3.10b Blender] {filename:34s} | verts={verts:4d} polys={polys:4d} | "
        f"Unity X:[{ux[0]:+.2f}..{ux[1]:+.2f}] ({ux[1]-ux[0]:.2f}m) "
        f"Y:[{uy[0]:+.2f}..{uy[1]:+.2f}] ({uy[1]-uy[0]:.2f}m) "
        f"Z:[{uz[0]:+.2f}..{uz[1]:+.2f}] ({uz[1]-uz[0]:.2f}m)"
    )


def add_box(bm, center, size, rot_euler=(0.0, 0.0, 0.0), bevel_width=0.0):
    mat = (
        Matrix.Translation(center)
        @ Euler(rot_euler, "XYZ").to_matrix().to_4x4()
        @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    )
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    if bevel_width > 0.0:
        edges = list({e for v in res["verts"] for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=edges, offset=bevel_width, segments=1, affect="EDGES", clamp_overlap=True)
    return res["verts"]


def add_cone(bm, center, r_bot, r_top, depth, segs=8, rot_euler=(0.0, 0.0, 0.0), cap_ends=True):
    mat = Matrix.Translation(center) @ Euler(rot_euler, "XYZ").to_matrix().to_4x4()
    res = bmesh.ops.create_cone(
        bm, cap_ends=cap_ends, cap_tris=False, segments=segs, radius1=r_bot, radius2=r_top, depth=depth, matrix=mat
    )
    return res["verts"]


def add_lofted_tube(bm, points, radii, sides=10, cap_start=True, cap_end=True):
    rings = []
    n = len(points)
    prev_up = Vector((0.0, 0.0, 1.0))
    for i, p in enumerate(points):
        if i == 0:
            tangent = (points[1] - points[0]).normalized()
        elif i == n - 1:
            tangent = (points[i] - points[i - 1]).normalized()
        else:
            tangent = (points[i + 1] - points[i - 1]).normalized()
        if tangent.length < 1e-6:
            tangent = Vector((0.0, 0.0, 1.0))
        up = prev_up
        if abs(tangent.dot(up)) > 0.94:
            up = Vector((1.0, 0.0, 0.0)) if abs(tangent.x) < 0.9 else Vector((0.0, 1.0, 0.0))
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

    for i in range(n - 1):
        for s in range(sides):
            sn = (s + 1) % sides
            bm.faces.new((rings[i][s], rings[i][sn], rings[i + 1][sn], rings[i + 1][s]))
    if cap_start:
        bm.faces.new(list(reversed(rings[0])))
    if cap_end:
        bm.faces.new(rings[-1])


def add_stratified_rock_prism(bm, center, rx, ry, height, sides=10, taper=0.72, seed=11, top_flat=False, shift_bot=(0.0, 0.0)):
    """Build a crisp anime stratified rock terrace block with slight facet jitter and stepped bevel."""
    rng = random.Random(seed)
    cx, cy, cz = center
    z_top = cz + height * 0.5
    z_mid = cz + height * 0.14
    z_bot = cz - height * 0.5
    sx, sy = shift_bot

    angles = [(s / sides) * math.tau + rng.uniform(-0.10, 0.10) for s in range(sides)]
    radii_mod = [rng.uniform(0.84, 1.16) for _ in range(sides)]

    r_top_ring = []
    r_mid_ring = []
    r_bot_ring = []
    for s in range(sides):
        ca, sa = math.cos(angles[s]), math.sin(angles[s])
        m = radii_mod[s]
        top_scale = 0.94 if top_flat else 0.88
        r_top_ring.append(bm.verts.new((cx + ca * rx * m * top_scale, cy + sa * ry * m * top_scale, z_top)))
        r_mid_ring.append(bm.verts.new((cx + ca * rx * m * 1.03 + sx * 0.25, cy + sa * ry * m * 1.03 + sy * 0.25, z_mid)))
        r_bot_ring.append(bm.verts.new((cx + ca * rx * m * taper + sx, cy + sa * ry * m * taper + sy, z_bot)))

    for s in range(sides):
        sn = (s + 1) % sides
        bm.faces.new((r_top_ring[s], r_top_ring[sn], r_mid_ring[sn], r_mid_ring[s]))
        bm.faces.new((r_mid_ring[s], r_mid_ring[sn], r_bot_ring[sn], r_bot_ring[s]))
    bm.faces.new(r_top_ring)
    bm.faces.new(list(reversed(r_bot_ring)))


# ==============================================================================
# 1. ASYMMETRIC LAYERED FLOATING CLIFF TERRACES & EDGE SKIRTS
# ==============================================================================
def build_cliff_underbelly_asymmetric():
    """
    Unit-ish floating-island base (top flush at Unity Y=0, bottom at Y=-1.0, footprint ~1.0x1.0m)
    built from offset stepped strata ledges and asymmetric crag roots — NEVER a spinning-top cone!
    """
    clear_scene()
    bm = bmesh.new()

    # Tier 1 (upper sunlit shoulder collar, wide & shallow: z = 0.00..-0.24)
    add_stratified_rock_prism(
        bm, (0.00, 0.00, -0.12), rx=0.52, ry=0.50, height=0.24, sides=12, taper=0.86, seed=101, top_flat=True, shift_bot=(0.03, -0.02)
    )
    # Tier 2 (mid offset limestone shelf: z = -0.20..-0.52, shifted asymmetrically)
    add_stratified_rock_prism(
        bm, (0.06, -0.05, -0.36), rx=0.43, ry=0.40, height=0.32, sides=11, taper=0.76, seed=202, top_flat=True, shift_bot=(0.06, -0.04)
    )
    # Tier 3 (secondary stepped counter-terrace on opposite shoulder: z = -0.16..-0.48)
    add_stratified_rock_prism(
        bm, (-0.18, 0.14, -0.32), rx=0.30, ry=0.27, height=0.32, sides=9, taper=0.64, seed=303, top_flat=True, shift_bot=(-0.05, 0.04)
    )
    # Tier 4 (deep asymmetric chiseled rock keel reaching z = -0.46..-0.90, blunt off-center strata!)
    add_stratified_rock_prism(
        bm, (0.14, -0.10, -0.68), rx=0.26, ry=0.24, height=0.44, sides=8, taper=0.48, seed=404, top_flat=False, shift_bot=(0.05, -0.03)
    )
    # Tier 5 (smaller side rock shelf keel: z = -0.40..-0.74, blunt rock bottom)
    add_stratified_rock_prism(
        bm, (-0.16, -0.15, -0.57), rx=0.19, ry=0.18, height=0.34, sides=7, taper=0.44, seed=505, top_flat=False, shift_bot=(-0.04, -0.03)
    )
    # Side cantilevered rock shelf wedges breaking the circular rim
    add_stratified_rock_prism(
        bm, (0.34, 0.18, -0.22), rx=0.22, ry=0.20, height=0.26, sides=7, taper=0.52, seed=606, top_flat=True, shift_bot=(0.02, 0.02)
    )
    add_stratified_rock_prism(
        bm, (-0.32, -0.16, -0.26), rx=0.20, ry=0.22, height=0.30, sides=7, taper=0.48, seed=707, top_flat=True, shift_bot=(-0.02, -0.02)
    )
    # Clamp top vertices strictly <= 0.0 so platform floors never suffer z-fighting
    for v in bm.verts:
        if v.co.z > 0.0:
            v.co.z = 0.0

    export_single_mesh("CliffUnderbelly_Asymmetric.fbx", bm, smooth=False)


def build_cliff_skirt_edge_ledge():
    """
    Modular 5.3m wide stratified limestone cliff-edge skirt (Unity X:[-2.7..+2.7], Y:[-3.1..+0.06], Z:[-0.55..+1.15]).
    Sculpted as broad, blunt, horizontally stepped limestone strata shelves (ZERO pointy shark-teeth spikes!).
    Front exposed cliff face faces Unity +Z (Blender -Y); flat back tucks into platform edge at Unity Z<=0.
    """
    clear_scene()
    bm = bmesh.new()

    def add_strata_band(x_stations, y_front_profile, y_back, z_top, z_bot, top_inset=0.12, bot_inset=0.18, z_bot_wave=None):
        """Loft a continuous horizontal rock-strata slab with crisp faceted cliff ledges and blunt underside."""
        n = len(x_stations)
        top_f, top_b, mid_f, bot_f, bot_b = [], [], [], [], []
        z_mid = z_top - (z_top - z_bot) * 0.38
        for i in range(n):
            x = x_stations[i]
            yf = y_front_profile[i]  # negative Blender Y = protrudes toward Unity +Z
            zb = z_bot + (z_bot_wave[i] if z_bot_wave else 0.0)
            top_f.append(bm.verts.new((x, yf + top_inset, z_top)))
            top_b.append(bm.verts.new((x, y_back, z_top)))
            mid_f.append(bm.verts.new((x, yf, z_mid)))
            bot_f.append(bm.verts.new((x, yf + bot_inset, zb)))
            bot_b.append(bm.verts.new((x, y_back + 0.08, zb)))

        for i in range(n - 1):
            # Top sloping shoulder, upper front cliff face, lower recessed face, blunt bottom, back wall
            bm.faces.new((top_b[i], top_b[i + 1], top_f[i + 1], top_f[i]))
            bm.faces.new((top_f[i], top_f[i + 1], mid_f[i + 1], mid_f[i]))
            bm.faces.new((mid_f[i], mid_f[i + 1], bot_f[i + 1], bot_f[i]))
            bm.faces.new((bot_f[i], bot_f[i + 1], bot_b[i + 1], bot_b[i]))
            bm.faces.new((bot_b[i], bot_b[i + 1], top_b[i + 1], top_b[i]))
        # Left & right end caps
        bm.faces.new((top_b[0], top_f[0], mid_f[0], bot_f[0], bot_b[0]))
        bm.faces.new((top_f[-1], top_b[-1], bot_b[-1], bot_f[-1], mid_f[-1]))

    # Band 1: Continuous upper cliff rim & grassy shoulder lip spanning full 5.36m width (z = +0.05..-0.92)
    xs_top = [-2.68, -1.85, -0.95, 0.05, 1.02, 1.92, 2.68]
    yf_top = [-0.72, -0.96, -0.82, -1.04, -0.86, -0.98, -0.74]
    zb_top = [0.08, -0.06, 0.04, -0.10, 0.02, -0.05, 0.06]
    add_strata_band(xs_top, yf_top, y_back=0.45, z_top=0.05, z_bot=-0.92, top_inset=0.22, bot_inset=0.14, z_bot_wave=zb_top)

    # Band 2: Broad stepped mid limestone terrace receding gently under Band 1 (z = -0.78..-1.96)
    xs_mid = [-2.52, -1.62, -0.60, 0.42, 1.48, 2.50]
    yf_mid = [-0.56, -0.86, -0.74, -0.92, -0.72, -0.58]
    zb_mid = [0.16, -0.10, 0.06, -0.16, 0.08, 0.18]
    add_strata_band(xs_mid, yf_mid, y_back=0.42, z_top=-0.78, z_bot=-1.96, top_inset=0.06, bot_inset=0.24, z_bot_wave=zb_mid)

    # Band 3: Asymmetric blunt bedrock under-ledge (broad terraced belly, flat-chiseled bottom, z = -1.78..-2.95)
    xs_low = [-2.05, -1.10, -0.10, 0.95, 1.98]
    yf_low = [-0.34, -0.62, -0.54, -0.66, -0.36]
    zb_low = [0.34, -0.04, 0.12, -0.14, 0.28]
    add_strata_band(xs_low, yf_low, y_back=0.38, z_top=-1.78, z_bot=-2.88, top_inset=0.08, bot_inset=0.26, z_bot_wave=zb_low)

    # Two broad projecting angular cliff shoulder ribs (blunt blocky strata breaks, taper >= 0.72!)
    add_stratified_rock_prism(
        bm, (-1.15, -0.52, -0.88), rx=0.88, ry=0.52, height=1.32, sides=7, taper=0.76, seed=842, top_flat=True, shift_bot=(0.04, 0.14)
    )
    add_stratified_rock_prism(
        bm, (1.18, -0.56, -1.04), rx=0.92, ry=0.54, height=1.42, sides=7, taper=0.74, seed=863, top_flat=True, shift_bot=(-0.04, 0.16)
    )

    for v in bm.verts:
        if v.co.z > 0.06:
            v.co.z = 0.06
    export_single_mesh("CliffSkirt_EdgeLedge.fbx", bm, smooth=False)


def build_cliff_rock_buttress():
    """
    Sculpted terraced limestone corner / ramp-flank support pier (Unity X:[-1.6..+1.6], Y:[-4.1..+0.05], Z:[-1.5..+1.5]).
    Anchors ramp flanks & plateau corners into solid living rock strata.
    """
    clear_scene()
    bm = bmesh.new()

    # Main central stepped rock pier
    add_stratified_rock_prism(
        bm, (0.0, 0.0, -0.55), rx=1.35, ry=1.25, height=1.20, sides=9, taper=0.84, seed=1101, top_flat=False, shift_bot=(0.08, -0.06)
    )
    add_stratified_rock_prism(
        bm, (0.12, -0.10, -1.75), rx=1.18, ry=1.08, height=1.45, sides=8, taper=0.72, seed=1102, top_flat=True, shift_bot=(0.10, -0.08)
    )
    add_stratified_rock_prism(
        bm, (0.18, -0.14, -3.15), rx=0.82, ry=0.76, height=1.75, sides=7, taper=0.24, seed=1103, top_flat=False, shift_bot=(0.06, 0.04)
    )
    # Flanking slanted rock ribs
    add_stratified_rock_prism(
        bm, (-0.98, 0.42, -1.15), rx=0.68, ry=0.64, height=1.85, sides=7, taper=0.42, seed=1104, top_flat=False, shift_bot=(-0.10, 0.08)
    )
    add_stratified_rock_prism(
        bm, (0.94, 0.36, -1.35), rx=0.64, ry=0.58, height=1.95, sides=7, taper=0.38, seed=1105, top_flat=False, shift_bot=(0.08, 0.06)
    )

    for v in bm.verts:
        if v.co.z > 0.05:
            v.co.z = 0.05
    export_single_mesh("CliffRock_Buttress.fbx", bm, smooth=False)


# ==============================================================================
# 2. RAMP MASONRY CURBS & CURVED SUNLIT FLAGSTONE ROAD
# ==============================================================================
def build_ramp_side_curb():
    """
    4.0m modular carved stone road curb + lower apron skirt + 2 low chamfered bollard piers.
    Runs along Unity Z = [-2.0..+2.0] (Blender Y = [-2.0..+2.0]), width X = [-0.28..+0.28], height Y = [-0.55..+0.58].
    """
    clear_scene()
    bm = bmesh.new()

    # Continuous recessed lower masonry apron covering the thin ramp slab edge (z = -0.55..+0.08)
    add_box(bm, (0.0, 0.0, -0.24), (0.48, 3.98, 0.62), bevel_width=0.03)

    # 4 individually beveled weathered stone coping blocks along the top parapet (z = +0.06..+0.42)
    block_y = [-1.48, -0.50, 0.50, 1.48]
    block_h = [0.34, 0.37, 0.35, 0.36]
    block_tilt = [0.008, -0.010, 0.006, -0.008]
    for cy, bh, tilt in zip(block_y, block_h, block_tilt):
        add_box(bm, (0.0, cy, 0.06 + bh * 0.5), (0.50, 0.94, bh), rot_euler=(tilt, 0.0, 0.0), bevel_width=0.045)
        # Subtle overhanging sunlit coping cap slab
        add_box(bm, (0.0, cy, 0.06 + bh + 0.035), (0.56, 0.96, 0.075), rot_euler=(tilt, 0.0, 0.0), bevel_width=0.022)

    # 2 low carved stone pier bollards at ends (z = +0.06..+0.58) for rhythmic visual guidance down the ramp
    for py in (-1.86, 1.86):
        add_box(bm, (0.0, py, 0.28), (0.56, 0.34, 0.44), bevel_width=0.04)
        add_box(bm, (0.0, py, 0.53), (0.62, 0.40, 0.09), bevel_width=0.025)

    export_single_mesh("Ramp_SideCurb.fbx", bm, smooth=False)


def build_stone_path_curved_slab():
    """
    Cluster of 7 distinct, separated, crisp hand-hewn sunlit flagstones in a gentle S-curve trail.
    Spans Unity Z = [-2.1..+2.1], X = [-0.95..+0.95], Y = [0.0..+0.048] (sleek, well-separated, zero blob overlap).
    """
    clear_scene()
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # (bx, by, w, l, thickness, yaw_rad) — crisp beveled polygonal cut flagstones with clean spacing gaps!
    stones = [
        (-0.22, 1.72, 0.94, 0.64, 0.044, 0.08),
        (0.24, 0.98, 0.86, 0.58, 0.042, -0.11),
        (-0.04, 0.24, 0.98, 0.62, 0.046, 0.05),
        (-0.28, -0.52, 0.84, 0.56, 0.042, -0.09),
        (0.14, -1.24, 0.92, 0.60, 0.044, 0.10),
        (-0.16, -1.86, 0.72, 0.46, 0.040, -0.06),
        # 2 smaller side accent stepping stones softening the curve
        (0.68, 1.42, 0.44, 0.34, 0.036, 0.22),
        (-0.68, -0.08, 0.46, 0.36, 0.036, -0.18),
    ]
    for idx, (bx, by, w, l, th, yaw) in enumerate(stones):
        add_box(bm, (bx, by, th * 0.5), (w, l, th), rot_euler=(0.0, 0.0, yaw), bevel_width=min(0.016, th * 0.36))

    for v in bm.verts:
        if v.co.z < 0.0:
            v.co.z = 0.0
    for f in bm.faces:
        for loop in f.loops:
            co = loop.vert.co
            loop[uv_layer].uv = ((co.x + 1.2) / 2.4, (co.y + 2.2) / 4.4)
    export_single_mesh("StonePath_CurvedSlab.fbx", bm, smooth=False)


# ==============================================================================
# 3. WHALE-TIDE OBSERVATORY CAMP PORCH (FRAME + ROOF), TELESCOPE & JOURNAL DESK
# ==============================================================================
def build_observatory_porch_frame():
    """
    Asymmetric anime-fantasy timber observatory pavilion porch frame.
    Clear central walkthrough X = [-2.65..+2.65] (5.3m wide), headroom Y = 3.85m.
    Outer span X = [-3.95..+3.95], Z = [-1.45..+1.45], Y = [0.0..+4.75].
    Front ramp-facing side is Unity +Z (Blender -Y).
    """
    clear_scene()
    bm = bmesh.new()

    # 2 heavy main gate timber columns with carved stone base shoes at x = +/-2.95, y = 0
    for sx in (-1.0, 1.0):
        px = sx * 2.95
        # Plinth collar
        add_box(bm, (px, 0.0, 0.22), (0.64, 0.64, 0.44), bevel_width=0.04)
        # Main chamfered vertical timber pillar (z = 0.42..4.45)
        add_box(bm, (px, 0.0, 2.44), (0.42, 0.42, 4.04), bevel_width=0.045)
        # Front & back outer pavilion eave posts at x = +/-3.55, y = +/-0.98
        for sy in (-1.0, 1.0):
            add_box(bm, (sx * 3.55, sy * 0.98, 0.16), (0.38, 0.38, 0.32), bevel_width=0.03)
            add_box(bm, (sx * 3.55, sy * 0.98, 2.16), (0.24, 0.24, 3.72), bevel_width=0.028)
            # Sweeping diagonal corbel knee brace inward to main roof beam
            add_box(
                bm,
                (sx * 2.48, sy * 0.0, 3.52),
                (0.95, 0.18, 0.18),
                rot_euler=(0.0, sx * -0.62, 0.0),
                bevel_width=0.02,
            )
            # Eave cantilevered diagonal rafter bracket
            add_box(
                bm,
                (sx * 3.30, sy * 0.92, 3.76),
                (0.22, 0.85, 0.18),
                rot_euler=(sy * 0.42, 0.0, 0.0),
                bevel_width=0.02,
            )

        # Low wooden side balustrade between front & back wing posts (outside walkway!)
        add_box(bm, (sx * 3.55, 0.0, 0.92), (0.14, 2.02, 0.11), bevel_width=0.02)
        add_box(bm, (sx * 3.55, 0.0, 0.28), (0.12, 1.98, 0.10), bevel_width=0.015)
        for by in (-0.52, 0.0, 0.52):
            add_box(bm, (sx * 3.55, by, 0.60), (0.10, 0.10, 0.58), bevel_width=0.015)

        # Cantilevered lantern hanger arm extending slightly out on ramp-facing front (Blender -Y -> Unity +Z)
        add_box(bm, (sx * 2.68, -0.78, 3.58), (0.14, 1.38, 0.14), bevel_width=0.02)
        add_box(bm, (sx * 2.68, -1.36, 3.46), (0.12, 0.12, 0.18), bevel_width=0.015)

        # Side tie beams tying front & back posts to main pillar
        add_box(bm, (sx * 3.25, 0.0, 4.02), (0.78, 2.38, 0.22), bevel_width=0.025)

    # Primary overhead tie lintel beam (clear height 3.85m) + upper architrave header (z = 4.38)
    add_box(bm, (0.0, 0.0, 3.98), (7.60, 0.34, 0.28), bevel_width=0.035)
    add_box(bm, (0.0, 0.0, 4.42), (7.90, 0.44, 0.26), bevel_width=0.035)
    # Front & back eave purlins running full width
    for sy in (-1.0, 1.0):
        add_box(bm, (0.0, sy * 1.02, 4.05), (7.65, 0.24, 0.22), bevel_width=0.025)

    # Central decorative wooden astrolabe medallion tucked into the gable transom (z = 4.20)
    ring_segs = 14
    r_med = 0.44
    pts = [Vector((math.cos(i / ring_segs * math.tau) * r_med, 0.0, 4.20 + math.sin(i / ring_segs * math.tau) * r_med)) for i in range(ring_segs + 1)]
    add_lofted_tube(bm, pts, [0.055] * len(pts), sides=6, cap_start=False, cap_end=False)
    # Asymmetric small timber wing-gable accent strut on left side for observatory charm
    add_box(bm, (-3.65, -0.45, 4.18), (0.95, 0.18, 0.18), rot_euler=(0.0, 0.24, 0.0), bevel_width=0.02)

    export_single_mesh("Observatory_PorchFrame.fbx", bm, smooth=False)


def build_observatory_porch_roof():
    """
    Sweeping East-Asian-meets-anime pitched observatory canopy roof aligned to Observatory_PorchFrame.fbx origin.
    Wide overhanging eaves (X:[-4.65..+4.65], Z:[-2.35..+2.35], Y:[3.98..+6.40]) cast rich underside shade!
    """
    clear_scene()
    bm = bmesh.new()

    # Loft a gracefully curved, upturned gable-eave roof profile along X = -4.55..+4.55
    # Each X station has a slightly wider flared tip & subtle upward eave lift (anime shrine/observatory flair!)
    x_stations = [
        (-4.58, 1.06, 0.34),
        (-3.65, 1.02, 0.14),
        (-2.20, 1.00, 0.03),
        (0.00, 1.00, 0.00),
        (2.20, 1.00, 0.03),
        (3.65, 1.02, 0.14),
        (4.58, 1.06, 0.34),
    ]
    # Cross-section profile in (y, z) from front eave (-Y -> Unity +Z) up to ridge and down to back eave (+Y)
    # Includes crisp lower thickness skirt so roof has real volume & deep underside shadow ceiling!
    prof = [
        (-2.28, 4.02),  # front eave outer tip
        (-1.45, 4.56),  # front mid slope
        (-0.55, 5.26),  # front upper pitch
        (0.00, 5.88),   # ridge apex
        (0.55, 5.26),   # back upper pitch
        (1.45, 4.56),   # back mid slope
        (2.28, 4.02),   # back eave outer tip
        (2.12, 3.88),   # back eave underside fascia
        (1.22, 4.34),   # back inner soffit
        (0.00, 5.18),   # interior ceiling ridge
        (-1.22, 4.34),  # front inner soffit
        (-2.12, 3.88),  # front eave underside fascia
    ]

    rings = []
    for x, y_scale, z_lift in x_stations:
        ring = []
        for py, pz in prof:
            # Lift outer eaves more strongly than center ridge for graceful curved roof corners
            eave_factor = min(1.0, abs(py) / 2.28)
            z = pz + z_lift * (0.35 + 0.65 * eave_factor)
            ring.append(bm.verts.new((x, py * y_scale, z)))
        rings.append(ring)

    m = len(prof)
    for i in range(len(rings) - 1):
        for j in range(m):
            jn = (j + 1) % m
            bm.faces.new((rings[i][j], rings[i + 1][j], rings[i + 1][jn], rings[i][jn]))
    # End gable caps
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])

    # Sculpted heavy ridge beam & upturned whale-fin gable finials (z = 5.85..6.38)
    add_box(bm, (0.0, 0.0, 5.96), (9.05, 0.34, 0.28), bevel_width=0.04)
    for sx in (-1.0, 1.0):
        # Swept stylized whale-fluke finial at each roof peak end
        add_box(bm, (sx * 4.42, 0.0, 6.20), (0.58, 0.26, 0.44), rot_euler=(0.0, sx * -0.45, 0.0), bevel_width=0.03)
        add_box(bm, (sx * 4.65, 0.0, 6.38), (0.38, 0.18, 0.24), rot_euler=(0.0, sx * -0.78, 0.0), bevel_width=0.02)

    # Exposed underside structural rafter ribs for crisp shadow detail from world_04 lookback
    for rx in (-3.2, -1.9, -0.65, 0.65, 1.9, 3.2):
        for sy in (-1.0, 1.0):
            add_box(bm, (rx, sy * 1.15, 4.46), (0.14, 2.25, 0.14), rot_euler=(sy * -0.58, 0.0, 0.0), bevel_width=0.015)

    # Raised decorative roof tile seam ridges along slope
    for rx in (-3.6, -2.4, -1.2, 0.0, 1.2, 2.4, 3.6):
        for sy in (-1.0, 1.0):
            add_box(bm, (rx, sy * 1.12, 4.86), (0.10, 2.38, 0.08), rot_euler=(sy * -0.62, 0.0, 0.0), bevel_width=0.015)

    export_single_mesh("Observatory_PorchRoof.fbx", bm, smooth=False)


def build_observatory_telescope():
    """
    Graceful brass-and-ivory celestial telescope on wooden tripod.
    Base at Unity Y=0.0, height ~2.12m, aimed upward at ~26 deg toward Unity +Z (Blender -Y).
    """
    clear_scene()
    bm = bmesh.new()

    # 3 splayed tapered tripod legs meeting at equatorial hub (0, 0, 1.32)
    hub = Vector((0.0, 0.0, 1.30))
    for k in range(3):
        ang = k * (math.tau / 3.0) + math.pi * 0.16
        foot = Vector((math.cos(ang) * 0.56, math.sin(ang) * 0.56, 0.0))
        mid = foot.lerp(hub, 0.52)
        add_lofted_tube(bm, [foot, mid, hub], [0.026, 0.036, 0.044], sides=8)
        # Foot ferrule cap
        add_cone(bm, foot + Vector((0, 0, 0.04)), 0.042, 0.030, 0.08, segs=8)

    # Triangular wooden accessory shelf halfway down tripod (z = 0.62)
    add_cone(bm, (0.0, 0.0, 0.62), 0.30, 0.28, 0.05, segs=6)

    # Brass equatorial mount column + fork yoke (z = 1.28..1.66)
    add_cone(bm, (0.0, 0.0, 1.36), 0.12, 0.10, 0.16, segs=12)
    add_box(bm, (0.0, 0.0, 1.48), (0.28, 0.10, 0.07), bevel_width=0.015)
    for sx in (-0.11, 0.11):
        add_box(bm, (sx, 0.0, 1.58), (0.05, 0.08, 0.20), bevel_width=0.01)

    # Setting circle brass ring beside yoke
    add_cone(bm, (0.14, 0.0, 1.62), 0.12, 0.12, 0.025, segs=16, rot_euler=(0.0, math.pi * 0.5, 0.0))

    # Main stepped optical tube aimed upward at 26 deg toward Blender -Y (= Unity +Z!)
    pitch = math.radians(26.0)
    fwd = Vector((0.0, -math.cos(pitch), math.sin(pitch)))
    up_dir = Vector((0.0, math.sin(pitch), math.cos(pitch)))
    pivot = Vector((0.0, 0.0, 1.64))

    tube_stations = [
        (-0.54, 0.034),  # eyepiece rim
        (-0.46, 0.030),  # drawtube
        (-0.34, 0.048),  # focuser collar
        (-0.28, 0.068),  # rear barrel
        (0.28, 0.088),   # mid tapered barrel
        (0.66, 0.106),   # main objective barrel
        (0.70, 0.122),   # brass dew-shield flange
        (0.92, 0.124),   # flared objective dew shield
    ]
    pts = [pivot + fwd * dist for dist, _ in tube_stations]
    rads = [r for _, r in tube_stations]
    add_lofted_tube(bm, pts, rads, sides=14, cap_start=True, cap_end=True)

    # Small parallel finder scope perched cleanly above main barrel
    finder_base = pivot + up_dir * 0.145
    add_lofted_tube(
        bm,
        [finder_base + fwd * -0.18, finder_base + fwd * 0.32],
        [0.022, 0.032],
        sides=8,
    )
    for d in (-0.06, 0.18):
        add_lofted_tube(bm, [pivot + fwd * d + up_dir * 0.07, finder_base + fwd * d], [0.012, 0.012], sides=6)

    export_single_mesh("Observatory_Telescope.fbx", bm, smooth=True)


def build_observatory_journal_desk():
    """
    Warm cozy wooden observatory journal desk with beveled plank top, 2 drawers, stretchers, and rolled star-chart scroll.
    Base at Unity Y=0.0, tabletop at Y=0.84m, X:[-0.92..+0.92], Z:[-0.50..+0.50].
    """
    clear_scene()
    bm = bmesh.new()

    # Main beveled wooden tabletop (z = 0.77..0.84)
    add_box(bm, (0.0, 0.0, 0.805), (1.84, 0.98, 0.075), bevel_width=0.018)
    # Back lip gallery rail (along Blender +Y -> Unity -Z back edge of desk)
    add_box(bm, (0.0, 0.44, 0.89), (1.80, 0.07, 0.11), bevel_width=0.015)

    # Under-table apron frame & 2 recessed drawer fronts with knobs (facing Blender -Y -> Unity +Z)
    add_box(bm, (0.0, 0.0, 0.68), (1.66, 0.84, 0.18), bevel_width=0.015)
    for sx in (-0.42, 0.42):
        add_box(bm, (sx, -0.43, 0.68), (0.68, 0.035, 0.13), bevel_width=0.008)
        bmesh.ops.create_icosphere(bm, subdivisions=1, radius=0.025, matrix=Matrix.Translation((sx, -0.465, 0.68)))

    # 4 sturdy tapered chamfered legs (z = 0.0..0.77)
    for sx in (-0.78, 0.78):
        for sy in (-0.37, 0.37):
            add_lofted_tube(
                bm,
                [Vector((sx, sy, 0.0)), Vector((sx, sy, 0.12)), Vector((sx, sy, 0.77))],
                [0.034, 0.042, 0.052],
                sides=8,
            )

    # Side & rear H-stretcher bars for authentic carpentry silhouette
    for sx in (-0.78, 0.78):
        add_box(bm, (sx, 0.0, 0.22), (0.055, 0.74, 0.055), bevel_width=0.01)
    add_box(bm, (0.0, 0.26, 0.22), (1.56, 0.055, 0.055), bevel_width=0.01)

    # Rolled star-chart scroll tube tucked on right corner of tabletop (z = 0.84..0.93)
    add_cone(bm, (-0.64, 0.14, 0.885), 0.042, 0.042, 0.46, segs=10, rot_euler=(math.pi * 0.5, 0.0, 0.24))

    export_single_mesh("Observatory_JournalDesk.fbx", bm, smooth=False)


def build_observatory_open_book():
    """
    Open whale-tide observation journal with arched pages + 2 stacked field books + brass inkwell.
    Local base sits at Unity Y=0.0 (place directly on tabletop Y=0.84m!).
    """
    clear_scene()
    bm = bmesh.new()

    # Open codex leather cover boards
    add_box(bm, (-0.145, 0.0, 0.012), (0.28, 0.36, 0.018), rot_euler=(0.0, 0.06, 0.0), bevel_width=0.004)
    add_box(bm, (0.145, 0.0, 0.012), (0.28, 0.36, 0.018), rot_euler=(0.0, -0.06, 0.0), bevel_width=0.004)
    add_box(bm, (0.0, 0.0, 0.010), (0.05, 0.365, 0.020), bevel_width=0.004)

    # Gently arched open page blocks (lofted along X from left page -> spine valley -> right page)
    page_profile_x = [
        (-0.27, 0.036),
        (-0.19, 0.062),
        (-0.09, 0.068),
        (-0.02, 0.034),
        (0.00, 0.026),
        (0.02, 0.034),
        (0.09, 0.068),
        (0.19, 0.062),
        (0.27, 0.036),
    ]
    half_len = 0.168
    front_top = [bm.verts.new((px, -half_len, pz)) for px, pz in page_profile_x]
    back_top = [bm.verts.new((px, half_len, pz)) for px, pz in page_profile_x]
    front_bot = [bm.verts.new((px, -half_len, 0.018)) for px, _ in page_profile_x]
    back_bot = [bm.verts.new((px, half_len, 0.018)) for px, _ in page_profile_x]

    n = len(page_profile_x)
    for i in range(n - 1):
        bm.faces.new((front_top[i], front_top[i + 1], back_top[i + 1], back_top[i]))
        bm.faces.new((front_bot[i], front_top[i], front_top[i + 1], front_bot[i + 1]))
        bm.faces.new((back_top[i], back_bot[i], back_bot[i + 1], back_top[i + 1]))
    # Left & right outer page-edge walls
    bm.faces.new((front_bot[0], back_bot[0], back_top[0], front_top[0]))
    bm.faces.new((front_top[-1], back_top[-1], back_bot[-1], front_bot[-1]))

    # 2 neat stacked hardcover journals beside the open book (x = +0.40)
    add_box(bm, (0.42, 0.04, 0.032), (0.24, 0.30, 0.064), rot_euler=(0.0, 0.0, -0.18), bevel_width=0.008)
    add_box(bm, (0.41, 0.03, 0.090), (0.21, 0.27, 0.052), rot_euler=(0.0, 0.0, 0.12), bevel_width=0.007)

    # Small faceted brass inkwell & quill nib resting on left corner (x = -0.38, y = 0.08)
    add_cone(bm, (-0.38, 0.08, 0.042), 0.044, 0.034, 0.084, segs=8)
    add_cone(bm, (-0.38, 0.08, 0.095), 0.022, 0.026, 0.026, segs=8)
    add_lofted_tube(
        bm,
        [Vector((-0.38, 0.08, 0.09)), Vector((-0.44, 0.12, 0.18)), Vector((-0.49, 0.15, 0.25))],
        [0.006, 0.014, 0.004],
        sides=6,
    )

    export_single_mesh("Observatory_OpenBook.fbx", bm, smooth=False)


# ==============================================================================
# 4. ICONIC DISTANT LANDMARK — WHALE-TIDE OBSERVATORY TOWER & BROKEN RING
# ==============================================================================
def build_observatory_tower_base():
    """
    Slender terraced stone observatory spire & twin-arch cradle pedestal (height 10.6m).
    Base at Unity Y=0.0, spans X:[-3.3..+3.3], Z:[-2.6..+2.6], Y:[0.0..+10.6].
    Open sky arch lets daylight shine through the spire silhouette!
    """
    clear_scene()
    bm = bmesh.new()

    # Stepped octagonal terraced foundation plinth (z = 0.0..1.45)
    add_cone(bm, (0.0, 0.0, 0.35), 3.35, 3.05, 0.70, segs=8)
    add_cone(bm, (0.0, 0.0, 1.05), 2.75, 2.45, 0.72, segs=8)

    # Twin tapered buttressed stone spire piers flanking an open central sky-arch (z = 1.4..7.3)
    for sx in (-1.0, 1.0):
        add_lofted_tube(
            bm,
            [Vector((sx * 1.48, 0.0, 1.35)), Vector((sx * 1.28, 0.0, 4.40)), Vector((sx * 1.08, 0.0, 7.35))],
            [(0.62, 0.85), (0.50, 0.70), (0.44, 0.58)],
            sides=8,
        )
        # Stepped outer buttress fin on each pier
        add_box(bm, (sx * 1.98, 0.0, 2.80), (0.58, 0.72, 2.90), rot_euler=(0.0, sx * 0.16, 0.0), bevel_width=0.06)

    # Pointed stone arch crown joining the twin piers at z = 6.2..7.3
    for sx in (-1.0, 1.0):
        add_box(bm, (sx * 0.58, 0.0, 6.65), (1.35, 0.92, 0.56), rot_euler=(0.0, sx * -0.44, 0.0), bevel_width=0.05)

    # Cantilevered circular observatory deck balcony + scalloped parapet (z = 7.25..8.35)
    add_cone(bm, (0.0, 0.0, 7.45), 1.85, 2.48, 0.45, segs=12)
    add_cone(bm, (0.0, 0.0, 7.90), 2.52, 2.52, 0.46, segs=12)
    for k in range(8):
        ang = k * (math.tau / 8.0) + math.pi * 0.125
        add_box(bm, (math.cos(ang) * 2.28, math.sin(ang) * 2.28, 8.32), (0.52, 0.24, 0.44), rot_euler=(0.0, 0.0, ang), bevel_width=0.03)

    # Twin upward-sweeping cradle horns supporting the Broken Observatory Ring (z = 8.1..10.6)
    for sx in (-1.0, 1.0):
        add_lofted_tube(
            bm,
            [Vector((sx * 1.45, 0.0, 8.05)), Vector((sx * 1.95, 0.0, 9.35)), Vector((sx * 2.22, 0.0, 10.60))],
            [(0.34, 0.42), (0.28, 0.34), (0.18, 0.22)],
            sides=6,
        )

    export_single_mesh("Observatory_TowerBase.fbx", bm, smooth=False)


def build_observatory_broken_ring():
    """
    HERO LANDMARK: Dramatic large broken celestial astrolabe ring (outer radius 5.4m, diameter 10.8m)
    with a crisp deliberate ~75-degree sky-side gap, jagged fractured ends, inner degree ticks,
    flanking astrolabe pointer fin, and 2 floating broken ring shards!
    Lies in vertical XY plane (Unity XY plane facing +/-Z) centered at (0,0,0).
    """
    clear_scene()
    bm = bmesh.new()

    def add_arc_ring(r_mid, radial_w, depth_y, start_deg, end_deg, steps=36, jagged_ends=True):
        """Build a chamfered rectangular arc spanning start_deg..end_deg in Blender XZ (= Unity XY!)."""
        rings = []
        hw = radial_w * 0.5
        hd = depth_y * 0.5
        for i in range(steps + 1):
            t = i / steps
            ang = math.radians(start_deg + (end_deg - start_deg) * t)
            ca, sa = math.cos(ang), math.sin(ang)
            r_dir = Vector((ca, 0.0, sa))
            t_dir = Vector((-sa, 0.0, ca))
            c = r_dir * r_mid

            # Crisp bevel-chamfered 8-vertex cross-section
            local_w = hw
            local_d = hd
            # Jagged broken taper at the two gap tips!
            end_shift = 0.0
            if jagged_ends and (i == 0 or i == steps):
                local_w *= 0.72
                local_d *= 0.76
                end_shift = 0.26 if i == steps else -0.26

            b = min(local_w, local_d) * 0.28
            sec = [
                (local_w - b, local_d),
                (local_w, local_d - b),
                (local_w, -local_d + b),
                (local_w - b, -local_d),
                (-local_w + b, -local_d),
                (-local_w, -local_d + b),
                (-local_w, local_d - b),
                (-local_w + b, local_d),
            ]
            ring = []
            for idx_p, (rw, dy) in enumerate(sec):
                # Diagonal fractured tooth offset on broken end-caps
                tooth = end_shift * (0.65 if rw > 0 else -0.45) * (1.0 if idx_p % 2 == 0 else 0.5)
                pt = c + r_dir * rw + Vector((0.0, dy, 0.0)) + t_dir * tooth
                ring.append(bm.verts.new(pt))
            rings.append(ring)

        m = 8
        for i in range(steps):
            for j in range(m):
                jn = (j + 1) % m
                bm.faces.new((rings[i][j], rings[i + 1][j], rings[i + 1][jn], rings[i][jn]))
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])

    # Deliberate ~75-degree sky-side gap: missing upper-right sky quadrant from 18 deg to 93 deg!
    # Main heavy outer celestial ring spans 93 deg -> 378 deg (285 deg solid arc!)
    add_arc_ring(r_mid=5.40, radial_w=0.68, depth_y=0.52, start_deg=93.0, end_deg=378.0, steps=42, jagged_ends=True)

    # Secondary concentric inner calibrated astrolabe ring (R=4.28, spans 108 deg -> 364 deg)
    add_arc_ring(r_mid=4.28, radial_w=0.30, depth_y=0.28, start_deg=108.0, end_deg=364.0, steps=34, jagged_ends=True)

    # Radial strut spokes joining outer & inner rings
    for deg in (118, 160, 205, 250, 295, 340):
        ang = math.radians(deg)
        c = Vector((math.cos(ang) * 4.84, 0.0, math.sin(ang) * 4.84))
        add_box(bm, c, (1.16, 0.24, 0.22), rot_euler=(0.0, -ang, 0.0), bevel_width=0.025)

    # 13 crisp inner etched degree-scale calibration ticks (刻度) pointing inward from inner ring!
    for deg in range(114, 360, 20):
        ang = math.radians(deg)
        is_major = (deg % 40 == 14)
        tick_len = 0.58 if is_major else 0.34
        tick_w = 0.14 if is_major else 0.09
        c = Vector((math.cos(ang) * (4.10 - tick_len * 0.5), 0.0, math.sin(ang) * (4.10 - tick_len * 0.5)))
        add_box(bm, c, (tick_len, 0.18, tick_w), rot_euler=(0.0, -ang, 0.0), bevel_width=0.015)

    # Dramatic flanking brass astrolabe pointer fin & counterweight spire along the unbroken outer shoulder!
    for deg, fin_len, fin_w in ((142.0, 2.05, 0.44), (225.0, 1.55, 0.36), (312.0, 1.40, 0.32)):
        ang = math.radians(deg)
        base = Vector((math.cos(ang) * 5.65, 0.0, math.sin(ang) * 5.65))
        tip = Vector((math.cos(ang) * (5.65 + fin_len), 0.0, math.sin(ang) * (5.65 + fin_len)))
        mid = base.lerp(tip, 0.55)
        add_lofted_tube(bm, [base, mid, tip], [(fin_w * 0.55, 0.22), (fin_w * 0.36, 0.16), (0.04, 0.04)], sides=4)

    # 2 detached floating fractured ring fragments drifting slightly inside the 75-degree sky gap!
    add_arc_ring(r_mid=5.62, radial_w=0.46, depth_y=0.38, start_deg=72.0, end_deg=83.0, steps=4, jagged_ends=True)
    add_arc_ring(r_mid=5.15, radial_w=0.32, depth_y=0.28, start_deg=26.0, end_deg=35.0, steps=4, jagged_ends=True)

    export_single_mesh("Observatory_BrokenRing.fbx", bm, smooth=False)


# ==============================================================================
# 5. FLUFFY LAYERED ANIME CLOUD BANK
# ==============================================================================
def build_anime_cloud_bank():
    """
    Sculpted puffy multi-lobe anime cumulus cloud bank (Unity X:[-6.1..+6.1], Y:[-0.45..+3.25], Z:[-2.7..+2.7]).
    Smooth outward-facing puffs with gently flattened base for StylizedCloudBank.shader.
    """
    clear_scene()
    bm = bmesh.new()

    # (bx, by, bz, rx, ry, rz) — asymmetric Miyazaki/Genshin cumulus silhouette
    lobes = [
        (0.00, 0.00, 1.35, 2.35, 1.85, 1.85),   # central primary sunlit crown
        (-1.85, 0.25, 1.15, 1.95, 1.65, 1.55),  # left-mid billow
        (2.05, -0.20, 1.05, 1.90, 1.60, 1.48),  # right-mid billow
        (-3.65, -0.15, 0.72, 1.65, 1.35, 1.12), # left shoulder puff
        (3.85, 0.20, 0.68, 1.58, 1.32, 1.06),   # right shoulder puff
        (-5.05, 0.10, 0.35, 1.15, 0.98, 0.72),  # left wispy tail
        (5.15, -0.15, 0.32, 1.10, 0.94, 0.68),  # right wispy tail
        (-0.85, -1.05, 0.75, 1.55, 1.25, 1.05), # front foreground puff
        (1.25, 1.05, 0.80, 1.50, 1.25, 1.08),   # rear depth puff
        (0.45, -0.55, 1.92, 1.45, 1.22, 1.30),  # upper asymmetric cumulus peak
        (-2.55, 0.85, 0.55, 1.35, 1.15, 0.88),  # rear-left filler puff
    ]

    for idx, (cx, cy, cz, rx, ry, rz) in enumerate(lobes):
        rng = random.Random(1500 + idx * 19)
        res = bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0)
        for v in res["verts"]:
            p = v.co
            n = 1.0 + 0.08 * math.sin(p.x * 3.1 + idx) * math.cos(p.y * 2.7 - idx) + rng.uniform(-0.03, 0.03)
            px = p.x * rx * n
            py = p.y * ry * n
            pz = p.z * rz * n
            # Gently flatten the cloud underside so cloud banks float like real atmospheric strata
            if pz < -0.25 * rz:
                pz = -0.25 * rz + (pz + 0.25 * rz) * 0.32
            v.co = Vector((cx + px, cy + py, cz + pz))

    export_single_mesh("AnimeCloudBank.fbx", bm, smooth=True)


def build_observatory_handheld_book():
    """
    M3.10c compact semi-open handheld journal (~0.24m wide x 0.17m spine height, plus draping gold ribbon)
    with clean origin at spine-bottom center (0,0,0) for forearm cradling on 22-bone Claude V3.
    3 material slots: [0] BookLeatherCover, [1] BookCreamPages, [2] BookGoldRibbon.
    """
    clear_scene()
    bm = bmesh.new()

    def tag_faces(verts, mat_idx):
        vset = set(verts)
        for f in bm.faces:
            if all(v in vset for v in f.verts):
                f.material_index = mat_idx

    # Slot 0: Warm leather spine & angled semi-open covers (~128 deg open V-cradle, width ~0.24m, spine height 0.17m)
    open_tilt = math.radians(24.0)
    spine_h = 0.170
    half_cover_w = 0.122
    cover_t = 0.008

    spine_v = add_box(bm, (0.0, 0.0, 0.005), (0.024, spine_h, 0.011), bevel_width=0.002)
    tag_faces(spine_v, 0)

    # Left & right leather cover boards tilted upward symmetrically from spine (rot around Blender Y = spine axis)
    for sx in (-1.0, 1.0):
        cx = sx * (0.010 + math.cos(open_tilt) * half_cover_w * 0.5)
        cz = 0.005 + math.sin(open_tilt) * half_cover_w * 0.5
        board_v = add_box(
            bm,
            (cx, 0.0, cz),
            (half_cover_w, spine_h, cover_t),
            rot_euler=(0.0, -sx * open_tilt, 0.0),
            bevel_width=0.002,
        )
        tag_faces(board_v, 0)
        # Subtle corner clasp bosses on outer cover corners (Slot 2 gold trim)
        for sy in (-0.072, 0.072):
            clasp_x = sx * (0.010 + math.cos(open_tilt) * (half_cover_w - 0.012))
            clasp_z = 0.003 + math.sin(open_tilt) * (half_cover_w - 0.012)
            clasp_v = add_box(
                bm,
                (clasp_x, sy, clasp_z),
                (0.018, 0.018, 0.011),
                rot_euler=(0.0, -sx * open_tilt, 0.0),
                bevel_width=0.002,
            )
            tag_faces(clasp_v, 2)

    # Slot 1: Semi-open arched cream page blocks nestled cleanly inside covers
    page_profile_x = [
        (-0.114, 0.056),
        (-0.088, 0.058),
        (-0.056, 0.048),
        (-0.024, 0.028),
        (-0.008, 0.017),
        (0.000, 0.013),
        (0.008, 0.017),
        (0.024, 0.028),
        (0.056, 0.048),
        (0.088, 0.058),
        (0.114, 0.056),
    ]
    page_bot_z = [
        0.049, 0.039, 0.026, 0.014, 0.009, 0.008, 0.009, 0.014, 0.026, 0.039, 0.049
    ]
    half_page_h = 0.079
    front_top = [bm.verts.new((px, -half_page_h, pz)) for px, pz in page_profile_x]
    back_top = [bm.verts.new((px, half_page_h, pz)) for px, pz in page_profile_x]
    front_bot = [bm.verts.new((px, -half_page_h, bz)) for (px, _), bz in zip(page_profile_x, page_bot_z)]
    back_bot = [bm.verts.new((px, half_page_h, bz)) for (px, _), bz in zip(page_profile_x, page_bot_z)]
    page_faces = []
    n = len(page_profile_x)
    for i in range(n - 1):
        page_faces.append(bm.faces.new((front_top[i], front_top[i + 1], back_top[i + 1], back_top[i])))
        page_faces.append(bm.faces.new((front_bot[i], front_top[i], front_top[i + 1], front_bot[i + 1])))
        page_faces.append(bm.faces.new((back_top[i], back_bot[i], back_bot[i + 1], back_top[i + 1])))
        page_faces.append(bm.faces.new((front_bot[i + 1], front_bot[i], back_bot[i], back_bot[i + 1])))
    page_faces.append(bm.faces.new((front_bot[0], back_bot[0], back_top[0], front_top[0])))
    page_faces.append(bm.faces.new((front_top[-1], back_top[-1], back_bot[-1], front_bot[-1])))
    for f in page_faces:
        f.material_index = 1

    # Clean planar spread UVs for open top pages (left 0..0.5, right 0.5..1.0);
    # page block sides/bottom map to a cream margin corner so a 2048x1024 sketch never bleeds onto thickness.
    uv_layer = bm.loops.layers.uv.verify()
    top_page_face_set = set(page_faces[0:4 * (n - 1):4])
    for f in page_faces:
        if f in top_page_face_set:
            for loop in f.loops:
                u = (loop.vert.co.x - (-0.114)) / 0.228
                v_coord = 1.0 - ((loop.vert.co.y - (-half_page_h)) / (2.0 * half_page_h))
                loop[uv_layer].uv = (max(0.0, min(1.0, u)), max(0.0, min(1.0, v_coord)))
        else:
            for loop in f.loops:
                loop[uv_layer].uv = (0.02, 0.02)

    # Slot 2: Gold ribbon bookmark emerging from spine center & draping gently past the bottom edge (Blender +Y -> Unity -Z)
    ribbon_pts = [
        (0.000, -0.020, 0.015),
        (0.004, 0.045, 0.016),
        (0.010, 0.084, 0.013),
        (0.016, 0.112, 0.003),
        (0.019, 0.132, -0.008),
    ]
    rw = 0.0065
    rt = 0.0022
    rib_rings = []
    for rx, ry, rz in ribbon_pts:
        rib_rings.append((
            bm.verts.new((rx - rw, ry, rz + rt)),
            bm.verts.new((rx + rw, ry, rz + rt)),
            bm.verts.new((rx + rw, ry, rz - rt)),
            bm.verts.new((rx - rw, ry, rz - rt)),
        ))
    rib_faces = []
    for i in range(len(rib_rings) - 1):
        a, b = rib_rings[i], rib_rings[i + 1]
        for j in range(4):
            jn = (j + 1) % 4
            rib_faces.append(bm.faces.new((a[j], a[jn], b[jn], b[j])))
    rib_faces.append(bm.faces.new(list(reversed(rib_rings[0]))))
    rib_faces.append(bm.faces.new(rib_rings[-1]))
    for f in rib_faces:
        f.material_index = 2

    obj = add_mesh_object("Observatory_HandheldBook", bm, smooth=False)
    for mat_name, rgba in (
        ("BookLeatherCover", (0.42, 0.20, 0.14, 1.0)),
        ("BookCreamPages", (0.96, 0.92, 0.83, 1.0)),
        ("BookGoldRibbon", (0.94, 0.76, 0.30, 1.0)),
    ):
        mat = bpy.data.materials.new(name=mat_name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = rgba
        obj.data.materials.append(mat)

    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    path = os.path.join(OUT_DIR, "Observatory_HandheldBook.fbx")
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
    ux, uy, uz = compute_unity_bounds(obj)
    print(
        f"[M3.10c Blender] {'Observatory_HandheldBook.fbx':34s} | verts={len(obj.data.vertices):4d} polys={len(obj.data.polygons):4d} | "
        f"Unity X:[{ux[0]:+.2f}..{ux[1]:+.2f}] ({ux[1]-ux[0]:.2f}m) "
        f"Y:[{uy[0]:+.2f}..{uy[1]:+.2f}] ({uy[1]-uy[0]:.2f}m) "
        f"Z:[{uz[0]:+.2f}..{uz[1]:+.2f}] ({uz[1]-uz[0]:.2f}m)"
    )


def main():
    import sys
    if "--only-handheld-book" in sys.argv:
        build_observatory_handheld_book()
        return

    print(f"[M3.10b/c Blender] Generating Whale-Tide Observatory MIT assets -> {OUT_DIR}")
    build_cliff_underbelly_asymmetric()
    build_cliff_skirt_edge_ledge()
    build_cliff_rock_buttress()
    build_ramp_side_curb()
    build_stone_path_curved_slab()
    build_observatory_porch_frame()
    build_observatory_porch_roof()
    build_observatory_telescope()
    build_observatory_journal_desk()
    build_observatory_open_book()
    build_observatory_tower_base()
    build_observatory_broken_ring()
    build_anime_cloud_bank()
    build_observatory_handheld_book()
    print("[M3.10b/c Blender] ALL 14 M3.10b/c Observatory FBX meshes exported successfully!")


if __name__ == "__main__":
    main()
