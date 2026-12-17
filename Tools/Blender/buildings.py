"""
RealmBound buildings and walls. Modelled in Blender, exported for Props, RealmProps and DesertProps (Game/World),
which put them together at each building's size.

Run (does not touch any Blender you have open):
  blender -b --factory-startup --python Tools/Blender/buildings.py

Writes Assets/RealmBound/Resources/Models/Buildings/<part>.bytes, in Unity's axes (x right, y up, z forward; a
front faces +z) turned into Blender's by U().

Two kinds of part:
- Stretched to fit (houses come in every size): the roofs are built on a 1 x 1 footprint, 1 high (ridge along x,
  eaves at z = +-0.5, y = 0) and scaled by the game to the house; the wall runs are 2 m a merlon long, stretched a
  little to fit each stretch of wall; the gate arch spans 10 m between two towers.
- Fixed size, placed by the game: doors, windows, chimneys, domes, awnings, towers, the keep, the cathedral, huts.

Colour zones the game sets: roofs "roof" (and "roof*k"), "timber"; doors "door", "roof" (the hood); windows
"shutter", "timber"; chimneys "chimney"; walls and towers "stone", "roof", "flag"; desert parts "trim", "dome",
"cloth", "wall"; huts "mud", "thatch"; palisade stakes "log". Everything else keeps the colour it is given here.
"""
import bpy, bmesh, math, os, sys, random
from mathutils import Vector, noise

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import rb_lib as L

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(ROOT, "Assets", "RealmBound", "Resources", "Models", "Buildings")
BLEND = os.path.join(HERE, "buildings.blend")
TAU = math.tau

L.reset()
M = L.mat
parts = {}

def keep(name, ob, shade=None):
    ob.name = name
    parts[name] = (ob, shade if shade is not None else facet_shade())
    return ob

def U(x, y, z): return Vector((x, z, y))

def facet_shade(lo=0.8, hi=1.06, jitter=0.08, seed=1):
    def s(co, n):
        h = math.sin(co.x * 12.9898 + co.y * 78.233 + co.z * 37.719 + seed) * 43758.5453
        h -= math.floor(h)
        return (lo + (hi - lo) * (n.z * 0.5 + 0.5)) * (1 - jitter * 0.5 + jitter * h)
    return s

def flat_shade(lo=0.86, hi=1.04):
    return lambda co, n: lo + (hi - lo) * (n.z * 0.5 + 0.5)

# ---------------------------------------------------------------- building blocks (Unity coordinates)

