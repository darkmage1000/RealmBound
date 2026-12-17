"""
RealmBound wisps, dig sites, agility courses and delve entrances. Modelled in Blender, exported for GatherArt and
Props (Game/World), which append them into node meshes.

Run (does not touch any Blender you have open):
  blender -b --factory-startup --python Tools/Blender/sites.py

Writes Assets/RealmBound/Resources/Models/Sites/<part>.bytes, in Unity's axes (x right, y up, z forward) turned into
Blender's by U(). Each piece keeps the footprint the procedural one had.

Colour zones the game sets: wisps "core"/"wisp"/"husk" (the wisp's colour); courses "rock" and "flag" (the course's
colour); delve entrances "stone" (the delve's colour); dig finds "find" (the site's colour). Everything else keeps
the colour it is given here.
"""
import bpy, bmesh, math, os, sys, random
from mathutils import Vector, noise

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import rb_lib as L

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(ROOT, "Assets", "RealmBound", "Resources", "Models", "Sites")
BLEND = os.path.join(HERE, "sites.blend")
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

def ubox(name, c, size, mat, rot=None):
    ob = L.box(name, (0, 0, 0), (size[0], size[2], size[1]), [mat])
    if rot: L.transform(ob, rot=(rot[0], rot[2], rot[1]))
    L.transform(ob, loc=tuple(U(*c)))
    return ob

