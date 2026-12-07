"""
Rig + animate the mutant tick (ArtSource/Models/mutant_tick_lowpoly.glb) in Blender, headless:

  blender -b -P ArtSource/Models/tick_rig.py -- <in.glb> <out_dir> [debug]

Output: <out_dir>/mutant_tick_rigged.blend, <out_dir>/mutant_tick_rigged.fbx (+ textures as PNG).
The model is turned to the usual Blender front (-Y forward, +Z up, feet on Z=0), which comes into Unity facing +Z.
Bones: Root ▸ Body ▸ { Abdomen, Head ▸ { Jaw_L, Jaw_R }, Leg_{L,R}{1..4}_Upper ▸ _Lower } (antennae ride on Head).
Feet are driven by IK targets (IK_<leg>, not exported); the FBX gets the baked result.
Clips: idle, move (in place), jump, fallen, parasite.
"""
import bpy, bmesh, sys, os, math
import numpy as np
from mathutils import Vector, Matrix, Quaternion

argv = sys.argv[sys.argv.index('--') + 1:]
SRC, OUT = argv[0], argv[1]
DEBUG = len(argv) > 2 and argv[2] == 'debug'
os.makedirs(OUT, exist_ok=True)
FPS = 30

# ---------------------------------------------------------------- import + clean
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=SRC)
mesh_obj = [o for o in bpy.data.objects if o.type == 'MESH'][0]
for o in list(bpy.data.objects):
    if o is not mesh_obj and o.type == 'EMPTY':
        bpy.data.objects.remove(o)
mesh_obj.parent = None
mesh_obj.name = 'TickMesh'
mesh_obj.data.name = 'TickMesh'

me = mesh_obj.data
bm = bmesh.new(); bm.from_mesh(me)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0005)
bm.to_mesh(me); bm.free()

# Source frame: +X head, +Y creature's left, +Z up, feet at z = -0.356.
FLOOR = min(v.co.z for v in me.vertices)

def P(x, y, z):
    """Source coordinates -> final (-Y forward, feet on 0)."""
    return Vector((y, -x, z - FLOOR))

# ---------------------------------------------------------------- analyse parts (source coords)
co = np.array([v.co[:] for v in me.vertices])
bm = bmesh.new(); bm.from_mesh(me); bm.verts.ensure_lookup_table()
comp = -np.ones(len(co), int); comps = []
for v in bm.verts:
    if comp[v.index] >= 0: continue
    stack = [v]; comp[v.index] = len(comps); members = []
    while stack:
        x = stack.pop(); members.append(x.index)
        for e in x.link_edges:
            y = e.other_vert(x)
            if comp[y.index] < 0:
                comp[y.index] = len(comps); stack.append(y)
    comps.append(members)
order = sorted(range(len(comps)), key=lambda i: -len(comps[i]))
main = order[0]
leg_comps = order[1:9]
small = order[9:]          # antennae / palps

legs = []   # dict(name, comp, hip, knee, tip, ring_knee, ring_hip)
for c in leg_comps:
    pts = co[comps[c]]
    knee = pts[pts[:, 2].argmax()]
    tip = pts[pts[:, 2].argmin()]
    ring = [v.index for v in bm.verts if comp[v.index] == main and np.linalg.norm(co[v.index] - knee) < 0.04]
    far = set()
    for i in ring:
        for e in bm.verts[i].link_edges:
            w = e.other_vert(bm.verts[i]).index
            if np.linalg.norm(co[w] - knee) > 0.08: far.add(w)
    hip = co[list(far)].mean(0)
    legs.append(dict(comp=c, knee=knee, tip=tip, hip=hip, ring_knee=ring, ring_hip=list(far)))
left = sorted([l for l in legs if l['knee'][1] > 0], key=lambda l: -l['knee'][0])
right = sorted([l for l in legs if l['knee'][1] < 0], key=lambda l: -l['knee'][0])
for side, ls in (('L', left), ('R', right)):
    for i, l in enumerate(ls):
        l['name'] = f'Leg_{side}{i + 1}'
        l['side'] = side
        l['index'] = i
bm.free()

# ---------------------------------------------------------------- transform mesh to final frame
mesh_obj.location = (0, 0, 0); mesh_obj.rotation_euler = (0, 0, 0); mesh_obj.scale = (1, 1, 1)
me.transform(Matrix.Translation((0, 0, -FLOOR)) @ Matrix.Rotation(-math.pi / 2, 4, 'Z'))
me.update()