class Mesh:
    """A bmesh with its own material list; faces are oriented by an 'outward' hint, so hand-made faces always face out."""
    def __init__(self): self.bm = bmesh.new(); self.mats = []
    def mi(self, m):
        if m not in self.mats: self.mats.append(m)
        return self.mats.index(m)
    def face(self, pts, out, m):
        vs = [self.bm.verts.new(U(*p)) for p in pts]
        f = self.bm.faces.new(vs); f.material_index = self.mi(m)
        f.normal_update()
        if f.normal.dot(U(*out)) < 0: f.normal_flip()
        return f
    def quad(self, a, b, c, d, out, m): return self.face([a, b, c, d], out, m)
    def slab(self, c, s, m, skip=(), m_side=None):
        """An axis-aligned box (centre, size); skip any of '+x','-x','+y','-y','+z','-z' faces nobody sees."""
        x0, x1 = c[0] - s[0] / 2, c[0] + s[0] / 2; y0, y1 = c[1] - s[1] / 2, c[1] + s[1] / 2; z0, z1 = c[2] - s[2] / 2, c[2] + s[2] / 2
        side = m_side or m
        if '+z' not in skip: self.quad((x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1), (0, 0, 1), m)
        if '-z' not in skip: self.quad((x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (0, 0, -1), m)
        if '+x' not in skip: self.quad((x1, y0, z0), (x1, y0, z1), (x1, y1, z1), (x1, y1, z0), (1, 0, 0), side)
        if '-x' not in skip: self.quad((x0, y0, z0), (x0, y0, z1), (x0, y1, z1), (x0, y1, z0), (-1, 0, 0), side)
        if '+y' not in skip: self.quad((x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1), (0, 1, 0), side)
        if '-y' not in skip: self.quad((x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1), (0, -1, 0), side)
    def beam(self, p0, p1, w, h, m, side=(1, 0, 0)):
        """A square-ish beam from p0 to p1: w across 'side', h across the other way."""
        p0, p1 = Vector(p0), Vector(p1); d = (p1 - p0).normalized()
        sx = Vector(side); sx = (sx - d * sx.dot(d)).normalized(); sy = d.cross(sx).normalized()
        c = [(p + sx * a * w / 2 + sy * b * h / 2) for p in (p0, p1) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        mid = (p0 + p1) / 2
        for i in range(4):
            j = (i + 1) % 4
            q = [c[i], c[j], c[4 + j], c[4 + i]]
            out = sum(q, Vector()) / 4 - mid
            self.face([tuple(v) for v in q], tuple(out), m)
        self.face([tuple(c[i]) for i in range(4)], tuple(-d), m); self.face([tuple(c[4 + i]) for i in range(4)], tuple(d), m)
    def prism(self, outline, y0, y1, m, top=True, bottom=False, m_top=None):
        """An upright prism from an x/z outline (counter-clockwise seen from above)."""
        n = len(outline); cx = sum(p[0] for p in outline) / n; cz = sum(p[1] for p in outline) / n
        for i in range(n):
            a, b = outline[i], outline[(i + 1) % n]
            out = ((a[0] + b[0]) / 2 - cx, 0, (a[1] + b[1]) / 2 - cz)
            self.quad((a[0], y0, a[1]), (b[0], y0, b[1]), (b[0], y1, b[1]), (a[0], y1, a[1]), out, m)
        if top: self.face([(p[0], y1, p[1]) for p in outline], (0, 1, 0), m_top or m)
        if bottom: self.face([(p[0], y0, p[1]) for p in outline], (0, -1, 0), m)
    def lathe(self, prof, sides, m, cx=0, cz=0, phase=0.0, cap_top=True, mfun=None, outward=True):
        """A surface of revolution round the y axis; prof is [(y, r)] from bottom to top."""
        for i in range(len(prof) - 1):
            (ya, ra), (yb, rb) = prof[i], prof[i + 1]
            for k in range(sides):
                a0 = phase + k * TAU / sides; a1 = phase + (k + 1) * TAU / sides
                pa = [(cx + math.cos(a) * r, y, cz + math.sin(a) * r) for a, r, y in ((a0, ra, ya), (a1, ra, ya), (a1, rb, yb), (a0, rb, yb))]
                am = (a0 + a1) / 2; slope = (ra - rb)
                out = (math.cos(am), slope * 0.5 + (0.0001 if outward else 0), math.sin(am)) if outward else (-math.cos(am), 0, -math.sin(am))
                pts = [p for j, p in enumerate(pa) if not (j >= 2 and rb < 1e-6 and j == 3) and not (j < 2 and ra < 1e-6 and j == 1)]
                if len(pts) < 3: continue
                self.face(pts, out, mfun(i, k) if mfun else m)
        if cap_top and prof[-1][1] > 1e-6:
            y, r = prof[-1]
            self.face([(cx + math.cos(phase + k * TAU / sides) * r, y, cz + math.sin(phase + k * TAU / sides) * r) for k in range(sides)], (0, 1, 0), m)
    def obj(self, name, smooth=False):
        return L.new_obj(name, self.bm, self.mats, smooth=smooth)

def arch_pts(w, spring, rise, n=6, pointed=True):
    """The top of an opening w wide, springing at height spring and rising rise more: from left to right."""
    pts = []
    for i in range(n + 1):
        t = i / n
        if pointed:   # two arcs meeting at a point
            a = math.pi * t
            x = -w / 2 * math.cos(a); y = spring + rise * (math.sin(a) ** 0.85)
        else:
            a = math.pi * (1 - t); x = math.cos(a) * w / 2; y = spring + math.sin(a) * rise
        pts.append((x, y))
    return pts

# ====================================================================== roofs (1 x 1 footprint, 1 high)
def gable_roof(name, n, step, cols, eave, kind, thick):
    me = Mesh()
    R = M("roof", {"tile": "#9c4a32", "slate": "#55606b", "thatch": "#c9a45c"}[kind])
    R2 = M("roof*0.88", "#8a4130"); R3 = M("roof*1.08", "#a85a40"); RIDGE = M("roof*0.75", "#743625")
    EDGE = M("roof*0.8", "#7c3b28"); SOFFIT = M("soffit", "#3a2c20"); TIMBER = M("timber", "#5a3d26")
    thatch = kind == "thatch"
    rnd = random.Random(7)

    def jit(x, z, y):
        if not thatch: return y
        return y + 0.012 * math.sin(x * 41 + z * 13) + 0.008 * math.sin(x * 97 - z * 29)

    def prof(s):
        pts = [(s * 0.5, -eave)]
        for i in range(n):
            z0, y0 = 0.5 * (1 - i / n), i / n
            z1, y1 = 0.5 * (1 - (i + 1) / n), (i + 1) / n
            pts.append((s * z0, y0 + step * (1.6 if (thatch and i == 0) else 1)))
            pts.append((s * z1, y1))
        return pts

    for s in (1, -1):
        p = prof(s)
        out_surf = (0, 1, s * 1.0)
        for i in range(n):
            a, b = p[2 * i], p[2 * i + 1]      # butt face: from the course below up to this course's lower edge
            me.quad((-0.5, jit(-0.5, a[0], a[1]), a[0]), (0.5, jit(0.5, a[0], a[1]), a[0]), (0.5, jit(0.5, b[0], b[1]), b[0]), (-0.5, jit(-0.5, b[0], b[1]), b[0]),
                    (0, -0.3 if i == 0 else 0, s), EDGE if i == 0 else R2)
            c = p[2 * i + 2]                   # the course: split into staggered tiles or slates
            off = 0.5 if (i % 2) else 0.0
            xs = [-0.5] + [(-0.5 + (k + off) / cols) for k in range(1, cols + 1) if -0.5 < -0.5 + (k + off) / cols < 0.5] + [0.5]
            for k in range(len(xs) - 1):
                x0, x1 = xs[k], xs[k + 1]
                if kind == "slate": zone = (R, R2, R3)[rnd.randrange(3)]
                elif kind == "tile": zone = R if (k + (1 if off else 0)) % 2 == 0 else R2
                else: zone = R if k % 2 == 0 else R2
                me.quad((x0, jit(x0, b[0], b[1]), b[0]), (x1, jit(x1, b[0], b[1]), b[0]), (x1, jit(x1, c[0], c[1]), c[0]), (x0, jit(x0, c[0], c[1]), c[0]), out_surf, zone)
    # the underside (a shell, so the gable wall below shows its own colour) and the edges at the gable ends
    for s in (1, -1):
        me.quad((-0.5, -eave, s * 0.5), (0.5, -eave, s * 0.5), (0.5, 1 - thick, 0), (-0.5, 1 - thick, 0), (0, -1, 0), SOFFIT)
        edge = prof(s) + [(0, 1 - thick)]
        for x in (-0.5, 0.5):
            me.face([(x, jit(x, z, y) if (z, y) != (0, 1 - thick) else y, z) for z, y in edge], (x, 0, 0), EDGE)
    bits = [me.obj(name + "_body")]
    # ridge
    rm = Mesh()
    if kind == "tile":
        for k in range(6):
            x0, x1 = -0.5 + k / 6, -0.5 + (k + 1) / 6 - 0.004
            ring = [(math.cos(a) * 0.016, 1.0 + math.sin(a) * 0.05) for a in (j * math.pi / 4 for j in range(5))]
            for j in range(4):
                (za, ya), (zb, yb) = ring[j], ring[j + 1]
                am = (j + 0.5) * math.pi / 4
                rm.quad((x0, ya, za), (x1, ya, za), (x1, yb, zb), (x0, yb, zb), (0, math.sin(am), math.cos(am)), RIDGE if k % 2 else EDGE)
            for x, sg in ((x0, -1), (x1, 1)): rm.face([(x, y, z) for z, y in ring], (sg, 0, 0), RIDGE)
    elif kind == "slate":
        LEAD = M("lead", "#4a4e54")
        for s in (1, -1): rm.quad((-0.5, 1.0 - 0.09, s * 0.045), (0.5, 1.0 - 0.09, s * 0.045), (0.5, 1.035, 0), (-0.5, 1.035, 0), (0, 1, s), LEAD)
        for x, sg in ((-0.5, -1), (0.5, 1)): rm.face([(x, 0.91, 0.045), (x, 0.91, -0.045), (x, 1.035, 0)], (sg, 0, 0), LEAD)
    else:   # thatch: a raised ridge band with a zigzag lower edge
        RB = M("roof*0.7", "#8c723f")
        zz = 12
        for s in (1, -1):
            for k in range(zz):
                x0, x1 = -0.5 + k / zz, -0.5 + (k + 1) / zz; xm = (x0 + x1) / 2
                lo = 0.085; tip = 0.13
                pts = [(x0, 1 - 2 * lo + 0.03, s * lo), (xm, 1 - 2 * tip + 0.03, s * tip), (x1, 1 - 2 * lo + 0.03, s * lo), (x1, 1.045, 0), (x0, 1.045, 0)]
                rm.face(pts, (0, 1, s), RB)
        for x, sg in ((-0.5, -1), (0.5, 1)): rm.face([(x, 1 - 2 * 0.085 + 0.03, 0.085), (x, 1 - 2 * 0.085 + 0.03, -0.085), (x, 1.045, 0)], (sg, 0, 0), RB)
    bits.append(rm.obj(name + "_ridge"))
    if not thatch:   # bargeboards along the gable edges
        bm = Mesh()
        for x in (-0.507, 0.507):
            for s in (1, -1):
                bm.beam((x, -eave - 0.02, s * 0.5), (x, 1.02, 0), 0.012, 0.05, TIMBER, side=(1, 0, 0))
        bits.append(bm.obj(name + "_boards"))
    return keep(name, L.join(name, bits), flat_shade(0.84, 1.05) if not thatch else facet_shade(0.82, 1.06, 0.06))

gable_roof("roof_tile", 6, 0.028, 7, 0.035, "tile", 0.07)
gable_roof("roof_slate", 7, 0.018, 8, 0.03, "slate", 0.06)
gable_roof("roof_thatch", 3, 0.045, 12, 0.07, "thatch", 0.12)

# ====================================================================== house fittings (fixed size, front faces +z)
TIMBER = M("timber", "#5a3d26"); DOOR = M("door", "#6a4a2a"); DOOR2 = M("door*0.85", "#5a3f24"); IRON = M("iron", "#2e2e32")
STEP = M("step", "#9a948a"); GLASS = M("glass", "#2f4a63"); SHUT = M("shutter", "#3d6a4a"); SHUT2 = M("shutter*0.8", "#31553b")
SILL = M("sill", "#b0a898"); ROOFZ = M("roof", "#9c4a32")

def door(name, hood):
    me = Mesh()
    w, h = 1.2, 2.1
    for k in range(4):   # planks
        x0 = -w / 2 + k * w / 4
        me.slab((x0 + w / 8, h / 2, 0.02), (w / 4, h, 0.04), DOOR if k % 2 == 0 else DOOR2, skip=('-z', '-y', '+y'))
    for y in (0.45, 1.65): me.slab((0.05, y, 0.055), (w - 0.1, 0.07, 0.025), IRON, skip=('-z', '-y'))
    me.slab((0.42, 1.05, 0.075), (0.06, 0.12, 0.05), IRON, skip=('-z',))
    for x in (-1, 1): me.slab((x * (w / 2 + 0.08), (h + 0.15) / 2, 0.06), (0.16, h + 0.15, 0.12), TIMBER, skip=('-z', '-y'))
    me.slab((0, h + 0.2, 0.07), (w + 0.55, 0.2, 0.16), TIMBER, skip=('-z',))
    me.slab((0, -0.05, 0.28), (1.7, 0.18, 0.56), STEP, skip=('-z', '-y'))
    if hood:   # a little pitched hood on two brackets
        for x in (-1, 1): me.beam((x * 0.75, h + 0.3, 0.02), (x * 0.75, h + 0.75, 0.62), 0.08, 0.08, TIMBER, side=(1, 0, 0))
        for s in (-1, 1):
            me.quad((s * 0.02, h + 1.15, 0.0), (s * 1.0, h + 0.78, 0.0), (s * 1.0, h + 0.78, 0.75), (s * 0.02, h + 1.15, 0.75), (s * 0.5, 1, 0), ROOFZ)
            me.quad((s * 0.02, h + 1.12, 0.0), (s * 1.0, h + 0.75, 0.0), (s * 1.0, h + 0.75, 0.75), (s * 0.02, h + 1.12, 0.75), (s * -0.5, -1, 0), TIMBER)
        me.face([(-1.0, h + 0.78, 0.75), (1.0, h + 0.78, 0.75), (0, h + 1.15, 0.75)], (0, 0, 1), TIMBER)
    return keep(name, me.obj(name), flat_shade())
door("door_plain", False)
door("door_hood", True)

def window(name, flowers, shutters=True):
    me = Mesh()
    w, h, f = 0.9, 1.0, 0.1
    me.quad((-w / 2, -h / 2, 0.01), (w / 2, -h / 2, 0.01), (w / 2, h / 2, 0.01), (-w / 2, h / 2, 0.01), (0, 0, 1), GLASS)
    for x in (-1, 1): me.slab((x * (w / 2 + f / 2), 0, 0.04), (f, h + 2 * f, 0.08), TIMBER, skip=('-z',))
    for y in (-1, 1): me.slab((0, y * (h / 2 + f / 2), 0.04), (w, f, 0.08), TIMBER, skip=('-z', '-x', '+x'))
    me.slab((0, 0, 0.03), (0.06, h, 0.05), TIMBER, skip=('-z', '-y', '+y'))
    me.slab((0, 0.05, 0.03), (w, 0.06, 0.05), TIMBER, skip=('-z', '-x', '+x'))
    me.slab((0, -h / 2 - f - 0.04, 0.1), (w + 0.4, 0.08, 0.22), SILL, skip=('-z',))
    for x in ((-1, 1) if shutters else ()):   # shutters folded back against the wall, each with a Z brace
        cx = x * (w / 2 + f + 0.24)
        me.slab((cx, 0, 0.025), (0.44, h + 0.1, 0.05), SHUT, skip=('-z',))
        me.beam((cx - 0.17, -0.42, 0.055), (cx + 0.17, 0.42, 0.055), 0.06, 0.02, SHUT2, side=(0, 0, 1))
    if flowers:
        BOX = M("box", "#6a4a2a"); LEAFZ = M("leaf", "#4f8f3a")
        me.slab((0, -h / 2 - f - 0.22, 0.2), (w + 0.2, 0.24, 0.24), BOX, skip=('-z',))
        bits = [me.obj(name + "_w")]
        rnd = random.Random(3)
        cols = [M("flower_red", "#d8434a"), M("flower_yellow", "#f0c840"), M("flower_pink", "#e888b8"), M("flower_white", "#f4f0e8")]
        for i in range(5):
            x = -0.42 + i * 0.21
            lf = L.box("leaf", tuple(U(x, -h / 2 - f + 0.0, 0.2)), (0.2, 0.14, 0.14), [LEAFZ])
            L.transform(lf, rot=(0, 0, rnd.uniform(-20, 20)))
            bits.append(lf)
            fl = L.box("fl", tuple(U(x + 0.03, -h / 2 - f + 0.1, 0.24)), (0.1, 0.1, 0.1), [cols[(i + 1) % 4]])
            L.transform(fl, rot=(rnd.uniform(-30, 30), 0, 45))
            bits.append(fl)
        return keep(name, L.join(name, bits), flat_shade())
    return keep(name, me.obj(name), flat_shade())
window("window", False)
window("window_box", True)
window("window_plain", False, shutters=False)

def chimney():
    me = Mesh(); CH = M("chimney", "#6b6863"); CH2 = M("chimney*0.82", "#58554f"); POT = M("pot", "#a0583a")
    me.slab((0, 1.0, 0), (0.7, 2.0, 0.7), CH, skip=('-y',))
    me.slab((0, 1.55, 0), (0.8, 0.12, 0.8), CH2, skip=('-y',))
    me.slab((0, 2.06, 0), (0.86, 0.12, 0.86), CH2)
    for x in (-0.16, 0.16): me.lathe([(2.12, 0.11), (2.4, 0.09), (2.45, 0.1)], 6, POT, cx=x, cz=0)
    return keep("chimney", me.obj("chimney"), facet_shade(0.8, 1.05, 0.06))
chimney()

# ====================================================================== desert fittings
TRIM = M("trim", "#3a8a98"); DWALL = M("wall", "#f0e8d8"); LATT = M("lattice", "#7a5a3a"); DSTEP = M("dstep", "#b08a5c")
GOLD = M("gold", "#e0b048")

def opening_frame(me, w, spring, rise, depth, border, mat, z=0.0):
    """A pointed-arch frame round an opening w wide on a wall face (faces +z)."""
    inner = [(-w / 2, 0)] + arch_pts(w, spring, rise) + [(w / 2, 0)]
    W = w + 2 * border
    outer = [(-W / 2, 0)] + arch_pts(W, spring, rise + border) + [(W / 2, 0)]
    for i in range(len(inner) - 1):
        a, b = inner[i], inner[i + 1]; c, d = outer[i + 1], outer[i]
        me.quad((a[0], a[1], z + depth), (b[0], b[1], z + depth), (c[0], c[1], z + depth), (d[0], d[1], z + depth), (0, 0, 1), mat)
        me.quad((d[0], d[1], z + depth), (c[0], c[1], z + depth), (c[0], c[1], z), (d[0], d[1], z), ((c[0] + d[0]) / 2, (c[1] + d[1]) / 2 - spring * 0.5, 0.0001), mat)
    return inner

def d_door():
    me = Mesh()
    inner = opening_frame(me, 1.3, 1.7, 0.75, 0.1, 0.22, TRIM)
    pts = [(x, y, 0.02) for x, y in inner]
    me.face(pts, (0, 0, 1), DOOR)
    me.slab((0, 1.0, 0.035), (0.05, 2.0, 0.03), DOOR2, skip=('-z',))
    for y in (0.5, 1.3):
        for x in (-0.4, -0.2, 0.2, 0.4): me.slab((x, y, 0.035), (0.05, 0.05, 0.03), GOLD, skip=('-z',))
    me.slab((0, -0.05, 0.3), (1.9, 0.16, 0.6), DSTEP, skip=('-z', '-y'))
    return keep("d_door", me.obj("d_door"), flat_shade())
d_door()

def d_window():
    me = Mesh()
    inner = opening_frame(me, 0.7, 0.7, 0.35, 0.08, 0.12, TRIM, z=0.0)
    me.face([(x, y - 0.55, 0.01) for x, y in inner], (0, 0, 1), GLASS)
    me = Mesh() if False else me
    # the opening sits with its sill at y = -0.55 (centre of the window at 0)
    for v in me.bm.verts: v.co.z -= 0.55   # Blender z is Unity y
    for x in (-0.18, 0, 0.18): me.slab((x, 0.0, 0.03), (0.035, 1.05, 0.03), LATT, skip=('-z', '-y', '+y'))
    for y in (-0.3, 0.0, 0.3): me.slab((0, y, 0.035), (0.7, 0.035, 0.03), LATT, skip=('-z', '-x', '+x'))
    me.slab((0, -0.6, 0.08), (0.95, 0.08, 0.16), DSTEP, skip=('-z',))
    return keep("d_window", me.obj("d_window"), flat_shade())
d_window()

def dome():
    """A dome of radius 1 standing on y = 0 (the game scales it): a drum, an onion dome in gores, a gold finial."""
    me = Mesh(); D1 = M("dome", "#3a8a98"); D2 = M("dome*0.88", "#327a86")
    me.lathe([(0, 1.06), (0.42, 1.02), (0.45, 1.1), (0.5, 1.1)], 16, DWALL, cap_top=False)
    prof = [(0.5, 1.1), (0.75, 1.12), (1.0, 1.08), (1.25, 0.95), (1.5, 0.7), (1.72, 0.4), (1.86, 0.16), (1.95, 0.0)]
    me.lathe(prof, 16, D1, cap_top=False, mfun=lambda i, k: D1 if k % 2 == 0 else D2)
    me.lathe([(1.9, 0.06), (2.05, 0.05), (2.1, 0.1), (2.2, 0.09), (2.25, 0.04), (2.6, 0.0)], 6, GOLD, cap_top=False)
    return keep("dome", me.obj("dome"), flat_shade(0.8, 1.06))
dome()

def awning():
    me = Mesh(); C1 = M("cloth", "#c8502a"); C2 = M("cloth2", "#f0e8d8"); POLE = M("pole", "#7a5a3a")
    for x in (-1.1, 1.1):
        for z in (-0.9, 0.9): me.slab((x, 0.95, z), (0.08, 1.9, 0.08), POLE, skip=('-y',))
    n = 8
    for k in range(n):   # striped cloth, sagging a little between the poles, with a scalloped front edge
        x0, x1 = -1.25 + k * 2.5 / n, -1.25 + (k + 1) * 2.5 / n
        sag = lambda z: 1.9 - 0.08 * (1 - (z / 1.05) ** 2)
        m = C1 if k % 2 == 0 else C2
        me.quad((x0, sag(-1.05) + 0.06, -1.05), (x1, sag(-1.05) + 0.06, -1.05), (x1, sag(0) + 0.06, 0), (x0, sag(0) + 0.06, 0), (0, 1, 0), m)
        me.quad((x0, sag(0) + 0.06, 0), (x1, sag(0) + 0.06, 0), (x1, sag(1.05) + 0.06, 1.05), (x0, sag(1.05) + 0.06, 1.05), (0, 1, 0), m)
        me.quad((x0, sag(-1.05) + 0.06, -1.05), (x1, sag(-1.05) + 0.06, -1.05), (x1, sag(0) + 0.06, 0), (x0, sag(0) + 0.06, 0), (0, -1, 0), m)
        me.quad((x0, sag(0) + 0.06, 0), (x1, sag(0) + 0.06, 0), (x1, sag(1.05) + 0.06, 1.05), (x0, sag(1.05) + 0.06, 1.05), (0, -1, 0), m)
        for s in (1, -1): me.face([(x0, 1.96, 1.05), (x1, 1.96, 1.05), ((x0 + x1) / 2, 1.72, 1.06)], (0, 0, s), m)
    return keep("awning", me.obj("awning"), flat_shade())
awning()

# ====================================================================== city walls (outside faces +x, the wall runs along z)
STONE = M("stone", "#9a958a"); STONE2 = M("stone*0.85", "#837f75"); WALK = M("stone*0.72", "#6f6b63"); SLIT = M("slit", "#1a1a1c")
FLAG = M("flag", "#3d5a80")

def wall_run(n):
    """n merlons, 2 m each, along z; y = 0 is the walkway (the wall top). The game stretches it to fit and builds the
    wall below it as a plain block."""
    me = Mesh(); L_ = n * 2.0; z0, z1 = -L_ / 2, L_ / 2
    me.slab((0, -0.7, 0), (1.8, 1.4, L_), STONE, skip=('-y', '+y', '-z', '+z'))
    me.quad((-0.9, 0, z0), (0.6, 0, z0), (0.6, 0, z1), (-0.9, 0, z1), (0, 1, 0), WALK)
    me.slab((0.98, -0.25, 0), (0.24, 0.3, L_), STONE2, skip=('-z', '+z', '-x'))      # string course
    me.slab((0.8, 0.3, 0), (0.42, 0.6, L_), STONE, skip=('-z', '+z', '-y'))          # parapet
    me.slab((-0.84, 0.14, 0), (0.12, 0.28, L_), STONE2, skip=('-z', '+z', '-y'))     # inner lip
    for k in range(n):
        zc = z0 + 1.0 + k * 2.0
        me.slab((0.8, 0.9, zc), (0.42, 0.6, 1.15), STONE, skip=('-y',))
        me.quad((1.012, 0.68, zc - 0.05), (1.012, 0.68, zc + 0.05), (1.012, 1.08, zc + 0.05), (1.012, 1.08, zc - 0.05), (1, 0, 0), SLIT)
        for dz in (-0.5, 0.5): me.slab((0.96, -0.55, zc + dz), (0.16, 0.3, 0.22), STONE2, skip=('-x', '+y'))   # corbels
    return keep("wall_run_%d" % n, me.obj("wall_run_%d" % n), facet_shade(0.82, 1.05, 0.06))
for n in range(2, 9): wall_run(n)

def wall_tower():
    """A round wall tower 8.5 m to the walkway, standing on y = 0: a battered foot, arrow slits, a corbelled
    crenellated top and a conical roof with a pennant."""
    me = Mesh(); RF = M("roof", "#3d5a80"); RF2 = M("roof*0.86", "#35506f")
    S = 12
    me.lathe([(-0.6, 3.0), (0.0, 2.95), (1.4, 2.6), (7.4, 2.5)], S, STONE, cap_top=False)
    me.lathe([(7.4, 2.5), (7.75, 2.85), (8.0, 2.85)], S, STONE2, cap_top=False)
    me.lathe([(8.0, 2.85), (8.6, 2.85)], S, STONE, cap_top=False)
    for k in range(S):   # merlons on every other side
        if k % 2: continue
        a = (k + 0.5) * TAU / S
        c = (math.cos(a) * 2.7, 9.05, math.sin(a) * 2.7)
        ob = L.box("m", (0, 0, 0), (0.5, 1.1, 0.9), [STONE])
        L.transform(ob, rot=(0, 0, -math.degrees(a))); L.transform(ob, loc=tuple(U(*c)))
        parts.setdefault("_tmp", []).append(ob)
    for h in (2.6, 5.2):
        for k in range(4):
            a = k * TAU / 4 + (0.4 if h > 3 else 0)
            p = (math.cos(a) * 2.53, h, math.sin(a) * 2.53); t = (-math.sin(a), 0, math.cos(a))
            me.quad((p[0] - t[0] * 0.06, h - 0.35, p[2] - t[2] * 0.06), (p[0] + t[0] * 0.06, h - 0.35, p[2] + t[2] * 0.06),
                    (p[0] + t[0] * 0.06, h + 0.35, p[2] + t[2] * 0.06), (p[0] - t[0] * 0.06, h + 0.35, p[2] - t[2] * 0.06), (math.cos(a), 0, math.sin(a)), SLIT)
    me.lathe([(8.45, 3.15), (8.75, 3.1), (10.2, 1.9), (11.8, 0.6), (12.6, 0.0)], S, RF, cap_top=False, mfun=lambda i, k: RF if k % 2 == 0 else RF2)
    me.face([(math.cos(k * TAU / S) * 3.15, 8.45, math.sin(k * TAU / S) * 3.15) for k in range(S)], (0, -1, 0), STONE2)
    me.lathe([(12.4, 0.05), (14.0, 0.035)], 4, IRON, cap_top=True)
    me.face([(0, 13.95, 0), (0, 13.35, 0), (1.1, 13.7, 0)], (0, 0, 1), FLAG); me.face([(0, 13.95, 0), (0, 13.35, 0), (1.1, 13.7, 0)], (0, 0, -1), FLAG)
    bits = [me.obj("wall_tower")] + parts.pop("_tmp")
    return keep("wall_tower", L.join("wall_tower", bits), facet_shade(0.8, 1.06, 0.06))
wall_tower()

def gate_arch():
    """The arch over a road through the wall, 10 m from tower to tower along z; y = 0 is the road at the gate. The
    walkway is at 5.5 m, the arch springs at 2.9 m and peaks at 4.4 m."""
    me = Mesh(); H = 5.5; span = 7.0
    inner = arch_pts(span, 2.9, 1.5, n=8)
    for x, s in ((0.95, 1), (-0.95, -1)):   # both faces: an arch-shaped hole in a 10 m wall
        top = [(-5.0, H), (5.0, H)]
        pts = [(-5.0, -0.6), (-span / 2, -0.6)] + [(p[0], p[1]) for p in inner] + [(span / 2, -0.6), (5.0, -0.6), (5.0, H), (-5.0, H)]
        me.face([(x, y, z) for z, y in pts], (s, 0, 0), STONE)
    for i in range(len(inner) - 1):   # the arch's underside
        (za, ya), (zb, yb) = inner[i], inner[i + 1]
        me.quad((-0.95, ya, za), (0.95, ya, za), (0.95, yb, zb), (-0.95, yb, zb), (0, -1, -(za + zb)), STONE2)
    for s in (-1, 1): me.quad((-0.95, -0.6, s * span / 2), (0.95, -0.6, s * span / 2), (0.95, 2.9, s * span / 2), (-0.95, 2.9, s * span / 2), (0, 0, -s), STONE2)
    for ring_off, m in ((0.0, STONE2),):   # voussoirs: a raised band round the arch on the outside
        W = span + 0.7
        outer = arch_pts(W, 2.9, 1.85, n=8)
        for i in range(len(inner) - 1):
            a, b = inner[i], inner[i + 1]; c, d = outer[i + 1], outer[i]
            me.quad((1.0, a[1], a[0]), (1.0, b[1], b[0]), (1.0, c[1], c[0]), (1.0, d[1], d[0]), (1, 0, 0), m)
    me.quad((-0.9, H, -5.0), (0.6, H, -5.0), (0.6, H, 5.0), (-0.9, H, 5.0), (0, 1, 0), WALK)
    me.slab((0.8, H + 0.3, 0), (0.42, 0.6, 10.0), STONE, skip=('-z', '+z', '-y'))
    me.slab((0.98, H - 0.25, 0), (0.24, 0.3, 10.0), STONE2, skip=('-z', '+z', '-x'))
    for zc in (-4.0, -2.0, 2.0, 4.0): me.slab((0.8, H + 0.9, zc), (0.42, 0.6, 1.15), STONE, skip=('-y',))
    me.prism([(0.6, -1.3), (1.0, -1.3), (1.0, 1.3), (0.6, 1.3)], H + 0.6, H + 1.8, STONE)   # a raised middle over the arch
    me.face([(1.001, H + 1.8, -1.3), (1.001, H + 1.8, 1.3), (1.001, H + 2.6, 0)], (1, 0, 0), STONE)
    me.face([(0.6, H + 1.8, -1.3), (0.6, H + 1.8, 1.3), (0.6, H + 2.6, 0)], (-1, 0, 0), STONE)
    me.quad((0.6, H + 1.8, -1.3), (1.0, H + 1.8, -1.3), (1.0, H + 2.6, 0), (0.6, H + 2.6, 0), (0, 1, -1), STONE2)
    me.quad((0.6, H + 1.8, 1.3), (1.0, H + 1.8, 1.3), (1.0, H + 2.6, 0), (0.6, H + 2.6, 0), (0, 1, 1), STONE2)
    me.prism([(1.0, -0.5), (1.06, -0.5), (1.06, 0.5), (1.0, 0.5)], H + 0.75, H + 1.65, FLAG)   # a shield with the city's colour
    me.prism([(1.06, -0.18), (1.08, -0.18), (1.08, 0.18), (1.08 - 0.02, 0.18)], H + 1.0, H + 1.4, GOLD)
    for k in range(9):   # the portcullis, raised into the arch
        z = -2.4 + k * 0.6
        top_y = max(y for zz, y in inner if abs(zz - z) < 0.6) if any(abs(zz - z) < 0.6 for zz, _ in inner) else 4.0
        me.slab((0.2, 3.5, z), (0.08, 1.4, 0.08), IRON, skip=('-y', '+y'))
    me.slab((0.2, 2.85, 0), (0.08, 0.1, 5.2), IRON, skip=('-z', '+z'))
    for z in (-1.0, 1.0):   # banners down the outer face either side of the arch
        me.quad((1.02, H - 0.45, z * 4.0 - 0.45), (1.02, H - 0.45, z * 4.0 + 0.45), (1.02, 2.6, z * 4.0 + 0.45), (1.02, 2.6, z * 4.0 - 0.45), (1, 0, 0), FLAG)
        me.face([(1.02, 2.6, z * 4.0 - 0.45), (1.02, 2.6, z * 4.0 + 0.45), (1.02, 2.15, z * 4.0)], (1, 0, 0), FLAG)
    return keep("gate_arch", me.obj("gate_arch"), facet_shade(0.8, 1.06, 0.05))
gate_arch()

# ====================================================================== Crown Keep (20 x 16 footprint, door at +z)
def keep_model():
    me = Mesh(); CS = M("stone", "#c9c2b2"); CS2 = M("stone*0.86", "#ada79a"); BASE = M("base", "#9a958a"); RF = M("roof", "#3d5a80"); RF2 = M("roof*0.86", "#35506f")
    DARK = M("slit", "#1a1a1c")
    me.slab((0, 0.5, 0), (20, 1.0, 16), BASE, skip=('-y',))
    me.slab((0, 1.6, 0), (16.4, 1.2, 12.4), BASE, skip=('-y',))
    me.slab((0, 7.4, 0), (16, 11.2, 12), CS, skip=('-y',))
    me.slab((0, 12.3, 0), (16.6, 0.4, 12.6), CS2)
    for x in (-5.4, 0, 5.4):   # pilasters on the long faces
        for s in (-1, 1): me.slab((x, 7.4, s * 6.1), (0.8, 11.2, 0.25), CS2, skip=('-y', '+z' if s < 0 else '-z'))
    for i in range(10):
        for s in (-1, 1): me.slab((-7.2 + i * 1.6, 13.05, s * 6.0), (0.9, 1.1, 0.7), CS, skip=('-y',))
    for i in range(7):
        for s in (-1, 1): me.slab((s * 7.9, 13.05, -4.8 + i * 1.6), (0.7, 1.1, 0.9), CS, skip=('-y',))
    for row, y in enumerate((5.0, 9.4)):   # tall arched windows
        for x in (-5.4 + 2.7, -2.7 - 2.7, 2.7 + 2.7 / 2, -2.7 - 2.7 / 2, 2.7, -2.7) if False else (-6.75, -4.05, 4.05, 6.75):
            for s in (-1, 1):
                pts = [(-0.45, y - 0.9)] + arch_pts(0.9, y + 0.5, 0.5, n=4) + [(0.45, y - 0.9)]
                me.face([(x + px, py, s * 6.01) for px, py in pts], (0, 0, s), DARK)
    for x in (-8.5, 8.5):   # corner towers
        for z in (-6.5, 6.5):
            me.lathe([(0.0, 2.6), (1.6, 2.4), (14.6, 2.25)], 12, CS, cx=x, cz=z, cap_top=False)
            me.lathe([(14.6, 2.25), (15.1, 2.6), (15.6, 2.6)], 12, CS2, cx=x, cz=z, cap_top=True)
            me.lathe([(15.6, 2.9), (17.8, 1.4), (19.9, 0.0)], 12, RF, cx=x, cz=z, cap_top=False, mfun=lambda i, k: RF if k % 2 == 0 else RF2)
            me.face([(x + math.cos(k * TAU / 12) * 2.9, 15.6, z + math.sin(k * TAU / 12) * 2.9) for k in range(12)], (0, -1, 0), CS2)
            for h in (5.5, 10.0):
                a = math.atan2(z, x)
                p = (x + math.cos(a) * 2.32, h, z + math.sin(a) * 2.32); t = (-math.sin(a), 0, math.cos(a))
                me.quad((p[0] - t[0] * 0.08, h - 0.5, p[2] - t[2] * 0.08), (p[0] + t[0] * 0.08, h - 0.5, p[2] + t[2] * 0.08), (p[0] + t[0] * 0.08, h + 0.5, p[2] + t[2] * 0.08), (p[0] - t[0] * 0.08, h + 0.5, p[2] - t[2] * 0.08), (math.cos(a), 0, math.sin(a)), DARK)
            me.lathe([(19.7, 0.05), (21.4, 0.04)], 4, IRON)
            me.face([(x, 21.35, z), (x, 20.75, z), (x + 1.2, 21.1, z)], (0, 0, 1), FLAG); me.face([(x, 21.35, z), (x, 20.75, z), (x + 1.2, 21.1, z)], (0, 0, -1), FLAG)
    # the gate: an arched doorway in a projecting porch, steps up to it, the banner and gold crest above
    me.slab((0, 4.0, 6.5), (5.0, 6.0, 1.2), CS2, skip=('-y', '-z'))
    me.slab((0, 7.2, 6.5), (5.4, 0.4, 1.4), CS)
    for x in (-2.0, -0.7, 0.7, 2.0): me.slab((x, 7.85, 7.0), (0.7, 0.9, 0.5), CS, skip=('-y',))
    pts = [(-1.4, 1.0)] + arch_pts(2.8, 3.6, 1.2, n=6, pointed=False) + [(1.4, 1.0)]
    me.face([(px, py, 7.11) for px, py in pts], (0, 0, 1), DOOR)
    for k in range(3): me.slab((0, 0.85 - k * 0.3, 7.3 + k * 0.45), (4.2, 0.3, 0.45), BASE, skip=('-y', '-z'))
    me.quad((-1.3, 8.4, 6.02), (1.3, 8.4, 6.02), (1.3, 11.8, 6.02), (-1.3, 11.8, 6.02), (0, 0, 1), FLAG)
    me.face([(-1.3, 8.4, 6.02), (1.3, 8.4, 6.02), (0, 7.8, 6.02)], (0, 0, 1), FLAG)
    me.prism([(-0.5, 6.03), (0.5, 6.03), (0.5, 6.09), (-0.5, 6.09)], 9.4, 10.4, GOLD)
    return keep("keep", me.obj("keep"), facet_shade(0.8, 1.06, 0.05))
keep_model()

# ====================================================================== cathedral (12 x 14 footprint, door at +z)
def cathedral():
    me = Mesh(); CS = M("stone", "#c9c2b2"); CS2 = M("stone*0.86", "#ada79a"); BASE = M("base", "#9a958a"); RF = M("roof", "#55606b")
    RF2 = M("roof*0.88", "#4b545e"); WIN = M("stained", "#8ab0e0"); WIN2 = M("stained2", "#c86a8a"); DARK = M("slit", "#1a1a1c")
    w, d = 9.0, 14.0
    me.slab((0, 0.3, 0), (12.6, 0.6, 14.6), BASE, skip=('-y',))
    me.slab((0, 4.6, -0.5), (w, 8.0, d - 1.0), CS, skip=('-y',))
    # pitched roof with slates
    for s in (-1, 1):
        for k in range(5):
            y0, y1 = 8.6 + k * 0.9, 8.6 + (k + 1) * 0.9
            x0, x1 = s * (w / 2 + 0.4) * (1 - k / 5), s * (w / 2 + 0.4) * (1 - (k + 1) / 5)
            me.quad((x0, y0, -7.5), (x1, y1, -7.5), (x1, y1, 6.2), (x0, y0, 6.2), (s, 1, 0), RF if k % 2 == 0 else RF2)
    for z, sg in ((-7.5, -1), (6.2, 1)): me.face([(-(w / 2 + 0.4), 8.6, z), (w / 2 + 0.4, 8.6, z), (0, 13.1, z)], (0, 0, sg), CS)
    me.quad((-(w / 2 + 0.4), 8.6, -7.5), (w / 2 + 0.4, 8.6, -7.5), (w / 2 + 0.4, 8.6, 6.2), (-(w / 2 + 0.4), 8.6, 6.2), (0, -1, 0), CS2)
    # buttresses and pointed windows along both sides
    for i in range(5):
        z = -6.0 + i * 2.8
        for s in (-1, 1):
            me.prism([(s * w / 2, z - 0.3), (s * (w / 2 + 0.9), z - 0.3), (s * (w / 2 + 0.9), z + 0.3), (s * w / 2, z + 0.3)][::(1 if s > 0 else -1)], 0.6, 6.0, CS2, top=False)
            me.quad((s * (w / 2 + 0.9), 6.0, z - 0.3), (s * (w / 2 + 0.9), 6.0, z + 0.3), (s * w / 2, 7.6, z + 0.3), (s * w / 2, 7.6, z - 0.3), (s, 1, 0), CS2)
            if i < 4:
                zc = z + 1.4
                pts = [(-0.55, 2.6)] + arch_pts(1.1, 5.6, 1.0, n=4) + [(0.55, 2.6)]
                me.face([(s * (w / 2 + 0.01), py, zc + px) for px, py in pts], (s, 0, 0), WIN if i % 2 == 0 else WIN2)
    # the west front: a tower over the door, a rose window, then the spire
    tz = 5.4
    me.slab((0, 7.5, tz), (3.8, 14.0, 3.6), CS, skip=('-y',))
    me.slab((0, 14.6, tz), (4.2, 0.3, 4.0), CS2)
    for k in range(4):   # belfry openings
        a = k * TAU / 4
        nx, nz = math.cos(a), math.sin(a)
        pts = [(-0.5, 11.2)] + arch_pts(1.0, 12.6, 0.7, n=4) + [(0.5, 11.2)]
        me.face([(nx * 1.91 + (-nz) * px, py, tz + nz * 1.81 + nx * px) for px, py in pts], (nx, 0, nz), DARK)
    for k in range(4):   # pinnacles at the tower's corners
        cx, cz = (-1.75, 1.75)[k % 2], tz + (-1.65, 1.65)[k // 2]
        me.lathe([(14.75, 0.25), (15.6, 0.22), (16.9, 0.0)], 4, CS2, cx=cx, cz=cz, phase=math.pi / 4, cap_top=False)
    me.lathe([(14.75, 2.0), (19.0, 1.0), (22.2, 0.0)], 8, RF, cz=tz, phase=math.pi / 8, cap_top=False, mfun=lambda i, k: RF if k % 2 == 0 else RF2)
    me.lathe([(22.0, 0.07), (23.6, 0.05)], 4, GOLD, cz=tz)
    me.slab((0, 23.05, tz), (0.8, 0.1, 0.1), GOLD)
    rose = [(math.cos(k * TAU / 12) * 1.15, 5.9 + math.sin(k * TAU / 12) * 1.15) for k in range(12)]
    me.face([(x, y, tz + 1.81) for x, y in rose], (0, 0, 1), WIN)
    me.face([(x * 0.45, 5.9 + (y - 5.9) * 0.45, tz + 1.83) for x, y in rose], (0, 0, 1), WIN2)
    pts = [(-1.0, 0.6)] + arch_pts(2.0, 2.6, 1.3, n=6) + [(1.0, 0.6)]
    me.face([(px, py, tz + 1.82) for px, py in pts], (0, 0, 1), DOOR)
    me.slab((0, 0.45, tz + 2.3), (3.0, 0.3, 1.0), BASE, skip=('-y', '-z'))
    return keep("cathedral", me.obj("cathedral"), facet_shade(0.8, 1.06, 0.05))
cathedral()

# ====================================================================== watchtower (round, 12 m, door at +z)
def watchtower():
    me = Mesh(); WS = M("stone", "#8a8478"); WS2 = M("stone*0.84", "#746f65"); DARK = M("slit", "#1a1a1c")
    me.lathe([(-0.6, 4.0), (0.0, 3.95), (1.6, 3.5), (11.2, 3.2)], 12, WS, cap_top=False)
    me.lathe([(11.2, 3.2), (11.6, 3.55), (12.0, 3.55)], 12, WS2, cap_top=True)
    for k in range(12):
        if k % 2: continue
        a = (k + 0.5) * TAU / 12
        ob = L.box("m", (0, 0, 0), (0.55, 1.2, 1.1), [WS])
        L.transform(ob, rot=(0, 0, -math.degrees(a))); L.transform(ob, loc=tuple(U(math.cos(a) * 3.3, 12.55, math.sin(a) * 3.3)))
        parts.setdefault("_tmp", []).append(ob)
    for h, a0 in ((4.5, 0.6), (8.0, 2.2), (8.0, 4.4)):
        p = (math.cos(a0) * 3.36, h, math.sin(a0) * 3.36); t = (-math.sin(a0), 0, math.cos(a0))
        me.quad((p[0] - t[0] * 0.1, h - 0.5, p[2] - t[2] * 0.1), (p[0] + t[0] * 0.1, h - 0.5, p[2] + t[2] * 0.1), (p[0] + t[0] * 0.1, h + 0.5, p[2] + t[2] * 0.1), (p[0] - t[0] * 0.1, h + 0.5, p[2] - t[2] * 0.1), (math.cos(a0), 0, math.sin(a0)), DARK)
    pts = [(-0.7, 0.0)] + arch_pts(1.4, 2.0, 0.7, n=5, pointed=False) + [(0.7, 0.0)]
    me.face([(px, py, 3.97 - abs(px) * 0.03) for px, py in pts], (0, 0, 1), DOOR)
    for k in range(3): me.slab((0, -0.1 + k * 0.0, 4.2 + k * 0.4), (1.8 - k * 0.2, 0.3 - k * 0.1 + 0.1, 0.4), WS2, skip=('-y', '-z'))
    bits = [me.obj("watchtower")] + parts.pop("_tmp")
    return keep("watchtower", L.join("watchtower", bits), facet_shade(0.8, 1.06, 0.07))
watchtower()

# ====================================================================== hut and palisade stake
def hut():
    me = Mesh(); MUD = M("mud", "#6a5236"); MUD2 = M("mud*0.86", "#5b462e"); TH = M("thatch", "#8a7a40"); TH2 = M("thatch*0.85", "#756836")
    S = 10
    me.lathe([(-0.2, 2.25), (0.25, 2.2), (2.0, 2.05)], S, MUD, cap_top=False, mfun=lambda i, k: MUD if k % 2 == 0 else MUD2)
    me.lathe([(1.75, 2.75), (2.05, 2.6), (2.9, 1.5), (3.8, 0.45), (4.25, 0.0)], S, TH, cap_top=False, mfun=lambda i, k: TH if (i + k) % 2 == 0 else TH2)
    me.face([(math.cos(k * TAU / S) * 2.75, 1.75, math.sin(k * TAU / S) * 2.75) for k in range(S)], (0, -1, 0), TH2)
    me.lathe([(3.95, 0.28), (4.45, 0.12), (4.6, 0.0)], 6, TH2, cap_top=False)
    pts = [(-0.5, 0.0), (-0.5, 1.2), (-0.3, 1.5), (0.3, 1.5), (0.5, 1.2), (0.5, 0.0)]
    me.face([(px, py, 2.24 - abs(px) * 0.12) for px, py in pts], (0, 0, 1), M("door", "#2a2018"))
    me.quad((-0.5, 1.5, 2.3), (0.15, 1.5, 2.3), (0.05, 0.3, 2.34), (-0.5, 0.3, 2.3), (0, 0, 1), M("hide", "#8a6a4a"))
    for x in (-0.65, 0.65): me.beam((x, -0.1, 2.25), (x, 1.75, 2.15), 0.1, 0.1, TIMBER, side=(1, 0, 0))
    return keep("hut", me.obj("hut"), facet_shade(0.8, 1.06, 0.1))
hut()

def stake():
    """A palisade stake 1 m tall (the game stretches it to the stake's height), sharpened at the top."""
    me = Mesh(); LOG = M("log", "#6a4a2a"); PT = M("point", "#a08058"); ROPE = M("rope", "#c9b18a")
    me.lathe([(-0.1, 0.33), (0.85, 0.3)], 6, LOG, cap_top=False)
    me.lathe([(0.85, 0.3), (1.0, 0.04), (1.04, 0.0)], 6, PT, cap_top=False)
    me.lathe([(0.55, 0.315), (0.6, 0.315)], 6, ROPE, cap_top=False)
    return keep("stake", me.obj("stake"), facet_shade(0.8, 1.06, 0.12))
stake()

# ====================================================================== export
os.makedirs(OUT, exist_ok=True)
for name, (ob, shade) in parts.items():
    n = L.export_part(ob, os.path.join(OUT, name + ".bytes"), shade)
    print(f"  {name:20} {n}")
print("PARTS", len(parts))
bpy.ops.wm.save_as_mainfile(filepath=BLEND)
