"""
RealmBound trees, stumps, bushes, boulders, crystals and the smithing and cooking stations. Modelled in Blender,
exported for Props (Game/World/Props.cs), which appends them into the merged scenery and node meshes.

Run (does not touch any Blender you have open):
  blender -b --factory-startup --python Tools/Blender/nature.py

Writes Assets/RealmBound/Resources/Models/Nature/<part>.bytes. Everything is written in Unity's axes (x right,
y up, z forward) and turned into Blender's by U(). Each piece is the size the procedural one was at scale 1, so
colliders, ore bars and where people stand to work don't move.

Colour zones: "bark", "leaf" and "leaf2" (a second leaf colour) take the tree's colours; "stone" is recoloured per
vertex by the rock's own veins; "gem" takes the crystal's colour; the stations keep their own.
Crowns and rocks are flat-shaded facets: they read as carved shapes, not soft blobs.
"""
import bpy, bmesh, math, os, sys, random
from mathutils import Vector, Matrix, noise

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import rb_lib as L

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(ROOT, "Assets", "RealmBound", "Resources", "Models", "Nature")
BLEND = os.path.join(HERE, "nature.blend")
TAU = math.tau

L.reset()

BARK = L.mat("bark", "#6b4a2f")
BARK_D = L.mat("bark*0.75", "#50382a")
LEAF = L.mat("leaf", "#4f8f3a")
LEAF_D = L.mat("leaf*0.82", "#41752f")
LEAF2 = L.mat("leaf2", "#e0913a")
WOOD = L.mat("wood", "#c9a473")
WOOD_D = L.mat("wood*0.78", "#9d805a")
STONE = L.mat("stone", "#8d8a84")
GEM = L.mat("gem", "#45d08a")
GEM_L = L.mat("gem*1.35", "#5ef0b0")
IRON = L.mat("iron", "#3d3f44")
IRON_L = L.mat("iron_edge", "#6a6e76")
FSTONE = L.mat("hearth", "#6b6863")
FSTONE_D = L.mat("hearth*0.8", "#565350")
FIRE = L.mat("fire", "#ff7a1f")
EMBER = L.mat("ember", "#ffc04a")
SOOT = L.mat("soot", "#2a2828")
TIMBER = L.mat("timber", "#5b4636")
POT = L.mat("pot", "#2e2e2e")

parts = {}

def keep(name, ob, shade=None):
    ob.name = name
    parts[name] = (ob, shade if shade is not None else L.top_light(0.8, 1.08))
    return ob

def U(x, y, z): return Vector((x, z, y))

def tube(name, pts, radii, mat, sides=7, cap=True):
    return L.tube_along(name, [tuple(U(*p)) for p in pts], radii, [mat], sides=sides, cap=cap)

def ico(name, c, r, mat, sub=2, amp=0.22, seed=0, flat=True, floor=None):
    """A lumpy faceted ball at Unity c with Unity radii r: an icosphere pushed in and out by noise."""
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=1.0)
    off = Vector((seed * 3.17, seed * 1.71, seed * 0.93))
    for v in bm.verts:
        d = v.co.copy()
        k = 1 + amp * noise.noise(d * 1.6 + off)
        p = d * k
        if floor is not None: p.z = max(p.z, floor)
        v.co = U(c[0] + p.x * r[0], c[1] + p.z * r[1], c[2] + p.y * r[2])
    for f in bm.faces: f.material_index = 0
    return L.new_obj(name, bm, [mat], smooth=not flat)

def facet_shade(lo=0.74, hi=1.1, jitter=0.1, seed=1):
    """Tops lighter than undersides, each facet a touch different, lower leaves a little darker."""
    def s(co, n):
        h = math.sin(co.x * 12.9898 + co.y * 78.233 + co.z * 37.719 + seed) * 43758.5453
        h = h - math.floor(h)
        return (lo + (hi - lo) * (n.z * 0.5 + 0.5)) * (1 - jitter * 0.5 + jitter * h)
    return s