# ---------------------------------------------------------------- armature
arm_data = bpy.data.armatures.new('TickRig')
arm = bpy.data.objects.new('TickRig', arm_data)
bpy.context.scene.collection.objects.link(arm)
bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode='EDIT')
eb = arm_data.edit_bones

def bone(name, head, tail, parent=None, deform=True, roll_up=Vector((0, 0, 1))):
    b = eb.new(name)
    b.head = head; b.tail = tail
    b.align_roll(roll_up)
    if parent: b.parent = eb[parent]
    b.use_deform = deform
    return b

bone('Root', Vector((0, 0, 0)), Vector((0, -0.25, 0)), roll_up=Vector((0, 0, 1)))
bone('Body', P(0.08, 0, -0.08), P(0.26, 0, -0.08), 'Root')
bone('Abdomen', P(0.02, 0, -0.02), P(-0.32, 0, 0.12), 'Body')
bone('Head', P(0.27, 0, -0.12), P(0.38, 0, -0.14), 'Body')
JAW = dict(x0=0.33, y=0.035, z0=-0.165, x1=0.36, y1=0.045, z1=-0.25)
bone('Jaw_L', P(JAW['x0'], JAW['y'], JAW['z0']), P(JAW['x1'], JAW['y1'], JAW['z1']), 'Head')
bone('Jaw_R', P(JAW['x0'], -JAW['y'], JAW['z0']), P(JAW['x1'], -JAW['y1'], JAW['z1']), 'Head')
for l in legs:
    hip, knee, tip = P(*l['hip']), P(*l['knee']), P(*l['tip'])
    l['P_hip'], l['P_knee'], l['P_tip'] = hip, knee, tip
    out = Vector((knee.x - hip.x, knee.y - hip.y, 0)).normalized()
    l['out'] = out
    l['tan'] = Vector((0, 0, 1)).cross(out).normalized()
    bone(l['name'] + '_Upper', hip, knee, 'Body', roll_up=Vector((0, 0, 1)))
    bone(l['name'] + '_Lower', knee, tip, l['name'] + '_Upper', roll_up=out)
    # IK target at the foot (child of Root, not exported) and a pole above-outside the knee
    bone('IK_' + l['name'], tip, tip + Vector((0, 0, 0.06)), 'Root', deform=False)
    bone('Pole_' + l['name'], knee + out * 0.15 + Vector((0, 0, 0.35)), knee + out * 0.15 + Vector((0, 0, 0.41)), 'Body', deform=False)
bpy.ops.object.mode_set(mode='OBJECT')

for l in legs:
    pb = arm.pose.bones[l['name'] + '_Lower']
    c = pb.constraints.new('IK')
    c.name = 'IK'
    c.target = arm; c.subtarget = 'IK_' + l['name']
    c.pole_target = arm; c.pole_subtarget = 'Pole_' + l['name']
    c.chain_count = 2
    c.use_tail = True
    l['ik'] = c

# Pole angle: pick the one that keeps the rest pose (knee where it is).
bpy.context.view_layer.update()
def knee_err():
    bpy.context.view_layer.update()
    err = 0
    for l in legs:
        k = arm.matrix_world @ arm.pose.bones[l['name'] + '_Lower'].head
        err += (k - l['P_knee']).length
    return err
for l in legs:
    best = None
    for a in range(-180, 180, 5):
        l['ik'].pole_angle = math.radians(a)
        bpy.context.view_layer.update()
        k = arm.pose.bones[l['name'] + '_Lower'].head
        e = (k - l['P_knee']).length
        if best is None or e < best[0]: best = (e, a)
    for a10 in range(best[1] * 10 - 50, best[1] * 10 + 50):
        l['ik'].pole_angle = math.radians(a10 / 10)
        bpy.context.view_layer.update()
        e = (arm.pose.bones[l['name'] + '_Lower'].head - l['P_knee']).length
        if e < best[0]: best = (e, a10 / 10)
    l['ik'].pole_angle = math.radians(best[1])
print('IK rest knee error (m):', round(knee_err(), 4))

# ---------------------------------------------------------------- weights
groups = {}
def vg(name):
    if name not in groups: groups[name] = mesh_obj.vertex_groups.new(name=name)
    return groups[name]

