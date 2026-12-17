"""
RealmBound monsters that aren't people: four-legged beasts, birds and the stranger shapes (scorpions, spiders,
beetles, snakes, wyrms, golems, spirits, things that fly). Modelled in Blender, exported for CreatureRig.

Run (does not touch any Blender you have open):
  blender -b --factory-startup --python Tools/Blender/creatures.py -- [--preview <dir>]

Writes Assets/RealmBound/Resources/Models/Creatures/<part>.bytes, and rigs.txt there: where each beast's and
bird's joints sit (CreatureRig reads it, so the joints and the models can't drift apart). The stranger shapes
keep the joints CreatureShapes.cs already gives them; each part here sits in that joint's frame.

Everything below is written in Unity's axes (x right, y up, z forward) and turned into Blender's by U()/R().
A creature is drawn at Scale 1 here; the game scales the whole rig by the monster's Scale.

Colour zones: "body" is the monster's colour (body*0.62 darker, body*1.3 lighter...); the rest keep the colour
given here (eyes, horns, hooves, claws, beaks).
"""
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import rb_lib as L

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(ROOT, "Assets", "RealmBound", "Resources", "Models", "Creatures")
BLEND = os.path.join(HERE, "creatures.blend")
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
PREVIEW = argv[argv.index("--preview") + 1] if "--preview" in argv else None
TAU = math.tau

L.reset()

# ------------------------------------------------------------------ colour zones
BODY = L.mat("body", "#8a7460")
DARK = L.mat("body*0.62", "#56483c")
DARK2 = L.mat("body*0.8", "#6e5d4d")
LIGHT = L.mat("body*1.3", "#b3977d")
PALE = L.mat("body*1.6", "#ddbb9a")
EYE = L.mat("eye", "#16110e")
AMBER = L.mat("eye_amber", "#e0a030")
RED_EYE = L.mat("eye_red", "#e03a2a")
NOSE = L.mat("nose", "#1e1a1a")
MOUTH = L.mat("mouth", "#5a2a2a")
HORN = L.mat("horn", "#e8dcc0")
HOOF = L.mat("hoof", "#3a3028")
CLAW = L.mat("claw", "#2a2420")
TUSK = L.mat("tusk", "#f0e8d0")
PINK = L.mat("skin", "#d8a098")
BEAK = L.mat("beak", "#e8b030")
COMB = L.mat("comb", "#d03030")
FACE = L.mat("face", "#3a3430")
SPOT = L.mat("spot", "#2a2420")
STING = L.mat("sting", "#1a1410")
CORE = L.mat("core", "#ffd27a")

parts = {}

def keep(name, ob, shade=None):
    ob.name = name
    parts[name] = (ob, shade if shade is not None else L.top_light(0.8, 1.08))
    return ob

def U(x, y, z): return Vector((x, z, y))                 # a Unity position in Blender axes
def UP(p): return U(*p)

def R(rx=0, ry=0, rz=0):
    """Unity Euler angles (degrees, applied Z then X then Y as Unity does) as a Blender rotation matrix."""
    # Unity is left-handed (x right, y up, z forward); Blender right-handed (x right, y forward, z up).
    # Swapping y/z turns one into the other with every rotation's sense flipped.
    mz = Matrix.Rotation(math.radians(-rz), 4, 'Y')
    mx = Matrix.Rotation(math.radians(-rx), 4, 'X')
    my = Matrix.Rotation(math.radians(-ry), 4, 'Z')
    return my @ mx @ mz

def bake(ob, rot=None, loc=(0, 0, 0)):
    m = Matrix.Translation(U(*loc)) @ (rot if rot is not None else Matrix.Identity(4))
    ob.data.transform(m); ob.data.update()
    return ob

def blob(name, c, r, mat, seg=12, rings=8, deform=None, rot=None):
    """An ellipsoid at Unity position c with Unity radii r (x, y, z), optionally turned by rot (R())."""
    ob = L.blob(name, (0, 0, 0), (r[0], r[2], r[1]), [mat], seg=seg, rings=rings, deform=deform)
    return bake(ob, rot, c)

def tube(name, pts, radii, mat, sides=8, cap=True):
    return L.tube_along(name, [tuple(U(*p)) for p in pts], radii, [mat], sides=sides, cap=cap)

def cone(name, base, tip, r, mat, sides=7):
    """A horn, claw or spike from base to tip (Unity positions), r at the base."""
    b, t = Vector(base), Vector(tip)
    mid = b.lerp(t, 0.55)
    return tube(name, [tuple(b), tuple(mid), tuple(t)], [r, r * 0.6, r * 0.05], mat, sides=sides)

def zloft(name, secs, mats, n=14, belly=None, sub=1, cap=True):
    """A body along Unity z (back to front). secs: (z, half width, top, bottom, centre y). Faces whose middle
    points further down than -belly (0..1) use the second material."""
    rings = []
    for z, rx, rt, rb, yc in secs:
        pts = []
        for j in range(n):
            a = j * TAU / n
            c, s = math.cos(a), math.sin(a)
            pts.append(U(rx * c, yc + (rt if s > 0 else rb) * s, z))
        rings.append(pts)
    fm = None
    if belly is not None:
        fm = lambda i, j, c: (1 if (j >= 0 and math.sin((j + 0.5) * TAU / n) < -belly) else 0)
    ob = L.loft(name, rings, mats, cap, cap, face_mat=fm)
    if sub: L.subdivide(ob, sub)
    return ob

def mirror(ob):
    """A copy for the other side (x flipped)."""
    return L.mirror_x(ob, ob.name + "_l")

def both(make):
    """make(s) for s = 1 (right) and -1 (left)."""
    return [make(1), make(-1)]

def eyes(at, gap, size, mat=EYE, glint=True):
    out = []
    for s in (-1, 1):
        p = (s * gap, at[1], at[2])
        out.append(blob("eye", p, (size, size, size * 0.8), mat, seg=8, rings=5))
        if glint: out.append(blob("glint", (p[0] + s * size * 0.15, p[1] + size * 0.35, p[2] + size * 0.55), (size * 0.25,) * 3, HORN, seg=5, rings=3))
    return out

# ------------------------------------------------------------------ legs
def leg(name, length, top, mid, foot, mat=BODY, paw=HOOF, knee=0.0, hock=0.0, toe=0.06, hoof=False, claws=False, toes=False):
    """A leg hanging from its joint (0, 0, 0) to the ground at y = -length. top/mid/foot are radii;
    knee pushes the middle forward (+z), hock pushes the lower joint back (a hind leg)."""
    L_ = length
    pts = [(0, 0.08, -0.01), (0, -0.12 * L_, 0.01), (0, -0.45 * L_, knee), (0, -0.72 * L_, -hock), (0, -L_ + foot * 1.1, 0.0)]
    bits = [tube(name, pts, [top * 1.05, top, mid, mid * 0.85, foot * 0.8], mat, sides=9),
            blob("thigh", (0, -0.1 * L_, knee * 0.3 - hock * 0.3), (top * 1.2, top * 1.9 + hock * 0.5, top * 1.35 + hock * 0.4), mat, seg=10, rings=7)]   # muscle into the body
    if hoof:
        bits.append(blob("hoof", (0, -L_ + foot * 0.55, 0.015), (foot * 1.05, foot * 0.6, foot * 1.1), paw, seg=10, rings=6,
                         deform=lambda p: Vector((p.x, p.y, max(p.z, -0.6)))))
    else:
        bits.append(blob("paw", (0, -L_ + foot * 0.5, toe * 0.4), (foot * 1.1, foot * 0.55, foot * 1.35), mat, seg=10, rings=6,
                         deform=lambda p: Vector((p.x, p.y, max(p.z, -0.7)))))
        if claws:
            for k in (-1, 0, 1):
                bits.append(cone("claw", (k * foot * 0.55, -L_ + foot * 0.35, toe * 0.4 + foot * 1.1), (k * foot * 0.6, -L_ + 0.005, toe * 0.4 + foot * 1.6), foot * 0.22, CLAW, sides=5))
    if toes:
        for k in (-1, 0, 1):
            bits.append(tube("toe", [(0, -L_ + 0.02, 0), (k * 0.05, -L_ + 0.012, 0.09)], [0.018, 0.012], paw, sides=5))
        bits.append(tube("toe", [(0, -L_ + 0.02, 0), (0, -L_ + 0.012, -0.06)], [0.016, 0.01], paw, sides=5))
    return L.join(name, bits)

