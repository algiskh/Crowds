# Blender 5.2 headless: build low-poly bald zombie (T-pose), export GLB + FBX, render preview.
# Reference: front.png / three_quarter.png — bald zombie, tattered grey tee, ripped blue jeans, dark sneakers.
import bpy
import math
import os

# wipe default scene (factory cube/light/camera must not leak into export)
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)

OUT_DIR = os.path.dirname(os.path.abspath(__file__))

# ---------------------------------------------------------------- materials
def mat(name, color, emission=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.diffuse_color = color
    bsdf = m.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = color
    bsdf.inputs["Roughness"].default_value = 0.85
    if emission:
        bsdf.inputs["Emission Color"].default_value = emission[0]
        bsdf.inputs["Emission Strength"].default_value = emission[1]
    return m

SKIN  = mat("Skin_Zombie", (0.55, 0.63, 0.47, 1.0))                    # pale sickly green
SKIN2 = mat("Skin_Dark",    (0.42, 0.49, 0.36, 1.0))                    # ears / nose shading
SHIRT = mat("Shirt_Grey",   (0.52, 0.52, 0.54, 1.0))                    # grey tee
JEANS = mat("Jeans_Blue",   (0.16, 0.30, 0.48, 1.0))                    # blue denim
SHOE  = mat("Shoe_Dark",    (0.16, 0.13, 0.11, 1.0))                    # dark canvas
SOLE  = mat("Sole",         (0.75, 0.73, 0.68, 1.0))                    # rubber sole
EYE   = mat("Eye_Glow",     (0.95, 0.75, 0.10, 1.0), ((1.0, 0.75, 0.05, 1.0), 3.0))
MOUTH = mat("Mouth_Dark",   (0.10, 0.05, 0.05, 1.0))

# ---------------------------------------------------------------- helpers
def finish(obj, material):
    obj.data.materials.append(material)
    for p in obj.data.polygons:
        p.use_smooth = True
    return obj

def sphere(name, loc, scale, material, seg=12, rings=8):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=rings, location=loc)
    o = bpy.context.active_object
    o.name = name
    o.scale = scale
    finish(o, material)
    return o

def cone(name, loc, r1, r2, depth, material, rot=(0, 0, 0), seg=12):
    bpy.ops.mesh.primitive_cone_add(vertices=seg, radius1=r1, radius2=r2,
                                   depth=depth, location=loc, rotation=rot)
    o = bpy.context.active_object
    o.name = name
    finish(o, material)
    return o

def box(name, loc, dims, material, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rot)
    o = bpy.context.active_object
    o.name = name
    o.dimensions = dims
    finish(o, material)
    for p in o.data.polygons:
        p.use_smooth = False
    return o

parts = []

# ---------------------------------------------------------------- legs (jeans)
for sx in (-1, 1):
    x = 0.105 * sx
    # baggy thigh + slimmer shin (tapered tubes, slight zombie bow)
    parts.append(cone(f"Thigh_{sx}", (x, 0.0, 0.76), 0.120, 0.098, 0.46, JEANS,
                      rot=(math.radians(2 * sx), 0, 0)))
    parts.append(cone(f"Shin_{sx}", (x, 0.006, 0.36), 0.098, 0.070, 0.42, JEANS,
                      rot=(math.radians(-2 * sx), 0, 0)))
    # knee
    parts.append(sphere(f"Knee_{sx}", (x, 0.003, 0.56), (0.10, 0.10, 0.09), JEANS, seg=10, rings=7))
    # tattered cuff
    parts.append(cone(f"Cuff_{sx}", (x, 0.008, 0.135), 0.075, 0.078, 0.10, JEANS))

# ---------------------------------------------------------------- shoes
for sx in (-1, 1):
    x = 0.108 * sx
    parts.append(box(f"Shoe_{sx}", (x, 0.035, 0.055), (0.13, 0.29, 0.11), SHOE))
    parts.append(box(f"Sole_{sx}", (x, 0.045, 0.014), (0.135, 0.30, 0.028), SOLE))
    parts.append(box(f"ToeCap_{sx}", (x, 0.155, 0.05), (0.125, 0.09, 0.085), SOLE))

# ---------------------------------------------------------------- torso (grey tee)
parts.append(cone("Torso", (0, 0, 1.24), 0.175, 0.205, 0.50, SHIRT))       # waist -> chest
parts.append(sphere("Chest", (0, 0, 1.42), (0.215, 0.16, 0.14), SHIRT))     # chest/shoulder mass
parts.append(sphere("Belly", (0, 0.005, 1.05), (0.185, 0.155, 0.13), SHIRT))
# tattered hem (slightly wider, ragged look via low ring)
parts.append(cone("Hem", (0, 0, 1.005), 0.185, 0.178, 0.07, SHIRT, seg=12))

