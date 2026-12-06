"""People of the Bukchon dusk alley, built from the MakeHuman CC0 base mesh (makehuman-base/base.obj, LICENSE.md).

Run:  blender --background --python build_people.py [-- --preview]
Out:  Assets/BlurryMemory/BukchonDusk/Resources/DuskVillager.fbx   jointed third-person figure in period dress
      Assets/BlurryMemory/BukchonDusk/Resources/DuskHand.fbx       skinned first-person right hand + cotton sleeve
      ArtSource/BukchonDusk/DuskPeople.blend, preview_villager.png, preview_hand.png

Unity axes are used throughout (x right, y up, z forward, metres); u2b() converts when vertices are written.

DuskVillager: rigid pieces named <Joint>__<Material>, every piece unrotated with its origin on the joint
(Torso, Skirt, Head, UpperArm_R/L, ForeArm_R/L, Hand_R/L, Thigh_R/L, Shin_R/L, Foot_R/L). Head and hands are
the MakeHuman surface; the clothes are lofted cloth. DuskVillager.cs parents the joints and animates them.

DuskHand: MakeHuman right hand skinned to Wrist + F{1..5}_{1..3} (1 = thumb), wrist at the origin, fingers
along +z, palm down; plus the rigid Sleeve. DuskHandRig.cs turns the bones.
"""
import bpy, bmesh, math, os, sys
from math import sin, cos, pi
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
OBJ = os.path.join(HERE, "makehuman-base", "base.obj")
RES = os.path.join(ROOT, "Assets", "BlurryMemory", "BukchonDusk", "Resources")
S = 0.102           # MakeHuman decimetres -> metres, 1.70 m tall
GROUND = 8.183


def u2b(p):
    return (-p[0], -p[2], p[1])


def spow(v, e):
    return math.copysign(abs(v) ** e, v)


# ------------------------------------------------------------------ MakeHuman source
def load_base():
    verts, faces, groups, cur = [], [], {}, None
    with open(OBJ, encoding="utf-8", errors="ignore") as fh:
        for line in fh:
            if line.startswith("v "):
                x, y, z = (float(t) for t in line.split()[1:4])
                verts.append(Vector((-x * S, (y + GROUND) * S, z * S)))     # mirrored into Unity's handedness
            elif line.startswith("g "):
                cur = line.split()[1]
                groups.setdefault(cur, [])
            elif line.startswith("f "):
                groups[cur].append(len(faces))
                faces.append([int(t.split("/")[0]) - 1 for t in line.split()[1:]][::-1])   # mirror flips winding
    joints = {}
    for g, fl in groups.items():
        if g.startswith("joint-"):
            ids = {i for f in fl for i in faces[f]}
            joints[g[6:]] = sum((verts[i] for i in ids), Vector()) / len(ids)
    return verts, faces, groups, joints


CLOTH_REF = os.path.join(HERE, "cloth-ref")          # Poly Haven "Rough Linen", CC0 (https://polyhaven.com/a/rough_linen)
CLOTH_COLOR = os.path.join(RES, "DuskCloth_Color.png")
CLOTH_NORMAL = os.path.join(RES, "DuskCloth_Normal.png")
TILE = 0.35                                           # metres of cloth covered by one repeat of the weave
CLOTH = {"Coat", "Collar", "Tie", "Trousers", "Sock", "Cotton"}


def make_cloth_textures():
    """Undyed base from the linen scan: the blue is removed so garments are coloured by the material tint alone."""
    import numpy as np
    os.makedirs(RES, exist_ok=True)

    def raw(name):
        img = bpy.data.images.load(os.path.join(CLOTH_REF, name))
        img.colorspace_settings.name = "Non-Color"
        img.scale(1024, 1024)
        px = np.array(img.pixels[:], dtype=np.float32).reshape(1024, 1024, 4)
        bpy.data.images.remove(img)
        return px

    def save(px, path):
        img = bpy.data.images.new(os.path.basename(path), 1024, 1024, alpha=False)
        img.colorspace_settings.name = "Non-Color"
        img.pixels = px.reshape(-1)
        img.filepath_raw = path
        img.file_format = "PNG"
        img.save()
        bpy.data.images.remove(img)
    d = raw("Diffuse.jpg")
    lum = d[..., 0] * 0.30 + d[..., 1] * 0.59 + d[..., 2] * 0.11
    lum = np.clip(0.86 + (lum - lum.mean()) * 1.9, 0.0, 1.0)      # threads and slubs kept, a little clearer
    out = np.ones_like(d)
    out[..., 0], out[..., 1], out[..., 2] = lum, lum, lum
    save(out, CLOTH_COLOR)
    n = raw("nor_gl.jpg")           # OpenGL (+y) convention, which is what Unity reads
    n[..., 3] = 1.0
    save(n, CLOTH_NORMAL)