# ------------------------------------------------------------------ trunks and branches
def trunk(name, h, r0, r1, mat=BARK, lean=(0.0, 0.0), sides=6, flare=1.5, roots=3, seed=0):
    rnd = random.Random(seed)
    pts, radii = [], []
    n = 4
    for i in range(n + 1):
        t = i / n
        x = lean[0] * t * t + 0.03 * math.sin(t * 5 + seed)
        z = lean[1] * t * t + 0.03 * math.cos(t * 4 + seed)
        pts.append((x, -0.05 + t * (h + 0.05), z))
        r = r0 + (r1 - r0) * t
        if t < 0.2: r *= 1 + (flare - 1) * (1 - t / 0.2) ** 2
        radii.append(r)
    bits = [tube(name, pts, radii, mat, sides=sides, cap=True)]
    for k in range(roots):
        a = k * TAU / roots + rnd.random() * 0.6
        c, s = math.cos(a), math.sin(a)
        bits.append(tube("root", [(c * r0 * 0.4, 0.35 * r0 / 0.3 * 0.3, s * r0 * 0.4), (c * r0 * 1.2, 0.08, s * r0 * 1.2), (c * r0 * 2.1, -0.04, s * r0 * 2.1)],
                         [r0 * 0.5, r0 * 0.32, r0 * 0.08], mat, sides=4))
    return bits, pts

def branch(name, a, b, r0, r1, mat=BARK, bend=0.2, sides=4):
    a, b = Vector(a), Vector(b)
    m = a.lerp(b, 0.5) + Vector((0, bend, 0))
    return tube(name, [tuple(a), tuple(m), tuple(b)], [r0, (r0 + r1) / 2, r1], mat, sides=sides)

def lumps(prefix, specs, mat, seed, sub=None, amp=0.24):
    """Crown lumps: the big ones (radius 1.3 and up) finer than the small ones, to keep forests cheap."""
    return [ico(prefix, c, r, mat, sub=sub or (2 if max(r) >= 1.3 else 1), amp=amp, seed=seed + i) for i, (c, r) in enumerate(specs)]

# ------------------------------------------------------------------ trees
def tree_normal(v):
    rnd = random.Random(10 + v)
    lean = ((rnd.random() - 0.5) * 0.4, (rnd.random() - 0.5) * 0.4)
    bits, pts = trunk("trunk", 2.9, 0.3, 0.17, lean=lean, seed=v)
    top = Vector(pts[-1])
    for k in range(2):
        a = k * 2.8 + v
        bits.append(branch("br", (top.x * 0.6, 2.0 + k * 0.3, top.z * 0.6), (math.cos(a) * 1.0 + top.x, 3.0 + k * 0.2, math.sin(a) * 1.0 + top.z), 0.12, 0.05))
    cx, cz = top.x, top.z
    specs = [((cx, 3.45, cz), (1.55, 1.35, 1.55))]
    for k in range(4):
        a = k * TAU / 4 + v * 0.8 + rnd.random() * 0.5
        rr = 0.95 + rnd.random() * 0.25
        specs.append(((cx + math.cos(a) * 1.05, 3.1 + rnd.random() * 0.9, cz + math.sin(a) * 1.05), (rr, rr * 0.85, rr)))
    specs.append(((cx + 0.3, 4.45, cz - 0.1), (0.9, 0.75, 0.9)))
    bits += lumps("crown", specs, LEAF, 20 + v * 9)
    return keep(f"tree_normal_{v}", L.join("t", bits), facet_shade(seed=v))

def tree_oak(v):
    rnd = random.Random(30 + v)
    bits, pts = trunk("trunk", 2.5, 0.55, 0.4, flare=1.6, roots=4, sides=7, seed=v + 3)
    specs = [((0, 3.95, 0), (2.3, 1.05, 2.3))]
    for k in range(3):
        a = k * 2.1 + rnd.random() * 0.5 + v
        end = (math.cos(a) * 1.7, 3.4, math.sin(a) * 1.7)
        bits.append(branch("limb", (0, 2.2, 0), end, 0.26, 0.12, bend=0.25, sides=5))
    for k in range(5):
        a = k * TAU / 5 + rnd.random() * 0.4 + v * 0.5
        rr = 1.15 + rnd.random() * 0.12
        specs.append(((math.cos(a) * 2.05, 3.55 + rnd.random() * 0.5, math.sin(a) * 2.05), (rr, rr * 0.7, rr)))
    specs.append(((0.3, 4.75, -0.2), (1.4, 0.75, 1.4)))
    bits += lumps("crown", specs, LEAF, 40 + v * 7)
    return keep(f"tree_oak_{v}", L.join("t", bits), facet_shade(0.7, 1.08, seed=v + 2))