# ---------------------------------------------------------------- arms (T-pose)
for sx in (-1, 1):
    # sleeve (shirt) over upper arm
    parts.append(cone(f"Sleeve_{sx}", (0.265 * sx, 0, 1.42), 0.082, 0.070, 0.16,
                      SHIRT, rot=(0, math.radians(90), 0)))
    # upper arm skin
    parts.append(cone(f"UpperArm_{sx}", (0.38 * sx, 0, 1.42), 0.066, 0.056, 0.16,
                      SKIN, rot=(0, math.radians(90), 0)))
    # elbow
    parts.append(sphere(f"Elbow_{sx}", (0.47 * sx, 0, 1.42), (0.055, 0.055, 0.055), SKIN))
    # forearm
    parts.append(cone(f"Forearm_{sx}", (0.575 * sx, 0, 1.42), 0.054, 0.040, 0.19,
                      SKIN, rot=(0, math.radians(90), 0)))
    # wrist + palm (flat, fingers forward along X)
    parts.append(sphere(f"Wrist_{sx}", (0.675 * sx, 0, 1.42), (0.04, 0.038, 0.04), SKIN))
    parts.append(box(f"Palm_{sx}", (0.745 * sx, 0, 1.42), (0.13, 0.032, 0.095), SKIN))
    # fingers hint: tapered tip
    parts.append(cone(f"Fingers_{sx}", (0.845 * sx, 0, 1.415), 0.032, 0.024, 0.08,
                      SKIN, rot=(0, math.radians(90), 0), seg=8))
    # thumb
    parts.append(cone(f"Thumb_{sx}", (0.76 * sx, 0.035 * 1, 1.40), 0.018, 0.014, 0.05,
                      SKIN, rot=(math.radians(55), math.radians(90 * sx), 0), seg=8))

# ---------------------------------------------------------------- neck + head
parts.append(cone("Neck", (0, 0, 1.53), 0.055, 0.065, 0.10, SKIN))
# skull
parts.append(sphere("Skull", (0, 0, 1.665), (0.105, 0.115, 0.135), SKIN, seg=16, rings=12))
# gaunt jaw / chin
parts.append(sphere("Jaw", (0, 0.035, 1.585), (0.075, 0.085, 0.055), SKIN, seg=12, rings=8))
# cheekbones hint
parts.append(sphere("CheekL", (-0.055, 0.085, 1.645), (0.035, 0.030, 0.028), SKIN2, seg=8, rings=6))
parts.append(sphere("CheekR", (0.055, 0.085, 1.645), (0.035, 0.030, 0.028), SKIN2, seg=8, rings=6))
# nose (pointing +Y)
parts.append(cone("Nose", (0, 0.115, 1.665), 0.016, 0.0, 0.045, SKIN2,
                  rot=(math.radians(90), 0, 0), seg=8))
# ears
parts.append(sphere("EarL", (-0.104, 0.0, 1.665), (0.018, 0.028, 0.032), SKIN2, seg=8, rings=6))
parts.append(sphere("EarR", (0.104, 0.0, 1.665), (0.018, 0.028, 0.032), SKIN2, seg=8, rings=6))
# glowing sunken eyes
parts.append(sphere("EyeL", (-0.042, 0.098, 1.685), (0.020, 0.014, 0.018), EYE, seg=8, rings=6))
parts.append(sphere("EyeR", (0.042, 0.098, 1.685), (0.020, 0.014, 0.018), EYE, seg=8, rings=6))
# open dark mouth (zombie scream)
parts.append(sphere("Mouth", (0, 0.093, 1.605), (0.032, 0.016, 0.022), MOUTH, seg=8, rings=6))

# ---------------------------------------------------------------- join + stats
bpy.ops.object.select_all(action='DESELECT')
for p in parts:
    p.select_set(True)
bpy.context.view_layer.objects.active = parts[0]
bpy.ops.object.join()
zombie = bpy.context.active_object
zombie.name = "Zombie"

# apply transforms (clean export, origin at feet)
bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)

tris = sum(len(p.vertices) - 2 for p in zombie.data.polygons)
print(f"ZOMBIE_STATS polygons={len(zombie.data.polygons)} triangles={tris}")

# ---------------------------------------------------------------- export
bpy.ops.export_scene.gltf(
    filepath=os.path.join(OUT_DIR, "zombie.glb"),
    export_format='GLB',
    export_apply=True,
)
bpy.ops.export_scene.fbx(
    filepath=os.path.join(OUT_DIR, "zombie.fbx"),
    use_selection=False,
    apply_scale_options='FBX_SCALE_NONE',
    object_types={'MESH'},
)
print("ZOMBIE_EXPORT done")

# ---------------------------------------------------------------- preview render
# frame camera on the model
bpy.ops.object.camera_add(location=(2.4, 3.0, 1.7))
cam = bpy.context.active_object
bpy.context.scene.camera = cam
look = (0, 0, 0.95)
d = [look[i] - cam.location[i] for i in range(3)]
import mathutils
cam.rotation_euler = mathutils.Vector(d).to_track_quat('-Z', 'Y').to_euler()
bpy.ops.object.light_add(type='SUN', location=(0, 0, 3))
sun = bpy.context.active_object
sun.rotation_euler = (math.radians(50), math.radians(15), math.radians(30))
sun.data.energy = 3.0

sc = bpy.context.scene
sc.render.engine = 'BLENDER_WORKBENCH'
sc.display.shading.light = 'STUDIO'
sc.display.shading.color_type = 'MATERIAL'
sc.render.resolution_x = 640
sc.render.resolution_y = 640
sc.render.filepath = os.path.join(OUT_DIR, "zombie_preview.png")
bpy.ops.render.render(write_still=True)
print("ZOMBIE_PREVIEW done")