# ================================================================== four-legged beasts
# Each: body (at the body joint), head (head joint: where the neck meets the shoulders, so a bite lowers the
# whole neck), leg_f / leg_b (right side; the game mirrors them for the left), tail. Joints in Unity metres.
SPEC = {}

def beast(name, h, head, fl, bl, tail, body, head_m, leg_f, leg_b, tail_m=None):
    SPEC[name] = dict(h=h, head=head, fl=fl, bl=bl, tail=tail if tail_m is not None else None)
    keep(name + "_body", body)
    keep(name + "_head", head_m)
    keep(name + "_leg_f", leg_f)
    keep(name + "_leg_b", leg_b)
    if tail_m is not None: keep(name + "_tail", tail_m)

# ---------------- wolf (wolves, jackals, hounds)
def wolf():
    h = 0.68
    body = zloft("wolf_body", [(-0.64, 0.05, 0.05, 0.05, 0.06), (-0.56, 0.15, 0.15, 0.13, 0.05), (-0.36, 0.16, 0.16, 0.13, 0.04),
                               (-0.12, 0.145, 0.15, 0.13, 0.03), (0.1, 0.17, 0.18, 0.21, 0.01), (0.3, 0.19, 0.2, 0.23, 0.02),
                               (0.46, 0.18, 0.2, 0.19, 0.07), (0.56, 0.09, 0.1, 0.1, 0.12)], [BODY, LIGHT], belly=0.55)
    ruff = blob("ruff", (0, 0.1, 0.44), (0.21, 0.2, 0.16), BODY, seg=12, rings=8, deform=lambda p: p * (1 + 0.08 * math.sin(p.x * 9) * math.sin(p.z * 7)))
    hump = blob("shoulders", (0, 0.13, 0.3), (0.17, 0.1, 0.2), BODY)
    head = [
        tube("neck", [(0, -0.06, -0.12), (0, 0.04, 0.02), (0, 0.12, 0.12)], [0.15, 0.13, 0.115], BODY, sides=10),
        blob("skull", (0, 0.18, 0.18), (0.115, 0.11, 0.13), BODY, seg=12, rings=8),
        blob("cheeks", (0, 0.13, 0.2), (0.12, 0.07, 0.1), LIGHT, seg=10, rings=6),
        tube("muzzle", [(0, 0.16, 0.24), (0, 0.13, 0.36), (0, 0.11, 0.45)], [(0.075, 0.065), (0.055, 0.05), (0.036, 0.034)], BODY, sides=9),
        tube("jaw", [(0, 0.1, 0.24), (0, 0.075, 0.35), (0, 0.075, 0.42)], [(0.06, 0.035), (0.042, 0.03), (0.025, 0.02)], LIGHT, sides=7),
        blob("nose", (0, 0.125, 0.465), (0.03, 0.025, 0.022), NOSE, seg=8, rings=5),
        tube("mouthline", [(-0.04, 0.095, 0.36), (0, 0.095, 0.42), (0.04, 0.095, 0.36)], 0.006, MOUTH, sides=4),
    ]
    for s in (-1, 1):
        head.append(tube("ear", [(s * 0.065, 0.25, 0.13), (s * 0.08, 0.32, 0.12), (s * 0.085, 0.38, 0.115)], [(0.045, 0.02), (0.03, 0.015), (0.004, 0.004)], DARK, sides=6))
    head += eyes((0, 0.215, 0.285), 0.058, 0.022, AMBER)
    lf = leg("wolf_leg_f", h - 0.12, 0.085, 0.05, 0.045, BODY, knee=0.02, claws=True)
    lb = leg("wolf_leg_b", h - 0.08, 0.1, 0.055, 0.045, BODY, knee=0.08, hock=0.07, claws=True)
    tail = L.join("wolf_tail", [tube("tail", [(0, 0, 0), (0, -0.05, -0.15), (0, -0.16, -0.3), (0, -0.3, -0.4), (0, -0.42, -0.42)], [0.05, 0.08, 0.085, 0.07, 0.02], BODY, sides=9),
                                blob("tip", (0, -0.4, -0.42), (0.05, 0.06, 0.05), DARK, seg=8, rings=5)])
    beast("wolf", h, (0, 0.14, 0.46), (0.12, -0.12, 0.33), (0.12, -0.08, -0.43), (0, 0.06, -0.6),
          L.join("wolf_body", [body, ruff, hump]), L.join("wolf_head", head), lf, lb, tail)
wolf()

# ---------------- boar
def boar():
    h = 0.6
    body = zloft("boar_body", [(-0.66, 0.06, 0.06, 0.06, 0.04), (-0.58, 0.22, 0.22, 0.2, 0.03), (-0.3, 0.27, 0.28, 0.27, 0.02),
                               (0.0, 0.28, 0.32, 0.28, 0.02), (0.3, 0.28, 0.35, 0.27, 0.04), (0.52, 0.24, 0.3, 0.22, 0.06),
                               (0.64, 0.1, 0.12, 0.1, 0.06)], [BODY, DARK2], belly=0.6)
    crest = [cone("bristle", (0, 0.3 + 0.06 * math.sin(i * 0.5), 0.5 - i * 0.1), (0, 0.42 + 0.05 * math.sin(i * 0.5), 0.42 - i * 0.1), 0.045, DARK, sides=5) for i in range(9)]
    head = [
        tube("neck", [(0, -0.05, -0.15), (0, 0.0, 0.05)], [0.24, 0.2], BODY, sides=12),
        blob("skull", (0, 0.04, 0.16), (0.17, 0.17, 0.2), BODY, seg=12, rings=8),
        tube("snout", [(0, 0.0, 0.24), (0, -0.04, 0.38), (0, -0.06, 0.46)], [(0.13, 0.11), (0.1, 0.085), (0.085, 0.075)], BODY, sides=10),
        blob("disc", (0, -0.06, 0.475), (0.085, 0.072, 0.025), PINK, seg=10, rings=6),
    ]
    for s in (-1, 1):
        head.append(blob("nostril", (s * 0.03, -0.06, 0.497), (0.014, 0.018, 0.006), NOSE, seg=6, rings=4))
        head.append(tube("tusk", [(s * 0.07, -0.1, 0.38), (s * 0.1, -0.06, 0.42), (s * 0.11, 0.02, 0.41)], [0.022, 0.016, 0.004], TUSK, sides=6))
        head.append(tube("ear", [(s * 0.1, 0.18, 0.1), (s * 0.16, 0.24, 0.06), (s * 0.2, 0.25, 0.03)], [(0.05, 0.02), (0.04, 0.015), (0.005, 0.004)], DARK, sides=6))
    head += eyes((0, 0.1, 0.3), 0.1, 0.02)
    lf = leg("boar_leg_f", h - 0.1, 0.11, 0.065, 0.05, BODY, hoof=True)
    lb = leg("boar_leg_b", h - 0.08, 0.13, 0.065, 0.05, BODY, knee=0.04, hock=0.04, hoof=True)
    tail = tube("boar_tail", [(0, 0, 0), (0, -0.06, -0.06), (0.03, -0.12, -0.05), (0.0, -0.16, -0.08)], [0.025, 0.02, 0.016, 0.01], BODY, sides=6)
    beast("boar", h, (0, 0.06, 0.6), (0.16, -0.1, 0.38), (0.16, -0.08, -0.42), (0, 0.1, -0.64),
          L.join("boar_body", [body] + crest), L.join("boar_head", head), lf, lb, tail)
boar()

