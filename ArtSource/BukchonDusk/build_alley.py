# -*- coding: utf-8 -*-
"""BlurryMemory - Bukchon dusk alley. Headless Blender build script (Blender 4.x).

Run:
    blender --background --python build_alley.py                (build + save .blend + export FBX)
    blender --background --python build_alley.py -- --preview   (also renders preview_walkstart.png)

Units are metres, Z up. The player stands at the origin looking along +Y:
    x < 0  left stone wall, gatehouse with the lantern
    x > 0  right timber shop on a granite plinth
    y > 6  the main road; the tram track comes from the south-east and bends left (west).

Writes:
    ArtSource/BukchonDusk/BukchonDuskAlley.blend                      editable source
    Assets/BlurryMemory/BukchonDusk/BukchonDuskAlley.fbx              Unity mesh
    Assets/BlurryMemory/BukchonDusk/Textures/*.png                    generated tile/plaster/paper maps
    Assets/BlurryMemory/BukchonDusk/BukchonDuskLayout.json            anchors + HDR sun column
Named anchors (empties): WalkStart (eye, 1.6 m), WalkTurn (track bend), LanternAnchor (lantern body
centre), SunFrom, GlowAnchor_##.  The stand-in lantern is the separate object "TempLantern".
"""
import bpy, math, os, random, json, sys
import numpy as np
from math import sin, cos, pi, radians, hypot, atan2

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(PROJECT, "Assets", "BlurryMemory", "BukchonDusk")
SURF = os.path.join(OUT, "Surfaces")
TEX = os.path.join(OUT, "Textures")
FBX = os.path.join(OUT, "BukchonDuskAlley.fbx")
BLEND = os.path.join(HERE, "BukchonDuskAlley.blend")
LAYOUT = os.path.join(OUT, "BukchonDuskLayout.json")
PREVIEW = os.path.join(HERE, "preview_walkstart.png")
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []

R = random.Random(7)

# name: tile size in metres, tint, colour/normal files, roughness, emission (r,g,b,strength)
MATS = {
    "Earth":      dict(tile=3.0, tint=(0.80, 0.74, 0.70), tex="PackedEarth", rough=0.95),
    "Stone":      dict(tile=1.4, tint=(0.78, 0.78, 0.80), tex="RoughStone", rough=0.9),
    "StoneWarm":  dict(tile=1.4, tint=(0.92, 0.84, 0.74), tex="RoughStone", rough=0.9),
    "Mortar":     dict(tile=2.0, tint=(0.30, 0.27, 0.25), tex="PackedEarth", rough=1.0),
    "Granite":    dict(tile=1.8, tint=(1.10, 1.08, 1.05), tex="RoughStone", rough=0.8),
    "Timber":     dict(tile=1.6, tint=(0.80, 0.74, 0.70), tex="WeatheredTimber", rough=0.85),
    "TimberDark": dict(tile=1.6, tint=(0.42, 0.37, 0.35), tex="WeatheredTimber", rough=0.85),
    "Brick":      dict(tile=1.6, tint=(1.12, 0.86, 0.78), tex="RedBrick", rough=0.9),
    "RoofTile":   dict(tile=1.2, tint=(1.0, 1.0, 1.0), tex="RoofTile", gen=True, rough=0.7),
    "TileEnd":    dict(tile=1.2, tint=(1.7, 1.65, 1.55), tex="RoofTile", gen=True, rough=0.8),
    "Plaster":    dict(tile=2.5, tint=(1.0, 1.0, 1.0), tex="Plaster", gen=True, rough=0.95),
    "WindowGlow": dict(tile=1.0, tint=(1.0, 1.0, 1.0), tex="Hanji", gen=True, rough=0.9, emit=(1.0, 0.62, 0.25, 3.0)),
    "WindowDim":  dict(tile=1.0, tint=(0.34, 0.33, 0.33), tex="Hanji", gen=True, rough=0.9),
    "ArchGlow":   dict(tile=1.0, tint=(1.0, 0.92, 0.8), tex="Hanji", gen=True, rough=0.4, emit=(1.0, 0.68, 0.32, 4.0)),
    "GlassDark":  dict(tile=1.0, tint=(0.05, 0.06, 0.08), rough=0.15),
    "Trim":       dict(tile=1.0, tint=(0.62, 0.60, 0.56), rough=0.7),
    "Iron":       dict(tile=1.0, tint=(0.07, 0.07, 0.08), rough=0.55, metal=0.8),
    "Rail":       dict(tile=1.0, tint=(0.30, 0.29, 0.29), rough=0.35, metal=1.0),
    "IvyA":       dict(tile=1.0, tint=(0.035, 0.075, 0.03), rough=0.6),
    "IvyB":       dict(tile=1.0, tint=(0.075, 0.105, 0.035), rough=0.6),
    "Vine":       dict(tile=1.0, tint=(0.14, 0.10, 0.07), rough=0.9),
    "Foliage":    dict(tile=1.0, tint=(0.72, 0.76, 0.72), tex="CourtyardTree", gen=True, rough=0.92),
    "Hill":       dict(tile=1.0, tint=(0.20, 0.22, 0.30), rough=1.0),
    "LanternPaperTemp": dict(tile=1.0, tint=(1.0, 0.45, 0.22), rough=0.8, emit=(1.0, 0.36, 0.12, 1.3)),
    "LanternTrim": dict(tile=1.0, tint=(0.05, 0.04, 0.04), rough=0.6),
    "Collision":  dict(tile=1.0, tint=(1.0, 0.0, 1.0), rough=1.0),
}


# ----------------------------------------------------------------------------- mesh builder
def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def norm(a):
    l = math.sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2]) or 1.0
    return (a[0] / l, a[1] / l, a[2] / l)


for label in ("Print", "Tailor", "Bakery"):
    MATS["ShopSign" + label] = dict(tile=1, tint=(1, 1, 1), rough=.89)


def painted_sign(x,y,z,material):
    board=MB()
    box(board,(x,y+.035,z),(1.78,.075,.58),"TimberDark")
    sign=[(x-.865,y-.009,z-.267),(x+.865,y-.009,z-.267),
          (x+.865,y-.009,z+.267),(x-.865,y-.009,z+.267)]
    board.add(sign,[(0,1,2,3)],material)
    board.uv[-1]=[(0,0),(1,0),(1,1),(0,1)]
    return board


class MB:
    """Accumulates vertices, faces, per-face material/smoothing and per-corner UVs (box projected, in metres)."""

    def __init__(self):
        self.v, self.f, self.fm, self.fs, self.uv, self.mats = [], [], [], [], [], []

    def mat(self, name):
        if name not in self.mats:
            self.mats.append(name)
        return self.mats.index(name)

    def add(self, verts, faces, mat, smooth=False, uv="box", off=(0.0, 0.0)):
        used = sorted({i for f in faces for i in f})
        if len(used) < len(verts):      # keep only referenced vertices
            lut = {old: new for new, old in enumerate(used)}
            verts = [verts[i] for i in used]
            faces = [tuple(lut[i] for i in f) for f in faces]
        b = len(self.v)
        self.v.extend(verts)
        m = self.mat(mat)
        tile = MATS[mat]["tile"]
        for f in faces:
            pts = [verts[i] for i in f]
            ax = 2
            if uv != "top":
                nx = ny = nz = 0.0
                for k in range(len(pts)):
                    p, q = pts[k], pts[(k + 1) % len(pts)]
                    nx += (p[1] - q[1]) * (p[2] + q[2])
                    ny += (p[2] - q[2]) * (p[0] + q[0])
                    nz += (p[0] - q[0]) * (p[1] + q[1])
                nx, ny, nz = abs(nx), abs(ny), abs(nz)
                ax = 2 if (nz >= nx and nz >= ny) else (0 if nx >= ny else 1)
            if ax == 2:
                uvs = [(p[0], p[1]) for p in pts]
            elif ax == 0:
                uvs = [(p[1], p[2]) for p in pts]
            else:
                uvs = [(p[0], p[2]) for p in pts]
            if uv == "rot":
                uvs = [(q, p) for p, q in uvs]
            self.uv.append([(p / tile + off[0], q / tile + off[1]) for p, q in uvs])
            self.f.append(tuple(b + i for i in f))
            self.fm.append(m)
            self.fs.append(smooth)

    def merge(self, o, rz=0.0, t=(0.0, 0.0, 0.0)):
        b = len(self.v)
        c, s = cos(rz), sin(rz)
        self.v.extend((x * c - y * s + t[0], x * s + y * c + t[1], z + t[2]) for x, y, z in o.v)
        remap = [self.mat(n) for n in o.mats]
        self.f.extend(tuple(b + i for i in f) for f in o.f)
        self.fm.extend(remap[m] for m in o.fm)
        self.fs.extend(o.fs)
        self.uv.extend(o.uv)

    def to_object(self, name, coll):
        me = bpy.data.meshes.new(name)
        me.from_pydata(self.v, [], self.f)
        me.polygons.foreach_set("material_index", self.fm)
        me.polygons.foreach_set("use_smooth", self.fs)
        layer = me.uv_layers.new(name="UVMap")
        flat = [c for face in self.uv for pair in face for c in pair]
        layer.data.foreach_set("uv", flat)
        for n in self.mats:
            me.materials.append(bpy.data.materials[n])
        me.update()
        ob = bpy.data.objects.new(name, me)
        coll.objects.link(ob)
        return ob


BOX_FACES = [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]


def frame_box(mb, c, ex, ey, ez, mat, uv="box", jit=0.0, off=(0.0, 0.0), smooth=False):
    """Box from a centre and three right-handed half-extent vectors."""
    vs = []
    for dz in (-1, 1):
        for dx, dy in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            j = (R.uniform(-jit, jit), R.uniform(-jit, jit), R.uniform(-jit, jit)) if jit else (0, 0, 0)
            vs.append((c[0] + dx * ex[0] + dy * ey[0] + dz * ez[0] + j[0],
                       c[1] + dx * ex[1] + dy * ey[1] + dz * ez[1] + j[1],
                       c[2] + dx * ex[2] + dy * ey[2] + dz * ez[2] + j[2]))
    mb.add(vs, BOX_FACES, mat, smooth=smooth, uv=uv, off=off)


def box(mb, c, s, mat, rz=0.0, **kw):
    cs, sn = cos(rz), sin(rz)
    frame_box(mb, c, (cs * s[0] / 2, sn * s[0] / 2, 0), (-sn * s[1] / 2, cs * s[1] / 2, 0), (0, 0, s[2] / 2), mat, **kw)


def _frame(p0, p1):
    a = norm((p1[0] - p0[0], p1[1] - p0[1], p1[2] - p0[2]))
    ref = (1.0, 0.0, 0.0) if abs(a[2]) > 0.99 else (0.0, 0.0, 1.0)
    side = norm(cross(ref, a))
    return a, side, cross(a, side)


def beam(mb, p0, p1, w, h, mat, **kw):
    a, side, up = _frame(p0, p1)
    l = math.dist(p0, p1) / 2
    c = ((p0[0] + p1[0]) / 2, (p0[1] + p1[1]) / 2, (p0[2] + p1[2]) / 2)
    frame_box(mb, c, (a[0] * l, a[1] * l, a[2] * l), (side[0] * w / 2, side[1] * w / 2, side[2] * w / 2),
              (up[0] * h / 2, up[1] * h / 2, up[2] * h / 2), mat, **kw)


