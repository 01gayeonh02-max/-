"""경성 전차(1930년대 단차) 한 량을 만든다. Blender headless:
  blender.exe --background --python build_tram.py
결과: Assets/BlurryMemory/BukchonDusk/Resources/DuskTram/Tram.fbx (+ ArtSource/BukchonDusk/tram.blend)
게임이 기대하는 크기(DuskTramRide): 폭 1.88, 길이 5.32, 바닥 0.72, 높이 2.95. 앞뒤는 Blender Y(유니티 Z), 가운데 통로는 비워 둔다(탄 사람이 x=0 에 선다).
창에는 모두 유리를 끼우고 벽·지붕·바닥에 빈틈이 없게 한다. 재질은 이름만 준다(색은 게임 쪽 DuskTramRide 가 입힌다)."""
import math
import os

import bpy
from mathutils import Vector

ROOT = r"C:\workspace\BlurryMemory"
OUT = os.path.join(ROOT, "Assets", "BlurryMemory", "BukchonDusk", "Resources", "DuskTram")
os.makedirs(OUT, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
W, L = 0.94, 2.66          # 반폭, 반길이
FLOOR, SILL, HEAD, EAVE = 0.72, 1.56, 2.44, 2.62
RAIL, RAIL_Z = 0.62, 2.52     # 손잡이 봉: 의자 앞 위쪽, 천장 가까이(가운데 선 사람의 눈과 어깨 뒤 카메라를 가리지 않게)
SALOON = 1.92              # 객실 끝(그 밖은 운전대가 있는 승강대)
T = 0.05                   # 벽 두께

mats = {}


def mat(name):
    if name not in mats:
        mats[name] = bpy.data.materials.new(name)
    return mats[name]


parts = []


def box(name, material, x0, x1, y0, y1, z0, z1, bevel=0.0):
    bpy.ops.mesh.primitive_cube_add(size=1, location=((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2))
    o = bpy.context.active_object
    o.name = name
    o.scale = (abs(x1 - x0), abs(y1 - y0), abs(z1 - z0))
    bpy.ops.object.transform_apply(scale=True)
    if bevel > 0:
        m = o.modifiers.new("b", "BEVEL")
        m.width = bevel
        m.segments = 2
        bpy.ops.object.modifier_apply(modifier="b")
    o.data.materials.append(mat(material))
    parts.append(o)
    return o


def cyl(name, material, centre, radius, depth, axis="X", verts=20):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=depth, location=centre)
    o = bpy.context.active_object
    o.name = name
    if axis == "X":
        o.rotation_euler = (0, math.radians(90), 0)
    elif axis == "Y":
        o.rotation_euler = (math.radians(90), 0, 0)
    bpy.ops.object.transform_apply(rotation=True)
    bpy.ops.object.shade_smooth()
    o.data.materials.append(mat(material))
    parts.append(o)
    return o


def rod(name, material, a, b, radius, verts=10):
    a, b = Vector(a), Vector(b)
    d = b - a
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=d.length, location=(a + b) / 2)
    o = bpy.context.active_object
    o.name = name
    o.rotation_euler = d.to_track_quat("Z", "Y").to_euler()
    bpy.ops.object.transform_apply(rotation=True)
    bpy.ops.object.shade_smooth()
    o.data.materials.append(mat(material))
    parts.append(o)
    return o


def ball(name, material, centre, radius):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=14, ring_count=8, radius=radius, location=centre)
    o = bpy.context.active_object
    o.name = name
    bpy.ops.object.shade_smooth()
    o.data.materials.append(mat(material))
    parts.append(o)
    return o


def mirror_x(fn):
    for s in (-1, 1):
        fn(s)


def mirror_y(fn):
    for s in (-1, 1):
        fn(s)


# ------------------------------------------------------------------ 대차와 하부
box("Underframe", "TramMetal", -W + 0.06, W - 0.06, -L + 0.1, L - 0.1, 0.50, FLOOR - 0.05)
box("Sill L", "TramMetal", -W, -W + 0.07, -L + 0.04, L - 0.04, 0.60, FLOOR)
box("Sill R", "TramMetal", W - 0.07, W, -L + 0.04, L - 0.04, 0.60, FLOOR)
for y in (-0.92, 0.92):
    cyl("Axle", "TramMetal", (0, y, 0.34), 0.05, 1.5)
    for x in (-0.62, 0.62):
        cyl("Wheel", "TramMetal", (x, y, 0.34), 0.34, 0.11, verts=28)
        cyl("Wheel flange", "TramMetal", (x * 0.94, y, 0.34), 0.38, 0.025, verts=28)
        cyl("Hub", "TramBrass", (x * 1.1, y, 0.34), 0.09, 0.05)
        box("Axle box", "TramMetal", x * 1.08 - 0.07, x * 1.08 + 0.07, y - 0.12, y + 0.12, 0.26, 0.46, 0.01)
