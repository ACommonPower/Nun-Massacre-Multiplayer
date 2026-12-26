"""Makes the players' characters out of MakeHuman's CC0 bodies, clothes and hair (see README there for where to get them):
   python3 build.py <folder with core/ sys/ hats/ beards/> <out folder> [name ...]      writes <name>.nmc and preview.png
Realistic parts, thinned to ~1500 triangles, photographs shrunk to 256-512 dots, dirtied and cut to 15-bit colour: the way 1998 did it."""
import sys, os, io, json, struct, numpy as np
from PIL import Image, ImageFilter
from mh import *
SRC, OUT = sys.argv[1], sys.argv[2]; ONLY = sys.argv[3:]
core = SRC + '/core'; sysd = SRC + '/sys/'; rng = np.random.default_rng(7)
RIG = json.load(open(core + '/rig.game_engine.json')); RIG = RIG.get('bones', RIG); WEI = json.load(open(core + '/weights.game_engine.json'))['weights']
BONES = [];
def order(b):
    if b in BONES: return
    if RIG[b]['parent']: order(RIG[b]['parent'])
    BONES.append(b)
for b in RIG: order(b)

def arr(p, size=None, mode='RGB'):
    im = Image.open(p).convert(mode)
    if size: im = im.resize((size, size), Image.LANCZOS)
    return np.asarray(im).astype(float) / 255
def lum(a): return a[..., :3] @ [0.3, 0.59, 0.11]
def blur(a, r): return np.asarray(Image.fromarray((np.clip(a, 0, 1) * 255).astype('uint8')).filter(ImageFilter.GaussianBlur(r))).astype(float) / 255
def cloud(h, w, f, seed, oct=4):
    r = np.random.default_rng(seed); o = np.zeros((h, w)); amp = 1; tot = 0
    for i in range(oct):
        n = max(2, int(f * 2 ** i)); g = Image.fromarray((r.random((n, n)) * 255).astype('uint8')).resize((w, h), Image.BICUBIC); o += amp * np.asarray(g) / 255; tot += amp; amp *= 0.55
    return o / tot
def mix(a, c, m): return a * (1 - m[..., None]) + np.asarray(c) * m[..., None]
def grime(a, seed, much=0.5, blood=0.0):
    h, w = a.shape[:2]; n = cloud(h, w, 5, seed); a = mix(a, [0.13, 0.095, 0.06], np.clip((n - 0.5) * 3.4, 0, 1) * much); a = a * (0.86 + 0.28 * cloud(h, w, 40, seed + 1, 2))[..., None]
    if blood:
        b = cloud(h, w, 7, seed + 2, 5); s = np.clip((b - (0.72 - 0.17 * blood)) * 11, 0, 1); d = cloud(h, w, 90, seed + 3, 2); s = np.maximum(s, np.clip((d - 0.80 + 0.12 * blood) * 16, 0, 1) * np.clip((b - 0.47) * 6, 0, 1)); a = mix(a, a * 0.25 + np.array([0.2, 0.012, 0.01]), s * 0.92)
    return a
