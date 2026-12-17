"""마당의 놀잇감 모형: 우물(도르래·두레박), 물레방아(손잡이로 돌린다), 밭(이랑·싹·배추), 호미·빗자루, 낙엽 더미.
  blender.exe --background --python build_toys.py
결과: Assets/BlurryMemory/BukchonDusk/Resources/DuskToys/Toys.fbx. 부품마다 따로 된 물체(이름으로 찾는다)이고 모두 자기 축(원점)에 놓여 있다.
자리 잡기와 움직임은 게임 쪽 DuskToys.cs 가 한다. 재질은 이름만 준다(색은 DuskToys 가 입힌다)."""
import math
import os
import random

import bpy
from mathutils import Vector

ROOT = r"C:\workspace\BlurryMemory"
OUT = os.path.join(ROOT, "Assets", "BlurryMemory", "BukchonDusk", "Resources", "DuskToys")
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
random.seed(3)
mats = {}
group = []
done = []


def mat(name):
    if name not in mats:
        mats[name] = bpy.data.materials.new(name)
    return mats[name]


def keep(o, material, smooth=False):
    if smooth:
        bpy.ops.object.shade_smooth()
    o.data.materials.append(mat(material))
    group.append(o)
    return o


def box(material, x0, x1, y0, y1, z0, z1, bevel=0.0, rot=None):
    bpy.ops.mesh.primitive_cube_add(size=1, location=((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2))
    o = bpy.context.active_object
    o.scale = (abs(x1 - x0), abs(y1 - y0), abs(z1 - z0))
    bpy.ops.object.transform_apply(scale=True)
    if rot is not None:
        o.rotation_euler = rot
        bpy.ops.object.transform_apply(rotation=True)
    if bevel > 0:
        m = o.modifiers.new("b", "BEVEL")
        m.width = bevel
        m.segments = 2
        bpy.ops.object.modifier_apply(modifier="b")
    return keep(o, material)


def rod(material, a, b, radius, verts=10):
    a, b = Vector(a), Vector(b)
    d = b - a
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=d.length, location=(a + b) / 2)
    o = bpy.context.active_object
    o.rotation_euler = d.to_track_quat("Z", "Y").to_euler()
    bpy.ops.object.transform_apply(rotation=True)
    return keep(o, material, True)


