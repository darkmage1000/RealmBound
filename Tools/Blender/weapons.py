"""
RealmBound weapons and tools, modelled in Blender and exported for the character rig's hand.

Run (does not touch any Blender you have open):
  blender -b --factory-startup --python Tools/Blender/weapons.py -- [--preview <dir>]

Writes Assets/RealmBound/Resources/Models/Weapons/<model>.bytes and saves Tools/Blender/weapons.blend.
Each model sits where CharacterRig.BuildWeapon put its procedural one: the grip at the origin, the weapon
running up Blender +Z (the mesh's +Y, out of the fist), blades and axe heads towards +X, flat across Y.
The "tint" zone takes the item's colour (the metal of a sword, the wood of a bow, the orb of a staff).
"""
import bpy, bmesh, math, os, sys
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import rb_lib as L

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(ROOT, "Assets", "RealmBound", "Resources", "Models", "Weapons")
BLEND = os.path.join(HERE, "weapons.blend")
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
PREVIEW = argv[argv.index("--preview") + 1] if "--preview" in argv else None

L.reset()
TINT = L.mat("tint", "#a8b0b8")
TINT_D = L.mat("tint*0.72", "#797f85")
TINT_L = L.mat("tint*1.25", "#d2dce6")
WOOD = L.mat("wood", "#6b4a2f")
WOOD_D = L.mat("wood*0.75", "#503723")
GRIP = L.mat("grip", "#3a2a1a")
GRIP_L = L.mat("grip*1.35", "#4e3923")
GOLD = L.mat("gold", "#d9b44a")
IRON = L.mat("iron", "#55585c")
STRING = L.mat("string", "#efe6d2")
NETTING = L.mat("netting", "#b49c74")
NETTING_D = L.mat("netting*0.55", "#635640")
CORK = L.mat("cork", "#b08a5a")

parts = {}
def keep(name, objs):
    ob = L.join(name, objs if isinstance(objs, list) else [objs])
    parts[name] = ob
    return ob

def blade(name, spec, main=TINT, edge=TINT_L, cy=0.0):
    """A blade along +Z with a bevelled edge each side. spec: (z, half width, half thickness)."""
    rings_ = []
    for z, w, t in spec:
        rings_.append([Vector(p) for p in ((w, cy, z), (w * 0.5, cy + t, z), (-w * 0.5, cy + t, z), (-w, cy, z), (-w * 0.5, cy - t, z), (w * 0.5, cy - t, z))])
    return L.loft(name, rings_, [main, edge], face_mat=lambda i, j, c: 0 if j in (1, 4) or j < 0 else 1, smooth=False)

def head_x(name, stations, main=TINT, edge=TINT_L, edge_from=None, chamfer=0.25):
    """A metal head swept along X (axe bits, pick heads, hammer heads). stations: (x, z low, z high, half thickness)."""
    rings_ = []
    for x, zlo, zhi, t in stations:
        c = (zhi - zlo) * chamfer * 0.5
        rings_.append([Vector(p) for p in ((x, t, zlo + c), (x, t, zhi - c), (x, t * 0.55, zhi), (x, -t * 0.55, zhi), (x, -t, zhi - c), (x, -t, zlo + c), (x, -t * 0.55, zlo), (x, t * 0.55, zlo))])
    def fm(i, j, c):
        if edge_from is None: return 0
        return 1 if (c.x >= edge_from if edge_from > 0 else c.x <= edge_from) else 0
    return L.loft(name, rings_, [main, edge], face_mat=fm, smooth=False)

def haft(name, z0, z1, r0, r1, material=WOOD, sides=7, bend=0.0):
    n = 5
    pts = [(bend * math.sin(math.pi * i / (n - 1)), 0, z0 + (z1 - z0) * i / (n - 1)) for i in range(n)]
    return L.tube_along(name, pts, [r0 + (r1 - r0) * i / (n - 1) for i in range(n)], [material], sides=sides)

def wrap(name, z0, z1, r, material=GRIP, bands=4, sides=7):
    """A leather-wrapped grip: a tube with slight ridges."""
    pts, radii = [], []
    steps = bands * 2
    for i in range(steps + 1):
        pts.append((0, 0, z0 + (z1 - z0) * i / steps))
        radii.append(r * (1.08 if i % 2 else 0.98))
    return L.tube_along(name, pts, radii, [material], sides=sides)

