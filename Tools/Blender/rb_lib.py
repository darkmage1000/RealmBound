"""
RealmBound Blender helpers: build stylised low-poly parts from code, and export them for the game.

Coordinates: model with the character facing +Y, its right hand towards +X, up +Z. The exporter writes
Unity coordinates (x, z, y), which shows the model the same way round on screen; Unity's front faces are
clockwise there and Blender's counter-clockwise, so each triangle is written in reverse order.

Colour zones: every material on a part is a colour zone. Its name is the zone ("skin", "cloth", "leather"),
optionally followed by "*0.8" to mean that zone's colour darkened (or lightened, above 1). The material's
own colour is the default the game uses when it isn't told one. The game recolours a part by zone, so one
model serves every skin tone, shirt colour and metal.

The .bytes format (little-endian), read by Game/Render/ModelLib.cs:
  "RBM1", u16 zone count, per zone: u8 name length, name (utf-8), 3 x u8 default colour
  u32 vertex count, per vertex: 3 x f32 position, 3 x f32 normal, u8 zone, u8 shade (0-255 = 0-2, 128 = 1)
  u32 index count, u16 indices
"""
import bpy, bmesh, math, struct, os
from mathutils import Vector, Matrix

TAU = math.tau

# ------------------------------------------------------------------ scene

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)

_materials = {}

def mat(name, rgb):
    """A colour zone. rgb is the default colour (0-1 floats or a '#rrggbb' string)."""
    if isinstance(rgb, str):
        h = rgb.lstrip('#'); rgb = tuple(int(h[i:i + 2], 16) / 255 for i in (0, 2, 4))
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
    m.diffuse_color = (rgb[0], rgb[1], rgb[2], 1)
    _materials[name] = m
    return m

def new_obj(name, bm, mats, smooth=True, sharp_angle=None):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    for m in mats: me.materials.append(m)
    if smooth:
        me.shade_smooth()
        if sharp_angle is not None: me.set_sharp_from_angle(angle=math.radians(sharp_angle))
    else:
        me.shade_flat()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob

def subdivide(ob, levels=1, sharp_angle=None):
    """Applies a subdivision surface (the cage becomes smooth and rounded) and keeps material zones."""
    md = ob.modifiers.new("sub", 'SUBSURF'); md.levels = levels; md.render_levels = levels
    md.boundary_smooth = 'PRESERVE_CORNERS'
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    ob.modifiers.clear()
    old = ob.data; ob.data = me; bpy.data.meshes.remove(old)
    me.shade_smooth()
    if sharp_angle is not None: me.set_sharp_from_angle(angle=math.radians(sharp_angle))
    return ob

def join(name, objs):
    """Merges several objects into one part (overlapping shells are fine). Materials are merged by name."""
    objs = [o for o in objs if o is not None]
    bm = bmesh.new()
    mats = []
    for o in objs:
        me = o.data
        remap = []
        for m in me.materials:
            if m not in mats: mats.append(m)
            remap.append(mats.index(m))
        tmp = bmesh.new(); tmp.from_mesh(me)
        tmp.transform(o.matrix_world)
        for f in tmp.faces: f.material_index = remap[f.material_index] if remap else 0
        me2 = bpy.data.meshes.new("_tmp"); tmp.to_mesh(me2); tmp.free()
        bm.from_mesh(me2); bpy.data.meshes.remove(me2)
    # keep each source object's smooth/sharp flags: from_mesh carries them
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    for m in mats: me.materials.append(m)
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    for o in objs:
        d = o.data; bpy.data.objects.remove(o)
        if d.users == 0: bpy.data.meshes.remove(d)
    return ob

def transform(ob, loc=(0, 0, 0), rot=(0, 0, 0), scale=(1, 1, 1)):
    """Bakes a transform into the mesh (rot in degrees, XYZ)."""
    m = Matrix.LocRotScale(Vector(loc), (Matrix.Rotation(math.radians(rot[2]), 4, 'Z') @ Matrix.Rotation(math.radians(rot[1]), 4, 'Y') @ Matrix.Rotation(math.radians(rot[0]), 4, 'X')).to_3x3(), Vector(scale))
    ob.data.transform(m)
    if any(s < 0 for s in scale) and (scale[0] * scale[1] * scale[2]) < 0:
        ob.data.flip_normals()
    ob.data.update()
    return ob

def mirror_x(ob, name=None):
    """A copy mirrored left to right (for the other ear, the other pauldron)."""
    me = ob.data.copy()
    o2 = bpy.data.objects.new(name or ob.name + "_m", me)
    bpy.context.scene.collection.objects.link(o2)
    me.transform(Matrix.Scale(-1, 4, Vector((1, 0, 0))))
    me.flip_normals(); me.update()
    return o2

# ------------------------------------------------------------------ shapes