def ball(material, centre, radius, scale=(1, 1, 1), seg=12):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=max(5, seg // 2), radius=radius, location=centre)
    o = bpy.context.active_object
    o.scale = scale
    bpy.ops.object.transform_apply(scale=True)
    return keep(o, material, True)


def finish(name):
    """지금까지 만든 조각을 하나로 합쳐 name 으로 둔다(원점은 세계 원점 그대로 = 그 부품의 축)."""
    global group
    bpy.ops.object.select_all(action="DESELECT")
    for o in group:
        o.select_set(True)
    bpy.context.view_layer.objects.active = group[0]
    if len(group) > 1:
        bpy.ops.object.join()
    o = bpy.context.active_object
    o.name = name
    o.data.name = name
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    m = o.modifiers.new("edge", "EDGE_SPLIT")
    m.split_angle = math.radians(42)
    bpy.ops.object.modifier_apply(modifier="edge")
    # 질감 좌표: 면이 보는 축으로 상자 투영, 골목의 나무·돌 질감과 같은 크기(1.6m에 한 장)
    me = o.data
    while me.uv_layers:
        me.uv_layers.remove(me.uv_layers[0])
    layer = me.uv_layers.new(name="UVMap")
    for poly in me.polygons:
        n = poly.normal
        ax = max(range(3), key=lambda k: abs(n[k]))
        for li in poly.loop_indices:
            v = me.vertices[me.loops[li].vertex_index].co
            u, w = (v.y, v.z) if ax == 0 else (v.x, v.z) if ax == 1 else (v.x, v.y)
            layer.data[li].uv = (u / 1.6, w / 1.6)
    done.append(o)
    print("part", name, flush=True)
    group = []
    return o


# ------------------------------------------------------------------ 우물
for k in range(14):                     # 돌을 둥글게 두 단 쌓는다
    for tier in range(3):
        a = (k + 0.5 * (tier % 2)) / 14 * 2 * math.pi
        r = 0.66
        w = 0.30
        box("ToyStone", -w / 2, w / 2, -0.11, 0.11, tier * 0.25, tier * 0.25 + 0.24, 0.035).location = (0, 0, 0)
        o = group[-1]
        o.rotation_euler = (random.uniform(-0.03, 0.03), 0, a + math.pi / 2)
        o.location = (r * math.cos(a), r * math.sin(a), 0)
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.ops.object.transform_apply(location=True, rotation=True)
bpy.ops.mesh.primitive_cylinder_add(vertices=20, radius=0.60, depth=0.04, location=(0, 0, 0.36))
keep(bpy.context.active_object, "ToyWater", True)
bpy.ops.mesh.primitive_cylinder_add(vertices=20, radius=0.60, depth=0.34, location=(0, 0, 0.17))
keep(bpy.context.active_object, "ToyDark")
for s in (-1, 1):                       # 기둥(앞뒤, 유니티 z 쪽): 줄을 당기는 사람은 좌우(x)에 선다
    box("ToyWood", -0.07, 0.07, s * 0.80 - 0.07, s * 0.80 + 0.07, 0.0, 2.15, 0.012)
    box("ToyWood", -0.5, 0.5, s * 0.80 - 0.05, s * 0.80 + 0.05, 2.05, 2.13, 0.01, rot=(0, 0, 0))
box("ToyWood", -0.06, 0.06, -0.86, 0.86, 1.86, 1.98, 0.012)        # 도르래를 다는 들보
for s in (-1, 1):                       # 맞배지붕(볏짚)
    box("ToyThatch", -0.62, 0.0, -1.02, 1.02, 2.20, 2.27, 0.02, rot=(0, math.radians(-24) * s, 0)).location = (0, 0, 0)
    o = group[-1]
    o.location = (s * 0.02 + (0.0 if s < 0 else 0.0), 0, 0.26 if s > 0 else 0.0)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.ops.object.transform_apply(location=True)
group = [o for o in group if "ToyThatch" not in [m.name for m in o.data.materials]]      # 기울인 지붕은 아래에서 다시 만든다
for s in (-1, 1):
    a, b = Vector((0, 0, 2.52)), Vector((s * 0.72, 0, 2.18))
    for k in range(5):
        t0, t1 = k / 5, (k + 1) / 5
        p0, p1 = a.lerp(b, t0), a.lerp(b, t1)
        rod("ToyThatch", (p0.x, -1.0, p0.z), (p0.x, 1.0, p0.z), 0.06, 8)
        rod("ToyThatch", ((p0.x + p1.x) / 2, -1.0, (p0.z + p1.z) / 2 - 0.02), ((p0.x + p1.x) / 2, 1.0, (p0.z + p1.z) / 2 - 0.02), 0.06, 8)
    for y in (-0.8, 0.8):
        rod("ToyWood", (0, y, 2.5), (s * 0.7, y, 2.14), 0.03, 6)
rod("ToyWood", (0, -1.0, 2.56), (0, 1.0, 2.56), 0.05, 8)
finish("Well_Base")

bpy.ops.mesh.primitive_cylinder_add(vertices=20, radius=0.17, depth=0.07, location=(0, 0, 0), rotation=(math.radians(90), 0, 0))
o = bpy.context.active_object
bpy.ops.object.transform_apply(rotation=True)
keep(o, "ToyWood", True)
for s in (-1, 1):
    bpy.ops.mesh.primitive_cylinder_add(vertices=20, radius=0.20, depth=0.012, location=(0, s * 0.04, 0), rotation=(math.radians(90), 0, 0))
    o = bpy.context.active_object
    bpy.ops.object.transform_apply(rotation=True)
    keep(o, "ToyWood", True)
for k in range(4):
    a = k * math.pi / 4
    rod("ToyMetal", (0.15 * math.cos(a), 0.05, 0.15 * math.sin(a)), (-0.15 * math.cos(a), 0.05, -0.15 * math.sin(a)), 0.012, 6)
rod("ToyMetal", (0, -0.1, 0), (0, 0.1, 0), 0.02, 8)
finish("Well_Pulley")

for k in range(10):                     # 두레박(나무 통): 원점은 손잡이 꼭대기
    a = k / 10 * 2 * math.pi
    box("ToyWood", -0.045, 0.045, -0.012, 0.012, -0.52, -0.22, 0.004).rotation_euler = (0, 0, a + math.pi / 2)
    o = group[-1]
    o.location = (0.14 * math.cos(a), 0.14 * math.sin(a), 0)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.ops.object.transform_apply(location=True, rotation=True)
bpy.ops.mesh.primitive_cylinder_add(vertices=16, radius=0.135, depth=0.02, location=(0, 0, -0.51))
keep(bpy.context.active_object, "ToyWood")
bpy.ops.mesh.primitive_cylinder_add(vertices=16, radius=0.13, depth=0.02, location=(0, 0, -0.27))
keep(bpy.context.active_object, "ToyWater", True)
for z in (-0.46, -0.28):
    bpy.ops.mesh.primitive_torus_add(major_radius=0.15, minor_radius=0.01, major_segments=20, minor_segments=6, location=(0, 0, z))
    keep(bpy.context.active_object, "ToyMetal", True)
rod("ToyRope", (-0.14, 0, -0.22), (0, 0, 0), 0.01, 6)
rod("ToyRope", (0.14, 0, -0.22), (0, 0, 0), 0.01, 6)
finish("Well_Bucket")

bpy.ops.mesh.primitive_cylinder_add(vertices=8, radius=0.012, depth=1.0, location=(0, 0, -0.5))       # 줄: 길이 1, 원점은 위 끝(게임에서 늘인다)
keep(bpy.context.active_object, "ToyRope", True)
finish("Toy_Rope")

box("ToyWood", -0.9, 0.9, -0.3, 0.3, 0.0, 0.08, 0.01)              # 물 받는 구유
for s in (-1, 1):
    box("ToyWood", -0.9, 0.9, s * 0.3 - 0.03, s * 0.3 + 0.03, 0.0, 0.34, 0.01)
    box("ToyWood", s * 0.9 - 0.03, s * 0.9 + 0.03, -0.3, 0.3, 0.0, 0.34, 0.01)
finish("Well_Trough")
box("ToyWater", -0.86, 0.86, -0.27, 0.27, -0.02, 0.0)               # 구유의 물(원점이 수면)
finish("Toy_WaterFlat")

# ------------------------------------------------------------------ 물레방아(축은 유니티 z, 높이 1.05)
AX = 1.05
for s in (-1, 1):
    y = s * 0.5
    rod("ToyWood", (-0.55, y, 0), (0, y, AX + 0.1), 0.055, 8)
    rod("ToyWood", (0.55, y, 0), (0, y, AX + 0.1), 0.055, 8)
    rod("ToyWood", (-0.36, y, 0.36), (0.36, y, 0.36), 0.04, 8)
    box("ToyWood", -0.09, 0.09, y - 0.07, y + 0.07, AX - 0.09, AX + 0.09, 0.015)
box("ToyStone", -1.15, 1.15, -0.36, 0.36, 0.0, 0.10, 0.02)         # 물길
for s in (-1, 1):
    box("ToyStone", -1.15, 1.15, s * 0.36 - 0.06, s * 0.36 + 0.06, 0.0, 0.30, 0.02)
    box("ToyStone", s * 1.15 - 0.06, s * 1.15 + 0.06, -0.36, 0.36, 0.0, 0.30, 0.02)
box("ToyWater", -1.1, 1.1, -0.31, 0.31, 0.20, 0.22)
finish("Mill_Base")

R = 0.80
rod("ToyWood", (0, -0.78, 0), (0, 0.78, 0), 0.05, 10)              # 축
for s in (-1, 1):
    bpy.ops.mesh.primitive_torus_add(major_radius=R, minor_radius=0.035, major_segments=28, minor_segments=6, location=(0, s * 0.2, 0), rotation=(math.radians(90), 0, 0))
    o = bpy.context.active_object
    bpy.ops.object.transform_apply(rotation=True)
    keep(o, "ToyWood", True)
    for k in range(8):
        a = k / 8 * 2 * math.pi
        rod("ToyWood", (0, s * 0.2, 0), (R * math.cos(a), s * 0.2, R * math.sin(a)), 0.022, 6)
    # 손잡이(크랭크): 축 끝에서 0.28 나가 있고 바깥쪽으로 쥘 자리가 있다
    rod("ToyMetal", (0, s * 0.72, 0), (0.28, s * 0.72, 0), 0.02, 8)
    rod("ToyWood", (0.28, s * 0.70, 0), (0.28, s * 0.95, 0), 0.028, 10)
for k in range(8):                      # 물받이 판
    a = (k + 0.5) / 8 * 2 * math.pi
    box("ToySeat", -0.02, 0.02, -0.26, 0.26, -0.13, 0.13, 0.006).rotation_euler = (0, -a, 0)
    o = group[-1]
    o.location = ((R + 0.02) * math.cos(a), 0, (R + 0.02) * math.sin(a))
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.ops.object.transform_apply(location=True, rotation=True)
finish("Mill_Wheel")

# ------------------------------------------------------------------ 밭
box("ToySoil", -1.5, 1.5, -0.7, 0.7, 0.0, 0.08, 0.02)
for k in range(4):
    y = -0.48 + 0.32 * k
    rod("ToySoil", (-1.42, y, 0.07), (1.42, y, 0.07), 0.085, 8)
for s in (-1, 1):
    box("ToyWood", -1.56, 1.56, s * 0.74 - 0.03, s * 0.74 + 0.03, 0.0, 0.14, 0.008)
    box("ToyWood", s * 1.53 - 0.03, s * 1.53 + 0.03, -0.74, 0.74, 0.0, 0.14, 0.008)
finish("Field_Bed")
for k in range(3):                      # 싹
    a = k / 3 * 2 * math.pi
    ball("ToyLeaf", (0.035 * math.cos(a), 0.035 * math.sin(a), 0.07), 0.05, (0.5, 1.0, 0.16), 8).rotation_euler = (0.5, 0, a)
    bpy.ops.object.transform_apply(rotation=True)
rod("ToyLeaf", (0, 0, 0), (0, 0, 0.07), 0.008, 5)
finish("Field_Sprout")
ball("ToyCabbage", (0, 0, 0.10), 0.12, (1, 1, 0.85), 12)            # 배추
for k in range(6):
    a = k / 6 * 2 * math.pi
    ball("ToyLeaf", (0.11 * math.cos(a), 0.11 * math.sin(a), 0.07), 0.11, (0.55, 1.0, 0.2), 8).rotation_euler = (0.9, 0, a + math.pi / 2)
    bpy.ops.object.transform_apply(rotation=True)
finish("Field_Crop")

# ------------------------------------------------------------------ 연장: 원점은 위쪽 쥘 자리, 자루는 -Z 로 뻗는다
rod("ToyWood", (0, 0, 0.12), (0, 0, -1.18), 0.017, 8)
box("ToyMetal", -0.06, 0.06, -0.012, 0.20, -1.22, -1.17, 0.004)
box("ToyMetal", -0.07, 0.07, 0.17, 0.20, -1.36, -1.17, 0.004)
finish("Tool_Hoe")
rod("ToyWood", (0, 0, 0.12), (0, 0, -1.02), 0.016, 8)
for k in range(26):
    a = random.uniform(0, 2 * math.pi)
    r = random.uniform(0.0, 0.035)
    spread = random.uniform(0.6, 2.4)
    rod("ToyThatch", (r * math.cos(a), r * math.sin(a), -0.98), (r * spread * 2.2 * math.cos(a) * 1.6, r * spread * math.sin(a), -1.42), 0.006, 4)
bpy.ops.mesh.primitive_cylinder_add(vertices=10, radius=0.045, depth=0.07, location=(0, 0, -1.03))
keep(bpy.context.active_object, "ToyRope", True)
finish("Tool_Broom")

for k in range(46):                     # 낙엽 더미
    r = abs(random.gauss(0, 0.22))
    a = random.uniform(0, 2 * math.pi)
    z = max(0.012, 0.16 * (1 - r / 0.55)) * random.uniform(0.3, 1.0)
    o = ball(random.choice(("ToyLeafDry", "ToyLeafDry", "ToyLeafRed")), (r * math.cos(a), r * math.sin(a), z), 0.07, (1.0, 0.6, 0.08), 6)
    o.rotation_euler = (random.uniform(-0.5, 0.5), random.uniform(-0.5, 0.5), random.uniform(0, 6.3))
    bpy.ops.object.transform_apply(rotation=True)
finish("Leaf_Pile")

# ------------------------------------------------------------------ 맷돌: 아랫돌과 받침, 윗돌(원점이 돌 가운데 축)
box("ToyWood", -0.5, 0.5, -0.5, 0.5, 0.0, 0.07, 0.01)
for s in (-1, 1):
    box("ToyWood", -0.5, 0.5, s * 0.5 - 0.025, s * 0.5 + 0.025, 0.0, 0.16, 0.006)
    box("ToyWood", s * 0.5 - 0.025, s * 0.5 + 0.025, -0.5, 0.5, 0.0, 0.16, 0.006)
bpy.ops.mesh.primitive_cylinder_add(vertices=24, radius=0.33, depth=0.26, location=(0, 0, 0.20))
keep(bpy.context.active_object, "ToyStone", True)
finish("Quern_Base")
bpy.ops.mesh.primitive_cylinder_add(vertices=24, radius=0.31, depth=0.17, location=(0, 0, 0.085))
keep(bpy.context.active_object, "ToyStone", True)
bpy.ops.mesh.primitive_cylinder_add(vertices=12, radius=0.05, depth=0.02, location=(0.08, 0, 0.175))
keep(bpy.context.active_object, "ToyDark")
box("ToyWood", 0.18, 0.44, -0.03, 0.03, 0.06, 0.11, 0.006)
rod("ToyWood", (0.40, 0, 0.06), (0.40, 0, 0.30), 0.022, 8)
finish("Quern_Top")

# ------------------------------------------------------------------ 징: 틀과, 매달린 징(원점이 매단 자리)
for s in (-1, 1):
    box("ToyWood", s * 0.55 - 0.05, s * 0.55 + 0.05, -0.05, 0.05, 0.0, 1.75, 0.01)
    box("ToyWood", s * 0.55 - 0.07, s * 0.55 + 0.07, -0.3, 0.3, 0.0, 0.07, 0.01)
box("ToyWood", -0.68, 0.68, -0.05, 0.05, 1.68, 1.78, 0.01)
finish("Gong_Frame")
bpy.ops.mesh.primitive_cylinder_add(vertices=28, radius=0.30, depth=0.05, location=(0, 0, -0.50), rotation=(math.radians(90), 0, 0))
o = bpy.context.active_object
bpy.ops.object.transform_apply(rotation=True)
keep(o, "ToyBrass", True)
bpy.ops.mesh.primitive_torus_add(major_radius=0.30, minor_radius=0.03, major_segments=28, minor_segments=8, location=(0, 0, -0.50), rotation=(math.radians(90), 0, 0))
o = bpy.context.active_object
bpy.ops.object.transform_apply(rotation=True)
keep(o, "ToyBrass", True)
for s in (-1, 1):
    rod("ToyRope", (s * 0.16, 0, -0.25), (s * 0.2, 0, 0), 0.008, 5)
finish("Gong_Disc")
rod("ToyWood", (0, 0, 0.1), (0, 0, -0.32), 0.014, 8)                # 징채(원점이 쥘 자리)
ball("ToyRope", (0, 0, -0.36), 0.055, (1, 1, 1), 10)
finish("Gong_Mallet")

# ------------------------------------------------------------------ 청사초롱: 기둥과, 매달린 초롱(원점이 매단 자리)
rod("ToyWood", (0, 0, 0), (0, 0, 2.3), 0.045, 10)
rod("ToyWood", (0, 0, 2.2), (0.5, 0, 2.2), 0.03, 8)
box("ToyStone", -0.16, 0.16, -0.16, 0.16, 0.0, 0.14, 0.02)
finish("Lamp_Post")
rod("ToyRope", (0, 0, 0), (0, 0, -0.12), 0.006, 5)
bpy.ops.mesh.primitive_cylinder_add(vertices=16, radius=0.13, depth=0.19, location=(0, 0, -0.235))
keep(bpy.context.active_object, "ToyLampRed", True)
bpy.ops.mesh.primitive_cylinder_add(vertices=16, radius=0.13, depth=0.19, location=(0, 0, -0.425))
keep(bpy.context.active_object, "ToyLampBlue", True)
for z in (-0.13, -0.53):
    bpy.ops.mesh.primitive_cylinder_add(vertices=16, radius=0.10, depth=0.025, location=(0, 0, z))
    keep(bpy.context.active_object, "ToyWood")
rod("ToyRope", (0, 0, -0.54), (0, 0, -0.72), 0.012, 5)
finish("Lamp_Shade")

# ================================================================== 둘째 묶음(2026-12-15): 후보 20개의 모형
def cyl(material, centre, radius, depth, verts=16, r2=None, smooth=True):
    if r2 is None:
        bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=depth, location=centre)
    else:
        bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=radius, radius2=r2, depth=depth, location=centre)
    return keep(bpy.context.active_object, material, smooth)


