"""Vehicle reference measuring kit (skill /vehicle-ref, Docs/VehiclesFeature.md).

Reads a 3D reference (binary FBX 7.x or OBJ) without Blender, puts it in the VehicleBuilder frame
(metres, x = width with +X the car's right side, y = up with the ground at 0, z = length with +Z the nose)
and compares it with one of our vehicle meshes (Assets/_Prefabs/Vehicles/Meshes/<Mesh>.asset + its palette).

    python ArtSource/VehicleRef/vref.py info     REF [--front +1|-1]
    python ArtSource/VehicleRef/vref.py sheet    REF --tex TEX [--ours Pickup --palette Veh_Pickup_Teal] --out a.png
    python ArtSource/VehicleRef/vref.py sections REF [--step 0.1] [--heights 0.4,0.6,...]
    python ArtSource/VehicleRef/vref.py profile  REF --tex TEX [--dark 40]        # arch openings / dark areas, side view
    python ArtSource/VehicleRef/vref.py closeup  REF --tex TEX --ours M --palette P --view right
                                                     --box z0,z1,y0,y1 --out b.png   # zoomed side by side, ticks every 0.1 m

Common options: --units k / --length m (scale), --drop h (photoscans: cut the ground patch), --front ±1 (which end is the nose; check the sheet), --ref-xscale k (the reference is a narrow game
model and ours is built at the real width: compare against the reference stretched across), --ppm (pixels per metre).
`sheet` prints IoU of the silhouettes per view; the third row of the sheet is the overlay (red = only the reference,
blue = only ours). Ours is aligned to the reference by the centre of its length (our pickups have a shifted pivot).
"""
import argparse, math, os, re, struct, sys, zlib
import numpy as np
from PIL import Image, ImageDraw

PROJ = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))


# ================================================================== FBX (binary 7.x)

def _node(f, ver):
    if ver >= 7500:
        end, nprops, _ = struct.unpack('<QQQ', f.read(24))
    else:
        end, nprops, _ = struct.unpack('<III', f.read(12))
    name = f.read(f.read(1)[0]).decode('ascii', 'replace')
    if end == 0:
        return None
    props = []
    for _ in range(nprops):
        t = chr(f.read(1)[0])
        if t == 'Y': props.append(struct.unpack('<h', f.read(2))[0])
        elif t == 'C': props.append(f.read(1)[0] != 0)
        elif t == 'I': props.append(struct.unpack('<i', f.read(4))[0])
        elif t == 'F': props.append(struct.unpack('<f', f.read(4))[0])
        elif t == 'D': props.append(struct.unpack('<d', f.read(8))[0])
        elif t == 'L': props.append(struct.unpack('<q', f.read(8))[0])
        elif t in 'fdlib':
            n, enc, clen = struct.unpack('<III', f.read(12))
            data = f.read(clen)
            if enc == 1: data = zlib.decompress(data)
            props.append(np.frombuffer(data, dtype={'f': '<f4', 'd': '<f8', 'l': '<i8', 'i': '<i4', 'b': 'u1'}[t], count=n))
        elif t in 'SR':
            d = f.read(struct.unpack('<I', f.read(4))[0])
            props.append(d.decode('utf-8', 'replace') if t == 'S' else d)
        else:
            raise ValueError(f'FBX property type {t}')
    kids = []
    while f.tell() < end:
        c = _node(f, ver)
        if c is None: break
        kids.append(c)
    f.seek(end)
    return name, props, kids


def _kids(n, name): return [c for c in n[2] if c[0] == name]


def _p70(n):
    out = {}
    for pp in _kids(n, 'Properties70'):
        for p in _kids(pp, 'P'):
            out[p[1][0]] = p[1][4:]
    return out