def band(name, z, r, h=0.016, material=IRON, sides=8):
    return L.tube_along(name, [(0, 0, z - h / 2), (0, 0, z + h / 2)], r, [material], sides=sides)

# ------------------------------------------------------------------ swords and daggers
keep("dagger", [
    wrap("d_grip", -0.11, 0.0, 0.017, bands=3),
    L.blob("d_pommel", (0, 0, -0.122), (0.022, 0.02, 0.018), [GOLD], seg=8, rings=5),
    L.tube_along("d_guard", [(-0.062, 0, 0.03), (-0.03, 0, 0.016), (0, 0, 0.012), (0.03, 0, 0.016), (0.062, 0, 0.03)], [0.009, 0.011, 0.013, 0.011, 0.009], [GOLD], sides=6),
    blade("d_blade", [(0.01, 0.024, 0.006), (0.08, 0.027, 0.006), (0.19, 0.022, 0.005), (0.26, 0.012, 0.004), (0.3, 0.001, 0.001)]),
])

keep("sword", [
    wrap("s_grip", -0.15, 0.0, 0.018, bands=5),
    L.blob("s_pommel", (0, 0, -0.168), (0.026, 0.02, 0.024), [GOLD], seg=10, rings=6),
    L.tube_along("s_guard", [(-0.1, 0, 0.05), (-0.06, 0, 0.028), (0, 0, 0.02), (0.06, 0, 0.028), (0.1, 0, 0.05)], [0.01, 0.013, 0.016, 0.013, 0.01], [GOLD], sides=6),
    L.box("s_ricasso", (0, 0, 0.022), (0.05, 0.03, 0.03), [GOLD], bevel=0.005),
    blade("s_blade", [(0.03, 0.034, 0.008), (0.3, 0.032, 0.008), (0.6, 0.029, 0.007), (0.72, 0.022, 0.006), (0.79, 0.008, 0.004), (0.81, 0.001, 0.001)]),
    L.box("s_fuller", (0, 0, 0.32), (0.012, 0.0176, 0.52), [TINT_D]),
])

# ------------------------------------------------------------------ axes
keep("axe", [
    haft("a_haft", -0.15, 0.6, 0.02, 0.017, bend=0.012),
    wrap("a_grip", -0.13, 0.02, 0.022, bands=3),
    L.blob("a_knob", (0, 0, -0.155), (0.024, 0.024, 0.02), [WOOD_D], seg=8, rings=5),
    head_x("a_head", [(-0.045, 0.45, 0.555, 0.022), (-0.02, 0.435, 0.565, 0.026), (0.03, 0.44, 0.56, 0.024), (0.07, 0.43, 0.555, 0.014),
                      (0.12, 0.37, 0.58, 0.009), (0.17, 0.34, 0.6, 0.006), (0.2, 0.35, 0.6, 0.002)], edge_from=0.165),
])

keep("battleaxe", [
    haft("b_haft", -0.24, 0.78, 0.024, 0.021),
    wrap("b_grip", -0.22, 0.05, 0.026, bands=5),
    band("b_band1", 0.12, 0.027), band("b_band2", 0.47, 0.025),
    L.blob("b_butt", (0, 0, -0.25), (0.026, 0.026, 0.022), [IRON], seg=8, rings=5),
    head_x("b_bit", [(0.0, 0.53, 0.68, 0.03), (0.05, 0.52, 0.69, 0.026), (0.09, 0.5, 0.71, 0.014), (0.16, 0.44, 0.77, 0.009),
                     (0.22, 0.41, 0.8, 0.006), (0.25, 0.43, 0.78, 0.002)], edge_from=0.2),
    head_x("b_back", [(0.0, 0.54, 0.67, 0.03), (-0.05, 0.53, 0.68, 0.024), (-0.09, 0.5, 0.71, 0.01), (-0.14, 0.47, 0.74, 0.006), (-0.16, 0.48, 0.73, 0.002)], edge_from=-0.12),
    L.tube_along("b_spike", [(0, 0, 0.68), (0, 0, 0.76), (0, 0, 0.86)], [0.022, 0.016, 0.002], [TINT], sides=5),
])

