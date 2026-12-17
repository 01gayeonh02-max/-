"""The inside of the tram car: a wooden bench along each side, the aisle between them, boards overhead and underfoot.

Nothing new is reconstructed or drawn for it. It is assembled from one of the tailor shop's local TripoSR pieces
(tailor/TailorTripoPieces.blend, written by tailor/build_tailor_set.py):
  TailorBoltShelf (its boarded top) -> the boards of the benches, of the ceiling and of the aisle floor
and it keeps their places in the tailor shop's colour atlas, so the car's inside shares that one texture and material.
The pieces are fitted to the car by measuring the car itself (BukchonVintageTram.blend): its floor, its ceiling and
its walls are found by casting rays inside the shell, and the boards are laid a centimetre off them.
The car's own mesh is not touched. Frame: x across the car, y along it, z up; origin on the rail under its middle.

  blender -b BukchonVintageTram.blend -P build_tram_interior.py [-- --preview]
"""
import json, sys
from math import radians
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

HERE = Path(__file__).resolve().parent
PROJECT = HERE.parents[2]
PIECES = HERE.parent / 'tailor' / 'TailorTripoPieces.blend'
OUT = PROJECT / 'Assets/BlurryMemory/BukchonDusk/Tailor'
AISLE_LIFT = 0.035      # the shell's floor is lumpy by 3 cm: the aisle boards lie just clear of it
SEAT_HEIGHT = 0.42      # the seat boxes of the shell are 26 cm high: the boards go over them at sitting height


def bounds(ob):
    lo = Vector((1e9,) * 3); hi = Vector((-1e9,) * 3)
    for v in ob.data.vertices:
        lo = Vector(map(min, lo, v.co)); hi = Vector(map(max, hi, v.co))
    return lo, hi


def copy_of(master, name):
    ob = master.copy(); ob.data = master.data.copy(); ob.name = name
    bpy.context.scene.collection.objects.link(ob)
    return ob


def fit(ob, width, depth, height, flat_top=False):
    lo, hi = bounds(ob)
    for v in ob.data.vertices:
        v.co = ((v.co.x - (lo.x + hi.x) / 2) * width / (hi.x - lo.x),
                (v.co.y - (lo.y + hi.y) / 2) * depth / (hi.y - lo.y),
                (v.co.z - lo.z) * height / max(1e-6, hi.z - lo.z))
    if flat_top:
        up = set()
        for p in ob.data.polygons:
            if p.normal.z > 0.55 and p.center.z > height * 0.74:
                up.update(p.vertices)
        for i in up:
            ob.data.vertices[i].co.z = height
    ob.data.update()


def boarded_top(shelf):
    """The level boarded top of the shelf piece, trimmed to a straight-edged rectangle and laid flat."""
    patch = copy_of(shelf, 'boards')
    lo, hi = bounds(patch)
    bm = bmesh.new(); bm.from_mesh(patch.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if not (f.normal.z > 0.9 and f.calc_center_median().z > hi.z - 0.1 * (hi.z - lo.z))],
                     context='FACES')
    xs = [v.co.x for v in bm.verts]; ys = [v.co.y for v in bm.verts]
    x0, x1, y0, y1 = min(xs), max(xs), min(ys), max(ys)
    inset = 0.09
    for co, no in (((x0 + (x1 - x0) * inset, 0, 0), (-1, 0, 0)), ((x1 - (x1 - x0) * inset, 0, 0), (1, 0, 0)),
                   ((0, y0 + (y1 - y0) * inset, 0), (0, -1, 0)), ((0, y1 - (y1 - y0) * inset, 0), (0, 1, 0))):
        bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=co, plane_no=no, dist=1e-6, clear_outer=True)
    bm.to_mesh(patch.data); bm.free()
    patch.data.update()
    lo, hi = bounds(patch)
    for v in patch.data.vertices:       # into a unit square: the boards run along x
        v.co = ((v.co.x - lo.x) / (hi.x - lo.x), (v.co.y - lo.y) / (hi.y - lo.y), 0)
    patch.data.update()
    return patch