def _euler_xyz(r):  # FBX default rotation order XYZ: R = Rz * Ry * Rx (degrees)
    x, y, z = [math.radians(a) for a in r]
    Rx = np.array([[1, 0, 0], [0, math.cos(x), -math.sin(x)], [0, math.sin(x), math.cos(x)]])
    Ry = np.array([[math.cos(y), 0, math.sin(y)], [0, 1, 0], [-math.sin(y), 0, math.cos(y)]])
    Rz = np.array([[math.cos(z), -math.sin(z), 0], [math.sin(z), math.cos(z), 0], [0, 0, 1]])
    return Rz @ Ry @ Rx


def load_fbx(path):
    """Triangles (N,3,3) in file units with the model transforms applied (Y up), UVs (N,3,2), material index per tri."""
    with open(path, 'rb') as f:
        if not f.read(20).startswith(b'Kaydara FBX Binary'):
            raise SystemExit('Only binary FBX is supported (re-export as binary, or use the OBJ).')
        f.read(3); ver = struct.unpack('<I', f.read(4))[0]
        top = {}
        while True:
            n = _node(f, ver)
            if n is None: break
            top[n[0]] = n
    gs = _p70(top['GlobalSettings'])
    unit = float(gs.get('UnitScaleFactor', [1.0])[-1])
    up = int(gs.get('UpAxis', [1])[-1]); up_s = int(gs.get('UpAxisSign', [1])[-1])
    objs = {c[1][0]: c for c in top['Objects'][2]}
    parent = {}
    for c in _kids(top['Connections'], 'C'):
        if c[1][0] == 'OO': parent.setdefault(c[1][1], []).append(c[1][2])

    def model_matrix(mid):
        M = np.eye(4)
        while mid in objs and objs[mid][0] == 'Model':
            p = _p70(objs[mid])
            T = np.eye(4)
            S = np.diag(list(p.get('Lcl Scaling', [1, 1, 1])) + [1])
            R = np.eye(4); R[:3, :3] = _euler_xyz(p.get('Lcl Rotation', [0, 0, 0]))
            Pre = np.eye(4); Pre[:3, :3] = _euler_xyz(p.get('PreRotation', [0, 0, 0]))
            T[:3, 3] = p.get('Lcl Translation', [0, 0, 0])
            M = T @ Pre @ R @ S @ M
            mid = next((q for q in parent.get(mid, []) if q in objs and objs[q][0] == 'Model'), None)
        return M

    tris, uvs, mats = [], [], []
    for gid, g in objs.items():
        if g[0] != 'Geometry' or not _kids(g, 'Vertices'): continue
        V = _kids(g, 'Vertices')[0][1][0].reshape(-1, 3).astype(np.float64)
        idx = _kids(g, 'PolygonVertexIndex')[0][1][0]
        model = next((q for q in parent.get(gid, []) if q in objs and objs[q][0] == 'Model'), None)
        M = model_matrix(model) if model else np.eye(4)
        gp = _p70(g)
        V = V + np.array(gp.get('GeometricTranslation', [0, 0, 0]))
        V = (np.c_[V, np.ones(len(V))] @ M.T)[:, :3]
        uvl = _kids(g, 'LayerElementUV')
        if uvl:
            UV = _kids(uvl[0], 'UV')[0][1][0].reshape(-1, 2)
            mapping = _kids(uvl[0], 'MappingInformationType')[0][1][0]
            ref = _kids(uvl[0], 'ReferenceInformationType')[0][1][0]
            UVI = _kids(uvl[0], 'UVIndex')[0][1][0] if ref.startswith('IndexToDirect') else None
        else:
            UV, mapping, UVI = np.zeros((1, 2)), 'AllSame', None
        ml = _kids(g, 'LayerElementMaterial')
        MI = _kids(ml[0], 'Materials')[0][1][0] if ml else None
        poly, puv, pi, k = [], [], 0, 0
        for k, i in enumerate(idx):
            last = i < 0
            vi = ~i if last else i
            if mapping == 'ByPolygonVertex': u = UVI[k] if UVI is not None else k
            elif mapping == 'ByVertice' or mapping == 'ByVertex': u = UVI[vi] if UVI is not None else vi
            else: u = 0
            poly.append(vi); puv.append(u)
            if last:
                mi = (MI[pi] if MI is not None and len(MI) > 1 else (MI[0] if MI is not None else 0))
                for j in range(1, len(poly) - 1):
                    tris.append(V[[poly[0], poly[j], poly[j + 1]]])
                    uvs.append(UV[[puv[0], puv[j], puv[j + 1]]])
                    mats.append(mi)
                poly, puv = [], []
                pi += 1
    T = np.array(tris)
    if up == 2: T = T[..., [0, 2, 1]] * np.array([1, up_s, -1])  # Z-up file → Y-up
    elif up == 1 and up_s < 0: T[..., 1] *= -1
    return T * unit / 100.0, np.array(uvs), np.array(mats)