# ---------------- bear
def bear():
    h = 0.82
    body = zloft("bear_body", [(-0.78, 0.08, 0.08, 0.08, 0.04), (-0.7, 0.28, 0.27, 0.24, 0.03), (-0.4, 0.33, 0.32, 0.3, 0.02),
                               (-0.05, 0.33, 0.34, 0.31, 0.03), (0.3, 0.35, 0.42, 0.32, 0.05), (0.55, 0.3, 0.36, 0.28, 0.08),
                               (0.7, 0.14, 0.16, 0.14, 0.12)], [BODY, DARK2], belly=0.6, n=16)
    fur = [blob("hump", (0, 0.24, 0.32), (0.26, 0.16, 0.26), BODY, seg=12, rings=8)]
    head = [
        tube("neck", [(0, -0.1, -0.2), (0, 0.0, 0.0), (0, 0.04, 0.12)], [0.3, 0.26, 0.22], BODY, sides=12),
        blob("skull", (0, 0.06, 0.22), (0.2, 0.18, 0.19), BODY, seg=14, rings=9),
        tube("muzzle", [(0, 0.02, 0.32), (0, -0.01, 0.44), (0, -0.02, 0.5)], [(0.11, 0.09), (0.085, 0.075), (0.06, 0.055)], LIGHT, sides=10),
        blob("nose", (0, 0.02, 0.52), (0.045, 0.03, 0.025), NOSE, seg=8, rings=5),
        tube("mouthline", [(-0.06, -0.06, 0.44), (0, -0.065, 0.5), (0.06, -0.06, 0.44)], 0.007, MOUTH, sides=4),
    ]
    for s in (-1, 1):
        head.append(blob("ear", (s * 0.14, 0.22, 0.17), (0.06, 0.06, 0.03), BODY, seg=8, rings=6))
        head.append(blob("ear_in", (s * 0.14, 0.215, 0.19), (0.035, 0.035, 0.01), DARK, seg=6, rings=4))
    head += eyes((0, 0.12, 0.36), 0.085, 0.022)
    lf = leg("bear_leg_f", h - 0.1, 0.16, 0.11, 0.09, BODY, knee=0.02, claws=True, toe=0.08)
    lb = leg("bear_leg_b", h - 0.06, 0.18, 0.11, 0.09, BODY, knee=0.06, hock=0.05, claws=True, toe=0.08)
    tail = blob("bear_tail", (0, 0, -0.04), (0.07, 0.07, 0.07), BODY, seg=8, rings=5)
    beast("bear", h, (0, 0.12, 0.66), (0.22, -0.1, 0.45), (0.22, -0.06, -0.52), (0, 0.1, -0.78),
          L.join("bear_body", [body] + fur), L.join("bear_head", head), lf, lb, tail)
bear()

# ---------------- cow (cattle)
def cow():
    h = 0.95
    body = zloft("cow_body", [(-0.86, 0.08, 0.08, 0.08, 0.06), (-0.8, 0.28, 0.26, 0.26, 0.05), (-0.55, 0.32, 0.3, 0.33, 0.04),
                              (-0.15, 0.34, 0.3, 0.38, 0.02), (0.25, 0.33, 0.3, 0.36, 0.02), (0.55, 0.28, 0.3, 0.3, 0.04),
                              (0.72, 0.16, 0.2, 0.2, 0.06)], [BODY], n=16)
    # dark patches where a smooth noise is high
    def spot(c, n):
        u = Vector((c.x, c.y, c.z))
        v = math.sin(u.y * 9.1 + 1.3) * math.sin(u.z * 8.3 + u.x * 3.0) + 0.7 * math.sin(u.x * 10.7 + u.y * 5.1 + u.z * 2.0)
        return v > 0.45
    L.zone_where(body, SPOT, spot)
    hips = [blob("hip", (s * 0.22, 0.27, -0.6), (0.09, 0.07, 0.1), BODY) for s in (-1, 1)]
    udder = blob("udder", (0, -0.36, -0.42), (0.13, 0.09, 0.13), PINK, seg=10, rings=6)
    head = [
        tube("neck", [(0, -0.16, -0.22), (0, -0.06, 0.0), (0, 0.0, 0.12)], [0.25, 0.2, 0.15], BODY, sides=12),
        tube("face", [(0, 0.06, 0.1), (0, 0.02, 0.22), (0, -0.1, 0.34), (0, -0.19, 0.42)], [0.14, 0.13, 0.105, 0.095], BODY, sides=12),
        blob("muzzle", (0, -0.23, 0.45), (0.11, 0.08, 0.085), PINK, seg=10, rings=6),
    ]
    for s in (-1, 1):
        head.append(blob("nostril", (s * 0.04, -0.23, 0.53), (0.016, 0.02, 0.006), NOSE, seg=6, rings=4))
        head.append(tube("horn", [(s * 0.08, 0.14, 0.13), (s * 0.18, 0.18, 0.14), (s * 0.22, 0.26, 0.16)], [0.03, 0.022, 0.006], HORN, sides=6))
        head.append(tube("ear", [(s * 0.11, 0.08, 0.1), (s * 0.21, 0.07, 0.08), (s * 0.26, 0.05, 0.08)], [(0.03, 0.055), (0.025, 0.05), (0.008, 0.01)], BODY, sides=6))
    head += eyes((0, 0.07, 0.22), 0.115, 0.024)
    lf = leg("cow_leg_f", h - 0.12, 0.1, 0.065, 0.06, BODY, hoof=True)
    lb = leg("cow_leg_b", h - 0.08, 0.13, 0.065, 0.06, BODY, knee=0.06, hock=0.06, hoof=True)
    tail = L.join("cow_tail", [tube("tail", [(0, 0.0, 0), (0, -0.1, -0.06), (0, -0.4, -0.08), (0, -0.62, -0.06)], [0.03, 0.025, 0.02, 0.016], BODY, sides=6),
                               blob("tuft", (0, -0.68, -0.06), (0.04, 0.08, 0.04), SPOT, seg=8, rings=5)])
    beast("cow", h, (0, 0.18, 0.72), (0.22, -0.12, 0.52), (0.22, -0.08, -0.6), (0, 0.2, -0.86),
          L.join("cow_body", [body, udder] + hips), L.join("cow_head", head), lf, lb, tail)
cow()

# ---------------- sheep (the body colour is the wool; face and legs are dark)
def sheep():
    h = 0.78
    wool = lambda p: p * (1 + 0.07 * math.sin(p.x * 11 + 1) * math.sin(p.y * 9) * math.sin(p.z * 10 + 2))
    body = blob("sheep_body", (0, 0.04, -0.04), (0.36, 0.32, 0.6), BODY, seg=18, rings=12, deform=wool)
    tufts = [blob("tuft", (0.2 * math.cos(a), 0.26 + 0.05 * math.sin(a * 3), 0.3 * math.sin(a) - 0.05), (0.1, 0.07, 0.1), BODY, seg=8, rings=5, deform=wool) for a in (0.3, 1.5, 2.6, 3.8, 5.0)]
    head = [
        blob("poll", (0, 0.12, 0.12), (0.15, 0.13, 0.14), BODY, seg=10, rings=7, deform=wool),
        tube("face", [(0, 0.1, 0.12), (0, 0.02, 0.26), (0, -0.04, 0.34)], [(0.09, 0.1), (0.075, 0.08), (0.055, 0.055)], FACE, sides=9),
        blob("nose", (0, -0.05, 0.37), (0.03, 0.025, 0.015), NOSE, seg=6, rings=4),
    ]
    for s in (-1, 1):
        head.append(tube("ear", [(s * 0.08, 0.1, 0.15), (s * 0.18, 0.06, 0.14), (s * 0.23, 0.03, 0.13)], [(0.035, 0.015), (0.03, 0.012), (0.006, 0.004)], FACE, sides=6))
    head += eyes((0, 0.07, 0.24), 0.07, 0.02)
    lf = leg("sheep_leg_f", h - 0.16, 0.06, 0.04, 0.038, FACE, hoof=True)
    lb = leg("sheep_leg_b", h - 0.14, 0.07, 0.04, 0.038, FACE, knee=0.03, hock=0.04, hoof=True)
    tail = blob("sheep_tail", (0, -0.02, -0.04), (0.07, 0.09, 0.06), BODY, seg=8, rings=5, deform=wool)
    beast("sheep", h, (0, 0.2, 0.5), (0.16, -0.16, 0.34), (0.16, -0.14, -0.36), (0, 0.12, -0.62),
          L.join("sheep_body", [body] + tufts), L.join("sheep_head", head), lf, lb, tail)
sheep()