for x in (-0.70, 0.70):
    box("Truck frame", "TramMetal", x - 0.035, x + 0.035, -1.42, 1.42, 0.40, 0.52, 0.008)
    for k in range(4):      # 판스프링
        box("Leaf spring", "TramMetal", x - 0.03, x + 0.03, -0.42 + 0.05 * k, 0.42 - 0.05 * k, 0.52 + 0.022 * k, 0.54 + 0.022 * k)
box("Motor", "TramMetal", -0.34, 0.34, -0.55, 0.55, 0.20, 0.50, 0.03)
box("Resistor box", "TramMetal", -0.5, 0.5, 1.25, 1.75, 0.34, 0.52, 0.02)
box("Air tank", "TramMetal", -0.5, 0.5, -1.75, -1.25, 0.34, 0.52, 0.02)


def end_under(s):
    box("Bumper", "TramMetal", -W + 0.05, W - 0.05, s * (L - 0.02), s * (L + 0.07), 0.56, 0.70, 0.02)
    box("Coupler", "TramMetal", -0.07, 0.07, s * (L + 0.05), s * (L + 0.2), 0.52, 0.62, 0.01)
    for k in range(7):      # 구조망(사람 받이)
        x = -0.72 + 0.24 * k
        rod("Lifeguard", "TramWood", (x, s * (L - 0.25), 0.5), (x, s * (L + 0.1), 0.16), 0.018, 6)
    box("Lifeguard rail", "TramWood", -0.78, 0.78, s * (L + 0.08), s * (L + 0.12), 0.14, 0.19)
    for x in (-1, 1):
        box("Step", "TramMetal", x * (W - 0.02), x * (W + 0.2), s * 2.02, s * 2.56, 0.36, 0.40, 0.006)
        box("Step hanger", "TramMetal", x * (W + 0.17), x * (W + 0.2), s * 2.02, s * 2.06, 0.40, 0.62)
        box("Step hanger", "TramMetal", x * (W + 0.17), x * (W + 0.2), s * 2.52, s * 2.56, 0.40, 0.62)


mirror_y(end_under)

# ------------------------------------------------------------------ 바닥과 벽
box("Floor", "TramFloor", -W + 0.01, W - 0.01, -L + 0.01, L - 0.01, FLOOR - 0.05, FLOOR)
for k in range(12):         # 마루 널 사이 골
    x = -0.82 + 0.15 * k
    box("Floor seam", "TramMetal", x - 0.004, x + 0.004, -L + 0.06, L - 0.06, FLOOR - 0.001, FLOOR + 0.003)

WINDOWS = [(-SALOON + 0.768 * k, -SALOON + 0.768 * (k + 1)) for k in range(5)]


def side(s):
    x_out, x_in = s * W, s * (W - T)
    lo, hi = min(x_out, x_in), max(x_out, x_in)
    box("Side panel", "TramBody", lo, hi, -L, L, FLOOR, SILL, 0.004)
    box("Side lining", "TramWood", s * (W - T - 0.012), s * (W - T), -L + T, L - T, FLOOR, SILL)
    box("Rub rail", "TramCream", s * (W - 0.01), s * (W + 0.025), -L, L, 1.02, 1.08, 0.006)
    box("Belt rail", "TramCream", s * (W - 0.01), s * (W + 0.03), -L, L, SILL - 0.02, SILL + 0.06, 0.006)
    box("Letterboard", "TramCream", lo, hi, -L, L, HEAD, EAVE, 0.004)
    # 기둥과 유리: 객실 창 다섯, 승강대 옆 창 하나씩
    spans = WINDOWS + [(-L + 0.07, -SALOON - 0.04), (SALOON + 0.04, L - 0.07)]
    edges = sorted({round(v, 4) for a, b in spans for v in (a, b)})
    for y in edges:
        wide = 0.05 if abs(abs(y) - SALOON) > 0.2 else 0.035
        box("Pillar", "TramCream", lo, hi, y - wide, y + wide, SILL, HEAD, 0.004)
    for a, b in spans:
        box("Glass", "TramGlass", s * (W - 0.03), s * (W - 0.02), a, b, SILL, HEAD)
        box("Sash", "TramWood", s * (W - 0.04), s * (W - 0.01), a, b, 2.02, 2.05)          # 위아래 창 사이 살
        box("Sill board", "TramWood", s * (W - T - 0.05), s * (W - T + 0.01), a, b, SILL - 0.01, SILL + 0.02)
    # 승강대 문: 접이문 살(아래는 판, 위는 유리 그대로)
    for e in (-1, 1):
        for k in range(3):
            y = e * (SALOON + 0.2 + 0.19 * k)
            box("Door stile", "TramWood", s * (W - 0.005), s * (W + 0.012), y - 0.012, y + 0.012, FLOOR + 0.02, SILL - 0.04)
        rod("Grab handle", "TramBrass", (s * (W + 0.045), e * (SALOON - 0.02), 1.15), (s * (W + 0.045), e * (SALOON - 0.02), 2.0), 0.014)
        for z in (1.15, 2.0):
            rod("Grab stay", "TramBrass", (s * (W + 0.045), e * (SALOON - 0.02), z), (s * W, e * (SALOON - 0.02), z), 0.01, 6)