BAYER = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16 - 0.47
def psx(a, sat=0.8, gain=0.92):
    l = lum(a)[..., None]; a = l + (a - l) * sat; a = np.clip(a * gain, 0, 1); a = a + (a - 0.5) * 0.1 * (a > 0.02)
    h, w = a.shape[:2]; return np.clip(np.round(np.clip(a + np.tile(BAYER, (h // 4 + 1, w // 4 + 1))[:h, :w, None] / 31, 0, 1) * 31) / 31, 0, 1)
def recolour(a, m, colour, contrast=1.15):
    """dye cloth: its own light and shade stay, prints and trims on it go"""
    l = lum(a); s = a.max(-1) - a.min(-1); inside = m > 0.5; base = np.median(l[inside]) if inside.any() else 0.5; odd = inside & (np.abs(l - base) > 0.14)
    l = np.where(odd, base, l); fine = lum(a) - blur(np.repeat(lum(a)[..., None], 3, 2), 6)[..., 0]; l = l + np.where(odd, 0, 0)
    c = np.asarray(colour)[None, None] * np.clip(l / base, 0.3, 1.7)[..., None] ** contrast; return a * (1 - m[..., None]) + c * m[..., None]
def box(n, *rs):
    m = np.zeros((n, n))
    for x0, y0, x1, y1 in rs: m[int(y0 * n):int(y1 * n), int(x0 * n):int(x1 * n)] = 1
    return m
def plaid(n, a, b, c, f=26):
    y, x = np.mgrid[0:n, 0:n] / n; g = lambda t: ((t * f) % 1 < 0.5).astype(float); p = np.asarray(a) * (1 - 0.5 * (g(x) + g(y)))[..., None] + np.asarray(b) * (0.5 * (g(x) + g(y)))[..., None]
    t = (((x * f) % 1 < 0.08) | ((y * f) % 1 < 0.08)).astype(float); return mix(p, c, t * 0.6) * (0.9 + 0.2 * (((x + y) * n / 2) % 2 < 1))[..., None]

exec(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'cast.py')).read())

def make(name, k):
    B = Body(core)
    for t, w in k['shape']: B.target(t, w)
    n = len(B.v); W = np.zeros((n, len(BONES)))
    for b, l in WEI.items():
        if b in BONES:
            for i, x in l: W[int(i), BONES.index(b)] = x
    W[W.sum(1) < 1e-6, BONES.index('head')] = 1; W /= W.sum(1, keepdims=True)
    J = np.array([B.joint(RIG[b]['head']) for b in BONES]); J[0] = [0, B.v[:, 1].min(), 0]
    parts = []; hides = set(); wears = []
    for folder, tex, want, *o in k['wear']:
        w = folder(B, W) if callable(folder) else Wear(SRC + '/' + folder, B, W); w.name = folder.__name__ if callable(folder) else folder.split('/')[-1]; w.src = folder; w.tex = tex; w.want = want; w.o = o[0] if o else {}; hides |= w.hides if not w.o.get('keep') else set(); wears.append(w)
    skin = arr(sysd + 'skins/' + k['skin'], 2048)
    # the body: what clothes cover and the inside of the mouth is left out
    body = []
    for t in tris(B.groups['body']):
        if all(c[0] in hides for c in t) and B.v[[c[0] for c in t]][:, 1].mean() < J[BONES.index('head')][1] - 1.4: continue # (around the collar you can look in)
        u = B.vt[[c[1] for c in t]].mean(0); r, g, b = skin[min(2047, int((1 - u[1]) * 2048)), min(2047, int(u[0] * 2048))]
        if u[0] < 0.17 and 0.55 < u[1] < 0.69 or u[0] > 0.74 and u[1] < 0.17 and r > g * 1.8: continue
        body.append(t)
    skin = brows(skin, B, k); hm = np.array([c for c in tris(B.groups['body']) if W[c[0][0], BONES.index('head')] > 0.3]); hm = [tuple(tuple(int(z_) for z_ in c) for c in t) for t in hm]; inside, at = raster(B.vt, hm, 2048, B.v)
    hd = B.v[:13380][W[:13380, BONES.index('head')] > 0.6]; a0, a1 = hd.min(0), hd.max(0); at = (at - a0) / (a1 - a0) * inside[..., None]; skin = k['face'](skin, at, inside); print(name, 'head from', a0.round(2), 'to', a1.round(2)) if ONLY else None; care = np.ones(n); hb = W[:, BONES.index('head')]; z = B.v[:, 2]; care[(hb > 0.5) & (z > np.percentile(z[hb > 0.5], 60))] = 7; care[W[:, [i for i, b in enumerate(BONES) if any(f in b for f in ('index', 'pinky', 'middle', 'ring', 'thumb'))]].sum(1) > 0.4] = 0.5
    parts.append(dict(name='skin', v=B.v, vt=B.vt, w=W, t=thin(B.v, B.vt, body, k.get('body', 620), care), img=psx(soft(skin, 384)), cut=False))
    e = Wear(sysd + 'eyes/low-poly', B, W); e.v = e.v - [0, 0, k.get('eyein', 0.022)]; k.get('noeyes') or parts.append(dict(name='eyes', v=e.v, vt=e.vt, w=e.w, t=[t for t in e.t if np.mean([e.v[c[0]][2] for c in t]) > np.percentile(e.v[:, 2], 35)], img=psx(arr(sysd + 'eyes/materials/' + k['eyes'] + '_eye.png', 64) ** 0.9 * 0.8), cut=False))
    for w in wears:
        img = w.tex(w) if callable(w.tex) else w.tex; cut = img.shape[2] == 4; v = w.v
        if 'move' in w.o: v = w.o['move'](v.copy(), B)
        if 'hat' in w.o: top = a0[1] + w.o['hat'] * (a1[1] - a0[1]); w.o['drop'] = lambda p, u: p[1] > top
        t = w.t if 'drop' not in w.o else [f for f in w.t if not w.o['drop'](v[[c[0] for c in f]].mean(0), w.vt[[c[1] for c in f]].mean(0))]
        if not cut and img.shape[0] >= 256: m = raster(w.vt, t, img.shape[0]) & seen(w, img.shape[0]); img = bleed(img, m, 40); img = soft(img, k.get('dots', 288) if img.shape[0] >= 512 else img.shape[0] // 2)
        ww = w.w if not w.o.get('head') else np.eye(len(BONES))[[BONES.index('head')] * len(v)]
        parts.append(dict(name=w.name, v=v, vt=w.vt, w=ww, t=thin(v, w.vt, t, w.want), img=np.dstack([psx(img[..., :3]), img[..., 3]]) if cut else psx(img), cut=cut, beard='beard' in w.name or 'moustache' in w.name))
    for p in parts:
        if p['name'] == 'skin' or 'shoes' in p['name']: tuck(p, parts)
    settle(parts, J[BONES.index('head')][1], a0, a1)
    lo = min(p['v'][[c[0] for t in p['t'] for c in t]][:, 1].min() for p in parts); s = k.get('tall', 1.75) / (B.v[:13380, 1].max() - lo)
    f = lambda v: (v - [0, lo, 0]) * s * [-1, 1, 1]
    for p in parts: p['v'] = f(p['v'])
    J = f(J); J[0] = 0
    save(name, parts, J); print(name, sum(len(p['t']) for p in parts), 'triangles', {p['name']: len(p['t']) for p in parts}, os.path.getsize(f'{OUT}/{name}.nmc') // 1024, 'KB', flush=True); return parts
def tuck(s, parts):
    """skin (or a sock) that lies under clothes is pulled in and moves with the cloth over it, so it can't come through when the arms move"""
    BC = np.array([[i, j, 4 - i - j] for i in range(5) for j in range(5 - i)]) / 4; HD = BONES.index('head')
    cloth = [p for p in parts if p is not s and not p['cut'] and p['name'] not in ('skin', 'eyes') and not (s['name'] != 'skin' and 'shoes' in p['name']) and p['w'][[c[0] for t in p['t'] for c in t]][:, HD].mean() < 0.5]
    if not cloth: return
    P, Q = [], []
    for p in cloth: A = np.array([[c[0] for c in t] for t in p['t']]); P.append(np.einsum('bk,nkd->nbd', BC, p['v'][A]).reshape(-1, 3)); Q.append(np.einsum('bk,nkd->nbd', BC, p['w'][A]).reshape(-1, len(BONES)))
    P, Q = np.concatenate(P), np.concatenate(Q); T = np.array([[c[0] for c in t] for t in s['t']]); use = np.unique(T); q = s['v'][T]; n = np.cross(q[:, 1] - q[:, 0], q[:, 2] - q[:, 0]); N = np.zeros_like(s['v']); [np.add.at(N, T[:, c], n) for c in range(3)]; N /= np.maximum(np.linalg.norm(N, axis=1, keepdims=True), 1e-9)
    if s['name'] == 'skin' and (N[use] * (s['v'][use] - s['v'][use].mean(0)))[:, 0].mean() < 0: N = -N
    over = np.zeros(len(s['v']), bool); near = np.zeros(len(s['v']), int)
    for i in use:
        d = P - s['v'][i]; h = d @ N[i]; side = np.sqrt(np.maximum((d ** 2).sum(1) - h ** 2, 0)); ok = (h > -0.25) & (h < 0.7) & (side < 0.22); over[i] = ok.any(); near[i] = np.where(ok, side + abs(h) * 0.3, 9).argmin()
    whole = over[T].all(1); edge = np.zeros(len(s['v']), bool); edge[T[~whole]] = True # next to bare skin
    v, w = s['v'].copy(), s['w'].copy()
    for i in use:
        if over[i]: v[i] -= N[i] * (0.1 if edge[i] else 0.25); w[i] = Q[near[i]]
    s['v'], s['w'] = v, w; print('  ', s['name'], 'tucked in:', int(over[use].sum()), 'of', len(use), 'points') if ONLY else None
ARM = [i for i, b in enumerate(BONES) if any(f in b for f in ('arm', 'hand', 'index', 'pinky', 'middle', 'ring', 'thumb'))]
def settle(parts, neck, a0, a1):
    """hair and beards lie on top of clothes and skin instead of cutting through them, and go along with the back they lie on"""
    BC = np.array([[i, j, 4 - i - j] for i in range(5) for j in range(5 - i)]) / 4
    def cover(ps):
        P, N, w = [], [], []
        for p in ps:
            A = np.array([[c[0] for c in t] for t in p['t']]); A = A[p['w'][A][:, :, ARM].sum(2).mean(1) < 0.5]; q = p['v'][A]; n = np.cross(q[:, 1] - q[:, 0], q[:, 2] - q[:, 0]); n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
            P.append(np.einsum('bk,nkd->nbd', BC, q).reshape(-1, 3)); N.append(np.repeat(n, len(BC), 0)); w.append(np.einsum('bk,nkd->nbd', BC, p['w'][A]).reshape(-1, len(BONES)))
        return np.concatenate(P), np.concatenate(N), np.concatenate(w)
    skin = [p for p in parts if p['name'] == 'skin']; cloth = [p for p in parts if not p['cut'] and p['name'] not in ('skin', 'eyes') and p['w'][[c[0] for t in p['t'] for c in t]][:, BONES.index('head')].mean() < 0.5]; mid = (a0 + a1) / 2
    for h in parts:
        if not h['cut'] or not cloth or not (h['beard'] or any(x in h['name'] for x in ('long', 'pony', 'braid'))): continue
        P, N, w = cover(cloth); T = np.array([[c[0] for c in t] for t in h['t']]); use = np.unique(T); v = h['v'].copy(); y0 = v[use][:, 1].min() - 1; k = (P[:, 1] > y0) & ((N[:, [0, 2]] * (P[:, [0, 2]] - mid[[0, 2]] * [1, 0.4])).sum(1) + N[:, 1] * 0.6 > 0); P, N, w = P[k], N[k], w[k]; deep = 0
        for step in range(14):
            q = np.einsum('bk,nkd->nbd', BC, v[T]).reshape(-1, 3); near = np.concatenate([((q[i:i + 400, None] - P[None]) ** 2).sum(2).argmin(1) for i in range(0, len(q), 400)]); d = ((q - P[near]) * N[near]).sum(1); far = np.linalg.norm(q - P[near], axis=1)
            push = np.where((d < 0.14) & (far < 1.1), np.minimum(0.14 - d, 0.35), 0); deep = max(deep, push.max())
            if push.max() < 0.02: break
            best = np.zeros(len(v)); mv = np.zeros_like(v); pq = push.reshape(len(T), -1); nq = N[near].reshape(len(T), -1, 3)
            for b in range(len(BC)):
                for c in range(3):
                    if BC[b, c] < 0.2: continue
                    i = T[:, c]; amt = pq[:, b] * (0.4 + 0.6 * BC[b, c]); o = np.argsort(amt); i, amt, nn = i[o], amt[o], nq[o, b]; g = amt > best[i]; best[i[g]] = amt[g]; mv[i[g]] = amt[g, None] * nn[g]
            same = {}
            for i in use: same.setdefault(tuple(h['v'][i].round(4)), []).append(i)
            for l in same.values():
                if len(l) > 1: mv[l] = mv[max(l, key=lambda i: best[i])]
            gone = v + mv * 0.8 - h['v']
            for _ in range(1 if step % 3 else 3): sm = np.zeros_like(v); cn = np.zeros(len(v)); [np.add.at(sm, T[:, c], gone[T].mean(1)) for c in range(3)]; [np.add.at(cn, T[:, c], 1) for c in range(3)]; gone = np.where(cn[:, None] > 0, 0.75 * gone + 0.25 * sm / np.maximum(cn, 1)[:, None], gone)
            gone *= np.clip(((neck + 1.2 if h['beard'] else neck - 0.1) - h['v'][:, 1]) / 0.8, 0, 1)[:, None]; far_ = np.linalg.norm(gone, axis=1, keepdims=True); v = h['v'] + gone * np.minimum(1, 0.95 / np.maximum(far_, 1e-9))
        h['v'] = v; near = np.array([((v[i] - P) ** 2).sum(1).argmin() for i in use]); f = np.clip((neck - v[use][:, 1]) / 1.6, 0, 1)[:, None]; b = w[near].copy(); b[:, ARM] = 0; b /= np.maximum(b.sum(1, keepdims=True), 1e-6); hd = np.eye(len(BONES))[BONES.index('head')]; h['w'] = h['w'].copy(); h['w'][use] = hd * (1 - f) + b * f
        if ONLY: print('  ', h['name'], 'lay', round(deep * 10, 1), 'cm deep, now', round(max(0, push.max()) * 10, 1), 'after', step + 1)
def seen(w, n):
    """cloth pictures have see-through edges (frayed hems, open collars): closed here with the cloth next to them"""
    if callable(w.src) or 'fedora' in w.name or 'hat' in w.name: return np.ones((n, n), bool)
    f = [x for x in os.listdir(SRC + '/' + w.src) if x.endswith('_diffuse.png')]
    if not f: return np.ones((n, n), bool)
    im = Image.open(SRC + '/' + w.src + '/' + f[0]); return np.asarray(im.convert('RGBA').resize((n, n), Image.LANCZOS))[..., 3] > 200
def raster(vt, t, n, val=None):
    """which dots of a picture belong to the mesh, and (val) what lies there"""
    m = np.zeros((n, n), bool); o = None if val is None else np.zeros((n, n, val.shape[1]))
    for f in t:
        u = vt[[c[1] for c in f]] * [n, -n] + [0, n]; x0, y0 = np.maximum(np.floor(u.min(0)).astype(int), 0); x1, y1 = np.minimum(np.ceil(u.max(0)).astype(int), n - 1); d = (u[1, 0] - u[0, 0]) * (u[2, 1] - u[0, 1]) - (u[2, 0] - u[0, 0]) * (u[1, 1] - u[0, 1])
        if abs(d) < 1e-9 or x0 > x1 or y0 > y1: continue
        X, Y = np.meshgrid(np.arange(x0, x1 + 1) + .5, np.arange(y0, y1 + 1) + .5); b = ((X - u[0, 0]) * (u[2, 1] - u[0, 1]) - (u[2, 0] - u[0, 0]) * (Y - u[0, 1])) / d; c = ((u[1, 0] - u[0, 0]) * (Y - u[0, 1]) - (X - u[0, 0]) * (u[1, 1] - u[0, 1])) / d; k = (b >= -0.02) & (c >= -0.02) & (b + c <= 1.02); m[y0:y1 + 1, x0:x1 + 1] |= k
        if o is not None: q = val[[v[0] for v in f]]; o[y0:y1 + 1, x0:x1 + 1][k] = ((1 - b - c)[..., None] * q[0] + b[..., None] * q[1] + c[..., None] * q[2])[k]
    return m if o is None else (m, o)
def bleed(a, m, r=12):
    a = a.copy(); m = m.copy()
    for _ in range(r):
        s_ = np.zeros_like(a); n_ = np.zeros(m.shape)
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)): q = np.roll(m, (dy, dx), (0, 1)); s_ += np.roll(a, (dy, dx), (0, 1)) * q[..., None]; n_ += q
        g = ~m & (n_ > 0); a[g] = s_[g] / n_[g][:, None]; m |= g
    return a
def soft(a, n):
    """as few dots as the game's own people have (some 60 across a face, 240 to a metre of cloth), and as soft"""
    return shrink(blur(a, a.shape[0] / n * 0.55), n)
def shrink(a, n): return np.asarray(Image.fromarray((np.clip(a, 0, 1) * 255).astype('uint8')).resize((n, n), Image.LANCZOS)).astype(float) / 255

def brows(skin, B, k):
    """eyebrows are cards with see-through pictures over there: here they are painted onto the skin"""
    if not k.get('brow'): return skin
    fold = sysd + 'eyebrows/' + k['brow']; w = Wear(fold, B, np.zeros((len(B.v), 1))); im = arr(fold + '/' + k['brow'] + '.png', 256, 'RGBA'); lo, hi = w.v.min(0) - 0.05, w.v.max(0) + 0.05
    ft = [t for t in tris(B.groups['body']) if ((B.v[[c[0] for c in t]].mean(0) > lo) & (B.v[[c[0] for c in t]].mean(0) < hi)).all()]
    A = np.array([[B.v[c[0]] for c in t] for t in ft]); U = np.array([[B.vt[c[1]] for c in t] for t in ft]); out = skin.copy(); n = skin.shape[0]; acc = np.zeros((n, n)); col = np.zeros((n, n, 3))
    for t in w.t:
        p = w.v[[c[0] for c in t]]; u = w.vt[[c[1] for c in t]]; g = 34
        for i in range(g + 1):
            for j in range(g + 1 - i):
                b = np.array([i, j, g - i - j]) / g; q = b @ p; x = b @ u; r = im[min(255, int((1 - x[1]) * 256)), min(255, max(0, int(x[0] * 256)))]
                if r[3] < 0.05: continue
                near = np.argmin(((A.mean(1) - q)[:, :2] ** 2).sum(1)); 
                for m in np.argsort(((A.mean(1) - q)[:, :2] ** 2).sum(1))[:6]:
                    a0, a1, a2 = A[m][:, :2]; M = np.array([a1 - a0, a2 - a0]).T; d = np.linalg.det(M)
                    if abs(d) < 1e-9: continue
                    s, e = np.linalg.solve(M, q[:2] - a0)
                    if s > -0.02 and e > -0.02 and s + e < 1.02: uv = U[m][0] * (1 - s - e) + U[m][1] * s + U[m][2] * e; break
                else: continue
                X, Y = int(uv[0] * n), int((1 - uv[1]) * n); acc[Y - 1:Y + 2, X - 1:X + 2] = np.maximum(acc[Y - 1:Y + 2, X - 1:X + 2], r[3]); col[Y - 1:Y + 2, X - 1:X + 2] = r[:3]
    acc = np.asarray(Image.fromarray((acc * 255).astype('uint8')).filter(ImageFilter.GaussianBlur(1.5))) / 255.; c = np.asarray(k.get('browcol', [0.16, 0.1, 0.07])); return mix(skin, c, acc * 0.9)

def save(name, parts, J):
    o = io.BytesIO(); S_ = lambda s: o.write(bytes([len(s)]) + s.encode()); o.write(b'NMC1' + struct.pack('<B', len(BONES)))
    for b, j in zip(BONES, J): S_(b); o.write(struct.pack('<b3f', BONES.index(RIG[b]['parent']) if RIG[b]['parent'] else -1, *j))
    o.write(struct.pack('<B', len(parts)))
    for p in parts:
        ids = {}; vs = []
        for t in p['t']:
            for c in t:
                if c not in ids: ids[c] = len(ids); vs.append(c)
        N = np.zeros((len(p['v']), 3))
        for t in p['t']:
            a, b, c = [p['v'][x[0]] for x in t]; m = -np.cross(b - a, c - a)
            for x in t: N[x[0]] += m
        S_(p['name']); o.write(struct.pack('<BHH', p['cut'], len(vs), len(p['t'])))
        for v, u in vs:
            w = p['w'][v]; ix = np.argsort(-w)[:4]; x = w[ix] / w[ix].sum(); nn = N[v] / (np.linalg.norm(N[v]) or 1)
            o.write(struct.pack('<3f3b2H4B4B', *p['v'][v], *[int(127 * y) for y in nn], *[int(np.clip(y, 0, 1) * 65535) for y in p['vt'][u]], *[int(y) for y in ix], *[int(round(y * 255)) for y in x]))
        for t in p['t']: o.write(struct.pack('<3H', ids[t[0]], ids[t[2]], ids[t[1]]))
        im = Image.fromarray((np.clip(p['img'], 0, 1) * 255).astype('uint8')); b = io.BytesIO(); im.save(b, 'PNG', optimize=True) if p['cut'] or im.size[0] < 100 else im.save(b, 'JPEG', quality=88, subsampling=0); o.write(struct.pack('<I', len(b.getvalue()))); o.write(b.getvalue())
    open(f'{OUT}/{name}.nmc', 'wb').write(o.getvalue())

def draw(parts, view, H=560, top=None):
    """a plain software renderer, to look at them without the game"""
    y0, y1 = (0, 1.95) if top is None else top; k = H / (y1 - y0); W_ = int(H * (0.55 if top is None else 0.8)); im = np.full((H, W_, 3), 0.23); zb = np.full((H, W_), -9.); a = np.radians(view); R = np.array([[np.cos(a), 0, np.sin(a)], [0, 1, 0], [-np.sin(a), 0, np.cos(a)]]); L = np.array([0.35, 0.55, 0.75]); L /= np.linalg.norm(L)
    for p in parts:
        V = p['v'] @ R.T; h, w = p['img'].shape[:2]
        N = np.zeros_like(V)
        for t in p['t']:
            m = -np.cross(V[t[1][0]] - V[t[0][0]], V[t[2][0]] - V[t[0][0]])
            for x in t: N[x[0]] += m
        N /= np.maximum(np.linalg.norm(N, axis=1, keepdims=True), 1e-9)
        for t in p['t']:
            q = V[[c[0] for c in t]]; u = p['vt'][[c[1] for c in t]]; X = W_ / 2 + q[:, 0] * k * -1; Y = H - (q[:, 1] - y0) * k; d = (X[1] - X[0]) * (Y[2] - Y[0]) - (X[2] - X[0]) * (Y[1] - Y[0])
            if abs(d) < 1e-6: continue
            n = N[[c[0] for c in t]]; back = -np.cross(q[1] - q[0], q[2] - q[0])[2] < 0
            if back and not p['cut']: continue
            x0, x1 = max(0, int(X.min())), min(W_ - 1, int(X.max()) + 1); r0, r1 = max(0, int(Y.min())), min(H - 1, int(Y.max()) + 1)
            if x0 > x1 or r0 > r1: continue
            gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + .5, np.arange(r0, r1 + 1) + .5); b1 = ((gx - X[0]) * (Y[2] - Y[0]) - (X[2] - X[0]) * (gy - Y[0])) / d; b2 = ((X[1] - X[0]) * (gy - Y[0]) - (gx - X[0]) * (Y[1] - Y[0])) / d; b0 = 1 - b1 - b2; z = b0 * q[0, 2] + b1 * q[1, 2] + b2 * q[2, 2]
            m = (b0 >= 0) & (b1 >= 0) & (b2 >= 0) & (z > zb[r0:r1 + 1, x0:x1 + 1]); tu = np.clip(((b0 * u[0, 0] + b1 * u[1, 0] + b2 * u[2, 0]) % 1 * w).astype(int), 0, w - 1); tv = np.clip(((1 - (b0 * u[0, 1] + b1 * u[1, 1] + b2 * u[2, 1])) % 1 * h).astype(int), 0, h - 1); c = p['img'][tv, tu]
            if p['cut']: m &= c[..., 3] > 0.4
            l = b0 * (n[0] @ L) + b1 * (n[1] @ L) + b2 * (n[2] @ L); l = np.abs(l) if p['cut'] else np.clip(l, 0, 1); s = im[r0:r1 + 1, x0:x1 + 1]; s[m] = (c[..., :3] * (0.45 + 0.75 * l)[..., None])[m]; zb[r0:r1 + 1, x0:x1 + 1][m] = z[m]
    return np.clip(im, 0, 1)

os.makedirs(OUT, exist_ok=True); rows = []
for name in (ONLY or CAST):
    p = make(name, CAST[name]); t = CAST[name].get('tall', 1.75); rows.append(np.concatenate([draw(p, 18), draw(p, 200), draw(p, 20, top=(t - 0.36, t + 0.14))], 1))
    np.save(f'{OUT}/_{name}.npy', rows[-1])