# 평상과 화로
box("ToyWood", -1.0, 1.0, -0.7, 0.7, 0.30, 0.38, 0.01)
for k in range(7):
    box("ToySeat", -1.0, 1.0, -0.68 + k * 0.2, -0.52 + k * 0.2, 0.38, 0.40, 0.004)
for sx in (-0.9, 0.9):
    for sy in (-0.6, 0.6):
        box("ToyWood", sx - 0.05, sx + 0.05, sy - 0.05, sy + 0.05, 0.0, 0.30, 0.008)
finish("Bench")
cyl("ToyMetal", (0, 0, 0.16), 0.20, 0.22, 14, 0.30)
cyl("ToyEmber", (0, 0, 0.265), 0.27, 0.02, 14)
for k in range(3):
    a = k * 2.094
    rod("ToyMetal", (0.2 * math.cos(a), 0.2 * math.sin(a), 0.06), (0.26 * math.cos(a), 0.26 * math.sin(a), 0.0), 0.02, 6)
finish("Brazier")
ball("ToyPotato", (0, 0, 0.04), 0.06, (1.7, 1, 0.9), 8)
finish("Potato")

# 고양이(원점은 발밑, 머리가 +Y 블렌더 쪽)와 앉는 돌
# 몸통(등이 살짝 굽은 누런 고양이), 흰 가슴과 발, 세모 귀, 눈·코, 휘어 올라간 꼬리
ball("ToyCat", (0, -0.06, 0.205), 0.095, (0.95, 1.5, 0.95), 16)
ball("ToyCat", (0, 0.07, 0.2), 0.09, (0.95, 1.25, 1.0), 16)
ball("ToyWhite", (0, 0.135, 0.165), 0.06, (0.9, 0.9, 1.1), 12)
ball("ToyCat", (0, 0.2, 0.31), 0.078, (1.08, 0.95, 0.9), 16)
ball("ToyWhite", (0, 0.262, 0.285), 0.034, (1.2, 0.8, 0.75), 10)
ball("ToyPotato", (0, 0.288, 0.296), 0.009, (1.2, 0.8, 0.8), 6)
for s in (-1, 1):
    cyl("ToyCat", (s * 0.048, 0.19, 0.385), 0.03, 0.065, 3, 0.0, False)
    ball("ToyDark", (s * 0.032, 0.262, 0.325), 0.011, (1, 0.6, 1.25), 8)
    for y, white in ((0.1, True), (-0.13, False)):
        rod("ToyCat", (s * 0.05, y, 0.17), (s * 0.052, y + 0.01, 0.04), 0.024, 8)
        ball("ToyWhite" if white else "ToyCat", (s * 0.052, y + 0.022, 0.018), 0.026, (1, 1.35, 0.7), 8)