def mat(name, colour):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        m.diffuse_color = colour
        nt = m.node_tree
        bsdf = nt.nodes["Principled BSDF"]
        bsdf.inputs["Base Color"].default_value = colour
        bsdf.inputs["Roughness"].default_value = 0.8
        if name in CLOTH and os.path.exists(CLOTH_COLOR):
            bsdf.inputs["Roughness"].default_value = 0.93
            tex = nt.nodes.new("ShaderNodeTexImage")
            tex.image = bpy.data.images.load(CLOTH_COLOR, check_existing=True)
            mix = nt.nodes.new("ShaderNodeMixRGB")
            mix.blend_type = "MULTIPLY"
            mix.inputs[0].default_value = 1.0
            mix.inputs[2].default_value = colour
            nt.links.new(tex.outputs["Color"], mix.inputs[1])
            nt.links.new(mix.outputs[0], bsdf.inputs["Base Color"])
            ntex = nt.nodes.new("ShaderNodeTexImage")
            ntex.image = bpy.data.images.load(CLOTH_NORMAL, check_existing=True)
            ntex.image.colorspace_settings.name = "Non-Color"
            nm = nt.nodes.new("ShaderNodeNormalMap")
            nm.inputs["Strength"].default_value = 0.4
            nt.links.new(ntex.outputs["Color"], nm.inputs["Color"])
            nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    return m


COLOURS = {"Skin": (0.78, 0.58, 0.46, 1), "Hair": (0.03, 0.03, 0.035, 1), "Eyes": (0.05, 0.035, 0.03, 1),
           "Coat": (0.90, 0.87, 0.77, 1), "Collar": (1.0, 0.99, 0.95, 1), "Tie": (0.24, 0.15, 0.10, 1), "Button": (0.31, 0.23, 0.12, 1),
           "Trousers": (0.66, 0.61, 0.55, 1), "Shoe": (0.42, 0.33, 0.18, 1), "Sock": (0.98, 0.97, 0.93, 1),
           "Cotton": (0.92, 0.89, 0.79, 1)}


def make_object(name, origin, points, faces, material, coll, smooth=True, fix_normals=False):
    """points are Unity-space world positions; the object gets its origin at `origin`.
    Faces arrive counter-clockwise seen from outside in the authoring axes. u2b() is a reflection, so every face is
    written in reverse order: outer surfaces then face outward in Blender and in the FBX, and a lining that was
    lofted back inside faces inward. Nothing is recalculated or double-sided (fix_normals is no longer used)."""
    bm = bmesh.new()
    vs = [bm.verts.new(u2b(Vector(p) - Vector(origin))) for p in points]
    uvs = getattr(faces, "uv", None)
    layer = bm.loops.layers.uv.new("UVMap") if uvs else None
    for fi, f in enumerate(faces):
        try:
            face = bm.faces.new([vs[i] for i in reversed(f)])
        except ValueError:
            continue
        if uvs:
            for loop, uv in zip(face.loops, reversed(uvs[fi])):
                loop[layer].uv = uv
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = smooth
    me.materials.append(mat(material, COLOURS[material]))
    ob = bpy.data.objects.new(name, me)
    ob.location = u2b(origin)
    coll.objects.link(ob)
    return ob


def subset(verts, faces, face_ids, keep):
    """Faces whose vertices all pass keep(); returns compact points and faces plus the index map."""
    remap, pts, out = {}, [], []
    for fi in face_ids:
        f = faces[fi]
        if all(keep(verts[i]) for i in f):
            for i in f:
                if i not in remap:
                    remap[i] = len(pts)
                    pts.append(verts[i].copy())
            out.append([remap[i] for i in f])
    return pts, out, remap


class Faces(list):
    """Face list that also carries one uv per corner (metres of cloth / TILE)."""
    def __init__(self):
        super().__init__()
        self.uv = []


