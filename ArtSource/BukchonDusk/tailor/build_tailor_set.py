"""Tailor shop set: the local TripoSR reconstructions cut, fitted, assembled and baked to one shared colour atlas.

Sources (all beside this file):
  TailorFront-Tripo.ply         reference 01 (storefront)        -> front wall: fixed frame, opening door leaf, glass
  TailorMirror-Tripo.ply        reference 04 (fitting corner)    -> three-panel fitting mirror
  TailorBoltShelf-Tripo.ply     VARCO-Shops.png (tailor's bolts) -> two low bolt counters, one tall wall shelf
  TailorCuttingTable-Tripo.ply  VARCO-Shops.png (tailor's table) -> cutting table, back counter
  BukchonNavyWoolBolt.fbx       Codex's TripoSR wool bolt        -> bolts lying on the tables
Nothing is drawn or modelled by hand: every surface is a reconstruction, only cut along straight planes, scaled to the
room, mirrored to give the wall its inside face, and closed where it was cut. Plain rectangles are added for glass.
The colour of each full reconstruction is baked onto its reduced copy, so reducing the triangles costs no colour.
Everything is built in house 2's own frame (x along the front, y into the house, z up; see build_alley.add_hanok)
and exported in the alley's world frame, so the FBX root sits at the scene origin.

  blender -b -P build_tailor_set.py [-- --preview]
"""
import json, math, sys
from math import cos, sin, radians, atan2, pi
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

HERE = Path(__file__).resolve().parent
PROJECT = HERE.parents[2]
OUT = PROJECT / 'Assets/BlurryMemory/BukchonDusk/Tailor'
ATLAS = 1024                         # the reconstructions carry a colour every 2-3 cm: more pixels would hold nothing

# ---- house 2 in the alley (the same numbers as build_alley.py)
TH0, P1, RAD = radians(125), (3.1, 4.7), 12.0
CEN = (P1[0] - sin(TH0) * RAD, P1[1] + cos(TH0) * RAD)
HD, HL = 6.2, 8.5
R2 = (cos(radians(46)), sin(radians(46)))
FC = (CEN[0] + (RAD + 4.5) * R2[0], CEN[1] + (RAD + 4.5) * R2[1])
RZ = atan2(R2[1], R2[0]) - pi / 2
CENTRE = (FC[0] + R2[0] * HD / 2, FC[1] + R2[1] * HD / 2)
TO_WORLD = Matrix.Translation((CENTRE[0], CENTRE[1], 0)) @ Matrix.Rotation(RZ, 4, 'Z')
FLOOR, FRONT_Y = 0.45, -HD / 2
# front wall opening left by build_alley (bays 1-3 of the south face); the leaf fills the doorway the collision leaves
OPEN_X0, OPEN_X1, SILL, LINTEL = -2.025, 4.07, 0.57, 2.83
DOOR_X, LEAF_W = -HL / 2 + 2.5 * HL / 4, HL / 4 - 0.5
WALL_MID = FRONT_Y + 0.08            # middle of the posts' thickness
RELIEF = 0.085                       # how far the frame's relief reaches either side of that middle
TABLE = dict(x=-1.60, y=-1.20, width=2.00, depth=0.85, height=0.70)     # build_alley's collision box is the same


def tripo(name):
    """A reconstruction in its piece frame: width along x, its front toward -y, up z."""
    bpy.ops.wm.ply_import(filepath=str(HERE / f'{name}-Tripo.ply'))
    ob = bpy.context.selected_objects[0]
    ob.name = name
    for v in ob.data.vertices:
        x, y, z = v.co
        v.co = (y, -x, z)
    ob.data.update()
    return ob


def bounds(ob):
    lo = Vector((1e9,) * 3); hi = Vector((-1e9,) * 3)
    for v in ob.data.vertices:
        lo = Vector(map(min, lo, v.co)); hi = Vector(map(max, hi, v.co))
    return lo, hi