tail = [(0, -0.19, 0.22), (0, -0.27, 0.25), (0, -0.31, 0.33), (0, -0.3, 0.42), (0, -0.26, 0.47)]
for k in range(4):
    rod("ToyCat", tail[k], tail[k + 1], 0.02 - 0.002 * k, 8)
    ball("ToyCat", tail[k + 1], 0.02 - 0.002 * k, (1, 1, 1), 8)
finish("Cat")
box("ToyStone", -0.3, 0.3, -0.3, 0.3, 0.0, 0.55, 0.04)
finish("Cat_Perch")

# 엿장수 좌판과 가위
box("ToyWood", -0.5, 0.5, -0.32, 0.32, 0.78, 0.84, 0.01)
for s in (-1, 1):
    box("ToyWood", -0.5, 0.5, s * 0.32 - 0.02, s * 0.32 + 0.02, 0.84, 0.90, 0.005)
    rod("ToyWood", (-0.42, s * 0.26, 0.0), (0.42, -s * 0.26, 0.78), 0.022, 6)
for k in range(9):
    rod("ToyWhite", (-0.38 + k * 0.09, -0.2, 0.86), (-0.38 + k * 0.09, 0.2, 0.86), 0.022, 6)
finish("Yeot_Cart")
for s in (-1, 1):
    box("ToyMetal", -0.012, 0.012, -0.02, 0.30, -0.012, 0.012, 0.002, rot=(0, 0, s * 0.14))
    bpy.ops.mesh.primitive_torus_add(major_radius=0.045, minor_radius=0.01, major_segments=12, minor_segments=5, location=(s * 0.05, -0.07, 0))
    keep(bpy.context.active_object, "ToyMetal", True)
finish("Yeot_Scissors")

# 장독, 뚜껑(원점이 독 아가리), 개구리
ball("ToyOnggi", (0, 0, 0.36), 0.30, (1, 1, 1.2), 14)
cyl("ToyOnggi", (0, 0, 0.70), 0.19, 0.08, 14)
finish("Jar")
cyl("ToyOnggi", (0, 0, 0.03), 0.24, 0.05, 14, 0.12)
ball("ToyOnggi", (0, 0, 0.08), 0.04, (1, 1, 0.8), 8)
finish("Jar_Lid")
ball("ToyFrog", (0, 0, 0.05), 0.07, (1, 1.3, 0.7), 8)
for s in (-1, 1):
    ball("ToyFrog", (s * 0.04, 0.06, 0.1), 0.025, (1, 1, 1), 6)
    ball("ToyFrog", (s * 0.08, -0.05, 0.03), 0.04, (0.8, 1.4, 0.6), 6)
finish("Frog")

# 북(틀에 얹은 북)
for s in (-1, 1):
    rod("ToyWood", (s * 0.3, -0.3, 0), (s * 0.3, 0.3, 0.75), 0.03, 6)
    rod("ToyWood", (s * 0.3, 0.3, 0), (s * 0.3, -0.3, 0.75), 0.03, 6)