def ring(n, rx, ry, cx=0.0, cy=0.0, front=None, back=None, square=0.0, z=0.0, phase=0.0, shape=None):
    """Points round a horizontal loop at height z. rx: half width; ry: half depth (front/back can differ).
    square > 0 squares the loop off (0.3 is a rounded box). shape(a) -> radius multiplier for extra bulges."""
    pts = []
    for i in range(n):
        a = phase + i * TAU / n
        c, s = math.cos(a), math.sin(a)
        if square > 0:
            p = 2.0 / (1.0 + square * 3.0)
            c = math.copysign(abs(c) ** p, c); s = math.copysign(abs(s) ** p, s)
        yr = (front if (front is not None and s > 0) else (back if (back is not None and s < 0) else ry))
        k = shape(a) if shape else 1.0
        pts.append(Vector((cx + rx * c * k, cy + yr * s * k, z)))
    return pts

def loft(name, rings, mats, cap_top=True, cap_bottom=True, face_mat=None, smooth=True):
    """A tube through loops of points (each the same count, counter-clockwise seen from above).
    face_mat(ring_index, seg_index, center) -> material index for the faces between ring i and i+1."""
    bm = bmesh.new()
    loops = [[bm.verts.new(p) for p in r] for r in rings]
    n = len(rings[0])
    for i in range(len(loops) - 1):
        a, b = loops[i], loops[i + 1]
        for j in range(n):
            f = bm.faces.new((a[j], a[(j + 1) % n], b[(j + 1) % n], b[j]))
            if face_mat:
                c = (a[j].co + a[(j + 1) % n].co + b[j].co + b[(j + 1) % n].co) / 4
                f.material_index = face_mat(i, j, c)
    def cap(lp, up, mi):
        c = sum((v.co for v in lp), Vector()) / len(lp)
        cv = bm.verts.new(c)
        for j in range(n):
            vs = (lp[j], lp[(j + 1) % n], cv) if up else (lp[(j + 1) % n], lp[j], cv)
            f = bm.faces.new(vs); f.material_index = mi
    if cap_top: cap(loops[-1], True, face_mat(len(loops) - 1, -1, loops[-1][0].co) if face_mat else 0)
    if cap_bottom: cap(loops[0], False, face_mat(-1, -1, loops[0][0].co) if face_mat else 0)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return new_obj(name, bm, mats, smooth)

def blob(name, center, radii, mats, seg=12, rings=8, mi=0, deform=None):
    """An ellipsoid (a UV sphere scaled). deform(v: Vector local unit-sphere point) -> Vector offset scale."""
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=rings, radius=1.0)
    for v in bm.verts:
        p = v.co.copy()
        if deform: p = deform(p)
        v.co = Vector((center[0] + p.x * radii[0], center[1] + p.y * radii[1], center[2] + p.z * radii[2]))
    for f in bm.faces: f.material_index = mi
    return new_obj(name, bm, mats, True)

def box(name, center, size, mats, mi=0, bevel=0.0, segments=1):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector((center[0] + v.co.x * size[0], center[1] + v.co.y * size[1], center[2] + v.co.z * size[2]))
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=segments, affect='EDGES', profile=0.5)
    for f in bm.faces: f.material_index = mi
    return new_obj(name, bm, mats, smooth=bevel > 0, sharp_angle=50 if bevel > 0 else None)

def tube_along(name, points, radii, mats, sides=8, mi=0, cap=True):
    """A tube following a path of points with a radius at each (tails, locks of hair, straps)."""
    rings_ = []
    for i, p in enumerate(points):
        p = Vector(p)
        d = (Vector(points[min(i + 1, len(points) - 1)]) - Vector(points[max(i - 1, 0)])).normalized()
        up = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
        x = d.cross(up).normalized(); y = d.cross(x).normalized()
        r = radii[i] if isinstance(radii, (list, tuple)) else radii
        rx, ry = (r if not isinstance(r, tuple) else r[0]), (r if not isinstance(r, tuple) else r[1])
        rings_.append([p + x * math.cos(a) * rx + y * math.sin(a) * ry for a in (j * TAU / sides for j in range(sides))])
    return loft(name, rings_, mats, cap, cap, face_mat=lambda i, j, c: mi)

def shrink_to(ob, target, offset):
    """Pulls every vertex onto the target's surface (closest point), pushed out by offset along its normal:
    for hair and hoods that hug the head."""
    tm = target.matrix_world.inverted()
    for v in ob.data.vertices:
        ok, loc, nor, _ = target.closest_point_on_mesh(tm @ (ob.matrix_world @ v.co))
        if ok: v.co = ob.matrix_world.inverted() @ (target.matrix_world @ (loc + nor * offset))
    ob.data.update()

def delete_faces(ob, keep):
    """Removes faces whose centre fails keep(center) (cutting a hairline, opening a face hole)."""
    bm = bmesh.new(); bm.from_mesh(ob.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if not keep(f.calc_center_median())], context='FACES')
    bm.to_mesh(ob.data); bm.free(); ob.data.update()