def square_up(ob):
    """A piece photographed at an angle comes back turned: turn it until its footprint is the smallest rectangle."""
    pts = [(v.co.x, v.co.y) for v in ob.data.vertices][::7]
    best = (1e9, 0.0)
    for step in range(-60, 61):
        a = radians(step * 0.5); c, s = cos(a), sin(a)
        xs = [c * x - s * y for x, y in pts]; ys = [s * x + c * y for x, y in pts]
        best = min(best, ((max(xs) - min(xs)) * (max(ys) - min(ys)), a))
    ob.data.transform(Matrix.Rotation(best[1], 4, 'Z')); ob.data.update()
    return round(math.degrees(best[1]), 1)


def complete_far_side(ob):
    """Photographed from one side, a table comes back with its far side guessed and tapering away.
    The side with the straight edge is kept up to where the other gives out, and mirrored to make the whole top."""
    lo, hi = bounds(ob)
    near, far = [1e9] * 10, [-1e9] * 10
    for v in ob.data.vertices:
        if v.co.z > lo.z + 0.8 * (hi.z - lo.z):
            b = min(9, int(10 * (v.co.x - lo.x) / (hi.x - lo.x)))
            near[b] = min(near[b], v.co.y); far[b] = max(far[b], v.co.y)
    near, far = near[1:9], far[1:9]
    keep_near = max(near) - min(near) < max(far) - min(far)
    cut = min(far) if keep_near else max(near)
    bm = bmesh.new(); bm.from_mesh(ob.data)
    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, cut, 0), plane_no=(0, 1, 0),
                           dist=1e-5, clear_outer=keep_near, clear_inner=not keep_near)
    twin = bmesh.ops.duplicate(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:])
    for v in (g for g in twin['geom'] if isinstance(g, bmesh.types.BMVert)):
        v.co.y = 2 * cut - v.co.y
    bmesh.ops.reverse_faces(bm, faces=[g for g in twin['geom'] if isinstance(g, bmesh.types.BMFace)])
    bmesh.ops.remove_doubles(bm, verts=[v for v in bm.verts if abs(v.co.y - cut) < 1e-6], dist=1e-5)
    bm.to_mesh(ob.data); bm.free()
    ob.data.update()
    return dict(kept='near' if keep_near else 'far', ofDepth=round(abs(cut - (lo.y if keep_near else hi.y)) / (hi.y - lo.y), 2))


def reduced(ob, triangles):
    low = ob.copy(); low.data = ob.data.copy(); low.name = ob.name + ' reduced'
    bpy.context.scene.collection.objects.link(low)
    n = len(low.data.polygons)
    if n > triangles:
        m = low.modifiers.new('silhouette', 'DECIMATE')
        m.ratio = triangles / n
        bpy.context.view_layer.objects.active = low
        bpy.ops.object.modifier_apply(modifier=m.name)
    return low


def fit(ob, width, depth, height, flat_top=False):
    """Scale the piece's box to these metres: centred in x and y, foot at z = 0."""
    lo, hi = bounds(ob)
    for v in ob.data.vertices:
        v.co = ((v.co.x - (lo.x + hi.x) / 2) * width / (hi.x - lo.x),
                (v.co.y - (lo.y + hi.y) / 2) * depth / (hi.y - lo.y),
                (v.co.z - lo.z) * height / (hi.z - lo.z))
    ob.data.update()
    if flat_top:        # what things are laid on is level: the upward faces of the top quarter go to the top
        up = set()
        for p in ob.data.polygons:
            if p.normal.z > 0.55 and p.center.z > height * 0.74:
                up.update(p.vertices)
        for i in up:
            ob.data.vertices[i].co.z = height
        ob.data.update()


def copy_of(master, name):
    ob = master.copy()
    ob.data = master.data.copy()
    ob.name = name
    bpy.context.scene.collection.objects.link(ob)
    return ob


def stand(ob, yaw_degrees, at):
    """Turn the piece about the vertical (its front starts toward -y) and put its foot at a place in the house."""
    ob.data.transform(Matrix.Translation(at) @ Matrix.Rotation(radians(yaw_degrees), 4, 'Z'))
    ob.data.update()