def smooth(e0, e1, x):
    t = min(1, max(0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)

def ell(p, c, r):
    return math.sqrt(sum(((p[i] - c[i]) / r[i]) ** 2 for i in range(3)))

weights = [dict() for _ in range(len(co))]
leg_by_comp = {l['comp']: l for l in legs}
special = {}
for l in legs:
    for i in l['ring_knee']: special[i] = (l, 1.0)
    for i in l['ring_hip']: special[i] = (l, 0.6)

jaw_count = 0
for i, p in enumerate(co):
    c = comp[i]
    w = weights[i]
    if c in leg_by_comp:
        w[leg_by_comp[c]['name'] + '_Lower'] = 1.0
        continue
    if c != main:
        w['Head'] = 1.0           # antennae / palps
        continue
    if i in special:
        l, s = special[i]
        w[l['name'] + '_Upper'] = s
        if s < 1: w['Body'] = 1 - s
        continue
    x, y, z = p
    head = smooth(0.255, 0.30, x) * (1 - smooth(-0.07, -0.035, z))
    # mandibles: lower side quarters of the face, fading into the head; the centre beak stays on the head
    jaw = smooth(0.29, 0.32, x) * smooth(-0.15, -0.185, z) * smooth(0.006, 0.022, abs(y)) * (1 - smooth(0.09, 0.11, abs(y)))
    ea = ell(p, (-0.19, 0, 0.09), (0.31, 0.345, 0.27))
    et = ell(p, (0.12, 0, -0.06), (0.20, 0.21, 0.16))
    ab = min(1, max(0, 0.5 + (et - ea) * 2.5)) * smooth(-0.21, -0.10, z)
    ab *= (1 - head)
    if jaw > 0:
        jaw_count += 1
        w['Jaw_L' if y > 0 else 'Jaw_R'] = jaw
        if jaw < 1: w['Head'] = 1 - jaw
        continue
    if head > 0: w['Head'] = head
    if ab > 0: w['Abdomen'] = ab
    rest = 1 - head - ab
    if rest > 1e-3: w['Body'] = rest
print('jaw verts', jaw_count)

for i, w in enumerate(weights):
    tot = sum(w.values())
    for n, v in w.items():
        vg(n).add([i], v / tot, 'REPLACE')

mesh_obj.parent = arm
mod = mesh_obj.modifiers.new('Armature', 'ARMATURE'); mod.object = arm

# ---------------------------------------------------------------- debug weight render
def debug_render(tag):
    import colorsys
    names = [g.name for g in mesh_obj.vertex_groups]
    col_attr = me.color_attributes.new('dbg', 'FLOAT_COLOR', 'POINT')
    for i in range(len(me.vertices)):
        best = max(me.vertices[i].groups, key=lambda g: g.weight)
        h = (hash(names[best.group]) % 997) / 997.0
        r, g, b = colorsys.hsv_to_rgb(h, 0.8, 0.95)
        col_attr.data[i].color = (r, g, b, 1)
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'; sc.display.shading.color_type = 'VERTEX'
    sc.render.resolution_x = sc.render.resolution_y = 700
    sc.world = bpy.data.worlds.new('w')
    cam = bpy.data.cameras.new('dbgcam'); co_ = bpy.data.objects.new('dbgcam', cam); sc.collection.objects.link(co_); sc.camera = co_
    cam.type = 'ORTHO'
    for n, (loc, rot, s) in {'top': ((0, 0, 3), (0, 0, 0), 1.1), 'side': ((3, 0, 0.35), (math.pi / 2, 0, math.pi / 2), 1.1),
                             'face': ((0, -3, 0.2), (math.pi / 2, 0, 0), 0.5), 'bottom': ((0, 0, -3), (math.pi, 0, 0), 1.1)}.items():
        co_.location = loc; co_.rotation_euler = rot; cam.ortho_scale = s
        sc.render.filepath = os.path.join(OUT, f'dbg_{tag}_{n}.png'); bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(co_)
    me.color_attributes.remove(me.color_attributes['dbg'])

if DEBUG:
    debug_render('w')

# ---------------------------------------------------------------- animation helpers
pb = arm.pose.bones
for b in pb:
    b.rotation_mode = 'QUATERNION'
REST = {b.name: arm.data.bones[b.name].matrix_local.to_3x3() for b in pb}

def q_arm(axis, angle):
    return Quaternion(Vector(axis).normalized(), angle)

def to_local(name, q):
    """Rotation given in armature axes (about the bone head) -> the bone's local rotation."""
    R = REST[name].to_quaternion()
    return R.inverted() @ q @ R

def loc_local(name, v):
    """Offset in armature axes -> pose location (bone local axes)."""
    return REST[name].inverted() @ Vector(v)

ALL_KEYED = [b.name for b in pb]

class Clip:
    def __init__(self, name, frames, loop):
        self.name, self.frames, self.loop = name, frames, loop
        self.act = bpy.data.actions.new(name)
        self.act.use_fake_user = True
        arm.animation_data_create()
        arm.animation_data.action = self.act

    def key(self, f, pose, ik=1.0):
        """pose: name -> dict(rot=Quaternion(arm axes), loc=Vector(arm axes), scale=float|Vector)"""
        for n in ALL_KEYED:
            b = pb[n]
            d = pose.get(n, {})
            b.rotation_quaternion = to_local(n, d.get('rot', Quaternion()))
            b.location = loc_local(n, d.get('loc', (0, 0, 0)))
            s = d.get('scale', 1.0)
            b.scale = (s, s, s) if isinstance(s, (int, float)) else s
            b.keyframe_insert('rotation_quaternion', frame=f)
            b.keyframe_insert('location', frame=f)
            b.keyframe_insert('scale', frame=f)
        for l in legs:
            l['ik'].influence = ik
            pb[l['name'] + '_Lower'].constraints['IK'].keyframe_insert('influence', frame=f)

    def finish(self):
        self.act.frame_range = (0, self.frames)
        self.act.use_frame_range = True
        try:
            self.act.use_cyclic = self.loop
        except AttributeError:
            pass

def merge(*poses):
    out = {}
    for p in poses:
        for n, d in p.items():
            o = out.setdefault(n, {})
            if 'rot' in d: o['rot'] = d['rot'] @ o.get('rot', Quaternion())
            if 'loc' in d: o['loc'] = Vector(o.get('loc', (0, 0, 0))) + Vector(d['loc'])
            if 'scale' in d: o['scale'] = d['scale']
    return out

FWD = Vector((0, -1, 0)); RIGHT = Vector((-1, 0, 0)); UP = Vector((0, 0, 1))

def jaws(open_):
    """open_ 0 = closed (rest), 1 = wide open, negative = clamped in."""
    a = math.radians(32) * open_
    gape = q_arm(RIGHT, 0.35 * a)
    return {'Jaw_L': {'rot': q_arm(FWD, a) @ gape}, 'Jaw_R': {'rot': q_arm(FWD, -a) @ gape}}

def foot(l, fwd=0.0, up=0.0, out=0.0):
    """Move a foot IK target in armature axes relative to its rest spot."""
    return {'IK_' + l['name']: {'loc': FWD * fwd + UP * up + l['out'] * out}}

def leg_fk(l, lift=0.0, swing=0.0, fold=0.0):
    """FK offsets (used with IK off): lift = knee up (rad), swing = toward the head (rad), fold = foot curled in (rad)."""
    t = l['tan']
    sgn = 1 if l['side'] == 'L' else -1
    up = q_arm(t, -lift) @ q_arm(UP, swing * -sgn)
    return {l['name'] + '_Upper': {'rot': up}, l['name'] + '_Lower': {'rot': q_arm(t, -fold)}}

def wave(f, n, cycles=1.0, phase=0.0):
    return math.sin(2 * math.pi * (cycles * f / n + phase))

GROUP_A = {'L1', 'R2', 'L3', 'R4'}

# ---------------------------------------------------------------- clips
def make_idle():
    n = 60; c = Clip('idle', n, True)
    for f in range(0, n + 1, 3):
        breath = wave(f, n)
        p = merge(
            {'Body': {'loc': UP * (-0.025 + 0.006 * breath)},
             'Abdomen': {'scale': 1.0 + 0.035 * (0.5 + 0.5 * breath), 'rot': q_arm(RIGHT, math.radians(1.5) * breath)},
             'Head': {'rot': q_arm(UP, math.radians(6) * wave(f, n, 1, 0.25)) @ q_arm(RIGHT, math.radians(3) * wave(f, n, 2))}},
            jaws(0.12 + 0.12 * max(0, wave(f, n, 2))),
        )
        # a front leg tap
        tap = max(0.0, wave(f, n, 1, 0.1))
        p = merge(p, foot(left[0], fwd=0.02 * tap, up=0.035 * tap))
        c.key(f, p)
    c.finish(); return c

def make_move():
    n = 16; c = Clip('move', n, True)
    stride = 0.09; lift = 0.06
    for f in range(0, n + 1):
        ph = f / n
        p = {}
        for l in legs:
            tag = l['side'] + str(l['index'] + 1)
            lp = (ph + (0.0 if tag in GROUP_A else 0.5)) % 1.0
            if lp < 0.5:      # stance: slides back
                s = lp / 0.5; fwd = stride * (1 - 2 * s); up = 0.0
            else:              # swing: lifts, comes forward
                s = (lp - 0.5) / 0.5; fwd = stride * (-1 + 2 * (s * s * (3 - 2 * s))); up = lift * math.sin(math.pi * s)
            p = merge(p, foot(l, fwd=fwd, up=up))
        bob = math.cos(4 * math.pi * ph)
        p = merge(p,
                  {'Body': {'loc': UP * (-0.015 + 0.01 * bob), 'rot': q_arm(UP, math.radians(4) * math.sin(2 * math.pi * ph)) @ q_arm(FWD, math.radians(2.5) * math.sin(2 * math.pi * ph))},
                   'Abdomen': {'rot': q_arm(UP, -math.radians(5) * math.sin(2 * math.pi * ph - 0.6)) @ q_arm(RIGHT, math.radians(2) * bob)},
                   'Head': {'rot': q_arm(UP, -math.radians(3) * math.sin(2 * math.pi * ph))}},
                  jaws(0.15 + 0.1 * math.sin(4 * math.pi * ph)))
        c.key(f, p)
    c.finish(); return c

def make_jump():
    n = 30; c = Clip('jump', n, False)
    keys = {  # frame: (body_down, root_up, tuck, abdomen_scale, body_pitch_deg, jaw)
        0: (0.0, 0.0, 0.0, 1.0, 0, 0.1),
        7: (0.055, 0.0, 0.0, 1.06, -3, 0.0),     # crouch, nose down
        10: (-0.03, 0.06, 0.0, 0.96, 10, 0.8),   # push off
        13: (-0.02, 0.22, 0.6, 0.98, 6, 1.0),
        17: (-0.02, 0.30, 1.0, 1.0, 0, 0.9),     # apex, legs tucked
        21: (-0.01, 0.20, 0.7, 1.0, -8, 0.7),
        24: (0.0, 0.0, 0.1, 1.0, -6, 0.3),       # touch down
        26: (0.045, 0.0, 0.0, 1.08, -2, 0.1),    # squash
        30: (0.0, 0.0, 0.0, 1.0, 0, 0.1),
    }
    for f, (down, rise, tuck, sc, pitch, jaw) in keys.items():
        p = {'Root': {'loc': UP * rise},
             'Body': {'loc': UP * -down, 'rot': q_arm(RIGHT, math.radians(pitch))},
             'Abdomen': {'scale': sc, 'rot': q_arm(RIGHT, math.radians(-pitch * 0.6))}}
        p = merge(p, jaws(jaw))
        for l in legs:   # tucked feet come in under the body and up
            p = merge(p, foot(l, up=0.12 * tuck - 0.0, out=-0.10 * tuck, fwd=0.03 * tuck * (1 if l['index'] < 2 else -1)))
        c.key(f, p)
    c.finish(); return c

def make_fallen():
    n = 30; c = Clip('fallen', n, True)
    # lying on the back: rolled over the forward axis, the round abdomen on the floor, head a bit up
    roll = q_arm(FWD, math.pi)
    tilt = q_arm(RIGHT, math.radians(-12))
    for f in range(0, n + 1, 2):
        rock = wave(f, n, 1)
        p = {'Root': {'rot': q_arm(FWD, math.radians(6) * rock) @ tilt @ roll, 'loc': UP * 0.66 + FWD * 0.02},
             'Abdomen': {'scale': 1.0 + 0.02 * wave(f, n, 2)},
             'Head': {'rot': q_arm(RIGHT, math.radians(10) * wave(f, n, 2, 0.3))}}
        p = merge(p, jaws(0.5 + 0.5 * wave(f, n, 3)))
        for l in legs:
            k = l['index'] + (0 if l['side'] == 'L' else 4)
            ph = k * 0.137
            cyc = 2 if k % 2 else 3
            p = merge(p, leg_fk(l,
                                lift=math.radians(25 + 18 * wave(f, n, cyc, ph)),
                                swing=math.radians(16 * wave(f, n, cyc, ph + 0.25)),
                                fold=math.radians(30 + 28 * wave(f, n, cyc, ph + 0.5))))
        c.key(f, p, ik=0.0)
    c.finish(); return c

def make_parasite():
    n = 48; c = Clip('parasite', n, True)
    for f in range(0, n + 1, 2):
        suck = 0.5 + 0.5 * wave(f, n, 2)          # 2 gulps per loop
        sway = wave(f, n, 1)
        pitch = math.radians(-13 + 3 * suck)       # nose pressed down to the surface
        p = {'Body': {'loc': UP * (-0.03 + 0.01 * suck) + FWD * (0.03 - 0.01 * suck),
                      'rot': q_arm(RIGHT, pitch) @ q_arm(FWD, math.radians(3) * sway)},
             'Abdomen': {'scale': 1.0 + 0.09 * suck, 'rot': q_arm(RIGHT, math.radians(8) - pitch * 0.5)},
             'Head': {'rot': q_arm(RIGHT, math.radians(-6 - 3 * suck))}}
        p = merge(p, jaws(-0.25 - 0.15 * suck))     # clamped shut, chewing
        for l in legs:   # front legs hug forward, rear legs brace
            fwd = 0.04 if l['index'] < 2 else -0.03
            p = merge(p, foot(l, fwd=fwd, out=-0.03))
        c.key(f, p)
    c.finish(); return c

clips = [make_idle(), make_move(), make_jump(), make_fallen(), make_parasite()]
arm.animation_data.action = clips[0].act
bpy.context.scene.render.fps = FPS

# ---------------------------------------------------------------- previews
def preview(tag):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'; sc.display.shading.color_type = 'TEXTURE'; sc.display.shading.light = 'STUDIO'
    sc.render.resolution_x = 360; sc.render.resolution_y = 300
    if not sc.world: sc.world = bpy.data.worlds.new('w')
    cam = bpy.data.cameras.new('pc'); cobj = bpy.data.objects.new('pc', cam); sc.collection.objects.link(cobj); sc.camera = cobj
    cam.type = 'ORTHO'; cam.ortho_scale = 1.6
    floor = bpy.data.meshes.new('floor'); floor.from_pydata([(-2, -2, 0), (2, -2, 0), (2, 2, 0), (-2, 2, 0)], [], [(0, 1, 2, 3)])
    fo = bpy.data.objects.new('floor', floor); sc.collection.objects.link(fo)
    views = {'side': ((3, 0, 0.45), (math.radians(90), 0, math.radians(90))),
             'q': ((2.2, -2.2, 1.9), None)}
    shots = []
    for c in clips:
        arm.animation_data.action = c.act
        sel = [round(c.frames * k / 5) for k in range(6)]
        for vn, (loc, rot) in views.items():
            cobj.location = loc
            if rot is None:
                d = Vector((0, 0, 0.3)) - Vector(loc); cobj.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
            else:
                cobj.rotation_euler = rot
            for f in sel:
                sc.frame_set(f)
                path = os.path.join(OUT, f'pv_{c.name}_{vn}_{f:02d}.png')
                sc.render.filepath = path; bpy.ops.render.render(write_still=True)
                shots.append(path)
    bpy.data.objects.remove(cobj); bpy.data.objects.remove(fo)
    return shots

if DEBUG:
    preview('a')

# ---------------------------------------------------------------- save + export
arm.animation_data.action = clips[0].act
bpy.context.scene.frame_set(0)
for img in bpy.data.images:
    if img.source == 'FILE' or img.packed_file:
        kind = img.name.split('_')[0]
        img.filepath_raw = os.path.join(OUT, f'mutant_tick_{kind}.png')
        img.file_format = 'PNG'
        img.save()
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, 'mutant_tick_rigged.blend'))

bpy.ops.object.select_all(action='DESELECT')
arm.select_set(True); mesh_obj.select_set(True); bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(
    filepath=os.path.join(OUT, 'mutant_tick_rigged.fbx'),
    use_selection=True, object_types={'ARMATURE', 'MESH'},
    apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
    add_leaf_bones=False, use_armature_deform_only=True, primary_bone_axis='Y', secondary_bone_axis='X',
    bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
    bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0,
    path_mode='COPY', embed_textures=False, mesh_smooth_type='FACE')
print('DONE', [c.name for c in clips])
