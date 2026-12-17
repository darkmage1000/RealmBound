"""
RealmBound character parts, modelled in Blender and exported for the game's character rig.

Run (does not touch any Blender you have open):
  blender -b --factory-startup --python Tools/Blender/characters.py -- [--preview <dir>]

Writes Assets/RealmBound/Resources/Models/Characters/<part>.bytes and saves Tools/Blender/characters.blend.
Each part sits in the same joint frame, at the same size, as the procedural piece it replaces in
Game/Characters/CharacterRig.cs, so the rig's joints and animations are unchanged. Blender +Y is the
character's front, +X its right, +Z up.

Hair, beards, hoods and helmets are shells over a copy of the head: where they end, the shell dips under
the skin instead of stopping at a cut edge, so hairlines and openings are smooth curves.

Budget: a dressed adventurer is about 4,000 triangles (many share the screen on a phone).
"""
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import rb_lib as L

ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(ROOT, "Assets", "RealmBound", "Resources", "Models", "Characters")
BLEND = os.path.join(HERE, "characters.blend")
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
PREVIEW = argv[argv.index("--preview") + 1] if "--preview" in argv else None

L.reset()

# ------------------------------------------------------------------ colour zones (defaults are only for previews)
SKIN = L.mat("skin", "#e0ac84")
SKIN_D = L.mat("skin*0.93", "#d09c76")
CLOTH = L.mat("cloth", "#2f5a8a")
CLOTH_D = L.mat("cloth*0.8", "#25486e")
CLOTH_DD = L.mat("cloth*0.68", "#203d5e")
LEATHER = L.mat("leather", "#4a3220")
LEATHER_L = L.mat("leather*1.3", "#60412a")
LEATHER_D = L.mat("leather*0.6", "#2c1e13")
BUCKLE = L.mat("buckle", "#d9b44a")
HAIR = L.mat("hair", "#4a2e1a")
HAIR_D = L.mat("hair*0.75", "#382314")
EYE = L.mat("eye_white", "#f4f0e8")
IRIS = L.mat("iris", "#2a2420")
BROW = L.mat("brow", "#3a2a1a")
MOUTH = L.mat("mouth", "#9a5444")
METAL = L.mat("metal", "#8a8d91")
METAL_D = L.mat("metal*0.7", "#606366")
METAL_L = L.mat("metal*1.18", "#a3a6ab")
APRON = L.mat("apron", "#5a3a22")
APRON_D = L.mat("apron*0.75", "#432b19")
PAINT = L.mat("paint", "#5a6a8a")

parts = {}      # name -> (object, shade function)

def keep(name, ob, shade=None):
    ob.name = name
    parts[name] = (ob, shade if shade is not None else L.top_light())
    return ob

