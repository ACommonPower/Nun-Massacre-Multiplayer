"""Makes Hynkel, the ranting little dictator of the 1940 comedy, on the plain body of a finished character (no packs needed):
   python3 hynkel.py <src/people>      writes hynkel.nmc there
New face, moustache, parted hair, plain uniform, breeches, boots and cap. No badges or symbols anywhere."""
import sys, io, struct, numpy as np
from PIL import Image, ImageFilter
OUT = sys.argv[1]; N = 1024

def load(path):
    b = open(path, 'rb').read(); o = 4
    def g(f):
        nonlocal o; v = struct.unpack_from('<' + f, b, o); o += struct.calcsize('<' + f); return v if len(v) > 1 else v[0]
    def s():
        nonlocal o; n = g('B'); o += n; return b[o - n:o].decode()
    bones = [(s(), g('b'), g('3f')) for _ in range(g('B'))]; parts = {}
    for _ in range(g('B')):
        name = s(); cut = g('?'); nv, nt = g('HH'); d = np.dtype([('v', '<f4', 3), ('n', 'i1', 3), ('uv', '<u2', 2), ('b', 'u1', 4), ('w', 'u1', 4)])
        a = np.frombuffer(b, d, nv, o); o += nv * d.itemsize; t = np.frombuffer(b, '<u2', nt * 3, o).reshape(-1, 3).astype(int); o += nt * 6; n = g('i'); im = Image.open(io.BytesIO(b[o:o + n])); o += n
        w = np.zeros((nv, len(bones))); [np.add.at(w, (np.arange(nv), a['b'][:, k]), a['w'][:, k] / 255.) for k in range(4)]
        parts[name] = dict(name=name, cut=cut, v=a['v'].astype(float), uv=a['uv'] / 65535., w=w / w.sum(1, keepdims=True), t=t, img=np.asarray(im.convert('RGBA' if cut else 'RGB')) / 255.)
    return bones, parts
def save(path, bones, parts):
    o = io.BytesIO(); S = lambda s: o.write(bytes([len(s)]) + s.encode()); o.write(b'NMC1' + struct.pack('<B', len(bones)))
    for n, p, at in bones: S(n); o.write(struct.pack('<b3f', p, *at))
    o.write(struct.pack('<B', len(parts)))
    for p in parts:
        used = np.unique(p['t']); new = np.full(len(p['v']), -1); new[used] = np.arange(len(used)); n = normals(p['v'], p['t'])
        S(p['name']); o.write(struct.pack('<BHH', p['cut'], len(used), len(p['t'])))
        for i in used:
            w = p['w'][i]; ix = np.argsort(-w)[:4]; x = w[ix] / w[ix].sum()
            o.write(struct.pack('<3f3b2H4B4B', *p['v'][i], *[int(127 * y) for y in n[i]], *[int(np.clip(y, 0, 1) * 65535) for y in p['uv'][i]], *[int(y) for y in ix], *[int(round(y * 255)) for y in x]))
        o.write(new[p['t']].astype('<u2').tobytes()); im = Image.fromarray((np.clip(p['img'], 0, 1) * 255).astype('uint8')); b = io.BytesIO()
        im.save(b, 'PNG', optimize=True) if p['cut'] or im.size[0] < 100 else im.save(b, 'JPEG', quality=90, subsampling=0); o.write(struct.pack('<I', len(b.getvalue()))); o.write(b.getvalue())
    open(path, 'wb').write(o.getvalue())
def normals(v, t):
    _, same = np.unique(v.round(4), axis=0, return_inverse=True); same = same.ravel(); q = v[t]; f = np.cross(q[:, 1] - q[:, 0], q[:, 2] - q[:, 0]); n = np.zeros((same.max() + 1, 3)); [np.add.at(n, same[t[:, k]], f) for k in range(3)]
    n = n[same]; return n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)

lum = lambda a: a[..., :3] @ [0.3, 0.59, 0.11]
smooth = lambda a, b, x: (lambda t: t * t * (3 - 2 * t))(np.clip((x - a) / (b - a), 0, 1))
mix = lambda a, c, m: a * (1 - m[..., None]) + np.asarray(c, float) * m[..., None]
def size(a, n): return np.asarray(Image.fromarray((np.clip(a, 0, 1) * 255).astype('uint8')).resize((n, n), Image.LANCZOS)) / 255.
def blur(a, r): return np.asarray(Image.fromarray((np.clip(a, 0, 1) * 255).astype('uint8')).filter(ImageFilter.GaussianBlur(r))) / 255.
def cloud(n, f, seed, octaves=4):
    r = np.random.default_rng(seed); o = np.zeros((n, n)); amp, tot = 1, 0
    for i in range(octaves): k = max(2, int(f * 2 ** i)); o += amp * np.asarray(Image.fromarray((r.random((k, k)) * 255).astype('uint8')).resize((n, n), Image.BICUBIC)) / 255; tot += amp; amp *= 0.55
    return o / tot
def grime(a, seed, much):
    n = a.shape[0]; a = mix(a, [0.13, 0.095, 0.06], np.clip((cloud(n, 5, seed) - 0.5) * 3.4, 0, 1) * much); return a * (0.86 + 0.28 * cloud(n, 40, seed + 1, 2))[..., None]