def tree_willow(v):
    rnd = random.Random(50 + v)
    lean = (0.35 * (1 if v else -1), 0.15)
    bits, pts = trunk("trunk", 3.4, 0.38, 0.24, lean=lean, seed=v + 5)
    top = Vector(pts[-1])
    bits += lumps("crown", [((top.x, 4.15, top.z), (2.3, 1.15, 2.3)), ((top.x + 0.4, 4.8, top.z - 0.2), (1.4, 0.8, 1.4))], LEAF, 60 + v)
    n = 11
    for k in range(n):
        a = k * TAU / n + rnd.random() * 0.2
        c, s = math.cos(a), math.sin(a)
        r0 = 1.9 + rnd.random() * 0.3
        bottom = 0.9 + rnd.random() * 0.8
        pts_ = [(top.x + c * r0, 3.9, top.z + s * r0), (top.x + c * (r0 + 0.35), 3.2, top.z + s * (r0 + 0.35)),
                (top.x + c * (r0 + 0.45), (3.2 + bottom) / 2, top.z + s * (r0 + 0.45)), (top.x + c * (r0 + 0.5), bottom, top.z + s * (r0 + 0.5))]
        bits.append(tube("frond", pts_, [(0.38, 0.1), (0.36, 0.09), (0.3, 0.08), (0.08, 0.03)], LEAF_D if k % 2 else LEAF, sides=3))
    return keep(f"tree_willow_{v}", L.join("t", bits), facet_shade(0.74, 1.08, seed=v + 4))

def tree_maple(v):
    rnd = random.Random(70 + v)
    bits, pts = trunk("trunk", 3.3, 0.33, 0.2, mat=BARK, lean=(0.2 - 0.4 * v, 0.1), seed=v + 7)
    top = Vector(pts[-1])
    for k in range(3):
        a = k * 2.2 + v
        bits.append(branch("br", (top.x * 0.7, 2.6, top.z * 0.7), (top.x + math.cos(a) * 1.1, 3.9 + k * 0.3, top.z + math.sin(a) * 1.1), 0.13, 0.05))
    specs, mats = [], []
    for k in range(6):
        a = k * TAU / 6 + rnd.random() * 0.4
        y = 3.8 + (k % 3) * 0.75
        rr = 1.0 + rnd.random() * 0.35 - (k % 3) * 0.12
        specs.append(((top.x + math.cos(a) * 1.0, y, top.z + math.sin(a) * 1.0), (rr, rr * 0.85, rr)))
    specs.append(((top.x, 5.6, top.z), (0.95, 0.85, 0.95)))
    for i, sp in enumerate(specs):
        bits.append(ico("crown", sp[0], sp[1], LEAF if i % 2 == 0 else LEAF2, sub=1, seed=80 + v * 11 + i))
    return keep(f"tree_maple_{v}", L.join("t", bits), facet_shade(seed=v + 6))

def tree_elder(v):
    rnd = random.Random(90 + v)
    bits, pts = trunk("trunk", 4.6, 0.55, 0.28, flare=1.8, roots=5, lean=(0.15, -0.2 + 0.4 * v), seed=v + 9)
    top = Vector(pts[-1])
    for i in range(4):
        y = 4.0 + i * 1.05
        w = 2.5 - i * 0.45
        off = ((rnd.random() - 0.5) * 0.6, (rnd.random() - 0.5) * 0.6)
        bits.append(branch("br", (top.x * (0.5 + i * 0.1), y - 0.6, top.z * (0.5 + i * 0.1)), (top.x + off[0] + w * 0.6, y, top.z + off[1]), 0.12, 0.05))
        bits.append(ico("tier", (top.x + off[0], y, top.z + off[1]), (w, 0.55, w), LEAF, sub=2 if i < 2 else 1, amp=0.18, seed=100 + v * 5 + i))
    return keep(f"tree_elder_{v}", L.join("t", bits), facet_shade(0.7, 1.08, seed=v + 8))

def tree_spiritbark(v):
    rnd = random.Random(110 + v)
    bits, pts = trunk("trunk", 4.9, 0.42, 0.2, mat=BARK, lean=(-0.25 + 0.5 * v, 0.2), seed=v + 11)
    for k in range(4):   # dark bands round the pale bark
        t = 0.15 + k * 0.2
        p = Vector(pts[int(t * 4)])
        r = 0.42 + (0.2 - 0.42) * t
        bits.append(L.loft("band", [L.ring(10, r * 1.03, r * 1.03, cx=p.x, cy=p.z, z=p.y + h) for h in (0.0, 0.05)], [BARK_D], False, False))
    top = Vector(pts[-1])
    for k in range(3):
        a = k * 2.1 + v
        bits.append(branch("br", (top.x * 0.8, 3.9, top.z * 0.8), (top.x + math.cos(a) * 1.2, 5.0 + k * 0.4, top.z + math.sin(a) * 1.2), 0.1, 0.04))
    for i in range(5):
        a = i * TAU / 5 + rnd.random() * 0.5
        rr = 1.25 - (i % 2) * 0.25
        c = (top.x + math.cos(a) * 0.9, 4.9 + (i % 3) * 0.6, top.z + math.sin(a) * 0.9)
        bits.append(ico("crown", c, (rr, rr * 0.9, rr), LEAF if i % 2 == 0 else LEAF2, sub=1, seed=120 + v * 7 + i, amp=0.28))
    bits.append(ico("crown", (top.x, 6.3, top.z), (0.9, 0.8, 0.9), LEAF2, sub=1, seed=130 + v))
    return keep(f"tree_spiritbark_{v}", L.join("t", bits), facet_shade(0.78, 1.12, seed=v + 10))