def load_obj(path):
    V, VT, tris, uvs = [], [], [], []
    for line in open(path, encoding='utf-8', errors='replace'):
        if line.startswith('v '): V.append([float(a) for a in line.split()[1:4]])
        elif line.startswith('vt '): VT.append([float(a) for a in line.split()[1:3]])
        elif line.startswith('f '):
            items = [p.split('/') for p in line.split()[1:]]
            vi = [int(p[0]) for p in items]; ti = [int(p[1]) if len(p) > 1 and p[1] else 0 for p in items]
            for j in range(1, len(vi) - 1):
                tris.append([vi[0], vi[j], vi[j + 1]]); uvs.append([ti[0], ti[j], ti[j + 1]])
    V = np.array(V); VT = np.array(VT) if VT else np.zeros((1, 2))
    fix = lambda a, n: np.where(a < 0, n + a, a - 1)
    t = fix(np.array(tris), len(V)); u = fix(np.array(uvs), len(VT)).clip(0)
    return V[t], VT[u], np.zeros(len(t), int)


def load_ref(path, front=1.0, xscale=1.0, units=None, drop=0.0, length=None):
    """Reference in the builder frame: centred on X and Z, ground at y 0, nose toward +Z (flip with front=-1).
    drop: remove triangles lying entirely below that height (m, after units) — the ground patch of a photoscan;
    length: then scale uniformly so the car is that long (m)."""
    T, UV, M = load_fbx(path) if path.lower().endswith('.fbx') else load_obj(path)
    if units:
        T = T * units
    if drop > 0:
        # Photoscan ground patch: everything low (entirely below `drop`) outside the plan of the car (the bbox of
        # what stands higher), plus low near-horizontal triangles under it. Tyres keep their contact patches.
        base = T[..., 1].min()
        low = T[..., 1].max(1) < base + drop
        H = T[T[..., 1].min(1) > base + drop * 2].reshape(-1, 3)  # clearly the body
        lo, hi = np.percentile(H, 0.2, axis=0), np.percentile(H, 99.8, axis=0)
        pad = (hi - lo) * 0.03
        lo, hi = lo - pad, hi + pad
        c = T.mean(1)
        inside = (c[:, 0] > lo[0]) & (c[:, 0] < hi[0]) & (c[:, 2] > lo[2]) & (c[:, 2] < hi[2])
        n = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]); n /= np.linalg.norm(n, axis=1)[:, None] + 1e-12
        keep = inside & (~low | (np.abs(n[:, 1]) < 0.85))
        T, UV, M = T[keep], UV[keep], M[keep]
    if length:
        P = T.reshape(-1, 3)  # robust extent: scan specks must not set the scale
        ext = np.percentile(P, 99.7, axis=0) - np.percentile(P, 0.3, axis=0)
        T = T * (length / max(ext[0], ext[2]))
    P = T.reshape(-1, 3)
    ext = P.max(0) - P.min(0)
    if ext[0] > ext[2]:  # length along X: turn so the length runs along Z
        T = T[..., [2, 1, 0]] * np.array([-1, 1, 1]); P = T.reshape(-1, 3)
    c = (P.min(0) + P.max(0)) / 2
    T = (T - np.array([c[0], P[:, 1].min(), c[2]])) * np.array([front * xscale, 1, front])
    return T, UV, M