bpy.ops.mesh.primitive_cylinder_add(vertices=20, radius=0.36, depth=0.5, location=(0, 0, 0.95), rotation=(0, math.radians(90), 0))
o = bpy.context.active_object
bpy.ops.object.transform_apply(rotation=True)
keep(o, "ToyRed", True)
for s in (-1, 1):
    bpy.ops.mesh.primitive_cylinder_add(vertices=20, radius=0.35, depth=0.02, location=(s * 0.255, 0, 0.95), rotation=(0, math.radians(90), 0))
    o = bpy.context.active_object
    bpy.ops.object.transform_apply(rotation=True)
    keep(o, "ToySkin", True)
finish("Drum_Body")

# 다듬잇돌, 천(원점이 바닥), 방망이(원점이 쥘 자리, -Z 로 뻗는다)
box("ToyStone", -0.35, 0.35, -0.16, 0.16, 0.0, 0.16, 0.03)
finish("Dadeumi_Stone")
box("ToyWhite", -0.28, 0.28, -0.12, 0.12, 0.0, 0.07, 0.02)
finish("Cloth")
rod("ToyWood", (0, 0, 0.05), (0, 0, -0.12), 0.016, 8)
rod("ToyWood", (0, 0, -0.12), (0, 0, -0.42), 0.03, 10)
finish("Stick")

# 떡메치기: 그루터기, 반죽(원점이 바닥), 떡메(원점이 쥘 자리, -Z 로 뻗는다), 떡
cyl("ToyWood", (0, 0, 0.2), 0.42, 0.4, 16)
cyl("ToySeat", (0, 0, 0.405), 0.40, 0.01, 16)
finish("Tteok_Stump")
ball("ToyWhite", (0, 0, 0.07), 0.24, (1, 1, 0.32), 12)
finish("Dough")
rod("ToyWood", (0, 0, 0.12), (0, 0, -0.85), 0.02, 8)
bpy.ops.mesh.primitive_cylinder_add(vertices=12, radius=0.09, depth=0.3, location=(0, 0.02, -0.85), rotation=(math.radians(90), 0, 0))
o = bpy.context.active_object
bpy.ops.object.transform_apply(rotation=True)
keep(o, "ToyWood", True)
finish("Mallet")
box("ToyWhite", -0.09, 0.09, -0.05, 0.05, 0.0, 0.05, 0.012)
finish("Cake")

# 아궁이(솥과 굴뚝), 솥뚜껑(원점 가운데), 연기
box("ToyClay", -0.6, 0.6, -0.45, 0.45, 0.0, 0.62, 0.05)
box("ToyDark", -0.2, 0.2, -0.47, -0.40, 0.05, 0.36, 0.0)
box("ToyEmber", -0.17, 0.17, -0.465, -0.44, 0.06, 0.18, 0.0)
cyl("ToyMetal", (0, 0, 0.66), 0.36, 0.12, 16)
box("ToyClay", -0.14, 0.14, 0.45, 0.73, 0.0, 2.3, 0.02)
box("ToyClay", -0.18, 0.18, 0.41, 0.77, 2.3, 2.38, 0.01)
finish("Stove")
cyl("ToyMetal", (0, 0, 0.02), 0.38, 0.04, 16)
ball("ToyMetal", (0, 0, 0.06), 0.05, (1, 1, 0.8), 8)
finish("Pot_Lid")
ball("ToySmoke", (0, 0, 0), 0.3, (1, 1, 0.9), 8)
finish("Puff")

# 투호: 항아리, 화살(원점 가운데, Z 로 길다)
# 투호 항아리: 굽, 불룩한 몸, 좁은 목, 양 귀(청동 빛, 번들거리지 않게)
for z0, z1, r0, r1 in ((0.0, 0.05, 0.13, 0.15), (0.05, 0.2, 0.15, 0.23), (0.2, 0.36, 0.23, 0.2), (0.36, 0.46, 0.2, 0.085), (0.46, 0.7, 0.085, 0.08), (0.7, 0.75, 0.08, 0.115)):
    cyl("ToyBronze", (0, 0, (z0 + z1) / 2), r0, z1 - z0, 18, r1, True)
for sgn in (-1, 1):
    cyl("ToyBronze", (sgn * 0.125, 0, 0.66), 0.04, 0.15, 12, 0.04, True)
    cyl("ToyBronze", (sgn * 0.125, 0, 0.742), 0.04, 0.016, 12, 0.05, True)
finish("Tuho_Pot")
rod("ToyWood", (0, 0, -0.35), (0, 0, 0.35), 0.009, 6)
cyl("ToyRed", (0, 0, 0.30), 0.02, 0.1, 6)
cyl("ToyMetal", (0, 0, -0.37), 0.014, 0.05, 6, 0.0)
finish("Arrow")

# 널뛰기: 짚단, 널(원점 가운데)
bpy.ops.mesh.primitive_cylinder_add(vertices=14, radius=0.2, depth=0.7, location=(0, 0, 0.2), rotation=(math.radians(90), 0, 0))
o = bpy.context.active_object
bpy.ops.object.transform_apply(rotation=True)
keep(o, "ToyThatch", True)
finish("Seesaw_Base")
box("ToyWood", -1.7, 1.7, -0.2, 0.2, -0.025, 0.025, 0.008)
finish("Seesaw_Board")

# 그네: 틀, 그넷줄과 발판(원점이 매단 자리)
for s in (-1, 1):
    rod("ToyWood", (s * 1.0, -0.7, 0), (s * 1.0, 0, 3.2), 0.06, 8)
    rod("ToyWood", (s * 1.0, 0.7, 0), (s * 1.0, 0, 3.2), 0.06, 8)
rod("ToyWood", (-1.1, 0, 3.2), (1.1, 0, 3.2), 0.06, 8)
finish("Swing_Frame")
for s in (-1, 1):
    rod("ToyRope", (s * 0.32, 0, 0), (s * 0.32, 0, -2.6), 0.015, 6)
box("ToyWood", -0.4, 0.4, -0.12, 0.12, -2.64, -2.60, 0.006)
finish("Swing_Seat")

# 빨랫줄, 이불(원점이 위 가운데, 아래로 늘어진다), 바구니
for s in (-1, 1):
    rod("ToyWood", (s * 2.2, 0, 0), (s * 2.2, 0, 2.05), 0.04, 8)
    rod("ToyWood", (s * 2.2 - 0.25, 0, 1.95), (s * 2.2 + 0.25, 0, 1.95), 0.025, 6)
rod("ToyRope", (-2.2, 0, 1.95), (2.2, 0, 1.95), 0.008, 5)
finish("Line_Posts")
box("ToyWhite", -0.9, 0.9, -0.012, 0.012, -1.2, 0.0, 0.004)
box("ToyBlue", -0.9, 0.9, -0.014, 0.014, -1.2, -1.1, 0.0)
finish("Sheet")
cyl("ToyThatch", (0, 0, 0.14), 0.26, 0.28, 12, 0.32)
ball("ToyWhite", (0, 0, 0.26), 0.24, (1, 1, 0.35), 8)
finish("Basket")