def loft_points(rings, n, xf, cap0, cap1, flip=False):
    """rings: (z, rx, ry, cx, cy, fn). xf maps the loft's local (x, y, z) to Unity space.
    Long gaps are filled in so folds have something to bend; u runs round the cloth, v along it.
    The surface faces outward where the rings advance along +z and inward where they come back (a turned hem or
    lining). `flip` is for a loft whose outside is built while z falls."""
    dense = [rings[0]]
    for a, b in zip(rings, rings[1:]):
        steps = int(abs(b[0] - a[0]) / 0.012) if (a[5] or b[5]) else 0
        fn = a[5] or b[5]
        for s in range(1, steps):
            t = s / steps
            dense.append(tuple(a[i] + (b[i] - a[i]) * t for i in range(5)) + (fn,))
        dense.append(b)
    rings = dense
    pts, faces = [], Faces()
    for z, rx, ry, cx, cy, fn in rings:
        for j in range(n):
            a = 2 * pi * j / n
            k = fn(a, z) if fn else 1.0
            pts.append(Vector(xf((cx + rx * k * cos(a), cy + ry * k * sin(a), z))))
    girth = sum(pi * (r[1] + r[2]) for r in rings) / len(rings)
    around = max(1, round(girth / TILE))            # whole repeats, so the weave closes without a seam
    v = [0.0]
    for a, b in zip(rings, rings[1:]):
        v.append(v[-1] + math.hypot(b[0] - a[0], ((b[1] + b[2]) - (a[1] + a[2])) * 0.5) / TILE)
    for r in range(len(rings) - 1):
        for j in range(n):
            a, b = r * n + j, r * n + (j + 1) % n
            faces.append([a, b, b + n, a + n])
            u0, u1 = around * j / n, around * (j + 1) / n
            faces.uv.append([(u0, v[r]), (u1, v[r]), (u1, v[r + 1]), (u0, v[r + 1])])
    for flag, r in ((cap0, 0), (cap1, len(rings) - 1)):
        if flag:
            c = len(pts)
            pts.append(Vector(xf((rings[r][3], rings[r][4], rings[r][0]))))
            for j in range(n):
                tri = [r * n + j, r * n + (j + 1) % n, c]
                uv = [(around * j / n, v[r]), (around * (j + 1) / n, v[r]), (around * (j + 0.5) / n, v[r] + 0.05)]
                if r == 0:                          # the first cap looks back along the loft
                    tri, uv = tri[::-1], uv[::-1]
                faces.append(tri)
                faces.uv.append(uv)
    if flip:
        for i in range(len(faces)):
            faces[i] = faces[i][::-1]
            faces.uv[i] = faces.uv[i][::-1]
    return pts, faces


def ribbon(path, half_width, half_thick, out):
    """Flat band laid along a path on the body (collar band, lapel); `out` is the way the cloth faces."""
    n, rings, pts, faces = 8, [], [], Faces()
    out = Vector(out).normalized()
    length = [0.0]
    for a, b in zip(path, path[1:]):
        length.append(length[-1] + (Vector(b) - Vector(a)).length)
    for i, p in enumerate(path):
        t = (Vector(path[min(i + 1, len(path) - 1)]) - Vector(path[max(i - 1, 0)])).normalized()
        side = t.cross(out).normalized()
        for j in range(n):
            a = 2 * pi * j / n
            pts.append(Vector(p) + side * (half_width * cos(a)) + out * (half_thick * sin(a)))
    for r in range(len(path) - 1):
        for j in range(n):
            a, b = r * n + j, r * n + (j + 1) % n
            faces.append([a + n, b + n, b, a])       # side x out runs against the path, hence this order
            u0, u1 = 2 * half_width * 2 * j / n / TILE, 2 * half_width * 2 * (j + 1) / n / TILE
            faces.uv.append([(u0, length[r + 1] / TILE), (u1, length[r + 1] / TILE), (u1, length[r] / TILE), (u0, length[r] / TILE)])
    for r in (0, len(path) - 1):
        c = len(pts)
        pts.append(Vector(path[r]))
        for j in range(n):
            tri = [r * n + j, r * n + (j + 1) % n, c]
            faces.append(tri if r == 0 else tri[::-1])
            faces.uv.append([(0, 0), (0.01, 0), (0, 0.01)])
    return pts, faces