def load_tex(path):
    return np.asarray(Image.open(path).convert('RGB')) if path else None


def load_ours(mesh, palette):
    txt = open(f'{PROJ}/Assets/_Prefabs/Vehicles/Meshes/{mesh}.asset').read()
    ib = bytes.fromhex(re.search(r'm_IndexBuffer: ([0-9a-f]+)', txt).group(1))
    vd = bytes.fromhex(re.search(r'_typelessdata: ([0-9a-f]+)', txt).group(1))
    n = int(re.search(r'm_VertexCount: (\d+)', txt).group(1))
    idx32 = re.search(r'm_IndexFormat: (\d)', txt).group(1) == '1'
    # channel table: position, normal, tangent, color, uv0 … (stream 0, float32)
    ch = re.findall(r'- stream: (\d+)\s+offset: (\d+)\s+format: (\d+)\s+dimension: (\d+)', txt)
    uv0 = ch[4]
    a = np.frombuffer(vd, dtype='<f4').reshape(n, -1)
    pos = a[:, 0:3].astype(np.float64)
    o = int(uv0[1]) // 4
    uv = a[:, o:o + 2].astype(np.float64)
    ind = np.frombuffer(ib, dtype='<u4' if idx32 else '<u2').reshape(-1, 3)
    tex = load_tex(f'{PROJ}/Assets/_Materials/Vehicles/Palettes/{palette}_Albedo.png')
    return pos[ind], uv[ind], tex


# ================================================================== software renderer (orthographic, z-buffer)

VIEWS = {  # screen right, screen up, toward the viewer
    'left': ((0, 0, 1), (0, 1, 0), (-1, 0, 0)), 'right': ((0, 0, -1), (0, 1, 0), (1, 0, 0)),
    'front': ((-1, 0, 0), (0, 1, 0), (0, 0, 1)), 'rear': ((1, 0, 0), (0, 1, 0), (0, 0, -1)),
    'top': ((0, 0, 1), (-1, 0, 0), (0, 1, 0)),
}


def frame(view, L, W, H):
    """(width m, height m, origin x m, origin y m) of a view for a car of length L, width W, height H."""
    pad = 0.3
    if view in ('left', 'right'): return L + 2 * pad, H + 2 * pad, L / 2 + pad, pad
    if view in ('front', 'rear'): return W + 2 * pad, H + 2 * pad, W / 2 + pad, pad
    return L + 2 * pad, W + 2 * pad, L / 2 + pad, W / 2 + pad


def render(model, view, fr, ppm, shade=True):
    tris, tuv, tex = model
    R, U, F = (np.array(v, float) for v in VIEWS[view])
    Wm, Hm, ox, oy = fr
    w, h = int(Wm * ppm), int(Hm * ppm)
    img = np.full((h, w, 3), 245, np.uint8); zb = np.full((h, w), -1e9); mask = np.zeros((h, w), bool)
    sx = (tris @ R + ox) * ppm; sy = h - (tris @ U + oy) * ppm; sz = tris @ F
    nrm = np.cross(tris[:, 1] - tris[:, 0], tris[:, 2] - tris[:, 0])
    nrm /= np.linalg.norm(nrm, axis=1)[:, None] + 1e-12
    light = np.array([0.4, 0.8, 0.45]); light /= np.linalg.norm(light)
    th, tw = tex.shape[:2] if tex is not None else (1, 1)
    for t in range(len(tris)):
        x, y, z = sx[t], sy[t], sz[t]
        x0, x1 = int(max(0, np.floor(x.min()))), int(min(w - 1, np.ceil(x.max())))
        y0, y1 = int(max(0, np.floor(y.min()))), int(min(h - 1, np.ceil(y.max())))
        if x0 > x1 or y0 > y1: continue
        den = (y[1] - y[2]) * (x[0] - x[2]) + (x[2] - x[1]) * (y[0] - y[2])
        if abs(den) < 1e-9: continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        a = ((y[1] - y[2]) * (gx - x[2]) + (x[2] - x[1]) * (gy - y[2])) / den
        b = ((y[2] - y[0]) * (gx - x[2]) + (x[0] - x[2]) * (gy - y[2])) / den
        c = 1 - a - b
        inside = (a >= -1e-6) & (b >= -1e-6) & (c >= -1e-6)
        zz = a * z[0] + b * z[1] + c * z[2]
        sub = zb[y0:y1 + 1, x0:x1 + 1]
        m = inside & (zz > sub)
        if not m.any(): continue
        if tex is not None:
            u = a * tuv[t, 0, 0] + b * tuv[t, 1, 0] + c * tuv[t, 2, 0]
            v = a * tuv[t, 0, 1] + b * tuv[t, 1, 1] + c * tuv[t, 2, 1]
            col = tex[np.clip(((1 - v % 1.0) * th).astype(int), 0, th - 1), np.clip((u % 1.0 * tw).astype(int), 0, tw - 1)].astype(float)
        else:
            col = np.full(a.shape + (3,), 160.0)
        if shade:
            n = nrm[t] if nrm[t] @ F >= 0 else -nrm[t]
            col = col * (0.55 + 0.45 * max(0.0, n @ light))
        sub[m] = zz[m]
        img[y0:y1 + 1, x0:x1 + 1][m] = np.clip(col[m], 0, 255).astype(np.uint8)
        mask[y0:y1 + 1, x0:x1 + 1][m] = True
    return img, mask