# 줄다리기: 줄(원점 가운데, X 로 길다)과 가운데 깃, 땅의 금
rod("ToyRope", (-3.0, 0, 0), (3.0, 0, 0), 0.028, 8)
box("ToyRed", -0.02, 0.02, -0.005, 0.005, -0.3, 0.0, 0.0)
finish("Tug_Rope")
box("ToyWhite", -0.03, 0.03, -0.6, 0.6, 0.0, 0.012, 0.0)
finish("Tug_Mark")

# 제기, 팽이(원점이 끝), 채(방망이를 쓴다)
cyl("ToyBrass", (0, 0, 0.01), 0.035, 0.02, 10)
for k in range(10):
    a = k * 0.628
    rod("ToyWhite" if k % 2 else "ToyRed", (0, 0, 0.02), (0.07 * math.cos(a), 0.07 * math.sin(a), 0.16), 0.006, 4)
finish("Jegi")
cyl("ToyWood", (0, 0, 0.07), 0.0, 0.14, 14, 0.11)
cyl("ToyRed", (0, 0, 0.165), 0.11, 0.05, 14)
cyl("ToyBlue", (0, 0, 0.20), 0.07, 0.02, 14)
finish("Top")

# 사진기(삼각대)와 긴 의자
for k in range(3):
    a = k * 2.094 + 0.5
    rod("ToyWood", (0.45 * math.cos(a), 0.45 * math.sin(a), 0), (0, 0, 1.25), 0.022, 6)
box("ToyWood", -0.2, 0.2, -0.22, 0.22, 1.25, 1.6, 0.015)
bpy.ops.mesh.primitive_cylinder_add(vertices=14, radius=0.09, depth=0.14, location=(0, -0.28, 1.43), rotation=(math.radians(90), 0, 0))
o = bpy.context.active_object
bpy.ops.object.transform_apply(rotation=True)
keep(o, "ToyBrass", True)
box("ToyDark", -0.24, 0.24, 0.1, 0.5, 1.0, 1.62, 0.03)
finish("Camera_Tripod")
box("ToyWood", -1.2, 1.2, -0.2, 0.2, 0.40, 0.46, 0.01)
for sx in (-1.05, 1.05):
    box("ToyWood", sx - 0.04, sx + 0.04, -0.18, 0.18, 0.0, 0.40, 0.006)
finish("Photo_Bench")

# 굴렁쇠(원점 가운데, 축은 X), 얼레, 방패연(원점 가운데, Y 를 본다), 손초롱(원점이 바닥)
bpy.ops.mesh.primitive_torus_add(major_radius=0.40, minor_radius=0.014, major_segments=28, minor_segments=6, location=(0, 0, 0), rotation=(0, math.radians(90), 0))
o = bpy.context.active_object
bpy.ops.object.transform_apply(rotation=True)
keep(o, "ToyMetal", True)
finish("Hoop")
box("ToyWood", -0.2, 0.2, -0.2, 0.2, 0.0, 0.5, 0.02)
for k in range(4):
    a = k * 1.571
    rod("ToyWood", (-0.16, 0.09 * math.cos(a), 0.62 + 0.09 * math.sin(a)), (0.16, 0.09 * math.cos(a), 0.62 + 0.09 * math.sin(a)), 0.012, 5)
rod("ToyWood", (-0.3, 0, 0.62), (0.3, 0, 0.62), 0.014, 6)
finish("Kite_Spool")
box("ToyWhite", -0.3, 0.3, -0.006, 0.006, -0.4, 0.4, 0.0)
box("ToyRed", -0.3, 0.3, -0.008, 0.008, 0.22, 0.4, 0.0)
box("ToyBlue", -0.3, 0.3, -0.008, 0.008, -0.4, -0.22, 0.0)
cyl("ToyDark", (0, 0, 0), 0.09, 0.02, 12).rotation_euler = (math.radians(90), 0, 0)
bpy.ops.object.transform_apply(rotation=True)
for s in (-1, 1):
    rod("ToyWhite", (s * 0.2, 0, -0.4), (s * 0.26, 0, -1.3), 0.012, 4)
finish("Kite")
cyl("ToyWood", (0, 0, 0.02), 0.12, 0.04, 10)
rod("ToyWood", (0, 0, 0), (0, 0, 1.15), 0.018, 8)
rod("ToyWood", (0, 0, 1.12), (0.22, 0, 1.12), 0.012, 6)
cyl("ToyLampRed", (0.22, 0, 0.98), 0.09, 0.12, 12)
cyl("ToyLampBlue", (0.22, 0, 0.86), 0.09, 0.12, 12)
cyl("ToyWood", (0.22, 0, 1.05), 0.07, 0.02, 12)
finish("Hand_Lamp")


# ------------------------------------------------------------------ 장소(마을 어귀): 당산나무, 초가, 울타리, 개울 … 자리는 DuskToys.Build 가 잡는다
# 당산나무: 서쪽(-X)으로 뻗은 굵은 가지에 그네를 맨다(가지 밑 3.15m). 금줄을 둘렀다
cyl("ToyWood", (0, 0, 2.2), 0.58, 4.4, 12, 0.36)
rod("ToyWood", (0, 0, 3.05), (-4.4, 0, 3.42), 0.17, 8)
rod("ToyWood", (0, 0, 3.6), (2.6, 1.6, 5.4), 0.16, 8)
rod("ToyWood", (0, 0, 3.9), (1.2, -2.4, 5.6), 0.15, 8)
rod("ToyWood", (0, 0, 4.2), (-1.8, 1.9, 6.0), 0.14, 8)
for k in range(7):
    a = k * 0.9
    rod("ToyWood", (0.5 * math.cos(a), 0.5 * math.sin(a), 0.5), (0.95 * math.cos(a), 0.95 * math.sin(a), 0.0), 0.12, 6)
for c, r in (((0, 0, 6.6), 2.7), ((2.7, 1.6, 6.0), 2.1), ((1.3, -2.6, 6.1), 2.0), ((-2.0, 2.0, 6.5), 2.1), ((-3.6, -0.3, 4.9), 1.7), ((-1.6, -1.8, 7.2), 1.9), ((1.0, 0.8, 7.9), 1.8)):
    ball("ToyCanopy", c, r, (1, 1, 0.72), 10)
bpy.ops.mesh.primitive_torus_add(major_radius=0.52, minor_radius=0.03, major_segments=16, minor_segments=5, location=(0, 0, 1.35))
keep(bpy.context.active_object, "ToyRope", True)
for k in range(8):
    a = k * 0.785
    box("ToyWhite", 0.55 * math.cos(a) - 0.03, 0.55 * math.cos(a) + 0.03, 0.55 * math.sin(a) - 0.03, 0.55 * math.sin(a) + 0.03, 1.08, 1.33, 0.0)
