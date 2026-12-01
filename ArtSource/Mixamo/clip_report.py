# Blender batch: report per-frame lowest foot/toe bone height and loop seam jump of a Mixamo FBX take.
# Usage: blender -b --python clip_report.py -- <a.fbx> [<b.fbx> ...]
import bpy, sys

for path in sys.argv[sys.argv.index("--") + 1:]:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    arm = next(o for o in bpy.context.scene.objects if o.type == 'ARMATURE')
    act = arm.animation_data.action if arm.animation_data else None
    f0, f1 = (int(act.frame_range[0]), int(act.frame_range[1])) if act else (0, 0)
    sc = bpy.context.scene
    feet = [b for b in arm.pose.bones if "Foot" in b.name or "Toe" in b.name]
    hips = arm.pose.bones.get("mixamorig:Hips")
    lows, hip_z, poses = [], [], []
    for f in range(f0, f1 + 1):
        sc.frame_set(f)
        m = arm.matrix_world
        low = min(min((m @ b.head).z, (m @ b.tail).z) for b in feet)
        lows.append(low)
        hip_z.append((m @ hips.head).z)
        poses.append({b.name: (m @ b.head).copy() for b in arm.pose.bones})
    seam = max((poses[-1][n] - poses[0][n]).length for n in poses[0])
    step = max(max((poses[i + 1][n] - poses[i][n]).length for n in poses[0]) for i in range(len(poses) - 1))
    print(f"CLIP {path.split('/')[-1]} frames {f0}-{f1} fps {sc.render.fps} meshes {sum(o.type == 'MESH' for o in sc.objects)}")
    print(f"  lowest foot z: min {min(lows):.3f} max {max(lows):.3f} first {lows[0]:.3f} last {lows[-1]:.3f}")
    print(f"  hips z: min {min(hip_z):.3f} max {max(hip_z):.3f}")
    print(f"  loop seam max bone jump {seam:.3f} vs max per-frame step {step:.3f}")
    print("  lows:", " ".join(f"{v:.2f}" for v in lows[::3]))