def pine_tier(name, y, r, h, n, seed, mat=LEAF):
    rnd = random.Random(seed)
    bottom = []
    for j in range(n):
        a = j * TAU / n + rnd.random() * 0.1
        rr = r * (1.0 if j % 2 == 0 else 0.78)
        bottom.append(U(math.cos(a) * rr, y - (0.12 * r if j % 2 == 0 else 0.0), math.sin(a) * rr))
    inner = [U(math.cos(j * TAU / n) * r * 0.45, y + 0.12 * h, math.sin(j * TAU / n) * r * 0.45) for j in range(n)]
    bm = bmesh.new()
    vb = [bm.verts.new(p) for p in bottom]
    tip = bm.verts.new(U(0, y + h, 0))
    under = bm.verts.new(U(0, y + 0.1 * h, 0))
    for j in range(n):
        bm.faces.new((vb[j], vb[(j + 1) % n], tip))
        bm.faces.new((vb[(j + 1) % n], vb[j], under))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return L.new_obj(name, bm, [mat], smooth=False)

def tree_pine(v):
    bits, pts = trunk("trunk", 2.0, 0.27, 0.12, mat=BARK, roots=3, seed=v + 13)
    tiers = 4 + v
    for i in range(tiers):
        t = i / (tiers - 1)
        bits.append(pine_tier("tier", 1.05 + t * 3.4, 2.0 - t * 1.35, 1.55 - t * 0.35, 10, 140 + v * 9 + i))
    return keep(f"tree_pine_{v}", L.join("t", bits), facet_shade(0.72, 1.06, seed=v + 12))

def tree_dead(v):
    rnd = random.Random(150 + v)
    bits, pts = trunk("trunk", 3.6, 0.3, 0.07, lean=(0.3 - 0.6 * v, 0.2), roots=4, seed=v + 15, sides=7)
    for k in range(4 + v):
        t = 0.45 + k * 0.12
        p = Vector(pts[min(4, int(t * 4))])
        a = k * 2.3 + rnd.random() + v
        L_ = 1.4 - k * 0.15
        end = (p.x + math.cos(a) * L_, p.y + 0.6 + rnd.random() * 0.5, p.z + math.sin(a) * L_)
        bits.append(branch("br", tuple(p), end, 0.1 - k * 0.01, 0.02, bend=0.15))
        e = Vector(end)
        bits.append(branch("twig", tuple(e.lerp(Vector(p), 0.35)), (e.x + math.cos(a + 1) * 0.5, e.y + 0.45, e.z + math.sin(a + 1) * 0.5), 0.04, 0.01, sides=4))
    return keep(f"tree_dead_{v}", L.join("t", bits), L.top_light(0.78, 1.05))

for v in range(2):
    tree_normal(v); tree_oak(v); tree_willow(v); tree_maple(v); tree_elder(v); tree_spiritbark(v); tree_pine(v); tree_dead(v)