def rough(name, c, size, mat, seed=0, amp=0.08):
    """A rough-hewn stone block: a box whose corners are knocked about a little."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=1, use_grid_fill=True)
    rnd = random.Random(seed)
    for v in bm.verts:
        p = v.co.copy()
        k = 1 + amp * (rnd.random() - 0.5) * 2
        v.co = U(c[0] + p.x * size[0] * k, c[1] + p.z * size[1] * (1 + amp * (rnd.random() - 0.5)), c[2] + p.y * size[2] * k)
    return L.new_obj(name, bm, [mat], smooth=False)

def ring_loft(name, cx, cz, prof, mat, sides=8, top=True, bottom=False, mats=None, face_mat=None, shape=None):
    rings = [L.ring(sides, r, r, cx=cx, cy=cz, z=y, shape=shape) for y, r in prof]
    return L.loft(name, rings, mats or [mat], top, bottom, face_mat=face_mat, smooth=False)

def facet_shade(lo=0.76, hi=1.08, jitter=0.1, seed=1):
    def s(co, n):
        h = math.sin(co.x * 12.9898 + co.y * 78.233 + co.z * 37.719 + seed) * 43758.5453
        h -= math.floor(h)
        return (lo + (hi - lo) * (n.z * 0.5 + 0.5)) * (1 - jitter * 0.5 + jitter * h)
    return s

def turn(objs, yaw, at):
    for o in objs: L.transform(o, rot=(0, 0, yaw)); L.transform(o, loc=tuple(U(*at)))
    return objs

def zone_up(ob, m, cut=0.45): L.zone_where(ob, m, lambda c, n: n.z > cut); return ob

# ====================================================================== wisps (centre 1.4 m up; the game makes them glow)
CORE = M("core", "#f4f4ff"); WISP = M("wisp", "#c0c8ff"); HUSK = M("husk", "#8a8a90")
C0 = (0, 1.4, 0)

def tail(name, start, d, length, r0, curl, mat, sides=5):
    p = Vector(start); pts, radii = [], []
    d = Vector(d).normalized()
    for i in range(5):
        t = i / 4
        pts.append(tuple(p)); radii.append(r0 * (1 - t) + 0.004)
        d = (d + Vector(curl) * 0.35).normalized()
        p = p + d * (length / 4)
    return tube(name, pts, radii, mat, sides=sides)

def pale_wisp():
    bits = [ico("puff", C0, (0.36, 0.34, 0.36), CORE, sub=2, amp=0.18, seed=1),
            ico("puff", (0.2, 1.56, 0.02), (0.24, 0.22, 0.24), WISP, sub=1, amp=0.2, seed=2),
            ico("puff", (-0.18, 1.26, 0.1), (0.22, 0.2, 0.22), WISP, sub=1, amp=0.2, seed=3)]
    for k in range(3):
        a = k * TAU / 3
        bits.append(tail("tail", (math.cos(a) * 0.25, 1.3, math.sin(a) * 0.25), (math.cos(a), -0.35, math.sin(a)), 0.55, 0.07, (-math.sin(a), 0.45, math.cos(a)), WISP))
    return keep("pale_wisp", L.join("pale_wisp", bits))
pale_wisp()

def flickering_wisp():
    rings = []
    for i, (y, r) in enumerate(((1.1, 0.05), (1.2, 0.26), (1.36, 0.32), (1.55, 0.26), (1.75, 0.15), (1.95, 0.06), (2.12, 0.0))):
        sway = 0.05 * math.sin(i * 1.3)
        rings.append(L.ring(9, r, r, cx=sway, cy=0, z=y, shape=lambda a, i=i: 1 + 0.18 * math.sin(a * 3 + i)))
    rings = [[U(p.x, p.z, p.y) for p in rr] for rr in rings]
    flame = L.loft("flame", rings, [WISP], True, True, smooth=False)
    bits = [flame, ico("core", (0, 1.32, 0), (0.2, 0.22, 0.2), CORE, sub=1, amp=0.1)]
    for k in range(5):
        a = k * TAU / 5 + 0.3
        bits.append(tail("tongue", (math.cos(a) * 0.2, 1.45, math.sin(a) * 0.2), (math.cos(a) * 0.6, 1, math.sin(a) * 0.6), 0.42, 0.06, (0, 1, 0), WISP))
    return keep("flickering_wisp", L.join("flickering_wisp", bits))
flickering_wisp()

def torus(name, c, R, r, tilt, mat, seg=20, sides=5, flat=1.0):
    rings = []
    for i in range(seg + 1):
        a = i * TAU / seg
        rings.append(Vector((math.cos(a) * R, 0, math.sin(a) * R)))
    pts = [tuple(p) for p in rings]
    ob = tube(name, pts, [(r, r * flat)] * len(pts), mat, sides=sides, cap=False)
    L.transform(ob, rot=(tilt[0], tilt[2], tilt[1])); L.transform(ob, loc=tuple(U(*c)))
    return ob

def glowing_wisp():
    bits = [ico("orb", C0, (0.34, 0.34, 0.34), CORE, sub=2, amp=0.05),
            torus("ring", C0, 0.6, 0.05, (18, 0, 12), WISP, flat=0.35),
            torus("ring2", C0, 0.47, 0.025, (18, 0, 12), WISP, flat=0.5),
            torus("band", C0, 0.36, 0.02, (-50, 30, 0), CORE)]
    return keep("glowing_wisp", L.join("glowing_wisp", bits))
glowing_wisp()

def radiant_wisp():
    bits = [ico("sun", C0, (0.34, 0.34, 0.34), CORE, sub=2, amp=0.08)]
    golden = math.pi * (3 - math.sqrt(5))
    for k in range(14):
        y = 1 - (k + 0.5) / 14 * 2; r = math.sqrt(1 - y * y); a = golden * k
        d = Vector((math.cos(a) * r, y, math.sin(a) * r))
        ln = 0.62 if k % 2 else 0.45
        base = Vector(C0) + d * 0.3
        bits.append(tube("ray", [tuple(base), tuple(base + d * (ln - 0.3))], [0.075 if k % 2 else 0.06, 0.004], WISP, sides=4))
    return keep("radiant_wisp", L.join("radiant_wisp", bits))
radiant_wisp()

def star(name, c, long, short, depth, rot, mat):
    """A four-pointed star with depth: points out on its face, raised to a ridge front and back."""
    bm = bmesh.new()
    outline = []
    for i in range(8):
        a = i * TAU / 8 + TAU / 4
        r = long if i % 2 == 0 else short
        outline.append(bm.verts.new((math.cos(a) * r, 0, math.sin(a) * r)))
    front = bm.verts.new((0, depth, 0)); back = bm.verts.new((0, -depth, 0))
    for i in range(8):
        a, b = outline[i], outline[(i + 1) % 8]
        bm.faces.new((a, b, front)); bm.faces.new((b, a, back))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    ob = L.new_obj(name, bm, [mat], smooth=False)
    L.transform(ob, rot=rot); L.transform(ob, loc=tuple(U(*c)))
    return ob

def starlit_wisp():
    bits = [star("star", C0, 0.68, 0.14, 0.14, (0, 0, 0), WISP),
            star("star2", C0, 0.42, 0.1, 0.1, (0, 0, 90), CORE),
            star("star3", C0, 0.3, 0.08, 0.08, (90, 45, 0), CORE),
            ico("heart", C0, (0.14, 0.14, 0.14), CORE, sub=1, amp=0.05)]
    return keep("starlit_wisp", L.join("starlit_wisp", bits))
starlit_wisp()

def wisp_husk():
    shell = ico("shell", C0, (0.22, 0.2, 0.22), HUSK, sub=1, amp=0.3, seed=5)
    L.delete_faces(shell, lambda c: not (c.z > 1.4 + 0.12 and c.x > 0.05))   # a piece broken out of it
    bits = [shell, ico("in", C0, (0.13, 0.13, 0.13), M("husk*0.7", "#606066"), sub=1, amp=0.2, seed=6)]
    for k in range(3):
        a = k * 2.2
        bits.append(ico("flake", (math.cos(a) * 0.35, 0.05, math.sin(a) * 0.3), (0.08, 0.03, 0.07), HUSK, sub=1, amp=0.3, seed=k))
    return keep("wisp_husk", L.join("wisp_husk", bits))
wisp_husk()

# ====================================================================== dig sites (trench in front at +z, ruin behind)
EARTH = M("earth", "#7d6244"); EARTH_D = M("earth*0.6", "#4b3a28"); PIT = M("pit", "#3e2e1e"); TIMBER = M("timber", "#7a5a3a")
STRING = M("string", "#e8dcc0"); IRON = M("iron", "#9aa0a8"); GRASS = M("grass", "#5a8a3a"); STONE = M("stone", "#8a8a86")
BLACK = M("black", "#141414"); GOLD = M("gold", "#e0b040"); BONE = M("bone", "#e8e0c8"); FIND = M("find", "#a08040")

def dig_trench():
    bits = [ubox("floor", (0, 0.015, 0.3), (2.0, 0.03, 1.5), PIT)]
    rnd = random.Random(2)
    for i in range(8):   # dug earth thrown up along the sides
        t = i / 7
        for sx in (-1, 1):
            bits.append(ico("rim", (sx * 1.1, 0.0, -0.4 + t * 1.4), (0.18, 0.1 + rnd.random() * 0.04, 0.2), EARTH, sub=1, amp=0.25, seed=i * 2 + sx))
    for sx in (-1, 1):
        for z in (-0.45, 1.05): bits.append(tube("peg", [(sx * 1.0, 0, z), (sx * 1.0, 0.5, z)], [0.025, 0.018], TIMBER, sides=4))
    for z in (-0.45, 1.05): bits.append(tube("line", [(-1.0, 0.45, z), (1.0, 0.45, z)], 0.006, STRING, sides=3, cap=False))
    for sx in (-1, 1): bits.append(tube("line", [(sx * 1.0, 0.45, -0.45), (sx * 1.0, 0.45, 1.05)], 0.006, STRING, sides=3, cap=False))
    heap = ico("heap", (1.75, 0.0, 0.9), (0.62, 0.45, 0.55), EARTH, sub=2, amp=0.2, seed=4, floor=-0.05)
    L.zone_where(heap, EARTH_D, lambda c, n: n.z < 0.2)
    bits.append(heap)
    bits += turn([tube("haft", [(0, 0, 0), (0, 0.95, 0)], 0.022, TIMBER, sides=5), ubox("grip", (0, 0.97, 0), (0.16, 0.04, 0.04), TIMBER),
                  ubox("blade", (0, -0.08, 0), (0.2, 0.26, 0.025), IRON)], 0, (0, 0, 0))
    spade = L.join("spade", bits[-3:]); del bits[-3:]
    L.transform(spade, rot=(0, -20, 0)); L.transform(spade, loc=tuple(U(1.6, 0.35, 0.9)))
    bits.append(spade)
    bits.append(ring_loft("bucket", -1.45, 1.0, [(0, 0.13), (0.26, 0.16)], M("bucket", "#8a6a40"), sides=8, top=False, bottom=True))
    bits.append(ring_loft("sieve", -1.5, 0.45, [(0.02, 0.24), (0.1, 0.24)], TIMBER, sides=10, top=False, bottom=False))
    bits.append(ring_loft("mesh", -1.5, 0.45, [(0.04, 0.23), (0.041, 0.23)], M("mesh", "#c8b890"), sides=10, top=True, bottom=False))
    return keep("dig_trench", L.join("dig_trench", bits), facet_shade(0.8, 1.06, 0.1))
dig_trench()

def ruin_barrow():
    mound = ico("barrow", (0, -0.05, -1.6), (2.2, 1.15, 1.3), EARTH, sub=2, amp=0.1, seed=8)
    zone_up(mound, GRASS, 0.3)
    bits = [mound]
    for k, x in enumerate((-0.42, 0.42)): bits.append(rough("upright", (x, 0.5, -0.4), (0.12, 0.5, 0.12), STONE, seed=k))
    bits.append(rough("cap", (0, 1.06, -0.42), (0.62, 0.11, 0.18), STONE, seed=3))
    bits.append(ubox("dark", (0, 0.45, -0.5), (0.62, 0.9, 0.05), BLACK))
    return keep("ruin_barrow", L.join("ruin_barrow", bits), facet_shade(0.78, 1.08, 0.1))
ruin_barrow()

def ruin_bandit():
    W = M("crate", "#6a4a2a"); W2 = M("crate_lid", "#7a5a32"); SACK = M("sack", "#a08a60")
    bits = [ubox("chest", (-0.5, 0.18, 0.4), (0.6, 0.36, 0.4), W), ubox("inside", (-0.5, 0.355, 0.4), (0.54, 0.01, 0.34), BLACK)]
    bits.append(ubox("lid", (-0.5, 0.5, 0.17), (0.62, 0.06, 0.42), W2, rot=(-55, 0, 0)))
    for k, p in enumerate(((-1.5, -0.3), (-1.35, 0.3), (-1.75, 0.05))):
        s = ico("sack", (p[0], 0.28, p[1]), (0.28, 0.3, 0.25), SACK, sub=1, amp=0.15, seed=k, floor=-0.85)
        bits.append(s); bits.append(ring_loft("tie", p[0], p[1], [(0.52, 0.08), (0.6, 0.05), (0.66, 0.09)], SACK, sides=6))
    # a broken cart wheel leaning on a fallen beam, and the beams of the waystation's frame
    rim = torus("rim", (1.0, 0.55, -1.0), 0.5, 0.045, (90, 25, 0), TIMBER, seg=12, sides=4)
    spokes = [tube("spoke", [(1.0, 0.55, -1.0), (1.0 + math.cos(a) * 0.46 * math.cos(math.radians(25)), 0.55 + math.sin(a) * 0.46, -1.0 - math.cos(a) * 0.46 * math.sin(math.radians(25)))], 0.025, TIMBER, sides=4) for a in (k * TAU / 6 for k in range(5))]
    bits += [rim] + spokes
    bits.append(ubox("beam", (0.2, 0.12, -1.3), (2.4, 0.18, 0.18), TIMBER, rot=(0, 8, 6)))
    bits.append(ubox("post", (-1.0, 0.75, -1.4), (0.18, 1.5, 0.18), TIMBER, rot=(0, 0, 12)))
    bits.append(ubox("post2", (1.6, 0.4, -1.5), (0.18, 0.8, 0.18), TIMBER, rot=(0, 0, -5)))
    return keep("ruin_bandit", L.join("ruin_bandit", bits), facet_shade(0.8, 1.06, 0.08))
ruin_bandit()

def ruin_stones():
    SS = M("standing", "#8a8aa0"); GLYPH = M("glyph", "#b0c8ff")
    bits = []
    for k, x in enumerate((-0.7, 0.7)):
        st = ring_loft("stone", 0, 0, [(0, 0.3), (0.9, 0.27), (1.7, 0.2), (1.95, 0.05)], SS, sides=5, top=True, shape=lambda a: 1 + 0.15 * math.sin(a * 2 + k))
        L.transform(st, loc=(0, 0, 0)); L.transform(st, rot=(0, x * -6 * 1.0, 0)); L.transform(st, loc=tuple(U(x, 0, -0.9)))
        bits.append(st)
        for i in range(4):
            bits.append(ubox("glyph", (x + (i % 2 - 0.5) * 0.16, 0.55 + i * 0.3, -0.9 + 0.26), (0.11, 0.05, 0.01), GLYPH))
            bits.append(ubox("glyph", (x + (i % 2 - 0.5) * 0.14, 0.62 + i * 0.3, -0.9 + 0.26), (0.03, 0.12, 0.01), GLYPH))
    fallen = ring_loft("fallen", 0, 0, [(0, 0.26), (1.5, 0.2), (1.7, 0.05)], SS, sides=5, top=True, bottom=True)
    L.transform(fallen, rot=(0, 90, 20)); L.transform(fallen, loc=tuple(U(-0.6, 0.2, -1.6)))
    bits += [fallen, rough("slab", (0, 0.12, -0.9), (0.5, 0.12, 0.2), SS, seed=2)]
    return keep("ruin_stones", L.join("ruin_stones", bits), facet_shade(0.78, 1.08, 0.08))
ruin_stones()

def arch(name, cx, cy, cz, w, h, depth, mat, n=7, thick=0.22, seed=0):
    """A round arch of wedge stones springing at height cy - w/2 above the posts."""
    out = []
    r0, r1 = w / 2, w / 2 + thick
    for i in range(n):
        a0, a1 = math.pi * i / n, math.pi * (i + 1) / n
        bm = bmesh.new()
        vs = []
        for a in (a0, a1):
            for r in (r0, r1):
                for zz in (-depth / 2, depth / 2):
                    vs.append(bm.verts.new(U(cx + math.cos(a) * r, cy + math.sin(a) * r, cz + zz)))
        bmesh.ops.convex_hull(bm, input=vs)
        out.append(L.new_obj(name, bm, [mat], smooth=False))
    return out

def ruin_delver():
    DS = M("delver_stone", "#37474f"); DS2 = M("delver_dark", "#2a3438"); STEP = M("step", "#4a5a62")
    bits = [rough("post", (sx * 0.75, 0.6, -1.1), (0.2, 0.6, 0.3), DS, seed=k) for k, sx in enumerate((-1, 1))]
    bits += arch("arch", 0, 1.2, -1.1, 1.3, 1.2, 0.6, DS2, n=7, thick=0.24)
    bits.append(ubox("way", (0, 0.66, -1.3), (1.2, 1.32, 0.2), BLACK))
    bits.append(ring_loft("dark", 0, -1.3, [(1.2, 0.6), (1.2001, 0.6)], BLACK, sides=10, top=True))
    for i in range(4): bits.append(ubox("step", (0, 0.28 - i * 0.07, -0.42 - i * 0.2), (1.1, 0.06, 0.2), STEP))
    for sx in (-0.15, 0.15): bits.append(ubox("eye", (sx, 1.85, -0.78), (0.12, 0.06, 0.02), GOLD))
    for k, (x, z) in enumerate(((-1.4, -0.6), (1.3, -0.4))): bits.append(rough("rubble", (x, 0.12, z), (0.2, 0.12, 0.18), DS, seed=k + 5))
    return keep("ruin_delver", L.join("ruin_delver", bits), facet_shade(0.8, 1.06, 0.08))
ruin_delver()

def ruin_sunking():
    SA = M("sandstone", "#d8b888"); SA2 = M("sandstone_light", "#e8d4ac")
    bits = [rough("tier", (0, 0.12 + i * 0.2, -1.0 - i * 0.16), ((2.0 - i * 0.4) / 2, 0.11, (0.7 - i * 0.1) / 2), SA if i % 2 == 0 else SA2, seed=i, amp=0.04) for i in range(3)]
    bits.append(ubox("door", (0, 0.36, -0.7), (0.7, 0.6, 0.12), BLACK))
    for sx in (-1, 1): bits.append(rough("jamb", (sx * 0.44, 0.36, -0.7), (0.09, 0.32, 0.1), SA2, seed=sx + 9))
    bits.append(ubox("lintel", (0, 0.72, -0.7), (1.0, 0.12, 0.22), GOLD))
    ob = ring_loft("obelisk", 0, 0, [(0, 0.2), (1.2, 0.14), (1.4, 0.0)], SA2, sides=4, top=False, bottom=True)
    L.transform(ob, rot=(0, 0, 45)); L.transform(ob, loc=tuple(U(1.3, 0, -1.2)))
    bits.append(ob)
    return keep("ruin_sunking", L.join("ruin_sunking", bits), facet_shade(0.8, 1.06, 0.08))
ruin_sunking()

def fluted(name, x, z, h, r, mat, top_mat=None, broken=True, seed=0):
    rnd = random.Random(seed)
    prof = [(0, r * 1.15), (0.12, r * 1.15), (0.14, r), (h, r * 0.95)]
    ob = ring_loft(name, x, z, prof, mat, sides=12, top=True, shape=lambda a: 1 + 0.06 * (1 if int(a / TAU * 12 + 0.5) % 2 else -1))
    if broken:   # a jagged broken top
        me = ob.data
        for v in me.vertices:
            if abs(v.co.z - h) < 1e-4 and math.hypot(v.co.x - x, v.co.y - z) > 0.01: v.co.z = h + (rnd.random() - 0.5) * 0.2
        me.update()
    return ob

def ruin_warden():
    COL = M("column", "#c8bca8"); COL2 = M("column*0.84", "#a89c88")
    bits = [fluted("pillar", -0.8, -1.0, 1.5, 0.3, COL, seed=1), fluted("pillar", 0.7, -1.1, 0.7, 0.3, COL, seed=2)]
    drum = fluted("drum", 0, 0, 1.2, 0.28, COL2, broken=False)
    L.transform(drum, rot=(0, 90, 30)); L.transform(drum, loc=tuple(U(1.3, 0.3, -0.2) - U(0.6, 0, 0)))
    bits.append(drum)
    for k, (x, z) in enumerate(((-1.5, -0.4), (0.0, -1.6), (1.6, -1.3))): bits.append(rough("block", (x, 0.15, z), (0.25, 0.15, 0.2), COL2, seed=k))
    return keep("ruin_warden", L.join("ruin_warden", bits), facet_shade(0.8, 1.06, 0.06))
ruin_warden()

# finds lying in the trench until dug out
def finds():
    POT = M("pot", "#a0603a")
    b = []
    for i in range(3):
        u = ring_loft("urn", 0, 0, [(0, 0.06), (0.05, 0.1), (0.14, 0.11), (0.2, 0.07), (0.24, 0.08)], POT, sides=8, top=False, bottom=True)
        L.transform(u, rot=(80, 0, i * 50)); L.transform(u, loc=tuple(U(-0.6 + i * 0.5, 0.1, 0.2 + (i % 2) * 0.4)))
        b.append(u)
    for i in range(2): b.append(tube("bone", [(0.3 - i * 0.6, 0.05, 0.65), (0.42 - i * 0.6, 0.05, 0.95)], [0.035, 0.025], BONE, sides=5))
    b.append(ico("skull", (0.6, 0.08, 0.3), (0.09, 0.08, 0.1), BONE, sub=1, amp=0.1))
    keep("find_barrow", L.join("find_barrow", b))
    b = [ring_loft("coin", -0.2 + (i * 0.37) % 0.8, 0.2 + (i * 0.53) % 0.6, [(0.03, 0.06), (0.05, 0.06)], GOLD, sides=8, top=True) for i in range(12)]
    b.append(ubox("trinket", (0.5, 0.08, 0.7), (0.2, 0.08, 0.14), FIND))
    b.append(ico("gem", (0.2, 0.08, 0.9), (0.08, 0.06, 0.08), M("ruby", "#c84848"), sub=1, amp=0.0))
    keep("find_bandit", L.join("find_bandit", b))
    b = []
    for i in range(4):
        sh = ring_loft("shard", 0, 0, [(0, 0.06), (0.04, 0.08), (0.2, 0.0)], M("glyph", "#b0c8ff"), sides=5, top=False, bottom=True)
        L.transform(sh, rot=(70, 0, i * 40)); L.transform(sh, loc=tuple(U(-0.5 + i * 0.33, 0.06, 0.3 + (i % 2) * 0.35)))
        b.append(sh)
    keep("find_stones", L.join("find_stones", b))
    DS = M("delver_stone", "#37474f")
    head = ico("idol", (0.2, 0.18, 0.5), (0.26, 0.24, 0.22), DS, sub=1, amp=0.08, floor=-0.4)
    b = [head, rough("brow", (0.2, 0.33, 0.66), (0.24, 0.03, 0.04), M("delver_dark", "#2a3438"))]
    for x in (-0.1, 0.1): b.append(ubox("eye", (0.2 + x, 0.27, 0.72), (0.08, 0.05, 0.02), GOLD))
    b.append(ubox("mouth", (0.2, 0.12, 0.71), (0.2, 0.04, 0.02), M("delver_mouth", "#1a2024")))
    keep("find_delver", L.join("find_delver", b))
    mask = ico("mask", (-0.25, 0.08, 0.45), (0.22, 0.1, 0.27), GOLD, sub=2, amp=0.03, floor=-0.2)
    b = [mask] + [ubox("eye", (x, 0.17, 0.52), (0.07, 0.03, 0.04), M("lapis", "#1a3a5a")) for x in (-0.33, -0.17)]
    b.append(ubox("nose", (-0.25, 0.17, 0.62), (0.04, 0.05, 0.08), GOLD))
    b.append(rough("bar", (0.45, 0.06, 0.25), (0.1, 0.03, 0.07), M("gold_bar", "#f0c850"), amp=0.0))
    keep("find_sunking", L.join("find_sunking", b))
    shield = ring_loft("shield", -0.3, 0.4, [(0.05, 0.3), (0.08, 0.3), (0.1, 0.24)], FIND, sides=12, top=True, bottom=True)
    boss = ring_loft("boss", -0.3, 0.4, [(0.09, 0.08), (0.14, 0.05), (0.15, 0.0)], M("brass", "#c8a040"), sides=8, top=False)
    blade = ubox("blade", (0.45, 0.06, 0.65), (0.06, 0.03, 0.5), IRON)
    guard = ubox("guard", (0.45, 0.06, 0.38), (0.24, 0.05, 0.05), M("brass", "#c8a040"))
    hilt = tube("hilt", [(0.45, 0.06, 0.36), (0.45, 0.06, 0.22)], 0.022, M("leather", "#5a3a22"), sides=5)
    pommel = ball("pommel", (0.45, 0.06, 0.2), (0.035, 0.035, 0.035), M("brass", "#c8a040"))
    keep("find_warden", L.join("find_warden", [shield, boss, blade, guard, hilt, pommel]))
finds()

# ====================================================================== agility courses (5 m along z, obstacles either side)
WOOD = M("wood", "#8a6a4a"); WOOD_D = M("wood*0.78", "#6c523a"); ROPE = M("rope", "#c9b18a"); HAY = M("hay", "#d8c070")
FLAG = M("flag", "#c0392b"); ROCK = M("rock", "#6a6a6a"); LEAF = M("leaf", "#4f8f3a"); BARK = M("bark", "#6b4a2f")

def bunting(a, b, sag, n, mats):
    """A line of little flags between two points."""
    a, b = Vector(a), Vector(b); out = []
    pts = [a.lerp(b, i / n) - UP * sag * math.sin(math.pi * i / n) for i in range(n + 1)]
    out.append(tube("line", [tuple(p) for p in pts], 0.008, ROPE, sides=3, cap=False))
    bm = bmesh.new()
    for i in range(n):
        p, q = pts[i], pts[i + 1]
        m = p.lerp(q, 0.5) - UP * 0.18
        for tri in ((p, q, m), (p, m, q)):
            f = bm.faces.new([bm.verts.new(U(*v)) for v in tri]); f.material_index = i % len(mats)
    out.append(L.new_obj("flags", bm, mats, smooth=False))
    return out

def course_village():
    bits = []
    log = tube("log", [(0, 0.72, -2.5), (0, 0.72, 2.5)], 0.15, WOOD, sides=7)
    bits.append(log)
    for z in (-2.3, 2.3):   # trestles
        for sx in (-1, 1): bits.append(tube("leg", [(sx * 0.32, 0, z), (0, 0.65, z)], 0.05, WOOD_D, sides=4))
        bits.append(ubox("saddle", (0, 0.6, z), (0.4, 0.08, 0.14), WOOD_D))
    # a plank climbing wall with handholds, braced from behind
    for i in range(6): bits.append(ubox("plank", (2.2, 1.2, -1.0 + i * 0.4), (0.12, 2.4, 0.38), WOOD if i % 2 else WOOD_D))
    for sz in (-1, 1): bits.append(ubox("brace", (2.6, 1.0, sz * 0.9), (0.1, 2.2, 0.1), WOOD_D, rot=(0, 0, -20)))
    rnd = random.Random(3)
    for i in range(9): bits.append(ball("hold", (2.12, 0.4 + i * 0.22, -0.9 + rnd.random() * 1.8), (0.05, 0.04, 0.06), M("hold", "#c84a2a"), seg=4, rings=3))
    bits.append(tube("toprope", [(2.2, 2.4, -1.0), (2.05, 1.5, -1.05), (2.1, 0.6, -1.0)], 0.02, ROPE, sides=4))
    # a rope-swing frame
    for sz in (-1, 1):
        bits.append(tube("post", [(-2.2 - 0.25, 0, 1.2 + sz * 0.5), (-2.2, 4.0, 1.2)], 0.07, WOOD, sides=5))
        bits.append(tube("post", [(-2.2 + 0.25, 0, 1.2 + sz * 0.5), (-2.2, 4.0, 1.2)], 0.07, WOOD, sides=5))
    bits.append(tube("beam", [(-2.2, 3.95, 0.4), (-2.2, 3.95, 2.2)], 0.07, WOOD_D, sides=5))
    bits.append(tube("swing", [(-2.2, 3.9, 2.0), (-2.15, 2.2, 2.05), (-2.1, 1.3, 2.1)], 0.025, ROPE, sides=4))
    bits.append(ball("knot", (-2.1, 1.25, 2.1), (0.06, 0.08, 0.06), ROPE))
    for k, (x, z) in enumerate(((-1.2, -1.8), (-1.6, -1.2), (1.0, 1.8))):
        bits.append(rough("bale", (x, 0.25, z), (0.45, 0.25, 0.3), HAY, seed=k, amp=0.03))
    bits += bunting((2.2, 2.45, -1.0), (-2.2, 3.95, 0.4), 0.3, 8, [FLAG, M("flag2", "#efe6d0")])
    return keep("course_village", L.join("course_village", bits), facet_shade(0.8, 1.06, 0.06))
course_village()

def course_cliff():
    bits = []
    for k, (p, r) in enumerate((((2.2, 0.6, -0.4), (0.7, 0.75, 0.8)), ((2.3, 1.6, 0.2), (0.55, 0.65, 0.6)), ((2.1, 0.7, 0.9), (0.6, 0.7, 0.6)), ((2.4, 2.4, -0.2), (0.45, 0.5, 0.45)))):
        rk = ico("crag", p, r, ROCK, sub=2, amp=0.22, seed=k + 3, floor=-0.6 if k != 3 else None)
        zone_up(rk, GRASS, 0.75)
        bits.append(rk)
    bits.append(tube("climb", [(2.4, 2.8, -0.2), (1.8, 1.9, 0.0), (1.6, 0.0, 0.1)], 0.022, ROPE, sides=4))
    bits.append(tube("stake", [(2.45, 2.6, -0.2), (2.45, 3.0, -0.2)], 0.035, WOOD_D, sides=4))
    for i in range(6):   # stepping posts of different heights along the run
        h = 0.35 + (i % 3) * 0.2
        bits.append(ring_loft("post", 0.2 * math.sin(i * 1.7), -2.2 + i * 0.88, [(0, 0.2), (h, 0.17), (h + 0.02, 0.15)], WOOD, sides=6, top=True))
    # a plank bridge between two rock pillars
    for z in (-1.6, 1.6):
        pl = ico("pillar", (-2.1, 0.7, z), (0.45, 0.95, 0.45), ROCK, sub=1, amp=0.2, seed=int(z * 10) + 20, floor=-0.7)
        zone_up(pl, GRASS, 0.7)
        bits.append(pl)
    for i in range(9):
        z = -1.3 + i * 0.325; y = 1.55 - 0.18 * math.sin(math.pi * i / 8)
        bits.append(ubox("slat", (-2.1, y, z), (0.5, 0.04, 0.26), WOOD if i % 2 else WOOD_D))
    for sx in (-1, 1):
        bits.append(tube("rail", [(-2.1 + sx * 0.28, 2.0, -1.6), (-2.1 + sx * 0.28, 1.75, 0), (-2.1 + sx * 0.28, 2.0, 1.6)], 0.015, ROPE, sides=3, cap=False))
    bits += bunting((-2.1, 2.1, -1.6), (2.4, 3.0, -0.2), 0.25, 7, [FLAG, M("flag2", "#efe6d0")])
    return keep("course_cliff", L.join("course_cliff", bits), facet_shade(0.78, 1.08, 0.1))
course_cliff()

def course_canopy():
    bits = []
    for k, z in enumerate((-2.0, 2.0)):
        x = 1.4 if k else -1.4
        bits.append(tube("trunk", [(x, -0.05, z), (x + 0.05, 1.5, z), (x, 3.4, z)], [0.32, 0.25, 0.2], BARK, sides=7))
        for q in range(3):
            a = q * TAU / 3 + k
            bits.append(tube("root", [(x + math.cos(a) * 0.15, 0.25, z + math.sin(a) * 0.15), (x + math.cos(a) * 0.55, -0.04, z + math.sin(a) * 0.55)], [0.12, 0.04], BARK, sides=4))
        bits.append(ring_loft("deck", x, z, [(2.2, 0.95), (2.3, 0.95)], WOOD, sides=10, top=True, bottom=True))
        bits.append(ico("crown", (x, 3.9, z), (1.3, 0.9, 1.3), LEAF, sub=2, amp=0.25, seed=k + 7))
        for q in range(5):
            a = q * TAU / 5
            bits.append(tube("stake", [(x + math.cos(a) * 0.9, 2.3, z + math.sin(a) * 0.9), (x + math.cos(a) * 0.9, 2.8, z + math.sin(a) * 0.9)], 0.03, WOOD_D, sides=4))
    # the rope bridge between the two decks
    a, b = Vector((-1.4, 2.3, -1.1)), Vector((1.4, 2.3, 1.1))
    n = 11
    for i in range(n):
        t = (i + 0.5) / n
        p = a.lerp(b, t) - UP * 0.35 * math.sin(math.pi * t)
        sl = ubox("slat", tuple(p), (0.55, 0.04, 0.2), WOOD if i % 2 else WOOD_D)
        L.transform(sl, loc=tuple(-U(*p))); L.transform(sl, rot=(0, 0, -math.degrees(math.atan2(b.x - a.x, b.z - a.z)))); L.transform(sl, loc=tuple(U(*p)))
        bits.append(sl)
    side = Vector((b.z - a.z, 0, -(b.x - a.x))).normalized() * 0.3
    for sd in (-1, 1):
        pts = [a.lerp(b, i / 8) - UP * 0.3 * math.sin(math.pi * i / 8) + UP * 0.55 + side * sd for i in range(9)]
        bits.append(tube("handrope", [tuple(p) for p in pts], 0.018, ROPE, sides=3, cap=False))
    # a rope ladder up to the first deck
    for sx in (-0.2, 0.2): bits.append(tube("ladder", [(-1.4 + sx, 2.2, -1.05), (-1.4 + sx, 0, -0.75)], 0.015, ROPE, sides=3, cap=False))
    for i in range(7):
        t = i / 7
        bits.append(tube("rung", [(-1.6, 0.2 + t * 2.0, -0.78 - t * 0.27), (-1.2, 0.2 + t * 2.0, -0.78 - t * 0.27)], 0.02, WOOD_D, sides=4))
    bits += bunting((-1.4, 2.9, -2.9), (1.4, 2.9, 2.9), 0.2, 9, [FLAG, M("flag2", "#efe6d0")])
    return keep("course_canopy", L.join("course_canopy", bits), facet_shade(0.8, 1.06, 0.08))
course_canopy()

# ====================================================================== delve entrances (doorway at +z)
TORCH = M("torch_flame", "#ffb040"); EMBER = M("ember", "#ff7a1f"); DSTONE = M("stone", "#8a8a86"); DSTONE_D = M("stone*0.72", "#636360")

def torch(x, z, h=1.6):
    return [tube("pole", [(x, 0, z), (x, h, z)], [0.05, 0.035], WOOD_D, sides=5),
            ring_loft("cup", x, z, [(h - 0.05, 0.05), (h + 0.08, 0.1)], M("torch_iron", "#3a3a3e"), sides=6, top=True),
            ring_loft("flame", x, z, [(h + 0.08, 0.09), (h + 0.22, 0.08), (h + 0.42, 0.0)], TORCH, sides=5, top=False,
                      mats=[EMBER, TORCH], face_mat=lambda i, j, c: 1 if i >= 1 else 0)]

def delve_mouth():
    hill = ico("hill", (0, -0.1, -1.4), (3.0, 1.9, 2.2), DSTONE, sub=2, amp=0.2, seed=12, floor=-0.05)
    zone_up(hill, GRASS, 0.55)
    bits = [hill]
    for k, sx in enumerate((-1, 1)): bits.append(rough("jamb", (sx * 0.78, 0.85, 0.55), (0.2, 0.85, 0.3), DSTONE_D, seed=k))
    bits.append(rough("lintel", (0, 1.82, 0.55), (1.05, 0.16, 0.34), DSTONE_D, seed=4))
    bits.append(ubox("dark", (0, 0.82, 0.4), (1.36, 1.64, 0.3), BLACK))
    for i in range(3): bits.append(ubox("step", (0, 0.12 - i * 0.04, 0.95 - i * 0.18), (1.3, 0.08, 0.2), DSTONE_D))
    for sx in (-1, 1): bits += torch(sx * 1.3, 1.0)
    for k, (x, z) in enumerate(((-2.0, 0.6), (2.1, 0.3), (1.6, 0.9))): bits.append(rough("rubble", (x, 0.12, z), (0.22, 0.12, 0.2), DSTONE, seed=k + 8))
    bits.append(ico("skull", (-1.0, 0.07, 1.25), (0.08, 0.07, 0.09), BONE, sub=1, amp=0.1))
    return keep("delve_mouth", L.join("delve_mouth", bits), facet_shade(0.78, 1.08, 0.1))
delve_mouth()

def delve_gate():
    bits = []
    for sx in (-1, 1):
        bits.append(ring_loft("tower", sx * 1.9, -0.2, [(0, 0.95), (3.2, 0.85), (3.25, 1.0), (3.55, 1.0)], DSTONE, sides=10, top=True))
        for q in range(5):
            a = q * TAU / 5 + 0.3
            bits.append(ubox("merlon", (sx * 1.9 + math.cos(a) * 0.85, 3.75, -0.2 + math.sin(a) * 0.85), (0.3, 0.4, 0.3), DSTONE))
        bits.append(ubox("slit", (sx * 1.9, 2.2, 0.72), (0.1, 0.5, 0.05), BLACK))
    bits.append(ubox("wall", (0, 1.6, -0.3), (2.8, 3.2, 1.0), DSTONE_D))
    bits.append(ubox("dark", (0, 1.0, 0.22), (1.6, 2.0, 0.1), BLACK))
    bits += arch("arch", 0, 2.0, 0.25, 1.6, 1.0, 0.25, DSTONE, n=7, thick=0.25)
    for i in range(6): bits.append(ubox("bar", (-0.65 + i * 0.26, 1.45, 0.3), (0.05, 2.5, 0.05), M("portcullis", "#3a3a3e")))
    for i in range(4): bits.append(ubox("rail", (0, 0.45 + i * 0.55, 0.3), (1.6, 0.05, 0.05), M("portcullis", "#3a3a3e")))
    for sx in (-1, 1):   # banners in the gate's colour
        sh = bmesh.new()
        pts = [(sx * 1.25, 3.0, 0.22), (sx * 1.25 + 0.5 * sx, 3.0, 0.22), (sx * 1.5, 1.6, 0.22), (sx * 1.25, 1.85, 0.22), (sx * 1.75, 1.85, 0.22)]
        a, b2, c, d, e = [U(*p) for p in pts]
        for tri in ((a, b2, e), (a, e, c), (a, c, d), (a, e, b2), (a, c, e), (a, d, c)):
            sh.faces.new([sh.verts.new(v) for v in tri])
        bits.append(L.new_obj("banner", sh, [FLAG], smooth=False))
    for sx in (-1, 1): bits += torch(sx * 1.1, 0.9, 1.4)
    return keep("delve_gate", L.join("delve_gate", bits), facet_shade(0.8, 1.06, 0.08))
delve_gate()

# ====================================================================== export
os.makedirs(OUT, exist_ok=True)
for name, (ob, shade) in parts.items():
    n = L.export_part(ob, os.path.join(OUT, name + ".bytes"), shade)
    print(f"  {name:20} {n}")
print("PARTS", len(parts))
bpy.ops.wm.save_as_mainfile(filepath=BLEND)
