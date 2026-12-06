"""Prepare the approved VARCO carriage for the scene's metre scale and URP."""
from pathlib import Path

import bpy
from mathutils import Vector


source = Path(__file__).resolve().parent
resources = source.parents[2] / 'Assets/BlurryMemory/BukchonDusk/Resources'
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.import_scene.gltf(filepath=str(source / 'VARCO-Vintage-Green-Tram.glb'))
tram = next(obj for obj in bpy.context.scene.objects if obj.type == 'MESH')
bpy.context.view_layer.objects.active = tram
tram.select_set(True)
bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
tram.name = 'BukchonVintageTram'
axes = (1.87, 5.30, 3.43)
for axis, metres in enumerate(axes):
    values = [vertex.co[axis] for vertex in tram.data.vertices]
    low, high = min(values), max(values)
    start = low if axis==2 else (low+high)/2
    for vertex in tram.data.vertices:
        vertex.co[axis] = (vertex.co[axis] - start)*metres/(high-low)
tram.location = Vector((0, 0, 0))
reduce = tram.modifiers.new('Unity silhouette', 'DECIMATE')
reduce.ratio = .086
reduce.use_collapse_triangulate = True
bpy.ops.object.modifier_apply(modifier=reduce.name)
material = tram.data.materials[0]
material.name = 'BukchonVintageTram'
shader = next(node for node in material.node_tree.nodes if node.type=='BSDF_PRINCIPLED')
color = shader.inputs['Base Color'].links[0].from_node.image
color.filepath_raw = str(resources / 'BukchonVintageTramColor.png')
color.save()
shader.inputs['Roughness'].default_value = .68
normal_socket = shader.inputs['Normal']
if normal_socket.is_linked:
    normal_node = normal_socket.links[0].from_node
    if normal_node.type=='NORMAL_MAP' and normal_node.inputs['Color'].is_linked:
        image = normal_node.inputs['Color'].links[0].from_node.image
        image.filepath_raw = str(resources / 'BukchonVintageTramNormal.png')
        image.save()
bpy.ops.wm.save_as_mainfile(filepath=str(source / 'BukchonVintageTram.blend'))
bpy.ops.export_scene.fbx(filepath=str(resources / 'BukchonVintageTram.fbx'), use_selection=True,
                         axis_forward='-Z',axis_up='Y',add_leaf_bones=False,bake_anim=False,path_mode='STRIP')
print('BUKCHON_TRAM_OK faces=',len(tram.data.polygons),'materials=',len(tram.data.materials),'dimensions=',tuple(tram.dimensions))