# ------------------------------------------------------------------ stump: radius 1, height 1 (Props scales it per tree)
def stump():
    n = 14
    rings = []
    for k, (h, r) in enumerate([(-0.05, 1.25), (0.15, 1.08), (0.5, 1.0), (0.92, 0.98)]):
        rings.append([U(math.cos(j * TAU / n) * r * (1 + 0.06 * math.sin(j * 3.0 + k)), h, math.sin(j * TAU / n) * r * (1 + 0.06 * math.sin(j * 3.0 + k))) for j in range(n)])
    side = L.loft("side", rings, [BARK], cap_top=False, cap_bottom=False)
    # the cut: a jagged top, higher on one side where the tree tore as it fell
    top = []
    for j in range(n):
        a = j * TAU / n
        h = 0.95 + 0.06 * max(0.0, math.cos(a)) + (0.14 if j in (0, 1) else 0.0)
        top.append(U(math.cos(a) * 0.97, h, math.sin(a) * 0.97))
    bm = bmesh.new()
    vt = [bm.verts.new(p) for p in top]
    cv = bm.verts.new(U(0, 0.98, 0))
    for j in range(n): bm.faces.new((vt[j], vt[(j + 1) % n], cv))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    cut = L.new_obj("cut", bm, [WOOD], smooth=False)
    rim = L.loft("rim", [rings[-1], top], [BARK], False, False)
    rings_ = [L.loft("ring", [[U(math.cos(j * TAU / 12) * r, 1.0 + k * 0.002, math.sin(j * TAU / 12) * r) for j in range(12)],
                              [U(math.cos(j * TAU / 12) * (r - 0.05), 1.0 + k * 0.002, math.sin(j * TAU / 12) * (r - 0.05)) for j in range(12)]], [WOOD_D], False, False)
              for k, r in enumerate((0.7, 0.42, 0.18))]
    roots = []
    for k in range(5):
        a = k * TAU / 5 + 0.3
        c, s = math.cos(a), math.sin(a)
        roots.append(tube("root", [(c * 0.6, 0.45, s * 0.6), (c * 1.25, 0.12, s * 1.25), (c * 1.8, -0.06, s * 1.8)], [0.4, 0.28, 0.06], BARK, sides=6))
    return keep("stump", L.join("stump", [side, cut, rim] + rings_ + roots), L.top_light(0.75, 1.08))
stump()

# ------------------------------------------------------------------ bushes
def bush(v):
    rnd = random.Random(170 + v)
    specs = [((0, 0.42, 0), (0.85, 0.55, 0.8))]
    for k in range(4):
        a = k * TAU / 4 + rnd.random() * 0.6
        specs.append(((math.cos(a) * 0.5, 0.3 + rnd.random() * 0.2, math.sin(a) * 0.5), (0.5, 0.4, 0.5)))
    bits = lumps("bush", specs, LEAF, 180 + v * 5, sub=1, amp=0.25)
    for k in range(5 if v else 0):   # berries
        a = k * 1.3
        bits.append(ico("berry", (math.cos(a) * 0.6, 0.45 + 0.15 * math.sin(k), math.sin(a) * 0.6), (0.07, 0.07, 0.07), LEAF2, sub=1, amp=0.0, seed=k))
    for o in bits: L.zone_where(o, LEAF_D, lambda c, n: c.z < 0.3) if o.data.materials[0] == LEAF else None
    return keep(f"bush_{v}", L.join("bush", bits), facet_shade(0.72, 1.08, seed=v + 20))
bush(0); bush(1)

# ------------------------------------------------------------------ boulders: unit radius, base at the centre's -1
def boulder(name, v, sub):
    ob = ico("boulder", (0, 0, 0), (1, 1, 1), STONE, sub=sub, amp=0.2, seed=200 + v * 13, floor=-0.62)
    # flat cleavage planes so it reads as rock, not a potato
    rnd = random.Random(210 + v)
    planes = []
    for k in range(7):
        th, ph = k * TAU / 7 + rnd.random() * 0.5, rnd.uniform(-0.1, 1.0)
        n_ = Vector((math.cos(th) * math.cos(ph), math.sin(th) * math.cos(ph), math.sin(ph)))
        planes.append((n_, rnd.uniform(0.66, 0.82)))
    for vtx in ob.data.vertices:
        for n_, d in planes:
            k = vtx.co.dot(n_)
            if k > d: vtx.co -= n_ * (k - d)
    ob.data.update()
    return keep(f"{name}_{v}", ob, facet_shade(0.78, 1.08, jitter=0.12, seed=v + 30))
for v in range(3): boulder("boulder", v, 2); boulder("ore_boulder", v, 3)   # scenery rocks are many: 80 facets; ore rocks 320 for their veins

# ------------------------------------------------------------------ crystal: a six-sided point, base radius 1, height 1
def crystal():
    n = 6
    bm = bmesh.new()
    lo = [bm.verts.new(U(math.cos(j * TAU / n), -0.05, math.sin(j * TAU / n))) for j in range(n)]
    hi = [bm.verts.new(U(math.cos(j * TAU / n) * 0.92, 0.72, math.sin(j * TAU / n) * 0.92)) for j in range(n)]
    tip = bm.verts.new(U(0.08, 1.0, 0.0))
    for j in range(n):
        f = bm.faces.new((lo[j], lo[(j + 1) % n], hi[(j + 1) % n], hi[j])); f.material_index = 0
        f = bm.faces.new((hi[j], hi[(j + 1) % n], tip)); f.material_index = 1
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return keep("crystal", L.new_obj("crystal", bm, [GEM, GEM_L], smooth=False), facet_shade(0.8, 1.15, jitter=0.15))
crystal()