finish("Place_Tree")

# 돌탑
z = 0.0
for k, r in enumerate((0.5, 0.42, 0.36, 0.3, 0.24, 0.19, 0.14, 0.1)):
    ball("ToyStone", (0.05 * math.sin(k * 2.1), 0.05 * math.cos(k * 1.7), z + r * 0.55), r, (1, 1, 0.6), 8)
    z += r * 1.05
finish("Place_Cairn")

# 작은 나무
cyl("ToyWood", (0, 0, 1.3), 0.2, 2.6, 8, 0.12)
for c, r in (((0, 0, 3.3), 1.3), ((0.8, 0.3, 2.8), 0.95), ((-0.7, -0.4, 2.9), 1.0), ((0.1, 0.6, 3.9), 0.9)):
    ball("ToyCanopy", c, r, (1, 1, 0.8), 8)
finish("Place_Tree_Small")

# 초가(부엌채): 5 x 3.2m, 앞(-Y)에 문. 흙벽에 나무 기둥, 볏짚 지붕
box("ToyClay", -2.5, 2.5, -1.6, 1.6, 0.0, 2.2, 0.03)
for sx in (-2.5, -0.9, 0.9, 2.5):
    for sy in (-1.6, 1.6):
        box("ToyWood", sx - 0.09, sx + 0.09, sy - 0.09, sy + 0.09, 0.0, 2.25, 0.0)
box("ToyDark", -0.45, 0.45, -1.63, -1.55, 0.1, 1.8, 0.0)
box("ToyWood", -0.55, 0.55, -1.66, -1.58, 1.8, 1.92, 0.0)
box("ToyWhite", 1.25, 2.15, -1.63, -1.58, 0.9, 1.7, 0.0)
for k in range(4):
    box("ToyWood", 1.25 + 0.3 * k - 0.015, 1.25 + 0.3 * k + 0.015, -1.65, -1.6, 0.9, 1.7, 0.0)
box("ToyStone", -2.8, 2.8, -1.95, 1.95, -0.05, 0.14, 0.03)
ball("ToyThatch", (0, 0, 2.35), 1.0, (3.3, 2.45, 1.0), 14)
ball("ToyThatch", (0, 0, 2.2), 1.0, (3.45, 2.6, 0.45), 14)
finish("Place_Hut")

# 싸리 울타리 한 칸(X 로 3m)
for k in range(31):
    x = -1.5 + 0.1 * k
    rod("ToyThatch", (x, 0.02 * math.sin(k * 1.3), 0.0), (x + 0.03 * math.sin(k * 2.2), 0.02 * math.cos(k), 1.0 + 0.1 * math.sin(k * 1.9)), 0.022, 4)
for zz in (0.3, 0.75):
    rod("ToyRope", (-1.5, 0, zz), (1.5, 0, zz), 0.03, 5)
for sx in (-1.5, 0, 1.5):
    rod("ToyWood", (sx, 0, 0), (sx, 0, 1.2), 0.045, 6)
finish("Place_Fence")

# 개울 한 칸(X 로 6m, 폭 2.4m)의 돌. 물은 게임이 한 장으로 깐다(토막마다 깔면 이음매가 보인다)
for k in range(22):
    side = -1 if k % 2 else 1
    r = 0.16 + 0.12 * random.random()
    ball("ToyStone", (-2.9 + 5.8 * k / 21, side * (1.2 + 0.1 * random.random()), 0.02), r, (1.2, 1, 0.55), 7)
for k in range(5):
    ball("ToyStone", (-2.4 + 1.2 * k + 0.3 * random.random(), -0.7 + 1.4 * random.random(), 0.0), 0.12, (1.3, 1, 0.5), 6)
finish("Place_Stream")
for k in range(4):
    ball("ToyStone", (0.08 * math.sin(k * 3), -0.95 + 0.63 * k, 0.03), 0.27, (1.15, 1, 0.42), 8)
finish("Place_Steps")
for k, (x, y) in enumerate(((0, 0), (0.9, 0.15), (-0.8, 0.25))):
    ball("ToyStone", (x, y, 0.03), 0.4, (1.1, 0.8, 0.3), 8)
finish("Place_WashStones")

# 방앗간 지붕(기둥 넷에 볏짚 지붕)
for sx in (-1.7, 1.7):
    for sy in (-1.15, 1.15):
        rod("ToyWood", (sx, sy, 0), (sx, sy, 2.5), 0.07, 6)
ball("ToyThatch", (0, 0, 2.6), 1.0, (2.3, 1.75, 0.7), 12)
finish("Place_MillShed")

# 사진 배경막(앞은 +Y): 장대 둘에 그림 천(산과 해)
for sx in (-1.6, 1.6):
    rod("ToyWood", (sx, 0, 0), (sx, 0, 2.5), 0.04, 6)
rod("ToyWood", (-1.7, 0, 2.45), (1.7, 0, 2.45), 0.03, 6)
box("ToyWhite", -1.55, 1.55, -0.01, 0.01, 0.25, 2.42, 0.0)
for cx, w, h in ((-0.7, 1.5, 1.1), (0.5, 1.9, 1.45), (1.2, 1.0, 0.8)):
    cyl("ToyBlue", (cx, 0.02, 0.3 + h / 2), w / 2, h, 3, 0.0).rotation_euler = (0, 0, math.radians(90))
    bpy.ops.object.transform_apply(rotation=True)
    bpy.context.active_object.scale = (1, 0.02, 1)
    bpy.ops.object.transform_apply(scale=True)
    bpy.context.active_object.location.y += 0.02
cyl("ToyRed", (-0.9, 0.025, 1.95), 0.22, 0.01, 14).rotation_euler = (math.radians(90), 0, 0)
bpy.ops.object.transform_apply(rotation=True)
finish("Place_Backdrop")

# 장승, 솟대, 허수아비, 농기(깃대)
cyl("ToyWood", (0, 0, 1.1), 0.17, 2.2, 8, 0.15)
box("ToyDark", -0.2, 0.2, -0.2, 0.2, 2.2, 2.32, 0.0)
box("ToyDark", -0.13, 0.13, -0.13, 0.13, 2.32, 2.5, 0.0)
for sx in (-0.07, 0.07):
    ball("ToyWhite", (sx, -0.15, 1.85), 0.05, (1, 0.5, 1), 6)
    ball("ToyDark", (sx, -0.175, 1.85), 0.022, (1, 0.5, 1), 5)