# ---------------- goat
def goat():
    h = 0.8
    body = zloft("goat_body", [(-0.62, 0.05, 0.05, 0.05, 0.05), (-0.54, 0.19, 0.18, 0.18, 0.04), (-0.3, 0.21, 0.2, 0.23, 0.02),
                               (0.05, 0.22, 0.21, 0.27, 0.0), (0.35, 0.21, 0.22, 0.24, 0.02), (0.52, 0.15, 0.18, 0.16, 0.08),
                               (0.6, 0.08, 0.09, 0.08, 0.12)], [BODY, LIGHT], belly=0.6)
    head = [
        tube("neck", [(0, -0.08, -0.1), (0, 0.06, 0.04), (0, 0.18, 0.1)], [(0.12, 0.15), (0.1, 0.12), (0.09, 0.1)], BODY, sides=10),
        blob("skull", (0, 0.22, 0.14), (0.1, 0.1, 0.11), BODY, seg=10, rings=7),
        tube("face", [(0, 0.2, 0.16), (0, 0.12, 0.28), (0, 0.07, 0.34)], [(0.08, 0.075), (0.06, 0.06), (0.045, 0.04)], BODY, sides=9),
        blob("nose", (0, 0.07, 0.36), (0.03, 0.022, 0.014), NOSE, seg=6, rings=4),
        tube("beard", [(0, 0.02, 0.3), (0, -0.06, 0.28), (0, -0.12, 0.26)], [0.03, 0.025, 0.005], DARK2, sides=6),
    ]
    for s in (-1, 1):
        head.append(tube("horn", [(s * 0.04, 0.3, 0.12), (s * 0.07, 0.38, 0.06), (s * 0.1, 0.4, -0.04), (s * 0.12, 0.34, -0.1)], [0.03, 0.025, 0.016, 0.004], HORN, sides=7))
        head.append(tube("ear", [(s * 0.08, 0.24, 0.08), (s * 0.16, 0.22, 0.06), (s * 0.2, 0.2, 0.05)], [(0.028, 0.012), (0.022, 0.01), (0.005, 0.003)], BODY, sides=6))
    head += eyes((0, 0.24, 0.2), 0.07, 0.019, AMBER)
    lf = leg("goat_leg_f", h - 0.12, 0.075, 0.042, 0.04, BODY, hoof=True)
    lb = leg("goat_leg_b", h - 0.1, 0.09, 0.045, 0.04, BODY, knee=0.05, hock=0.05, hoof=True)
    tail = cone("goat_tail", (0, 0, 0), (0, 0.12, -0.1), 0.04, BODY)
    beast("goat", h, (0, 0.16, 0.5), (0.13, -0.12, 0.36), (0.13, -0.1, -0.4), (0, 0.12, -0.6),
          body, L.join("goat_head", head), lf, lb, tail)
goat()

# ---------------- rat (drawn big: the game shrinks it with the monster's scale)
def rat():
    h = 0.55
    body = zloft("rat_body", [(-0.7, 0.06, 0.06, 0.06, 0.0), (-0.6, 0.24, 0.24, 0.2, 0.02), (-0.3, 0.3, 0.33, 0.24, 0.04),
                              (0.0, 0.27, 0.32, 0.22, 0.04), (0.3, 0.2, 0.24, 0.18, 0.02), (0.5, 0.12, 0.14, 0.11, 0.0)], [BODY, LIGHT], belly=0.55)
    head = [
        tube("neck", [(0, -0.04, -0.12), (0, 0.0, 0.04)], [0.17, 0.14], BODY, sides=10),
        blob("skull", (0, 0.02, 0.14), (0.13, 0.12, 0.15), BODY, seg=12, rings=8),
        tube("snout", [(0, 0.0, 0.2), (0, -0.04, 0.34), (0, -0.06, 0.44)], [(0.09, 0.08), (0.06, 0.05), (0.025, 0.022)], BODY, sides=9),
        blob("nose", (0, -0.06, 0.455), (0.024, 0.02, 0.016), PINK, seg=6, rings=4),
        blob("teeth", (0, -0.1, 0.4), (0.022, 0.02, 0.01), TUSK, seg=6, rings=4),
    ]
    for s in (-1, 1):
        head.append(blob("ear", (s * 0.1, 0.15, 0.1), (0.075, 0.08, 0.025), BODY, seg=10, rings=6, rot=R(0, s * -25, 0)))
        head.append(blob("ear_in", (s * 0.103, 0.15, 0.113), (0.05, 0.055, 0.01), PINK, seg=8, rings=5, rot=R(0, s * -25, 0)))
        for k in (-1, 1):
            head.append(tube("whisker", [(s * 0.04, -0.05, 0.4), (s * 0.16, -0.05 + k * 0.03, 0.38)], [0.004, 0.002], DARK, sides=3))
    head += eyes((0, 0.06, 0.25), 0.075, 0.025)
    lf = leg("rat_leg_f", h - 0.2, 0.07, 0.045, 0.04, BODY, claws=True, toe=0.04)
    lb = leg("rat_leg_b", h - 0.14, 0.12, 0.06, 0.045, BODY, knee=0.08, hock=0.06, claws=True, toe=0.06)
    tail = tube("rat_tail", [(0, 0, 0), (0, -0.12, -0.2), (0.06, -0.24, -0.5), (-0.02, -0.28, -0.8), (0.04, -0.3, -1.05)], [0.05, 0.04, 0.03, 0.018, 0.006], PINK, sides=7)
    beast("rat", h, (0, 0.06, 0.48), (0.16, -0.2, 0.32), (0.18, -0.14, -0.4), (0, 0.04, -0.66),
          body, L.join("rat_head", head), lf, lb, tail)
rat()

# ---------------- toad (drawn big; squat, wide, warty)
def toad():
    h = 0.5
    def warts(p):
        k = 1 + 0.05 * max(0.0, math.sin(p.x * 13) * math.sin(p.y * 11) * math.sin(p.z * 12))
        return Vector((p.x * k, p.y * k, max(p.z, -0.55) * k))
    body = blob("toad_body", (0, 0.0, -0.05), (0.52, 0.32, 0.5), BODY, seg=18, rings=12, deform=warts)
    L.zone_where(body, LIGHT, lambda c, n: c.z < -0.12)
    bumps = [blob("wart", (0.35 * math.cos(a), 0.2 + 0.05 * math.sin(a * 2), 0.3 * math.sin(a) - 0.1), (0.05, 0.035, 0.05), DARK, seg=6, rings=4) for a in [i * 0.9 for i in range(7)]]
    head = [
        blob("head", (0, 0.0, 0.16), (0.45, 0.2, 0.28), BODY, seg=16, rings=10, deform=lambda p: Vector((p.x, p.y, max(p.z, -0.5)))),
        tube("mouth", [(-0.4, -0.04, 0.12), (-0.2, -0.06, 0.38), (0, -0.065, 0.43), (0.2, -0.06, 0.38), (0.4, -0.04, 0.12)], 0.012, MOUTH, sides=4),
    ]
    for s in (-1, 1):
        head.append(blob("eyebump", (s * 0.22, 0.17, 0.2), (0.11, 0.1, 0.1), BODY, seg=10, rings=7))
        head.append(blob("eye", (s * 0.25, 0.2, 0.24), (0.07, 0.065, 0.06), AMBER, seg=10, rings=6))
        head.append(blob("pupil", (s * 0.26, 0.21, 0.295), (0.05, 0.018, 0.012), EYE, seg=8, rings=4))
    lf = L.join("toad_leg_f", [tube("arm", [(0, 0.05, 0), (0.06, -0.12, 0.06), (0.08, -0.33, 0.1)], [0.08, 0.06, 0.045], BODY, sides=8),
                               blob("hand", (0.09, -0.355, 0.14), (0.08, 0.025, 0.08), BODY, seg=8, rings=5)])
    lb = L.join("toad_leg_b", [blob("haunch", (0.06, -0.06, -0.05), (0.17, 0.15, 0.24), BODY, seg=12, rings=8),
                               tube("shin", [(0.12, -0.1, 0.12), (0.16, -0.25, 0.1), (0.14, -0.36, 0.02)], [0.07, 0.05, 0.04], BODY, sides=8),
                               blob("foot", (0.16, -0.38, 0.12), (0.1, 0.025, 0.14), BODY, seg=8, rings=5)])
    beast("toad", h, (0, 0.06, 0.32), (0.34, -0.12, 0.26), (0.32, -0.1, -0.22), (0, 0, -0.5),
          L.join("toad_body", [body] + bumps), L.join("toad_head", head), lf, lb, None)
toad()

# ================================================================== birds
# body (body joint), head (head joint), leg (right; mirrored), tail. Two legs: fl / fr only.
def bird(name, h, head, legp, tail, body, head_m, leg_m, tail_m):
    SPEC[name] = dict(h=h, head=head, fl=legp, bl=None, tail=tail, bird=True)
    keep(name + "_body", body); keep(name + "_head", head_m); keep(name + "_leg_f", leg_m); keep(name + "_tail", tail_m)

def bird_leg(name, length, mat=BEAK, thick=0.025):
    return L.join(name, [tube("shank", [(0, 0.04, 0), (0, -length * 0.5, 0.02), (0, -length + 0.02, 0)], [thick * 1.4, thick, thick * 0.9], mat, sides=6)]
                  + [tube("toe", [(0, -length + 0.015, 0), (k * 0.06, -length + 0.008, 0.1)], [0.016, 0.008], mat, sides=5) for k in (-1, 0, 1)]
                  + [tube("toe", [(0, -length + 0.015, 0), (0, -length + 0.008, -0.07)], [0.014, 0.006], mat, sides=5)])