mirror_x(side)


def end(s):
    y_out, y_in = s * L, s * (L - T)
    lo, hi = min(y_out, y_in), max(y_out, y_in)
    box("Dash", "TramBody", -W, W, lo, hi, FLOOR, SILL, 0.004)
    box("Dash lining", "TramWood", -W + T, W - T, s * (L - T - 0.012), s * (L - T), FLOOR, SILL)
    box("Dash belt", "TramCream", -W, W, s * (L - 0.01), s * (L + 0.03), SILL - 0.02, SILL + 0.06, 0.006)
    box("End letterboard", "TramCream", -W, W, lo, hi, HEAD, EAVE, 0.004)
    for x in (-W + 0.05, -0.31, 0.31, W - 0.05):
        box("End pillar", "TramCream", x - 0.05, x + 0.05, lo, hi, SILL, HEAD, 0.004)
    for a, b in ((-W + 0.1, -0.36), (-0.26, 0.26), (0.36, W - 0.1)):
        box("End glass", "TramGlass", a, b, s * (L - 0.03), s * (L - 0.02), SILL, HEAD)
    # 행선판, 전조등, 번호판
    box("Destination box", "TramCream", -0.42, 0.42, s * (L - 0.02), s * (L + 0.06), HEAD + 0.02, EAVE + 0.1, 0.008)
    box("Destination plate", "TramPlate", -0.36, 0.36, s * (L + 0.055), s * (L + 0.066), HEAD + 0.05, EAVE + 0.07)
    cyl("Headlight", "TramBrass", (0, s * (L + 0.05), 1.16), 0.14, 0.12, axis="Y", verts=24)
    cyl("Headlight lens", "TramLamp", (0, s * (L + 0.112), 1.16), 0.115, 0.012, axis="Y", verts=24)
    box("Number plate", "TramPlate", -0.6, -0.36, s * (L + 0.002), s * (L + 0.012), 0.92, 1.08)
    box("Stripe", "TramCream", -W + 0.06, W - 0.06, s * (L + 0.001), s * (L + 0.008), 0.80, 0.84)
    # 운전대: 제어기와 제동 손잡이(통로 옆으로 비켜 둔다)
    box("Controller", "TramMetal", 0.36, 0.62, s * (L - 0.36), s * (L - 0.1), FLOOR, 1.62, 0.02)
    cyl("Controller top", "TramBrass", (0.49, s * (L - 0.23), 1.63), 0.12, 0.03, axis="Z")
    rod("Controller handle", "TramBrass", (0.49, s * (L - 0.23), 1.65), (0.36, s * (L - 0.33), 1.67), 0.014)
    ball("Controller knob", "TramWood", (0.36, s * (L - 0.33), 1.69), 0.03)
    rod("Brake staff", "TramMetal", (-0.5, s * (L - 0.2), FLOOR), (-0.5, s * (L - 0.2), 1.72), 0.018)
    bpy.ops.mesh.primitive_torus_add(major_radius=0.15, minor_radius=0.014, location=(-0.5, s * (L - 0.2), 1.72))
    o = bpy.context.active_object
    o.name = "Brake wheel"
    bpy.ops.object.shade_smooth()
    o.data.materials.append(mat("TramBrass"))
    parts.append(o)
    # 객실과 승강대 사이 칸막이(가운데는 통로)
    for x in (-1, 1):
        a, b = sorted((x * 0.42, x * (W - T)))
        box("Bulkhead", "TramWood", a, b, s * (SALOON - 0.02), s * (SALOON + 0.02), FLOOR, SILL)
        box("Bulkhead glass", "TramGlass", a, b, s * (SALOON - 0.005), s * (SALOON + 0.005), SILL, HEAD)
        box("Bulkhead post", "TramWood", x * 0.42 - 0.025, x * 0.42 + 0.025, s * (SALOON - 0.025), s * (SALOON + 0.025), FLOOR, EAVE)
    box("Bulkhead head", "TramWood", -W + T, W - T, s * (SALOON - 0.02), s * (SALOON + 0.02), HEAD, EAVE)


