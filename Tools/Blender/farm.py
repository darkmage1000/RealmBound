"""
RealmBound crop patches, market stalls, chests and hunter traps. Modelled in Blender, exported for GatherArt and
Props (Game/World), which append them into node meshes.

Run (does not touch any Blender you have open):
  blender -b --factory-startup --python Tools/Blender/farm.py

Writes Assets/RealmBound/Resources/Models/Farm/<part>.bytes. Everything is written in Unity's axes (x right, y up,
z forward) and turned into Blender's by U(). Each piece is the size the procedural one was, so patches, stalls and
dens keep their footprint, colliders and where people stand.

Thin things (leaves, petals, awning cloth) are two-sided: the game's shader hides back faces.
Colour zones: "soil" takes the patch's soil colour, "cloth" and "top" the stall's colours, "wood"/"band" the chest's;
everything else keeps the colour it is given here.
"""
import bpy, bmesh, math, os, sys, random
from mathutils import Vector, noise

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import rb_lib as L

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(ROOT, "Assets", "RealmBound", "Resources", "Models", "Farm")
BLEND = os.path.join(HERE, "farm.blend")
TAU = math.tau
UP = Vector((0, 1, 0))

L.reset()
M = L.mat
parts = {}

def keep(name, ob, shade=None):
    ob.name = name
    parts[name] = (ob, shade if shade is not None else L.top_light(0.8, 1.08))
    return ob

def U(x, y, z): return Vector((x, z, y))

def tube(name, pts, radii, mat, sides=5, cap=True):
    return L.tube_along(name, [tuple(U(*p)) for p in pts], radii, [mat], sides=sides, cap=cap)

def ico(name, c, r, mat, sub=1, amp=0.2, seed=0, flat=True, floor=None):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=1.0)
    off = Vector((seed * 3.17, seed * 1.71, seed * 0.93))
    for v in bm.verts:
        d = v.co.copy()
        p = d * (1 + amp * noise.noise(d * 1.6 + off))
        if floor is not None: p.z = max(p.z, floor)
        v.co = U(c[0] + p.x * r[0], c[1] + p.z * r[1], c[2] + p.y * r[2])
    for f in bm.faces: f.material_index = 0
    return L.new_obj(name, bm, [mat], smooth=not flat)

def ball(name, c, r, mat, seg=6, rings=4):
    return L.blob(name, tuple(U(*c)), (r[0], r[2], r[1]), [mat], seg=seg, rings=rings)

def ubox(name, c, size, mat, bevel=0.0):
    return L.box(name, tuple(U(*c)), (size[0], size[2], size[1]), [mat], bevel=bevel)

def ring_loft(name, cx, cz, prof, mat, sides=8, top=True, bottom=False, mats=None, face_mat=None):
    """A round shape about a vertical axis at (cx, cz): prof is [(y, radius)] from the bottom up."""
    rings = [L.ring(sides, r, r, cx=cx, cy=cz, z=y) for y, r in prof]
    return L.loft(name, rings, mats or [mat], top, bottom, face_mat=face_mat)

def facet_shade(lo=0.76, hi=1.08, jitter=0.1, seed=1):
    def s(co, n):
        h = math.sin(co.x * 12.9898 + co.y * 78.233 + co.z * 37.719 + seed) * 43758.5453
        h -= math.floor(h)
        return (lo + (hi - lo) * (n.z * 0.5 + 0.5)) * (1 - jitter * 0.5 + jitter * h)
    return s

class Sheet:
    """Two-sided triangles in Unity coordinates, each with its own material."""
    def __init__(self): self.t = []
    def add(self, tris, m):
        for a, b, c in tris: self.t.append((a, b, c, m))
        return self
    def obj(self, name):
        mats, bm = [], bmesh.new()
        for a, b, c, m in self.t:
            if m not in mats: mats.append(m)
            for order in ((a, b, c), (a, c, b)):
                f = bm.faces.new([bm.verts.new(U(*p)) for p in order]); f.material_index = mats.index(m)
        return L.new_obj(name, bm, mats, smooth=False)

def leaf(base, yaw, pitch, length, width, droop=30.0, segs=2, fold=0.3, base_w=0.15):
    """A pointed leaf from base heading out at yaw (degrees, 0 = +z), rising at pitch and bending down by droop
    along its length; folded along the midrib so it catches the light."""
    yr = math.radians(yaw)
    fwd = Vector((math.sin(yr), 0, math.cos(yr)))
    side = Vector((math.cos(yr), 0, -math.sin(yr)))
    p = Vector(base); rows = []
    step = length / segs
    for i in range(segs + 1):
        t = i / segs
        a = math.radians(pitch - droop * t)
        d = fwd * math.cos(a) + UP * math.sin(a)
        if i > 0: p = p + d * step
        if i == segs: rows.append([p.copy()]); break
        w = width * max(base_w, math.sin(math.pi * (0.2 + 0.8 * t)) ** 0.8)
        n = d.cross(side).normalized()
        if n.y < 0: n = -n
        rows.append([p - side * w, p + n * fold * w, p + side * w])
    tris = []
    for i in range(len(rows) - 1):
        a, b = rows[i], rows[i + 1]
        if len(b) == 1:
            tris += [(a[0], a[1], b[0]), (a[1], a[2], b[0])]
        else:
            tris += [(a[0], a[1], b[1]), (a[0], b[1], b[0]), (a[1], a[2], b[2]), (a[1], b[2], b[1])]
    return tris

def flower(sh, c, n, length, width, pitch, mat, yaw0=0.0, droop=0.0):
    for k in range(n): sh.add(leaf(c, yaw0 + k * 360 / n, pitch, length, width, droop=droop, segs=1, fold=0.15, base_w=0.3), mat)

# ====================================================================== crop patches
SOIL = M("soil", "#5a3d26"); SOIL_D = M("soil*0.72", "#41301e")
TIMBER = M("timber", "#7a5a3a"); TIMBER_D = M("timber*0.8", "#624830")