def folded_wing(s, c, length, width, mat, tipmat):
    """A wing folded along the bird's side: a feathered slab from the shoulder back past the rump."""
    bits = [blob("wing", (s * c[0], c[1], c[2]), (0.05, width, length), mat, seg=10, rings=7, rot=R(-8, s * 6, s * 8))]
    for k in range(3):
        bits.append(blob("primary", (s * (c[0] + 0.01), c[1] - width * 0.2 - k * 0.025, c[2] - length * (0.75 + k * 0.12)), (0.03, width * 0.5, length * 0.35), tipmat, seg=8, rings=5, rot=R(-12, s * 4, 0)))
    return bits

def chicken():
    body = [blob("body", (0, 0, 0), (0.27, 0.25, 0.34), BODY, seg=16, rings=10, deform=lambda p: Vector((p.x, p.y + 0.12 * max(0, -p.z), p.z))),
            blob("breast", (0, -0.03, 0.15), (0.22, 0.2, 0.2), BODY, seg=12, rings=8)]
    for s in (-1, 1): body += folded_wing(s, (0.24, 0.05, -0.04), 0.24, 0.14, BODY, DARK2)
    head = [tube("neck", [(0, -0.1, -0.08), (0, 0.04, -0.02), (0, 0.14, 0.02)], [0.12, 0.09, 0.075], BODY, sides=9),
            blob("head", (0, 0.2, 0.04), (0.085, 0.09, 0.1), BODY, seg=10, rings=7),
            cone("beak", (0, 0.19, 0.12), (0, 0.17, 0.2), 0.035, BEAK, sides=6),
            blob("wattle", (0, 0.12, 0.13), (0.025, 0.04, 0.02), COMB, seg=6, rings=4)]
    for k in range(4):
        head.append(blob("comb", (0, 0.29 + 0.012 * (k % 2), 0.08 - k * 0.045), (0.018, 0.04, 0.03), COMB, seg=6, rings=4))
    head += eyes((0, 0.215, 0.09), 0.06, 0.014, EYE, glint=False)
    tail = L.join("chicken_tail", [blob("fan", (0, 0.1, -0.06), (0.04, 0.17, 0.1), BODY, seg=8, rings=6, rot=R(-30, 0, 0)),
                                   blob("fan2", (0.05, 0.06, -0.04), (0.03, 0.13, 0.08), DARK2, seg=8, rings=5, rot=R(-25, 0, 12)),
                                   blob("fan3", (-0.05, 0.06, -0.04), (0.03, 0.13, 0.08), DARK2, seg=8, rings=5, rot=R(-25, 0, -12))])
    bird("chicken", 0.55, (0, 0.22, 0.22), (0.1, -0.2, 0.0), (0, 0.12, -0.3),
         L.join("chicken_body", body), L.join("chicken_head", head), bird_leg("chicken_leg_f", 0.35), tail)
chicken()

def crow():   # a big dark carrion bird
    body = [blob("body", (0, 0, 0), (0.22, 0.22, 0.4), BODY, seg=16, rings=10, deform=lambda p: Vector((p.x, p.y, p.z * (1 + 0.15 * max(0, -p.z))))),
            blob("breast", (0, -0.02, 0.2), (0.19, 0.19, 0.18), BODY, seg=12, rings=8)]
    for s in (-1, 1): body += folded_wing(s, (0.2, 0.06, -0.08), 0.34, 0.15, DARK2, DARK)
    head = [tube("neck", [(0, -0.08, -0.06), (0, 0.06, 0.02), (0, 0.14, 0.06)], [0.13, 0.1, 0.085], BODY, sides=9),
            blob("head", (0, 0.18, 0.08), (0.09, 0.09, 0.11), BODY, seg=10, rings=7),
            tube("beak", [(0, 0.18, 0.15), (0, 0.16, 0.26), (0, 0.12, 0.33)], [(0.04, 0.045), (0.025, 0.028), (0.004, 0.004)], NOSE, sides=7),
            blob("hackles", (0, 0.1, 0.04), (0.1, 0.06, 0.1), DARK2, seg=8, rings=5)]
    head += eyes((0, 0.2, 0.14), 0.06, 0.016, RED_EYE, glint=False)
    tail = blob("crow_tail", (0, 0.02, -0.16), (0.12, 0.03, 0.2), DARK, seg=10, rings=6, rot=R(-12, 0, 0))
    bird("crow", 0.55, (0, 0.16, 0.3), (0.09, -0.2, 0.02), (0, 0.04, -0.36),
         L.join("crow_body", body), L.join("crow_head", head), bird_leg("crow_leg_f", 0.35, NOSE, 0.022), tail)
crow()

def heron():   # a tall wading bird: long legs, an S-shaped neck and a dagger beak
    body = [blob("body", (0, 0, 0), (0.2, 0.2, 0.36), BODY, seg=16, rings=10, rot=R(-14, 0, 0))]
    for s in (-1, 1): body += folded_wing(s, (0.18, 0.06, -0.06), 0.32, 0.14, DARK2, DARK)
    head = [tube("neck", [(0, -0.06, -0.04), (0, 0.1, 0.06), (0, 0.24, 0.0), (0, 0.36, -0.02), (0, 0.46, 0.04)], [0.1, 0.06, 0.05, 0.048, 0.05], LIGHT, sides=8),
            blob("head", (0, 0.5, 0.07), (0.065, 0.065, 0.09), BODY, seg=10, rings=7),
            tube("beak", [(0, 0.5, 0.13), (0, 0.48, 0.28), (0, 0.46, 0.4)], [(0.025, 0.03), (0.015, 0.018), (0.002, 0.002)], BEAK, sides=6),
            tube("plume", [(0, 0.53, 0.04), (0, 0.55, -0.08), (0, 0.5, -0.18)], [0.015, 0.01, 0.003], DARK, sides=5)]
    head += eyes((0, 0.515, 0.12), 0.045, 0.012, AMBER, glint=False)
    tail = blob("heron_tail", (0, -0.02, -0.12), (0.1, 0.03, 0.14), DARK2, seg=8, rings=5, rot=R(10, 0, 0))
    bird("heron", 0.95, (0, 0.1, 0.24), (0.08, -0.15, 0.0), (0, -0.02, -0.32),
         L.join("heron_body", body), L.join("heron_head", head), bird_leg("heron_leg_f", 0.8, BEAK, 0.02), tail)
heron()

# ================================================================== the stranger shapes
# Same joints as CreatureShapes.cs; each part is in its joint's frame.

def crawl_leg(name, reach, body_h, thick, mat=BODY, hair=False):
    """A jointed leg for the right side: out and up to the knee, then down to the ground (as CrawlLeg)."""
    up = reach * 0.35
    k = (reach * 0.5, up, 0); f = (reach, -body_h, 0)
    bits = [tube("upper", [(0.0, 0.0, 0), (k[0] * 0.5, k[1] * 0.75, 0), k], [thick * 0.75, thick * 0.65, thick * 0.55], mat, sides=7),
            blob("knee", k, (thick * 0.6,) * 3, DARK, seg=7, rings=5),
            tube("lower", [k, (k[0] + (f[0] - k[0]) * 0.4, k[1] + (f[1] - k[1]) * 0.4, 0), (f[0] - 0.01, f[1] + 0.06, 0), f], [thick * 0.55, thick * 0.48, thick * 0.3, thick * 0.12], mat, sides=7)]
    if hair:
        for t in (0.25, 0.5, 0.75):
            p = (k[0] + (f[0] - k[0]) * t, k[1] + (f[1] - k[1]) * t, 0)
            bits.append(cone("hair", p, (p[0] + 0.04, p[1] + 0.03, 0.03), 0.01, DARK, sides=3))
    return keep(name, L.join(name, bits))

crawl_leg("crawl_leg", 0.62, 0.42, 0.075)
crawl_leg("spider_leg", 1.05, 0.6, 0.08, hair=True)

# ---------------- scorpion and crab
def plated(name, c, r, mat, plates=5, axis_z=True):
    """A shell with ridges across it: an ellipsoid whose surface steps a little at each plate edge."""
    def ridge(p):
        t = (p.y if axis_z else p.x)      # Blender y = Unity z
        k = 1 + 0.035 * math.cos(t * plates * math.pi) ** 8
        return Vector((p.x * k, p.y, p.z * k))
    return blob(name, c, r, mat, seg=16, rings=10, deform=ridge)