def cyl(mb, p0, p1, r0, r1, mat, seg=8, caps=True, smooth=True, uv="box"):
    a, side, up = _frame(p0, p1)
    vs = []
    for p, r in ((p0, r0), (p1, r1)):
        for i in range(seg):
            t = 2 * pi * i / seg
            c, s = cos(t) * r, sin(t) * r
            vs.append((p[0] + side[0] * c + up[0] * s, p[1] + side[1] * c + up[1] * s, p[2] + side[2] * c + up[2] * s))
    faces = [(i, (i + 1) % seg, seg + (i + 1) % seg, seg + i) for i in range(seg)]
    mb.add(vs, faces, mat, smooth=smooth, uv=uv)
    if caps:
        mb.add(vs, [tuple(reversed(range(seg))), tuple(range(seg, 2 * seg))], mat, uv=uv)


def lathe(mb, c, prof, mat, seg=12, smooth=True):
    """prof: [(radius, z)] bottom to top, revolved around the vertical through c."""
    vs = []
    for r, z in prof:
        for i in range(seg):
            t = 2 * pi * i / seg
            vs.append((c[0] + cos(t) * max(r, 0.002), c[1] + sin(t) * max(r, 0.002), c[2] + z))
    faces = []
    for j in range(len(prof) - 1):
        for i in range(seg):
            i2 = (i + 1) % seg
            faces.append((j * seg + i, j * seg + i2, (j + 1) * seg + i2, (j + 1) * seg + i))
    mb.add(vs, faces, mat, smooth=smooth)
    n = (len(prof) - 1) * seg
    mb.add(vs, [tuple(reversed(range(seg))), tuple(range(n, n + seg))], mat)


def sweep(mb, pts, prof, mat, smooth=False, uv="box", caps=True):
    """Sweep a (lateral, up) profile, counter-clockwise, along a path of (x, y[, z]) points."""
    m = len(prof)
    vs = []
    for i, p in enumerate(pts):
        a, b = pts[max(i - 1, 0)], pts[min(i + 1, len(pts) - 1)]
        tx, ty = b[0] - a[0], b[1] - a[1]
        l = hypot(tx, ty) or 1.0
        nx, ny = -ty / l, tx / l
        pz = p[2] if len(p) > 2 else 0.0
        vs.extend((p[0] + nx * pa, p[1] + ny * pa, pz + ph) for pa, ph in prof)
    faces = []
    for i in range(len(pts) - 1):
        for k in range(m):
            k2 = (k + 1) % m
            faces.append((i * m + k, i * m + k2, (i + 1) * m + k2, (i + 1) * m + k))
    mb.add(vs, faces, mat, smooth=smooth, uv=uv)
    if caps:
        e = (len(pts) - 1) * m
        mb.add(vs, [tuple(reversed(range(m))), tuple(range(e, e + m))], mat, uv=uv)


def stone(mb, c, size, mat, seg=8, rings=5, rz=0.0, power=0.6, jit=0.06):
    """Rounded, slightly irregular block (superellipsoid with jitter)."""
    hx, hy, hz = size[0] / 2, size[1] / 2, size[2] / 2
    cs, sn = cos(rz), sin(rz)

    def pt(dx, dy, dz):
        x = math.copysign(abs(dx) ** power, dx) * hx * (1 + R.uniform(-jit, jit))
        y = math.copysign(abs(dy) ** power, dy) * hy * (1 + R.uniform(-jit, jit))
        z = math.copysign(abs(dz) ** power, dz) * hz * (1 + R.uniform(-jit, jit))
        return (c[0] + x * cs - y * sn, c[1] + x * sn + y * cs, c[2] + z)

    vs = [pt(0, 0, -1)]
    for j in range(1, rings):
        ph = pi * j / rings - pi / 2
        for i in range(seg):
            th = 2 * pi * i / seg
            vs.append(pt(cos(ph) * cos(th), cos(ph) * sin(th), sin(ph)))
    vs.append(pt(0, 0, 1))
    top = len(vs) - 1
    faces = []
    for i in range(seg):
        i2 = (i + 1) % seg
        faces.append((0, 1 + i2, 1 + i))
        for j in range(rings - 2):
            a = 1 + j * seg
            faces.append((a + i, a + i2, a + seg + i2, a + seg + i))
        a = 1 + (rings - 2) * seg
        faces.append((a + i, a + i2, top))
    mb.add(vs, faces, mat, smooth=True, off=(R.random(), R.random()))


def wire(mb, p0, p1, sag, r=0.012, n=8, mat="Iron"):
    pts = []
    for i in range(n + 1):
        t = i / n
        pts.append((p0[0] + (p1[0] - p0[0]) * t, p0[1] + (p1[1] - p0[1]) * t,
                    p0[2] + (p1[2] - p0[2]) * t - sag * 4 * t * (1 - t)))
    for a, b in zip(pts, pts[1:]):
        cyl(mb, a, b, r, r, mat, seg=4, caps=False)


# ----------------------------------------------------------------------------- walls and roofs
def wall_cap(mb, length, h, thick):
    """Tiled coping: sloped slab, round cover tiles with end discs, and a ridge roll."""
    w = thick + 0.34
    sweep(mb, [(0, 0), (length, 0)],
          [(-w / 2, h), (w / 2, h), (w / 2, h + 0.05), (0.0, h + 0.2), (-w / 2, h + 0.05)], "RoofTile")
    x = 0.12
    while x < length - 0.05:
        for sd in (-1, 1):
            cyl(mb, (x, 0, h + 0.215), (x, sd * (w / 2 + 0.01), h + 0.075), 0.055, 0.055, "RoofTile", seg=6, caps=False)
            cyl(mb, (x, sd * (w / 2 + 0.004), h + 0.074), (x, sd * (w / 2 + 0.036), h + 0.068), 0.06, 0.06, "TileEnd", seg=8)
        x += 0.22
    cyl(mb, (0, 0, h + 0.245), (length, 0, h + 0.245), 0.075, 0.075, "RoofTile", seg=8)


def stone_wall(length, h, thick=0.5, seg=8, rings=5, both=True, cap=True):
    """Irregular rubble wall along local +X. Stones sit on the -Y face (and +Y when both=True)."""
    mb = MB()
    box(mb, (length / 2, 0, h / 2), (length, thick * 0.62, h), "Mortar")
    z, course = 0.0, 0
    while z < h - 0.05:
        ch = R.uniform(0.2, 0.32) * (1.3 if course == 0 else 1.0)
        if h - z - ch < 0.14:
            ch = h - z
        for sd in ((-1, 1) if both else (-1,)):
            x = -R.uniform(0.0, 0.2)
            while x < length - 0.05:
                sl = R.uniform(0.28, 0.6) * (1.25 if course == 0 else 1.0)
                x0, x1 = max(0.0, x), min(length, x + sl)
                if x1 - x0 > 0.1:
                    stone(mb, ((x0 + x1) / 2, sd * thick * 0.31, z + ch / 2),
                          ((x1 - x0) * 1.08, thick * 0.42, ch * 1.1),
                          "StoneWarm" if R.random() < 0.3 else "Stone", seg, rings, rz=R.uniform(-0.05, 0.05))
                x += sl
        z += ch
        course += 1
    if cap:
        wall_cap(mb, length, h, thick)
    return mb


def roof(mb, L, W, z_eave, z_ridge, wall_half, lift=0.25):
    """Curved tiled gable roof: ridge along local X, concave slopes, raised corners, round tile rows."""
    P = 0.30
    L = round(L / P) * P
    H = z_ridge - z_eave

    def zs(u, v):
        t = min(1.0, abs(v) / W)
        return z_ridge - H * (1 - (1 - t) ** 1.55) + lift * (abs(u) / (L / 2)) ** 3 * t * t

    nu = int(round(L / P)) * 6
    rows = 7
    vvals = [-W + W * j / rows for j in range(rows)] + [0.0] + [W * j / rows for j in range(1, rows + 1)]
    nv = len(vvals)
    top, bot = [], []
    for v in vvals:
        for i in range(nu + 1):
            u = -L / 2 + L * i / nu
            z = zs(u, v)
            top.append((u, v, z + 0.05 * max(0.0, cos(2 * pi * u / P)) ** 0.8))
            bot.append((u, v, z - 0.09))
    tf, bf = [], []
    for j in range(nv - 1):
        for i in range(nu):
            a = j * (nu + 1) + i
            tf.append((a, a + 1, a + nu + 2, a + nu + 1))
            bf.append((a, a + nu + 1, a + nu + 2, a + 1))
    mb.add(top, tf, "RoofTile", smooth=True, uv="top")
    mb.add(bot, bf, "TimberDark", uv="top")
    n = len(top)
    both = top + bot
    edge = []
    last = (nv - 1) * (nu + 1)
    for i in range(nu):
        edge.append((i, n + i, n + i + 1, i + 1))
        edge.append((last + i + 1, n + last + i + 1, n + last + i, last + i))
    for j in range(nv - 1):
        a, b = j * (nu + 1), (j + 1) * (nu + 1)
        edge.append((b, n + b, n + a, a))
        edge.append((a + nu, n + a + nu, n + b + nu, b + nu))
    mb.add(both, edge, "RoofTile")
    ridge = [(-L / 2 + L * i / 24, 0.0, z_ridge + 0.02 + lift * 0.7 * (abs(-1 + 2 * i / 24)) ** 3) for i in range(25)]
    sweep(mb, ridge, [(-0.13, 0.0), (0.13, 0.0), (0.13, 0.2), (0.09, 0.27), (-0.09, 0.27), (-0.13, 0.2)], "RoofTile")
    k = -int(L / 2 / P)
    while k * P <= L / 2 + 1e-6:
        u = k * P
        for sd in (-1, 1):
            z = zs(u, W) + 0.012
            cyl(mb, (u, sd * (W - 0.01), z), (u, sd * (W + 0.03), z - 0.006), 0.058, 0.058, "TileEnd", seg=8)
        k += 1
    u = -L / 2 + 0.25
    while u < L / 2 - 0.2:
        for sd in (-1, 1):
            cyl(mb, (u, sd * (wall_half - 0.05), zs(u, wall_half) - 0.15),
                (u, sd * (W - 0.1), zs(u, W - 0.1) - 0.13), 0.042, 0.042, "TimberDark", seg=6)
        u += 0.42
    return zs


# ----------------------------------------------------------------------------- timber buildings
class Face:
    """A wall plane: s runs along the wall, out is the outward distance, z is up."""

    def __init__(self, mb, o, a, length):
        self.mb, self.o, self.a, self.len = mb, o, a, length
        self.n = (a[1], -a[0])

    def p(self, s, out, z):
        return (self.o[0] + self.a[0] * s + self.n[0] * out, self.o[1] + self.a[1] * s + self.n[1] * out, z)

    def bx(self, s, out, z, ls, lo, lz, mat, **kw):
        a, n = self.a, self.n
        frame_box(self.mb, self.p(s, out, z), (a[0] * ls / 2, a[1] * ls / 2, 0), (-n[0] * lo / 2, -n[1] * lo / 2, 0),
                  (0, 0, lz / 2), mat, **kw)

    def bar(self, s0, z0, s1, z1, w, depth, out, mat):
        a, n = self.a, self.n
        ln = hypot(s1 - s0, z1 - z0)
        us, uz = (s1 - s0) / ln, (z1 - z0) / ln
        e = (a[0] * us, a[1] * us, uz)
        ez = cross(e, (-n[0], -n[1], 0.0))
        frame_box(self.mb, self.p((s0 + s1) / 2, out, (z0 + z1) / 2), (e[0] * ln / 2, e[1] * ln / 2, e[2] * ln / 2),
                  (-n[0] * depth / 2, -n[1] * depth / 2, 0), (ez[0] * w / 2, ez[1] * w / 2, ez[2] * w / 2), mat)

    def poly(self, pts, out, mat):
        self.mb.add([self.p(s, out, z) for s, z in pts], [tuple(range(len(pts)))], mat)