def set_material(ob, material, slots=1):
    """Fill the slots without clearing them: clearing would also forget which faces are the door leaf."""
    held = ob.data.materials
    for i in range(slots):
        if i < len(held): held[i] = material
        else: held.append(material)


def unwrap_into(ob, u0, v0, u1, v1):
    """Unwrap one piece into its own rectangle of the shared atlas."""
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=radians(66), island_margin=0.008)
    bpy.ops.object.mode_set(mode='OBJECT')
    for loop in ob.data.uv_layers.active.data:
        loop.uv = (u0 + (u1 - u0) * (0.006 + 0.988 * loop.uv.x), v0 + (v1 - v0) * (0.006 + 0.988 * loop.uv.y))


def bake_colour(full, low, image, reach):
    """The full reconstruction's vertex colour, seen from the reduced copy's surface, into the atlas."""
    paint = bpy.data.materials.new('colour of ' + full.name); paint.use_nodes = True
    nodes, links = paint.node_tree.nodes, paint.node_tree.links
    nodes.clear()
    source = nodes.new('ShaderNodeVertexColor'); source.layer_name = next(iter(full.data.color_attributes)).name
    emit = nodes.new('ShaderNodeEmission'); out = nodes.new('ShaderNodeOutputMaterial')
    links.new(source.outputs['Color'], emit.inputs['Color']); links.new(emit.outputs[0], out.inputs[0])
    set_material(full, paint)
    target = bpy.data.materials.new('atlas for ' + low.name); target.use_nodes = True
    tex = target.node_tree.nodes.new('ShaderNodeTexImage'); tex.image = image; target.node_tree.nodes.active = tex
    set_material(low, target, max(1, len(low.data.materials)))
    bpy.ops.object.select_all(action='DESELECT')
    full.select_set(True); low.select_set(True); bpy.context.view_layer.objects.active = low
    bpy.ops.object.bake(type='EMIT', use_selected_to_active=True, cage_extrusion=reach, max_ray_distance=reach * 2.5,
                        margin=6, use_clear=False)
    bpy.data.objects.remove(full)