# ------------------------------------------------------------------ mining and smithing
def pick_stations():
    st = []
    for i in range(13):
        u = -1 + 2 * i / 12
        x = 0.29 * u
        zc = 0.625 - 0.075 * u * u
        h = 0.055 * (1 - 0.8 * abs(u) ** 1.4) + 0.004
        t = 0.03 * (1 - 0.75 * abs(u) ** 1.2) + 0.003
        if abs(u) == 1: h, t = 0.004, 0.003
        st.append((x, zc - h / 2, zc + h / 2, t))
    return st
keep("pickaxe", [
    haft("p_haft", -0.15, 0.62, 0.021, 0.019, bend=0.01),
    wrap("p_grip", -0.13, 0.02, 0.023, bands=3),
    head_x("p_head", pick_stations(), edge_from=None),
    L.box("p_socket", (0, 0, 0.62), (0.07, 0.07, 0.08), [TINT_D], bevel=0.008),
])

keep("hammer", [
    haft("h_haft", -0.09, 0.31, 0.018, 0.016),
    wrap("h_grip", -0.08, 0.06, 0.02, bands=3),
    head_x("h_head", [(-0.1, 0.326, 0.334, 0.034), (-0.075, 0.312, 0.348, 0.03), (-0.03, 0.298, 0.362, 0.032), (0.05, 0.296, 0.364, 0.034),
                      (0.075, 0.29, 0.37, 0.04), (0.1, 0.288, 0.372, 0.041)], edge_from=0.09, chamfer=0.2),
    band("h_wedge", 0.33, 0.02, h=0.08, material=TINT_D, sides=6),
])

keep("trowel", [
    L.tube_along("t_grip", [(0, 0, -0.06), (0, 0, -0.03), (0, 0, 0.03), (0, 0, 0.08)], [0.014, 0.021, 0.02, 0.015], [WOOD], sides=8),
    band("t_ferrule", 0.09, 0.016, h=0.022, material=TINT_D),
    L.tube_along("t_neck", [(0, 0, 0.1), (0, 0.012, 0.125), (0, 0.022, 0.145)], 0.005, [TINT_D], sides=5),
    blade("t_blade", [(0.14, 0.03, 0.003), (0.17, 0.056, 0.003), (0.22, 0.058, 0.003), (0.28, 0.038, 0.003), (0.33, 0.012, 0.002), (0.345, 0.001, 0.001)], cy=0.022),
])

# ------------------------------------------------------------------ magic
def staff():
    shaft = L.tube_along("st_shaft", [(0, 0, -0.5), (0.01, 0, -0.1), (-0.008, 0, 0.4), (0.006, 0, 0.85), (0, 0, 1.1)], [0.024, 0.026, 0.024, 0.023, 0.028], [WOOD], sides=8)
    knots = [L.blob("st_knot", (x, 0.012, z), (0.012, 0.012, 0.02), [WOOD_D], seg=6, rings=4) for x, z in ((0.018, 0.3), (-0.02, 0.72), (0.016, -0.28))]
    grip = wrap("st_grip", -0.06, 0.16, 0.028, bands=4)
    foot = L.tube_along("st_foot", [(0, 0, -0.52), (0, 0, -0.47)], [0.02, 0.027], [IRON], sides=8)
    prongs = []
    for k in range(3):
        a = k * math.tau / 3 + 0.3
        c, s = math.cos(a), math.sin(a)
        prongs.append(L.tube_along("st_prong", [(c * 0.02, s * 0.02, 1.08), (c * 0.075, s * 0.075, 1.15), (c * 0.09, s * 0.09, 1.22), (c * 0.05, s * 0.05, 1.3)], [0.016, 0.013, 0.01, 0.004], [WOOD_D], sides=5))
    orb = L.blob("st_orb", (0, 0, 1.2), (0.078, 0.078, 0.078), [TINT], seg=14, rings=9)
    core = L.blob("st_core", (0.02, 0.02, 1.225), (0.03, 0.03, 0.03), [TINT_L], seg=8, rings=5)
    return keep("staff", [shaft, grip, foot, orb, core] + knots + prongs)
staff()