# ------------------------------------------------------------------ stations (same footprint as before: anvil top at 1.0 along x, horn at +x;
# furnace 2 x 2.2 x 1.8 with its mouth at +z; range 1.8 x 1.2 x 1.1 with its fire at +z)
def ubox(name, c, size, mat, bevel=0.0):
    """A box at Unity c with Unity size (x, y, z)."""
    return L.box(name, tuple(U(*c)), (size[0], size[2], size[1]), [mat], bevel=bevel)

def log_block(r, h):
    rings = [L.ring(12, r * k, r * k, z=z, shape=lambda a: 1 + 0.04 * math.sin(a * 5)) for z, k in ((0.0, 1.12), (0.08, 1.02), (h * 0.6, 0.98), (h, 1.0))]
    return L.loft("block", rings, [TIMBER], cap_top=True, cap_bottom=False)

def anvil():
    block = log_block(0.36, 0.6)
    top = L.loft("blocktop", [L.ring(12, 0.34, 0.34, z=0.6), L.ring(12, 0.34, 0.34, z=0.602)], [WOOD], False, True)
    bands = [L.loft("band", [L.ring(12, 0.375, 0.375, z=h), L.ring(12, 0.375, 0.375, z=h + 0.05)], [IRON], False, False) for h in (0.12, 0.45)]
    body = [ubox("foot", (0, 0.67, 0), (0.62, 0.14, 0.42), IRON, 0.02),
            ubox("waist", (0, 0.79, 0), (0.34, 0.12, 0.22), IRON, 0.02),
            ubox("face", (-0.06, 0.92, 0), (0.92, 0.16, 0.34), IRON, 0.025),
            ubox("top", (-0.06, 1.002, 0), (0.88, 0.008, 0.3), IRON_L),
            ubox("heel", (-0.6, 0.93, 0), (0.22, 0.12, 0.26), IRON, 0.02),
            ubox("hardy", (-0.55, 1.004, 0), (0.06, 0.006, 0.06), SOOT)]
    horn = tube("horn", [(0.38, 0.92, 0), (0.55, 0.93, 0), (0.72, 0.95, 0), (0.86, 0.985, 0)], [(0.15, 0.17), (0.12, 0.13), (0.07, 0.07), (0.015, 0.015)], IRON, sides=8)
    tongs = tube("tongs", [(-0.3, 1.02, 0.1), (0.05, 1.02, 0.13), (0.25, 1.025, 0.11)], 0.012, IRON_L, sides=4)
    hammer = [tube("haft", [(-0.2, 0.62, 0.36), (0.25, 0.62, 0.36)], 0.018, TIMBER, sides=5), ubox("hhead", (0.27, 0.64, 0.36), (0.06, 0.08, 0.13), IRON)]
    return keep("anvil", L.join("anvil", [block, top] + bands + body + [horn, tongs] + hammer))
anvil()

def stones_wall(x0, x1, y0, y1, rows, depth=0.12, seed=0, hole=None):
    """Rough stone blocks laid in courses on a wall in the x-y plane at z = 0; hole(x, y) leaves a gap."""
    rnd = random.Random(seed)
    out = []
    h = (y1 - y0) / rows
    for r in range(rows):
        x = x0 - (h * 0.6 if r % 2 else 0)
        while x < x1:
            w = h * (1.2 + rnd.random() * 0.7)
            a, b = max(x, x0), min(x + w, x1)
            y = y0 + (r + 0.5) * h
            if b - a > 0.08 and not (hole and hole((a + b) / 2, y)):
                out.append(ubox("st", ((a + b) / 2, y, 0), (b - a - 0.03, h - 0.03, depth), FSTONE if rnd.random() < 0.6 else FSTONE_D))
            x += w
    return out

def place(objs, rot, loc):
    for o in objs: L.transform(o, rot=(0, 0, rot)); L.transform(o, loc=tuple(U(*loc)))
    return objs