def smooth(a, b, x):
    t = max(0.0, min(1.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)

# ------------------------------------------------------------------ torso
def torso_rings(fem, plate=False):
    g = 1.04 if plate else 1.0     # plate sits a little proud of the cloth
    w = 0.92 if fem else 1.0
    spec = [  # height, half width, front depth, back depth
        (-0.03, 0.160 * (0.94 if fem else 1), 0.105, 0.100),
        (0.04, 0.162 * (0.9 if fem else 1), 0.108, 0.101),
        (0.12, 0.172 * (0.93 if fem else 1), 0.116, 0.106),
        (0.2, 0.188 * w, 0.128, 0.113),
        (0.25, 0.196 * w, 0.133, 0.116),
        (0.3, 0.207 * w, 0.138 if not fem else 0.134, 0.120),
        (0.34, 0.216 * w, 0.135, 0.12),
        (0.38, 0.226 * w, 0.128, 0.120),
        (0.425, 0.234 * w, 0.114, 0.113),
        (0.465, 0.222 * w, 0.1, 0.098),
        (0.495, 0.18 * w, 0.082, 0.08),
        (0.52, 0.1, 0.064, 0.062),
    ]
    def bust(z):
        if not fem: return None
        k = math.exp(-((z - 0.3) / 0.05) ** 2) * 0.1
        return lambda a: 1 + k * (math.exp(-((a - math.pi / 2 - 0.42) / 0.3) ** 2) + math.exp(-((a - math.pi / 2 + 0.42) / 0.3) ** 2)) if math.sin(a) > 0 else 1
    rows = [L.ring(20 if fem else 16, x * g, 0, front=f * g, back=b * g, square=0.28, z=z, shape=bust(z)) for z, x, f, b in spec]
    return rows

def torso(name, fem, plate):
    main = METAL if plate else CLOTH
    ob = L.loft(name + "_body", torso_rings(fem, plate), [main], cap_bottom=True, cap_top=True)
    bits = [ob]
    collar_m = METAL_D if plate else CLOTH_D
    bits.append(L.loft(name + "_collar", [L.ring(12, 0.086, 0.074, z=0.46), L.ring(12, 0.082, 0.071, z=0.505), L.ring(12, 0.074, 0.064, z=0.53)], [collar_m], cap_top=False, cap_bottom=False))
    if plate:
        bits.append(L.tube_along(name + "_keel", [(0, 0.115, 0.06), (0, 0.146, 0.2), (0, 0.148, 0.32), (0, 0.125, 0.42)], [0.01, 0.014, 0.014, 0.009], [METAL_L], sides=5))
        bits.append(L.loft(name + "_fauld", [L.ring(16, 0.17, 0, front=0.116, back=0.108, square=0.28, z=-0.025), L.ring(16, 0.175, 0, front=0.12, back=0.112, square=0.28, z=0.045)], [METAL_D], cap_top=False, cap_bottom=False))
        bits.append(L.loft(name + "_gorget", [L.ring(14, 0.15, 0.1, z=0.44), L.ring(14, 0.112, 0.086, z=0.49), L.ring(14, 0.09, 0.075, z=0.518)], [METAL_D], cap_top=False, cap_bottom=False))
        for sx in (-1, 1):
            for z in (0.12, 0.24, 0.36):
                bits.append(L.blob(name + "_rivet", (sx * 0.15, 0.112 if z < 0.3 else 0.112, z), (0.01, 0.007, 0.01), [METAL_L], seg=6, rings=3))
    else:
        bits.append(L.tube_along(name + "_laces", [(-0.034, 0.088, 0.49), (0, 0.114, 0.41), (0.034, 0.088, 0.49)], [0.006, 0.007, 0.006], [CLOTH_DD], sides=4))
    return keep(name, L.join(name, bits))

torso("torso_m", False, False)
torso("torso_f", True, False)
torso("torso_plate_m", False, True)
torso("torso_plate_f", True, True)

# ------------------------------------------------------------------ hems and robe: cloth falling from the waist, with folds
def skirt(name, length, flare, folds=6, steps=3, sides=24):
    rings_ = []
    BELT = 0.07   # straight under the belt, then the cloth flares out below it
    for i in range(-1, steps + 1):
        t = max(0.0, i / steps)
        z = 0.0 if i < 0 else -BELT - (length - BELT) * t
        # the top follows the torso inside the belt; the back deepens fast enough to cover the thighs
        rx = 0.168 + flare * t ** 1.2
        front = 0.112 + flare * 0.9 * t
        back = 0.106 + flare * 1.1 * t ** 0.9
        amp = 0.05 * t
        rings_.append(L.ring(sides, rx, 0, front=front, back=back, square=0.28 - 0.16 * t, z=z, phase=0.13, shape=lambda a, amp=amp: 1 + amp * math.sin(a * folds)))
    ob = L.loft(name, rings_, [CLOTH], cap_top=False, cap_bottom=False)
    L.solidify(ob, 0.012, inner_mat=1)
    ob.data.materials.append(CLOTH_DD)
    L.zone_where(ob, CLOTH_D, lambda c, n: c.z < -length + 0.03 and abs(n.z) > 0.6)
    return keep(name, ob)

skirt("hem_m", 0.15, 0.045, steps=2)
skirt("hem_f", 0.21, 0.06, steps=2)
skirt("robe", 0.88, 0.16, folds=8, steps=6, sides=28)

# ------------------------------------------------------------------ belt, pelvis, neck
def belt():
    band = L.loft("belt_band", [L.ring(16, 0.181, 0, front=0.124, back=0.117, square=0.28, z=-0.065), L.ring(16, 0.184, 0, front=0.127, back=0.119, square=0.28, z=-0.005)], [LEATHER], cap_top=False, cap_bottom=False)
    frame = L.box("buckle", (0, 0.132, -0.035), (0.066, 0.016, 0.056), [BUCKLE], bevel=0.007, segments=1)
    inner = L.box("buckle_in", (0, 0.139, -0.035), (0.034, 0.006, 0.028), [LEATHER])
    pouch = L.box("pouch", (0.16, 0.04, -0.09), (0.05, 0.07, 0.08), [LEATHER_L], bevel=0.014, segments=2)
    flap = L.box("pouch_flap", (0.161, 0.045, -0.06), (0.054, 0.074, 0.028), [LEATHER], bevel=0.01, segments=1)
    return keep("belt", L.join("belt", [band, frame, inner, pouch, flap]))
belt()

keep("pelvis", L.blob("pelvis", (0, 0, 0.0), (0.17, 0.112, 0.105), [CLOTH], seg=12, rings=6, deform=lambda p: Vector((p.x, p.y, p.z * 0.9 if p.z > 0 else max(p.z, -0.7)))))
keep("neck", L.loft("neck", [L.ring(10, 0.058, 0.054, z=-0.05), L.ring(10, 0.05, 0.047, z=0.0), L.ring(10, 0.047, 0.045, z=0.055)], [SKIN], cap_top=False, cap_bottom=False))

# ------------------------------------------------------------------ head
def head_shape(p):
    x, y, z = p.x, p.y, p.z
    if z < 0:   # jaw narrows to a chin
        x *= 1 - 0.30 * (-z) ** 1.4
        if y < 0: y *= 1 - 0.12 * (-z) ** 2
    if y > 0.55:  # a flatter face
        y = 0.55 + (y - 0.55) * 0.55
    if y < 0 and z > -0.3:  # fuller back of the skull
        y *= 1.08
    if y > 0.3 and -0.25 < z < 0.15 and abs(x) > 0.55:   # cheekbones
        x *= 1.04
    if y > 0.3 and 0.2 < z < 0.42 and abs(x) < 0.65:     # brow
        y *= 1.05
    if z < -0.75 and y > 0.2:                             # chin forward
        y *= 1.06
    return Vector((x, y, z))

HEAD_C = Vector((0, -0.004, 0.165)); HEAD_R = (0.126, 0.142, 0.152)

HEAD_SEG, HEAD_RINGS = 22, 14

def head_base(name, seg=HEAD_SEG, rings=HEAD_RINGS):
    return L.blob(name, HEAD_C, HEAD_R, [SKIN], seg=seg, rings=rings, deform=head_shape)

head = head_base("head_skull")
nose = L.tube_along("nose", [(0, 0.128, 0.19), (0, 0.15, 0.155), (0, 0.164, 0.128), (0, 0.155, 0.115)], [(0.011, 0.011), (0.014, 0.014), (0.02, 0.018), (0.016, 0.012)], [SKIN], sides=7)
ears = [L.blob("ear", (sx * 0.124, -0.012, 0.155), (0.022, 0.035, 0.048), [SKIN_D], seg=8, rings=5, deform=lambda p: Vector((p.x, p.y + 0.15 * p.z, p.z))) for sx in (-1, 1)]
keep("head", L.join("head", [head, nose] + ears))

# the face features sit on the head's surface (found by casting rays at it)
probe = head_base("probe", 40, 26)
bpy.context.view_layer.update()
def on_face(x, z, out=0.0):
    hit, loc, nor, _ = probe.ray_cast(Vector((x, 0.5, z)), Vector((0, -1, 0)))
    return ((loc + nor * out) if hit else Vector((x, 0.13, z))), (nor if hit else Vector((0, 1, 0)))

face = []
for sx in (-1, 1):
    p, n = on_face(sx * 0.047, 0.168)
    face.append(L.blob("eye", tuple(p + n * 0.002), (0.022, 0.008, 0.014), [EYE], seg=8, rings=5))
    face.append(L.blob("iris", tuple(p + n * 0.008), (0.0105, 0.004, 0.0115), [IRIS], seg=6, rings=4))
    pts = [tuple(on_face(sx * (0.047 + t * 0.026), 0.198 + (0.004 if t == 0 else (0.0 if t * sx < 0 else -0.004)), 0.006)[0]) for t in (-1, 0, 1)]
    face.append(L.tube_along("brow", pts, [0.006, 0.0075, 0.005], [BROW], sides=4))
mp = [tuple(on_face(x, 0.083 + (0.003 if abs(x) > 0.02 else 0), 0.002)[0]) for x in (-0.028, -0.012, 0.0, 0.012, 0.028)]
face.append(L.tube_along("mouth", mp, [0.004, 0.0055, 0.006, 0.0055, 0.004], [MOUTH], sides=4))
keep("face", L.join("face", face), shade=lambda c, n: 1.0)

# ------------------------------------------------------------------ shells over the head: hair, beard, hood, helm
def shell(name, amount, thick, material, seg=HEAD_SEG, rings=HEAD_RINGS, under=0.01, extra=None):
    """A copy of the head pushed out by thick * amount(co) (0..1, smooth); where amount is 0 it sinks
    `under` below the skin, so its edge is a smooth line on the face. Faces that are entirely under the
    skin are dropped. extra(co) adds more height (volume on top of the hair)."""
    ob = head_base(name, seg, rings)
    L.set_zone(ob, material)
    offs = []
    for v in ob.data.vertices:
        d = v.co - HEAD_C
        nrm = Vector((d.x / HEAD_R[0] ** 2, d.y / HEAD_R[1] ** 2, d.z / HEAD_R[2] ** 2)).normalized()
        a = amount(v.co)
        off = -under + (thick + under + (extra(v.co) if extra else 0.0)) * a
        offs.append(off)
        v.co = v.co + nrm * off
    ob.data.update()
    bm = bmesh.new(); bm.from_mesh(ob.data)
    bm.verts.ensure_lookup_table()
    gone = [f for f in bm.faces if all(offs[v.index] < -under * 0.6 for v in f.verts)]
    bmesh.ops.delete(bm, geom=gone, context='FACES')
    bm.to_mesh(ob.data); bm.free(); ob.data.update()
    return ob

def hairline(front=0.245, side=0.175, back=0.06, soft=0.014):
    def amt(c):
        a = math.atan2(c.y - HEAD_C.y, abs(c.x) + 1e-6)          # +pi/2 front, 0 side, -pi/2 back
        if a >= 0: line = side + (front - side) * (a / (math.pi / 2)) ** 1.5
        else: line = side + (back - side) * (-a / (math.pi / 2)) ** 0.8
        return smooth(line - soft, line + soft * 0.4, c.z)
    return amt

def topvol(h):
    return lambda co: h * max(0.0, (co.z - 0.2) / 0.11)

hair_shade = lambda c, n: 0.8 + 0.28 * max(0.0, min(1.0, (c.z - 0.05) / 0.3))
hairs = {}
# 1: short with a side-swept fringe
hairs["hair1"] = [shell("hair1_cap", hairline(), 0.012, HAIR, extra=topvol(0.014)),
                  L.tube_along("fringe", [(-0.1, 0.1, 0.262), (-0.04, 0.13, 0.258), (0.03, 0.132, 0.245), (0.09, 0.108, 0.225)], [(0.03, 0.016), (0.034, 0.018), (0.028, 0.015), (0.014, 0.009)], [HAIR], sides=6)]
# 2: tied back in a tail
hairs["hair2"] = [shell("hair2_cap", hairline(0.25, 0.19, 0.1), 0.01, HAIR, extra=topvol(0.006)),
                  L.blob("tie", (0, -0.154, 0.175), (0.03, 0.025, 0.028), [HAIR_D], seg=8, rings=5),
                  L.tube_along("tail", [(0, -0.16, 0.175), (0, -0.19, 0.12), (0, -0.195, 0.05), (0, -0.18, -0.02), (0, -0.165, -0.06)], [0.03, 0.034, 0.028, 0.018, 0.006], [HAIR], sides=7)]
# 3: long, past the shoulders, parted in the middle
hairs["hair3"] = [shell("hair3_cap", hairline(0.25, 0.12, -0.02), 0.016, HAIR, extra=topvol(0.01)),
                  L.tube_along("long_back", [(0, -0.1, 0.24), (0, -0.155, 0.13), (0, -0.165, 0.02), (0, -0.152, -0.1)], [(0.12, 0.045), (0.13, 0.05), (0.124, 0.04), (0.1, 0.018)], [HAIR], sides=10)] + \
                 [L.tube_along("lock", [(sx * 0.116, 0.045, 0.22), (sx * 0.134, 0.05, 0.12), (sx * 0.13, 0.052, 0.02), (sx * 0.118, 0.05, -0.05)], [0.025, 0.027, 0.02, 0.008], [HAIR], sides=6) for sx in (-1, 1)]
# 4: cropped flat top
hairs["hair4"] = [shell("hair4_cap", hairline(0.25, 0.18, 0.09), 0.01, HAIR),
                  L.box("flattop", (0, -0.008, 0.29), (0.212, 0.242, 0.075), [HAIR], bevel=0.03, segments=2)]
# 5: short hair and a full beard with a moustache
def beard_amt(c):
    jaw = smooth(0.145, 0.115, c.z) * smooth(-0.06, -0.02, c.y)
    burns = smooth(0.09, 0.11, abs(c.x)) * smooth(0.2, 0.17, c.z) * smooth(-0.05, -0.02, c.y)
    lips = smooth(0.04, 0.028, abs(c.x)) * smooth(0.055, 0.068, c.z) * smooth(0.108, 0.096, c.z)
    return max(jaw, burns) * (1 - lips)
hairs["hair5"] = [shell("hair5_cap", hairline(0.26, 0.19, 0.09), 0.009, HAIR, extra=topvol(0.004)),
                  shell("beard", beard_amt, 0.014, HAIR, extra=lambda co: 0.03 * max(0.0, (0.09 - co.z) / 0.1)),
                  L.tube_along("tache", [(-0.05, 0.13, 0.086), (-0.02, 0.152, 0.1), (0.02, 0.152, 0.1), (0.05, 0.13, 0.086)], [0.008, 0.012, 0.012, 0.008], [HAIR], sides=6)]
# 6: shaved sides and a crest
hairs["hair6"] = [shell("hair6_cap", hairline(0.25, 0.19, 0.08), 0.004, HAIR_D),
                  L.tube_along("crest", [(0, 0.11, 0.27), (0, 0.04, 0.33), (0, -0.05, 0.335), (0, -0.13, 0.27), (0, -0.155, 0.19)], [(0.022, 0.03), (0.024, 0.05), (0.024, 0.05), (0.022, 0.04), (0.018, 0.02)], [HAIR], sides=5)]
for k, objs in hairs.items():
    keep(k, L.join(k, objs), shade=hair_shade)

# ------------------------------------------------------------------ arms and hands (smooth-shaded, no subdivision: cheap)
def limb(name, spec, material, cuff=None, n=9):
    rings_ = [L.ring(n, r, r * squash, z=z) for z, r, squash in spec]
    return L.loft(name, rings_, [material] + ([cuff[0]] if cuff else []), face_mat=(lambda i, j, c: 1 if (cuff and c.z < cuff[1]) else 0))

keep("sleeve", limb("sleeve", [(0.07, 0.022, 1), (0.05, 0.058, 1), (0.015, 0.073, 0.97), (-0.04, 0.072, 0.95), (-0.12, 0.065, 0.92), (-0.2, 0.06, 0.92), (-0.245, 0.064, 0.94), (-0.275, 0.067, 0.95), (-0.305, 0.06, 0.95)], CLOTH, cuff=(CLOTH_D, -0.24)))
keep("forearm", limb("forearm", [(0.045, 0.026, 1), (0.025, 0.048, 1), (-0.01, 0.053, 0.96), (-0.08, 0.05, 0.9), (-0.17, 0.042, 0.86), (-0.24, 0.035, 0.85), (-0.275, 0.03, 0.85)], SKIN, n=8))

def hand():
    palm = L.box("palm", (0, 0.004, -0.03), (0.046, 0.072, 0.07), [SKIN], bevel=0.018, segments=1)
    fingers = L.tube_along("fingers", [(-0.004, -0.034, -0.066), (-0.012, 0.0, -0.072), (-0.004, 0.036, -0.066)], [0.026, 0.027, 0.024], [SKIN], sides=7)
    knuckles = [L.tube_along("knuckles", [(0.019, -0.03, -0.05), (0.021, 0.0, -0.052), (0.019, 0.03, -0.05)], 0.012, [SKIN_D], sides=5)]
    thumb = L.tube_along("thumb", [(-0.016, 0.03, -0.005), (-0.024, 0.05, -0.03), (-0.018, 0.05, -0.052)], [0.015, 0.013, 0.011], [SKIN], sides=6)
    return keep("hand", L.join("hand", [palm, fingers, thumb] + knuckles))
hand()

# ------------------------------------------------------------------ legs and boots
keep("thigh", limb("thigh", [(0.05, 0.05, 1), (0.025, 0.088, 0.94), (-0.04, 0.094, 0.93), (-0.14, 0.092, 0.92), (-0.26, 0.086, 0.9), (-0.36, 0.077, 0.92), (-0.44, 0.07, 0.95)], CLOTH, n=10))
keep("shin", limb("shin", [(0.04, 0.04, 1), (0.012, 0.072, 1), (-0.05, 0.075, 1.06), (-0.13, 0.07, 1.06), (-0.22, 0.06, 1.0), (-0.3, 0.056, 1.0)], CLOTH, n=10))

def boot():
    shaft = L.loft("shaft", [L.ring(10, 0.064, 0.062, z=-0.43), L.ring(10, 0.066, 0.064, z=-0.36), L.ring(10, 0.068, 0.066, z=-0.3)], [LEATHER], cap_top=False, cap_bottom=False)
    cuff = L.loft("cuff", [L.ring(10, 0.07, 0.068, z=-0.31), L.ring(10, 0.079, 0.077, z=-0.29), L.ring(10, 0.082, 0.08, z=-0.25), L.ring(10, 0.075, 0.073, z=-0.24)], [LEATHER_L], cap_top=False, cap_bottom=False)
    def foot_shape(p):
        z = max(p.z, -0.55)
        x = p.x * (1 - 0.18 * max(0.0, p.y))      # narrower at the toe
        if p.y > 0.5: z += 0.15 * (p.y - 0.5)       # toe turns up a little
        return Vector((x, p.y, z))
    foot = L.blob("foot", (0, 0.04, -0.428), (0.064, 0.128, 0.05), [LEATHER], seg=12, rings=7, deform=foot_shape)
    sole = L.box("sole", (0, 0.036, -0.466), (0.118, 0.236, 0.016), [LEATHER_D], bevel=0.006, segments=1)
    heel = L.box("heel", (0, -0.05, -0.472), (0.1, 0.07, 0.026), [LEATHER_D], bevel=0.005)
    return keep("boot", L.join("boot", [shaft, cuff, foot, sole, heel]))
boot()

# ------------------------------------------------------------------ apron, pauldron
def apron():
    rows = 7
    pts = []
    for i in range(rows + 1):
        t = i / rows
        z = 0.34 - 0.72 * t
        y = 0.142 + 0.03 * t + (0.012 if 0.15 < t < 0.45 else 0)
        w = 0.135 + 0.035 * t
        pts.append([Vector((x * w, y - 0.04 * x * x, z)) for x in (-1, -0.5, 0, 0.5, 1)])
    bm = bmesh.new()
    vs = [[bm.verts.new(p) for p in row] for row in pts]
    for i in range(rows):
        for j in range(4):
            bm.faces.new((vs[i][j], vs[i + 1][j], vs[i + 1][j + 1], vs[i][j + 1]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        if f.normal.y < 0: f.normal_flip()
    ob = L.new_obj("apron_sheet", bm, [APRON, APRON_D])
    L.solidify(ob, 0.01, inner_mat=1)
    strap = L.tube_along("strap", [(-0.13, 0.135, 0.34), (-0.085, 0.02, 0.5), (0, -0.05, 0.53), (0.085, 0.02, 0.5), (0.13, 0.135, 0.34)], 0.009, [APRON_D], sides=4)
    ties = L.tube_along("ties", [(-0.16, 0.13, 0.02), (-0.2, 0.0, 0.03), (-0.13, -0.12, 0.03), (0, -0.13, 0.03), (0.13, -0.12, 0.03), (0.2, 0.0, 0.03), (0.16, 0.13, 0.02)], 0.008, [APRON_D], sides=4)
    pocket = L.box("pocket", (0.0, 0.17, -0.05), (0.12, 0.01, 0.09), [APRON_D], bevel=0.006)
    return keep("apron", L.join("apron", [ob, strap, ties, pocket]))
apron()

def pauldron():
    # a rounded shoulder dome with a rolled rim and rivets (right shoulder; mirrored for the left)
    def dome(p):
        z = max(p.z, -0.35)
        return Vector((p.x, p.y, z))
    shell_ = L.blob("shell", (0.012, 0, -0.005), (0.118, 0.128, 0.09), [METAL], seg=14, rings=8, deform=dome)
    rim = []
    for i in range(15):
        a = -math.pi * 0.95 + i * (math.pi * 0.95 * 2) / 14
        rim.append((0.012 + 0.118 * 0.94 * math.cos(a) * 1.0 + 0.012, 0.128 * 0.94 * math.sin(a), -0.005 - 0.09 * 0.35 - 0.002))
    rim = [p for p in rim if p[0] > -0.06]
    roll = L.tube_along("roll", rim, 0.012, [METAL_D], sides=5)
    rivets = [L.blob("rivet", (0.07, y, 0.045), (0.011, 0.011, 0.011), [METAL_L], seg=6, rings=3) for y in (-0.06, 0.06)]
    return keep("pauldron", L.join("pauldron", [shell_, roll] + rivets))
pauldron()

# ------------------------------------------------------------------ headwear
def helm():
    def skull_amt(c):
        # a cap down to the brow at the front, over the ears at the sides, to the nape at the back
        a = math.atan2(c.y - HEAD_C.y, abs(c.x) + 1e-6)
        line = 0.17 + (0.205 - 0.17) * max(0.0, a / (math.pi / 2)) ** 1.5 if a >= 0 else 0.17 + (0.07 - 0.17) * (-a / (math.pi / 2)) ** 0.8
        return smooth(line - 0.012, line + 0.004, c.z)
    def cheek_amt(c):
        return smooth(0.06, 0.085, abs(c.x)) * smooth(0.03, 0.06, c.z) * smooth(0.21, 0.19, c.z) * smooth(0.125, 0.1, c.y) * smooth(-0.05, -0.02, c.y)
    skull = shell("helm_skull", skull_amt, 0.026, METAL, extra=lambda co: 0.004 * max(0.0, (co.z - 0.25) / 0.06))
    cheeks = shell("helm_cheeks", cheek_amt, 0.024, METAL)
    band = L.loft("helm_band", [L.ring(22, 0.148, 0, front=0.163, back=0.168, z=0.168, cy=-0.004), L.ring(22, 0.151, 0, front=0.166, back=0.171, z=0.215, cy=-0.004)], [METAL_D], cap_top=False, cap_bottom=False)
    L.solidify(band, 0.006)
    nose_g = L.box("noseguard", (0, 0.172, 0.15), (0.024, 0.012, 0.1), [METAL_D], bevel=0.005)
    comb = L.tube_along("comb", [(0, 0.15, 0.24), (0, 0.06, 0.335), (0, -0.06, 0.34), (0, -0.15, 0.25)], [(0.009, 0.016), (0.011, 0.028), (0.011, 0.028), (0.009, 0.015)], [METAL_D], sides=5)
    rivets = [L.blob("rivet", (math.sin(a) * 0.168, -0.004 + math.cos(a) * 0.173, 0.192), (0.01, 0.01, 0.01), [METAL_L], seg=6, rings=3) for a in (-1.0, -0.5, 0.5, 1.0, 2.3, -2.3, 3.14)]
    return keep("helm", L.join("helm", [skull, cheeks, band, nose_g, comb] + rivets))
helm()

def hood():
    def opening(c):   # 1 inside the oval round the face (front only)
        e = (c.x / 0.102) ** 2 + ((c.z - 0.135) / 0.135) ** 2
        return smooth(1.05, 0.9, e) * smooth(0.0, 0.05, c.y)
    def amt(c):
        o = opening(c)
        return (1 - o) * (1 + 0.55 * 4 * o * (1 - o))     # a rolled lip where the cloth turns in round the face
    shell_ = shell("hood_shell", amt, 0.032, CLOTH, extra=lambda co: 0.012 * max(0.0, (co.z - 0.2) / 0.1))
    drape = L.loft("drape", [L.ring(18, 0.112, 0, front=0.108, back=0.13, z=0.05), L.ring(18, 0.13, 0, front=0.118, back=0.142, z=-0.02), L.ring(18, 0.19, 0, front=0.13, back=0.145, square=0.3, z=-0.085), L.ring(18, 0.228, 0, front=0.128, back=0.14, square=0.35, z=-0.14)], [CLOTH], cap_top=False, cap_bottom=False)
    L.solidify(drape, 0.01)
    point = L.tube_along("hood_point", [(0, -0.15, 0.25), (0, -0.21, 0.19), (0, -0.235, 0.11)], [0.045, 0.028, 0.006], [CLOTH], sides=7)
    return keep("hood", L.join("hood", [shell_, drape, point]))
TAU = math.tau
hood()

def wizardhat():
    brim = L.loft("brim", [L.ring(22, 0.17, 0.17, z=0.205), L.ring(22, 0.28, 0.28, z=0.21, shape=lambda a: 1 + 0.03 * math.sin(a * 5)), L.ring(22, 0.29, 0.29, z=0.198, shape=lambda a: 1 + 0.03 * math.sin(a * 5))], [CLOTH], cap_top=False, cap_bottom=False)
    L.solidify(brim, 0.012)
    cone = L.tube_along("cone", [(0, -0.005, 0.205), (0, -0.01, 0.3), (0, -0.03, 0.42), (0, -0.08, 0.52), (0, -0.15, 0.56), (0, -0.2, 0.545)], [0.165, 0.135, 0.095, 0.055, 0.022, 0.006], [CLOTH], sides=12)
    band = L.loft("hatband", [L.ring(16, 0.168, 0.168, z=0.215, cy=-0.005), L.ring(16, 0.155, 0.155, z=0.265, cy=-0.006)], [CLOTH_DD], cap_top=False, cap_bottom=False)
    star = L.blob("star", (0.0, 0.15, 0.245), (0.022, 0.008, 0.022), [BUCKLE], seg=5, rings=3)
    return keep("wizardhat", L.join("wizardhat", [brim, cone, band, star]))
wizardhat()

# ------------------------------------------------------------------ shield (left arm, face pointing out to -X)
def shield():
    def outline(v):  # half width (across, along Y) at height v in -1..1: a heater shield
        if v > -0.05: return 1.0
        t = (-0.05 - v) / 0.95
        return max(0.0, math.cos(t * math.pi / 2) ** 0.8)
    nu, nv = 6, 9
    H, W, B = 0.26, 0.2, 0.035
    front, backs = [], []
    bm = bmesh.new()
    for i in range(nv + 1):
        v = 1 - 2 * i / nv
        w = outline(v)
        rf, rb = [], []
        for j in range(nu + 1):
            u = -1 + 2 * j / nu
            y = u * w * W; z = v * H
            bulge = B * (1 - (u * w) ** 2) * (1 - 0.3 * (v * v))
            rf.append(bm.verts.new((-bulge - 0.012, y, z)))
            rb.append(bm.verts.new((-bulge + 0.012, y, z)))
        front.append(rf); backs.append(rb)
    for i in range(nv):
        for j in range(nu):
            f = bm.faces.new((front[i][j], front[i + 1][j], front[i + 1][j + 1], front[i][j + 1])); f.material_index = 0
            f = bm.faces.new((backs[i][j], backs[i][j + 1], backs[i + 1][j + 1], backs[i + 1][j])); f.material_index = 2
    edge = [(i, 0) for i in range(nv)] + [(nv, j) for j in range(nu)] + [(i, nu) for i in range(nv, 0, -1)] + [(0, j) for j in range(nu, 0, -1)]
    for k in range(len(edge)):
        a, b = edge[k], edge[(k + 1) % len(edge)]
        f = bm.faces.new((front[a[0]][a[1]], backs[a[0]][a[1]], backs[b[0]][b[1]], front[b[0]][b[1]])); f.material_index = 1
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    face = L.new_obj("shield_face", bm, [PAINT, METAL, LEATHER], smooth=True, sharp_angle=60)
    rim_pts = [(-0.014, -outline(1 - 2 * i / nv) * W, (1 - 2 * i / nv) * H) for i in range(nv + 1)] + \
              [(-0.014, outline(1 - 2 * i / nv) * W, (1 - 2 * i / nv) * H) for i in range(nv, -1, -1)]
    rim = L.tube_along("rim", rim_pts, 0.011, [METAL], sides=5)
    boss = L.blob("boss", (-B - 0.02, 0, 0.03), (0.022, 0.06, 0.06), [BUCKLE], seg=10, rings=5)
    return keep("shield", L.join("shield", [face, rim, boss]))
shield()

# ------------------------------------------------------------------ cape (hangs from the shoulders down the back)
def cape():
    rows, cols = 7, 8
    bm = bmesh.new(); vs = []
    for i in range(rows + 1):
        t = i / rows
        z = 0.47 - 0.88 * t
        row = []
        for j in range(cols + 1):
            u = -1 + 2 * j / cols
            w = 0.2 + 0.07 * t
            fold = 0.014 * t * math.sin(u * 7.5)
            y = -0.13 - 0.05 * t - 0.03 * (1 - u * u) * (1 - t) + fold
            if t < 0.15: y += 0.05 * (0.15 - t) / 0.15 * (u * u)    # wraps round the shoulders at the top
            row.append(bm.verts.new((u * w, y, z)))
        vs.append(row)
    for i in range(rows):
        for j in range(cols):
            bm.faces.new((vs[i][j], vs[i][j + 1], vs[i + 1][j + 1], vs[i + 1][j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        if f.normal.y > 0: f.normal_flip()
    ob = L.new_obj("cape_sheet", bm, [CLOTH, CLOTH_D])
    L.solidify(ob, 0.014, inner_mat=1)
    roll = L.tube_along("cape_collar", [(-0.2, -0.08, 0.47), (-0.1, -0.135, 0.5), (0.1, -0.135, 0.5), (0.2, -0.08, 0.47)], 0.02, [CLOTH_D], sides=6)
    return keep("cape", L.join("cape", [ob, roll]))
cape()

# ------------------------------------------------------------------ goblin features
keep("goblin_nose", L.tube_along("goblin_nose", [(0, 0.13, 0.175), (0, 0.17, 0.15), (0, 0.205, 0.12), (0, 0.215, 0.095)], [0.022, 0.026, 0.018, 0.006], [SKIN], sides=7))
keep("goblin_ear", L.tube_along("goblin_ear", [(0.12, -0.01, 0.16), (0.18, -0.02, 0.19), (0.25, -0.04, 0.23), (0.29, -0.05, 0.25)], [(0.045, 0.012), (0.04, 0.011), (0.025, 0.008), (0.004, 0.003)], [SKIN], sides=6))

# ------------------------------------------------------------------ foes: what monsters shaped like people look like
# Heads replace the head and face (same Head joint frame); bones and bare parts replace the limb they sit on.
BONE = L.mat("bone", "#e6dfcb")
BONE_D = L.mat("bone*0.78", "#b4ae9e")
SOCKET = L.mat("socket", "#151012")
GLOW = L.mat("glow", "#9ad0ff")
TEETH = L.mat("teeth", "#efe6cc")
TUSK = L.mat("tusk", "#efe4c4")
HORN = L.mat("horn", "#d8ccb0")
FUR = L.mat("fur", "#d8dce0")
FUR_D = L.mat("fur*0.82", "#b1b4b8")
FACE_D = L.mat("face", "#4a4a58")
GILL = L.mat("skin*0.7", "#9c7860")
EYE_Y = L.mat("eye_yellow", "#e8c040")
STRAW = L.mat("straw", "#d8b850")
SACK = L.mat("sack", "#b89a6a")
STITCH = L.mat("stitch", "#3a2a1a")
HAT = L.mat("hat", "#5a4a30")

def bone(name, a, b, r, mat=BONE, knob=1.7):
    """A long bone from a to b with knobbly ends."""
    a, b = Vector(a), Vector(b)
    pts = [a, a.lerp(b, 0.15), a.lerp(b, 0.5), a.lerp(b, 0.85), b]
    return L.join(name, [L.tube_along(name, [tuple(p) for p in pts], [r * 1.2, r * 0.9, r * 0.75, r * 0.9, r * 1.2], [mat], sides=7),
                         L.blob("knob", tuple(a), (r * knob, r * knob, r * knob * 0.8), [mat], seg=8, rings=5),
                         L.blob("knob", tuple(b), (r * knob, r * knob, r * knob * 0.8), [mat], seg=8, rings=5)])

# ---------------- skeleton
def skull():
    def shape(p):
        q = head_shape(p)
        if q.z < -0.2: q.x *= 0.82; q.y *= 0.9            # the cheeks fall in under the cheekbones
        return q
    cran = L.blob("cranium", tuple(HEAD_C + Vector((0, -0.005, 0.01))), (0.118, 0.132, 0.13), [BONE], seg=18, rings=12, deform=shape)
    L.delete_faces(cran, lambda c: not (c.z < 0.075 and c.y > -0.02))   # open underneath for the jaw
    bits = [cran]
    for sx in (-1, 1):
        bits.append(L.blob("socket", (sx * 0.046, 0.108, 0.168), (0.034, 0.03, 0.03), [SOCKET], seg=10, rings=6))
        bits.append(L.blob("glow", (sx * 0.046, 0.128, 0.166), (0.011, 0.006, 0.011), [GLOW], seg=6, rings=4))
        bits.append(L.tube_along("cheekbone", [(sx * 0.09, 0.06, 0.13), (sx * 0.07, 0.1, 0.125), (sx * 0.03, 0.12, 0.118)], 0.012, [BONE], sides=5))
    bits.append(L.blob("nosehole", (0, 0.13, 0.122), (0.015, 0.012, 0.022), [SOCKET], seg=6, rings=4))
    jaw = L.tube_along("jaw", [(-0.08, -0.005, 0.12), (-0.07, 0.05, 0.06), (-0.035, 0.105, 0.045), (0.035, 0.105, 0.045), (0.07, 0.05, 0.06), (0.08, -0.005, 0.12)],
                       [0.014, 0.017, 0.02, 0.02, 0.017, 0.014], [BONE_D], sides=6)
    bits.append(jaw)
    for i in range(8):
        a = -0.75 + i * (1.5 / 7)
        x, y = math.sin(a) * 0.055, 0.075 + math.cos(a) * 0.045
        bits.append(L.box("tooth", (x, y, 0.09), (0.011, 0.008, 0.016), [TEETH]))
        bits.append(L.box("tooth", (x, y - 0.004, 0.066), (0.01, 0.008, 0.013), [TEETH]))
    return keep("skull", L.join("skull", bits), shade=lambda c, n: 0.86 + 0.2 * max(0.0, n.z))
skull()

def ribcage():
    bits = [L.tube_along("spine", [(0, -0.07, -0.04), (0, -0.085, 0.12), (0, -0.075, 0.3), (0, -0.06, 0.5)], [0.024, 0.022, 0.022, 0.02], [BONE_D], sides=6)]
    for k in range(10):   # vertebrae knobs down the back
        bits.append(L.blob("vert", (0, -0.1 + 0.005 * math.sin(k), -0.02 + k * 0.055), (0.02, 0.016, 0.014), [BONE], seg=6, rings=4))
    for k in range(6):
        z = 0.14 + k * 0.058
        rx = 0.13 + 0.05 * math.sin(math.pi * (k + 1) / 7.5)
        for sx in (-1, 1):
            pts = [(sx * 0.02, -0.08, z + 0.01), (sx * rx * 0.75, -0.07, z - 0.005), (sx * rx, 0.0, z - 0.025), (sx * rx * 0.82, 0.075, z - 0.045), (sx * 0.035, 0.1, z - 0.04)]
            bits.append(L.tube_along("rib", pts, [0.012, 0.012, 0.012, 0.011, 0.009], [BONE], sides=5))
    bits.append(L.tube_along("sternum", [(0, 0.1, 0.16), (0, 0.11, 0.3), (0, 0.1, 0.43)], [0.016, 0.02, 0.018], [BONE], sides=6))
    for sx in (-1, 1):
        bits.append(L.tube_along("collarbone", [(sx * 0.02, 0.09, 0.45), (sx * 0.13, 0.06, 0.47), (sx * 0.23, 0.0, 0.45)], [0.013, 0.014, 0.016], [BONE], sides=5))
        bits.append(L.blob("shoulderblade", (sx * 0.12, -0.1, 0.37), (0.065, 0.015, 0.08), [BONE_D], seg=8, rings=5))
    return keep("ribcage", L.join("ribcage", bits))
ribcage()

keep("bone_pelvis", L.join("bone_pelvis", [L.blob("hip", (sx * 0.07, -0.01, 0.0), (0.07, 0.04, 0.065), [BONE], seg=10, rings=6) for sx in (-1, 1)]
                                         + [L.blob("sacrum", (0, -0.05, 0.02), (0.04, 0.03, 0.06), [BONE_D], seg=8, rings=5)]))
keep("bone_neck", L.join("bone_neck", [L.blob("vert", (0, -0.01, -0.04 + k * 0.03), (0.022, 0.02, 0.012), [BONE], seg=6, rings=4) for k in range(4)]))
keep("bone_upper", bone("bone_upper", (0, 0, 0.0), (0, 0, -0.285), 0.022))
keep("bone_fore", L.join("bone_fore", [bone("radius", (0.01, 0.0, 0.0), (0.012, 0.008, -0.27), 0.014), bone("ulna", (-0.012, -0.004, 0.0), (-0.012, -0.006, -0.27), 0.013)]))
def bone_hand():
    bits = [L.box("palm", (0, 0.004, -0.03), (0.018, 0.06, 0.055), [BONE_D], bevel=0.006)]
    for k in range(4):
        y = -0.026 + k * 0.018
        bits.append(L.tube_along("finger", [(0, y, -0.055), (0, y, -0.085), (-0.016, y, -0.1), (-0.03, y, -0.09)], 0.0065, [BONE], sides=4))
    bits.append(L.tube_along("thumb", [(-0.01, 0.03, -0.01), (-0.022, 0.05, -0.035), (-0.03, 0.045, -0.055)], 0.007, [BONE], sides=4))
    return keep("bone_hand", L.join("bone_hand", bits))
bone_hand()
keep("bone_thigh", bone("bone_thigh", (0, 0, 0.0), (0, 0.01, -0.42), 0.03))
keep("bone_shin", L.join("bone_shin", [bone("tibia", (0.01, 0.0, 0.0), (0.01, 0.0, -0.41), 0.022), bone("fibula", (-0.022, -0.01, -0.01), (-0.02, -0.01, -0.4), 0.012)]))
def bone_foot():
    bits = [L.blob("heel", (0, -0.03, -0.445), (0.03, 0.04, 0.025), [BONE], seg=8, rings=5)]
    for k in range(4):
        x = -0.03 + k * 0.02
        bits.append(L.tube_along("toe", [(x * 0.5, 0.0, -0.44), (x, 0.08, -0.455), (x * 1.1, 0.14, -0.465)], [0.009, 0.007, 0.006], [BONE], sides=4))
    return keep("bone_foot", L.join("bone_foot", bits))
bone_foot()

# ---------------- bare chest and feet (trolls, yetis, ghouls, fish-folk)
def torso_bare():
    ob = L.loft("bare_body", torso_rings(False), [SKIN], cap_bottom=True, cap_top=True)
    bits = [ob]
    for sx in (-1, 1):
        bits.append(L.blob("pec", (sx * 0.08, 0.1, 0.34), (0.085, 0.045, 0.06), [SKIN], seg=10, rings=6))
        for k in range(3):
            bits.append(L.blob("ab", (sx * 0.038, 0.1, 0.07 + k * 0.065), (0.035, 0.022, 0.028), [SKIN_D], seg=6, rings=4))
    bits.append(L.blob("navel", (0, 0.112, 0.02), (0.008, 0.004, 0.01), [MOUTH], seg=5, rings=3))
    return keep("torso_bare", L.join("torso_bare", bits))
torso_bare()

def bare_foot():
    ankle = L.loft("ankle", [L.ring(10, 0.058, 0.056, z=-0.42), L.ring(10, 0.062, 0.06, z=-0.33), L.ring(10, 0.065, 0.063, z=-0.27)], [SKIN], cap_top=False, cap_bottom=False)
    foot = L.blob("foot", (0, 0.03, -0.44), (0.07, 0.12, 0.04), [SKIN], seg=12, rings=7, deform=lambda p: Vector((p.x * (1 + 0.15 * max(0, p.y)), p.y, max(p.z, -0.6))))
    toes = [L.blob("toe", (-0.045 + k * 0.03, 0.15, -0.455), (0.017, 0.024, 0.017), [SKIN_D], seg=6, rings=4) for k in range(4)]
    nails = [L.blob("nail", (-0.045 + k * 0.03, 0.172, -0.448), (0.01, 0.008, 0.006), [TUSK], seg=5, rings=3) for k in range(4)]
    return keep("bare_foot", L.join("bare_foot", [ankle, foot] + toes + nails))
bare_foot()

# ---------------- troll: a long drooping nose, a heavy jaw with tusks, a low brow, pointed ears
def troll_head():
    def shape(p):
        q = head_shape(p)
        if q.z < 0: q.x *= 1.25 + 0.2 * (-q.z); q.y *= 1.1        # a wide, heavy jaw
        if q.z > 0.45: q.z = 0.45 + (q.z - 0.45) * 0.6           # a low, flat skull
        return q
    h = L.blob("troll_skull", tuple(HEAD_C), HEAD_R, [SKIN], seg=20, rings=13, deform=shape)
    bits = [h,
            L.tube_along("brow", [(-0.1, 0.1, 0.21), (-0.04, 0.135, 0.205), (0.04, 0.135, 0.205), (0.1, 0.1, 0.21)], [0.025, 0.03, 0.03, 0.025], [SKIN_D], sides=6),
            L.tube_along("nose", [(0, 0.13, 0.19), (0, 0.17, 0.15), (0, 0.205, 0.1), (0, 0.205, 0.06), (0, 0.19, 0.045)], [0.024, 0.03, 0.036, 0.032, 0.018], [SKIN], sides=8),
            L.tube_along("lip", [(-0.075, 0.12, 0.06), (0, 0.155, 0.052), (0.075, 0.12, 0.06)], [0.014, 0.02, 0.014], [SKIN_D], sides=6)]
    for sx in (-1, 1):
        bits.append(L.blob("eye", (sx * 0.05, 0.118, 0.17), (0.017, 0.008, 0.012), [EYE_Y], seg=6, rings=4))
        bits.append(L.blob("pupil", (sx * 0.05, 0.125, 0.17), (0.006, 0.003, 0.008), [IRIS], seg=5, rings=3))
        bits.append(L.tube_along("tusk", [(sx * 0.06, 0.13, 0.04), (sx * 0.07, 0.15, 0.08), (sx * 0.08, 0.14, 0.12)], [0.014, 0.011, 0.002], [TUSK], sides=6))
        bits.append(L.tube_along("ear", [(sx * 0.12, -0.01, 0.17), (sx * 0.18, -0.03, 0.2), (sx * 0.23, -0.06, 0.24)], [(0.035, 0.012), (0.028, 0.01), (0.003, 0.003)], [SKIN_D], sides=6))
        bits.append(L.blob("wart", (sx * 0.08, 0.13, 0.1), (0.012, 0.01, 0.012), [SKIN_D], seg=5, rings=3))
    return keep("troll_head", L.join("troll_head", bits))
troll_head()

# ---------------- giant: a great braided beard and heavy brows over an ordinary face
def giant_beard():
    beard = shell("giant_beard_s", beard_amt, 0.02, HAIR, extra=lambda co: 0.06 * max(0.0, (0.1 - co.z) / 0.1))
    bits = [beard,
            L.tube_along("tache", [(-0.07, 0.12, 0.07), (-0.03, 0.155, 0.098), (0.03, 0.155, 0.098), (0.07, 0.12, 0.07)], [0.012, 0.016, 0.016, 0.012], [HAIR], sides=6)]
    for sx in (-1, 1):
        bits.append(L.tube_along("braid", [(sx * 0.04, 0.12, 0.0), (sx * 0.05, 0.13, -0.08), (sx * 0.05, 0.12, -0.17)], [0.022, 0.018, 0.012], [HAIR_D], sides=6))
        bits.append(L.blob("bead", (sx * 0.05, 0.124, -0.15), (0.016, 0.016, 0.014), [BUCKLE], seg=6, rings=4))
        bits.append(L.tube_along("brow", [(sx * 0.02, 0.138, 0.205), (sx * 0.05, 0.14, 0.212), (sx * 0.085, 0.12, 0.205)], [0.012, 0.014, 0.01], [HAIR], sides=5))
    return keep("giant_beard", L.join("giant_beard", bits), shade=hair_shade)
giant_beard()

def fur_mantle():
    noise = lambda a, z: 1 + 0.06 * math.sin(a * 9 + z * 30)
    rows = [L.ring(22, 0.11, 0.1, z=0.53, shape=lambda a: noise(a, 0.53)), L.ring(22, 0.2, 0.15, z=0.5, shape=lambda a: noise(a, 0.5)),
            L.ring(22, 0.3, 0.17, square=0.2, z=0.43, shape=lambda a: noise(a, 0.43)), L.ring(22, 0.32, 0.17, square=0.25, z=0.36, shape=lambda a: noise(a, 0.36))]
    ob = L.loft("mantle", rows, [FUR], cap_top=False, cap_bottom=False)
    L.solidify(ob, 0.03)
    tufts = [L.blob("tuft", (0.3 * math.cos(a), 0.17 * math.sin(a), 0.36), (0.05, 0.04, 0.05), [FUR_D], seg=6, rings=4) for a in [i * TAU / 12 for i in range(12)]]
    return keep("fur_mantle", L.join("fur_mantle", [ob] + tufts))
fur_mantle()

# ---------------- yeti: a shaggy head with horns and fangs (skin zone = fur colour)
def yeti_head():
    shag = lambda p: head_shape(p) * (1.18 + 0.05 * math.sin(p.x * 13) * math.sin(p.z * 11 + 1))
    h = L.blob("yeti_skull", tuple(HEAD_C), HEAD_R, [SKIN], seg=20, rings=13, deform=shag)
    face = L.blob("yeti_face", (0, 0.1, 0.13), (0.085, 0.07, 0.085), [FACE_D], seg=12, rings=8)
    bits = [h, face, L.tube_along("mouth", [(-0.045, 0.16, 0.085), (0, 0.172, 0.078), (0.045, 0.16, 0.085)], 0.008, [SOCKET], sides=4)]
    for sx in (-1, 1):
        bits.append(L.blob("eye", (sx * 0.035, 0.165, 0.155), (0.012, 0.006, 0.01), [GLOW], seg=6, rings=4))
        bits.append(L.tube_along("fang", [(sx * 0.03, 0.168, 0.09), (sx * 0.03, 0.17, 0.06), (sx * 0.028, 0.162, 0.045)], [0.008, 0.006, 0.001], [TEETH], sides=5))
        bits.append(L.tube_along("horn", [(sx * 0.1, 0.02, 0.27), (sx * 0.18, 0.0, 0.31), (sx * 0.22, 0.06, 0.26), (sx * 0.2, 0.11, 0.2)], [0.03, 0.025, 0.017, 0.003], [HORN], sides=7))
    return keep("yeti_head", L.join("yeti_head", bits))
yeti_head()

# ---------------- fish-folk: a wide flat head, a wide mouth, eyes on the sides, a fin along the crown, gills
def fish_head():
    def shape(p):
        q = head_shape(p)
        q.x *= 1.12; q.y *= 1.05
        if q.z > 0.3: q.z = 0.3 + (q.z - 0.3) * 0.7
        return q
    h = L.blob("fish_skull", tuple(HEAD_C), HEAD_R, [SKIN], seg=20, rings=13, deform=shape)
    bits = [h, L.tube_along("mouth", [(-0.1, 0.09, 0.085), (-0.05, 0.135, 0.075), (0, 0.145, 0.072), (0.05, 0.135, 0.075), (0.1, 0.09, 0.085)], [0.007, 0.009, 0.01, 0.009, 0.007], [MOUTH], sides=4)]
    for sx in (-1, 1):
        bits.append(L.blob("eyeball", (sx * 0.1, 0.075, 0.18), (0.04, 0.042, 0.04), [EYE_Y], seg=10, rings=6))
        bits.append(L.blob("pupil", (sx * 0.125, 0.1, 0.183), (0.012, 0.016, 0.02), [IRIS], seg=6, rings=4))
        for k in range(3):
            bits.append(L.tube_along("gill", [(sx * 0.125, 0.02 - k * 0.025, 0.1), (sx * 0.13, 0.01 - k * 0.025, 0.06)], 0.005, [GILL], sides=4))
    fin = []
    for k in range(5):
        t = k / 4
        fin.append(L.blob("fin", (0, 0.1 - t * 0.24, 0.31 - 0.12 * t * t), (0.008, 0.035, 0.06 - 0.02 * t), [GILL], seg=6, rings=4))
    for sx in (-1, 1):
        fin.append(L.blob("cheekfin", (sx * 0.14, -0.03, 0.13), (0.008, 0.05, 0.035), [GILL], seg=6, rings=4))
    return keep("fish_head", L.join("fish_head", bits + fin))
fish_head()

# ---------------- ghoul: gaunt, grey, with sunken glowing eyes, bare teeth and thin hair
def ghoul_head():
    def shape(p):
        q = head_shape(p)
        if q.z < 0.2 and q.y > -0.2: q.x *= 0.84                  # hollow cheeks
        if q.z < -0.5: q.z -= 0.12; q.y *= 1.05                    # a long jaw
        return q
    h = L.blob("ghoul_skull", tuple(HEAD_C), HEAD_R, [SKIN], seg=20, rings=13, deform=shape)
    bits = [h]
    for sx in (-1, 1):
        bits.append(L.blob("socket", (sx * 0.046, 0.108, 0.17), (0.03, 0.02, 0.026), [SOCKET], seg=8, rings=5))
        bits.append(L.blob("glow", (sx * 0.046, 0.122, 0.168), (0.01, 0.005, 0.009), [GLOW], seg=6, rings=4))
    for i in range(7):
        a = -0.6 + i * 0.2
        bits.append(L.box("tooth", (math.sin(a) * 0.05, 0.11 + math.cos(a) * 0.025, 0.065), (0.01, 0.007, 0.022), [TEETH]))
    bits.append(L.tube_along("gums", [(-0.05, 0.12, 0.05), (0, 0.142, 0.046), (0.05, 0.12, 0.05)], 0.008, [MOUTH], sides=4))
    for k in range(6):
        a = -1.2 + k * 0.48
        x, y = math.sin(a) * 0.12, math.cos(a) * -0.1 - 0.02
        bits.append(L.tube_along("strand", [(x * 0.7, y * 0.6, 0.31), (x, y, 0.24), (x * 1.1, y * 1.15, 0.12), (x * 1.05, y * 1.2, 0.02)], [0.009, 0.008, 0.006, 0.002], [HAIR], sides=4))
    return keep("ghoul_head", L.join("ghoul_head", bits))
ghoul_head()

# ---------------- wraith: a deep hood with nothing inside but two lights, and robes torn to rags
def wraith_hood():
    def opening(c):
        e = (c.x / 0.1) ** 2 + ((c.z - 0.14) / 0.14) ** 2
        return smooth(1.05, 0.9, e) * smooth(0.0, 0.05, c.y)
    def amt(c):
        o = opening(c)
        return (1 - o) * (1 + 0.6 * 4 * o * (1 - o))
    sh = shell("wraith_shell", amt, 0.05, CLOTH, extra=lambda co: 0.02 * max(0.0, (co.z - 0.18) / 0.1) + 0.03 * max(0.0, -co.y / 0.14))
    void = L.blob("void", (0, 0.04, 0.15), (0.105, 0.1, 0.13), [SOCKET], seg=12, rings=8)
    drape = L.loft("drape", [L.ring(18, 0.12, 0, front=0.115, back=0.14, z=0.05), L.ring(18, 0.15, 0, front=0.125, back=0.16, z=-0.03), L.ring(18, 0.22, 0, front=0.14, back=0.16, square=0.3, z=-0.1), L.ring(18, 0.26, 0, front=0.14, back=0.16, square=0.35, z=-0.16)], [CLOTH], cap_top=False, cap_bottom=False)
    L.solidify(drape, 0.01)
    point = L.tube_along("hood_point", [(0, -0.16, 0.26), (0, -0.24, 0.2), (0, -0.29, 0.1)], [0.05, 0.03, 0.006], [CLOTH], sides=7)
    eyes_ = [L.blob("glow", (sx * 0.04, 0.12, 0.16), (0.016, 0.006, 0.012), [GLOW], seg=6, rings=4) for sx in (-1, 1)]
    return keep("wraith_hood", L.join("wraith_hood", [sh, void, drape, point] + eyes_))
wraith_hood()

def tatters():
    rings_ = []
    steps, sides, length = 6, 28, 0.9
    for i in range(-1, steps + 1):
        t = max(0.0, i / steps)
        z0 = 0.0 if i < 0 else -0.07 - (length - 0.07) * t
        rx = 0.168 + 0.17 * t ** 1.2
        front = 0.112 + 0.15 * t; back = 0.106 + 0.18 * t ** 0.9
        amp = 0.05 * t
        def ring_(z0=z0, rx=rx, front=front, back=back, amp=amp, last=(i == steps)):
            pts = L.ring(sides, rx, 0, front=front, back=back, square=0.1, z=z0, phase=0.13, shape=lambda a: 1 + amp * math.sin(a * 8))
            if last:   # ragged points along the hem
                pts = [Vector((p.x, p.y, p.z - (0.12 if k % 2 == 0 else 0.0) - 0.05 * math.sin(k * 1.7))) for k, p in enumerate(pts)]
            return pts
        rings_.append(ring_())
    ob = L.loft("tatters", rings_, [CLOTH], cap_top=False, cap_bottom=False)
    L.solidify(ob, 0.012, inner_mat=1)
    ob.data.materials.append(CLOTH_DD)
    return keep("tatters", ob)
tatters()

# ---------------- scarecrow: a stitched sack for a head, straw sticking out, a floppy hat
def sack_head():
    wrinkle = lambda p: head_shape(p) * (1.06 + 0.03 * math.sin(p.x * 17) * math.sin(p.z * 13))
    h = L.blob("sack", tuple(HEAD_C), HEAD_R, [SACK], seg=18, rings=12, deform=wrinkle)
    bits = [h]
    for sx in (-1, 1):
        cx = sx * 0.05
        bits.append(L.tube_along("x1", [(cx - 0.02, 0.15, 0.19), (cx + 0.02, 0.15, 0.15)], 0.005, [STITCH], sides=4))
        bits.append(L.tube_along("x2", [(cx - 0.02, 0.15, 0.15), (cx + 0.02, 0.15, 0.19)], 0.005, [STITCH], sides=4))
    bits.append(L.tube_along("mouth", [(-0.06 + k * 0.02, 0.14 + 0.01 * (1 - abs(-3 + k) / 3), 0.085 + (0.01 if k % 2 else -0.01)) for k in range(7)], 0.004, [STITCH], sides=4))
    for k in range(10):
        a = k * TAU / 10
        bits.append(L.tube_along("straw", [(math.cos(a) * 0.08, math.sin(a) * 0.08 + 0.01, 0.02), (math.cos(a) * 0.13, math.sin(a) * 0.12, -0.02)], [0.008, 0.002], [STRAW], sides=3))
    brim = L.loft("brim", [L.ring(18, 0.16, 0.16, z=0.25), L.ring(18, 0.26, 0.26, z=0.24, shape=lambda a: 1 + 0.05 * math.sin(a * 3)), L.ring(18, 0.27, 0.27, z=0.215, shape=lambda a: 1 + 0.05 * math.sin(a * 3))], [HAT], cap_top=False, cap_bottom=False)
    L.solidify(brim, 0.012)
    crown = L.tube_along("crown", [(0, -0.01, 0.24), (0, -0.02, 0.33), (0.02, -0.04, 0.38)], [0.15, 0.13, 0.08], [HAT], sides=12)
    return keep("sack_head", L.join("sack_head", bits + [brim, crown]))
sack_head()

# ---------------- mummy: a head bound in cloth, one eye glowing through the wraps
def mummy_head():
    h = L.blob("wrapped", tuple(HEAD_C), tuple(r * 1.04 for r in HEAD_R), [CLOTH], seg=18, rings=12, deform=head_shape)
    bits = [h]
    for k in range(7):
        z = 0.04 + k * 0.042
        tilt = 0.025 * math.sin(k * 2.1)
        pts = [(math.sin(a) * 0.14 * (1 - 0.25 * abs(z - 0.17) / 0.17), -0.004 + math.cos(a) * 0.155 * (1 - 0.2 * abs(z - 0.17) / 0.17), z + tilt * math.sin(a)) for a in [i * TAU / 14 for i in range(15)]]
        bits.append(L.tube_along("band", pts, 0.012, [CLOTH_D], sides=4))
    bits.append(L.blob("slit", (0.045, 0.142, 0.168), (0.03, 0.006, 0.009), [SOCKET], seg=8, rings=4))
    bits.append(L.blob("glow", (0.045, 0.146, 0.168), (0.012, 0.004, 0.006), [GLOW], seg=6, rings=3))
    return keep("mummy_head", L.join("mummy_head", bits))
mummy_head()

# ---------------- outlaw gear: a scarf over the lower face, horns for a helm, a wide hat
def mask():
    def amt(c):
        return smooth(0.155, 0.13, c.z) * smooth(0.0, 0.035, c.z) * smooth(-0.04, 0.02, c.y)
    sh = shell("mask_shell", amt, 0.014, CLOTH, extra=lambda co: 0.006 * max(0.0, co.y / 0.14))
    knot = L.blob("knot", (0, -0.15, 0.1), (0.03, 0.025, 0.025), [CLOTH_D], seg=8, rings=5)
    tails = [L.tube_along("tail", [(0, -0.16, 0.1), (sx * 0.02, -0.18, 0.04), (sx * 0.03, -0.17, -0.02)], [0.018, 0.014, 0.004], [CLOTH_D], sides=5) for sx in (-1, 1)]
    return keep("mask", L.join("mask", [sh, knot] + tails))
mask()

keep("helm_horns", L.join("helm_horns", [L.tube_along("horn", [(sx * 0.14, 0.0, 0.25), (sx * 0.22, 0.02, 0.29), (sx * 0.28, 0.05, 0.37), (sx * 0.27, 0.08, 0.45)], [0.03, 0.026, 0.016, 0.003], [HORN], sides=8) for sx in (-1, 1)]))

def wide_hat():
    brim = L.loft("brim", [L.ring(22, 0.16, 0.17, z=0.225), L.ring(22, 0.3, 0.3, z=0.235, shape=lambda a: 1), L.ring(22, 0.31, 0.31, z=0.26, shape=lambda a: 1)], [CLOTH], cap_top=False, cap_bottom=False)
    for v in brim.data.vertices:   # turn the brim up at three points
        a = math.atan2(v.co.y, v.co.x)
        r = math.hypot(v.co.x, v.co.y)
        if r > 0.2: v.co.z += 0.07 * max(0.0, math.cos(3 * (a - math.pi / 2))) ** 2
    brim.data.update()
    L.solidify(brim, 0.012)
    crown = L.loft("crown", [L.ring(16, 0.15, 0.155, z=0.225), L.ring(16, 0.14, 0.145, z=0.33), L.ring(16, 0.12, 0.125, z=0.37)], [CLOTH], cap_top=True, cap_bottom=False)
    band = L.loft("band", [L.ring(16, 0.153, 0.158, z=0.235), L.ring(16, 0.148, 0.153, z=0.27)], [CLOTH_DD], cap_top=False, cap_bottom=False)
    feather = L.tube_along("feather", [(0.12, -0.04, 0.26), (0.17, -0.1, 0.36), (0.16, -0.18, 0.44)], [(0.006, 0.025), (0.006, 0.03), (0.003, 0.004)], [PAINT], sides=4)
    return keep("wide_hat", L.join("wide_hat", [brim, crown, band, feather]))
wide_hat()

# ------------------------------------------------------------------ export
bpy.data.objects.remove(probe)
total = {}
for name, (ob, shade) in parts.items():
    total[name] = L.export_part(ob, os.path.join(OUT, name + ".bytes"), shade)
print("PARTS", len(parts))
for k, v in total.items(): print(f"  {k:16} {v}")
dressed = total["torso_m"] + total["hem_m"] + total["belt"] + total["pelvis"] + total["neck"] + total["head"] + total["face"] + total["hair1"] + 2 * (total["sleeve"] + total["forearm"] + total["hand"] + total["thigh"] + total["shin"] + total["boot"])
print("ADVENTURER TRIS", dressed)

# ------------------------------------------------------------------ preview: dressed figures assembled like the game's rig
def U(x, y, z): return Vector((x, z, y))   # a Unity position in Blender axes

def place(src, at, scale=(1, 1, 1), coll=None):
    o = bpy.data.objects.new(src + "_p", parts[src][0].data)
    o.location = at; o.scale = Vector((scale[0], scale[2], scale[1]))
    coll.objects.link(o)
    return o

def figure(coll, x0, fem=False, hair="hair1", plate=False, extra=()):
    wide = 0.9 if fem else 1.0
    hips = U(x0, 0.95, 0); torso_j = hips + U(0, 0.08, 0)
    place("pelvis", hips + U(0, -0.02, 0), (wide, 1, 1), coll)
    place(("torso_plate_" if plate else "torso_") + ("f" if fem else "m"), torso_j + U(0, 0.03, 0), (wide * (0.94 if fem else 1.04), 1, wide), coll)
    place("robe" if "robe" in extra else ("hem_f" if fem else "hem_m"), torso_j + U(0, 0.03, 0), (wide, 1, wide), coll)
    place("belt", torso_j + U(0, 0.03, 0), (wide * 1.02, 1, wide * 1.02), coll)
    place("neck", torso_j + U(0, 0.55, 0), (1, 1, 1), coll)
    head_j = torso_j + U(0, 0.58, 0)
    for p in ("head", "face") + ((hair,) if hair else ()): place(p, head_j, (1.08, 1.08, 1.08), coll)
    for e in extra:
        if e in ("helm", "hood", "wizardhat"): place(e, head_j, (1.08, 1.08, 1.08), coll)
        if e == "apron": place("apron", torso_j, (wide, 1, 1), coll)
        if e == "cape": place("cape", torso_j, (wide, 1, 1), coll)
    for sx in (-1, 1):
        sh = torso_j + U(sx * 0.25 * wide, 0.45, 0)
        place("sleeve", sh, (1, 1, 1), coll)
        if plate: place("pauldron", torso_j + U(sx * 0.26 * wide, 0.47, 0), (sx, 1, 1), coll)
        el = sh + U(0, -0.29, 0); place("forearm", el, (1, 1, 1), coll)
        place("hand", el + U(0, -0.28, 0), (sx, 1, 1), coll)
        if sx < 0 and "shield" in extra: place("shield", el + U(-0.08, -0.14, 0), (1, 1, 1), coll)
        lg = hips + U(sx * 0.095 * wide, -0.06, 0); place("thigh", lg, (wide, 1, wide), coll)
        kn = lg + U(0, -0.43, 0); place("shin", kn, (1, 1, 1), coll); place("boot", kn, (1, 1, 1), coll)

if PREVIEW:
    coll = bpy.data.collections.new("preview"); bpy.context.scene.collection.children.link(coll)
    figure(coll, 2.7, False, "hair1")
    figure(coll, 1.8, True, "hair3")
    figure(coll, 0.9, False, "hair5", extra=("apron",))
    figure(coll, 0.0, False, None, plate=True, extra=("helm", "shield"))
    figure(coll, -0.9, True, "hair2", extra=("hood", "cape"))
    figure(coll, -1.8, True, "hair3", extra=("wizardhat", "robe"))
    figure(coll, -2.7, False, "hair6")
    for o in parts.values(): o[0].hide_render = True
    os.makedirs(PREVIEW, exist_ok=True)
    L.preview(os.path.join(PREVIEW, "line.png"), [], views=((0, 4), (35, 6), (180, 6)), size=(1900, 800), center=(0, 0, 0.92), dist=7.4, lens=50)
    L.preview(os.path.join(PREVIEW, "heads.png"), [], views=((0, 2), (40, 2)), size=(1900, 600), center=(0, 0, 1.8), dist=4.4, lens=70)
    for o in parts.values(): o[0].hide_render = False
    bpy.data.collections.remove(coll)
    for o in list(bpy.data.objects):
        if o.name.endswith("_p"): bpy.data.objects.remove(o)
bpy.ops.wm.save_as_mainfile(filepath=BLEND)
print("SAVED", BLEND)