def cloth(length, seed, weight=1.0, wrinkle_at=(), drape=0.0, folds=3, lap=None, creases=()):
    """Radius multiplier for hanging cloth. Long soft folds everywhere; `drape` adds the deep pleats a hem falls
    into; `wrinkle_at` (z, width, depth) gathers creases where a joint or a tie compresses the cloth;
    `lap` (angle, direction, depth) raises one panel over the other along the front opening;
    `creases` (z, angle, tilt, width, depth, span) are single large folds lying slantwise across the cloth: a raised
    ridge with a shadowed valley under it, each at its own place, so they read as folded cloth from a few metres."""
    def fn(a, z):
        u = max(0.0, min(1.0, z / length))
        k = 1.0 + weight * (0.05 * sin(folds * a + 2.2 * sin(2.5 * u + seed) + seed) +
                            0.025 * sin((2 * folds + 1) * a - 3.0 * u + 1.7 * seed)) * (0.4 + 0.6 * u)
        if drape:
            k += drape * (u ** 0.8) * (0.5 + 0.5 * sin(7 * a + 0.9 * sin(3.0 * u + seed) + 0.6 * sin(2 * a + seed))) ** 2.2
        for zc, width, depth in wrinkle_at:
            d = (z - zc) / width
            if abs(d) < 1.0:
                k += depth * sin(2 * pi * (z - zc) / 0.034 + 2.6 * sin(a + seed) + 1.1 * sin(3 * a)) * (1.0 - d * d) * (0.5 + 0.5 * sin(a + 0.4 * seed))
        for zc, a0, tilt, width, depth, span in creases:
            da = (a - a0 + pi) % (2 * pi) - pi
            if abs(da) < span:
                x = (z - zc - tilt * da) / width
                k += depth * cos(0.5 * pi * da / span) ** 2 * (math.exp(-x * x) - 0.95 * math.exp(-(x - 1.25) ** 2))
        if lap:
            d = (a - lap[0]) * lap[1]
            d = (d + pi) % (2 * pi) - pi
            if 0.0 < d < 0.6:
                k += lap[2] * (1.0 - d / 0.6)
        return k
    return fn