def build():
    scene = bpy.context.scene
    car = max((o for o in bpy.data.objects if o.type == 'MESH'), key=lambda o: len(o.data.polygons))
    dg = bpy.context.evaluated_depsgraph_get()

    def cast(origin, direction):
        ok, where, *_ = scene.ray_cast(dg, Vector(origin), Vector(direction))
        return where if ok else None

    # ---- the room inside the shell
    lo, hi = bounds(car)
    stations = (-1.5, -0.7, 0, 0.7, 1.5)
    floor = max(cast((0, y, lo.z + (hi.z - lo.z) * 0.55), (0, 0, -1)).z for y in stations)
    ceiling = min(cast((0, y, floor + 1.0), (0, 0, 1)).z for y in stations)
    ends = [cast((x, 0, floor + 0.45), (0, s, 0)) for x in (-0.2, 0, 0.2) for s in (-1, 1)]
    back, front = max(e.y for e in ends if e.y < 0), min(e.y for e in ends if e.y > 0)
    # the shell already has a long low step down either side (the seat boxes, left bare): the benches go on them
    step_face = min(abs(cast((0, y, floor + 0.12), (s, 0, 0)).x) for y in stations for s in (-1, 1))
    wall = min(abs(cast((0, y, floor + 0.62), (s, 0, 0)).x) for y in stations for s in (-1, 1))
    step_top = max(cast((s * (step_face + wall) / 2, y, floor + 0.7), (0, 0, -1)).z for y in stations for s in (-1, 1))
    step_ends = [cast((s * (step_face + wall) / 2, 0, (floor + step_top) / 2), (0, d, 0)) for s in (-1, 1) for d in (-1, 1)]
    step_back = max((e.y for e in step_ends if e is not None and e.y < 0), default=back)
    step_front = min((e.y for e in step_ends if e is not None and e.y > 0), default=front)
    upper = min(abs(cast((0, y, ceiling - 0.2), (s, 0, 0)).x) for y in stations for s in (-1, 1))
    room = dict(floor=round(floor, 3), ceiling=round(ceiling, 3), back=round(back, 3), front=round(front, 3),
                seatBoxFace=round(step_face, 3), seatBoxTop=round(step_top, 3), seatBoxEnds=[round(step_back, 3), round(step_front, 3)],
                wall=round(wall, 3), wallUnderCeiling=round(upper, 3), aisle=round(2 * step_face, 3))

    with bpy.data.libraries.load(str(PIECES), link=False) as (there, here):
        here.objects = [n for n in there.objects if n.startswith(('TailorCuttingTable', 'TailorBoltShelf'))]
    table = next(o for o in here.objects if o.name.startswith('TailorCuttingTable'))
    shelf = next(o for o in here.objects if o.name.startswith('TailorBoltShelf'))
    material = shelf.data.materials[0]
    patch = boarded_top(shelf)
    made, wrong = [], 0

    def boards(place, faces):
        """One length of boards; place(u along the boards, v across them) -> a point; faces: the way they must look."""
        nonlocal wrong
        tile = copy_of(patch, 'boards')
        for v in tile.data.vertices:
            v.co = place(v.co.x, v.co.y)
        tile.data.update()
        if sum(p.normal.dot(faces) * p.area for p in tile.data.polygons) < 0:
            bm = bmesh.new(); bm.from_mesh(tile.data)
            bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
            bm.to_mesh(tile.data); bm.free()
            tile.data.update()
        wrong += sum(1 for p in tile.data.polygons if p.normal.dot(faces) < 0)
        made.append(tile)

    # ---- benches: the seat boxes boarded over, top, front and ends, at sitting height; two lengths a side
    y_mid = (step_back + step_front) / 2
    length = (step_front - step_back) / 2
    seat = floor + SEAT_HEIGHT
    face = step_face - 0.012
    for side in (-1, 1):
        for half in (0, 1):
            y_from = step_back + half * length
            boards(lambda u, v, s=side, y=y_from: (s * (face + v * (wall - face)), y + u * length, seat), Vector((0, 0, 1)))
            boards(lambda u, v, s=side, y=y_from: (s * face, y + u * length, floor + v * (seat - floor)), Vector((-side, 0, 0)))
        for y, out in ((step_back, -1), (step_front, 1)):
            boards(lambda u, v, s=side, y=y: (s * (face + u * (wall - face)), y, floor + v * (seat - floor)), Vector((0, out, 0)))
    # ---- boards overhead, two across and four lengths along the car, following the roof; one row down the aisle
    y0, y1 = back + 0.02, front - 0.02
    step = (y1 - y0) / 4
    half = upper - 0.012
    for j in range(4):
        for i in range(2):
            def overhead(u, v, i=i, j=j):
                x, y = -half + (i + (v if i == 0 else 1 - v)) * half, y0 + (j + u) * step
                hit = cast((x, y, floor + 1.0), (0, 0, 1))
                return (x, y, (hit.z if hit is not None and hit.z < ceiling + 0.25 else ceiling) - 0.014)
            boards(overhead, Vector((0, 0, -1)))
        boards(lambda u, v, j=j: (-step_face + 0.006 + v * 2 * (step_face - 0.006), y0 + (j + u) * step, floor + AISLE_LIFT), Vector((0, 0, 1)))
    bpy.ops.object.select_all(action='DESELECT')
    for ob in made: ob.select_set(True)
    bpy.context.view_layer.objects.active = made[0]
    bpy.ops.object.join()
    inside = bpy.context.view_layer.objects.active
    inside.name = 'BukchonTramInterior'
    while len(inside.data.materials) > 1: inside.data.materials.pop()
    inside.data.materials[0] = material
    material.name = 'BukchonTailorSet'
    for p in inside.data.polygons:
        p.use_smooth = True; p.material_index = 0
    for ob in (patch, table, shelf):
        bpy.data.objects.remove(ob)
    lo, hi = bounds(inside)
    room.update(triangles=sum(len(p.vertices) - 2 for p in inside.data.polygons), benchLength=round(length, 3), benchSeat=round(seat, 3), benchDepth=round(wall - face, 3),
                min=[round(c, 3) for c in lo], max=[round(c, 3) for c in hi], boardsFacingWrongWay=wrong)

    bpy.ops.object.select_all(action='DESELECT'); inside.select_set(True); bpy.context.view_layer.objects.active = inside
    OUT.mkdir(parents=True, exist_ok=True)
    bpy.ops.export_scene.fbx(filepath=str(OUT / 'BukchonTramInterior.fbx'), use_selection=True, object_types={'MESH'},
                             axis_forward='-Z', axis_up='Y', mesh_smooth_type='FACE', add_leaf_bones=False,
                             bake_anim=False, path_mode='STRIP')
    (HERE / 'tram-interior-report.json').write_text(json.dumps(room, indent=1))
    print('BUKCHON_TRAM_INTERIOR_OK', json.dumps(room))

    if '--preview' in sys.argv:
        image = bpy.data.images.load(str(OUT / 'BukchonTailorSetColor.png'))
        for node in material.node_tree.nodes:
            if node.type == 'TEX_IMAGE': node.image = image
        scene.render.engine = 'BLENDER_WORKBENCH'
        scene.display.shading.light = 'FLAT'; scene.display.shading.color_type = 'TEXTURE'
        scene.render.resolution_x, scene.render.resolution_y = 1152, 648
        cam = bpy.data.objects.new('look', bpy.data.cameras.new('look')); scene.collection.objects.link(cam); scene.camera = cam
        cam.data.lens = 14; cam.data.clip_start = 0.02
        for tag, eye, look in (('along', (0, back + 0.35, floor + 1.55), (0, front, floor + 0.9)),
                               ('up', (0.1, back + 0.6, floor + 1.2), (0, 0.5, ceiling)),
                               ('bench', (-0.25, -1.9, floor + 1.5), (0.7, 0.2, floor + 0.3))):
            cam.location = eye
            cam.rotation_euler = (Vector(look) - Vector(eye)).to_track_quat('-Z', 'Y').to_euler()
            scene.render.filepath = str(HERE / f'preview-interior-{tag}.png')
            bpy.ops.render.render(write_still=True)
    # the editable file holds the inside alone; the car stays in its own file
    bpy.data.objects.remove(car)
    for ob in [o for o in bpy.data.objects if o is not inside]:
        bpy.data.objects.remove(ob)
    bpy.ops.outliner.orphans_purge(do_local_ids=True, do_linked_ids=True, do_recursive=True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(HERE / 'BukchonTramInterior.blend'))


if __name__ == '__main__':
    build()