def bed():
    """The raised bed: soil with three mounded rows along z, plank sides and corner stakes (2.4 m square)."""
    bits = [ubox("slab", (0, 0.08, 0), (2.4, 0.16, 2.4), SOIL_D)]
    for rx in (-0.75, 0.0, 0.75):
        bm = bmesh.new()
        xs = [-0.27, -0.16, 0.0, 0.16, 0.27]; hs = [0.161, 0.205, 0.235, 0.205, 0.161]
        zs = [-1.13 + i * 2.26 / 8 for i in range(9)]
        grid = []
        for zi, z in enumerate(zs):
            row = []
            for xi, x in enumerate(xs):
                h = hs[xi] if 0 < zi < 8 else 0.161
                if 0 < xi < 4 and 0 < zi < 8: h += 0.018 * noise.noise(Vector((x * 6 + rx * 9, z * 5, 1.3)))
                row.append(bm.verts.new(U(rx + x, h, z)))
            grid.append(row)
        for zi in range(8):
            for xi in range(4):
                f = bm.faces.new((grid[zi][xi], grid[zi][xi + 1], grid[zi + 1][xi + 1], grid[zi + 1][xi]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        for f in bm.faces:
            if f.normal.z < 0: f.normal_flip()
        bits.append(L.new_obj("row", bm, [SOIL], smooth=False))
    for sx in (-1, 1):
        for k, h in enumerate((0.075, 0.225)):
            bits.append(ubox("plank", (sx * 1.25, h, 0), (0.1, 0.14, 2.6), TIMBER if k else TIMBER_D))
    for sz in (-1, 1):
        for k, h in enumerate((0.075, 0.225)):
            bits.append(ubox("plank", (0, h, sz * 1.25), (2.4, 0.14, 0.1), TIMBER if k else TIMBER_D))
    for sx in (-1, 1):
        for sz in (-1, 1):
            bits.append(ubox("stake", (sx * 1.25, 0.2, sz * 1.25), (0.14, 0.4, 0.14), TIMBER_D))
    return keep("bed", L.join("bed", bits), facet_shade(0.8, 1.06, 0.08))
bed()

SPROUT = M("sprout", "#78b048")
def sprout():
    sh = Sheet()
    sh.add(leaf((0, 0.06, 0), 90, 25, 0.075, 0.045, droop=20, segs=1, base_w=0.3), SPROUT)
    sh.add(leaf((0, 0.06, 0), 270, 25, 0.075, 0.045, droop=20, segs=1, base_w=0.3), SPROUT)
    sh.add(leaf((0, 0.07, 0), 0, 70, 0.05, 0.025, droop=10, segs=1, base_w=0.3), SPROUT)
    stem = tube("stem", [(0, 0, 0), (0, 0.07, 0)], 0.008, SPROUT, sides=3, cap=False)
    return keep("sprout", L.join("sprout", [sh.obj("lv"), stem]))
sprout()

def plant(name, build):
    for ripe in (False, True):
        sh, bits = Sheet(), []
        build(sh, bits, ripe, random.Random(hash(name) & 0xffff))
        if sh.t: bits.append(sh.obj("leaves"))
        keep(f"{name}_{'ripe' if ripe else 'young'}", L.join(name, bits))

P_LEAF = M("potato_leaf", "#3f7a2e"); P_LEAF_D = M("potato_leaf*0.8", "#325f25")
P_FLOWER = M("potato_flower", "#f4f0ff"); P_HEART = M("potato_heart", "#f0d040"); POTATO = M("potato", "#c8a060")
def potato(sh, bits, ripe, r):
    s = 1.3 if ripe else 0.8
    for k in range(7):
        sh.add(leaf((0, 0.02 * s, 0), k * 51 + r.uniform(-10, 10), 22, (0.34 + r.random() * 0.06) * s, 0.1 * s, droop=55), P_LEAF_D)
    for k in range(5):
        sh.add(leaf((0, 0.08 * s, 0), k * 72 + 30 + r.uniform(-10, 10), 62, 0.28 * s, 0.09 * s, droop=85), P_LEAF)
    if not ripe: return
    for k in range(3):
        a = k * 2.1 + 0.4; at = (math.cos(a) * 0.12, 0.46 + k * 0.03, math.sin(a) * 0.12)
        bits.append(tube("st", [(at[0] * 0.4, 0.15, at[2] * 0.4), at], 0.008, P_LEAF, sides=3, cap=False))
        flower(sh, at, 5, 0.065, 0.04, 15, P_FLOWER, yaw0=k * 20)
        bits.append(ball("heart", (at[0], at[1] + 0.01, at[2]), (0.014, 0.014, 0.014), P_HEART, seg=4, rings=3))
    for k in range(3):
        a = k * 2.3 + 1.0
        bits.append(ico("tuber", (math.cos(a) * 0.24, 0.0, math.sin(a) * 0.22), (0.075, 0.055, 0.065), POTATO, sub=1, amp=0.15, seed=k))
plant("potato", potato)

W_GOLD = M("wheat_gold", "#d8b850"); W_EAR = M("wheat_ear", "#e8c860"); W_GREEN = M("wheat_green", "#7aa040"); W_LEAF = M("wheat_leaf", "#6a9a3a"); W_DRY = M("wheat_dry", "#b8a048")
def wheat(sh, bits, ripe, r):
    for k in range(7):
        a = k * 0.9 + r.random() * 0.3; rr = 0.03 + (k % 3) * 0.04
        h = (1.25 + r.random() * 0.2) if ripe else (0.72 + r.random() * 0.12)
        lean = 0.06 + r.random() * 0.08
        base = (math.cos(a) * rr, 0, math.sin(a) * rr)
        top = (base[0] + math.cos(a) * lean, h, base[2] + math.sin(a) * lean)
        mid = ((base[0] + top[0]) / 2, h * 0.55, (base[2] + top[2]) / 2)
        stalk = W_GOLD if ripe else W_GREEN
        bits.append(tube("stalk", [base, mid, top], [0.016, 0.012, 0.009], stalk, sides=3, cap=False))
        sh.add(leaf((base[0], h * 0.25, base[2]), math.degrees(math.atan2(math.cos(a), math.sin(a))) + 40, 55, 0.42 if ripe else 0.3, 0.028, droop=75), W_DRY if ripe else W_LEAF)
        if ripe:   # a heavy ear nodding outwards, its grains offset row by row
            d = Vector((math.cos(a) * 0.35, 1, math.sin(a) * 0.35)).normalized()
            p0 = Vector(top)
            rings = []
            for i, (t, rad) in enumerate(((0, 0.012), (0.05, 0.03), (0.12, 0.034), (0.19, 0.026), (0.24, 0.006))):
                c = p0 + d * t
                side = d.cross(UP).normalized() if abs(d.y) < 0.99 else Vector((1, 0, 0)); fw = side.cross(d).normalized()
                ph = (i % 2) * 0.785
                rings.append([U(*(c + side * math.cos(ph + j * TAU / 4) * rad + fw * math.sin(ph + j * TAU / 4) * rad * 0.8)) for j in range(4)])
            bits.append(L.loft("ear", rings, [W_EAR], True, True, smooth=False))
plant("wheat", wheat)

FLAX = M("flax_stem", "#5a9a46"); FLAX_F = M("flax_flower", "#6a8ae0"); FLAX_H = M("flax_heart", "#f0e8a0"); FLAX_BUD = M("flax_bud", "#8ab868")
def flax(sh, bits, ripe, r):
    for k in range(5):
        a = k * 1.26 + r.random() * 0.4; rr = 0.04 + r.random() * 0.05
        h = (1.0 + r.random() * 0.15) if ripe else 0.62 + r.random() * 0.08
        base = (math.cos(a) * rr, 0, math.sin(a) * rr)
        top = (base[0] + math.cos(a) * 0.05, h, base[2] + math.sin(a) * 0.05)
        bits.append(tube("stem", [base, ((base[0] + top[0]) / 2, h * 0.5, (base[2] + top[2]) / 2), top], [0.011, 0.009, 0.007], FLAX, sides=3, cap=False))
        for q in range(3):
            y = h * (0.25 + q * 0.2)
            sh.add(leaf((base[0], y, base[2]), r.uniform(0, 360), 45, 0.12, 0.016, droop=40, segs=1), FLAX)
        if ripe:
            flower(sh, top, 5, 0.06, 0.035, 12, FLAX_F, yaw0=r.uniform(0, 72))
            bits.append(ball("heart", top, (0.012, 0.012, 0.012), FLAX_H, seg=4, rings=3))
        else:
            bits.append(ball("bud", top, (0.02, 0.03, 0.02), FLAX_BUD, seg=4, rings=3))
plant("flax", flax)

BRIGHT = M("brightleaf", "#a8e050"); BRIGHT_D = M("brightleaf*0.82", "#8ab842"); BRIGHT_Y = M("brightleaf_young", "#6a9a40"); BRIGHT_BUD = M("brightleaf_bud", "#d8f070")
def brightleaf(sh, bits, ripe, r):
    n, s = (7, 1.0) if ripe else (5, 0.65)
    for k in range(n):
        sh.add(leaf((0, 0.03, 0), k * 360 / n + r.uniform(-8, 8), 32, 0.38 * s, 0.14 * s, droop=40, segs=3, fold=0.4), (BRIGHT if k % 2 else BRIGHT_D) if ripe else BRIGHT_Y)
    if ripe:
        for k in range(4): sh.add(leaf((0, 0.05, 0), k * 90 + 45, 65, 0.2, 0.08, droop=50, segs=2, fold=0.4), BRIGHT)
        bits.append(ico("bud", (0, 0.13, 0), (0.06, 0.07, 0.06), BRIGHT_BUD, sub=1, amp=0.1))
plant("brightleaf", brightleaf)

REED = M("reed", "#3a7a5a"); REED_Y = M("reed_young", "#4a8a5a"); CATTAIL = M("cattail", "#6a4a2a")
def marshwort(sh, bits, ripe, r):
    s = 1.0 if ripe else 0.65
    for k in range(6):
        sh.add(leaf((r.uniform(-0.06, 0.06), 0, r.uniform(-0.06, 0.06)), k * 60 + r.uniform(-15, 15), 80, (1.25 + r.random() * 0.2) * s, 0.045, droop=40, segs=3, fold=0.2), REED if ripe else REED_Y)
    if not ripe: return
    for k in range(3):
        a = k * 2.1 + 0.5; base = (math.cos(a) * 0.05, 0, math.sin(a) * 0.05); h = 1.25 + k * 0.12
        top = (base[0] + math.cos(a) * 0.08, h, base[2] + math.sin(a) * 0.08)
        bits.append(tube("st", [base, top, (top[0], h + 0.32, top[2])], [0.013, 0.01, 0.004], REED, sides=3, cap=False))
        bits.append(ring_loft("head", top[0], top[2], [(h - 0.05, 0.02), (h, 0.045), (h + 0.2, 0.048), (h + 0.24, 0.02)], CATTAIL, sides=6, top=True, bottom=True))
plant("marshwort", marshwort)

EMBER_F = M("ember_frond", "#a8402e"); EMBER_R = M("emberroot", "#f06a2a"); EMBER_T = M("emberroot_top", "#ffb040")
def emberroot(sh, bits, ripe, r):
    n, s = (6, 1.0) if ripe else (4, 0.6)
    for k in range(n):
        yaw = k * 360 / n + r.uniform(-12, 12); yr = math.radians(yaw)
        fwd = Vector((math.sin(yr), 0, math.cos(yr)))
        pts = []
        for i in range(4):
            t = i / 3; a = math.radians(70 - 50 * t)
            pts.append((fwd * (0.5 * s * t * math.cos(a)) + UP * (0.04 + 0.5 * s * t * math.sin(a) + 0.08 * t)))
        bits.append(tube("frond", [tuple(p) for p in pts], [0.012, 0.009, 0.006, 0.003], EMBER_F, sides=3, cap=False))
        for i in range(1, 4):
            p = pts[i] if i < 3 else pts[2].lerp(pts[3], 0.6)
            for sd in (-1, 1): sh.add(leaf(tuple(p), yaw + sd * 55, 25, 0.14 * s, 0.045 * s, droop=30, segs=1), EMBER_F)
        sh.add(leaf(tuple(pts[3]), yaw, 20, 0.08 * s, 0.03 * s, droop=20, segs=1), EMBER_F)
    if ripe:
        bits.append(ring_loft("root", 0, 0, [(-0.04, 0.11), (0.03, 0.12), (0.07, 0.09), (0.09, 0.05)], EMBER_R, sides=7, top=True, bottom=False,
                              mats=[EMBER_R, EMBER_T], face_mat=lambda i, j, c: 1 if i >= 2 or j < 0 else 0))
plant("emberroot", emberroot)

FROST_STEM = M("frost_stem", "#e8eef0"); FROST_CAP = M("frostcap", "#a8e0f0"); FROST_Y = M("frostcap_young", "#c8dce0"); FROST_GILL = M("frost_gill", "#c0ccd4"); FROST_FLECK = M("frost_fleck", "#ffffff")
def frostcap(sh, bits, ripe, r):
    for k in range(3):
        a = k * 2.1 + 0.3; cx, cz = math.cos(a) * 0.1, math.sin(a) * 0.1
        s = (0.8 + k * 0.15) if ripe else 0.45 + k * 0.08
        h = 0.4 * s; rad = 0.2 * s
        bits.append(ring_loft("stem", cx, cz, [(0, 0.05 * s + 0.01), (0.05 * s, 0.045 * s + 0.01), (h, 0.03 * s + 0.008)], FROST_STEM, sides=6, top=False))
        cap = FROST_CAP if ripe else FROST_Y
        prof = [(h - 0.01, rad * 0.25), (h - 0.005, rad * 0.95), (h + 0.02 * s, rad), (h + 0.08 * s, rad * 0.82), (h + 0.13 * s, rad * 0.45), (h + 0.15 * s, 0.0)] if ripe \
            else [(h - 0.01, rad * 0.3), (h, rad * 0.7), (h + 0.08 * s, rad * 0.75), (h + 0.16 * s, rad * 0.45), (h + 0.2 * s, 0.0)]
        bits.append(ring_loft("cap", cx, cz, prof, cap, sides=8, top=False, bottom=True, mats=[cap, FROST_GILL, FROST_FLECK],
                              face_mat=lambda i, j, c, cx=cx, cz=cz, k=k: 1 if i <= 0 else (2 if ripe and i >= 2 and noise.noise(c * 22 + Vector((k * 3, 1, 2))) > 0.25 else 0)))
plant("frostcap", frostcap)

STAR_STEM = M("star_stem", "#4f8f3a"); STAR_PETAL = M("starbloom", "#f8e8a8"); STAR_IN = M("starbloom_inner", "#fff6d0"); STAR_HEART = M("star_heart", "#f0b040"); STAR_BUD = M("star_bud", "#c8c870")
def starbloom(sh, bits, ripe, r):
    for k, (h, off) in enumerate(((0.78, (0, 0, 0)), (0.55, (0.12, 0, -0.06)))):
        if not ripe: h *= 0.75
        base = off; top = (off[0] + 0.03, h, off[2])
        bits.append(tube("stem", [base, (off[0] + 0.01, h * 0.5, off[2]), top], [0.012, 0.01, 0.008], STAR_STEM, sides=3, cap=False))
        for q in range(2): sh.add(leaf((off[0], h * (0.2 + 0.2 * q), off[2]), q * 170 + k * 60, 35, 0.2, 0.05, droop=50), STAR_STEM)
        if ripe:
            flower(sh, top, 5, 0.22 - k * 0.03, 0.08, 18, STAR_PETAL, yaw0=k * 30, droop=-12)
            flower(sh, (top[0], top[1] + 0.01, top[2]), 5, 0.12, 0.05, 35, STAR_IN, yaw0=k * 30 + 36)
            bits.append(ico("heart", (top[0], top[1] + 0.02, top[2]), (0.035, 0.03, 0.035), STAR_HEART, sub=1, amp=0.1))
        else:
            bits.append(ball("bud", (top[0], top[1] + 0.04, top[2]), (0.04, 0.07, 0.04), STAR_BUD, seg=6, rings=4))
plant("starbloom", starbloom)

VOID = M("voidmoss", "#7a5aa8"); VOID_Y = M("voidmoss_young", "#5a5a70"); VOID_TIP = M("void_tip", "#d8b8ff")
def voidmoss(sh, bits, ripe, r):
    s = 1.0 if ripe else 0.7
    for k in range(3):
        a = k * 2.1; c = (math.cos(a) * 0.12, 0.02, math.sin(a) * 0.12)
        bits.append(ico("hump", c, (0.17 * s, 0.11 * s, 0.17 * s), VOID if ripe else VOID_Y, sub=2 if k == 0 else 1, amp=0.25, seed=k, floor=-0.2))
        if ripe:
            for q in range(2):
                b = (c[0] + math.cos(q * 3 + k) * 0.06, c[1] + 0.08, c[2] + math.sin(q * 3 + k) * 0.06)
                t = (b[0], b[1] + 0.09, b[2])
                bits.append(tube("st", [b, t], 0.006, VOID, sides=3, cap=False))
                bits.append(ball("tip", t, (0.022, 0.022, 0.022), VOID_TIP, seg=4, rings=3))
plant("voidmoss", voidmoss)

# ====================================================================== market stalls (counter front at +z)
CLOTH = M("cloth", "#c0392b"); CREAM = M("cream", "#efe6d0"); TOP = M("top", "#a07a4a"); TRIM = M("trim", "#7a5a3a")
SIGN = M("sign", "#5a3d22"); IRON = M("iron", "#2e2e30"); WOOD_L = M("timber*1.12", "#896543")

def stall():
    bits = [ubox("body", (0, 0.46, -0.02), (2.5, 0.92, 1.0), TIMBER_D)]
    for i in range(9):   # front boards
        bits.append(ubox("board", (-1.12 + i * 0.28, 0.46, 0.5), (0.26, 0.86, 0.04), TIMBER if i % 2 else WOOD_L))
    for sx in (-1, 1): bits.append(ubox("sideboard", (sx * 1.26, 0.46, 0), (0.04, 0.86, 1.0), TIMBER))
    bits.append(ubox("kick", (0, 0.05, 0.53), (2.6, 0.1, 0.06), TIMBER_D))
    bits.append(ubox("top", (0, 0.95, 0.02), (2.75, 0.07, 1.2), TOP))
    bits.append(ubox("trim", (0, 0.98, 0.62), (2.77, 0.07, 0.04), TRIM))
    for sx in (-1, 1):
        bits.append(ubox("bpost", (sx * 1.25, 1.4, -0.45), (0.12, 2.8, 0.12), TIMBER))
        bits.append(ubox("fpost", (sx * 1.25, 1.25, 0.5), (0.1, 2.5, 0.1), TIMBER))
        bits.append(ubox("brace", (sx * 1.25, 2.6, 0.02), (0.07, 0.07, 1.0), TIMBER_D))
    bits.append(ubox("fbeam", (0, 2.46, 0.5), (2.62, 0.08, 0.08), TIMBER_D))
    bits.append(ubox("bbeam", (0, 2.76, -0.45), (2.62, 0.08, 0.08), TIMBER_D))
    # striped awning sagging between the beams, overhanging the front, with a pointed valance
    sh = Sheet()
    z0, y0, z1, y1 = -0.62, 2.84, 0.92, 2.48
    nz = 3
    for i in range(6):
        xa, xb = -1.3 + i * 0.4333, -1.3 + (i + 1) * 0.4333
        m = CLOTH if i % 2 == 0 else CREAM
        pts = []
        for k in range(nz + 1):
            t = k / nz
            y = y0 + (y1 - y0) * t - 0.05 * math.sin(math.pi * t)
            pts.append((xa, y, z0 + (z1 - z0) * t)); pts.append((xb, y, z0 + (z1 - z0) * t))
        for k in range(nz):
            a, b, c, d = pts[2 * k], pts[2 * k + 1], pts[2 * k + 3], pts[2 * k + 2]
            sh.add([(Vector(a), Vector(b), Vector(c)), (Vector(a), Vector(c), Vector(d))], m)
        xm = (xa + xb) / 2
        sh.add([(Vector((xa, y1, z1)), Vector((xb, y1, z1)), Vector((xb, y1 - 0.16, z1 + 0.01))),
                (Vector((xa, y1, z1)), Vector((xb, y1 - 0.16, z1 + 0.01)), Vector((xa, y1 - 0.16, z1 + 0.01))),
                (Vector((xa, y1 - 0.16, z1 + 0.01)), Vector((xb, y1 - 0.16, z1 + 0.01)), Vector((xm, y1 - 0.27, z1 + 0.015)))], m)
    bits.append(sh.obj("awning"))
    # the hanging sign (its picture is drawn by the game) on two rods
    bits.append(ubox("sign", (0, 2.18, 0.6), (0.95, 0.5, 0.06), SIGN))
    for sx in (-0.3, 0.3): bits.append(tube("rod", [(sx, 2.43, 0.6), (sx, 2.5, 0.55)], 0.012, IRON, sides=4))
    return keep("stall", L.join("stall", bits), facet_shade(0.8, 1.06, 0.06))
stall()

LOAF = M("loaf", "#b8782e"); CRUST = M("crust", "#e8c890"); SPONGE = M("sponge", "#f2e6c8"); ICING = M("icing", "#f0a0b8")
CHOC = M("chocolate", "#7a4a2a"); CHERRY = M("cherry", "#c0202a"); BASKET = M("basket", "#8a6a3a"); ROLL = M("roll", "#c88a3e")
def goods_bakery():
    bits = []
    for i in range(5):
        x = -0.95 + i * 0.47
        lo = ball("loaf", (x, 1.08, 0.22), (0.2, 0.1, 0.12), LOAF, seg=8, rings=5)
        L.zone_where(lo, CRUST, lambda c, n, x=x: n.z > 0.6 and int((c.x - x + 0.3) / 0.075) % 2 == 0)
        bits.append(lo)
    for i in range(3):
        x = -0.7 + i * 0.7
        top = CHOC if i == 1 else ICING
        bits.append(ring_loft("cake", x, -0.25, [(0.98, 0.2), (1.14, 0.2), (1.15, 0.19)], SPONGE, sides=10, top=True,
                              mats=[SPONGE, top], face_mat=lambda k, j, c: 1 if k >= 1 or j < 0 else 0))
        bits.append(ring_loft("drip", x, -0.25, [(1.08, 0.205), (1.15, 0.205)], top, sides=10, top=False))
        bits.append(ball("cherry", (x, 1.19, -0.25), (0.045, 0.045, 0.045), CHERRY, seg=6, rings=4))
    bits.append(ring_loft("basket", 1.05, -0.25, [(0.98, 0.17), (1.08, 0.2), (1.2, 0.23), (1.22, 0.24)], BASKET, sides=8, top=False, bottom=True))
    for k in range(4): bits.append(ball("roll", (1.0 + (k % 2) * 0.1, 1.2 + (k // 2) * 0.04, -0.3 + k * 0.05), (0.08, 0.06, 0.08), ROLL, seg=6, rings=4))
    return keep("goods_bakery", L.join("goods_bakery", bits))
goods_bakery()

SILK = [M("silk1", "#b85ac8"), M("silk2", "#3aa8a8"), M("silk3", "#e07a9a"), M("silk4", "#e8c050"), M("silk5", "#6a7ad8")]
SILK_END = M("silk_end", "#f0ecf4")
def goods_silk():
    bits = []
    for i in range(5):
        x = -1.0 + i * 0.5
        rings = [L.ring(8, 0.12, 0.12, z=0, cx=0, cy=0) for _ in range(2)]
        ob = L.loft("bolt", [[U(x + p.x, 1.1 + p.y, -0.32 + k * 0.72) for p in rr] for k, rr in enumerate(rings)], [SILK[i], SILK_END], True, True,
                    face_mat=lambda a, j, c: 1 if j < 0 else 0)
        bits.append(ob)
        sh = Sheet()   # its loose end trailing over the counter edge
        sh.add([(Vector((x - 0.11, 1.0, 0.42)), Vector((x + 0.11, 1.0, 0.42)), Vector((x + 0.11, 0.98, 0.6))),
                (Vector((x - 0.11, 1.0, 0.42)), Vector((x + 0.11, 0.98, 0.6)), Vector((x - 0.11, 0.98, 0.6))),
                (Vector((x - 0.11, 0.98, 0.6)), Vector((x + 0.11, 0.98, 0.6)), Vector((x + 0.11, 0.7, 0.64))),
                (Vector((x - 0.11, 0.98, 0.6)), Vector((x + 0.11, 0.7, 0.64)), Vector((x - 0.11, 0.7, 0.64)))], SILK[i])
        bits.append(sh.obj("end"))
    bits.append(tube("rail", [(-1.25, 2.2, -0.42), (1.25, 2.2, -0.42)], 0.025, TIMBER, sides=5))
    sh = Sheet()
    for i in range(6):   # drapes hanging from the rail in folds
        x0 = -1.15 + i * 0.4; m = SILK[(i + 2) % 5]
        cols = []
        for k in range(5):
            x = x0 + k * 0.09; z = -0.42 + (0.05 if k % 2 else -0.02)
            cols.append(((x, 2.18, z), (x + (k - 2) * 0.01, 1.15, z + 0.02)))
        for k in range(4):
            (a, b), (c, d) = cols[k], cols[k + 1]
            sh.add([(Vector(a), Vector(c), Vector(d)), (Vector(a), Vector(d), Vector(b))], m)
    bits.append(sh.obj("drapes"))
    return keep("goods_silk", L.join("goods_silk", bits))
goods_silk()

GOLD = M("gold", "#e0b84a"); GEMS = [M("gem_blue", "#3a6aff"), M("gem_green", "#2ec46a"), M("gem_red", "#e0304a")]; VELVET = M("velvet", "#3a1f4a")
def cut_gem(name, c, r, mat):
    """A brilliant: a flat table, a short crown and a deep pointed pavilion."""
    x, y, z = c
    return ring_loft(name, x, z, [(y - r * 1.1, 0.0), (y, r), (y + r * 0.35, r * 0.62)], mat, sides=8, top=True, bottom=False)
def goods_gems():
    bits = []
    for i in range(6):
        x, z = -1.0 + i * 0.4, 0.15 - (i % 2) * 0.3
        bits.append(ring_loft("stand", x, z, [(0.98, 0.08), (1.0, 0.08), (1.04, 0.03), (1.12, 0.03), (1.14, 0.06)], GOLD, sides=6, top=True))
        bits.append(cut_gem("gem", (x, 1.28, z), 0.12, GEMS[i % 3]))
    bits.append(ubox("box", (1.05, 1.1, -0.3), (0.4, 0.24, 0.28), M("box_wood", "#6a4422")))
    bits.append(ubox("lid", (1.05, 1.24, -0.3), (0.42, 0.04, 0.3), GOLD))
    bits.append(ubox("lock", (1.05, 1.12, -0.155), (0.06, 0.08, 0.02), GOLD))
    return keep("goods_gems", L.join("goods_gems", bits))
goods_gems()

SACK = M("sack", "#c8b088"); SACK_D = M("sack*0.8", "#a08c6c")
SPICE = [M("spice_red", "#c8402a"), M("spice_gold", "#e0a830"), M("spice_brown", "#8a5a30")]; BOWL = M("bowl", "#9a5a3a"); CHILLI = M("chilli", "#d02818")
def goods_spice():
    bits = []
    for i in range(3):
        x = -0.85 + i * 0.6
        bits.append(ring_loft("sack", x, 0.05, [(0.98, 0.2), (1.12, 0.25), (1.32, 0.24), (1.42, 0.2)], SACK, sides=8, top=False, bottom=True))
        bits.append(ring_loft("lip", x, 0.05, [(1.38, 0.24), (1.46, 0.25), (1.47, 0.22)], SACK_D, sides=8, top=False))
        bits.append(ring_loft("mound", x, 0.05, [(1.38, 0.21), (1.47, 0.16), (1.53, 0.06), (1.545, 0.0)], SPICE[i], sides=8, top=False))
    for i in range(3):
        x = 0.95 + (i % 2) * 0.22; z = -0.3 + i * 0.22
        bits.append(ring_loft("bowl", x, z, [(0.98, 0.07), (1.04, 0.11), (1.08, 0.12)], BOWL, sides=8, top=False, bottom=True))
        bits.append(ring_loft("heap", x, z, [(1.04, 0.11), (1.1, 0.07), (1.13, 0.0)], SPICE[(i + 1) % 3], sides=8, top=False))
    for k in range(7):   # a string of chillies drying from the front beam
        x = -1.0 + k * 0.33
        bits.append(tube("chilli", [(x, 2.4, 0.52), (x + 0.01, 2.28, 0.53), (x + 0.03, 2.2, 0.53)], [0.022, 0.018, 0.003], CHILLI, sides=5))
    return keep("goods_spice", L.join("goods_spice", bits))
goods_spice()

# ====================================================================== chests (practice chest, strongbox): front at +z
CWOOD = M("wood", "#8a6a3a"); CWOOD_D = M("wood*0.8", "#6e552e"); BAND = M("band", "#3d3f44"); INSIDE = M("inside", "#1e1a16")
def chest():
    w, d, h = 1.0, 0.62, 0.48
    bits = []
    for k in range(4):   # planks
        bits.append(ubox("plank", (0, 0.06 + k * 0.12, 0), (w, 0.115, d), CWOOD if k % 2 else CWOOD_D))
    bits.append(ubox("inside", (0, h - 0.005, 0), (w - 0.08, 0.012, d - 0.08), INSIDE))
    for sx in (-0.32, 0.32):
        bits.append(ubox("band", (sx, h / 2, 0), (0.07, h + 0.01, d + 0.02), BAND))
    for sx in (-1, 1):
        for sz in (-1, 1): bits.append(ubox("corner", (sx * (w / 2 - 0.02), h / 2, sz * (d / 2 - 0.02)), (0.07, h + 0.015, 0.07), BAND))
    bits.append(ubox("plate", (0, h - 0.1, d / 2 + 0.012), (0.14, 0.16, 0.02), BAND))
    bits.append(ubox("hasp", (0, h - 0.1, d / 2 + 0.024), (0.05, 0.07, 0.012), GOLD))
    # the lid, flung open: a half barrel hinged at the back top edge
    n = 6; rad = d / 2
    pts = [(math.cos(math.pi * i / n) * rad, math.sin(math.pi * i / n) * rad * 0.8) for i in range(n + 1)]
    th = math.radians(108)   # swung up and over towards the back
    rings = []
    for x in (-w / 2, w / 2):
        rr = []
        for zz, yy in pts:
            lz, ly = zz + rad, yy   # from the hinge
            rr.append(U(x, h + lz * math.sin(th) + ly * math.cos(th), -d / 2 + lz * math.cos(th) - ly * math.sin(th)))
        rings.append(rr)
    lidob = L.loft("lid", rings, [CWOOD, CWOOD_D], True, True, face_mat=lambda i, j, c: 1 if j == n else 0)
    bits.append(lidob)
    return keep("chest", L.join("chest", bits), facet_shade(0.8, 1.06, 0.06))
chest()

def chest_loot():
    bits = [ico("heap", (0, 0.44, 0.02), (0.42, 0.14, 0.24), GOLD, sub=2, amp=0.2, seed=4, floor=-0.1)]
    for k in range(7):
        a = k * 0.9
        x, z = math.cos(a) * 0.3 + 0.1, 0.45 + math.sin(a) * 0.12 + k * 0.03
        bits.append(ring_loft("coin", x, z, [(0.0, 0.045), (0.015, 0.045)], GOLD, sides=8, top=True))
    bits.append(cut_gem("ruby", (-0.18, 0.6, 0.05), 0.07, GEMS[2]))
    bits.append(cut_gem("gem", (0.2, 0.58, -0.05), 0.06, M("diamond", "#e8f4ff")))
    return keep("chest_loot", L.join("chest_loot", bits))
chest_loot()

# ====================================================================== hunter: animals face +z, standing at the origin
BLACK = M("black", "#141414"); WHITE = M("white", "#f4f0ea")

def legs(bits, pts, r, mat):
    for a, b in pts: bits.append(tube("leg", [a, b], [r, r * 0.8], mat, sides=4))

def songbird():
    BR = M("bird_brown", "#8a5a3a"); BR_D = M("bird_brown*0.75", "#684430"); BREAST = M("bird_breast", "#d0602a"); BEAK = M("beak", "#e0b040")
    body = ball("body", (0, 0.22, 0), (0.15, 0.14, 0.21), BR, seg=10, rings=6)
    L.zone_where(body, BREAST, lambda c, n: n.y > 0.25 and n.z < 0.3)
    bits = [body, ball("head", (0, 0.39, 0.17), (0.1, 0.1, 0.1), BR_D, seg=8, rings=5)]
    bits.append(tube("beak", [(0, 0.39, 0.25), (0, 0.38, 0.33)], [0.03, 0.002], BEAK, sides=4))
    for sx in (-1, 1):
        bits.append(ball("eye", (sx * 0.065, 0.41, 0.22), (0.016, 0.016, 0.016), BLACK, seg=4, rings=3))
        bits.append(ball("wing", (sx * 0.13, 0.25, -0.03), (0.04, 0.09, 0.17), BR_D, seg=6, rings=4))
    sh = Sheet().add([(Vector((-0.04, 0.23, -0.17)), Vector((0.04, 0.23, -0.17)), Vector((0.07, 0.3, -0.42))),
                      (Vector((-0.04, 0.23, -0.17)), Vector((0.07, 0.3, -0.42)), Vector((-0.07, 0.3, -0.42)))], BR_D)
    bits.append(sh.obj("tail"))
    legs(bits, [((sx * 0.05, 0.1, 0.0), (sx * 0.05, 0.0, 0.03)) for sx in (-1, 1)], 0.012, BEAK)
    return keep("songbird", L.join("songbird", bits))
songbird()

def grouse():
    BR = M("grouse", "#7a5a3a"); MOT = M("grouse_mottle", "#4a3422"); COMB = M("comb", "#d02a20")
    body = ball("body", (0, 0.24, 0), (0.19, 0.17, 0.26), BR, seg=10, rings=6)
    L.zone_where(body, MOT, lambda c, n: noise.noise(c * 14) > 0.15)
    bits = [body, ball("head", (0, 0.42, 0.2), (0.09, 0.1, 0.1), BR, seg=8, rings=5)]
    bits.append(tube("beak", [(0, 0.41, 0.28), (0, 0.39, 0.33)], [0.025, 0.004], BLACK, sides=4))
    for sx in (-1, 1):
        bits.append(ball("eye", (sx * 0.06, 0.44, 0.25), (0.014, 0.014, 0.014), BLACK, seg=4, rings=3))
        bits.append(ball("comb", (sx * 0.05, 0.47, 0.23), (0.02, 0.012, 0.035), COMB, seg=4, rings=3))
    sh = Sheet()
    for k in range(5):   # a short fan of tail feathers
        a = math.radians(-40 + k * 20)
        sh.add(leaf((0, 0.26, -0.2), 180 + math.degrees(a), 25, 0.16, 0.035, droop=5, segs=1, base_w=0.4), MOT)
    bits.append(sh.obj("tail"))
    legs(bits, [((sx * 0.06, 0.1, 0.02), (sx * 0.06, 0.0, 0.05)) for sx in (-1, 1)], 0.014, M("grouse_leg", "#c8b8a0"))
    return keep("grouse", L.join("grouse", bits))
grouse()

def rabbit():
    FUR = M("rabbit", "#9a8a78"); INNER = M("ear_inner", "#e0b8b0")
    bits = [ball("body", (0, 0.25, -0.02), (0.24, 0.23, 0.32), FUR, seg=10, rings=6),
            ball("haunch", (0, 0.2, -0.12), (0.27, 0.19, 0.22), FUR, seg=8, rings=5),
            ball("head", (0, 0.46, 0.24), (0.14, 0.14, 0.16), FUR, seg=8, rings=6),
            ball("tail", (0, 0.27, -0.34), (0.08, 0.08, 0.08), WHITE, seg=6, rings=4)]
    for sx in (-1, 1):
        ear = tube("ear", [(sx * 0.05, 0.56, 0.2), (sx * 0.08, 0.72, 0.14), (sx * 0.1, 0.86, 0.1)], [(0.03, 0.05), (0.035, 0.06), (0.01, 0.02)], FUR, sides=6)
        L.zone_where(ear, INNER, lambda c, n: n.y > 0.4)
        bits.append(ear)
        bits.append(ball("eye", (sx * 0.1, 0.5, 0.33), (0.022, 0.024, 0.022), BLACK, seg=5, rings=3))
        bits.append(ball("paw", (sx * 0.08, 0.04, 0.2), (0.04, 0.04, 0.08), FUR, seg=5, rings=3))
        bits.append(ball("foot", (sx * 0.14, 0.05, -0.12), (0.05, 0.05, 0.14), FUR, seg=5, rings=3))
    bits.append(ball("nose", (0, 0.45, 0.4), (0.02, 0.016, 0.015), INNER, seg=4, rings=3))
    return keep("rabbit", L.join("rabbit", bits))
rabbit()

def beast(name, s, body_c, belly_c, legs_c, tail_len, tip_c, tufts, spotted, ruff=False, hy=0.43, leg_r=0.055, ear_h=1.0, bulk=1.0):
    BODY = M(name, body_c); BELLY = M(name + "_belly", belly_c); LEGS = M(name + "_legs", legs_c); TIP = M(name + "_tip", tip_c); SPOT = M(name + "_spot", "#3a2a1e")
    dy = hy - 0.43   # everything above the legs moves down with the body
    def Y(v): return (v + dy) * s
    body = ball("body", (0, Y(0.43), 0), (0.22 * s * bulk, 0.19 * s * bulk, 0.44 * s), BODY, seg=10, rings=7)
    L.zone_where(body, BELLY, lambda c, n: n.z < -0.55)
    if spotted: L.zone_where(body, SPOT, lambda c, n: n.z > -0.3 and noise.noise(c * (9 / s) + Vector((2, 1, 0))) > 0.3)
    bits = [body]
    bits.append(ball("chest", (0, Y(0.42), 0.32 * s), (0.17 * s, 0.17 * s, 0.16 * s), BELLY, seg=8, rings=5))
    head = ball("head", (0, Y(0.62), 0.47 * s), (0.15 * s, 0.14 * s, 0.15 * s), BODY, seg=8, rings=6)
    bits.append(head)
    bits.append(tube("snout", [(0, Y(0.58), 0.55 * s), (0, Y(0.56), 0.7 * s)], [(0.085 * s, 0.06 * s), (0.035 * s, 0.03 * s)], BELLY, sides=6))
    bits.append(ball("nose", (0, Y(0.57), 0.71 * s), (0.025 * s, 0.022 * s, 0.02 * s), BLACK, seg=4, rings=3))
    if ruff:
        for sx in (-1, 1): bits.append(ball("ruff", (sx * 0.11 * s, Y(0.56), 0.47 * s), (0.07 * s, 0.1 * s, 0.07 * s), BELLY, seg=5, rings=4))
    for sx in (-1, 1):
        bits.append(ball("eye", (sx * 0.075 * s, Y(0.67), 0.6 * s), (0.02 * s, 0.022 * s, 0.018 * s), BLACK, seg=4, rings=3))
        ear = tube("ear", [(sx * 0.08 * s, Y(0.72), 0.44 * s), (sx * 0.1 * s, Y(0.72 + 0.12 * ear_h), 0.43 * s), (sx * 0.11 * s, Y(0.72 + 0.18 * ear_h), 0.42 * s)],
                   [(0.06 * s, 0.025 * s), (0.035 * s, 0.015 * s), (0.004, 0.004)], BODY, sides=4)
        bits.append(ear)
        if tufts: bits.append(tube("tuft", [(sx * 0.11 * s, Y(0.72 + 0.18 * ear_h), 0.42 * s), (sx * 0.115 * s, Y(0.8 + 0.18 * ear_h), 0.41 * s)], [0.012 * s, 0.002], BLACK, sides=3))
        for fz, bz in ((0.26, 0.3), (-0.28, -0.3)):
            bits.append(tube("leg", [(sx * 0.11 * s, Y(0.4), fz * s), (sx * 0.1 * s, Y(0.4) * 0.45, bz * s), (sx * 0.1 * s, 0.03 * s, (bz + 0.03) * s)], [leg_r * s, leg_r * 0.75 * s, leg_r * 0.65 * s], LEGS, sides=5))
    t0 = Vector((0, Y(0.47), -0.42 * s))
    up = 0.35 if tail_len > 0.3 else 0.6
    tail = [tuple(t0), tuple(t0 + Vector((0, tail_len * 0.25 * s, -tail_len * 0.45 * s))), tuple(t0 + Vector((0, tail_len * up * 0.4 * s, -tail_len * 0.85 * s))), tuple(t0 + Vector((0, tail_len * up * 0.55 * s, -tail_len * 1.05 * s)))]
    rad = [0.05 * s, 0.09 * s if tail_len > 0.3 else 0.05 * s, 0.08 * s if tail_len > 0.3 else 0.045 * s, 0.01]
    tl = tube("tail", tail, rad, BODY, sides=6)
    L.zone_where(tl, TIP, lambda c, n: c.y < -(0.42 + tail_len * 0.78) * s)
    bits.append(tl)
    return keep(name, L.join(name, bits))
beast("fox", 0.95, "#d0702a", "#f0e8dc", "#2a1a10", 0.55, "#f4f0ea", False, False, hy=0.38, leg_r=0.05)
beast("lynx", 1.1, "#b08a5a", "#efe4d0", "#8a6a48", 0.16, "#141414", True, True, ruff=True, hy=0.34, leg_r=0.075, ear_h=0.6, bulk=1.2)

def salamander():
    RED = M("salamander", "#d04a2a"); SPOTS = M("salamander_spot", "#f0c030")
    pts = [(math.sin(i * 0.8) * 0.06, 0.08, 0.5 - i * 0.14) for i in range(9)]
    rad = [(0.07, 0.05), (0.1, 0.07), (0.11, 0.075), (0.1, 0.07), (0.08, 0.055), (0.06, 0.04), (0.04, 0.03), (0.025, 0.02), (0.005, 0.005)]
    body = tube("body", pts, rad, RED, sides=7)
    L.zone_where(body, SPOTS, lambda c, n: n.z > 0 and noise.noise(c * 11 + Vector((7, 0, 3))) > 0.25)
    bits = [body]
    for sx in (-1, 1):
        bits.append(ball("eye", (sx * 0.06, 0.12, 0.48), (0.02, 0.02, 0.02), BLACK, seg=4, rings=3))
        for z in (0.34, 0.0):
            bits.append(tube("leg", [(sx * 0.07, 0.08, z), (sx * 0.17, 0.06, z + 0.03), (sx * 0.2, 0.01, z + 0.07)], [0.03, 0.025, 0.02], RED, sides=4))
    return keep("salamander", L.join("salamander", bits))
salamander()

# ---------------------------------------------------------------------- trap scenery
GRASS = M("grass", "#5a8a3a"); EARTH = M("earth", "#7a5a3a"); HOLE = M("hole", "#141210"); ROOT_C = M("root", "#4a3020")
STONE = M("stone", "#8a8a86"); SNOW = M("snow", "#f0f4f8"); TWIG = M("twig", "#6a5a3a"); CORD = M("cord", "#d8c8a0"); SEED = M("seed", "#d8b860")
HEATHER = M("heather", "#8a5a8a"); TUSSOCK = M("tussock", "#4a7430"); BLACKROCK = M("blackrock", "#2a2420")

def grassy(ob, cut=0.35):
    """Upward facets grass, the rest bare earth."""
    L.set_zone(ob, EARTH)
    L.zone_where(ob, GRASS, lambda c, n: n.z > cut)
    return ob

def snare(bent):
    bits = []
    if bent:
        pts = []
        for i in range(6):
            t = i / 5 * 2.2
            pts.append((-0.5 + math.sin(t * 0.5) * 0.6, math.sin(t) * 0.9, 0))
        bits.append(tube("sapling", pts, [0.035, 0.03, 0.025, 0.02, 0.016, 0.012], TWIG, sides=5))
        tip = Vector(pts[-1])
        bits.append(tube("cord", [tuple(tip), (0.25, 0.56, 0)], 0.006, CORD, sides=3))
        bits.append(tube("noose", [(0.25 + math.cos(a) * 0.1, 0.2, math.sin(a) * 0.1) for a in (k * TAU / 8 for k in range(9))], 0.006, CORD, sides=3, cap=False))
        bits.append(tube("drop", [(0.25, 0.56, 0), (0.25, 0.2, 0.1)], 0.005, CORD, sides=3))
        bits.append(tube("peg", [(0.05, -0.02, 0.15), (0.06, 0.22, 0.16)], 0.018, TWIG, sides=4))
    else:
        bits.append(tube("sapling", [(-0.5, 0, 0), (-0.5, 0.6, 0.02), (-0.49, 1.2, 0)], [0.035, 0.025, 0.012], TWIG, sides=5))
        bits.append(tube("cord", [(-0.49, 1.15, 0), (-0.47, 0.85, 0.03), (-0.46, 0.8, 0.04)], 0.006, CORD, sides=3))
    sh = Sheet()
    for k in range(3): sh.add(leaf((-0.49 + (0.53 if bent else 0) * (1 if bent else 0), 1.2 if not bent else 0.72, 0), k * 120, 30, 0.12, 0.04, droop=40, segs=1), GRASS)
    bits.append(sh.obj("leaves"))
    bits.append(ico("stone", (0.25, 0.04, 0), (0.3, 0.08, 0.25), STONE, sub=1, amp=0.15, seed=2))
    for i in range(6): bits.append(ball("seed", (0.25 + math.cos(i) * 0.13, 0.11, math.sin(i) * 0.1), (0.02, 0.012, 0.015), SEED, seg=4, rings=3))
    return keep("snare_bent" if bent else "snare_up", L.join("snare", bits), facet_shade(0.8, 1.06, 0.06))
snare(True); snare(False)

def grouse_run():
    bits = []
    rnd = random.Random(5)
    sh = Sheet()
    for i in range(7):   # tussocks of grass and heather either side of a trodden run
        x = -1.1 + i * 0.37; z = (0.45 if i % 2 else -0.45) + rnd.uniform(-0.08, 0.08)
        for k in range(6):
            sh.add(leaf((x + rnd.uniform(-0.05, 0.05), 0, z + rnd.uniform(-0.05, 0.05)), k * 60 + rnd.uniform(-15, 15), 62, 0.36 + rnd.random() * 0.12, 0.065, droop=60, segs=2, fold=0.25), TUSSOCK)
        for k in range(2):
            a2 = k * 3.1 + i
            hx, hz = x + math.cos(a2) * 0.08, z + math.sin(a2) * 0.08
            bits.append(tube("sprig", [(hx, 0, hz), (hx, 0.3, hz)], 0.008, TWIG, sides=3, cap=False))
            bits.append(ball("bloom", (hx, 0.3, hz), (0.035, 0.06, 0.035), HEATHER, seg=4, rings=3))
    bits.append(sh.obj("grass"))
    for x in (-0.6, 0.6):   # a pair of little snares across the run
        bits.append(tube("peg", [(x, -0.02, -0.18), (x, 0.26, -0.18)], 0.016, TWIG, sides=4))
        bits.append(tube("noose", [(x + math.cos(a) * 0.08 * 0.3, 0.16 + math.sin(a) * 0.08, -0.1 + math.cos(a) * 0.08) for a in (k * TAU / 8 for k in range(9))], 0.005, CORD, sides=3, cap=False))
        bits.append(tube("tie", [(x, 0.24, -0.18), (x, 0.24, -0.08)], 0.005, CORD, sides=3))
    return keep("grouse_run", L.join("grouse_run", bits), facet_shade(0.8, 1.06, 0.1))
grouse_run()

def burrow():
    mound = grassy(ico("mound", (0, -0.02, 0), (1.0, 0.4, 0.8), GRASS, sub=2, amp=0.15, seed=7, floor=-0.05))
    bits = [mound]
    for t in (0.4, 1.9):
        cx, cz = math.cos(t) * 0.72, math.sin(t) * 0.56
        out = Vector((math.cos(t), 0, math.sin(t)))
        bits.append(ball("hole", (cx, 0.13, cz), (0.16, 0.13, 0.16), HOLE, seg=8, rings=5))
        bits.append(ico("spoil", (cx + out.x * 0.28, 0.0, cz + out.z * 0.28), (0.24, 0.08, 0.18), EARTH, sub=1, amp=0.2, seed=int(t * 10)))
    return keep("burrow", L.join("burrow", bits), facet_shade(0.8, 1.06, 0.08))
burrow()

def box_trap():
    bits = []
    for sx in (-1, 1):
        for k in range(4): bits.append(ubox("slat", (sx * 0.18, 0.04 + k * 0.08, 0), (0.03, 0.05, 0.5), TIMBER))
    for k in range(4): bits.append(ubox("top", (-0.15 + k * 0.1, 0.32, 0), (0.07, 0.03, 0.5), TIMBER_D))
    bits.append(ubox("back", (0, 0.16, -0.24), (0.36, 0.32, 0.03), TIMBER))
    bits.append(ubox("door", (0, 0.36, 0.33), (0.34, 0.3, 0.03), TIMBER_D))
    bits.append(tube("prop", [(0.0, 0.0, 0.4), (0.0, 0.5, 0.33)], 0.014, TWIG, sides=4))
    return keep("box_trap", L.join("box_trap", bits))
box_trap()

def den():
    bank = grassy(ico("bank", (0, 0, -0.4), (1.4, 0.8, 1.0), EARTH, sub=2, amp=0.18, seed=3, floor=-0.05), cut=0.55)
    bits = [bank, ball("mouth", (0, 0.24, 0.45), (0.36, 0.3, 0.2), HOLE, seg=10, rings=6)]
    for i in range(4):
        x = -0.5 + i * 0.33
        bits.append(tube("root", [(x - 0.12, 0.75, 0.2), (x, 0.58, 0.52), (x + 0.1, 0.3, 0.6), (x + 0.12, 0.02, 0.62)], [0.045, 0.035, 0.025, 0.015], ROOT_C, sides=4))
    bits.append(ico("spill", (0.1, 0.0, 0.85), (0.45, 0.07, 0.28), EARTH, sub=1, amp=0.2, seed=9))
    return keep("den", L.join("den", bits), facet_shade(0.8, 1.06, 0.08))
den()

def rock_shelter():
    bits = []
    for k, (p, r) in enumerate(((( -0.6, 0.25, -0.2), (0.75, 0.7, 0.65)), ((0.5, 0.25, -0.3), (0.75, 0.7, 0.65)), ((0, 0.5, -0.5), (0.8, 0.65, 0.65)))):
        b = ico("rock", p, r, STONE, sub=2, amp=0.2, seed=k + 11, floor=-0.35)
        L.zone_where(b, SNOW, lambda c, n: n.z > 0.5)
        bits.append(b)
    bits.append(ball("gap", (0, 0.25, 0.2), (0.3, 0.28, 0.1), HOLE, seg=8, rings=5))
    return keep("rock_shelter", L.join("rock_shelter", bits), facet_shade(0.78, 1.08, 0.12))
rock_shelter()

def lava_ring():
    bits = [ico("rock", (math.cos(i * 0.7) * 0.95, 0.05, math.sin(i * 0.7) * 0.8), (0.3, 0.22, 0.26), BLACKROCK, sub=1, amp=0.25, seed=i) for i in range(9)]
    return keep("lava_ring", L.join("lava_ring", bits), facet_shade(0.78, 1.1, 0.15))
lava_ring()

# ====================================================================== export
os.makedirs(OUT, exist_ok=True)
for name, (ob, shade) in parts.items():
    n = L.export_part(ob, os.path.join(OUT, name + ".bytes"), shade)
    print(f"  {name:20} {n}")
print("PARTS", len(parts))
bpy.ops.wm.save_as_mainfile(filepath=BLEND)