# ============================================================================ the storefront
def storefront(image):
    cuts = json.loads((HERE / 'front-openings.json').read_text())
    full = tripo('TailorFront')
    lo, hi = bounds(full)
    # only the face that was photographed: the first 0.15 of the reconstruction's depth
    bm = bmesh.new(); bm.from_mesh(full.data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.y > lo.y + 0.15], context='VERTS')
    bm.to_mesh(full.data); bm.free()

    leaf_u0, leaf_u1, leaf_v0, _ = cuts['doorLeaf']        # all fractions of the photographed front
    door_x0, door_x1 = DOOR_X - LEAF_W / 2, DOOR_X + LEAF_W / 2

    def x_of(u):        # the leaf fills the doorway; the show windows take up the rest of the opening
        if u < leaf_u0: return OPEN_X0 + (door_x0 - OPEN_X0) * u / leaf_u0
        if u > leaf_u1: return door_x1 + (OPEN_X1 - door_x1) * (u - leaf_u1) / (1 - leaf_u1)
        return door_x0 + LEAF_W * (u - leaf_u0) / (leaf_u1 - leaf_u0)

    def z_of(v):
        return LINTEL - (LINTEL - SILL) * v

    for v in full.data.vertices:
        u = (v.co.x - lo.x) / (hi.x - lo.x); t = (hi.z - v.co.z) / (hi.z - lo.z)
        v.co = (x_of(u), WALL_MID - RELIEF + RELIEF * 0.92 * min(1.0, (v.co.y - lo.y) / 0.15), z_of(t))
    full.data.update()
    front = reduced(full, 5200)
    front.name = 'TailorFrontFrame'

    openings = {}
    for name, (u0, u1, v0, v1) in cuts['openings'].items():
        openings[name] = (x_of(u0), x_of(u1), z_of(v1), z_of(v0))
    leaf_top = z_of(leaf_v0)

    bm = bmesh.new(); bm.from_mesh(front.data)
    xs = sorted({x for o in openings.values() for x in o[:2]} | {door_x0, door_x1})
    zs = sorted({z for o in openings.values() for z in o[2:]} | {leaf_top})
    for x in xs:
        bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(x, 0, 0), plane_no=(1, 0, 0), dist=1e-5)
    for z in zs:
        bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, z), plane_no=(0, 0, 1), dist=1e-5)

    def inside(c, o):
        return o[0] < c.x < o[1] and o[2] < c.z < o[3]

    bmesh.ops.delete(bm, geom=[f for f in bm.faces if any(inside(f.calc_center_median(), o) for o in openings.values())],
                     context='FACES')

    def is_leaf(c):
        return door_x0 < c.x < door_x1 and c.z < leaf_top

    # the leaf comes free of the frame along its three edges
    border = [e for e in bm.edges if len(e.link_faces) == 2 and
              is_leaf(e.link_faces[0].calc_center_median()) != is_leaf(e.link_faces[1].calc_center_median())]
    bmesh.ops.split_edges(bm, edges=border)
    # every cut or open edge is closed back to the middle of the wall
    grown = bmesh.ops.extrude_edge_only(bm, edges=[e for e in bm.edges if len(e.link_faces) == 1])
    for v in (g for g in grown['geom'] if isinstance(g, bmesh.types.BMVert)):
        v.co.y = WALL_MID
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.to_mesh(front.data); bm.free()
    front.data.update()

    unwrap_into(front, 0.0, 0.5, 1.0, 1.0)
    bake_colour(full, front, image, 0.03)

    # the same again, mirrored, is the face of the wall seen from the room (it shares the street face's pixels)
    bm = bmesh.new(); bm.from_mesh(front.data)
    twin = bmesh.ops.duplicate(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:])
    for v in (g for g in twin['geom'] if isinstance(g, bmesh.types.BMVert)):
        v.co.y = 2 * WALL_MID - v.co.y
    bmesh.ops.reverse_faces(bm, faces=[g for g in twin['geom'] if isinstance(g, bmesh.types.BMFace)])
    bmesh.ops.remove_doubles(bm, verts=[v for v in bm.verts if abs(v.co.y - WALL_MID) < 1e-6], dist=1e-5)
    bm.faces.index_update()
    leaf_faces = [f.index for f in bm.faces if is_leaf(f.calc_center_median())]
    bm.to_mesh(front.data); bm.free()
    front.data.update()
    return front, leaf_faces, openings, (door_x0, door_x1, leaf_top)


def pane(verts, faces, x0, x1, z0, z1, y):
    n = len(verts)
    verts += [(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)]
    faces.append((n, n + 1, n + 2, n + 3))


def mesh_object(name, verts, faces, material):
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    me.materials.append(material)
    uv = me.uv_layers.new(name='UVMap')
    for poly in me.polygons:
        for k, li in enumerate(poly.loop_indices):
            uv.data[li].uv = ((0, 0), (1, 0), (1, 1), (0, 1))[k % 4]
    me.update()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