def furnace():
    core = ubox("core", (0, 1.05, 0), (1.88, 2.1, 1.68), FSTONE_D)
    arch_hole = lambda x, y: abs(x) < 0.5 and y < 1.25 + 0.15 * (1 - (x / 0.5) ** 2)
    walls = place(stones_wall(-1.0, 1.0, 0.0, 2.2, 7, depth=0.1, seed=1, hole=arch_hole), 0, (0, 0, 0.86))
    walls += [ubox("corner", (sx * 0.96, 1.1, sz * 0.86), (0.16, 2.2, 0.16), FSTONE) for sx in (-1, 1) for sz in (-1, 1)]
    # an arched mouth: soot-black inside, the fire glowing at the back and coals on the floor of it
    inside = ubox("inside", (0, 0.8, 0.82), (0.98, 0.95, 0.06), SOOT)
    fire = ubox("fire", (0, 0.66, 0.84), (0.8, 0.42, 0.04), FIRE)
    flame = [tube("flame", [(x, 0.5, 0.86), (x + 0.03, 0.7, 0.86), (x, 0.95, 0.86)], [0.09, 0.07, 0.005], EMBER, sides=5) for x in (-0.22, 0.0, 0.2)]
    coals = [L.blob("coal", tuple(U(-0.32 + k * 0.13, 0.48, 0.88)), (0.065, 0.06, 0.05), [EMBER if k % 2 else FIRE], seg=6, rings=4) for k in range(6)]
    arch = tube("arch", [(-0.55, 0.4, 0.93), (-0.55, 1.05, 0.93), (-0.36, 1.33, 0.93), (0, 1.44, 0.93), (0.36, 1.33, 0.93), (0.55, 1.05, 0.93), (0.55, 0.4, 0.93)], 0.09, FSTONE, sides=6)
    sill = ubox("sill", (0, 0.42, 0.98), (1.2, 0.1, 0.3), FSTONE, 0.02)
    chim = L.loft("chimney", [L.ring(10, r, r, cx=0, cy=-0.2, z=z) for z, r in ((2.1, 0.62), (2.5, 0.55), (3.5, 0.44), (3.6, 0.5), (3.85, 0.5))], [FSTONE_D], False, True)
    soot = L.loft("soot", [L.ring(10, 0.4, 0.4, cx=0, cy=-0.2, z=z) for z in (3.86, 3.87)], [SOOT], False, True)
    bellows = [ubox("bellows", (1.25, 0.55, 0.25), (0.34, 0.14, 0.6), TIMBER, 0.03), tube("nozzle", [(1.25, 0.55, 0.55), (1.1, 0.6, 0.75)], [0.05, 0.03], IRON, sides=5)]
    return keep("furnace", L.join("furnace", [core] + walls + [inside, fire, arch, sill, chim, soot] + flame + coals + bellows), facet_shade(0.78, 1.08, jitter=0.12))
furnace()

def range_():
    core = ubox("core", (0, 0.56, 0), (1.7, 1.1, 1.0), FSTONE_D)
    hole = lambda x, y: abs(x) < 0.48 and y < 0.82
    walls = place(stones_wall(-0.9, 0.9, 0.0, 1.14, 4, depth=0.1, seed=11, hole=hole), 0, (0, 0, 0.52))
    walls += [ubox("corner", (sx * 0.87, 0.57, sz * 0.52), (0.12, 1.14, 0.12), FSTONE) for sx in (-1, 1) for sz in (-1, 1)]
    top = ubox("top", (0, 1.18, 0), (1.86, 0.08, 1.16), IRON, 0.02)
    inside = ubox("inside", (0, 0.42, 0.48), (0.9, 0.8, 0.06), SOOT)
    fire = ubox("fire", (0, 0.34, 0.5), (0.74, 0.3, 0.04), FIRE)
    logs = [tube("log", [(-0.32, 0.16 + k * 0.08, 0.56 - k * 0.05), (0.32, 0.16 + k * 0.08, 0.56 - k * 0.05)], 0.065, TIMBER, sides=6) for k in range(2)]
    flame = [tube("flame", [(x, 0.2, 0.58), (x + 0.03, 0.4, 0.58), (x, 0.6, 0.58)], [0.07, 0.05, 0.004], EMBER, sides=5) for x in (-0.15, 0.1)]
    pot = L.loft("pot", [L.ring(12, r, r, cx=-0.35, cy=0.1, z=z) for z, r in ((1.22, 0.2), (1.3, 0.29), (1.48, 0.3), (1.58, 0.26), (1.61, 0.28))], [POT], False, False)
    stew = L.loft("stew", [L.ring(12, 0.25, 0.25, cx=-0.35, cy=0.1, z=z) for z in (1.55, 1.552)], [EMBER], False, True)
    pan = L.loft("pan", [L.ring(12, r, r, cx=0.35, cy=0.15, z=z) for z, r in ((1.22, 0.2), (1.27, 0.24), (1.3, 0.24))], [POT], False, True)
    handle = tube("handle", [(0.59, 1.28, 0.15), (0.95, 1.3, 0.15)], 0.025, POT, sides=4)
    flue = L.loft("flue", [L.ring(8, 0.17, 0.17, cx=0.55, cy=-0.3, z=z) for z in (1.2, 3.0)], [SOOT], False, True)
    return keep("range", L.join("range", [core] + walls + [top, inside, fire, pot, stew, pan, handle, flue] + logs + flame), facet_shade(0.78, 1.08, jitter=0.12))