mirror_y(end)

# ------------------------------------------------------------------ 지붕(틈 없이 덮는다)
box("Ceiling", "TramCream", -W + 0.01, W - 0.01, -L + 0.01, L - 0.01, EAVE - 0.02, EAVE)
box("Roof eave", "TramRoof", -W - 0.07, W + 0.07, -L - 0.12, L + 0.12, EAVE, EAVE + 0.05, 0.015)
for k, (half, top) in enumerate(((0.9, 2.74), (0.78, 2.80), (0.62, 2.85), (0.42, 2.89))):     # 둥근 지붕을 층으로 쌓는다
    box("Roof arch", "TramRoof", -half, half, -L - 0.08 + 0.05 * k, L + 0.08 - 0.05 * k, EAVE + 0.04, top, 0.02)
for k in range(9):          # 지붕 살
    y = -2.4 + 0.6 * k
    box("Roof rib", "TramRoof", -0.5, 0.5, y - 0.015, y + 0.015, 2.885, 2.90)
box("Trolley board", "TramWood", -0.2, 0.2, -1.1, 1.1, 2.89, 2.93, 0.006)
box("Trolley base", "TramMetal", -0.13, 0.13, -0.2, 0.2, 2.93, 3.02, 0.01)
rod("Trolley pole", "TramMetal", (0, 0, 3.0), (0, -2.35, 4.05), 0.022)
rod("Trolley spring", "TramMetal", (0, 0.16, 2.98), (0, -0.5, 3.24), 0.03)
cyl("Trolley wheel", "TramBrass", (0, -2.37, 4.07), 0.05, 0.03)
for s in (-1, 1):           # 지붕 물받이와 환기구
    box("Gutter", "TramMetal", s * (W + 0.05), s * (W + 0.09), -L - 0.1, L + 0.1, EAVE + 0.0, EAVE + 0.03)
    for k in range(4):
        y = -1.5 + 1.0 * k
        box("Vent", "TramMetal", s * 0.66 - 0.06, s * 0.66 + 0.06, y - 0.16, y + 0.16, 2.78, 2.84, 0.01)

# ------------------------------------------------------------------ 객실 안


def bench(s):
    x_wall, x_front = s * (W - T - 0.012), s * (W - T - 0.40)
    a, b = sorted((x_wall, x_front))
    box("Bench box", "TramWood", a + (0.04 if s > 0 else 0), b - (0.04 if s < 0 else 0), -SALOON + 0.06, SALOON - 0.06, FLOOR, 1.10)
    for k in range(5):      # 앉는 살
        x = x_front + s * (0.035 + 0.075 * k)
        box("Seat slat", "TramSeat", x - 0.03, x + 0.03, -SALOON + 0.05, SALOON - 0.05, 1.10, 1.135, 0.006)
    for k in range(4):      # 등받이 살
        z = 1.20 + 0.085 * k
        box("Back slat", "TramSeat", s * (W - T - 0.05), s * (W - T - 0.02), -SALOON + 0.05, SALOON - 0.05, z, z + 0.065, 0.005)
    for y in (-SALOON + 0.05, 0.0, SALOON - 0.05):
        box("Bench end", "TramWood", a, b, y - 0.02, y + 0.02, FLOOR, 1.30, 0.006)
    # 손잡이 봉과 고리
    rod("Strap rail", "TramBrass", (s * RAIL, -SALOON + 0.05, RAIL_Z), (s * RAIL, SALOON - 0.05, RAIL_Z), 0.014)
    for k in range(4):
        y = -1.5 + 1.0 * k
        rod("Rail stay", "TramBrass", (s * RAIL, y + 0.5 if k < 3 else y - 0.5, RAIL_Z), (s * RAIL, y + 0.5 if k < 3 else y - 0.5, EAVE - 0.02), 0.009, 6)
    for y in (-1.2, -0.4, 0.4, 1.2):          # 사람이 서는 자리(0.8 간격) 사이에만 단다
        box("Strap", "TramSeat", s * RAIL - 0.012, s * RAIL + 0.012, y - 0.003, y + 0.003, 2.30, RAIL_Z)
        bpy.ops.mesh.primitive_torus_add(major_radius=0.05, minor_radius=0.009, major_segments=16, minor_segments=6,
                                         location=(s * RAIL, y, 2.25), rotation=(0, math.radians(90), 0))
        o = bpy.context.active_object
        o.name = "Strap ring"
        bpy.ops.object.shade_smooth()
        o.data.materials.append(mat("TramCream"))
        parts.append(o)