# ------------------------------------------------------------------ ranged
def bow():
    pts, radii = [], []
    for i in range(15):
        a = -1 + 2 * i / 14
        y = 0.12 - math.cos(a * 1.2) * 0.12            # the old bow's curve: grip at y 0, tips towards +Y
        if abs(a) > 0.85: y += (abs(a) - 0.85) * 0.25  # a little recurve at the tips
        pts.append((0, y, a * 0.56))
        w = 0.024 - 0.013 * abs(a)
        radii.append((w * 0.8, w))
    limb = L.tube_along("bw_limb", pts, radii, [TINT], sides=6)
    grip = L.tube_along("bw_grip", [(0, 0.0, -0.075), (0, -0.004, 0.0), (0, 0.0, 0.075)], [0.022, 0.026, 0.022], [GRIP], sides=7)
    tip_y = pts[-1][1]
    string = L.tube_along("bw_string", [(0, tip_y, -0.555), (0, tip_y, 0.555)], 0.0035, [STRING], sides=4, cap=False)
    nocks = [L.blob("bw_nock", (0, tip_y, z), (0.011, 0.011, 0.014), [GOLD], seg=6, rings=4) for z in (-0.555, 0.555)]
    return keep("bow", [limb, grip, string] + nocks)
bow()

keep("spear", [
    haft("sp_shaft", -0.4, 1.28, 0.021, 0.019),
    wrap("sp_grip", 0.0, 0.22, 0.023, bands=3),
    band("sp_band", -0.38, 0.022, material=IRON),
    L.tube_along("sp_socket", [(0, 0, 1.22), (0, 0, 1.3)], [0.022, 0.014], [TINT_D], sides=7),
    blade("sp_head", [(1.29, 0.016, 0.01), (1.34, 0.046, 0.009), (1.42, 0.034, 0.008), (1.52, 0.012, 0.005), (1.56, 0.001, 0.001)]),
])

# ------------------------------------------------------------------ fishing
keep("rod", [
    L.tube_along("r_rod", [(0, 0, 0.0), (0, 0, 0.5), (0, 0, 1.0), (0, 0, 1.6)], [0.017, 0.012, 0.008, 0.004], [WOOD], sides=6),
    L.tube_along("r_cork", [(0, 0, -0.02), (0, 0, 0.08), (0, 0, 0.22)], [0.02, 0.023, 0.02], [CORK], sides=7),
    L.tube_along("r_reel", [(-0.028, -0.02, 0.27), (-0.028, 0.02, 0.27)], 0.026, [IRON], sides=10),
    L.box("r_seat", (-0.012, 0, 0.27), (0.014, 0.01, 0.04), [IRON]),
] + [L.tube_along("r_guide", [(0, 0, z), (0.014, 0, z)], 0.004, [IRON], sides=4) for z in (0.6, 1.0, 1.35)])

def net():
    handle = haft("n_handle", 0.0, 0.84, 0.018, 0.015)
    grip = wrap("n_grip", 0.0, 0.16, 0.02, bands=3)
    hoop_pts = [(math.sin(a) * 0.2, 0, 1.03 - math.cos(a) * 0.19) for a in (i * math.tau / 16 for i in range(17))]
    hoop = L.tube_along("n_hoop", hoop_pts, 0.008, [WOOD_D], sides=5, cap=False)
    bag = L.blob("n_bag", (0, 0.0, 1.03), (0.19, 0.15, 0.18), [NETTING, NETTING_D], seg=16, rings=10,
                 deform=lambda p: Vector((p.x, max(p.y, 0.0) * (1 + 0.4 * (1 - p.z)), p.z)))
    # a checker of light cord and dark gaps reads as netting at a distance
    L.zone_where(bag, NETTING_D, lambda c, n: (math.floor(math.atan2(c.z - 1.03, c.x) * 8 / math.pi) + math.floor(c.y * 40)) % 2 == 0)
    return keep("net", [handle, grip, hoop, bag])
net()

# ------------------------------------------------------------------ export
total = {}
for name, ob in parts.items():
    total[name] = L.export_part(ob, os.path.join(OUT, name + ".bytes"), lambda c, n: 0.9 + 0.12 * (n.z * 0.5 + 0.5))
print("WEAPONS", len(parts))
for k, v in total.items(): print(f"  {k:12} {v}")

if PREVIEW:
    os.makedirs(PREVIEW, exist_ok=True)
    names = list(parts)
    for i, n in enumerate(names):
        parts[n].location.x = (i - (len(names) - 1) / 2) * 0.55
    L.preview(os.path.join(PREVIEW, "weapons.png"), [], views=((0, 0), (40, 10)), size=(1900, 800), center=(0, 0, 0.62), dist=7.0, lens=50)
    for ob in parts.values(): ob.location.x = 0
bpy.ops.wm.save_as_mainfile(filepath=BLEND)
print("SAVED", BLEND)