range_()

# ------------------------------------------------------------------ fish: length 1 along +z, nose forward (GatherArt scales them)
FBODY = L.mat("body", "#5a7a8a")
FBELLY = L.mat("belly", "#d0d8e0")
FFIN = L.mat("fin", "#3a5a6a")
FSPOT = L.mat("spot", "#2a3a40")
FEYE = L.mat("eye", "#141414")

def fin_sheet(name, pts, mat, thick=0.008):
    bm = bmesh.new()
    vs = [bm.verts.new(U(*p)) for p in pts]
    bm.faces.new(vs)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    ob = L.new_obj(name, bm, [mat], smooth=False)
    L.solidify(ob, thick)
    return ob

def fish():
    n = 12
    secs = [(-0.42, 0.02, 0.04), (-0.3, 0.06, 0.1), (-0.1, 0.11, 0.18), (0.12, 0.13, 0.2), (0.3, 0.11, 0.16), (0.44, 0.06, 0.09), (0.5, 0.015, 0.02)]
    rings = [[U(math.cos(j * TAU / n) * rx, math.sin(j * TAU / n) * ry, z) for j in range(n)] for z, rx, ry in secs]
    body = L.loft("body", rings, [FBODY, FBELLY, FSPOT], True, True,
                  face_mat=lambda i, j, c: 1 if (j >= 0 and math.sin((j + 0.5) * TAU / n) < -0.35) else (2 if noise.noise(c * 9 + Vector((3, 1, 2))) > 0.3 else 0))
    L.subdivide(body, 1)
    tail = fin_sheet("tail", [(0, 0, -0.38), (0, 0.24, -0.66), (0, 0.06, -0.56), (0, -0.06, -0.56), (0, -0.24, -0.66)], FFIN)
    dorsal = fin_sheet("dorsal", [(0, 0.16, 0.16), (0, 0.32, -0.04), (0, 0.15, -0.22)], FFIN)
    anal = fin_sheet("anal", [(0, -0.15, -0.1), (0, -0.24, -0.24), (0, -0.1, -0.3)], FFIN)
    bits = [body, tail, dorsal, anal]
    for sx in (-1, 1):
        bits.append(fin_sheet("pec", [(sx * 0.11, -0.06, 0.18), (sx * 0.24, -0.15, 0.03), (sx * 0.12, -0.09, 0.02)], FFIN))
        bits.append(L.blob("eye", tuple(U(sx * 0.085, 0.05, 0.33)), (0.028, 0.028, 0.028), [FEYE], seg=8, rings=5))
        bits.append(tube("gill", [(sx * 0.12, 0.1, 0.24), (sx * 0.135, 0.0, 0.22), (sx * 0.12, -0.1, 0.24)], 0.008, FBODY, sides=4))
    bits.append(tube("mouth", [(-0.03, -0.01, 0.49), (0, -0.015, 0.5), (0.03, -0.01, 0.49)], 0.008, FEYE, sides=4))
    return keep("fish", L.join("fish", bits), L.top_light(0.78, 1.1))
fish()

def eel():
    n = 9
    rings = []
    for k in range(14):
        t = k / 13
        z = 0.5 - t * 1.0
        x = math.sin(t * 7) * 0.06
        r = 0.07 * (1 - 0.75 * t ** 1.5) * (0.6 if k == 0 else 1)
        rings.append([U(x + math.cos(j * TAU / n) * r, math.sin(j * TAU / n) * r * 1.1, z) for j in range(n)])
    rings.reverse()
    body = L.loft("eel", rings, [FBODY, FBELLY], True, True, face_mat=lambda i, j, c: 1 if (j >= 0 and math.sin((j + 0.5) * TAU / n) < -0.4) else 0)
    L.subdivide(body, 1)
    eyes = [L.blob("eye", tuple(U(sx * 0.05, 0.03, 0.46)), (0.018, 0.018, 0.018), [L.mat("eye_yellow", "#e0e060")], seg=6, rings=4) for sx in (-1, 1)]
    return keep("eel", L.join("eel", [body] + eyes), L.top_light(0.78, 1.1))
eel()

# ------------------------------------------------------------------ export
os.makedirs(OUT, exist_ok=True)
for name, (ob, shade) in parts.items():
    n = L.export_part(ob, os.path.join(OUT, name + ".bytes"), shade)
    print(f"  {name:20} {n}")
print("PARTS", len(parts))
bpy.ops.wm.save_as_mainfile(filepath=BLEND)