box("ToyDark", -0.035, 0.035, -0.2, -0.14, 1.6, 1.8, 0.0)
box("ToyRed", -0.09, 0.09, -0.17, -0.14, 1.45, 1.52, 0.0)
box("ToyWhite", -0.05, 0.05, -0.172, -0.15, 0.5, 1.3, 0.0)
finish("Place_Jangseung")
rod("ToyWood", (0, 0, 0), (0.05, 0, 4.2), 0.045, 6)
ball("ToyWood", (0.05, 0, 4.28), 0.1, (2.2, 0.8, 0.9), 6)
rod("ToyWood", (0.24, 0, 4.3), (0.38, 0, 4.4), 0.03, 4)
finish("Place_Sotdae")
rod("ToyWood", (0, 0, 0), (0, 0, 1.9), 0.035, 6)
rod("ToyWood", (-0.8, 0, 1.45), (0.8, 0, 1.45), 0.03, 6)
box("ToyWhite", -0.7, 0.7, -0.04, 0.04, 0.85, 1.5, 0.0)
ball("ToySkin", (0, 0, 1.72), 0.17, (1, 1, 1), 8)
cyl("ToyThatch", (0, 0, 1.9), 0.42, 0.22, 10, 0.03)
finish("Place_Scarecrow")
rod("ToyWood", (0, 0, 0), (0, 0, 4.6), 0.04, 6)
box("ToyRed", 0.04, 1.2, -0.008, 0.008, 3.7, 4.5, 0.0)
box("ToyBlue", 0.04, 1.2, -0.008, 0.008, 2.9, 3.7, 0.0)
ball("ToyBrass", (0, 0, 4.66), 0.07, (1, 1, 1), 6)
finish("Place_Banner")

# 땅에 까는 것: 흙길·풀밭(반지름 1m 원판, 늘여 쓴다), 멍석, 짚가리
cyl("ToySand", (0, 0, 0.012), 1.0, 0.024, 14)
finish("Place_Path")
cyl("ToyGrass", (0, 0, 0.008), 1.0, 0.016, 12)
for k in range(14):
    a, r = k * 2.4, 0.2 + 0.7 * random.random()
    cyl("ToyGrass", (r * math.cos(a), r * math.sin(a), 0.09), 0.05, 0.18, 4, 0.0)
finish("Place_Grass")
box("ToyThatch", -1.5, 1.5, -1.2, 1.2, 0.0, 0.025, 0.0)
for k in range(9):
    box("ToyRope", -1.5, 1.5, -1.2 + 0.3 * k - 0.01, -1.2 + 0.3 * k + 0.01, 0.025, 0.03, 0.0)
finish("Place_Mat")
cyl("ToyThatch", (0, 0, 0.6), 0.95, 1.2, 12, 0.8)
cyl("ToyThatch", (0, 0, 1.7), 0.95, 1.0, 12, 0.05)
finish("Place_Haystack")


# ------------------------------------------------------------------ 골목과 같은 양식의 집·담·나무(골목을 만든 build_alley.py 의 부품을 그대로 쓴다)
import sys
sys.path.insert(0, os.path.join(ROOT, "ArtSource", "BukchonDusk"))
import build_alley as A

town = bpy.data.collections.new("Town")
bpy.context.scene.collection.children.link(town)


def town_part(name, mb):
    for n in mb.mats:
        if n not in bpy.data.materials:
            bpy.data.materials.new(n)
    o = mb.to_object(name, town)
    done.append(o)
    print("part", name, flush=True)


side = lambda w: ["plaster", w, "plaster"]
town_part("Town_Hanok_A", A.building(8.5, 6.2, {"S": ["win:0", "door", "win:2", "win:0"], "E": side("win:1:dark"), "N": ["plaster"] * 4, "W": side("win:0")}))
town_part("Town_Hanok_B", A.building(9.0, 6.2, {"S": ["win:3", "win:1", "door", "win:3"], "E": side("win:3"), "N": ["plaster"] * 4, "W": side("win:3:dark")}))
town_part("Town_Hanok_C", A.building(7.0, 5.4, {"S": ["win:4", "door", "win:4:dark"], "E": side("win:2:dark"), "N": ["plaster"] * 3, "W": side("win:4")}))
town_part("Town_Kitchen", A.building(6.4, 3.8, {"S": ["board", "door", "win:1"], "E": ["plaster"], "N": ["plaster"] * 3, "W": ["plaster"]},
                                     plinth=0.3, wall=2.4, eave=0.7, gable=0.5, rise=1.2, plinth_out=0.2))
town_part("Town_Shed", A.building(4.2, 3.0, {"S": ["board", "board"], "E": ["board"], "N": ["board", "board"], "W": ["board"]},
                                  plinth=0.2, wall=2.3, eave=0.6, gable=0.4, rise=0.9, plinth_out=0.1))
town_part("Town_Gate", A.building(2.75, 1.55, {"S": ["door"], "E": ["board"], "N": ["door"], "W": ["board"]}, plinth=0.28, wall=2.85, eave=0.6, gable=0.5, rise=1.1, plinth_out=0.0))
for length in (4, 6, 9):
    town_part("Town_Wall_%d" % length, A.stone_wall(float(length), 1.75, 0.5, seg=6, rings=4))
town_part("Town_Wall_Low_6", A.stone_wall(6.0, 1.0, 0.5, seg=6, rings=4, both=True))
for name, h, broad in (("Town_Tree_Big", 13.0, True), ("Town_Tree", 9.0, False), ("Town_Tree_Wide", 8.0, True)):
    mb = A.MB()
    A.old_tree(mb, 0.0, 0.0, h, broad)
    town_part(name, mb)
mb = A.MB()
A.cyl(mb, (0, 0, -0.3), (0, 0, 8.2), 0.14, 0.09, "TimberDark", seg=10)
for z, half in ((7.75, 0.8), (7.15, 0.55)):
    A.beam(mb, (-half, 0, z), (half, 0, z), 0.09, 0.09, "TimberDark")
town_part("Town_Pole", mb)
# 수구(물이 담 밑으로 드나드는 문): X 로 2.8m, 돌기둥 둘에 돌 인방, 쇠살
mb = A.MB()
for x in (0.2, 2.6):
    A.box(mb, (x, 0, 0.6), (0.4, 0.62, 1.2), "Granite")
A.box(mb, (1.4, 0, 1.475), (2.8, 0.62, 0.55), "Granite")
A.box(mb, (1.4, 0, 1.8), (3.0, 0.8, 0.1), "RoofTile")
for k in range(7):
    A.cyl(mb, (0.55 + 0.283 * k, 0, 0.0), (0.55 + 0.283 * k, 0, 1.2), 0.022, 0.022, "Iron", seg=6)
town_part("Town_WaterGate", mb)

bpy.ops.object.select_all(action="DESELECT")
for o in done:
    o.select_set(True)
bpy.context.view_layer.objects.active = done[0]
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ROOT, "ArtSource", "BukchonDusk", "toys.blend"))
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "Toys.fbx"), use_selection=True, apply_scale_options="FBX_SCALE_ALL",
                         axis_forward="Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE", use_mesh_modifiers=True)
print("TOYS OK", [(o.name, len(o.data.polygons)) for o in done], sorted(mats))