def solidify(ob, thickness, inner_mat=None):
    """Gives a sheet some thickness (applied), the inside facing in."""
    md = ob.modifiers.new("solid", 'SOLIDIFY'); md.thickness = thickness; md.offset = -1
    md.use_rim = True
    if inner_mat is not None: md.material_offset = inner_mat
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    ob.modifiers.clear(); old = ob.data; ob.data = me; bpy.data.meshes.remove(old)
    me.shade_smooth()
    return ob

def set_zone(ob, m):
    """Every face of ob uses material m (adding it to the object if needed)."""
    me = ob.data
    if m.name not in [x.name for x in me.materials]: me.materials.append(m)
    idx = [x.name for x in me.materials].index(m.name)
    for p in me.polygons: p.material_index = idx
    return ob

def zone_where(ob, m, test):
    """Faces whose centre passes test(center, normal) use material m."""
    me = ob.data
    if m.name not in [x.name for x in me.materials]: me.materials.append(m)
    idx = [x.name for x in me.materials].index(m.name)
    for p in me.polygons:
        if test(p.center, p.normal): p.material_index = idx
    return ob

# ------------------------------------------------------------------ export

def tri_count(ob):
    ob.data.calc_loop_triangles()
    return len(ob.data.loop_triangles)

def export_part(ob, path, shade=None):
    """Writes ob for the game. shade(co, normal) -> brightness (1 = as coloured) for soft baked shading."""
    me = ob.data
    me.calc_loop_triangles()
    normals = me.corner_normals
    zones = []
    for m in me.materials:
        zones.append((m.name, tuple(int(round(max(0, min(1, c)) * 255)) for c in m.diffuse_color[:3])))
    if not zones: zones = [("default", (200, 200, 200))]
    verts, index, lookup = [], [], {}
    wm = ob.matrix_world; nm = wm.to_3x3().inverted().transposed()
    for lt in me.loop_triangles:
        tri = []
        for li in lt.loops:
            vi = me.loops[li].vertex_index
            co = wm @ me.vertices[vi].co
            n = (nm @ Vector(normals[li].vector)).normalized()
            z = lt.material_index if lt.material_index < len(zones) else 0
            s = shade(co, n) if shade else 1.0
            sb = max(0, min(255, int(round(s * 128))))
            key = (round(co.x, 5), round(co.y, 5), round(co.z, 5), round(n.x, 3), round(n.y, 3), round(n.z, 3), z, sb)
            i = lookup.get(key)
            if i is None:
                i = len(verts); lookup[key] = i
                verts.append((co.x, co.z, co.y, n.x, n.z, n.y, z, sb))
            tri.append(i)
        index.extend((tri[0], tri[2], tri[1]))   # Unity's front faces wind the other way round on screen
    if len(verts) > 65535: raise RuntimeError(f"{ob.name}: too many vertices ({len(verts)})")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(b"RBM1")
        f.write(struct.pack("<H", len(zones)))
        for name, rgb in zones:
            b = name.encode("utf-8"); f.write(struct.pack("<B", len(b))); f.write(b); f.write(struct.pack("<3B", *rgb))
        f.write(struct.pack("<I", len(verts)))
        for v in verts: f.write(struct.pack("<6f2B", *v))
        f.write(struct.pack("<I", len(index)))
        f.write(struct.pack(f"<{len(index)}H", *index))
    return len(index) // 3

def top_light(lo=0.82, hi=1.06):
    """Soft baked shading: undersides a little darker than tops."""
    return lambda co, n: lo + (hi - lo) * (n.z * 0.5 + 0.5)

# ------------------------------------------------------------------ preview

def preview(path, objs, views=((0, 0), (35, 0)), size=(1400, 700), center=(0, 0, 0.95), dist=3.2, lens=60, spread=0.9):
    """A Workbench render of the given objects side by side, from the front and at an angle."""
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.display.shading.light = 'STUDIO'
    scene.display.shading.color_type = 'MATERIAL'
    scene.display.shading.show_cavity = True
    scene.display.shading.show_object_outline = False
    scene.render.resolution_x, scene.render.resolution_y = size
    scene.render.film_transparent = False
    scene.world = scene.world or bpy.data.worlds.new("w")
    scene.display.shading.background_type = 'VIEWPORT'
    scene.display.shading.background_color = (0.55, 0.66, 0.76)
    cam_data = bpy.data.cameras.new("cam"); cam_data.lens = lens
    cam = bpy.data.objects.new("cam", cam_data); scene.collection.objects.link(cam); scene.camera = cam
    shots = []
    for yaw, pitch in views:
        r = math.radians(yaw)
        target = Vector(center)
        cam.location = target + Vector((math.sin(r) * dist, math.cos(r) * dist, math.sin(math.radians(pitch)) * dist + 0.05))
        d = (target - cam.location)
        cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
        out = path.replace(".png", f"_{yaw}.png")
        scene.render.filepath = out
        bpy.ops.render.render(write_still=True)
        shots.append(out)
    bpy.data.objects.remove(cam)
    return shots