def lattice_segments(pat, x0, y0, x1, y1):
    """Bar centre-lines for the five traditional lattice patterns used across the street."""
    w, h = x1 - x0, y1 - y0
    seg = []
    if pat == 0:      # ttisal: dense uprights with three bands of cross bars
        n = max(3, int(round(w / 0.085)))
        seg += [(x0 + w * i / n, y0, x0 + w * i / n, y1) for i in range(1, n)]
        for cy in (y0 + h * 0.14, y0 + h * 0.5, y0 + h * 0.86):
            seg += [(x0, cy + d, x1, cy + d) for d in (-0.05, 0.0, 0.05)]
    elif pat == 1:    # jeongja: square grid
        n, m = max(2, int(round(w / 0.12))), max(2, int(round(h / 0.12)))
        seg += [(x0 + w * i / n, y0, x0 + w * i / n, y1) for i in range(1, n)]
        seg += [(x0, y0 + h * j / m, x1, y0 + h * j / m) for j in range(1, m)]
    elif pat == 2:    # yongja: two uprights, three rails
        seg += [(x0 + w * f, y0, x0 + w * f, y1) for f in (0.33, 0.67)]
        seg += [(x0, y0 + h * f, x1, y0 + h * f) for f in (0.25, 0.5, 0.75)]
    elif pat == 3:    # aja: nested frames joined at the middles
        for f in (0.16, 0.34):
            a0, a1, b0, b1 = x0 + w * f, x1 - w * f, y0 + h * f, y1 - h * f
            seg += [(a0, b0, a1, b0), (a0, b1, a1, b1), (a0, b0, a0, b1), (a1, b0, a1, b1)]
        cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
        seg += [(cx, y0, cx, y0 + h * 0.34), (cx, y1 - h * 0.34, cx, y1), (x0, cy, x0 + w * 0.34, cy), (x1 - w * 0.34, cy, x1, cy)]
    else:             # bitsal: diagonal net
        step = 0.11 * math.sqrt(2)
        c = -w
        while c < h:
            xa, xb = max(0.0, -c), min(w, h - c)
            if xb - xa > 0.03:
                seg.append((x0 + xa, y0 + xa + c, x0 + xb, y0 + xb + c))
                seg.append((x1 - xa, y0 + xa + c, x1 - xb, y0 + xb + c))
            c += step
    return seg


def lattice(F, s0, s1, z0, z1, pat, lit, inside_frame=False):
    fw = 0.07
    mid, midz = (s0 + s1) / 2, (z0 + z1) / 2
    F.bx(mid, -0.02, z0 + fw / 2, s1 - s0, 0.09, fw, "TimberDark")
    F.bx(mid, -0.02, z1 - fw / 2, s1 - s0, 0.09, fw, "TimberDark")
    for s in (s0 + fw / 2, s1 - fw / 2):
        F.bx(s, -0.02, midz, fw, 0.09, z1 - z0 - 2 * fw, "TimberDark", uv="rot")
    F.bx(mid, -0.075, midz, s1 - s0 - 0.02, 0.012, z1 - z0 - 0.02, "WindowGlow" if lit else "WindowDim",
         off=(R.random(), R.random()))
    n = max(1, int(round((s1 - s0 - 2 * fw) / 0.8)))
    sw = (s1 - s0 - 2 * fw) / n
    for k in range(n):
        a0, a1, b0, b1 = s0 + fw + k * sw, s0 + fw + (k + 1) * sw, z0 + fw, z1 - fw
        t = 0.035
        F.bx((a0 + a1) / 2, -0.04, b0 + t / 2, a1 - a0, 0.04, t, "Timber")
        F.bx((a0 + a1) / 2, -0.04, b1 - t / 2, a1 - a0, 0.04, t, "Timber")
        F.bx(a0 + t / 2, -0.04, (b0 + b1) / 2, t, 0.04, b1 - b0 - 2 * t, "Timber", uv="rot")
        F.bx(a1 - t / 2, -0.04, (b0 + b1) / 2, t, 0.04, b1 - b0 - 2 * t, "Timber", uv="rot")
        for q in lattice_segments(pat, a0 + t, b0 + t, a1 - t, b1 - t):
            F.bar(q[0], q[1], q[2], q[3], 0.018, 0.022, -0.045, "Timber")
            if inside_frame:
                F.bar(q[0], q[1], q[2], q[3], 0.026, 0.033, -0.107, "TimberDark")
        if inside_frame:
            for edge in (a0 + t / 2, a1 - t / 2):
                F.bx(edge,-.11,(b0+b1)/2,.065,.044,b1-b0,"TimberDark")
            for rail in (b0+t/2,b1-t/2):
                F.bx((a0+a1)/2,-.11,rail,a1-a0,.044,.055,"TimberDark")


def boards(F, s0, s1, z0, z1):
    """Board-on-board cladding: wide under boards with narrower cover boards lapped over the joints."""
    F.bx((s0 + s1) / 2, -0.1, (z0 + z1) / 2, s1 - s0, 0.04, z1 - z0, "TimberDark", uv="rot")
    pitch = 0.25
    n = max(1, int(round((s1 - s0) / pitch)))
    pitch = (s1 - s0) / n
    for i in range(n):
        s = s0 + pitch * (i + 0.5)
        drop = R.uniform(0.0, 0.035)
        F.bx(s, -0.062, (z0 - drop + z1) / 2, pitch * R.uniform(0.84, 0.93), 0.028, z1 - z0 + drop, "Timber",
             uv="rot", jit=0.003, off=(R.random(), R.random()))
    for i in range(1, n):
        s = s0 + pitch * i + R.uniform(-0.008, 0.008)
        drop = R.uniform(0.0, 0.05)
        F.bx(s, -0.034, (z0 - drop + z1) / 2, R.uniform(0.1, 0.13), 0.026, z1 - z0 + drop,
             "Timber" if R.random() < 0.7 else "TimberDark", uv="rot", jit=0.004, off=(R.random(), R.random()))


def door(F, s0, s1, z0, z1):
    """Double plank door with battens and iron studs."""
    mid = (s0 + s1) / 2
    F.bx(mid, -0.1, (z0 + z1) / 2, s1 - s0, 0.03, z1 - z0, "TimberDark", uv="rot")
    for a, b in ((s0 + 0.01, mid - 0.006), (mid + 0.006, s1 - 0.01)):
        n = 5
        pw = (b - a) / n
        for i in range(n):
            F.bx(a + pw * (i + 0.5), -0.06, (z0 + z1) / 2, pw * 0.96, 0.045, z1 - z0 - 0.02, "Timber",
                 uv="rot", jit=0.002, off=(R.random(), R.random()))
        for zf in (0.22, 0.78):
            zz = z0 + (z1 - z0) * zf
            F.bx((a + b) / 2, -0.025, zz, b - a - 0.04, 0.03, 0.11, "TimberDark")
            for i in range(n):
                F.bx(a + pw * (i + 0.5), -0.004, zz, 0.035, 0.014, 0.035, "Iron")
    for sgn in (-1, 1):
        F.bx(mid + sgn * 0.09, -0.02, z0 + (z1 - z0) * 0.5, 0.05, 0.03, 0.14, "Iron")


def building(L, D, faces, plinth=0.45, wall=2.6, eave=0.8, gable=0.7, rise=1.7, post=0.2, plinth_out=0.25, walkable=False):
    """Post-and-beam house. faces: {'S','E','N','W'} -> list of bays ('board','plaster','door','win:<pattern>[:dark]').
    Local frame: X along the ridge, front (S) faces -Y. Returns the mesh in local space."""
    mb = MB()
    zt = plinth + wall
    box(mb, (0, 0, plinth / 2 - 0.02), (L + 2 * plinth_out - 0.12, D + 2 * plinth_out - 0.12, plinth - 0.04), "Granite")
    if not walkable:
        box(mb, (0, 0, zt / 2 + plinth / 2), (L - 0.3, D - 0.3, zt - plinth), "TimberDark", uv="rot")
    spec = {"S": ((-L / 2, -D / 2), (1, 0), L), "E": ((L / 2, -D / 2), (0, 1), D),
            "N": ((L / 2, D / 2), (-1, 0), L), "W": ((-L / 2, D / 2), (0, -1), D)}
    for key, (o, a, ln) in spec.items():
        F = Face(mb, o, a, ln)
        s = -plinth_out
        while s < ln + plinth_out - 0.05:      # granite plinth blocks, two courses with staggered joints
            for row, zc, hh in ((0, plinth * 0.27, plinth * 0.54), (1, plinth * 0.76, plinth * 0.48)):
                bl = R.uniform(0.6, 1.1)
                b0, b1 = max(-plinth_out, s + row * 0.3), min(ln + plinth_out, s + row * 0.3 + bl)
                if b1 - b0 > 0.15:
                    F.bx((b0 + b1) / 2, plinth_out - 0.12 + R.uniform(-0.015, 0.015), zc, b1 - b0 - 0.012, 0.26, hh - 0.01,
                         "Granite", jit=0.008, off=(R.random(), R.random()))
            s += R.uniform(0.75, 1.05)
        bays = faces[key]
        bw = ln / len(bays)
        F.bx(ln / 2, -post / 2 + 0.02, zt - 0.11, ln + 0.04, post, 0.22, "TimberDark")
        F.bx(ln / 2, -post / 2 + 0.02, plinth + 0.06, ln, post * 0.8, 0.12, "TimberDark")
        for i in range(len(bays)):
            F.bx(i * bw, -post / 2 + 0.02, (plinth + zt) / 2, post, post, zt - plinth, "TimberDark", uv="rot")
            s0, s1 = i * bw + post / 2, (i + 1) * bw - post / 2
            z0, z1 = plinth + 0.12, zt - 0.22
            kind = bays[i].split(":")
            if kind[0] == "board":
                boards(F, s0, s1, z0, z1)
                for zz in (plinth + 0.95, plinth + 1.95):
                    F.bx((s0 + s1) / 2, -0.012, zz, s1 - s0, 0.045, 0.075, "TimberDark")
            elif kind[0] == "plaster":
                F.bx((s0 + s1) / 2, -0.09, (z0 + z1) / 2, s1 - s0, 0.05, z1 - z0, "Plaster", off=(R.random(), R.random()))
                F.bx((s0 + s1) / 2, -0.05, plinth + 1.05, s1 - s0, 0.07, 0.09, "TimberDark")
            elif kind[0] == "door":
                zd = plinth + 2.0
                if not walkable or key != "S":
                    door(F, s0 + 0.12, s1 - 0.12, z0, zd)
                for s in (s0 + 0.06, s1 - 0.06):
                    F.bx(s, -0.05, (z0 + zd) / 2, 0.12, 0.12, zd - z0, "TimberDark", uv="rot")
                F.bx((s0 + s1) / 2, -0.05, zd + 0.06, s1 - s0, 0.12, 0.12, "TimberDark")
                F.bx((s0 + s1) / 2, -0.09, (zd + 0.12 + z1) / 2, s1 - s0, 0.05, z1 - zd - 0.12, "Plaster")
            else:
                zw0, zw1 = plinth + 0.82, plinth + 2.08
                boards(F, s0, s1, z0, zw0)
                lattice(F, s0, s1, zw0, zw1, int(kind[1]), len(kind) < 3, inside_frame=walkable)
                F.bx((s0 + s1) / 2, -0.09, (zw1 + z1) / 2, s1 - s0, 0.05, z1 - zw1, "Plaster", off=(R.random(), R.random()))
    W = D / 2 + eave
    zs = roof(mb, L + 2 * gable, W, zt - 0.05, zt + rise, D / 2)
    prof = [(-D / 2, zt - 0.02), (D / 2, zt - 0.02)]
    prof += [(v, zs(0, v) - 0.1) for v in [D / 2 - D * i / 10 for i in range(11)]]
    sweep(mb, [(L / 2 - 0.1, 0), (L / 2 - 0.02, 0)], prof, "Plaster")
    sweep(mb, [(-L / 2 + 0.02, 0), (-L / 2 + 0.1, 0)], prof, "Plaster")
    for sgn in (-1, 1):
        beam(mb, (sgn * (L / 2 - 0.01), -D / 2, zt + 0.02), (sgn * (L / 2 - 0.01), D / 2, zt + 0.02), 0.18, 0.2, "TimberDark")
        beam(mb, (sgn * (L / 2 - 0.01), 0, zt), (sgn * (L / 2 - 0.01), 0, zt + rise - 0.2), 0.16, 0.16, "TimberDark", uv="rot")
    return mb