mirror_x(bench)
for y in (-1.3, 0.0, 1.3, -2.3, 2.3):      # 천장 등
    cyl("Lamp base", "TramBrass", (0, y, EAVE - 0.035), 0.07, 0.03, axis="Z")
    ball("Lamp", "TramLamp", (0, y, EAVE - 0.09), 0.065)
for s in (-1, 1):           # 광고판 자리(창 위 안쪽)
    box("Advert rail", "TramWood", s * (W - T - 0.02), s * (W - T), -SALOON + 0.1, SALOON - 0.1, HEAD + 0.02, EAVE - 0.03)
    for k in range(4):
        y = -1.44 + 0.96 * k
        box("Advert card", "TramPlate" if k % 2 else "TramCream", s * (W - T - 0.026), s * (W - T - 0.02), y - 0.36, y + 0.36, HEAD + 0.04, EAVE - 0.05)

# ------------------------------------------------------------------ 하나로 합쳐 내보낸다
bpy.ops.object.select_all(action="DESELECT")
for o in parts:
    o.select_set(True)
bpy.context.view_layer.objects.active = parts[0]
bpy.ops.object.join()
tram = bpy.context.active_object
tram.name = "Tram"
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.mesh.normals_make_consistent(inside=False)
bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.02)
bpy.ops.object.mode_set(mode="OBJECT")
m = tram.modifiers.new("edge", "EDGE_SPLIT")
m.split_angle = math.radians(40)
bpy.ops.object.modifier_apply(modifier="edge")
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ROOT, "ArtSource", "BukchonDusk", "tram.blend"))
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "Tram.fbx"), use_selection=True, apply_scale_options="FBX_SCALE_ALL",
                         axis_forward="Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="FACE", use_mesh_modifiers=True)
size = tram.dimensions
print("TRAM OK", len(tram.data.polygons), "faces", [round(v, 3) for v in size], sorted(mats))

# 확인용 그림 두 장(밖, 안)
try:
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "MATERIAL"
    colours = {"TramBody": (0.10, 0.27, 0.19), "TramCream": (0.86, 0.80, 0.63), "TramRoof": (0.30, 0.31, 0.32), "TramWood": (0.36, 0.22, 0.12),
               "TramSeat": (0.50, 0.32, 0.17), "TramFloor": (0.30, 0.20, 0.13), "TramMetal": (0.10, 0.10, 0.11), "TramBrass": (0.72, 0.55, 0.22),
               "TramGlass": (0.6, 0.75, 0.8), "TramLamp": (1.0, 0.85, 0.5), "TramPlate": (0.08, 0.09, 0.12)}
    for name, c in colours.items():
        if name in mats:
            mats[name].diffuse_color = (*c, 0.25 if name == "TramGlass" else 1.0)
    cam_data = bpy.data.cameras.new("cam")
    cam = bpy.data.objects.new("cam", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.resolution_x, scene.render.resolution_y = 1100, 700
    shots = {"tram-outside.png": ((5.2, -6.0, 2.6), (0, 0, 1.6), 50), "tram-inside.png": ((0.0, -2.2, 2.15), (0.1, 2.6, 1.7), 18)}
    for name, (eye, look, lens) in shots.items():
        cam.location = eye
        cam.rotation_euler = (Vector(look) - Vector(eye)).to_track_quat("-Z", "Y").to_euler()
        cam_data.lens = lens
        cam_data.clip_start = 0.05
        scene.render.filepath = os.path.join(ROOT, "Docs", "show", name)
        bpy.ops.render.render(write_still=True)
    print("SHOTS OK")
except Exception as error:  # noqa: BLE001
    print("SHOTS FAILED", error)