def with_grid(img, mask, fr, ppm, step=0.5):
    Wm, Hm, ox, oy = fr
    g = Image.new('RGB', (img.shape[1], img.shape[0]), (245, 245, 245)); d = ImageDraw.Draw(g); h = g.height
    for i in range(-40, 41):
        col = (150, 150, 150) if i % 2 == 0 else (205, 205, 205)
        x = (i * step + ox) * ppm; y = h - (i * step + oy) * ppm
        if 0 <= x < g.width: d.line([(x, 0), (x, h)], fill=col)
        if 0 <= y < h: d.line([(0, y), (g.width, y)], fill=col)
    return Image.composite(Image.fromarray(img), g, Image.fromarray((mask * 255).astype(np.uint8)))


def extents(*models):
    P = np.concatenate([m[0].reshape(-1, 3) for m in models])
    return np.ptp(P[:, 2]), 2 * np.abs(P[:, 0]).max(), P[:, 1].max()


# ================================================================== commands

def cmd_info(a):
    T, UV, M = load_ref(a.ref, a.front, a.ref_xscale, a.units, a.drop, a.length)
    P = T.reshape(-1, 3)
    print(f'triangles {len(T)}, materials {sorted(set(M.tolist()))}')
    print(f'bounds min {P.min(0).round(3)} max {P.max(0).round(3)}  (L {np.ptp(P[:, 2]):.3f} W {np.ptp(P[:, 0]):.3f} H {P[:, 1].max():.3f} m)')
    if UV is not None and len(UV): print(f'uv range {UV.reshape(-1, 2).min(0).round(3)} .. {UV.reshape(-1, 2).max(0).round(3)}')


def _pair(a):
    ref = load_ref(a.ref, a.front, a.ref_xscale, a.units, a.drop, a.length)
    ref = (ref[0], ref[1], load_tex(a.tex))
    models = [('ref', ref)]
    if a.ours:
        ours = load_ours(a.ours, a.palette)
        P, Q = ref[0].reshape(-1, 3), ours[0].reshape(-1, 3)
        shift = ((P[:, 2].min() + P[:, 2].max()) - (Q[:, 2].min() + Q[:, 2].max())) / 2
        models.append(('ours', (ours[0] + np.array([0, 0, shift]), ours[1], ours[2])))
        print(f'ours shifted by {shift:+.3f} m along Z to the reference centre')
    return models


