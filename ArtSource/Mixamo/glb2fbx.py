# Blender (4.5+, checked on 5.2) batch script: unrigged GLB -> FBX ready for Mixamo auto-rigging. Skill: /glb-to-fbx.
# Usage: blender -b --factory-startup --python glb2fbx.py -- <src.glb> <dst.fbx> <preview.png> [flip]
#            [color=<tex>] [normal=<tex>] [smooth=<deg>] [join]
# smooth= is for a GLB without normals (comes in faceted): smooth shading, edges sharper than <deg> stay hard.
# join includes all clothing and accessories in one mesh for Mixamo.
# color= / normal= replace the GLB's base colour / normal map (a reskin of the same mesh).
# "flip" turns the result 180 deg when the facing auto-detection is fooled (cap brim, backpack); check the previews.
# Rotates the model so it faces -Y (Mixamo front), scales it to 1.8 m, feet at origin,
# embeds textures in the FBX and renders front/side previews.
import bpy, sys, math, mathutils

args = sys.argv[sys.argv.index("--") + 1:]
src, dst, png = args[:3]
flip = "flip" in args[3:]
override = dict(a.split("=", 1) for a in args[3:] if "=" in a)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src, merge_vertices=True)
meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
join = "join" in args[3:]
mesh = max(meshes, key=lambda o: len(o.data.vertices)) if join else meshes[0]
bpy.context.view_layer.objects.active = mesh
for o in bpy.context.scene.objects:
    o.select_set(o == mesh or (join and o.type == 'MESH'))
bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM')
if join:
    for obj in meshes:
        layers = obj.data.uv_layers
        if not layers:
            continue
        layers[0].name = "UVMap"
        # Mixamo reads the first UV set. Keep detail colours on their own faces.
        for index, material in enumerate(obj.data.materials):
            shader = next((node for node in material.node_tree.nodes if node.type == 'BSDF_PRINCIPLED'), None)
            if not shader or not shader.inputs['Base Color'].is_linked:
                continue
            tex = shader.inputs['Base Color'].links[0].from_node
            if tex.type != 'TEX_IMAGE' or not tex.inputs['Vector'].is_linked:
                continue
            mapping = tex.inputs['Vector'].links[0].from_node
            if mapping.type != 'UVMAP' or mapping.uv_map == layers[0].name:
                continue
            detail = layers[mapping.uv_map]
            for face in obj.data.polygons:
                if face.material_index == index:
                    for loop in face.loop_indices:
                        layers[0].data[loop].uv = detail.data[loop].uv
            material.node_tree.links.remove(tex.inputs['Vector'].links[0])
            # A normal map baked for the original layout would be misregistered.
            if shader.inputs['Normal'].is_linked:
                material.node_tree.links.remove(shader.inputs['Normal'].links[0])
        layers.active_index = 0
        layers[0].active_render = True
    bpy.ops.object.join()
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
for o in list(bpy.context.scene.objects):
    if o != mesh:
        bpy.data.objects.remove(o)

vs = [v.co.copy() for v in mesh.data.vertices]
ext = [max(v[i] for v in vs) - min(v[i] for v in vs) for i in range(3)]
print("EXTENTS", ext)
# Height = Z (glTF Y-up is imported as Z-up). Depth axis = the thinner horizontal one.
depth = 0 if ext[0] < ext[1] else 1
zmin = min(v.z for v in vs)
h = max(v.z for v in vs) - zmin


# Toes stick out forward of the ankle. Extents only: vertex density would bias a mean.
def extent(lo, hi):
    sl = [v[depth] for v in vs if zmin + lo * h <= v.z <= zmin + hi * h]
    return min(sl), max(sl)


foot, ankle = extent(0.0, 0.03), extent(0.07, 0.11)
score = (foot[1] - ankle[1]) - (ankle[0] - foot[0])
print("DEPTH AXIS", "XY"[depth], "foot", foot, "ankle", ankle, "score", score)
if abs(score) < 0.01 * h:
    print("WARNING: facing is uncertain, check the front preview (add 'flip' if it shows the back)")
facing = mathutils.Vector((0, 0, 0))
facing[depth] = 1 if score > 0 else -1
if flip:
    facing = -facing
print("FACING", tuple(facing))

ang = math.atan2(-facing.x, -facing.y)  # facing -> -Y
mesh.data.transform(mathutils.Matrix.Rotation(ang, 4, 'Z'))
vs = [v.co for v in mesh.data.vertices]
cx = (max(v.x for v in vs) + min(v.x for v in vs)) / 2
cy = (max(v.y for v in vs) + min(v.y for v in vs)) / 2
mesh.data.transform(mathutils.Matrix.Scale(1.8 / h, 4) @ mathutils.Matrix.Translation((-cx, -cy, -zmin)))
mesh.data.update()
mesh.name = mesh.data.name = bpy.path.display_name_from_filepath(dst)
for slot, socket in (("color", "Base Color"), ("normal", "Normal")):
    if slot not in override:
        continue
    hit = False
    for m in mesh.data.materials:
        for node in m.node_tree.nodes:
            if node.type != 'BSDF_PRINCIPLED' or not node.inputs[socket].is_linked:
                continue
            tex = node.inputs[socket].links[0].from_node
            if tex.type == 'NORMAL_MAP' and tex.inputs["Color"].is_linked:
                tex = tex.inputs["Color"].links[0].from_node
            if tex.type == 'TEX_IMAGE':
                space = tex.image.colorspace_settings.name
                tex.image = bpy.data.images.load(override[slot])
                tex.image.colorspace_settings.name = space
                hit = True
    if not hit:
        sys.exit(f"ERROR: no {slot} texture in the GLB to replace")
if "smooth" in override:
    bpy.context.view_layer.objects.active = mesh
    mesh.select_set(True)
    bpy.ops.object.shade_smooth_by_angle(angle=math.radians(float(override["smooth"])))
for m in mesh.data.materials:
    m.name = mesh.name + "_material"
print("TRIS", sum(len(p.vertices) - 2 for p in mesh.data.polygons), "VERTS", len(mesh.data.vertices))

bpy.ops.export_scene.fbx(filepath=dst, use_selection=True, apply_scale_options='FBX_SCALE_ALL',
                         path_mode='COPY', embed_textures=True, object_types={'MESH'},
                         mesh_smooth_type='FACE', add_leaf_bones=False)

cam_data = bpy.data.cameras.new("c")
cam_data.type = 'ORTHO'
cam_data.ortho_scale = 2.2
cam = bpy.data.objects.new("c", cam_data)
bpy.context.scene.collection.objects.link(cam)
sc = bpy.context.scene
sc.camera = cam
sc.render.engine = 'BLENDER_WORKBENCH'
sc.display.shading.color_type = 'TEXTURE'
sc.render.resolution_x = sc.render.resolution_y = 512
for name, loc, r in [("front", (0, -5, 0.9), (90, 0, 0)), ("side", (5, 0, 0.9), (90, 0, 90))]:
    cam.location = loc
    cam.rotation_euler = [math.radians(a) for a in r]
    sc.render.filepath = png.replace(".png", "_" + name + ".png")
    bpy.ops.render.render(write_still=True)