def scorpion():
    keep("scorpion_body", L.join("scorpion_body", [plated("shell", (0, 0, 0), (0.31, 0.17, 0.5), BODY, 6),
                                                    blob("under", (0, -0.06, 0), (0.27, 0.1, 0.46), DARK, seg=12, rings=6)]
                                 + [blob("plate", (0, 0.11, 0.25 - i * 0.2), (0.27 - i * 0.025, 0.08, 0.1), DARK2 if i % 2 else BODY, seg=10, rings=6) for i in range(4)]))
    keep("scorpion_head", L.join("scorpion_head", [blob("face", (0, 0, 0), (0.2, 0.11, 0.15), BODY, seg=12, rings=8),
                                                    blob("mandibles", (0, -0.04, 0.13), (0.09, 0.04, 0.06), DARK, seg=8, rings=5)]
                                 + eyes((0, 0.1, 0.08), 0.06, 0.028, EYE) + eyes((0, 0.09, 0.03), 0.11, 0.018, EYE, glint=False)))
    keep("scorpion_arm", L.join("scorpion_arm", [tube("arm", [(0, 0, -0.02), (0, 0.03, 0.2), (0, 0.05, 0.42)], [0.065, 0.055, 0.06], BODY, sides=8),
                                                  blob("elbow", (0, 0.03, 0.2), (0.06, 0.06, 0.06), DARK, seg=8, rings=5)]))
    def claw(name, big):
        k = 1.35 if big else 1.0
        return keep(name, L.join(name, [blob("palm", (0, 0, 0.13 * k), (0.12 * k, 0.09 * k, 0.17 * k), BODY, seg=12, rings=8),
                                        tube("pincer", [(0.06 * k, 0, 0.24 * k), (0.085 * k, 0.0, 0.36 * k), (0.06 * k, 0, 0.48 * k)], [0.045 * k, 0.035 * k, 0.006], DARK, sides=7),
                                        tube("pincer", [(-0.06 * k, 0, 0.24 * k), (-0.07 * k, 0.0, 0.34 * k), (-0.04 * k, 0, 0.44 * k)], [0.04 * k, 0.03 * k, 0.006], DARK, sides=7)]))
    claw("scorpion_claw", False)
    # a tail joint: a rounded segment 0.25 long; the game scales it for each joint along the tail
    keep("scorpion_tail", L.join("scorpion_tail", [blob("seg", (0, 0, 0.125), (0.1, 0.1, 0.15), BODY, seg=10, rings=7, deform=lambda p: Vector((p.x, p.y * (1 + 0.1 * p.y), p.z))),
                                                    blob("ring", (0, 0, 0.235), (0.085, 0.085, 0.03), DARK, seg=10, rings=4)]))
    keep("scorpion_sting", L.join("scorpion_sting", [blob("bulb", (0, 0, 0.1), (0.1, 0.1, 0.13), DARK, seg=10, rings=7),
                                                      tube("sting", [(0, -0.02, 0.18), (0, -0.07, 0.28), (0, -0.16, 0.32)], [0.04, 0.025, 0.003], STING, sides=6)]))
    # crab: wide flat shell, stalked eyes, a heavy claw
    keep("crab_body", L.join("crab_body", [blob("shell", (0, 0, 0), (0.56, 0.2, 0.38), BODY, seg=18, rings=10, deform=lambda p: Vector((p.x * (1 + 0.06 * math.cos(p.x * 9)), p.y, max(p.z, -0.5)))),
                                           blob("under", (0, -0.08, 0), (0.48, 0.1, 0.32), LIGHT, seg=12, rings=6)]
                                + [cone("spike", (s * 0.45, 0.06, 0.18 - i * 0.12), (s * 0.58, 0.08, 0.2 - i * 0.12), 0.035, DARK, sides=5) for s in (-1, 1) for i in range(3)]))
    keep("crab_head", L.join("crab_head", [blob("mouth", (0, -0.02, 0.02), (0.14, 0.07, 0.08), DARK, seg=10, rings=6)]
                                + [tube("stalk", [(s * 0.08, 0.02, 0.02), (s * 0.1, 0.14, 0.05)], [0.022, 0.016], BODY, sides=6) for s in (-1, 1)]
                                + [blob("eye", (s * 0.1, 0.16, 0.055), (0.035, 0.035, 0.035), EYE, seg=8, rings=5) for s in (-1, 1)]))
    claw("crab_claw", True)
scorpion()

# ---------------- spider
def spider():
    def pattern(c, n):     # a pale mark down the back of the abdomen
        return c.z > 0.1 and abs(c.x) < 0.12 + 0.05 * math.sin(c.y * 14)
    abd = blob("abdomen", (0, 0.16, -0.48), (0.43, 0.38, 0.5), BODY, seg=16, rings=11, deform=lambda p: Vector((p.x, p.y * (1 + 0.1 * p.y), p.z)))
    L.zone_where(abd, LIGHT, pattern)
    keep("spider_body", L.join("spider_body", [abd, blob("thorax", (0, 0, 0.18), (0.25, 0.17, 0.28), DARK, seg=12, rings=8),
                                               blob("waist", (0, 0.05, -0.04), (0.12, 0.1, 0.12), DARK, seg=8, rings=5)]
                                + [cone("bristle", (0.3 * math.cos(a), 0.16 + 0.3 * math.sin(a) * 0.9, -0.62 - 0.15 * math.cos(a * 2)), (0.36 * math.cos(a), 0.16 + 0.37 * math.sin(a) * 0.9, -0.66 - 0.15 * math.cos(a * 2)), 0.015, DARK, sides=3) for a in [0.4 + i * 0.35 for i in range(7)]]))
    head = [blob("skull", (0, 0, 0), (0.16, 0.13, 0.15), DARK, seg=12, rings=8)]
    head += eyes((0, 0.07, 0.12), 0.055, 0.032, RED_EYE) + eyes((0, 0.11, 0.07), 0.11, 0.022, RED_EYE, glint=False) + eyes((0, 0.13, 0.02), 0.04, 0.016, RED_EYE, glint=False)
    for s in (-1, 1):
        head.append(blob("chelicera", (s * 0.055, -0.07, 0.12), (0.05, 0.07, 0.05), BODY, seg=8, rings=5))
        head.append(tube("fang", [(s * 0.055, -0.12, 0.15), (s * 0.045, -0.19, 0.17), (s * 0.025, -0.22, 0.13)], [0.02, 0.012, 0.002], TUSK, sides=5))
        head.append(tube("palp", [(s * 0.1, -0.03, 0.1), (s * 0.16, 0.02, 0.22), (s * 0.15, -0.1, 0.3)], [0.025, 0.02, 0.015], BODY, sides=6))
    keep("spider_head", L.join("spider_head", head))
spider()

# ---------------- beetle
def beetle():
    shine = lambda c, n: n.z > 0.75 and abs(c.x) > 0.06 and abs(c.x) < 0.16     # a glossy streak down each wing case
    cases = []
    for s in (-1, 1):
        w = blob("wingcase", (s * 0.13, 0.1, -0.14), (0.3, 0.31, 0.55), BODY, seg=14, rings=10, rot=R(0, 0, -s * 6),
                 deform=lambda p: Vector((p.x, p.y, max(p.z, -0.45))))
        L.zone_where(w, LIGHT, shine)
        cases.append(w)
    keep("beetle_body", L.join("beetle_body", cases + [blob("seam", (0, 0.39, -0.14), (0.018, 0.03, 0.5), DARK, seg=6, rings=4),
                                                       blob("collar", (0, 0.08, 0.4), (0.3, 0.22, 0.16), DARK2, seg=12, rings=8),
                                                       blob("belly", (0, -0.1, -0.1), (0.26, 0.12, 0.45), DARK, seg=10, rings=6)]))
    head = [blob("skull", (0, 0, 0), (0.18, 0.13, 0.15), DARK, seg=12, rings=8),
            tube("horn", [(0, 0.08, 0.1), (0, 0.18, 0.22), (0, 0.3, 0.26), (0, 0.36, 0.2)], [0.05, 0.04, 0.025, 0.004], DARK, sides=7)]
    for s in (-1, 1):
        head.append(tube("mandible", [(s * 0.07, -0.06, 0.12), (s * 0.1, -0.06, 0.22), (s * 0.03, -0.07, 0.28)], [0.025, 0.018, 0.004], CLAW, sides=5))
        head.append(tube("antenna", [(s * 0.08, 0.06, 0.1), (s * 0.18, 0.16, 0.2), (s * 0.22, 0.22, 0.32)], [0.01, 0.008, 0.012], DARK, sides=4))
    head += eyes((0, 0.06, 0.09), 0.13, 0.03, AMBER)
    keep("beetle_head", L.join("beetle_head", head))
beetle()