def cmd_sheet(a):
    models = _pair(a)
    L, W, H = extents(*[m for _, m in models])
    rows, masks = [], {}
    views = ['left', 'right', 'front', 'rear', 'top']
    for label, m in models:
        row = []
        for v in views:
            fr = frame(v, L, W, H)
            img, mk = render(m, v, fr, a.ppm)
            masks[(label, v)] = (mk, fr)
            im = with_grid(img, mk, fr, a.ppm); ImageDraw.Draw(im).text((4, 4), f'{label} {v}', fill=(0, 0, 0))
            row.append(im)
        rows.append(row)
    if len(models) == 2:
        row = []
        for v in views:
            (ma, fr), (mb, _) = masks[('ref', v)], masks[('ours', v)]
            ov = np.full(ma.shape + (3,), 245, np.uint8)
            ov[ma & ~mb] = (230, 60, 60); ov[mb & ~ma] = (60, 90, 230); ov[ma & mb] = (170, 170, 170)
            iou = (ma & mb).sum() / max(1, (ma | mb).sum())
            print(f'{v:5s} IoU {iou:.3f}')
            im = with_grid(ov, ma | mb, fr, a.ppm)
            ImageDraw.Draw(im).text((4, 4), f'overlay {v} IoU {iou:.3f} (red = ref only, blue = ours only)', fill=(0, 0, 0))
            row.append(im)
        rows.append(row)
    strips = []
    for row in rows:
        s = Image.new('RGB', (sum(r.width for r in row) + 8 * (len(row) - 1), max(r.height for r in row)), 'white')
        x = 0
        for r in row: s.paste(r, (x, 0)); x += r.width + 8
        strips.append(s)
    out = Image.new('RGB', (max(s.width for s in strips), sum(s.height + 8 for s in strips)), 'white')
    y = 0
    for s in strips: out.paste(s, (0, y)); y += s.height + 8
    out.save(a.out); print('sheet ->', a.out)


def section(tris, c, axis=2):
    pts = []
    d = tris[..., axis] - c
    hit = (d.min(1) < 0) & (d.max(1) >= 0)
    for t, dd in zip(tris[hit], d[hit]):
        s = []
        for i in range(3):
            j = (i + 1) % 3
            if (dd[i] < 0) != (dd[j] < 0): s.append(t[i] + (t[j] - t[i]) * (dd[i] / (dd[i] - dd[j])))
        if len(s) == 2: pts += s
    return np.array(pts)


def cmd_sections(a):
    T, _, _ = load_ref(a.ref, a.front, a.ref_xscale, a.units, a.drop, a.length)
    hs = [float(h) for h in a.heights.split(',')]
    zmin, zmax = T[..., 2].min(), T[..., 2].max()
    print('z       bottom  top    maxX   ' + ' '.join(f'hw@{h:<5}' for h in hs) + '  (hw = max |x| within +-0.03 m of that height)')
    for z in np.arange(zmin + a.step / 2, zmax, a.step):
        S = section(T, z)
        if not len(S): continue
        row = f'{z:+.2f}  {S[:, 1].min():.3f}  {S[:, 1].max():.3f}  {np.abs(S[:, 0]).max():.3f}  '
        for h in hs:
            b = S[np.abs(S[:, 1] - h) < 0.03]
            row += f'{np.abs(b[:, 0]).max():.3f}    ' if len(b) else '  -      '
        print(row)
    print('\nx sections (width stations): y range of the skin')
    for x in np.arange(0.05, np.abs(T[..., 0]).max(), 0.1):
        S = section(T, x, axis=0)
        if len(S): print(f'x {x:.2f}: z {S[:, 2].min():+.3f}..{S[:, 2].max():+.3f}  y {S[:, 1].min():.3f}..{S[:, 1].max():.3f}')