def mirror(ob, coll):
    """Left-side copy of a right-side piece."""
    me = ob.data.copy()
    bm = bmesh.new()
    bm.from_mesh(me)
    for v in bm.verts:
        v.co.x = -v.co.x            # Blender x is Unity -x; mirroring either is the same plane
    bmesh.ops.reverse_faces(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    left = bpy.data.objects.new(ob.name.replace("_R", "_L"), me)
    left.location = (-ob.location.x, ob.location.y, ob.location.z)
    coll.objects.link(left)
    return left


def hand_frame(joints):
    """Right hand of the base mesh: wrist, finger direction, index->little direction, back-of-hand normal."""
    w = joints["r-hand"]
    f = (joints["r-finger-3-1"] - w).normalized()
    side = (joints["r-finger-5-1"] - joints["r-finger-2-1"]).normalized()
    up = f.cross(side).normalized()
    side = up.cross(f).normalized()
    return w, f, side, up


# ------------------------------------------------------------------ third-person villager
def build_villager(verts, faces, groups, joints):
    coll = bpy.data.collections.new("DuskVillager")
    bpy.context.scene.collection.children.link(coll)
    body = groups["body"]
    down = lambda p: (p[0], -p[2], p[1])        # loft axis runs downward, loft y faces forward
    up = lambda p: (p[0], p[2], -p[1])          # loft axis runs upward, loft y faces backward
    fwd = lambda p: p

    def at(origin, xf):
        return lambda p: tuple(Vector(origin) + Vector(xf(p)))

    # ---- head: the MakeHuman face and skull, eyes, a cap of hair with a topknot
    neck = (0.0, 1.445, 0.007)
    pts, fs, _ = subset(verts, faces, body, lambda v: v.y > 1.452 and abs(v.x) < 0.13)
    head = make_object("Head__Skin", neck, pts, fs, "Skin", coll)
    eye_ids = groups["helper-l-eye"] + groups["helper-r-eye"]
    epts, efs, _ = subset(verts, faces, eye_ids, lambda v: True)
    make_object("Head__Eyes", neck, epts, efs, "Eyes", coll)

    def scalp(v):
        zz = v.z / S
        line = 6.75 + (7.92 - 6.75) * min(1.0, max(0.0, (zz + 0.55) / 1.55))
        return v.y / S - GROUND > line
    hpts, hfs, remap = subset(verts, faces, body, lambda v: v.y > 1.452 and scalp(v))
    centre = Vector((0.0, (7.55 + GROUND) * S, 0.02))
    hpts = [p + (p - centre).normalized() * 0.009 for p in hpts]
    make_object("Head__Hair", neck, hpts, hfs, "Hair", coll)
    # Hair is kept short at the crown to match the VARCO civilian costume reference.
    # Waist and shoulder origins stay identical so the network avatar animation still fits.
    waist = (0.0, 0.95, 0.0)
    f1 = cloth(0.40, 0.7, 0.45, wrinkle_at=[(0.02, 0.07, 0.035)], lap=(2 * pi - 1.2, -1, 0.035))
    rings = [(0.0, 0.168, 0.118, 0, 0, f1), (0.14, 0.172, 0.12, 0, 0, f1), (0.28, 0.182, 0.122, 0, 0.004, f1),
             (0.39, 0.186, 0.118, 0, 0.006, None), (0.445, 0.168, 0.10, 0, 0.008, None), (0.482, 0.10, 0.078, 0, 0.008, None),
             (0.505, 0.066, 0.064, 0, 0.004, None)]
    p, f = loft_points(rings, 28, at(waist, up), True, False)
    make_object("Torso__Coat", waist, p, f, "Coat", coll)
    # collar: the coat's own band crossing left over right at the chest, with the white neckband laid on it
    def front(x, y):
        h = y - waist[1]
        for a, b in zip(rings, rings[1:]):
            if a[0] <= h <= b[0]:
                t = (h - a[0]) / (b[0] - a[0])
                rx, ry, cy = a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t, a[4] + (b[4] - a[4]) * t
                return ry * math.sqrt(max(0.0, 1.0 - (x / rx) ** 2)) - cy
        return 0.06

    def lay(points, lift, count=12):
        path = []
        for i in range(count + 1):
            s = i / count * (len(points) - 1)
            k = min(int(s), len(points) - 2)
            x = points[k][0] + (points[k + 1][0] - points[k][0]) * (s - k)
            y = points[k][1] + (points[k + 1][1] - points[k][1]) * (s - k)
            path.append((x, y, front(x, y) + lift))
        return path
    # An upright cotton collar, a narrow shirt front, and short tailored lapels.
    left = [(-0.061,1.448),(-0.086,1.386),(-0.038,1.292),(-0.015,1.243)]
    right_lapel = [(-x,y) for x,y in left]
    for label,path in (("left",left),("right",right_lapel)):
        p,f = ribbon(lay(path,0.011),0.027,0.004,(0,0.18,1))
        make_object("Torso__Coat."+label,waist,p,f,"Coat",coll)
    p,f = ribbon(lay([(0,1.448),(0,1.367),(0,1.290),(0,1.215)],0.009),0.048,0.003,(0,0.10,1))
    make_object("Torso__Collar",waist,p,f,"Collar",coll)
    for px in (-0.026,0.026):
        p,f = ribbon(lay([(px,1.447),(px*1.42,1.419),(px*.4,1.405)],0.017),0.019,0.003,(0,0.23,1))
        make_object("Torso__Collar.tip."+str(px),waist,p,f,"Collar",coll)
    p,f=ribbon(lay([(0.,1.417),(-.004,1.361),(0.,1.308),(.006,1.242)],.022),.015,.004,(0,.14,1))
    make_object("Torso__Tie",waist,p,f,"Tie",coll)
    for i,height in enumerate((1.175,1.113,1.050,.985)):
        x=.009
        p,f=loft_points([(0,.009,.009,0,0,None),(.004,.009,.009,0,0,None),(.006,.006,.006,0,0,None)],
                         12,at((x,height,front(x,height)+.006),fwd),True,True)
        make_object("Torso__Button."+str(i),waist,p,f,"Button",coll)

    # The jacket falls to the high hip. Full-length trousers stay visible during the crouch.
    pelvis = (0.0, 0.91, 0.0)
    hem = cloth(.175,1.7,.42,drape=.13)
    p,f = loft_points([(0,.166,.116,0,0,hem),(.065,.171,.118,0,0,hem),
                       (.121,.177,.124,0,0,hem),(.169,.173,.123,0,0,hem),(.175,.169,.120,0,0,None)],
                      32,at((0.,.98,0.),down),False,False)
    make_object("Skirt__Coat",pelvis,p,f,"Coat",coll)

    right = []
    # ---- arm: jacket sleeve to the elbow, wide lower sleeve, MakeHuman hand
    shoulder, elbow, wrist = (0.212, 1.378, 0.0), (0.212, 1.108, 0.0), (0.212, 0.862, 0.0)
    # loft angle on the right arm: 0 outward, pi/2 forward, pi toward the body
    f3 = cloth(0.285, 1.3, 0.7, wrinkle_at=[(0.275, 0.07, 0.025)],
               creases=[(0.175, 1.2, 0.030, 0.017, 0.20, 1.5), (0.228, 0.2, -0.022, 0.014, 0.17, 1.3), (0.110, 2.6, 0.018, 0.020, 0.13, 1.2)])
    p, f = loft_points([(-0.045, 0.02, 0.024, -0.03, 0, None), (-0.03, 0.04, 0.046, -0.022, 0, None), (0.0, 0.056, 0.062, -0.008, 0, f3), (0.10, 0.062, 0.068, 0, 0, f3),
                        (0.20, 0.066, 0.072, 0, 0, f3), (0.285, 0.064, 0.070, 0, 0, f3)], 32, at(shoulder, down), True, False)
    right.append(make_object("UpperArm_R__Coat", shoulder, p, f, "Coat", coll))
    f4 = cloth(0.235, 3.4, 0.9, wrinkle_at=[(0.0, 0.06, 0.025)], drape=0.10,
               creases=[(0.030, 1.0, -0.028, 0.016, 0.22, 1.5), (0.085, 0.3, 0.034, 0.019, 0.19, 1.4), (0.150, 1.9, -0.020, 0.022, 0.15, 1.3)])
    rings = [(-0.035, 0.058, 0.064, 0, 0, None)] + [(z, 0.063 - 0.012 * (z / 0.235), 0.070 + 0.022 * sin(pi * min(1.0, z / 0.2)) - 0.02 * (z / 0.235), 0,
                                                     -0.012 * sin(pi * min(1.0, z / 0.22)), f4) for z in [0.21 * i / 9 for i in range(10)]]
    rings += [(0.2135, 0.0505, 0.0515, 0, 0, None), (0.217, 0.054, 0.055, 0, 0, None), (0.238, 0.054, 0.055, 0, 0, None),   # stitch line, doubled cuff
              (0.2395, 0.049, 0.050, 0, 0, None), (0.20, 0.046, 0.047, 0, 0, None)]                                       # turned inside
    p, f = loft_points(rings, 32, at(elbow, down), True, False)
    right.append(make_object("ForeArm_R__Coat", elbow, p, f, "Coat", coll))

    w, fdir, side, upv = hand_frame(joints)
    hp, hf, _ = subset(verts, faces, body, lambda v: v.x > 0.2 and (v - w).dot(fdir) > -0.03 and (v - w).length < 0.26)
    # hanging at the side: fingers down, back of the hand outward, index finger forward
    tx, ty, tz = Vector((0, 0, -1)), Vector((1, 0, 0)), Vector((0, -1, 0))
    posed = []
    for v in hp:
        d = v - w
        posed.append(Vector(wrist) + tx * d.dot(side) + ty * d.dot(upv) + tz * d.dot(fdir))
    right.append(make_object("Hand_R__Skin", wrist, posed, hf, "Skin", coll))

    # ---- leg: baggy trousers tied at the ankle, sock and shoe
    hip, knee, ankle = (0.095, 0.885, 0.0), (0.095, 0.458, 0.0), (0.095, 0.078, 0.0)
    f5 = cloth(0.44, 4.4, 0.9, wrinkle_at=[(0.43, 0.09, 0.05)], drape=0.09, folds=4)
    p, f = loft_points([(-0.05, 0.07, 0.08, 0, 0, None), (0.0, 0.094, 0.10, 0, 0, f5), (0.15, 0.098, 0.104, 0, 0, f5), (0.30, 0.092, 0.098, 0, 0, f5),
                        (0.44, 0.086, 0.09, 0, 0, f5)], 18, at(hip, down), True, True)
    right.append(make_object("Thigh_R__Trousers", hip, p, f, "Trousers", coll))
    f6 = cloth(0.36, 5.2, 1.0, wrinkle_at=[(0.0, 0.07, 0.05), (0.30, 0.08, 0.09)], folds=4)
    p, f = loft_points([(-0.03, 0.07, 0.074, 0, 0, None), (0.0, 0.085, 0.09, 0, 0, f6), (0.12, 0.088, 0.094, 0, -0.004, f6), (0.24, 0.08, 0.086, 0, -0.004, f6),
                        (0.315, 0.066, 0.07, 0, 0, f6), (0.335, 0.062, 0.066, 0, 0, None), (0.407, 0.060, 0.063, 0, 0, None)], 18, at(knee, down), True, True)
    right.append(make_object("Shin_R__Trousers", knee, p, f, "Trousers", coll))
    p, f = loft_points([(-0.03, 0.042, 0.046, 0, 0, None), (0.03, 0.04, 0.045, 0, 0.004, None), (0.062, 0.04, 0.05, 0, 0.012, None)], 14, at(ankle, down), True, True)
    right.append(make_object("Foot_R__Sock", ankle, p, f, "Sock", coll))
    sole = (0.095, 0.036, 0.0)
    p, f = loft_points([(-0.085, 0.022, 0.014, 0, -0.012, None), (-0.07, 0.038, 0.03, 0, -0.004, None), (-0.02, 0.044, 0.036, 0, 0.0, None),
                        (0.06, 0.047, 0.03, 0, -0.006, None), (0.12, 0.046, 0.024, 0, -0.010, None), (0.158, 0.034, 0.018, 0, -0.014, None),
                        (0.172, 0.016, 0.012, 0, -0.016, None)], 14, at(sole, fwd), True, True)
    right.append(make_object("Foot_R__Shoe", ankle, p, f, "Shoe", coll))
    for ob in right:
        mirror(ob, coll)
    return coll


# ------------------------------------------------------------------ first-person hand
FINGER_REACH = 0.0983       # wrist to the middle knuckle; DuskHandRig checks the imported size against this


def build_hand(verts, faces, groups, joints):
    coll = bpy.data.collections.new("DuskHand")
    bpy.context.scene.collection.children.link(coll)
    w, fdir, side, upv = hand_frame(joints)
    local = lambda v: Vector(((v - w).dot(side), (v - w).dot(upv), (v - w).dot(fdir)))
    pts, fs, _ = subset(verts, faces, groups["body"], lambda v: v.x > 0.2 and (v - w).dot(fdir) > -0.066 and (v - w).length < 0.3)
    pts = [local(v) for v in pts]
    ob = make_object("HandSkin", (0, 0, 0), pts, fs, "Skin", coll)

    chains = {}
    for fi in range(1, 6):
        js = [local(joints["r-finger-%d-%d" % (fi, k)]) for k in range(1, 5)]
        chains[fi] = [Vector((0, 0, 0))] + js          # wrist, base, two joints, tip

    arm = bpy.data.armatures.new("HandRig")
    aob = bpy.data.objects.new("HandRig", arm)
    coll.objects.link(aob)
    bpy.context.view_layer.objects.active = aob
    bpy.ops.object.mode_set(mode="EDIT")
    root = arm.edit_bones.new("Wrist")
    root.head, root.tail = u2b((0, 0, 0)), u2b((0, 0, 0.03))
    for fi, js in chains.items():
        parent = root
        for k in range(1, 4):
            b = arm.edit_bones.new("F%d_%d" % (fi, k))
            b.head, b.tail = u2b(js[k]), u2b(js[k + 1])
            b.parent = parent
            parent = b
    bpy.ops.object.mode_set(mode="OBJECT")

    # weights: nearest finger chain, then a short blend across each joint so the skin bends instead of breaking
    names = ["Wrist"] + ["F%d_%d" % (fi, k) for fi in range(1, 6) for k in range(1, 4)]
    vg = {n: ob.vertex_groups.new(name=n) for n in names}

    def seg(p, a, b):
        ab = b - a
        t = max(0.0, min(1.0, (p - a).dot(ab) / max(ab.length_squared, 1e-12)))
        return (p - (a + ab * t)).length, t, ab.length
    for i, p in enumerate(pts):
        best = None
        for fi, js in chains.items():
            for k in range(4):
                d, t, ln = seg(p, js[k], js[k + 1])
                if k == 0:
                    d *= 1.35 if fi > 1 else 1.1        # the palm belongs to the wrist unless clearly on a finger
                if best is None or d < best[0]:
                    best = (d, fi, k, t, ln)
        _, fi, k, t, ln = best
        bone = lambda kk: "Wrist" if kk == 0 else "F%d_%d" % (fi, kk)
        blend = 0.011 if fi > 1 else 0.014
        wts = {bone(k): 1.0}
        if k > 0 and t * ln < blend:
            s = 0.5 * (1.0 - t * ln / blend)
            wts = {bone(k): 1.0 - s, bone(k - 1): s}
        elif k < 3 and (1.0 - t) * ln < blend:
            s = 0.5 * (1.0 - (1.0 - t) * ln / blend)
            wts = {bone(k): 1.0 - s, bone(k + 1): s}
        for n, wv in wts.items():
            vg[n].add([i], wv, "REPLACE")
    ob.parent = aob
    ob.modifiers.new("Armature", "ARMATURE").object = aob

    # ---- unbleached cotton sleeve hanging from the wrist
    zc, zb, n_rings = -0.046, -0.42, 56

    def ring(z, shrink):
        u = min(1.0, max(0.0, (zc - z) / (zc - zb)))
        radius = (0.038 + (0.066 - 0.038) * (u ** 0.75)) * shrink
        drop = -(radius - 0.021) * 0.56 - 0.016 * u * u
        amp = 0.35 + 0.65 * u

        def folds(a, zz, u=u, amp=amp):
            hang = max(0.0, -sin(a))
            k = 1.0 + amp * (0.10 * sin(3 * a + 13.0 * u + 0.6) + 0.055 * sin(5 * a - 21.0 * u + 1.9))
            k += 0.05 * sin(46.0 * u + 2.0 * sin(a)) * (0.25 + hang) * (0.3 + u)
            return k + 0.05 * hang * hang
        return (z, radius * 1.10, radius, 0.0, drop, folds)
    rings = [ring(zc - 0.05, 0.90), ring(zc - 0.012, 0.93), ring(zc + 0.001, 0.965), ring(zc + 0.004, 1.0), ring(zc + 0.001, 1.045),
             ring(zc - 0.019, 1.045), ring(zc - 0.0215, 0.985), ring(zc - 0.024, 1.025)]         # lining, doubled cuff, stitch line
    rings += [ring(zc + (zb - zc) * i / n_rings, 1.0) for i in range(5, n_rings + 1)]
    p, f = loft_points(rings, 48, lambda q: q, False, False, flip=True)
    make_object("Sleeve", (0, 0, 0), p, f, "Cotton", coll)
    return coll, aob, chains


def export(coll, path, skinned):
    for o in bpy.context.scene.objects:
        o.select_set(o.name in coll.objects)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH", "ARMATURE"} if skinned else {"MESH"},
                             apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=not skinned,
                             axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", use_mesh_modifiers=False,
                             add_leaf_bones=False, bake_anim=False, path_mode="AUTO")