# ---------------- serpent: a segment the game scales per joint (0.27 long), and the head
def serpent():
    def scales(c, n): return n.z < -0.55        # pale belly scales
    def band(c, n): return n.z > 0.6 and math.sin(c.y * 40) > 0.4    # dark bands across the back
    seg = blob("serpent_seg", (0, 0, 0.13), (0.5, 0.5, 0.26), BODY, seg=12, rings=8)
    L.zone_where(seg, LIGHT, scales); L.zone_where(seg, DARK, band)
    keep("serpent_seg", seg)
    head = [blob("skull", (0, 0.0, 0.14), (0.17, 0.1, 0.22), BODY, seg=14, rings=9, deform=lambda p: Vector((p.x * (1 - 0.25 * max(0, p.y)), p.y, p.z * (0.8 if p.z < 0 else 1)))),
            blob("jaw", (0, -0.05, 0.13), (0.14, 0.05, 0.19), LIGHT, seg=10, rings=6),
            tube("tongue", [(0, -0.04, 0.32), (0, -0.045, 0.42), (0, -0.04, 0.48)], [0.012, 0.01, 0.004], COMB, sides=4)]
    for s in (-1, 1):
        head.append(tube("fork", [(0, -0.04, 0.47), (s * 0.03, -0.04, 0.52)], [0.006, 0.002], COMB, sides=3))
        head.append(blob("brow", (s * 0.09, 0.07, 0.2), (0.05, 0.03, 0.07), DARK, seg=8, rings=5))
    head += eyes((0, 0.06, 0.24), 0.1, 0.03, AMBER)
    keep("serpent_head", L.join("serpent_head", head))
serpent()