BAYER = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16 - 0.47
def old(a, sat=0.85, gain=0.95):
    """15-bit colour with the dots of 1998"""
    l = lum(a)[..., None]; a = np.clip((l + (a - l) * sat) * gain, 0, 1); n = a.shape[0]; return np.clip(np.round(np.clip(a + np.tile(BAYER, (n // 4 + 1, n // 4 + 1))[:n, :n, None] / 31, 0, 1) * 31) / 31, 0, 1)
def lay(p, n):
    """what point of the body every dot of the picture lies on"""
    m = np.zeros((n, n), bool); at = np.zeros((n, n, 3)); isle = np.zeros((n, n), int); lab = np.arange(len(p['v']))
    while True:
        new = lab.copy(); k = lab[p['t']].min(1); [np.minimum.at(new, p['t'][:, c], k) for c in range(3)]
        if (new == lab).all(): break
        lab = new
    for t in p['t']:
        u = p['uv'][t] * [n, -n] + [0, n]; x0, y0 = np.maximum(np.floor(u.min(0)).astype(int) - 1, 0); x1, y1 = np.minimum(np.ceil(u.max(0)).astype(int) + 1, n - 1); d = (u[1, 0] - u[0, 0]) * (u[2, 1] - u[0, 1]) - (u[2, 0] - u[0, 0]) * (u[1, 1] - u[0, 1])
        if abs(d) < 1e-9: continue
        X, Y = np.meshgrid(np.arange(x0, x1 + 1) + .5, np.arange(y0, y1 + 1) + .5); b = ((X - u[0, 0]) * (u[2, 1] - u[0, 1]) - (u[2, 0] - u[0, 0]) * (Y - u[0, 1])) / d; c = ((u[1, 0] - u[0, 0]) * (Y - u[0, 1]) - (X - u[0, 0]) * (u[1, 1] - u[0, 1])) / d
        k = (b >= -0.02) & (c >= -0.02) & (b + c <= 1.02); q = p['v'][t]; m[y0:y1 + 1, x0:x1 + 1] |= k; at[y0:y1 + 1, x0:x1 + 1][k] = ((1 - b - c)[..., None] * q[0] + b[..., None] * q[1] + c[..., None] * q[2])[k]; isle[y0:y1 + 1, x0:x1 + 1][k] = lab[t[0]]
    return m, at, isle, lab
def bleed(a, m, r):
    a, m = a.copy(), m.copy()
    for _ in range(r):
        s, k = np.zeros_like(a), np.zeros(m.shape)
        for d in ((0, 1), (0, -1), (1, 0), (-1, 0)): q = np.roll(m, d, (0, 1)); s += np.roll(a, d, (0, 1)) * q[..., None]; k += q
        g = ~m & (k > 0); a[g] = s[g] / k[g][:, None]; m |= g
    return a
def finer(p, longest, where):
    """cuts long triangles in two until there is enough to bend into another shape"""
    v, uv, w, T = list(p['v']), list(p['uv']), list(p['w']), [tuple(t) for t in p['t']]
    for _ in range(5):
        _, same = np.unique(np.array(v).round(4), axis=0, return_inverse=True); same = same.ravel(); cut, mid, new = set(), {}, []
        for t in T:
            for a, b in ((t[0], t[1]), (t[1], t[2]), (t[2], t[0])):
                if np.linalg.norm(v[a] - v[b]) > longest and where((v[a] + v[b]) / 2): cut.add(tuple(sorted((same[a], same[b]))))
        if not cut: break
        def half(a, b):
            k = tuple(sorted((a, b)))
            if k not in mid: mid[k] = len(v); v.append((v[a] + v[b]) / 2); uv.append((uv[a] + uv[b]) / 2); w.append((w[a] + w[b]) / 2)
            return mid[k]
        for t in T:
            e = [tuple(sorted((same[t[i]], same[t[(i + 1) % 3]]))) in cut for i in range(3)]; a, b, c = t
            if sum(e) == 3: x, y, z = half(a, b), half(b, c), half(c, a); new += [(a, x, z), (x, b, y), (z, y, c), (x, y, z)]
            elif sum(e) == 0: new.append(t)
            else:
                while not (e[0] and not e[2]): a, b, c = b, c, a; e = e[1:] + e[:1]
                x = half(a, b)
                if e[1]: y = half(b, c); new += [(a, x, y), (x, b, y), (a, y, c)]
                else: new += [(a, x, c), (x, b, c)]
        T = new
    p.update(v=np.array(v), uv=np.array(uv), w=np.array(w), t=np.array(T))

bones, base = load(OUT + '/nietzsche.nmc'); names = [b[0] for b in bones]; HEAD = names.index('head')
fit = np.array([0.93, 0.955, 0.95]); bones = [(n, p, tuple(np.array(a) * fit)) for n, p, a in bones]; at_ = {n: np.array(a) for n, _, a in bones}
for p in base.values(): p['v'] = p['v'] * fit
skin, eyes, suit, shoes, hair = (base[k] for k in ('skin', 'eyes', 'male_elegantsuit01', 'shoes04', 'short04'))
hs = skin['v'][skin['w'][:, HEAD] > 0.6]; a0, a1 = hs.min(0), hs.max(0); hd = a1 - a0; hc = (a0 + a1) / 2
def tube(rows, close=False):
    """rings of points, one under the other, as one skin"""
    k = len(rows[0]); T = []
    for i in range(len(rows) - 1):
        for j in range(k - 1): a = i * k + j; T += [(a, a + 1, a + k + 1), (a, a + k + 1, a + k)]
    return np.concatenate(rows), np.array(T)
def outward(v, t, c):
    q = v[t]; f = np.cross(q[:, 1] - q[:, 0], q[:, 2] - q[:, 0]); bad = (f * (q.mean(1) - c(q.mean(1)))).sum(1) < 0; t = t.copy(); t[bad] = t[bad][:, ::-1]; return t
def oneway(v, t, some, c):
    """turns a whole tube so that its outside looks out"""
    f = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]]); return t if (f * (v[t].mean(1) - c) * [1, 0, 1])[some].sum() > 0 else t[:, ::-1]
def part(name, v, uv, t, w, img): return dict(name=name, cut=False, v=np.array(v, float), uv=np.array(uv, float), t=np.array(t), w=w, img=img)
onhead = lambda n: np.eye(len(names))[[HEAD] * n]

# the face: narrower and softer below, big dark eyes, a pale, clean shave
def reshape(v):
    y = (v[:, 1] - a0[1]) / hd[1]; k = smooth(-0.05, 0.12, y); v = v.copy(); v[:, 0] = hc[0] + (v[:, 0] - hc[0]) * (1 - k * 0.09 * (1 - smooth(0.12, 0.42, y))); f = smooth(0.55, 0.85, (v[:, 2] - a0[2]) / hd[2])
    v[:, 2] -= 0.004 * f * np.exp(-((y - 0.1) / 0.07) ** 2) * k; return v
on = skin['w'][:, HEAD] > 0.3; skin['v'][on] = reshape(skin['v'][on])
m, at, isle, lab = lay(dict(skin, t=skin['t'][(skin['w'][skin['t']][:, :, HEAD] > 0.3).all(1)]), N); a = size(skin['img'], N); r = (at - a0) / hd; x, y, z = np.abs(r[..., 0] - 0.5) * 2, r[..., 1], r[..., 2]; g = lambda cx, cy, sx, sy, p=1: np.exp(-(((x - cx) / sx) ** 2 + ((y - cy) / sy) ** 2) ** p) * (z > 0.55) * m
l = lum(a)[..., None]; n = cloud(N, 60, 3, 3); a = np.where(m[..., None], a * 0.55 + l * np.array([1.12, 0.98, 0.86]) * 0.5, a)
shade = np.clip(np.exp(-((x - 0.42) / 0.26) ** 2 - ((y - 0.475) / 0.05) ** 2) * (z > 0.55) * m, 0, 1); a = mix(a, blur(a, 14) * np.array([0.88, 0.78, 0.74]), shade * 0.4)
rim = np.clip(g(0.40, 0.525, 0.21, 0.045, 2) - 0.75 * g(0.40, 0.515, 0.17, 0.022, 2), 0, 1); a = mix(a, [0.10, 0.07, 0.06], rim * 0.6)
arch = y - (0.572 + 0.035 * np.sin(np.clip((x - 0.14) / 0.5, 0, 1) * np.pi * 0.85)); a = mix(a, [0.055, 0.04, 0.035], np.clip(1.25 - np.abs(arch) / (0.017 - 0.007 * np.clip((x - 0.2) / 0.5, 0, 1)), 0, 1) * (x > 0.13) * (x < 0.68) * (z > 0.5) * m * (0.66 + 0.3 * n))
a = mix(a, [0.42, 0.2, 0.17], np.clip(g(0, 0.222, 0.26, 0.022, 2), 0, 1) * 0.55)
a = mix(a, a * 0.62, np.clip(g(0, 0.29, 0.11, 0.032, 2), 0, 1) * 0.8)
sx_ = (r[..., 0] - 0.5) * 2; sweep = 0.785 - 0.165 * smooth(0.40, -0.50, sx_) + 0.012 * np.sin(sx_ * 23); lock = np.clip((y - sweep) / 0.012, 0, 1) * (z > 0.45) * m * (sx_ < 0.46); strands = 0.55 + 0.9 * cloud(N, 200, 8, 1); a = mix(a, np.array([0.06, 0.05, 0.047]) * strands[..., None], lock)
skin['img'] = old(size(blur(a, 1.3), 384)); eyes['img'] = old(np.clip(eyes['img'] * np.array([0.75, 0.9, 1.15]) * 1.05, 0, 1))

# the moustache: a little square brush right under the nose
def front(px, py):
    d = (hs2[:, 0] - px) ** 2 + (hs2[:, 1] - py) ** 2; i = np.argsort(d)[:4]; w = 1 / (d[i] + 1e-6); return (hs2[i, 2] * w).sum() / w.sum()
hs2 = skin['v'][(skin['w'][:, HEAD] > 0.6) & (skin['v'][:, 2] > a0[2] + 0.6 * hd[2])]; U, K = 6, 4; V, T = [], []
top, low, half = a0[1] + 0.322 * hd[1], a0[1] + 0.258 * hd[1], 0.112 * hd[0]
for i in range(U + 1):
    u = -1 + 2 * i / U
    for j in range(K + 1):
        t = j / K; px = hc[0] + u * half * (1 + 0.14 * t); py = top + (low - top) * t; V.append([px, py, max(front(px, py), front(hc[0], py) - 0.004) + [0.0015, 0.0075, 0.0095, 0.009, 0.001][j] * (1 - 0.35 * u ** 4)]); T.append([i / U, 1 - t])
F = [q for i in range(U) for j in range(K) for p in [i * (K + 1) + j] for q in ((p, p + 1, p + K + 2), (p, p + K + 2, p + K + 1))]; V = np.array(V); F = outward(V, np.array(F), lambda q: hc * [1, 0, 1] + q * [0, 1, 0]); yy, xx = np.mgrid[0:64, 0:64] / 64; rr = np.random.default_rng(9).random(64)
brush = part('brush', V, T, F, onhead(len(V)), old(np.array([0.075, 0.055, 0.045])[None, None] * (0.5 + 1.1 * rr[(xx * 63).astype(int)])[..., None]))

# the uniform: a belted tunic over breeches and high boots, all from one suit
finer(suit, 0.092, lambda q: q[1] < 0.80 and abs(q[0]) < 0.3); finer(suit, 0.06, lambda q: 0.93 < q[1] < 1.07 and abs(q[0]) < 0.2); finer(suit, 0.06, lambda q: 1.33 < q[1] and 0.05 < q[0] < 0.13); v, w = suit['v'], suit['w']; _, _, _, lab = lay(suit, 64); legs = np.isin(lab, [lab[i] for i in np.where(v[:, 1] < 0.7)[0]])
def axis(q, s):
    k, f, h = at_['calf' + s], at_['foot' + s], at_['thigh' + s]; o = np.empty((len(q), 3))
    for i, p in enumerate(q): A, B = (f, k) if p[1] < k[1] else (k, h); o[i] = A + (B - A) * (p[1] - A[1]) / (B[1] - A[1])
    return o
knee = at_['calf_l'][1]
for s, sg in (('_l', -1), ('_r', 1)):
    i = np.where(legs & (v[:, 0] * sg > 0.0005))[0]; c = axis(v[i], s); d = (v[i] - c) * [1, 0, 1]; h = v[i][:, 1]; shaft = 1 - smooth(knee - 0.035, knee + 0.015, h); r_ = np.maximum(np.hypot(d[:, 0], d[:, 2]), 1e-6); want = 0.054 + 0.014 * np.exp(-((h - 0.31) / 0.09) ** 2) + 0.007 * smooth(0.36, 0.45, h) + 0.007 * smooth(0.13, 0.07, h)
    d2 = d * (want / r_)[:, None]; d = d * (1 - shaft)[:, None] + d2 * shaft[:, None]; tight = np.exp(-((h - knee - 0.05) / 0.045) ** 2) * (1 - shaft); d *= (1 - 0.28 * tight)[:, None]
    puff = np.exp(-((h - 0.665) / 0.095) ** 2); side = np.clip(d[:, 0] * sg / 0.07, 0, 1); d[:, 0] += sg * 0.062 * puff * side; v[i] = c + d
trunk = ~legs & (np.abs(v[:, 0]) < 0.24) & (w[:, [k for k, b in enumerate(names) if 'arm' in b or 'hand' in b]].sum(1) < 0.4); WAIST = 1.0; mid = np.array([0, 0, (v[trunk & (np.abs(v[:, 1] - WAIST) < 0.08)][:, 2].min() + v[trunk & (np.abs(v[:, 1] - WAIST) < 0.08)][:, 2].max()) / 2])
i = np.where(trunk)[0]; h = v[i][:, 1]; k = 1 - 0.115 * np.exp(-((h - WAIST) / 0.075) ** 2) + 0.05 * (1 - smooth(0.82, 0.93, h)); v[i, 0] *= k; v[i, 2] = mid[2] + (v[i, 2] - mid[2]) * k

# the skirt of the tunic: near the belt it goes with the hips, in front it lies down on the thighs, all in smooth steps
_, sm = np.unique(v.round(4), axis=0, return_inverse=True); sm = sm.ravel(); TH = [names.index('thigh_l'), names.index('thigh_r')]; other = [i for i, b in enumerate(names) if b.startswith(('thigh', 'calf', 'foot', 'ball'))]
soft = np.where(trunk & (v[:, 1] < 1.2))[0]; ww = np.zeros((sm.max() + 1, len(names))); ww[sm] = w; ww[:, names.index('pelvis')] += ww[:, other].sum(1); ww[:, other] = 0; nb = [set() for _ in range(sm.max() + 1)]; [nb[sm[a_]].add(sm[b_]) for t in suit['t'][trunk[suit['t']].all(1)] for a_ in t for b_ in t if a_ != b_]; own = np.unique(sm[soft])
for _ in range(8): nw = ww.copy(); nw[own] = [0.5 * ww[k] + 0.5 * ww[list(nb[k])].mean(0) if nb[k] else ww[k] for k in own]; ww = nw
fade = 1 - smooth(1.1, 1.2, v[soft, 1]); w[soft] = w[soft] * (1 - fade)[:, None] + ww[sm[soft]] * fade[:, None]; T = smooth(1.0, 0.86, v[soft, 1]) * (0.18 + 0.82 * smooth(mid[2] - 0.05, mid[2] + 0.07, v[soft, 2])); sd = smooth(-0.07, 0.07, v[soft, 0]); w[soft] *= (1 - T)[:, None]; w[soft, TH[0]] += T * (1 - sd); w[soft, TH[1]] += T * sd
k = np.where(legs, smooth(0.755, 0.83, v[:, 1]), 0); v[:, 0] *= 1 - 0.13 * k; v[:, 2] = mid[2] + (v[:, 2] - mid[2]) * (1 - 0.20 * k)
m, at, isle, lab = lay(suit, N); X, Y, Z = at[..., 0], at[..., 1], at[..., 2]; raw = size(suit['img'], N); light = np.clip(blur(raw, 5) @ [0.33, 0.33, 0.34] / 0.075, 0.6, 1.5); leg = np.isin(isle, np.unique(lab[legs])) & m; fold = cloud(N, 12, 21); fine = cloud(N, 160, 22, 1)
isl = {k: v[lab == k] for k in np.unique(lab)}; shirt = np.isin(isle, [k for k, q in isl.items() if q[:, 1].min() > 1.1 and np.abs(q[:, 0]).max() < 0.09]) & m; cuff = np.isin(isle, [k for k, q in isl.items() if len(q) < 8 and np.abs(q[:, 0]).min() > 0.3]) & m; arm = np.isin(isle, [k for k, q in isl.items() if len(q) >= 8 and np.abs(q[:, 0]).min() > 0.12 and q[:, 1].min() > 0.9]) & m; tunic = m & ~leg & ~shirt & ~cuff; face_ = tunic & ~arm & (Z > mid[2] + 0.02)
CLOTH = np.array([0.45, 0.44, 0.395]); a = np.ones((N, N, 3)) * CLOTH * (0.72 + 0.5 * fold + 0.10 * (fine - 0.5))[..., None] * (0.8 + 0.2 * light)[..., None]
line = lambda d, w: np.clip(1.4 - np.abs(d) / w, 0, 1)
a = mix(a, a * 0.80, leg.astype(float)); a = mix(a, a * 0.72, line(np.abs(X) - at_['calf_r'][0] - 0.075, 0.012) * leg * (Y > knee) * 0)
boot = leg & (Y < knee - 0.004); shine = np.exp(-((Z - 0.075) / 0.018) ** 2) * 0.16 + 0.05 * cloud(N, 7, 25); a = mix(a, 0, boot.astype(float)); a += boot[..., None] * (np.array([0.052, 0.046, 0.044]) + shine[..., None] * 0.9); a = mix(a, [0.02, 0.018, 0.018], line(Y - (knee - 0.012), 0.004) * leg)
a = mix(a, [0.66, 0.64, 0.57], shirt * (np.ones_like(X))); tie = shirt & (np.abs(X) < 0.015 + 0.010 * smooth(1.42, 1.2, Y)) & (Y < 1.415) & (Z > 0.03); a = mix(a, np.array([0.05, 0.05, 0.055]), tie.astype(float)); a = mix(a, np.array([0.03, 0.03, 0.033]), (tie & (np.abs(Y - 1.385) < 0.006)).astype(float)); a = mix(a, [0.6, 0.58, 0.52], cuff.astype(float))
a = mix(a, a * 0.62, line(X - 0.006, 0.0022) * face_ * (Y < 1.2) * 0.9)
for by in (0.915, 1.075, 1.155): d = np.hypot(X + 0.012, Y - by) / 0.0105; a = mix(a, [0.12, 0.1, 0.06], np.clip((1.35 - d) * 6, 0, 1) * face_); a = mix(a, np.array([0.62, 0.5, 0.24]) , np.clip((1.0 - d) * 6, 0, 1) * face_)
def pocket(cx, cy, w_, h_, flap):
    global a
    for s in (-1, 1):
        dx, dy = X - s * cx, Y - cy; inn = (np.abs(dx) < w_) & (np.abs(dy) < h_); out = (np.abs(dx) < w_ + 0.003) & (np.abs(dy) < h_ + 0.003); a = mix(a, a * 0.55, (out & ~inn & face_) * 1.0); f = np.abs(dy - h_ + flap - 0.006 * np.cos(dx / w_ * np.pi)) < 0.0022; a = mix(a, a * 0.5, (f & inn & face_) * 1.0); a = mix(a, a * 0.85, (inn & face_ & (np.abs(dx) < 0.004) & (dy < h_ - flap)) * 0.8)
        d = np.hypot(dx, dy - h_ + flap - 0.001) / 0.0065; a = mix(a, [0.58, 0.47, 0.23], np.clip((1 - d) * 5, 0, 1) * face_)
pocket(0.092, 1.235, 0.036, 0.040, 0.024); pocket(0.105, 0.895, 0.045, 0.048, 0.03)
a = mix(a, a * 0.6, line(Y - 0.848, 0.004) * tunic * ~arm); a = mix(a, a * 0.62, line(np.hypot(X, 0) - 0, 0.0018) * tunic * ~arm * (Z < mid[2]) * (Y < 0.99))
ha = {s: at_['hand' + s] for s in ('_l', '_r')}; wr = np.minimum(*[np.linalg.norm(at - ha[s], axis=-1) for s in ha]); a = mix(a, a * 0.55, line(wr - 0.105, 0.004) * arm)
suit['img'] = old(size(blur(bleed(grime(a, 201, 0.32), m, 24), 1.4), 384)); suit['name'] = 'uniform'

# belt, buckle and the strap over the right shoulder: real leather, laid round the tunic
P_ = suit['t'][(~legs & trunk)[suit['t']].all(1)]; BC = np.array([[i, j, 6 - i - j] for i in range(7) for j in range(7 - i)]) / 6; Q = np.einsum('bk,nkd->nbd', BC, v[P_]).reshape(-1, 3); QW = np.einsum('bk,nkd->nbd', BC, w[P_]).reshape(-1, len(names)); fn = np.cross(v[P_][:, 1] - v[P_][:, 0], v[P_][:, 2] - v[P_][:, 0]); QN = np.repeat(fn / np.maximum(np.linalg.norm(fn, axis=1, keepdims=True), 1e-12), len(BC), 0)
CT = suit['t'][(~legs)[suit['t']].all(1)]
def hit(o, d, p=None, far=0.3):
    """where a line from inside comes out of the cloth (or the skin), and which bones move that spot"""
    T_ = CT if p is None else p['t']; q_ = (v if p is None else p['v'])[T_]; W_ = w if p is None else p['w']; e1, e2 = q_[:, 1] - q_[:, 0], q_[:, 2] - q_[:, 0]; h = np.cross(np.broadcast_to(d, e2.shape), e2); a = (e1 * h).sum(1); a = np.where(np.abs(a) < 1e-12, 1e-12, a); q = o - q_[:, 0]; u = (q * h).sum(1) / a; c = np.cross(q, e1); k_ = (c @ d) / a; t = (e2 * c).sum(1) / a
    g = np.where((u > -0.02) & (k_ > -0.02) & (u + k_ < 1.02) & (t > 0) & (t < far))[0]
    if not len(g): return None
    g = g[t[g].argmax()]; b_ = np.clip([1 - u[g] - k_[g], u[g], k_[g]], 0, 1); return t[g], b_ @ W_[T_[g]] / b_.sum()
near = lambda q: QW[((Q - q) ** 2).sum(1).argmin()]
G = 24; R_ = []; UV = []
girth = lambda y, a_: [hit(np.array([0, y, mid[2]]), np.array([np.sin(a_ + e), 0, np.cos(a_ + e)]), far=0.19) for e in (-0.09, 0, 0.09)]; bw = []
for y, dy, o, tv in ((WAIST + 0.021, -0.001, -0.006, 1), (WAIST + 0.021, 0, 0.008, 0.92), (WAIST - 0.021, 0, 0.008, 0.58), (WAIST - 0.021, 0.001, -0.006, 0.5)):
    g_ = [girth(y, 2 * np.pi * (j % G) / G) for j in range(G + 1)]; rd = [0.8 * max(x_[0] for x_ in k) + 0.2 * k[1][0] for k in g_]; R_.append(np.array([[np.sin(2 * np.pi * j / G) * (rd[j] + o), y + dy, mid[2] + np.cos(2 * np.pi * j / G) * (rd[j] + o)] for j in range(G + 1)])); bw += [k[1][1] for k in g_]; UV += [[0, tv]] * (G + 1)
bv, bt = tube(R_); UV = [[(j % (G + 1)) / G, u[1]] for j, u in enumerate(UV)]; bt = oneway(bv, bt, (bt.min(1) >= G + 1) & (bt.max(1) < 3 * (G + 1)), [0, WAIST, mid[2]]); bw = np.array(bw)
zf = R_[1][0][2] + 0.0035; b0 = len(bv); bu = np.array([[sx * 0.029, WAIST + sy * 0.026, zf - (0.004 if e else 0)] for e in (0, 1) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]); bf = [(0, 1, 2), (0, 2, 3)] + [q for i in range(4) for j in [(i + 1) % 4] for q in ((i, i + 4, j + 4), (i, j + 4, j))]; bf = outward(bu, np.array(bf), lambda q: np.tile([0, WAIST, zf - 0.02], (len(q), 1)))
bv = np.concatenate([bv, bu]); bt = np.concatenate([bt, bf + b0]); UV += [[0.02 + 0.2 * (sx > 0), 0.02 + 0.2 * (sy > 0)] for e in (0, 1) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]; bw = np.concatenate([bw, np.tile(near([0, WAIST, zf]), (8, 1))])
sx = 0.080; col = Q[np.abs(Q[:, 0] - sx) < 0.02]; ytop = col[:, 1].max(); zt = col[col[:, 1] > ytop - 0.02][:, 2].mean(); yc = ytop - 0.05
def onto(x_, y_, sg): o = np.array([x_, y_, mid[2]]); d = np.array([0, 0, sg * 1.]); a_ = [hit(o + [i * 0.012, j * 0.012, 0], d) for i in (0, -1, 1) for j in (0, -1, 1)]; a_ = [k for k in a_ if k]; return o + d * (max(k[0] for k in a_) + 0.006), a_[0][1]
def over(x_, an): o = np.array([x_, yc, zt]); d = np.array([0, np.sin(an), np.cos(an)]); k = hit(o, d); return o + d * (k[0] + 0.009), k[1]
def run(sg):
    A_, B_ = np.array([-0.105, WAIST + 0.018]), np.array([sx, yc]); d = (B_ - A_) / np.linalg.norm(B_ - A_); pr = np.array([-d[1], d[0]]) * 0.013; o = []
    for i in range(9): c = A_ + (B_ - A_) * i / 9; o += [onto(*(c + pr), sg), onto(*(c - pr), sg)]
    return o
arc = [q for an in np.radians(np.linspace(14, 166, 8)) for q in (over(sx - 0.013, an), over(sx + 0.013, an))]
sL = run(1) + arc + [q for i in range(8, -1, -1) for q in run(-1)[2 * i:2 * i + 2]]; sW = np.array([k[1] for k in sL]); sL = np.array([k[0] for k in sL]);
n2 = len(sL) // 2; mL = (sL[::2] + sL[1::2]) / 2; al_ = np.gradient(mL, axis=0); cr_ = np.cross(al_, sL[1::2] - sL[::2]); cr_ /= np.linalg.norm(cr_, axis=1, keepdims=True); core = np.c_[mL[:, 0] * 0.6, np.minimum(mL[:, 1], yc), np.full(n2, (mid[2] + zt) / 2)]; cr_ *= np.sign((cr_ * (mL - core)).sum(1))[:, None]
sL = np.stack([sL[::2] - cr_ * 0.016, sL[::2], sL[1::2], sL[1::2] - cr_ * 0.016], 1).reshape(-1, 3); sW = np.repeat(sW.reshape(n2, 2, -1), 2, 1).reshape(len(sL), -1)
st = np.array([q for i in range(n2 - 1) for e in range(3) for a_ in [4 * i + e] for q in ((a_, a_ + 1, a_ + 5), (a_, a_ + 5, a_ + 4))]); f = np.cross(sL[st[:, 1]] - sL[st[:, 0]], sL[st[:, 2]] - sL[st[:, 0]]); st = st if (f * cr_[st[:, 0] // 4])[(st.min(1) % 4 == 1)].sum() > 0 else st[:, ::-1]
UV += [[i / (n2 - 1), [0.51, 0.55, 0.95, 0.99][e]] for i in range(n2) for e in range(4)]; st = st + len(bv); bv = np.concatenate([bv, sL]); bt = np.concatenate([bt, st]); bw = np.concatenate([bw, sW])
# the shirt collar: closes the gap between the neck and the jacket
_, one = np.unique(v.round(4), axis=0, return_inverse=True); one = one.ravel(); ed = {(one[a_], one[b_]): (a_, b_) for t in suit['t'] for a_, b_ in ((t[0], t[1]), (t[1], t[2]), (t[2], t[0]))}; rim_ = [i for k, i in ed.items() if k[::-1] not in ed and min(v[i[0]][1], v[i[1]][1]) > at_['neck_01'][1] - 0.07 and max(abs(v[i[0]][0]), abs(v[i[1]][0])) < 0.09]
line_ = np.concatenate([v[a_] + (v[b_] - v[a_]) * np.linspace(0, 1, 12)[:, None] for a_, b_ in rim_]); nc = np.array([0, 0, line_[:, 2].mean() - 0.008]); M_ = 14; cr, cw = [[], [], [], []], [[], [], [], []]
la = np.arctan2(line_[:, 0] - nc[0], line_[:, 2] - nc[2]); skinw = lambda q: skin['w'][((skin['v'] - q) ** 2).sum(1).argmin()]
for j in range(M_ + 1):
    t = 2 * np.pi * (j % M_) / M_; d = np.array([np.sin(t), 0, np.cos(t)]); e_ = np.abs((la - t + np.pi) % (2 * np.pi) - np.pi); o = line_[e_.argmin()]; ro = np.linalg.norm((o - nc) * [1, 0, 1]); up_ = 0.021 - 0.012 * np.exp(-(((t + np.pi) % (2 * np.pi) - np.pi) / 0.45) ** 2); rn = [max((hit(nc + [0, o[1] + h_, 0], d, skin) or (0.05,))[0] for h_ in (dy - 0.008, dy, dy + 0.008)) for dy in (up_, 0.004)]
    for k_, (h_, r_) in enumerate(((up_ - 0.002, rn[0] + 0.0015), (up_, rn[0] + 0.005), (0.003, max(rn[1] + 0.008, ro * 0.96)), (-0.016, max(rn[1] + 0.004, ro - 0.004)))): q = nc + [0, o[1] + h_, 0] + d * r_; cr[k_].append(q); cw[k_].append(skinw(q) if k_ < 2 else near(q))
kv, kt = tube([np.array(q) for q in cr]); kt = oneway(kv, kt, kt.min(1) >= M_ + 1, nc); UV += [[0.42 + 0.5 * j / M_, [0.36, 0.34, 0.12, 0.05][k_]] for k_ in range(4) for j in range(M_ + 1)]; bt = np.concatenate([bt, kt + len(bv)]); bv = np.concatenate([bv, kv]); bw = np.concatenate([bw, *[np.array(q) for q in cw]])
yy, xx = np.mgrid[0:128, 0:128] / 128; le = np.array([0.105, 0.06, 0.035])[None, None] * (0.75 + 0.6 * cloud(128, 8, 5))[..., None]; e_ = np.abs(((1 - yy) - 0.5) / 0.5 - 0.5); le = mix(le, [0.22, 0.15, 0.09], (np.abs(e_ - 0.37) < 0.02) * ((xx * 42) % 1 < 0.55) * (yy < 0.5) * 0.8); le = mix(le, le * 0.5, (e_ > 0.45) * (yy < 0.5) * 1.0); br = np.array([0.56, 0.45, 0.22])[None, None] * (0.8 + 0.4 * cloud(128, 14, 6))[..., None]; q = (yy > 0.76) & (xx < 0.24); le = np.where(q[..., None], br, le); fx, fy = (xx - 0.02) / 0.2, ((1 - yy) - 0.02) / 0.2; le = mix(le, [0.2, 0.15, 0.07], (q & (np.maximum(np.abs(fx - .5), np.abs(fy - .5)) < 0.36) & (np.maximum(np.abs(fx - .5), np.abs(fy - .5)) > 0.29)) * 1.0)
le = np.where(((yy > 0.56) & (xx > 0.34))[..., None], np.array([0.62, 0.60, 0.535])[None, None] * (0.82 + 0.3 * cloud(128, 10, 12))[..., None], le)
belt = part('belt', bv, UV, bt, bw, old(grime(le, 31, 0.2)))

# the sleeves end in lining, so nobody looks through them
_, one = np.unique(v.round(4), axis=0, return_inverse=True); one = one.ravel(); ed = {(one[a_], one[b_]): (a_, b_) for t in suit['t'] for a_, b_ in ((t[0], t[1]), (t[1], t[2]), (t[2], t[0]))}; open_ = [i for k, i in ed.items() if k[::-1] not in ed and min(abs(v[i[0]][0]), abs(v[i[1]][0])) > 0.2 and v[i[0]][1] > 0.8]; new_ = []
for sg in (-1, 1):
    e_ = [i for i in open_ if v[i[0]][0] * sg > 0]; ids = np.array([i[0] for i in e_]); c = v[ids].mean(0); up_ = at_['lowerarm_l' if sg < 0 else 'lowerarm_r'] - c; c = c + up_ / np.linalg.norm(up_) * 0.012; k = len(suit['v']); suit['v'] = np.vstack([suit['v'], c]); suit['uv'] = np.vstack([suit['uv'], suit['uv'][ids[0]]]); suit['w'] = np.vstack([suit['w'], w[ids].mean(0)]); new_ += [(b_, a_, k) for a_, b_ in e_]; print('sleeve', len(e_))
suit['t'] = np.vstack([suit['t'], np.array(new_)])

# the cap: band, wide soft top, shining peak; nothing on it but a cord and two buttons
under = np.concatenate([hair['v'], hs]); lowy = a0[1] + 0.755 * hd[1]; hz = (under[:, 2].min() + a1[2] - 0.028) / 2 - 0.002
def ring(y, ang):
    d = np.array([np.sin(ang), np.cos(ang)]); k = under[np.abs(under[:, 1] - y) < 0.022]; q = k[:, [0, 2]] - [hc[0], hz]; q = q[(q @ d) > 0]; al = q @ d / np.maximum(np.linalg.norm(q, axis=1), 1e-9); q = q[al > np.cos(np.radians(16))]; return np.linalg.norm(q, axis=1).max() if len(q) else 0.08
C = 20; ang = [np.pi + 2 * np.pi * j / C for j in range(C + 1)]; rb = np.array([max(ring(lowy, t), ring(lowy + 0.02, t)) for t in ang[:-1]]); rb = np.maximum(rb, (np.roll(rb, 1) + np.roll(rb, -1)) / 2); rb = (np.roll(rb, 1) + 2 * rb + np.roll(rb, -1)) / 4 + 0.006; rb = np.append(rb, rb[0]); tilt = lambda a_, q: 0.016 * np.cos(a_) * q
rows, cu = [], []
for h_, g_, tv in ((-0.003, -0.004, 0.27), (0, 0, 0.28), (0.031, 0.001, 0.46), (0.033, 0.005, 0.48), (0.054, 0.027, 0.62), (0.066, 0.031, 0.72), (0.074, 0.022, 0.80), (0.079, -0.03, 0.92), (0.082, -0.2, 1.0)):
    rows.append(np.array([[hc[0] + np.sin(t) * max(0, rb[j] + g_), lowy + h_ + max(0, h_ - 0.03) / 0.047 * tilt(t, min(1, max(0, rb[j] + g_) / rb[j])), hz + np.cos(t) * max(0, rb[j] + g_)] for j, t in enumerate(ang)])); cu += [[j / C, tv] for j in range(C + 1)]
cv, ct = tube(rows); keep = [k for k, t in enumerate(ct) if np.linalg.norm(np.cross(cv[t[1]] - cv[t[0]], cv[t[2]] - cv[t[0]])) > 1e-9]; ct = outward(cv, ct[keep], lambda q: np.tile([hc[0], lowy + 0.03, hz], (len(q), 1))); D = 8; pe = []; pu = []
for k in range(4):
    for j in range(D + 1): t = np.radians(-62 + 124 * j / D); r0 = np.interp((t - np.pi) % (2 * np.pi) + np.pi, ang, rb); s = k / 3; e = np.cos((j / D - 0.5) * np.pi) ** 0.6; pe.append([hc[0] + np.sin(t) * (r0 + 0.001 + 0.030 * s * e), lowy + 0.003 - (0.020 * s ** 1.4 + 0.004 * s) * (0.4 + 0.6 * e), hz + np.cos(t) * (r0 + 0.001 + 0.048 * s * e)]); pu.append([j / D, 0.22 - 0.2 * s])
pe = np.array(pe); pt = np.array([q for i in range(3) for j in range(D) for a_ in [i * (D + 1) + j] for q in ((a_, a_ + 1, a_ + D + 2), (a_, a_ + D + 2, a_ + D + 1))]); q = pe[pt]; f = np.cross(q[:, 1] - q[:, 0], q[:, 2] - q[:, 0]); pt[f[:, 1] < 0] = pt[f[:, 1] < 0][:, ::-1]; o1 = len(cv); o2 = o1 + len(pe); cv = np.concatenate([cv, pe, pe - [0, 0.0018, 0]]); ct = np.concatenate([ct, pt + o1, pt[:, ::-1] + o2]); cu += pu + pu
n_ = 256; yy, xx = np.mgrid[0:n_, 0:n_] / n_; vv = 1 - yy; c = np.ones((n_, n_, 3)) * CLOTH * (0.74 + 0.5 * cloud(n_, 9, 41))[..., None]; c = mix(c, c * 0.55, line(vv - 0.72, 0.008)); band = (vv > 0.25) & (vv < 0.47); c = mix(c, CLOTH * 0.42 * (0.8 + 0.4 * cloud(n_, 20, 42))[..., None], band * 1.0); peak = vv < 0.25; c = np.where(peak[..., None], np.array([0.045, 0.042, 0.042]) + (np.exp(-((vv - 0.12) / 0.035) ** 2) * 0.26 * np.exp(-((xx - 0.42) / 0.2) ** 2))[..., None], c)
fr = np.abs(xx - 0.5); cord = band & (np.abs(vv - 0.315) < 0.016) & (fr < 0.185); c = mix(c, np.array([0.55, 0.44, 0.22]), cord * (0.55 + 0.45 * (((xx * 90 + vv * 60) % 1) < 0.6))); d = np.hypot((fr - 0.19) * 1.6, vv - 0.315) / 0.028; c = mix(c, [0.6, 0.49, 0.25], np.clip((1 - d) * 5, 0, 1) * band)
cap = part('cap', cv, cu, ct, onhead(len(cv)), old(grime(c, 43, 0.2)))

# the hair: black, parted at the side, flat over the forehead; what is under the cap is left out
im = hair['img']; al = im[..., 3] > 0.42; l = lum(im); hair['img'] = np.dstack([old(np.clip(np.array([0.055, 0.045, 0.042])[None, None] * np.clip(l / np.median(l[al]), 0.3, 2.4)[..., None], 0, 1)), al.astype(float)]); hv = hair['v']; mean = hv[hair['t']][:, :, 1].mean(1); q = hv[hair['t']].mean(1); hair['t'] = hair['t'][(mean < lowy + 0.012) & ~((q[:, 1] < a0[1] + 0.495 * hd[1]) & (q[:, 2] > a0[2] + 0.50 * hd[2]))]
k = (np.abs(skin['v'][:, 0]) > 0.07) & (skin['v'][:, 1] > 1.28) & (skin['v'][:, 1] < 1.425); skin['t'] = skin['t'][~k[skin['t']].any(1)]
shoes['img'] = old(np.clip(0.03 + size(shoes['img'], 128) * 0.35, 0, 0.13)); shoes['name'] = 'boots'
parts = [skin, eyes, suit, shoes, hair, brush, belt, cap]; save(OUT + '/hynkel.nmc', bones, parts); print('hynkel', sum(len(p['t']) for p in parts), 'triangles', {p['name']: len(p['t']) for p in parts})