# ----------------------------------------------------------------------------- brick house
def arched(F, sc, zb, w, h, lit, is_door=False, opened=False):
    r = w / 2
    arc = [(sc + r * cos(pi * i / 10), zb + h + r * sin(pi * i / 10)) for i in range(11)]
    glass = "ArchGlow" if lit else "GlassDark"
    if is_door:
        if not opened:
            F.bx(sc, 0.025, zb + h / 2, w, 0.05, h, "TimberDark", uv="rot")
            F.bx(sc, 0.06, zb + h / 2, 0.04, 0.03, h, "Timber")
        F.poly(arc, 0.03, glass)
    else:
        F.poly([(sc - r, zb), (sc + r, zb)] + arc, 0.03, glass)
        F.bx(sc, 0.045, zb + (h + r) / 2, 0.045, 0.03, h + r, "Trim")
        for zz in (zb + h * 0.5, zb + h):
            F.bx(sc, 0.045, zz, w, 0.03, 0.045, "Trim")
    for sgn in (-1, 1):
        F.bar(sc + sgn * (r + 0.07), zb, sc + sgn * (r + 0.07), zb + h, 0.16, 0.12, 0.06, "Granite")
    ro = r + 0.07
    for i in range(10):
        a0, a1 = pi * i / 10, pi * (i + 1) / 10
        F.bar(sc + ro * cos(a0), zb + h + ro * sin(a0), sc + ro * cos(a1), zb + h + ro * sin(a1), 0.16, 0.12, 0.06, "Granite")
    F.bx(sc, 0.09, zb + h + ro + 0.06, 0.2, 0.18, 0.3, "Granite")
    if not is_door:
        F.bx(sc, 0.08, zb - 0.06, w + 0.4, 0.2, 0.12, "Granite")


def brick_house():
    """Two-storey Western brick building with arched windows, string courses, quoins and a balustrade."""
    mb = MB()
    Wd, D, base, f1, f2 = 12.0, 8.0, 0.6, 3.7, 3.5
    top = base + f1 + f2
    box(mb, (0, 0, base / 2), (Wd + 0.3, D + 0.3, base), "Granite")
    # Solid masonry upstairs, with a full-height ground floor beyond the arcade door.
    box(mb, (0, 0, base + f1 + f2 / 2), (Wd, D, f2), "Brick")
    for x in (-Wd/2+.10, Wd/2-.10):
        box(mb, (x,0,base+f1/2),(.20,D,f1),"Brick")
    box(mb, (0,D/2-.10,base+f1/2),(Wd,.20,f1),"Brick")
    # Front masonry fits around the four arched windows and the open centre.
    brick_spans=((-6,-5.35),(-4.25,-3.05),(-1.75,-.75),(.75,1.75),(3.05,4.25),(5.35,6))
    for a,b in brick_spans:
        box(mb,((a+b)/2,-D/2+.10,base+f1/2),(b-a,.20,f1),"Brick")
    for window in (-4.8,-2.4,2.4,4.8):
        box(mb,(window,-D/2+.10,base+.475),(1.36,.20,.95),"Brick")
        box(mb,(window,-D/2+.10,base+3.34),(1.36,.20,.72),"Brick")
    box(mb,(0,-D/2+.10,base+3.35),(1.5,.20,.70),"Brick")
    box(mb,(0,0,base+.015),(Wd-.18,D-.12,.10),"Timber")
    box(mb, (0, 0, base + f1), (Wd + 0.16, D + 0.16, 0.18), "Granite")
    box(mb, (0, 0, top + 0.1), (Wd + 0.44, D + 0.44, 0.24), "Granite")
    box(mb, (0, 0, top - 0.12), (Wd + 0.2, D + 0.2, 0.22), "Granite")
    box(mb, (0, 0, top + 0.3), (Wd - 0.7, D - 0.7, 0.2), "RoofTile")
    spec = {"S": ((-Wd / 2, -D / 2), (1, 0), Wd, 5), "E": ((Wd / 2, -D / 2), (0, 1), D, 3),
            "N": ((Wd / 2, D / 2), (-1, 0), Wd, 5), "W": ((-Wd / 2, D / 2), (0, -1), D, 3)}
    for key, (o, a, ln, nb) in spec.items():
        F = Face(mb, o, a, ln)
        bw = ln / nb
        for i in range(nb):
            sc = bw * (i + 0.5)
            centre = key == "S" and i == nb // 2
            if centre:
                arched(F, sc, base, 1.5, 2.2, True, is_door=True, opened=True)
                for k in range(3):     # entrance steps
                    depth = 0.35 * (3 - k)
                    F.bx(sc, depth / 2, 0.1 + 0.2 * k, 2.6, depth, 0.2, "Granite", jit=0.004)
            else:
                arched(F, sc, base + 0.95, 1.05, 1.5, key == "S" and i in (1, 3) or key == "E" and i == 1)
            arched(F, sc, base + f1 + 0.8, 1.05, 1.5, key in ("S", "E", "W") or i % 2 == 0)
        for i in range(nb + 1):        # brick pilasters between bays
            F.bx(bw * i, 0.04, base + (f1 + f2) / 2, 0.42, 0.1, f1 + f2 - 0.3, "Brick")
        z = base + 0.2
        k = 0
        while z < top - 0.4:           # granite quoins at the corner
            F.bx(0.0, 0.03, z, 0.62 if k % 2 == 0 else 0.42, 0.14, 0.3, "Granite", jit=0.004)
            z += 0.36
            k += 1
        F.bx(ln / 2, -0.12, top + 0.92, ln + 0.3, 0.2, 0.12, "Granite")
        F.bx(ln / 2, -0.12, top + 0.28, ln + 0.3, 0.24, 0.12, "Granite")
        s = 0.3
        while s < ln - 0.2:
            F.bx(s, -0.12, top + 0.6, 0.1, 0.1, 0.52, "Granite")
            s += 0.32
        F.bx(0.0, -0.12, top + 0.62, 0.36, 0.36, 0.84, "Granite")
    return mb


# ----------------------------------------------------------------------------- ivy
def ivy(mb, x_face, y0, y1, z_top):
    """Vines hanging down the wall face (the plane x = x_face, facing +X) with folded leaf blades."""
    for _ in range(64):
        y, z = R.uniform(y0, y1), z_top + R.uniform(-0.05, 0.25)
        length = R.uniform(0.7, 1.9)
        pts = [(x_face + 0.03, y, z)]
        n = int(length / 0.07)
        dy = R.uniform(-0.25, 0.25)
        for _k in range(n):
            dy += R.uniform(-0.2, 0.2)
            dy = max(-0.7, min(0.7, dy))
            y = min(y1, max(y0, y + dy * 0.07))
            z -= 0.07 * R.uniform(0.6, 1.0)
            if z < 0.12:
                break
            pts.append((x_face + R.uniform(0.015, 0.06), y, z))
        for a, b in zip(pts, pts[1:]):
            cyl(mb, a, b, 0.006, 0.006, "Vine", seg=4, caps=False)
        for p in pts:
            for _l in range(R.choice((2, 2, 3, 4))):
                sz = R.uniform(0.05, 0.1)
                cx, cy, cz = p[0] + R.uniform(0.01, 0.07), p[1] + R.uniform(-0.09, 0.09), p[2] + R.uniform(-0.06, 0.06)
                roll, tilt, fold = R.uniform(-pi, pi), R.uniform(-0.6, 0.6), R.uniform(0.15, 0.5)
                # leaf in its own (a, b) plane: a across, b along the midrib; normal starts as +X
                shape = [(0.0, -0.5, 0), (0.5, -0.12, 1), (0.3, 0.42, 1), (0.0, 0.55, 0), (-0.3, 0.42, 1), (-0.5, -0.12, 1)]
                vs = []
                for a_, b_, e in shape:
                    a2, b2 = a_ * cos(roll) - b_ * sin(roll), a_ * sin(roll) + b_ * cos(roll)
                    lift = e * fold * abs(a_) + b2 * sin(tilt)
                    vs.append((cx + lift * sz, cy + a2 * sz, cz + b2 * cos(tilt) * sz))
                mb.add(vs, [(0, 1, 2, 3), (0, 3, 4, 5)], "IvyA" if R.random() < 0.7 else "IvyB")


# ----------------------------------------------------------------------------- textures
def old_tree(mb, x, y, h, broad=False):
    """Two perpendicular canopy profiles baked in Blender from Poly Haven's CC0 tree_small_02."""
    width = h * (1.15 if broad else 0.88)
    bottom, top = -0.04 * h, 1.04 * h
    yaw = 0.4 * sin(x * 3.1 + y)
    for i in range(2):
        a = yaw + i * pi / 2
        dx, dy = cos(a) * width / 2, sin(a) * width / 2
        verts = [(x-dx, y-dy, bottom), (x+dx, y+dy, bottom),
                 (x+dx, y+dy, top), (x-dx, y-dy, top)]
        mb.add(verts, [(0, 1, 2, 3)], "Foliage")
        u0, u1 = i * 0.5, (i+1) * 0.5
        mb.uv[-1] = [(u0, 0), (u1, 0), (u1, 1), (u0, 1)]


def vnoise(n, g, rng):
    a = rng.random((g, g))
    xs = np.arange(n) * g / n
    i0 = xs.astype(int)
    f = xs - i0
    f = f * f * (3 - 2 * f)
    i1 = (i0 + 1) % g
    top = a[i0][:, i0] * (1 - f)[None, :] + a[i0][:, i1] * f[None, :]
    bot = a[i1][:, i0] * (1 - f)[None, :] + a[i1][:, i1] * f[None, :]
    return top * (1 - f)[:, None] + bot * f[:, None]