def render(name, cam_at, look_at, lens, hide):
    scene = bpy.context.scene
    for o in scene.objects:
        o.hide_render = o.name in hide.objects
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    scene.collection.objects.link(cam)
    cam.location = u2b(cam_at)
    target = bpy.data.objects.new("Target", None)
    scene.collection.objects.link(target)
    target.location = u2b(look_at)
    cam.constraints.new("TRACK_TO").target = target
    cam.data.lens, cam.data.clip_start = lens, 0.02
    scene.camera = cam
    if "Sun" not in bpy.data.objects:
        sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
        sun.data.energy = 3.0
        sun.rotation_euler = (math.radians(62), 0, math.radians(-50))
        scene.collection.objects.link(sun)
        world = bpy.data.worlds.new("W")
        world.use_nodes = True
        world.node_tree.nodes["Background"].inputs[0].default_value = (0.30, 0.31, 0.36, 1)
        scene.world = world
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.render.resolution_x, scene.render.resolution_y = 900, 760
    scene.render.filepath = os.path.join(HERE, name)
    bpy.ops.render.render(write_still=True)


def pose_hand(aob, chains, angles):
    """Preview only: curl the fingers the way DuskHandRig does, to check the skin weights."""
    bpy.context.view_layer.objects.active = aob
    bpy.ops.object.mode_set(mode="POSE")
    down, side = Vector((0, -1, 0)), Vector((1, 0, 0))
    for fi, js in chains.items():
        d = (js[2] - js[1]).normalized()
        toward = (side * 0.8 + down * 0.6).normalized() if fi == 1 else down
        axis_u = d.cross(toward).normalized()
        axis_b = Vector(u2b(axis_u))
        for k in range(1, 4):
            pb = aob.pose.bones["F%d_%d" % (fi, k)]
            bpy.context.view_layer.update()
            m = pb.matrix.copy()
            pivot = m.to_translation()
            rot = Matrix.Rotation(-math.radians(angles[0 if fi == 1 else 1][k - 1]), 4, axis_b)   # u2b is a reflection, so the angle changes sign
            pb.matrix = Matrix.Translation(pivot) @ rot @ Matrix.Translation(-pivot) @ m
    bpy.context.view_layer.update()
    bpy.ops.object.mode_set(mode="OBJECT")


