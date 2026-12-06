"""Assemble the three counter displays in Blender using swatches from the approved VARCO art."""
from math import cos, pi, radians, sin
from pathlib import Path

import bpy


SOURCE = Path(__file__).resolve().parent
RESOURCES = SOURCE.parents[2] / 'Assets/BlurryMemory/BukchonDusk/Resources'


def fit_uv(mesh, tile):
    """Keep each UV within its swatch, away from neighbouring atlas texels."""
    uv = mesh.uv_layers.active.data
    for loop in uv:
        loop.uv.x = (tile % 4 + .015 + .97 * loop.uv.x) / 4
        loop.uv.y = (3 - tile // 4 + .015 + .97 * loop.uv.y) / 4


def attach(tile, smooth=False):
    obj = bpy.context.object
    obj.data.materials.append(surface)
    fit_uv(obj.data, tile)
    for face in obj.data.polygons:
        face.use_smooth = smooth
    return obj


def box(label, location, size, tile, radius=.013, yaw=0):
    bpy.ops.mesh.primitive_cube_add(size=1, location=location)
    obj = bpy.context.object
    obj.name = label
    obj.dimensions = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    bevel = obj.modifiers.new('Worn edges', 'BEVEL')
    bevel.width = radius
    bevel.segments = 3
    bpy.ops.object.modifier_apply(modifier=bevel.name)
    for face in obj.data.polygons:
        axis = max(range(3), key=lambda i: abs(face.normal[i]))
        left, up = [(1, 2), (0, 2), (0, 1)][axis]
        for index in face.loop_indices:
            pos = obj.data.vertices[obj.data.loops[index].vertex_index].co
            obj.data.uv_layers.active.data[index].uv = (pos[left] / size[left] + .5, pos[up] / size[up] + .5)
    obj.rotation_euler.z = radians(yaw)
    return attach(tile)


def roll(label, position, size, tile, yaw=0):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=32, ring_count=16, location=position)
    obj = attach(tile, smooth=True)
    obj.name = label
    obj.dimensions = size
    obj.rotation_euler.z = radians(yaw)
    return obj


def print_shop():
    for i, (x, width, tile, angle) in enumerate(((-.79, .38, 0, -8), (-.11, .43, 11, 6), (.70, .43, 2, -4))):
        for j in range(3 + i):
            box('Folded sheet' if i < 2 else 'Bound ledger', (x + (j % 2) * .013, 0, .012 + j * .025),
                (width - j * .013, .27 - j * .006, .025), tile, radius=.005, yaw=angle + j)
        if i == 2:
            box('Open type tray', (x - .07, 0, .125), (.46, .29, .047), 15, radius=.008, yaw=-7)


def tailor_shop():
    for x, cloth in ((-.76, (3, 5, 12)), (-.12, (12, 4)), (.70, (13, 3, 5))):
        for j, tile in enumerate(cloth):
            box('Folded wool', (x + j * .019, -.01, .031 + j * .055),
                (.39 - j * .022, .28 - j * .017, .063), tile, radius=.024, yaw=-9 + j * 7)
    roll('Linen bolt', (.14, .01, .091), (.15, .31, .15), 14, -13)
    roll('Indigo bolt', (.30, .035, .065), (.13, .25, .13), 3, 11)


def bakery():
    for tray, x in enumerate((-.89, -.18, .62)):
        width = .52 + .08 * (tray == 2)
        box('Baking tray', (x, 0, .023), (width, .32, .045), 6, radius=.021)
        box('Linen liner', (x, 0, .045), (width - .056, .276, .016), 14, radius=.007)
        for row in range(2):
            for col in range(3):
                height = .108 + .018 * ((row + col + tray) % 2)
                roll('Fresh loaf', (x + (col - 1) * .153 + row * .013, -.073 + row * .138, .05 + height / 2),
                     (.143, .122, height), 7 + (col + row + tray) % 3, (col - row) * 24 + 11 * tray)


def bakery_display():
    box('Shop counter base', (0, 0, .52), (1.85, .70, .88), 1, radius=.027)
    box('Foot rail', (0, 0, .066), (1.94, .75, .13), 1, radius=.013)
    box('Counter moulding', (0, 0, .97), (1.98, .77, .10), 1, radius=.019)
    for x in (-.88, .88):
        for y in (-.31, .31):
            box('Display mullion', (x, y, 1.34), (.055, .053, .76), 1, radius=.006)
    for h in (1.04, 1.35, 1.72):
        for side in (-1, 1):
            box('Display front rail', (0, side * .33, h), (1.82, .042, .049), 1, radius=.006)
            box('Display side rail', (side * .89, 0, h), (.044, .64, .049), 1, radius=.006)
    for h in (1.065, 1.376):
        box('Display shelf', (0, 0, h), (1.78, .64, .04), 1, radius=.009)
        for row in range(2):
            for i in range(7):
                x = (i - 3) * .232 + row * .021
                y = -.127 + row * .249
                height = .114 + .024 * ((row + i) % 2)
                roll('Window loaf', (x, y, h + .014 + height / 2), (.204, .174, height),
                     7 + (row + i) % 3, i * 19 - row * 31)


def bakery_hearth():
    box('Blackened firebox', (0,.08,1.15), (1.65,.12,1.58), 2)
    for x in (-.93,.93):
        box('Oven masonry pier', (x,0,1.15), (.44,.33,1.73), 10, radius=.019)
    box('Stone hearth', (0,-.014,.70), (2.40,.42,.25), 10, radius=.025)
    box('Mantel', (0,-.015,2.19), (2.45,.38,.19), 1, radius=.023)
    for i in range(13):
        a = pi * i / 12
        segment = box('Arch voussoir', (.79*cos(a),-.05,1.32+.68*sin(a)), (.19,.31,.22), 10, radius=.014)
        segment.rotation_euler.y = pi/2-a
    for x in (-.25,-.07,.12,.30):
        roll('Banked coals', (x,-.097,.86), (.25,.15,.095), 8, x*160)


bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version = 0
surface = bpy.data.materials.new('BukchonCounterSurfaces')
surface.use_nodes = True
nodes = surface.node_tree.nodes
image = nodes.new('ShaderNodeTexImage')
image.image = bpy.data.images.load(str(RESOURCES / 'BukchonCounterSurfaces.png'))
image.image.pack()
shader = nodes.get('Principled BSDF')
shader.inputs['Roughness'].default_value = .73
surface.node_tree.links.new(image.outputs['Color'], shader.inputs['Base Color'])

for name, assemble in (('PrintCounterGoods', print_shop), ('TailorCounterGoods', tailor_shop),
                       ('BakeryCounterGoods', bakery), ('BakeryDisplay', bakery_display), ('BakeryHearth', bakery_hearth)):
    before = set(bpy.data.objects)
    assemble()
    parts = [obj for obj in bpy.data.objects if obj not in before]
    bpy.ops.object.select_all(action='DESELECT')
    for part in parts:
        part.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    fixture = bpy.context.object
    fixture.name = 'Bukchon' + name
    bpy.context.scene.cursor.location = (0, 0, 0)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    bpy.ops.export_scene.fbx(filepath=str(RESOURCES / (fixture.name + '.fbx')), use_selection=True,
                             axis_forward='-Z', axis_up='Y', add_leaf_bones=False, bake_anim=False, path_mode='STRIP')

bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / 'BukchonCounterGoods.blend'))