def fbm(n, base, octs, rng):
    out = np.zeros((n, n))
    amp, tot = 1.0, 0.0
    for o in range(octs):
        out += vnoise(n, base * 2 ** o, rng) * amp
        tot += amp
        amp *= 0.5
    return out / tot


def save_png(name, rgb):
    n = rgb.shape[0]
    img = bpy.data.images.new(name, n, n, alpha=False)
    rgba = np.concatenate([np.clip(rgb, 0, 1), np.ones((n, n, 1))], axis=2).astype(np.float32)
    img.pixels.foreach_set(rgba.ravel())
    img.filepath_raw = os.path.join(TEX, name + ".png")
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def normal_from_height(h, strength):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * strength
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * strength
    l = np.sqrt(dx * dx + dy * dy + 1)
    return np.stack([-dx / l * 0.5 + 0.5, -dy / l * 0.5 + 0.5, 1 / l * 0.5 + 0.5], axis=2)


def make_textures():
    os.makedirs(TEX, exist_ok=True)
    rng = np.random.default_rng(11)
    n = 512
    a, b, c = fbm(n, 4, 6, rng), fbm(n, 16, 4, rng), fbm(n, 3, 4, rng)
    shade = 0.62 + 0.55 * a + 0.25 * (b - 0.5)
    tile = np.stack([0.185 * shade, 0.195 * shade, 0.215 * shade], axis=2)
    moss = np.clip((c - 0.58) * 6, 0, 1)[:, :, None] * 0.55
    tile = tile * (1 - moss) + np.array([0.16, 0.19, 0.10]) * moss
    save_png("RoofTile_Color", tile)
    save_png("RoofTile_Normal", normal_from_height(a * 0.6 + b * 0.4, 3.0))
    p = 0.86 + 0.22 * (fbm(n, 5, 5, rng) - 0.5) + 0.1 * (fbm(n, 32, 3, rng) - 0.5)
    save_png("Plaster_Color", np.stack([0.74 * p, 0.70 * p, 0.62 * p], axis=2))
    save_png("Plaster_Normal", normal_from_height(fbm(n, 24, 4, rng), 2.0))
    fib = fbm(n, 6, 5, rng)
    streak = vnoise(n, 64, rng).mean(axis=1, keepdims=True) * 0.15
    hj = 0.80 + 0.3 * (fib - 0.5) + streak - 0.07
    save_png("Hanji_Color", np.stack([1.0 * hj, 0.80 * hj, 0.52 * hj], axis=2))