if __name__ == "__main__":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.unit_settings.system = "METRIC"
    make_cloth_textures()
    data = load_base()
    villager = build_villager(*data)
    hand, rig, chains = build_hand(*data)
    export(villager, os.path.join(RES, "DuskVillager.fbx"), False)
    export(hand, os.path.join(RES, "DuskHand.fbx"), True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "DuskPeople.blend"))
    tri = lambda c: sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in c.objects if o.type == "MESH")
    print("DUSK_PEOPLE_OK villager=%d objects %d tris | hand=%d tris" % (len(villager.objects), tri(villager), tri(hand)))
    for ob in sorted(bpy.data.objects, key=lambda o: o.name):       # share of each surface that faces away from its middle
        if ob.type == "MESH":
            area = sum(q.area for q in ob.data.polygons)
            c = sum((q.center * q.area for q in ob.data.polygons), Vector()) / area
            print("OUTWARD after %s %.3f" % (ob.name, sum(q.area for q in ob.data.polygons if q.normal.dot(q.center - c) > 0) / area))
    if "--preview" in sys.argv:
        render("preview_villager.png", (1.6, 1.35, 2.6), (0.0, 0.88, 0.0), 50, hand)
        pose_hand(rig, chains, ((14, 22, 30), (48, 62, 40)))
        render("preview_hand.png", (-0.26, 0.24, 0.16), (0.0, -0.02, 0.02), 32, villager)
        print("DUSK_PEOPLE_PREVIEW")