# ============================================================================ build
def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version = 0
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.render.engine = 'CYCLES'; scene.cycles.device = 'CPU'; scene.cycles.samples = 1
    report = {}

    image = bpy.data.images.new('BukchonTailorSetColor', ATLAS, ATLAS)
    image.generated_color = (0.10, 0.065, 0.045, 1)        # where a cut was closed: the dark of old wood in shadow

    # ---- each reconstruction reduced, unwrapped into its own part of the one atlas, and given its colour back
    front, leaf_faces, openings, (door_x0, door_x1, leaf_top) = storefront(image)
    masters = {}
    for name, triangles, rect in (('TailorMirror', 4000, (0.0, 0.0, 0.5, 0.5)),
                                  ('TailorBoltShelf', 1800, (0.5, 0.0, 0.76, 0.5)),
                                  ('TailorCuttingTable', 1500, (0.76, 0.0, 1.0, 0.5))):
        full = tripo(name)
        report[name + ' turned'] = square_up(full)
        low = reduced(full, triangles)
        unwrap_into(low, *rect)
        bake_colour(full, low, image, 0.02)
        if name == 'TailorCuttingTable': report['table completed'] = complete_far_side(low)
        masters[name] = low
    OUT.mkdir(parents=True, exist_ok=True)
    image.filepath_raw = str(OUT / 'BukchonTailorSetColor.png'); image.file_format = 'PNG'
    image.save()

    wood = bpy.data.materials.new('BukchonTailorSet'); wood.use_nodes = True
    bsdf = wood.node_tree.nodes['Principled BSDF']
    tex = wood.node_tree.nodes.new('ShaderNodeTexImage'); tex.image = image
    wood.node_tree.links.new(tex.outputs['Color'], bsdf.inputs['Base Color'])
    bsdf.inputs['Roughness'].default_value = 0.86
    glass = bpy.data.materials.new('BukchonTailorGlass'); glass.use_nodes = True
    gb = glass.node_tree.nodes['Principled BSDF']
    gb.inputs['Base Color'].default_value = (0.42, 0.50, 0.50, 1); gb.inputs['Roughness'].default_value = 0.08
    gb.inputs['Alpha'].default_value = 0.16
    for ob in [front] + list(masters.values()):
        set_material(ob, wood, max(1, len(ob.data.materials)))

    # ---- the wall: frame and leaf apart, glass in every opening
    leaf_set = set(leaf_faces)
    bm = bmesh.new(); bm.from_mesh(front.data)
    parted = bmesh.ops.split(bm, geom=[f for f in bm.faces if f.index in leaf_set])
    leaf_bm = bmesh.new()
    leaf_mesh = front.data.copy()
    bmesh.ops.delete(bm, geom=[g for g in parted['geom'] if isinstance(g, bmesh.types.BMFace)], context='FACES')
    bm.to_mesh(front.data); bm.free()
    leaf_bm.from_mesh(leaf_mesh)
    leaf_bm.faces.ensure_lookup_table()
    bmesh.ops.delete(leaf_bm, geom=[f for f in leaf_bm.faces if f.index not in leaf_set], context='FACES')
    leaf_bm.to_mesh(leaf_mesh); leaf_bm.free()
    leaf = bpy.data.objects.new('TailorDoorLeaf', leaf_mesh)
    scene.collection.objects.link(leaf)
    gv, gf, dv, df = [], [], [], []
    for name, (x0, x1, z0, z1) in openings.items():
        target = (dv, df) if name == 'door' else (gv, gf)
        pane(*target, x0 - .012, x1 + .012, z0 - .012, z1 + .012, WALL_MID)
    report['doorLeaf'] = dict(width=round(door_x1 - door_x0, 3), height=round(leaf_top - SILL, 3),
                              hingeLocal=[round(door_x1, 3), round(WALL_MID, 3), SILL])
    report['showWindows'] = {k: [round(c, 3) for c in v] for k, v in openings.items()}

    # ---- furniture: (reconstruction, name, width, depth, height, flat top, yaw, place in the house)
    pieces, mirror_glass = [], None
    T = TABLE
    for source, name, w, d, h, flat, yaw, at in (
        ('TailorBoltShelf', 'TailorBoltCounterL', 2.30, 0.68, 0.78, True, 90, (-3.63, 0.12, FLOOR)),
        ('TailorBoltShelf', 'TailorBoltCounterR', 2.30, 0.68, 0.78, True, -90, (3.63, 0.12, FLOOR)),
        ('TailorBoltShelf', 'TailorBoltShelfTall', 1.70, 0.42, 1.05, False, -90, (3.93, -2.00, FLOOR)),
        ('TailorBoltShelf', 'TailorBoltShelfTallUpper', 1.70, 0.42, 1.05, False, -90, (3.93, -2.00, FLOOR + 1.05)),
        ('TailorCuttingTable', 'TailorBackCounter', 2.80, 0.68, 0.78, True, 0, (0.0, 0.96, FLOOR)),
        ('TailorCuttingTable', 'TailorCuttingTable', T['width'], T['depth'], T['height'], True, 180, (T['x'], T['y'], FLOOR)),
        ('TailorMirror', 'TailorFittingMirror', 1.60, 0.55, 2.00, False, 90, (-3.84, -2.05, FLOOR)),
    ):
        ob = copy_of(masters[source], name)
        fit(ob, w, d, h, flat)
        if source == 'TailorMirror':        # a pane over the middle glass, just proud of the reconstruction
            lo, hi = bounds(ob)
            hit, where, _, _ = ob.ray_cast(Vector((0.11 * w, lo.y - 1, 0.55 * h)), Vector((0, 1, 0)))
            mv, mf = [], []
            pane(mv, mf, -0.02 * w, 0.27 * w, 0.24 * h, 0.83 * h, (where.y if hit else lo.y) - 0.006)
            mirror_glass = mesh_object('TailorMirrorGlass', mv, mf, glass)
            stand(mirror_glass, yaw, at)
        stand(ob, yaw, at)
        lo, hi = bounds(ob)
        report[name] = dict(min=[round(c, 3) for c in lo], max=[round(c, 3) for c in hi], triangles=len(ob.data.polygons))
        pieces.append(ob)
    # the reduced reconstructions, with their places in the atlas, for whatever else is built from the same wood
    # (tram/build_tram_interior.py makes the car's benches and boards from them, so it needs no texture of its own)
    bpy.data.libraries.write(str(HERE / 'TailorTripoPieces.blend'), set(masters.values()), fake_user=True)
    for master in masters.values():
        bpy.data.objects.remove(master)

    # ---- Codex's wool bolt, lying on the tables between the places things are picked up from
    bpy.ops.import_scene.fbx(filepath=str(HERE / 'BukchonNavyWoolBolt.fbx'))
    bolt = next(o for o in bpy.context.selected_objects if o.type == 'MESH')
    bpy.ops.object.select_all(action='DESELECT'); bolt.select_set(True); bpy.context.view_layer.objects.active = bolt
    bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM')
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    lo, hi = bounds(bolt)
    size = hi - lo
    report['boltSource'] = dict(size=[round(c, 3) for c in size], triangles=len(bolt.data.polygons))
    thin = bolt.modifiers.new('a roll needs few faces', 'DECIMATE')        # twelve of them lie about the shop
    thin.ratio = 320 / max(320, len(bolt.data.polygons))
    bpy.ops.object.modifier_apply(modifier=thin.name)
    long_axis = max(range(3), key=lambda i: size[i])
    if long_axis == 2: bolt.data.transform(Matrix.Rotation(radians(90), 4, 'Y'))     # stood on end: lay it down along x
    elif long_axis == 1: bolt.data.transform(Matrix.Rotation(radians(90), 4, 'Z'))
    bolt.data.update()
    lo, hi = bounds(bolt)
    bolt.data.transform(Matrix.Translation((-(lo.x + hi.x) / 2, -(lo.y + hi.y) / 2, -lo.z))); bolt.data.update()
    lo, hi = bounds(bolt)
    keep = 0.62 / (hi.x - lo.x)                 # a bolt as long as a counter is deep
    thick = (hi.z - lo.z) * keep
    top, low_top = FLOOR + 0.78, FLOOR + T['height']
    lays = [  # x, y, the surface it lies on, yaw
        (T['x'] + .62, T['y'] - .10, low_top, 78), (T['x'] + .76, T['y'] - .06, low_top, 84),
        (T['x'] + .69, T['y'] - .08, low_top + thick * 0.90, 81),
        (-0.42, 0.96, top, 90), (0.43, 0.96, top, 90), (0.56, 0.96, top, 90), (0.495, 0.96, top + thick * 0.90, 90),
        (-3.63, -0.31, top, 0), (-3.63, 0.55, top, 0), (3.63, 0.55, top, 0), (3.63, 0.43, top, 0), (3.63, -0.31, top, 0),
    ]
    bolts = []
    for i, (x, y, z, yaw) in enumerate(lays):
        b = copy_of(bolt, f'bolt {i}')
        b.data.transform(Matrix.Translation((x, y, z)) @ Matrix.Rotation(radians(yaw), 4, 'Z') @ Matrix.Scale(keep, 4))
        bolts.append(b)
    bpy.data.objects.remove(bolt)
    bpy.ops.object.select_all(action='DESELECT')
    for b in bolts: b.select_set(True)
    bpy.context.view_layer.objects.active = bolts[0]
    bpy.ops.object.join()
    bolts = bpy.context.view_layer.objects.active
    bolts.name = 'TailorWoolBolts'
    bolts.data.materials[0].name = 'BukchonNavyWoolBolt'
    report['bolts'] = dict(count=len(lays), length=0.62, thickness=round(thick, 3), triangles=len(bolts.data.polygons))

    # ---- one mesh for all that stands still, the leaf on its hinge, the glass apart
    bpy.ops.object.select_all(action='DESELECT')
    for ob in pieces + [front]: ob.select_set(True)
    bpy.context.view_layer.objects.active = front
    bpy.ops.object.join()
    fixed = bpy.context.view_layer.objects.active
    fixed.name = 'TailorSet'
    fixed_glass = mesh_object('TailorGlass', gv, gf, glass)
    bpy.ops.object.select_all(action='DESELECT'); fixed_glass.select_set(True); mirror_glass.select_set(True)
    bpy.context.view_layer.objects.active = fixed_glass
    bpy.ops.object.join()
    door_glass = mesh_object('TailorDoorGlass', dv, df, glass)
    hinge = Vector((door_x1, WALL_MID, SILL))
    for ob in (leaf, door_glass):
        ob.data.transform(Matrix.Translation(-hinge)); ob.data.update()
    for ob in (fixed, fixed_glass, bolts):
        ob.data.transform(TO_WORLD); ob.data.update()
    leaf.matrix_world = TO_WORLD @ Matrix.Translation(hinge)
    door_glass.parent = leaf
    for ob in (fixed, leaf, bolts):
        while len(ob.data.materials) > 1: ob.data.materials.pop()
        for p in ob.data.polygons:
            p.use_smooth = True; p.material_index = 0
    report['hingeWorldBlender'] = [round(c, 4) for c in (TO_WORLD @ hinge)]
    report['houseYawDegrees'] = round(math.degrees(RZ), 3)
    report['triangles'] = {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in (fixed, leaf, fixed_glass, door_glass, bolts)}
    report['atlas'] = ATLAS

    bpy.ops.wm.save_as_mainfile(filepath=str(HERE / 'BukchonTailorSet.blend'))
    bpy.ops.object.select_all(action='DESELECT')
    for ob in (fixed, leaf, door_glass, fixed_glass, bolts): ob.select_set(True)
    bpy.ops.export_scene.fbx(filepath=str(OUT / 'BukchonTailorSet.fbx'), use_selection=True, object_types={'MESH'},
                             apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True,
                             axis_forward='-Z', axis_up='Y', mesh_smooth_type='FACE', add_leaf_bones=False,
                             bake_anim=False, path_mode='STRIP')
    (HERE / 'tailor-set-report.json').write_text(json.dumps(report, indent=1))
    print('BUKCHON_TAILOR_SET_OK', json.dumps(report['triangles']))

    if '--preview' in sys.argv:
        scene.render.engine = 'BLENDER_WORKBENCH'
        scene.display.shading.light = 'FLAT'; scene.display.shading.color_type = 'TEXTURE'
        scene.render.resolution_x, scene.render.resolution_y = 1280, 720
        cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); scene.collection.objects.link(cam); scene.camera = cam
        cam.data.lens = 22
        for tag, eye, look in (('street', (1.0, -8.2, 1.7), (1.0, -3.1, 1.6)), ('table', (-0.2, -3.0, 2.3), (-1.8, -1.0, 0.9)),
                               ('counters', (2.2, -2.4, 2.3), (-1.2, 1.0, 0.9)), ('top', (0, -0.8, 9.5), (0, -0.75, 0))):
            e, l = TO_WORLD @ Vector(eye), TO_WORLD @ Vector(look)
            cam.location = e
            cam.rotation_euler = (l - e).to_track_quat('-Z', 'Y').to_euler()
            scene.render.filepath = str(HERE / f'preview-{tag}.png')
            bpy.ops.render.render(write_still=True)


if __name__ == '__main__':
    build()