# ---------------- wyrm (a small dragon)
def wyrm():
    body = zloft("wyrm_torso", [(-0.76, 0.12, 0.12, 0.12, 0.0), (-0.6, 0.3, 0.27, 0.26, 0.02), (-0.2, 0.36, 0.33, 0.32, 0.0),
                                (0.2, 0.36, 0.34, 0.32, 0.0), (0.55, 0.28, 0.28, 0.26, 0.04), (0.74, 0.16, 0.17, 0.16, 0.08)], [BODY, LIGHT], belly=0.55, n=16)
    spines = [cone("spine", (0, 0.3 - abs(i - 2) * 0.02, 0.5 - i * 0.25), (0, 0.48 - abs(i - 2) * 0.03, 0.42 - i * 0.25), 0.06, DARK, sides=5) for i in range(6)]
    keep("wyrm_body", L.join("wyrm_body", [body] + spines))
    def neckseg(c, n): return n.z < -0.5
    ns = blob("wyrm_neck", (0, 0, 0.12), (0.5, 0.5, 0.25), BODY, seg=12, rings=8)     # scaled per joint by the game
    L.zone_where(ns, LIGHT, neckseg)
    ns_spike = cone("spike", (0, 0.42, 0.1), (0, 0.6, 0.02), 0.08, DARK, sides=5)
    keep("wyrm_neck", L.join("wyrm_neck", [ns, ns_spike]))
    head = [blob("skull", (0, 0.02, 0.08), (0.19, 0.15, 0.2), BODY, seg=14, rings=9),
            tube("snout", [(0, 0.02, 0.16), (0, 0.0, 0.32), (0, -0.01, 0.44)], [(0.13, 0.1), (0.1, 0.08), (0.075, 0.06)], BODY, sides=10),
            tube("jaw", [(0, -0.08, 0.1), (0, -0.09, 0.3), (0, -0.08, 0.42)], [(0.11, 0.045), (0.08, 0.035), (0.05, 0.03)], LIGHT, sides=8)]
    for s in (-1, 1):
        head.append(tube("horn", [(s * 0.1, 0.14, 0.0), (s * 0.14, 0.24, -0.12), (s * 0.15, 0.28, -0.26)], [0.04, 0.028, 0.005], HORN, sides=7))
        head.append(blob("nostril", (s * 0.04, 0.05, 0.445), (0.015, 0.012, 0.01), NOSE, seg=6, rings=4))
        for k in range(3):
            head.append(cone("tooth", (s * (0.06 - k * 0.012), -0.04, 0.38 - k * 0.07), (s * (0.06 - k * 0.012), -0.1, 0.38 - k * 0.07), 0.012, TUSK, sides=4))
        head.append(cone("frill", (s * 0.15, 0.04, -0.04), (s * 0.27, 0.1, -0.14), 0.04, DARK, sides=5))
    head += eyes((0, 0.1, 0.2), 0.11, 0.03, AMBER)
    keep("wyrm_head", L.join("wyrm_head", head))
    # wing (right; the joint already turns it out and up): a bony arm with skin webbing between fingers
    wing = [tube("arm", [(0, 0, 0), (0.3, 0.06, 0.06), (0.62, 0.1, -0.02)], [0.07, 0.05, 0.035], DARK, sides=7)]
    tips = [(0.95, 0.06, -0.12), (0.85, 0.02, -0.42), (0.62, -0.02, -0.62)]
    for t in tips: wing.append(tube("finger", [(0.62, 0.1, -0.02), t], [0.03, 0.008], DARK, sides=5))
    bm = bmesh.new()
    pts = [U(0.05, 0.0, -0.05), U(0.62, 0.1, -0.02)] + [U(*t) for t in tips] + [U(0.25, -0.03, -0.5)]
    vs = [bm.verts.new(p) for p in pts]
    root = vs[0]
    order = [1, 2, 3, 4, 5]
    for a, b in zip(order, order[1:]):
        bm.faces.new((root, vs[a], vs[b]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    skin = L.new_obj("webbing", bm, [LIGHT])
    L.solidify(skin, 0.012)
    wing.append(skin)
    keep("wyrm_wing", L.join("wyrm_wing", wing))
    keep("wyrm_leg", L.join("wyrm_leg", [blob("haunch", (0, -0.06, 0), (0.15, 0.24, 0.2), BODY, seg=12, rings=8),
                                          tube("leg", [(0, -0.2, 0.02), (0, -0.4, 0.06), (0, -0.56, 0.0)], [0.09, 0.07, 0.06], BODY, sides=8),
                                          blob("foot", (0, -0.6, 0.05), (0.08, 0.04, 0.11), DARK, seg=8, rings=5)]
                                 + [cone("claw", (k * 0.04, -0.6, 0.13), (k * 0.05, -0.63, 0.2), 0.018, CLAW, sides=4) for k in (-1, 0, 1)]))
    ts = blob("wyrm_tail", (0, 0, 0.16), (0.5, 0.5, 0.3), BODY, seg=12, rings=8)
    L.zone_where(ts, LIGHT, lambda c, n: n.z < -0.5)
    keep("wyrm_tail", L.join("wyrm_tail", [ts, cone("spike", (0, 0.4, 0.14), (0, 0.6, 0.06), 0.08, DARK, sides=5)]))
    keep("wyrm_barb", L.join("wyrm_barb", [cone("barb", (0, 0, 0.0), (0, 0, 0.3), 0.08, DARK, sides=6)]
                             + [cone("fin", (0, 0, 0.05), (s * 0.12, 0.0, -0.06), 0.03, DARK, sides=4) for s in (-1, 1)]))
wyrm()

# ---------------- golem: rough stone slabs (the glowing core stays the game's own)
def rock(name, c, r, mat, seed=0, rot=None, seg=8, rings=6):
    def rough(p):
        k = 1 + 0.09 * math.sin(p.x * 7.1 + seed) * math.sin(p.y * 6.3 + seed * 2) + 0.06 * math.sin(p.z * 9.7 + seed * 3)
        q = Vector((math.copysign(abs(p.x) ** 0.55, p.x), math.copysign(abs(p.y) ** 0.55, p.y), math.copysign(abs(p.z) ** 0.55, p.z)))   # boxier
        return q * k
    ob = L.blob(name, (0, 0, 0), (r[0], r[2], r[1]), [mat], seg=seg, rings=rings, deform=rough)
    ob.data.shade_flat()
    return bake(ob, rot, c)

def golem():
    cracks = lambda c, n: abs(math.sin(c.x * 11 + c.z * 7)) < 0.07
    chest = rock("chest", (0, 0.22, 0), (0.48, 0.34, 0.29), BODY, 1, R(4, 0, 0))
    L.zone_where(chest, CORE, cracks)
    keep("golem_body", L.join("golem_body", [rock("hips", (0, -0.22, 0), (0.29, 0.14, 0.21), DARK, 2), chest,
                                             rock("back", (0.14, 0.44, -0.22), (0.26, 0.26, 0.16), LIGHT, 3, R(-18, 12, 8)),
                                             rock("moss", (-0.12, 0.54, -0.06), (0.2, 0.06, 0.16), DARK2, 4)]
                                 + [rock("shoulder", (s * 0.58, 0.48, 0), (0.19, 0.18, 0.22), LIGHT, 5 + s, R(0, 0, s * 16)) for s in (-1, 1)]))
    keep("golem_head", L.join("golem_head", [rock("skull", (0, 0.06, 0), (0.18, 0.16, 0.18), BODY, 7, R(0, 8, 0)),
                                             rock("brow", (0, 0.13, 0.12), (0.17, 0.05, 0.07), DARK, 8)]
                                 + [blob("eye", (s * 0.08, 0.08, 0.17), (0.035, 0.025, 0.02), CORE, seg=6, rings=4) for s in (-1, 1)]))
    keep("golem_arm", L.join("golem_arm", [rock("upper", (0, -0.26, 0), (0.12, 0.26, 0.12), DARK, 9),
                                           rock("fist", (0, -0.68, 0.04), (0.18, 0.24, 0.19), BODY, 10, R(0, 10, 0))]
                                 + [rock("knuckle", (k * 0.08, -0.86, 0.12), (0.05, 0.05, 0.05), LIGHT, 11 + k) for k in (-1, 0, 1)]))
    keep("golem_leg", L.join("golem_leg", [rock("shin", (0, -0.34, 0), (0.15, 0.32, 0.16), BODY, 12),
                                           rock("foot", (0, -0.68, 0.06), (0.19, 0.09, 0.24), DARK, 13)]))
golem()

# ---------------- spirit: a figure from the waist up trailing into a wisp (drawn glowing by the game)
def spirit():
    trail = tube("trail", [(0, 0.1, 0), (0, -0.15, -0.03), (0.06, -0.45, -0.08), (-0.04, -0.7, -0.12), (0.05, -0.88, -0.1)], [0.28, 0.22, 0.14, 0.07, 0.01], LIGHT, sides=12)
    keep("spirit_body", L.join("spirit_body", [blob("chest", (0, 0.26, 0), (0.3, 0.3, 0.2), BODY, seg=14, rings=9, deform=lambda p: Vector((p.x * (1 + 0.2 * p.z), p.y, p.z)))
                                               , trail, blob("collar", (0, 0.5, -0.02), (0.22, 0.06, 0.15), LIGHT, seg=10, rings=6)]))
    keep("spirit_head", L.join("spirit_head", [blob("skull", (0, 0.0, 0), (0.15, 0.18, 0.15), LIGHT, seg=12, rings=9),
                                               tube("flame", [(0, 0.1, -0.03), (0, 0.24, -0.06), (0, 0.38, -0.12)], [0.12, 0.08, 0.005], LIGHT, sides=9)]
                                 + [blob("eye", (s * 0.065, 0.03, 0.13), (0.035, 0.022, 0.015), EYE, seg=8, rings=5) for s in (-1, 1)]))
    keep("spirit_arm", L.join("spirit_arm", [tube("arm", [(0, 0, 0), (0, -0.3, 0.02), (0, -0.52, 0.0)], [0.09, 0.07, 0.05], BODY, sides=8),
                                             blob("hand", (0, -0.6, 0), (0.07, 0.09, 0.05), LIGHT, seg=8, rings=6)]
                                 + [cone("finger", (k * 0.03, -0.65, 0.0), (k * 0.045, -0.76, 0.02), 0.015, LIGHT, sides=4) for k in (-1, 0, 1)]))
spirit()

# ---------------- flyer: a raptor with its wings out (they beat about the shoulder)
def flyer():
    keep("flyer_body", L.join("flyer_body", [blob("torso", (0, 0, 0), (0.21, 0.2, 0.42), BODY, seg=14, rings=9, rot=R(-12, 0, 0)),
                                             blob("ruff", (0, 0.1, 0.36), (0.17, 0.14, 0.11), PALE, seg=10, rings=6)]
                                 + [tube("talon", [(s * 0.1, -0.16, 0.04), (s * 0.1, -0.28, 0.06), (s * 0.1, -0.34, 0.12)], [0.03, 0.025, 0.012], BEAK, sides=6) for s in (-1, 1)]))
    keep("flyer_head", L.join("flyer_head", [blob("skull", (0, 0, 0), (0.1, 0.1, 0.12), PINK, seg=10, rings=7),
                                             tube("beak", [(0, 0.0, 0.08), (0, -0.01, 0.17), (0, -0.06, 0.21)], [(0.035, 0.04), (0.02, 0.025), (0.004, 0.004)], NOSE, sides=7)]
                                 + eyes((0, 0.03, 0.06), 0.07, 0.016, AMBER, glint=False)))
    wing = [blob("inner", (0.34, 0, 0), (0.34, 0.03, 0.24), BODY, seg=12, rings=6)]
    for i in range(6):
        wing.append(blob("feather", (0.7 + i * 0.05, -0.005, 0.14 - i * 0.075), (0.25, 0.018, 0.05), DARK if i < 4 else DARK2, seg=8, rings=4, rot=R(0, -8 + i * 9, 0)))
    for i in range(4):
        wing.append(blob("covert", (0.38 + i * 0.1, 0.02, -0.12), (0.06, 0.015, 0.1), DARK2, seg=6, rings=4))
    keep("flyer_wing", L.join("flyer_wing", wing))
    keep("flyer_tail", L.join("flyer_tail", [blob("fan", (0, 0, -0.16), (0.17, 0.02, 0.17), DARK, seg=10, rings=6)]
                                 + [blob("band", (0, 0.01, -0.28), (0.15, 0.02, 0.025), PALE, seg=8, rings=4)]))
flyer()

# ------------------------------------------------------------------ export
os.makedirs(OUT, exist_ok=True)
total = {}
for name, (ob, shade) in parts.items():
    total[name] = L.export_part(ob, os.path.join(OUT, name + ".bytes"), shade)
print("PARTS", len(parts))
for k, v in total.items(): print(f"  {k:18} {v}")

def fmt(v): return " ".join(f"{x:.3f}" for x in v)
with open(os.path.join(OUT, "rigs.txt"), "w", newline="\n") as f:
    f.write("# species: body height, then joints (Unity x y z, from the body joint); written by Tools/Blender/creatures.py\n")
    for k, s in SPEC.items():
        line = f"{k} h {s['h']:.3f} head {fmt(s['head'])} fl {fmt(s['fl'])}"
        if s.get('bl'): line += f" bl {fmt(s['bl'])}"
        if s.get('tail'): line += f" tail {fmt(s['tail'])}"
        if s.get('bird'): line += " bird"
        f.write(line + "\n")

# ------------------------------------------------------------------ preview: beasts and birds assembled as the game does
def inst(src, at, scale=(1, 1, 1), coll=None):
    o = bpy.data.objects.new(src + "_p", parts[src][0].data)
    o.location = at; o.scale = Vector((scale[0], scale[2], scale[1]))
    coll.objects.link(o)
    return o

if PREVIEW:
    coll = bpy.data.collections.new("preview"); bpy.context.scene.collection.children.link(coll)
    names = list(SPEC.keys())
    for i, k in enumerate(names):
        s = SPEC[k]
        x0 = (i % 6) * 2.2 - 5.5; z0 = -(i // 6) * 2.6
        body = U(x0, s['h'], z0)
        inst(k + "_body", body, coll=coll)
        inst(k + "_head", body + U(*s['head']), coll=coll)
        for key, part in (("fl", "_leg_f"), ("bl", "_leg_b")):
            if not s.get(key): continue
            p = s[key]
            inst(k + part, body + U(p[0], p[1], p[2]), coll=coll)
            inst(k + part, body + U(-p[0], p[1], p[2]), (-1, 1, 1), coll)
        if s.get('tail') and (k + "_tail") in parts: inst(k + "_tail", body + U(*s['tail']), coll=coll)
    for o in parts.values(): o[0].hide_render = True
    os.makedirs(PREVIEW, exist_ok=True)
    L.preview(os.path.join(PREVIEW, "beasts.png"), [], views=((30, 18),), size=(1900, 1000), center=(0, -2.0, 0.5), dist=14, lens=50)
    for o in parts.values(): o[0].hide_render = False
    bpy.data.collections.remove(coll)
    for o in list(bpy.data.objects):
        if o.name.endswith("_p"): bpy.data.objects.remove(o)
bpy.ops.wm.save_as_mainfile(filepath=BLEND)
print("SAVED", BLEND)