def cmd_profile(a):
    ref = load_ref(a.ref, a.front, a.ref_xscale, a.units, a.drop, a.length)
    model = (ref[0], ref[1], load_tex(a.tex))
    L, W, H = extents(model)
    fr = frame('left', L, W, H)
    img, mk = render(model, 'left', fr, a.ppm, shade=False)
    lum = img.astype(float).mean(2); h = img.shape[0]
    print(f'side view (left): per z the top of the dark (<{a.dark}) area and the silhouette top / bottom')
    for z in np.arange(-L / 2, L / 2, a.step):
        c = int((z + fr[2]) * a.ppm)
        if not 0 <= c < img.shape[1]: continue
        rows = np.where(mk[:, c])[0]
        if not len(rows): continue
        ys = (h - rows) / a.ppm - fr[3]
        dark = ys[lum[rows, c] < a.dark]
        print(f'{z:+.2f}: silhouette {ys.min():.3f}..{ys.max():.3f}  dark top {dark.max() if len(dark) else float("nan"):.3f}')


def cmd_closeup(a):
    models = _pair(a)
    L, W, H = extents(*[m for _, m in models])
    z0, z1, y0, y1 = (float(v) for v in a.box.split(','))
    fr = frame(a.view, L, W, H)
    ims = []
    for label, m in models:
        img, mk = render(m, a.view, fr, a.ppm, shade=False)
        im = with_grid(img, mk, fr, a.ppm, step=10)  # background only
        h = im.height
        R = np.array(VIEWS[a.view][0], float)
        sgn = R[2] if a.view in ('left', 'right') else -R[0]
        xa, xb = sorted([(sgn * z0 + fr[2]) * a.ppm, (sgn * z1 + fr[2]) * a.ppm])
        ya, yb = h - (y1 + fr[3]) * a.ppm, h - (y0 + fr[3]) * a.ppm
        c = im.crop((int(xa), int(ya), int(xb), int(yb))); d = ImageDraw.Draw(c)
        for k in range(int(math.floor(z0 * 10)), int(math.ceil(z1 * 10)) + 1):
            x = (sgn * k / 10 + fr[2]) * a.ppm - xa
            d.line([(x, 0), (x, 8)], fill=(255, 0, 0)); d.text((x + 2, 8), f'{k / 10:.1f}', fill=(255, 0, 0))
        for k in range(int(math.floor(y0 * 10)), int(math.ceil(y1 * 10)) + 1):
            y = h - (k / 10 + fr[3]) * a.ppm - ya
            d.line([(0, y), (8, y)], fill=(255, 0, 0)); d.text((10, y - 5), f'{k / 10:.1f}', fill=(255, 0, 0))
        d.text((c.width - 40, 2), label, fill=(0, 0, 0))
        ims.append(c)
    out = Image.new('RGB', (ims[0].width, sum(i.height + 6 for i in ims)), 'white')
    y = 0
    for i in ims: out.paste(i, (0, y)); y += i.height + 6
    out.save(a.out); print('closeup ->', a.out)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('cmd', choices=['info', 'sheet', 'sections', 'profile', 'closeup'])
    ap.add_argument('ref')
    ap.add_argument('--tex'); ap.add_argument('--ours'); ap.add_argument('--palette')
    ap.add_argument('--front', type=float, default=1.0)
    ap.add_argument('--ref-xscale', type=float, default=1.0)
    ap.add_argument('--units', type=float, help='multiply the reference coordinates (OBJ: to metres; FBX: extra)')
    ap.add_argument('--drop', type=float, default=0.0, help='remove a ground patch: triangles entirely below this height')
    ap.add_argument('--length', type=float, help='scale the reference uniformly to this length (m), after --drop')
    ap.add_argument('--ppm', type=int, default=120)
    ap.add_argument('--step', type=float, default=0.1)
    ap.add_argument('--heights', default='0.4,0.6,0.8,1.0,1.2,1.4')
    ap.add_argument('--dark', type=float, default=40)
    ap.add_argument('--view', default='right'); ap.add_argument('--box'); ap.add_argument('--out', default='vref.png')
    a = ap.parse_args()
    if a.ours and not a.palette: ap.error('--ours needs --palette')
    {'info': cmd_info, 'sheet': cmd_sheet, 'sections': cmd_sections, 'profile': cmd_profile, 'closeup': cmd_closeup}[a.cmd](a)


if __name__ == '__main__':
    main()