def hdr_sun_column():
    """Horizontal position (0..1) of the brightest part of the sunset panorama, for sky alignment."""
    path = next((p for p in (os.path.join(SURF, "BukchonApricotSky.hdr"), os.path.join(SURF, "QwantaniSunset.hdr"))
                 if os.path.exists(p)), None)
    if path is None:
        return None, None
    img = bpy.data.images.load(path, check_existing=True)
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    px = px.reshape(h, w, 4)
    band = px[int(h * 0.45):int(h * 0.68), :, :3]
    lum = np.minimum(band, 50.0).sum(axis=2).sum(axis=0)
    k = max(3, w // 64)
    sm = np.convolve(np.concatenate([lum[-k:], lum, lum[:k]]), np.ones(2 * k + 1) / (2 * k + 1), mode="valid")
    return (int(np.argmax(sm)) + 0.5) / w, img


def make_materials(sky_img):
    for name, m in MATS.items():
        mat = bpy.data.materials.new(name)
        mat.use_nodes = True
        nt = mat.node_tree
        bsdf = nt.nodes.get("Principled BSDF")
        tint = m["tint"]
        bsdf.inputs["Base Color"].default_value = (min(tint[0], 1), min(tint[1], 1), min(tint[2], 1), 1)
        bsdf.inputs["Roughness"].default_value = m.get("rough", 0.8)
        bsdf.inputs["Metallic"].default_value = m.get("metal", 0.0)
        mat.diffuse_color = bsdf.inputs["Base Color"].default_value
        if name.startswith("ShopSign"):
            sign = nt.nodes.new("ShaderNodeTexImage")
            sign.image = bpy.data.images.load(os.path.join(OUT,"Resources",name+".png"),check_existing=True)
            nt.links.new(sign.outputs["Color"],bsdf.inputs["Base Color"])
        tex = m.get("tex")
        if tex:
            folder = TEX if m.get("gen") else SURF
            cpath = os.path.join(folder, tex + ("_Color.png" if m.get("gen") else "_Color.jpg"))
            npath = os.path.join(folder, tex + ("_Normal.png" if m.get("gen") else "_Normal.jpg"))
            if os.path.exists(cpath):
                tn = nt.nodes.new("ShaderNodeTexImage")
                tn.image = bpy.data.images.load(cpath, check_existing=True)
                if name == "Foliage":
                    nt.links.new(tn.outputs["Alpha"], bsdf.inputs["Alpha"])
                mix = nt.nodes.new("ShaderNodeMix")
                mix.data_type = "RGBA"
                mix.blend_type = "MULTIPLY"
                mix.inputs[0].default_value = 1.0
                nt.links.new(tn.outputs["Color"], mix.inputs[6])
                mix.inputs[7].default_value = (tint[0], tint[1], tint[2], 1)
                nt.links.new(mix.outputs[2], bsdf.inputs["Base Color"])
                if m.get("emit"):
                    nt.links.new(tn.outputs["Color"], bsdf.inputs["Emission Color"])
            if os.path.exists(npath):
                nn = nt.nodes.new("ShaderNodeTexImage")
                nn.image = bpy.data.images.load(npath, check_existing=True)
                nn.image.colorspace_settings.name = "Non-Color"
                nm = nt.nodes.new("ShaderNodeNormalMap")
                nt.links.new(nn.outputs["Color"], nm.inputs["Color"])
                nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
        if m.get("emit"):
            e = m["emit"]
            if not bsdf.inputs["Emission Color"].is_linked:
                bsdf.inputs["Emission Color"].default_value = (e[0], e[1], e[2], 1)
            bsdf.inputs["Emission Strength"].default_value = e[3]


# ----------------------------------------------------------------------------- scene assembly
TH0, P1, RAD, TURN = radians(125), (3.1, 4.7), 12.0, 50
CEN = (P1[0] - sin(TH0) * RAD, P1[1] + cos(TH0) * RAD)
GAUGE = 1.067


def arc_pt(phi_deg, radius):
    return (CEN[0] + radius * cos(radians(phi_deg)), CEN[1] + radius * sin(radians(phi_deg)))


TRACK_SHIFT = 0.6      # metres the south-east straight lies east of P1's line (see track_path)
TRAM_RUN = 31.24       # metres the car runs, ending at TRAM_WEST_END
TRAM_WEST_END = (-29.59, 11.86)


def track_path():
    """Tram centre line: straight run from the south-east, one 12 m radius left bend, then west.

    The straight run lies TRACK_SHIFT east of the line through P1, so the whole car (1.88 m wide, 5.31 m long,
    overhang on the bend included) passes the north-east corner of the board range - wall, plinth and eave - with
    room to spare. The westward run is where it always was: the bend moved along it, and the line still ends at
    the same place. (The earlier "approach lead" bent the rails west through that corner; legacy_track_path keeps
    it only so the random stream of everything built after the sleepers stays the same.)"""
    d0 = (cos(TH0), sin(TH0))
    th1 = TH0 + radians(TURN)
    d1 = (cos(th1), sin(th1))
    k = -TRACK_SHIFT / sin(radians(TURN))                 # the bend's centre slides this far along the west run
    cen = (CEN[0] + k * d1[0], CEN[1] + k * d1[1])
    start = (cen[0] + RAD * sin(TH0), cen[1] - RAD * cos(TH0))
    pts = [(start[0] - d0[0] * s, start[1] - d0[1] * s) for s in range(29, 0, -1)]
    for i in range(0, TURN * 2 + 1):
        th = TH0 + radians(i * 0.5)
        pts.append((cen[0] + RAD * sin(th), cen[1] - RAD * cos(th)))
    last = pts[-1]
    pts += [(last[0] + d1[0] * s, last[1] + d1[1] * s) for s in range(1, 47)]
    pts.append((last[0] + d1[0] * (46 - k), last[1] + d1[1] * (46 - k)))      # the old end of the rails
    return pts


def tram_run(path):
    """The part of the centre line the car runs on: TRAM_RUN metres ending at TRAM_WEST_END, a point every 25 cm."""
    acc = [0.0]
    for a, b in zip(path, path[1:]):
        acc.append(acc[-1] + math.dist(a, b))
    best = min(range(len(path) - 1), key=lambda i: math.dist(path[i], TRAM_WEST_END) + math.dist(path[i + 1], TRAM_WEST_END))
    a, b = path[best], path[best + 1]
    f = ((TRAM_WEST_END[0] - a[0]) * (b[0] - a[0]) + (TRAM_WEST_END[1] - a[1]) * (b[1] - a[1])) / math.dist(a, b) ** 2
    end = acc[best] + min(1.0, max(0.0, f)) * math.dist(a, b)

    def at(d):
        i = max(0, min(len(path) - 2, next((j for j in range(len(acc) - 1) if acc[j + 1] >= d), len(path) - 2)))
        u = (d - acc[i]) / (acc[i + 1] - acc[i])
        return (path[i][0] + (path[i + 1][0] - path[i][0]) * u, path[i][1] + (path[i + 1][1] - path[i][1]) * u)

    n = int(round(TRAM_RUN / 0.25))
    return [at(end - TRAM_RUN + TRAM_RUN * i / n) for i in range(n + 1)]


def legacy_track_path():
    """The centre line as it was first laid, bent toward the gate opening."""
    d0 = (cos(TH0), sin(TH0))
    pts = [(P1[0] - d0[0] * s, P1[1] - d0[1] * s) for s in range(29, 0, -1)]
    for k in range(0, TURN * 2 + 1):
        th = TH0 + radians(k * 0.5)
        pts.append((CEN[0] + RAD * sin(th), CEN[1] - RAD * cos(th)))
    th1 = TH0 + radians(TURN)
    last = pts[-1]
    pts += [(last[0] + cos(th1) * s, last[1] + sin(th1) * s) for s in range(1, 47)]
    # Pull the near rail into the gate opening, then blend back onto the original tram curve.
    # The main street, window frontage and end of the line stay on the same road.
    def smooth(t):
        t = min(1.0, max(0.0, t))
        return t * t * (3.0 - 2.0 * t)

    def approach_lead(y):
        return 2.1 * smooth((y + 1.0) / 4.0) * (1.0 - smooth((y - 5.2) / 4.5))

    return [(x - approach_lead(y), y) for x, y in pts]


def place_wall(dst, col, p0, p1, h=1.75, thick=0.5, **kw):
    """Stone wall from p0 to p1; the detailed face is on the right-hand side of that direction."""
    ln = math.dist(p0, p1)
    rz = atan2(p1[1] - p0[1], p1[0] - p0[0])
    dst.merge(stone_wall(ln, h, thick, **kw), rz, (p0[0], p0[1], 0))
    box(col, ((p0[0] + p1[0]) / 2, (p0[1] + p1[1]) / 2, (h + 0.5) / 2), (ln, thick + 0.16, h + 0.5), "Collision", rz=rz)


def place_building(dst, col, mb, c, rz, L, D, h, plinth=0.45, out=0.25):
    dst.merge(mb, rz, (c[0], c[1], 0))
    box(col, (c[0], c[1], h / 2), (L + 0.1, D + 0.1, h), "Collision", rz=rz)
    box(col, (c[0], c[1], plinth / 2), (L + 2 * out, D + 2 * out, plinth), "Collision", rz=rz)


def open_wall(mb, lo, hi):
    """Take out of a mesh every face that lies wholly inside a box: the wall a separately made front replaces."""
    keep = [i for i, f in enumerate(mb.f)
            if not all(all(lo[k] <= mb.v[j][k] <= hi[k] for k in range(3)) for j in f)]
    removed = len(mb.f) - len(keep)
    mb.f, mb.fm, mb.fs, mb.uv = ([seq[i] for i in keep] for seq in (mb.f, mb.fm, mb.fs, mb.uv))
    return removed


def fit_open_hanok(structure, colliders, length, depth, front_bays, shop_wall=None, furnished=False):
    """Open the existing front bay and replace the collision box with walls and a walking floor.
    furnished: the counters come from another file (tailor/build_tailor_set.py); only their solid boxes are made here."""
    half_x, half_y = length / 2, depth / 2
    door_bay = front_bays.index("door")
    bay = length / len(front_bays)
    doorway_x = -half_x + (door_bay + .5) * bay
    width = bay - .5
    floor = .45

    def solid(center, dimensions, material=None):
        box(colliders, center, dimensions, "Collision")
        if material:
            box(structure, center, dimensions, material)

    # The floor collision stays level above the original plinth, with a low three-step entrance.
    solid((0, 0, floor - .06), (length + .36, depth + .36, .12), "Timber")
    for i, (height, reach) in enumerate(((.153,.24),(.30,.22),(.45,.22))):
        front_to_back = (-half_y-.91,-half_y-.67,-half_y-.45)[i]
        solid((doorway_x, front_to_back + reach / 2, height / 2 -.005),
              (width + .12, reach + .012, height + .01), "Granite")
    solid((doorway_x, -half_y-.19, floor/2), (width + .12,.27,floor),"Granite")
    for x in (-half_x, half_x):
        solid((x,0,1.74),(.22,depth,2.58))
    solid((0,half_y,1.74),(length,.22,2.58))
    for begin, end in ((-half_x,doorway_x-width/2),(doorway_x+width/2,half_x)):
        solid(((begin+end)/2,-half_y,1.74),(end-begin,.22,2.58))
    solid((doorway_x,-half_y,2.69),(width,.22,.62))
    box(structure,(0,0,3.08),(length-.24,depth-.24,.12),"TimberDark")

    if shop_wall is not None:
        # Leave the exterior under the original roof and enclose a shallower shop floor inside it.
        solid((0,shop_wall,1.74),(length,.14,2.58),"Plaster")
        for x in (-half_x+.1,-length/5,0,length/5,half_x-.1):
            box(structure,(x,shop_wall-.085,1.72),(.105,.085,2.55),"TimberDark")
        box(structure,(0,shop_wall-.096,.79),(length-.08,.07,.67),"Timber")
        box(structure,(0,shop_wall-.113,1.14),(length-.08,.09,.09),"TimberDark")
    shelves = ((-half_x+.62, .12, False), (half_x-.62, .12, False), (0, shop_wall-.61, True)) if shop_wall is not None else (
        (-half_x+.62, .4, False), (half_x-.62, .4, False), (0, half_y-.65, True))
    pickup = []
    for x,y,across in shelves:
        sx, sy = (2.8,.68) if across else (.68,2.30 if shop_wall is not None else 2.8)
        surface = 1.23
        if furnished:
            solid((x,y,(surface+floor)/2),(sx,sy,surface-floor))
        else:
            solid((x,y,surface-.065),(sx,sy,.13),"Timber")
            for dx in (-sx/2+.12,sx/2-.12):
                for dy in (-sy/2+.12,sy/2-.12):
                    solid((x+dx,y+dy,(surface+floor-.13)/2),(.11,.11,surface-floor-.13),"TimberDark")
        for offset in (-.85,0,.85):
            pickup.append((x+offset if across else x,y if across else y+offset,surface))
    return (doorway_x,-half_y,floor), (doorway_x, -half_y+1.6, floor), pickup


def add_editable_lantern(scene, position, standin):
    source = os.path.join(HERE, "TripoLantern.blend")
    if not os.path.exists(source):
        return
    with bpy.data.libraries.load(source, link=False) as (existing, loaded):
        loaded.objects = list(existing.objects)
    collection = bpy.data.collections.new("Editable paper lantern mesh")
    for obj in loaded.objects:
        if obj and obj.type == "MESH":
            collection.objects.link(obj)
    instance = bpy.data.objects.new("Tripo Lantern - editable source", None)
    instance.instance_type = "COLLECTION"
    instance.instance_collection = collection
    instance.location = position
    instance.scale = (0.90,) * 3  # 71 cm including the suspension eye, as placed by Unity.
    scene.collection.objects.link(instance)
    standin.hide_render = True
    standin.hide_set(True)


def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version = 0
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    make_textures()
    sun_u, sky_img = hdr_sun_column()
    make_materials(sky_img)
    coll = bpy.data.collections.new("BukchonDusk")
    scene.collection.children.link(coll)
    anchors = bpy.data.collections.new("Anchors")
    scene.collection.children.link(anchors)
    col = MB()
    objs = {}

    # --- ground, split into chunks so local lights stay cheap in a forward renderer
    def gh(x, y):
        return 0.016 * (sin(x * 0.9 + 1.3) * cos(y * 0.7) + 0.6 * sin(x * 0.31 - y * 0.43))

    gi = 0
    for cx in range(6):
        for cy in range(6):
            g = MB()
            x0, y0 = -52 + cx * 14, -30 + cy * 14
            vs = [(x0 + i, y0 + j, gh(x0 + i, y0 + j)) for j in range(15) for i in range(15)]
            fs = [(j * 15 + i, j * 15 + i + 1, (j + 1) * 15 + i + 1, (j + 1) * 15 + i) for j in range(14) for i in range(14)]
            g.add(vs, fs, "Earth", smooth=True, uv="top")
            objs["Ground_%02d" % gi] = g
            gi += 1

    # --- near left: rubble wall with tiled coping and ivy; the lane is closed behind the start point
    left = MB()
    left.merge(stone_wall(12.3, 1.75, 0.5), pi / 2, (-2.0, -10.0, 0))
    box(col, (-2.0, -3.85, 1.15), (0.66, 12.3, 2.3), "Collision")
    left.merge(stone_wall(4.85, 1.75, 0.5, both=False), pi, (2.6, -9.75, 0))
    box(col, (0.2, -9.75, 1.15), (4.9, 0.66, 2.3), "Collision")
    objs["LeftStoneWall"] = left
    iv = MB()
    ivy(iv, -1.74, -9.6, 2.2, 1.85)
    objs["WallIvy"] = iv

    # --- near left: gate facing the road (door on the north side); its gable end and lantern arm face the lane
    gate = building(2.75, 1.55, {"S": ["board", "board"], "E": ["board"], "N": ["door"], "W": ["board"]},
                    plinth=0.28, wall=2.85, eave=0.6, gable=0.5, rise=1.1, plinth_out=0.0)
    g2 = MB()
    place_building(g2, col, gate, (-3.125, 3.075), 0.0, 2.75, 1.55, 3.3, plinth=0.28, out=0.0)
    lan = (-1.27, 3.70, 2.45)
    beam(g2, (-1.8, lan[1], 2.87), (lan[0] + 0.1, lan[1], 2.87), 0.07, 0.09, "TimberDark")
    beam(g2, (-1.78, lan[1], 2.5), (lan[0] - 0.1, lan[1], 2.83), 0.05, 0.05, "TimberDark")
    cyl(g2, (lan[0], lan[1], 2.83), (lan[0], lan[1], lan[2] + 0.35), 0.006, 0.006, "Iron", seg=5)
    objs["Gatehouse"] = g2

    # --- near right: roofed board-on-board range on a stepped granite plinth, ending at the lane mouth
    shop = building(12.4, 0.7, {"S": ["board"] * 5, "E": ["board"], "N": ["board"] * 5, "W": ["board"]},
                    plinth=0.55, wall=2.75, eave=0.6, gable=0.25, rise=0.6, plinth_out=0.3)
    s2 = MB()
    place_building(s2, col, shop, (2.25, -3.2), pi / 2, 12.4, 0.7, 3.3, plinth=0.55, out=0.3)
    cyl(s2, (1.4, 1.9, 0.3), (1.4, 1.9, 3.2), 0.1, 0.085, "TimberDark", seg=10)
    stone(s2, (1.4, 1.9, 0.15), (0.42, 0.42, 0.32), "Granite", power=0.45)
    box(col, (1.4, 1.9, 1.6), (0.22, 0.22, 3.2), "Collision")
    y = -9.2
    while y < 2.9:      # stepping stones laid along the plinth
        ln = R.uniform(0.5, 0.85)
        hh = R.uniform(0.12, 0.19)
        wd = R.uniform(0.34, 0.46)
        if not (1.45 < y + ln / 2 < 2.35):
            stone(s2, (1.58 - wd / 2 - 0.02, y + ln / 2, hh / 2), (wd, ln, hh), "Granite", power=0.35, jit=0.04)
            box(col, (1.58 - wd / 2, y + ln / 2, hh / 2 - 0.01), (wd, ln, hh), "Collision")
        y += ln + R.uniform(0.02, 0.07)
    objs["RightBoardRange"] = s2

    # --- tram track: two continuous rails at a constant gauge, sleepers mostly buried
    path = track_path()
    objs["__track"] = path
    tr = MB()
    rp = [(-0.0325, -0.06), (0.0325, -0.06), (0.0325, 0.045), (0.024, 0.055), (-0.024, 0.055), (-0.0325, 0.045)]
    for sd in (-1, 1):
        sweep(tr, path, [(a + sd * GAUGE / 2, z) for a, z in rp], "Rail", smooth=False)
    def sleepers(line):
        made = MB()
        acc = 0.0
        for i in range(0, len(line) - 1):
            a, b = line[i], line[i + 1]
            acc += math.dist(a, b)
            if acc >= 0.75:
                acc = 0.0
                box(made, ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, -0.032), (1.9, 0.2, 0.05), "TimberDark",
                    rz=atan2(b[1] - a[1], b[0] - a[0]) + pi / 2, jit=0.006)
        return made

    sleepers(legacy_track_path())       # only to leave the random stream where every later building expects it
    after_sleepers = R.getstate()
    sl = sleepers(path)
    R.setstate(after_sleepers)
    objs["TramRails"] = tr
    objs["TramSleepers"] = sl

    # --- hanok shops along the far side of the road, each with its own lattice
    d0 = (cos(TH0), sin(TH0))
    e0 = (d0[1], -d0[0])                    # east side of the straight run
    th1 = TH0 + radians(TURN)
    d1 = (cos(th1), sin(th1))
    nrm = (d1[1], -d1[0])                   # north side of the westward run
    phi0 = math.degrees(TH0) - 90
    end = arc_pt(phi0 + TURN, RAD)          # where the bend ends
    HD = 6.2
    glow, ends = [], {}
    room_anchors = {}

    def add_hanok(name, fc, r, L, front, side_a, side_b):
        number = int(name[-1])
        shop_wall = 1.57 if number in (1,2) else None
        hb = building(L, HD, {"S": front, "E": ["plaster", side_a, "plaster"], "N": ["plaster"] * 4,
                              "W": ["plaster", side_b, "plaster"]}, walkable=True)
        rz = atan2(r[1], r[0]) - pi / 2
        centre = (fc[0] + r[0] * HD / 2, fc[1] + r[1] * HD / 2, 0)
        h, room_collision = MB(), MB()
        random_state = R.getstate()
        tailor = number == 2        # its front wall and furniture are tailor/build_tailor_set.py's (BukchonTailorSet.fbx)
        door, inside, pickup = fit_open_hanok(hb, room_collision, L, HD, front, shop_wall, furnished=tailor)
        R.setstate(random_state)
        if tailor:
            # Bays 1-3 of the front, between the sill and the top beam, from the post at bay 1 to the corner post:
            # the shop front stands there instead. The beams, both posts, the steps and the walls' collision stay.
            opened = open_wall(hb, (-L/2 + L/4 + .099, -HD/2 - .15, .505), (L/2 - .099, -HD/2 + .22, 2.835))
            print(f"TAILOR_FRONT_OPENED faces={opened}")
        h.merge(hb, rz, centre)
        col.merge(room_collision, rz, centre)
        objs[name] = h
        def world(local):
            x,y,z=local
            return (centre[0]+cos(rz)*x-sin(rz)*y,centre[1]+sin(rz)*x+cos(rz)*y,z)
        room_anchors[f"HouseDoor_{number:02}"] = world(door)
        room_anchors[f"HouseInside_{number:02}"] = world(inside)
        room_anchors[f"HouseLight_{number:02}"] = world((0,0.7,2.64))
        if number in (1,2):
            bench_x = 2.25 if number==1 else -2.25
            bench_y = -.94 if number==1 else -1.20
            bench_col=MB()
            if tailor:
                # the cutting table, the fitting mirror and the tall bolt shelf of tailor/build_tailor_set.py
                box(bench_col,(-1.60,-1.20,.80),(2.00,.85,.70),"Collision")
                box(bench_col,(-3.84,-2.05,1.45),(.55,1.60,2.00),"Collision")
                box(bench_col,(3.93,-2.00,1.50),(.42,1.70,2.10),"Collision")
            else:
                fixture=MB()
                box(fixture,(bench_x,bench_y,1.075),(1.28,.71,.15),"Timber")
                box(fixture,(bench_x,bench_y,.760),(1.165,.59,.62),"TimberDark")
                h.merge(fixture,rz,centre)
                box(bench_col,(bench_x,bench_y,.79),(1.27,.7,.69),"Collision")
            col.merge(bench_col,rz,centre)
            room_anchors[f"ShopProp_{number:02}"] = world((bench_x,bench_y,1.15))
            room_anchors[f"ShopSign_{number:02}"] = world((door[0],-HD/2-.16,2.83))
            label = "Print" if number==1 else "Tailor"
            h.merge(painted_sign(door[0],-HD/2-.16,2.83,"ShopSign"+label),rz,centre)
            for store in (1,2):
                x = -2.63 if store==1 else 2.63
                room_anchors[f"ShopStock_{number:02}_{store:02}"] = world((x,shop_wall-.38,.46))
                room_anchors[f"ShopStockFace_{number:02}_{store:02}"] = world((x,shop_wall-1.38,.46))
        for index, slot in enumerate(pickup, 1):
            room_anchors[f"PickupShelf_{number:02}_{index:02}"] = world(slot)
        ax = (cos(rz), sin(rz))
        lft = (fc[0] - ax[0] * L / 2, fc[1] - ax[1] * L / 2)
        rgt = (fc[0] + ax[0] * L / 2, fc[1] + ax[1] * L / 2)
        ends[name] = (lft, rgt, (lft[0] + r[0] * HD, lft[1] + r[1] * HD), (rgt[0] + r[0] * HD, rgt[1] + r[1] * HD))
        glow.append((fc[0] - r[0] * 1.6, fc[1] - r[1] * 1.6, 1.9))

    add_hanok("Hanok_1", (P1[0] - d0[0] * 6 + e0[0] * 4.5, P1[1] - d0[1] * 6 + e0[1] * 4.5), e0, 8.5,
              ["win:0", "door", "win:0", "win:1"], "win:1:dark", "win:0")
    add_hanok("Hanok_2", arc_pt(46, RAD + 4.5), (cos(radians(46)), sin(radians(46))), 8.5,
              ["win:4", "win:1", "door", "win:1"], "win:4:dark", "win:1")
    add_hanok("Hanok_3", (4.0, 22.75), (1.0, 0.0), 8.5, ["win:2", "door", "win:4", "win:2"], "win:2:dark", "win:4")
    # 2026-12-15: the east house used to front the tram street; it now faces the yard, so its door is seen from the mats,
    # and a back lane runs behind it from the yard's south-east corner to the street (a loop instead of a dead end).
    add_hanok("Hanok_4", (-9.0, 20.4), (-1.0, 0.0), 9.0,
              ["win:3", "win:0", "door", "win:3"], "win:3", "win:3:dark")

    # --- distant brick house with lit arched windows, low forecourt wall with gate piers
    bc = (-4.0, 34.5)
    bh = MB()
    bh.merge(brick_house(), 0.0, (bc[0], bc[1], 0))
    def brick_collider(x,y,z, dx,dy,dz):
        box(col, (bc[0]+x,bc[1]+y,z),(dx,dy,dz),"Collision")
    brick_collider(0,0,.56,12.3,8.3,.18)
    for x in (-5.9,5.9):
        brick_collider(x,0,2.25,.20,8.0,3.4)
    brick_collider(0,3.90,2.25,12,.20,3.4)
    for x in (-3.375,3.375):
        brick_collider(x,-3.90,2.25,5.25,.20,3.4)
    brick_collider(0,-3.90,3.49,1.50,.24,1.38)
    for step in range(3):
        height=.20*(step+1)
        brick_collider(0,-4.875+.35*step,height/2,2.6,.36,height)
    room_anchors["BrickEntry"]=(bc[0],bc[1]-4.0,.65)
    room_anchors["BrickHall"]=(bc[0],bc[1]-1.8,.65)
    room_anchors["HouseDoor_05"]=room_anchors["BrickEntry"]
    room_anchors["HouseInside_05"]=room_anchors["BrickHall"]
    room_anchors["HouseLight_05"]=(bc[0],bc[1]+.1,3.15)
    bakery=MB()
    bakery_wall=2.08
    box(bakery,(0,bakery_wall,2.25),(12,.16,3.24),"Brick")
    brick_collider(0,bakery_wall,2.25,12,.16,3.24)
    for side in (-1,1):
        x=side*4.64
        box(bakery,(x,-.88,2.24),(.15,5.89,3.20),"Brick")
        brick_collider(x,-.88,2.24,.15,5.89,3.20)
    bx,by=-2.55,-.35
    box(bakery,(bx,by,1.33),(1.68,.81,.14),"Timber")
    box(bakery,(bx,by,1.02),(1.48,.65,.7),"TimberDark")
    brick_collider(bx,by,1.03,1.66,.80,.74)
    room_anchors["ShopProp_03"]=(bc[0]+bx,bc[1]+by,1.40)
    room_anchors["ShopSign_03"]=(bc[0],bc[1]-4.12,3.97)
    for store,x in ((1,-2.96),(2,2.96)):
        room_anchors[f"ShopStock_03_{store:02}"]=(bc[0]+x,bc[1]+bakery_wall-.39,.66)
        room_anchors[f"ShopStockFace_03_{store:02}"]=(bc[0]+x,bc[1]+bakery_wall-1.39,.66)
    bakery.merge(painted_sign(0,-4.13,3.97,"ShopSignBakery"))
    spot=1
    for sx,sy,crosswise in ((-4.11,.03,False),(4.11,.03,False),(0,bakery_wall-.64,True)):
        dx,dy=(2.9,.72) if crosswise else (.72,2.31)
        box(bakery,(sx,sy,1.36),(dx,dy,.14),"Timber")
        box(bakery,(sx,sy,.99),(dx*.83,dy*.83,.68),"TimberDark")
        brick_collider(sx,sy,1.03,dx,dy,.74)
        for offset in (-.88,0,.88):
            xx,yy=(sx+offset,sy) if crosswise else (sx,sy+offset)
            room_anchors[f"PickupShelf_05_{spot:02}"]=(bc[0]+xx,bc[1]+yy,1.43)
            spot+=1
    bh.merge(bakery,0,(bc[0],bc[1],0))
    objs["BrickHouse"] = bh
    glow.append((bc[0], bc[1] - 5.6, 2.4))

    # --- boundary and infill walls; the detailed face is on the right of each direction
    walls = MB()
    bounds = MB()
    h1, h2, h3, h4 = ends["Hanok_1"], ends["Hanok_2"], ends["Hanok_3"], ends["Hanok_4"]
    wy = lambda x: end[1] + (x - end[0]) * d1[1] / d1[0]        # track height (y) on the westward run
    segs = [
        ((-4.5, 3.85), (-8.0, 6.3), 1.75), ((-8.0, 6.3), (-34.0, wy(-34.0) - 4.0), 1.75),    # compound wall
        ((-34.0, wy(-34.0) + 5.2), (-18.0, wy(-18.0) + 5.2), 1.75),                           # north-west, up to the back lane's mouth
        ((-18.0, wy(-18.0) + 5.2), (-18.0, 27.5), 1.75), ((-18.0, 27.5), (-10.5, 27.5), 1.75), # outer wall of the back lane
        ((-10.5, 27.5), (-5.2, 27.5), 1.0), ((-2.8, 27.5), (h3[0][0], h3[0][1] + 0.4), 1.0),  # forecourt
        (h3[1], ((h2[0][0] + h2[2][0]) / 2, (h2[0][1] + h2[2][1]) / 2), 1.75),                # hanok 3 to hanok 2
        (h1[1], (h1[1][0] - d0[0] * 24, h1[1][1] - d0[1] * 24), 1.75),                        # east side, south-east run
        ((15.0, -19.7), (9.27, -11.5), 1.75), ((9.27, -11.5), (2.9, -9.6), 1.75),             # west side, south-east run
    ]
    for p0, p1, hh in segs:
        place_wall(walls, col, p0, p1, h=hh, seg=6, rings=4, both=(hh < 1.2))
    for gx in (-5.2, -2.8):    # brick gate piers of the forecourt
        box(walls, (gx, 27.5, 0.85), (0.6, 0.6, 1.7), "Brick")
        box(walls, (gx, 27.5, 1.78), (0.74, 0.74, 0.16), "Granite")
        stone(walls, (gx, 27.5, 2.0), (0.34, 0.34, 0.34), "Granite", power=0.9)
        box(col, (gx, 27.5, 1.0), (0.62, 0.62, 2.0), "Collision")
    objs["BoundaryWalls"] = walls
    s_end = (P1[0] - d0[0] * 17, P1[1] - d0[1] * 17)
    for p0, p1 in (((-10.5, 27.5), (bc[0] - 6.0, bc[1] - 4.0)), (h3[0], (bc[0] + 6.0, bc[1] - 4.0)),
                   ((-33.0, 6.0), (-33.0, 20.0)), (h2[1], h1[0]),
                   ((s_end[0] - e0[0] * 5.0, s_end[1] - e0[1] * 5.0), (s_end[0] + e0[0] * 5.0, s_end[1] + e0[1] * 5.0))):
        # the unseen edges of the play area are their own collider, so COL_World holds only what stands in the street
        ln = math.dist(p0, p1)
        box(bounds, ((p0[0] + p1[0]) / 2, (p0[1] + p1[1]) / 2, 2.0), (ln, 0.3, 4.0), "Collision",
            rz=atan2(p1[1] - p0[1], p1[0] - p0[0]))
    objs["COL_PlayBounds"] = bounds

    # --- poles, service wires and the trolley wire over the track
    pw = MB()
    poles = [(P1[0] - d0[0] * 12 + e0[0] * 3.4, P1[1] - d0[1] * 12 + e0[1] * 3.4),
             (P1[0] - d0[0] * 3 + e0[0] * 3.4, P1[1] - d0[1] * 3 + e0[1] * 3.4),
             arc_pt(56, RAD + 3.6), arc_pt(80, RAD + 3.6),
             (end[0] + d1[0] * 9.5 + nrm[0] * 3.4, end[1] + d1[1] * 9.5 + nrm[1] * 3.4),
             (end[0] + d1[0] * 22 + nrm[0] * 3.4, end[1] + d1[1] * 22 + nrm[1] * 3.4)]
    tips, over = [], []
    for i, p in enumerate(poles):
        a, b = poles[max(i - 1, 0)], poles[min(i + 1, len(poles) - 1)]
        t = norm((b[0] - a[0], b[1] - a[1], 0))
        n2 = (-t[1], t[0])
        cyl(pw, (p[0], p[1], -0.3), (p[0], p[1], 8.2), 0.14, 0.09, "TimberDark", seg=10)
        box(col, (p[0], p[1], 2.0), (0.3, 0.3, 4.0), "Collision")
        row = []
        for z, half in ((7.75, 0.8), (7.15, 0.55)):
            beam(pw, (p[0] - n2[0] * half, p[1] - n2[1] * half, z), (p[0] + n2[0] * half, p[1] + n2[1] * half, z), 0.09, 0.09, "TimberDark")
            for f in ((-0.9, 0.0, 0.9) if half > 0.6 else (-0.85, 0.85)):
                q = (p[0] + n2[0] * half * f, p[1] + n2[1] * half * f, z + 0.045)
                lathe(pw, q, [(0.02, 0.0), (0.035, 0.03), (0.03, 0.07), (0.015, 0.1)], "Trim", seg=6)
                row.append((q[0], q[1], q[2] + 0.09))
        tips.append(row)
        j = min(range(len(path)), key=lambda k: math.dist(path[k], p))     # bracket arm over the track centre
        c = path[j]
        beam(pw, (p[0], p[1], 5.95), (c[0], c[1], 5.95), 0.05, 0.05, "Iron")
        beam(pw, (p[0], p[1], 6.7), ((p[0] + c[0]) / 2, (p[1] + c[1]) / 2, 5.97), 0.025, 0.025, "Iron")
        over.append(j)
    for ra, rb in zip(tips, tips[1:]):
        for q0, q1 in zip(ra, rb):
            wire(pw, q0, q1, R.uniform(0.25, 0.5))
    for k in range(0, len(path) - 2, 2):
        cyl(pw, (path[k][0], path[k][1], 5.9), (path[k + 2][0], path[k + 2][1], 5.9), 0.008, 0.008, "Iron", seg=4, caps=False)
    objs["PolesAndWires"] = pw

    # --- old trees and far hills for the skyline
    tm = MB()
    for tx, ty, th, broad in ((7.5, 31.0, 12.0, False), (-7.2, 24.7, 9.0, True), (11.5, 18.0, 10.5, False),
                              (-13.5, 33.0, 10.0, False), (17.5, 8.5, 9.5, False), (-8.0, 1.0, 8.0, True),
                              (-15.0, 2.5, 9.5, False), (-24.0, 22.5, 8.5, True)):
        old_tree(tm, tx, ty, th, broad)
        box(col, (tx, ty, 1.5), (0.5, 0.5, 3.0), "Collision")
    objs["Trees"] = tm
    hl = MB()
    ring = []
    for i in range(49):
        a = 2 * pi * i / 48
        rr = 105 + 12 * sin(a * 3.0)
        ring.append((cos(a) * rr, 10 + sin(a) * rr, 9 + 6 * sin(a * 5 + 1) + 4 * sin(a * 11)))
    vs, fs = [], []
    for i, (x, y, z) in enumerate(ring):
        vs += [(x, y, -2.0), (x * 0.96, y * 0.96 + 0.4, z)]
        if i < 48:
            fs.append((2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2))
    hl.add(vs, fs, "Hill", smooth=True, uv="top")
    objs["FarHills"] = hl
    objs["COL_World"] = col

    track_line = objs.pop("__track")
    for name, mb in objs.items():
        ob = mb.to_object(name, coll)
        if name.startswith("COL_"):     # collision proxy: exported, never rendered
            ob.hide_render = True
            ob.display_type = "WIRE"

    # --- stand-in lantern (a real mesh, kept separate so the Tripo lantern can replace it)
    tl = MB()
    body = [(0.079, -0.30)] + [(0.19 * math.sqrt(max(0.0, 1 - (z / 0.33) ** 2)) + (0.004 if k % 2 else 0.0), z)
                               for k, z in enumerate([-0.27 + 0.045 * i for i in range(13)])] + [(0.079, 0.30)]
    lathe(tl, (0, 0, 0), body, "LanternPaperTemp", seg=14)
    lathe(tl, (0, 0, 0), [(0.06, 0.30), (0.085, 0.31), (0.085, 0.345), (0.03, 0.355)], "LanternTrim", seg=14)
    lathe(tl, (0, 0, 0), [(0.03, -0.355), (0.085, -0.345), (0.085, -0.31), (0.06, -0.30)], "LanternTrim", seg=14)
    tlo = tl.to_object("TempLantern", coll)
    tlo.location = lan

    # --- anchors
    sun_dir = norm((0.55, 0.83, 0.15))
    walk_start, walk_turn = (0.0, 0.0, 1.6), (0.0, 7.6, 1.6)
    empties = {"WalkStart": walk_start, "WalkTurn": walk_turn, "LanternAnchor": lan,
               "SunFrom": (sun_dir[0] * 200, sun_dir[1] * 200, sun_dir[2] * 200)}
    for i, g in enumerate(glow):
        empties["GlowAnchor_%02d" % (i + 1)] = g
    empties.update(room_anchors)
    for name, loc in empties.items():
        e = bpy.data.objects.new(name, None)
        e.empty_display_size = 0.3
        e.location = loc
        anchors.objects.link(e)

    # --- lighting and camera so the .blend opens looking like the approved cut
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 2.2
    sun.data.color = (1.0, 0.62, 0.40)
    sun.data.angle = radians(3)
    sun.rotation_euler = (radians(90 - math.degrees(math.asin(sun_dir[2]))), 0, atan2(sun_dir[1], sun_dir[0]) + pi / 2)
    scene.collection.objects.link(sun)
    lamp = bpy.data.objects.new("LanternLight", bpy.data.lights.new("LanternLight", "POINT"))
    lamp.data.energy = 60
    lamp.data.color = (1.0, 0.5, 0.22)
    lamp.data.shadow_soft_size = 0.18
    lamp.location = (lan[0] + 0.35, lan[1] - 0.2, lan[2])
    scene.collection.objects.link(lamp)
    world = bpy.data.worlds.new("DuskSky")
    world.use_nodes = True
    scene.world = world
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Strength"].default_value = 0.55
    if sky_img is not None:
        env = world.node_tree.nodes.new("ShaderNodeTexEnvironment")
        env.image = sky_img
        mp = world.node_tree.nodes.new("ShaderNodeMapping")
        tc = world.node_tree.nodes.new("ShaderNodeTexCoord")
        mp.inputs["Rotation"].default_value = (0, 0, (0.5 - sun_u) * 2 * pi - atan2(sun_dir[1], sun_dir[0]))
        world.node_tree.links.new(tc.outputs["Generated"], mp.inputs["Vector"])
        world.node_tree.links.new(mp.outputs["Vector"], env.inputs["Vector"])
        world.node_tree.links.new(env.outputs["Color"], bg.inputs["Color"])
    else:
        bg.inputs["Color"].default_value = (0.75, 0.48, 0.36, 1)
    cam = bpy.data.objects.new("Cam_WalkStart", bpy.data.cameras.new("Cam_WalkStart"))
    cam.data.sensor_fit = "VERTICAL"
    cam.data.angle_y = radians(60)
    cam.data.clip_start, cam.data.clip_end = 0.05, 400
    cam.location = walk_start
    cam.rotation_euler = (radians(93.8), 0, atan2(walk_turn[1] - walk_start[1], walk_turn[0] - walk_start[0]) - pi / 2)
    scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.resolution_x, scene.render.resolution_y = 1536, 864

    # --- save, export, report
    os.makedirs(OUT, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)
    try:
        bpy.ops.file.make_paths_relative()
        bpy.ops.wm.save_mainfile()
    except Exception as ex:
        print("paths stay absolute:", ex)
    bpy.ops.export_scene.fbx(filepath=FBX, use_selection=False, object_types={"MESH", "EMPTY"},
                             apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True,
                             axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", use_mesh_modifiers=False,
                             add_leaf_bones=False, bake_anim=False, path_mode="AUTO")
    # Keep the editable Blender composition on the same real paper lantern as Unity.
    # The Unity environment FBX above still exports a separate replaceable lantern anchor.
    add_editable_lantern(scene, lan, tlo)
    bpy.ops.wm.save_mainfile()
    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in coll.objects)
    with open(LAYOUT, "w", encoding="utf-8") as fh:
        json.dump({"hdrSunU": sun_u if sun_u is not None else -1.0,
                   "blenderToUnity": "(x, y, z) -> (-x, z, -y)",
                   "gauge": GAUGE, "trackRadius": RAD, "alleyWidth": 3.35, "previewPitchUp": 3.8, "triangles": tris,
                   "trackShift": TRACK_SHIFT, "tramRunMetres": TRAM_RUN,
                   "track": [[round(x, 4), round(y, 4)] for x, y in track_line],
                   "tramRun": [[round(x, 4), round(y, 4)] for x, y in tram_run(track_line)],
                   "anchors": {k: [round(c, 3) for c in v] for k, v in empties.items()}}, fh, indent=2)
    print("BUKCHON_DUSK_OK objects=%d triangles=%d fbx=%s blend=%s" % (len(coll.objects), tris, FBX, BLEND))

    if "--preview" in ARGS:
        scene.render.engine = "CYCLES"
        scene.cycles.samples = 48
        scene.cycles.use_denoising = True
        scene.view_settings.exposure = 0.6
        scene.render.resolution_percentage = 62
        scene.render.filepath = PREVIEW
        bpy.ops.render.render(write_still=True)
        print("BUKCHON_DUSK_PREVIEW", PREVIEW)


if __name__ == "__main__":
    build()
