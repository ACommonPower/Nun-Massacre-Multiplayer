# Who there is: build, skin, clothes and what has happened to them. Runs inside build.py.
C_ = 'sys/clothes/'; H_ = 'sys/hair/'
def cloth(path, n=512, ao=True):
    a = arr(SRC + '/' + path + '_diffuse.png', 1024)
    if ao and os.path.exists(SRC + '/' + path + '_ao.png'): a = a * (0.35 + 0.65 * arr(SRC + '/' + path + '_ao.png', 1024))
    return a
def tee(path, colour, jeans=(1, 1, 1), seed=1, dirt=0.5, blood=0.0, extra=None, shirt=None):
    """the blue shirts with a print on them become plain, worn ones; the jeans keep their own cloth"""
    def f(w):
        a = cloth(path); h = a.max(-1) - a.min(-1); m = box(1024, *(shirt or [(0, 0, 1, 0.455), (0.72, 0.455, 1, 0.9)])); a = recolour(a, m, colour)
        if extra is not None: a = extra(a, m)
        a = a * (m[..., None] + (1 - m[..., None]) * np.asarray(jeans)); return shrink(grime(a, seed, dirt, blood), 512)
    return f
def plain(path, fn=None, seed=1, dirt=0.5, blood=0.0):
    def f(w):
        a = cloth(path); a = fn(a) if fn else a; return shrink(grime(a, seed, dirt, blood), 512)
    return f
def hair(path, tint=(1, 1, 1), n=256, power=1.0):
    def f(w):
        a = arr(SRC + '/' + path, n, 'RGBA'); l = lum(a)[..., None]; c = np.asarray(tint); rgb = a[..., :3] ** power * c if c.max() <= 3 else a[..., :3]; al = (a[..., 3] > 0.42).astype(float)
        rgb = np.where(al[..., None] > 0, rgb, blur(rgb, 4)); return np.dstack([np.clip(rgb, 0, 1), al])
    return f
def dyed(path, colour, n=256):
    """hair of another colour with its own shine"""
    def f(w):
        a = arr(SRC + '/' + path, n, 'RGBA'); l = lum(a); al = a[..., 3] > 0.42; b = np.median(l[al]); rgb = np.asarray(colour)[None, None] * np.clip(l / b, 0.25, 2.2)[..., None]; return np.dstack([np.clip(rgb, 0, 1), al.astype(float)])
    return f
def shoe(tint=(1, 1, 1), n=1): return lambda w: shrink(grime(arr(f'{SRC}/{C_}shoes0{n}/shoes0{n}_diffuse.png', 256) * np.asarray(tint), 3, 0.7), 128)

# faces: the parts of the skin picture where eyes, mouth and cheeks are (2048 dots; found by looking)
def face(pale=0.0, dirt=0.35, blood=0.0, seed=5, scalp=(0.1, 0.07, 0.05), hairline=0.86, stubble=0.0, moustache=None, lips=None, rings=0.35, paint=None, bald=False):
    """at: where on the head a dot is, 0..1 across, up and to the front"""
    def f(skin, at, inside):
        s = skin.copy(); x, y, z = np.abs(at[..., 0] - 0.5) * 2, at[..., 1], at[..., 2]; l = lum(s)[..., None]; n = cloud(*s.shape[:2], 90, seed, 2)
        if pale: s = s * (1 - pale) + (l * np.array([1.0, 0.95, 0.88])) * pale
        if not bald: m = np.clip(np.maximum((y - hairline - 0.1 * x ** 2 * -1) * 18, np.minimum((0.52 - z) * 14, (y - 0.38) * 9)), 0, 1) * inside; m *= ~((x > 0.8) & (y < 0.62) & (z > 0.3)); s = mix(s, np.asarray(scalp), m * 0.93)
        if stubble: m = np.clip((0.33 - y) * 9, 0, 1) * np.clip((z - 0.42) * 7, 0, 1) * inside; s = mix(s, np.asarray(scalp), m * stubble * (0.55 + 0.6 * n))
        if moustache: m = np.clip(1.1 - np.abs(y - 0.292 + 0.16 * x ** 1.5) / 0.026, 0, 1) * (x < 0.36) * (z > 0.6) * inside; m = np.asarray(Image.fromarray((m * 255).astype('uint8')).filter(ImageFilter.GaussianBlur(3))) / 255.; s = mix(s, np.asarray(moustache) * 1, np.clip(m * 1.5, 0, 1) * (0.75 + 0.35 * n))
        if rings: m = np.exp(-(((x - 0.42) / 0.24) ** 2 + ((y - 0.475) / 0.055) ** 2) * 1.4) * (z > 0.55) * inside; s = mix(s, s * np.array([0.42, 0.3, 0.32]), np.clip(m, 0, 1) * rings)
        if lips is not None: m = np.exp(-((x / 0.3) ** 2 + ((y - 0.228) / 0.032) ** 2) ** 2) * (z > 0.65) * inside; s = mix(s, lum(s)[..., None] * np.asarray(lips) * 1.8, np.clip(m, 0, 1) * 0.75)
        if paint: s = paint(s, x, y, z, inside)
        return grime(s, seed, dirt, blood)
    return f

Y = 'universal-female-young-'; M = 'universal-male-young-'; O = 'universal-male-old-'
def custom(fn, tex, want, **o): return (fn, tex, want, o)

def sack(B, W):
    """a feed sack pulled over the head and tied at the neck"""
    hb = W[:, BONES.index('head')] > 0.6; h = B.v[:13380][hb[:13380]]; c = (h.max(0) + h.min(0)) / 2; r = (h.max(0) - h.min(0)) / 2; top = h[:, 1].max(); low = h[:, 1].min() - 0.42; V, T, F = [], [], []; R, N = 11, 18; g = np.random.default_rng(4)
    for i in range(R + 1):
        t = i / R; y = top + 0.10 - t * (top + 0.10 - low); e = np.sqrt(max(0, 1 - ((y - c[1]) / (r[1] * 1.2)) ** 2)) if t < 0.62 else 1; q = [0.25, .7, .93, 1.04, 1.07, 1.06, 1.04, 1.0, .92, .74, .66, .92][i]
        for j in range(N + 1):
            a = 2 * np.pi * j / N; n = 1 + 0.045 * np.sin(a * 5 + i) + 0.03 * g.standard_normal() * (j % N > 0); V.append([c[0] + np.sin(a) * r[0] * 1.06 * q * n, y, c[2] - np.cos(a) * r[2] * 1.02 * q * n]); T.append([j / N, 1 - t])
            if i < R and j < N: p = i * (N + 1) + j; F.append([p, p + 1, p + N + 2]); F.append([p, p + N + 2, p + N + 1])
    s = type('Part', (), {})(); s.v = np.array(V); s.vt = np.array(T); s.t = [tuple((x, x) for x in f) for f in F]; s.w = np.eye(len(BONES))[[BONES.index('head')] * len(V)]; s.hides = {i for i in range(13380) if W[i, BONES.index('head')] > 0.55}; return s
def sackcloth(w):
    n = 512; y, x = np.mgrid[0:n, 0:n] / n; weave = 0.82 + 0.1 * np.sin(x * n * np.pi / 2.0) * 1 + 0.1 * np.sin(y * n * np.pi / 2.0); fold = 0.7 + 0.5 * cloud(n, n, 6, 3); a = np.array([0.56, 0.44, 0.28])[None, None] * (weave * fold * (0.85 + 0.3 * cloud(n, n, 90, 9, 2)))[..., None]
    d = lambda cx, cy, rx, ry: ((x - cx - 0.006 * np.sin(y * 90)) / rx) ** 2 + ((y - cy - 0.005 * np.sin(x * 120)) / ry) ** 2
    for cx in (0.448, 0.556): e = d(cx, 0.455 + (cx > 0.5) * 0.012, 0.024, 0.03); a = mix(a, a * 0.35, np.clip(1.7 - e, 0, 1)); a = mix(a, [0.015, 0.01, 0.01], np.clip((1.05 - e) * 6, 0, 1))
    m = np.abs(y - 0.655 - 0.03 * np.cos((x - 0.5) * 22)); a = mix(a, [0.05, 0.03, 0.02], ((m < 0.006) & (np.abs(x - 0.5) < 0.085)).astype(float) * 0.9); a = mix(a, [0.09, 0.06, 0.04], ((m < 0.024) & (np.abs(x - 0.5) < 0.09) & ((x * 46) % 1 < 0.22)).astype(float) * 0.85)
    a = mix(a, a * 0.45, np.clip(1 - np.abs(y - 0.905) / 0.03, 0, 1)); a = mix(a, [0.33, 0.25, 0.14], ((np.abs(y - 0.905) < 0.013)).astype(float) * (0.5 + 0.5 * ((x * 60 + y * 40) % 1 < 0.6))); return shrink(grime(a, 21, 0.75, 0.55), 256)

def nursecap(B, W):
    hb = W[:, BONES.index('head')] > 0.6; h = B.v[:13380][hb[:13380]]; top = h[:, 1].max(); cz = (h[:, 2].max() + h[:, 2].min()) / 2; V, T, F = [], [], []; N = 10
    for i, (y, r, z) in enumerate([(top + 0.27, 0.62, -0.02), (top - 0.03, 0.6, 0.08), (top + 0.06, 0.3, 0.02)]):
        for j in range(N + 1):
            a = np.radians(-100 + 200 * j / N); V.append([np.sin(a) * r, y - (0.13 * abs(np.sin(a)) if i == 0 else 0.10 * abs(np.sin(a)) ** 2), cz + z + np.cos(a) * r * 0.75]); T.append([j / N, 1 - i / 2])
            if i < 2 and j < N: p = i * (N + 1) + j; F += [[p, p + 1, p + N + 2], [p, p + N + 2, p + N + 1], [p + N + 2, p + 1, p], [p + N + 1, p + N + 2, p]]
    s = type('Part', (), {})(); s.v = np.array(V); s.vt = np.array(T); s.t = [tuple((x, x) for x in f) for f in F]; s.w = np.eye(len(BONES))[[BONES.index('head')] * len(V)]; s.hides = set(); return s
def capcloth(w):
    n = 64; y, x = np.mgrid[0:n, 0:n] / n; a = np.full((n, n, 3), 0.95) * (0.85 + 0.2 * cloud(n, n, 6, 2))[..., None]; a = mix(a, [0.13, 0.14, 0.2], ((y > 0.1) & (y < 0.17)).astype(float)); return grime(a, 5, 0.5)

def fem_elegant(top, skirt, seed, dirt=0.45, blood=0.0):
    def fn(a):
        n = 1024; y, x = np.mgrid[0:n, 0:n] / n; low = lum(a); red = a[..., 0] - a[..., 1]; sk = ((y > 0.2) & (y < 0.535) & (x < 0.785)).astype(float); sh = 1 - sk
        l = np.asarray(Image.fromarray((np.clip(blur(a, 5), 0, 1) * 255).astype('uint8'))).astype(float) @ [0.33, 0.33, 0.33] / 255; f = cloud(n, n, 14, seed + 9, 4)
        s1 = np.asarray(top)[None, None] * np.clip(0.55 + 0.9 * (l / 0.2 - 0.5) * 0.5 + 0.55 * f, 0.35, 1.25)[..., None]; s2 = np.asarray(skirt)[None, None] * np.clip(0.62 + 0.75 * f, 0.4, 1.2)[..., None]; return s1 * sh[..., None] + s2 * sk[..., None]
    return plain(C_ + 'female_elegantsuit01/female_elegantsuit01', fn, seed, dirt, blood)

def part(V, T, F, w, hides=()):
    s = type('Part', (), {})(); s.v = np.array(V, float); s.vt = np.array(T, float); s.t = [tuple((int(x), int(x)) for x in f) for f in F]; s.w = w; s.hides = set(hides); return s
def headbox(B, W): h = B.v[:13380][W[:13380, BONES.index('head')] > 0.6]; return h, h.min(0), h.max(0)
def onhead(n): return np.eye(len(BONES))[[BONES.index('head')] * n]
def helmet(B, W):
    """an iron cap with a brow band and nose guard, and the horns everybody expects"""
    h, a0, a1 = headbox(B, W); c = (a0 + a1) / 2; r = (a1 - a0) / 2; low = a0[1] + 0.63 * (a1[1] - a0[1]); top = a1[1] + 0.34; V, T, F = [], [], []; R, N = 6, 14
    for i in range(R + 1):
        t = i / R; q = np.sin(min(1, t * 1.12) * np.pi / 2) ** 0.75; y = top - t ** 1.7 * (top - low)
        if i == R: q *= 1.05
        for j in range(N + 1): a = 2 * np.pi * j / N; V.append([c[0] + np.sin(a) * r[0] * 1.2 * q, y, c[2] - np.cos(a) * r[2] * 1.13 * q]); T.append([j / N, 1 - 0.5 * t])
    for i in range(R):
        for j in range(N): p = i * (N + 1) + j; F += [[p, p + 1, p + N + 2], [p, p + N + 2, p + N + 1]]
    b = len(V); zf = c[2] + r[2] * 1.13
    for y, hw, z in ((low + 0.1, 0.13, zf + 0.05), (low - 0.35, 0.10, zf + 0.10), (low - 0.62, 0.12, zf + 0.16)):
        for x in (-hw, hw): V.append([c[0] + x, y, z]); T.append([0.5 + x * 0.3, 0.52 + 0.2 * (y - low + 0.62)])
    for i in (0, 2): F += [[b + i, b + i + 2, b + i + 3], [b + i, b + i + 3, b + i + 1]]
    for s in (-1, 1):
        b = len(V); K, M = 6, 6
        for i in range(K + 1):
            t = i / K; o = np.array([c[0] + s * (r[0] * 1.08 + 0.72 * np.sin(t * 1.9)), low + 0.42 + 1.15 * t ** 1.5, c[2] + 0.05]); d = np.array([s * np.cos(t * 1.9), 0.25 + 1.3 * t, 0]); d /= np.linalg.norm(d); u = np.array([0, 0, 1.]); e = np.cross(d, u); g = 0.23 * (1 - t) ** 0.8 + 0.012
            for j in range(M + 1): a = 2 * np.pi * j / M; V.append(o + g * (np.cos(a) * e + np.sin(a) * u)); T.append([j / M, 0.45 - 0.44 * t])
        for i in range(K):
            for j in range(M): p = b + i * (M + 1) + j; F += [[p, p + M + 2, p + 1], [p, p + M + 1, p + M + 2]]
    return part(V, T, F, onhead(len(V)))
def iron(w):
    n = 256; y, x = np.mgrid[0:n, 0:n] / n; a = np.array([0.30, 0.29, 0.285])[None, None] * (0.6 + 0.75 * cloud(n, n, 9, 5))[..., None]; a = mix(a, [0.27, 0.13, 0.06], np.clip((cloud(n, n, 7, 8) - 0.5) * 4, 0, 0.75)); band = ((y > 0.41) & (y < 0.5)) | (np.abs((x * 4) % 1 - 0.5) < 0.055) & (y < 0.5); a = mix(a, a * 0.62 + 0.03, band.astype(float))
    riv = (((x * 24) % 1 - 0.5) ** 2 + ((y - 0.455) * 24) ** 2 < 0.05); a = mix(a, [0.5, 0.48, 0.44], riv.astype(float)); t = np.clip((y - 0.55) / 0.42, 0, 1); hn = (np.array([0.55, 0.47, 0.33])[None, None] * (1 - t)[..., None] + np.array([0.10, 0.075, 0.05])[None, None] * t[..., None]) * (0.7 + 0.5 * cloud(n, n, 30, 3, 2))[..., None] * (0.86 + 0.14 * np.sin(y * 190))[..., None]
    return grime(np.where((y > 0.545)[..., None], hn, a), 15, 0.35, 0.15)
def mantle(B, W):
    """a wolf skin round the shoulders, grown out of the body itself so that it moves with it"""
    b = W[:, [BONES.index(x) for x in ('spine_03', 'clavicle_l', 'clavicle_r', 'neck_01', 'upperarm_l', 'upperarm_r')]]; ny = B.joint(RIG['neck_01']['head'])[1]; up = B.v[:, 1]; edge = ny - 2.15 - 0.22 * np.sin(B.v[:, 0] * 5) ; F = [t for t in tris(B.groups['body']) if all(up[c[0]] > edge[c[0]] and up[c[0]] < ny + 0.25 and b[c[0]].sum() > 0.55 and abs(B.v[c[0]][0]) < 2.35 for c in t)]
    ids = sorted({c[0] for t in F for c in t}); at = {v: i for i, v in enumerate(ids)}; q = B.v[ids]; N = np.zeros_like(q)
    for t in F: a, c, d = [q[at[x[0]]] for x in t]; m = np.cross(c - a, d - a); [N.__setitem__(at[x[0]], N[at[x[0]]] + m) for x in t]
    N /= np.maximum(np.linalg.norm(N, axis=1, keepdims=True), 1e-9); g = np.random.default_rng(6); cnt = {}
    for t in F:
        for i in range(3): e = tuple(sorted((t[i][0], t[(i + 1) % 3][0]))); cnt[e] = cnt.get(e, 0) + 1
    rim = {at[v] for e, n in cnt.items() if n == 1 for v in e}; off = np.array([0.24 if i in rim else 0.5 + 0.13 * g.standard_normal() for i in range(len(q))]); V = q + N * off[:, None]; V[list(rim), 1] -= 0.12
    a = np.arctan2(V[:, 0], V[:, 2]); T = np.c_[a / (2 * np.pi) * 3 + 1.5, (V[:, 1] - V[:, 1].min()) / 2.8]; T -= np.floor(T.min(0)); T[:, 0] /= max(1, T[:, 0].max()); w = W[ids]
    FF = [[at[c[0]] for c in t] for t in F if np.ptp(a[[at[c[0]] for c in t]]) < 3]; return part(V, T, FF, w)
def fur(w):
    n = 256; r = np.random.default_rng(3); a = r.random((n, n)); k = np.asarray(Image.fromarray((a * 255).astype('uint8')).resize((n, n))).astype(float) / 255; s = sum(np.roll(k, i, 0) for i in range(11)) / 11; s = np.clip((s - 0.5) * 4.5 + 0.5, 0, 1); c = cloud(n, n, 6, 2); return grime((np.array([0.12, 0.095, 0.075])[None, None] * (1 - s)[..., None] + np.array([0.46, 0.40, 0.33])[None, None] * s[..., None]) * (0.55 + 0.8 * c)[..., None], 8, 0.4, 0.15)
def norse(a):
    m = box(1024, (0, 0, 1, 0.42), (0.8, 0.42, 1, 1)); f = cloud(1024, 1024, 13, 4); n = 1024; y, x = np.mgrid[0:n, 0:n] / n; weave = 0.88 + 0.12 * np.sin(x * n * 0.8) * np.sin(y * n * 0.8); wool = np.array([0.23, 0.2, 0.115])[None, None] * ((0.62 + 0.7 * f) * weave)[..., None]; hide = np.array([0.24, 0.155, 0.09])[None, None] * (np.clip(blur(a, 3) @ [0.3, 0.59, 0.11] / 0.42, 0.45, 1.5) * (0.7 + 0.5 * cloud(n, n, 9, 7)))[..., None]
    return wool * m[..., None] + hide * (1 - m[..., None])
def walrus(B, W):
    """the famous moustache: a thick brush from the nose down over the mouth"""
    h, a0, a1 = headbox(B, W); d = a1 - a0; cx = (a0[0] + a1[0]) / 2; U, K = 14, 7; V, T, F = [], [], []; hw = 0.29 * d[0]
    face = lambda x, y: h[np.argsort((h[:, 0] - x) ** 2 + (h[:, 1] - y) ** 2 - 0.02 * (h[:, 2] > a0[2] + d[2] * 0.6))[:5]][:, 2].max()
    zz = np.array([face(cx + u * hw, a0[1] + 0.26 * d[1]) for u in np.linspace(-1, 1, U + 1)]); zz = np.minimum(zz, np.convolve(np.pad(zz, 1, 'edge'), [.25, .5, .25], 'valid') + 0.02)
    for i in range(U + 1):
        u = -1 + 2 * i / U; e = abs(u)
        for j in range(K + 1):
            t = j / K; y = a0[1] + d[1] * (0.335 - 0.05 * e ** 1.6 - t * (0.125 + 0.035 * np.sin(e * np.pi) - 0.05 * e ** 4)); bulge = 0.20 * np.sin(np.pi * min(1, t * 0.86 + 0.05)) ** 0.8 * (1 - e ** 4 * 0.75) + 0.015
            if j == K: bulge = -0.02; y += 0.03 * d[1]
            V.append([cx + u * hw * (1 + 0.10 * t), y, zz[i] - 0.05 + bulge]); T.append([i / U, 1 - t])
    for i in range(U):
        for j in range(K): p = i * (K + 1) + j; F += [[p, p + 1, p + K + 2], [p, p + K + 2, p + K + 1]]
    return part(V, T, F, onhead(len(V)))
def bristle(w):
    n = 128; r = np.random.default_rng(9).random((4, n)); y, x = np.mgrid[0:n, 0:n] / n; xs = ((x - (x - 0.5) * y * 0.25) * n).astype(int) % n; s = 0.6 * r[0][xs] + 0.4 * r[1][(xs // 2) % n]; return np.array([0.15, 0.1, 0.07])[None, None] * (0.45 + 1.15 * s + 0.25 * np.sin(y * 3))[..., None]

VIK = 'beards/clothes/rehmanpolanski_'
def nologo(a): return a
def whitetee(a):
    m = box(1024, (0, 0, 1, 0.42), (0.8, 0.42, 1, 1)); l = lum(a); s = a.max(-1) - a.min(-1); a = mix(a, [0.8, 0.8, 0.78], ((l < 0.72) | (s > 0.12)) * m); return mix(a, a * np.array([0.72, 0.69, 0.6]) * (0.7 + 0.5 * cloud(1024, 1024, 12, 4))[..., None], m)
def flannel(a): red = np.clip((a[..., 0] - a[..., 1] * 1.05) * 40, 0, 1); m = (a[..., 2] < a[..., 0] * 1.2) | (a.max(-1) < 0.2); m = np.maximum(box(1024, (0, .24, 1, 1)) * 0, m.astype(float)); m *= 1 - box(1024, (0.05, 0, 0.8, 0.56)) * (a[..., 2] > a[..., 0]); p = plaid(1024, [0.46, 0.07, 0.05], [0.05, 0.04, 0.06], [0.55, 0.45, 0.36], 34); f = 0.62 + 0.6 * cloud(1024, 1024, 12, 8); return a * (1 - m[..., None]) + p * f[..., None] * m[..., None]
def overall(colour):
    def fn(a): l = lum(a); w = (a.min(-1) > 0.8).astype(float); c = np.asarray(colour)[None, None] * np.clip(l / 0.6, 0.2, 1.5)[..., None] ** 1.3; return mix(c, [0.36, 0.33, 0.28], w * 0.9) * (0.75 + 0.4 * cloud(1024, 1024, 11, 6))[..., None]
    return fn
def suit(a): f = 0.55 + 0.8 * cloud(1024, 1024, 10, 9); w = (a.min(-1) > 0.45).astype(float); return mix(a * np.array([1.1, 1.0, 0.92]) * f[..., None] * 0.95, [0.5, 0.47, 0.4], w)
def whiteshoe(w): a = arr(f'{SRC}/{C_}shoes01/shoes01_diffuse.png', 256); return shrink(grime(np.clip(lum(a)[..., None] * 1.1 + 0.3, 0, 0.8) * np.array([1, 0.98, 0.92]), 3, 0.6), 128)
def capcol(c): return lambda w: shrink(grime(np.asarray(c)[None, None] * (0.7 + 0.5 * cloud(256, 256, 8, 3))[..., None] * np.ones((256, 256, 3)), 6, 0.8), 128)
SK = '{0}/{1}_diffuse{2}.png'.format
CAU, AFR = 'caucasian', 'african'
CAST = {
 'drifter': dict(tall=1.80, shape=[('caucasian-male-young', 0.45), ('caucasian-male-old', 0.55), (M + 'minmuscle-averageweight', 0.4)], skin='middleage_caucasian_male/middleage_lightskinned_male_diffuse.png', eyes='grey', brow='eyebrow002', browcol=[0.15, 0.1, 0.07], face=face(dirt=0.7, seed=11, pale=0.1, hairline=0.83, scalp=(0.13, 0.09, 0.065), stubble=0.5),
    wear=[(C_ + 'male_casualsuit05', plain(C_ + 'male_casualsuit05/male_casualsuit05', lambda a: a * np.array([1.0, 0.92, 0.75]), 12, 0.8), 460), (C_ + 'shoes02', shoe((0.6, 0.5, 0.4), 2), 90), (H_ + 'long01', dyed(H_ + 'long01/long01_diffuse.png', [0.17, 0.12, 0.085]), 420), (VIK + 'beard_viking', dyed(VIK + 'beard_viking/BeardViking.png', [0.15, 0.105, 0.075]), 200)]),
 'babysitter': dict(tall=1.66, shape=[('caucasian-female-young', 1), (Y + 'averagemuscle-minweight', 0.35)], skin='young_caucasian_female2/young_lightskinned_female_diffuse2.png', eyes='brownlight', brow='eyebrow010', browcol=[0.2, 0.12, 0.07], face=face(dirt=0.3, seed=31, hairline=0.79, scalp=(0.2, 0.11, 0.07), lips=(0.62, 0.3, 0.28)),
    wear=[(C_ + 'female_casualsuit01', tee(C_ + 'female_casualsuit01/female_casualsuit01', [0.55, 0.33, 0.09], (0.85, 0.85, 0.9), 32, 0.5, 0.0), 430), (C_ + 'shoes01', shoe((0.9, 0.88, 0.82), 1), 90), (H_ + 'long01', hair(H_ + 'long01/long01_diffuse.png', (1.0, 0.95, 0.85)), 420)]),
 'butcher': dict(tall=1.86, shape=[('caucasian-male-old', 0.6), ('caucasian-male-young', 0.4), (O + 'averagemuscle-maxweight', 0.65), (M + 'maxmuscle-averageweight', 0.3)], skin='middleage_caucasian_male/middleage_lightskinned_male_diffuse.png', eyes='ice', brow='eyebrow004', browcol=[0.12, 0.08, 0.06], face=face(dirt=0.45, seed=41, bald=True, blood=0.3, stubble=0.35, moustache=(0.09, 0.06, 0.045), scalp=(0.16, 0.12, 0.1)),
    wear=[(C_ + 'male_casualsuit06', plain(C_ + 'male_casualsuit06/male_casualsuit06', whitetee, 42, 0.6, 0.85), 460), (C_ + 'shoes04', shoe((0.5, 0.45, 0.4), 4), 90)]),
 'nurse': dict(tall=1.69, shape=[('caucasian-female-young', 0.6), ('caucasian-female-old', 0.4), (Y + 'averagemuscle-minweight', 0.2)], skin='middleage_caucasian_female/middleage_lightskinned_female_diffuse.png', eyes='lightblue', brow='eyebrow006', browcol=[0.3, 0.2, 0.12], face=face(dirt=0.3, seed=51, pale=0.35, scalp=(0.42, 0.34, 0.2), lips=(0.58, 0.1, 0.1), rings=0.55, blood=0.1),
    wear=[(C_ + 'female_elegantsuit01', fem_elegant([0.72, 0.72, 0.68], [0.68, 0.68, 0.64], 52, 0.55, 0.5), 460), (C_ + 'shoes01', whiteshoe, 90), (H_ + 'bob02', hair(H_ + 'bob02/bob02_diffuse.png', (0.78, 0.66, 0.42)), 420), custom(nursecap, capcloth, 80)]),
 'trucker': dict(tall=1.82, shape=[('caucasian-male-young', 0.5), ('caucasian-male-old', 0.5), (M + 'averagemuscle-maxweight', 0.4)], skin='middleage_caucasian_male/middleage_lightskinned_male_diffuse.png', eyes='brownlight', brow='eyebrow003', browcol=[0.18, 0.11, 0.07], face=face(dirt=0.5, seed=61, stubble=0.45, moustache=(0.17, 0.1, 0.06), scalp=(0.19, 0.12, 0.07)),
    wear=[(C_ + 'male_casualsuit03', plain(C_ + 'male_casualsuit03/male_casualsuit03', flannel, 62, 0.6), 460), (C_ + 'shoes02', shoe((0.9, 0.7, 0.5), 2), 90), (H_ + 'short02', dyed(H_ + 'short02/short02_diffuse.png', [0.2, 0.13, 0.08]), 240, dict(hat=0.62)), ('hats/clothes/toigo_maga_hat', capcol([0.42, 0.16, 0.07]), 200)]),
 'waitress': dict(tall=1.68, shape=[('caucasian-female-young', 1.0)], skin='young_caucasian_female/young_lightskinned_female_diffuse.png', eyes='green', brow='eyebrow011', browcol=[0.28, 0.13, 0.06], face=face(dirt=0.3, seed=71, hairline=0.8, scalp=(0.33, 0.17, 0.08), lips=(0.5, 0.15, 0.15)),
    wear=[(C_ + 'female_elegantsuit01', fem_elegant([0.62, 0.58, 0.48], [0.12, 0.33, 0.33], 72, 0.5, 0.1), 460), (C_ + 'shoes01', shoe((0.75, 0.75, 0.75), 1), 90), (H_ + 'ponytail01', hair(H_ + 'ponytail01/ponytail01_diffuse.png', (1.05, 0.72, 0.5)), 420)]),
 'caretaker': dict(tall=1.76, shape=[('african-male-old', 1.0), (O + 'minmuscle-averageweight', 0.3)], skin='old_african_male/old_darkskinned_male_diffuse.png', eyes='brownlight', brow='eyebrow008', browcol=[0.3, 0.29, 0.28], face=face(dirt=0.35, seed=81, stubble=0.4, scalp=(0.3, 0.29, 0.28), rings=0.3),
    wear=[(C_ + 'male_worksuit01', plain(C_ + 'male_worksuit01/male_worksuit01', overall([0.24, 0.3, 0.3]), 82, 0.75), 480), (C_ + 'shoes04', shoe((0.7, 0.6, 0.5), 4), 90), (H_ + 'short02', dyed(H_ + 'short02/short02_diffuse.png', [0.36, 0.35, 0.33]), 260)]),
 'punk': dict(tall=1.64, shape=[('asian-female-young', 1.0), (Y + 'averagemuscle-minweight', 0.4)], skin='young_asian_female/young_lightskinned_female_diffuse3.png', eyes='brownlight', brow='eyebrow012', browcol=[0.07, 0.05, 0.05], face=face(dirt=0.25, seed=91, pale=0.4, scalp=(0.07, 0.05, 0.05), lips=(0.3, 0.08, 0.14), rings=1.0),
    wear=[(C_ + 'female_casualsuit02', tee(C_ + 'female_casualsuit02/female_casualsuit02', [0.1, 0.095, 0.1], (0.5, 0.5, 0.55), 92, 0.6), 430), (C_ + 'shoes04', shoe((0.4, 0.4, 0.4), 4), 90), (H_ + 'bob01', hair(H_ + 'bob01/bob01_diffuse.png', (1.7, 0.75, 0.85)), 420)]),
 'scarecrow': dict(tall=1.84, noeyes=True, shape=[('caucasian-male-young', 1.0), (M + 'maxmuscle-averageweight', 0.35)], skin='old_caucasian_male/old_lightskinned_male_diffuse.png', eyes='brownlight', face=face(dirt=0.95, seed=101, bald=True, blood=0.3),
    wear=[(C_ + 'male_worksuit01', plain(C_ + 'male_worksuit01/male_worksuit01', overall([0.36, 0.25, 0.14]), 102, 0.95, 0.5), 480), (C_ + 'shoes02', shoe((0.5, 0.42, 0.34), 2), 90), custom(sack, sackcloth, 300)]),
 'gravedigger': dict(tall=1.85, shape=[('caucasian-male-old', 1.0), (O + 'averagemuscle-minweight', 0.6)], skin='old_caucasian_male/old_lightskinned_male_diffuse.png', eyes='ice', brow='eyebrow008', browcol=[0.3, 0.28, 0.25], face=face(dirt=0.6, seed=111, pale=0.45, scalp=(0.33, 0.31, 0.28), stubble=0.5, rings=0.8),
    wear=[(C_ + 'male_elegantsuit01', plain(C_ + 'male_elegantsuit01/male_elegantsuit01', suit, 112, 0.7), 480), (C_ + 'shoes04', shoe((0.55, 0.5, 0.45), 4), 90), (H_ + 'short04', dyed(H_ + 'short04/short04_diffuse.png', [0.36, 0.34, 0.31]), 220, dict(hat=0.7)), (C_ + 'fedora01', plain(C_ + 'fedora01/fedora', lambda a: np.full((1024, 1024, 3), 0.085) * np.array([1.1, 1.0, 0.95]) * (0.7 + 0.7 * cloud(1024, 1024, 8, 5))[..., None], 113, 0.6), 160)]),
 'viking': dict(tall=1.90, shape=[('caucasian-male-young', 0.5), ('caucasian-male-old', 0.5), (M + 'maxmuscle-averageweight', 0.6)], skin='middleage_caucasian_male/middleage_lightskinned_male_diffuse.png', eyes='ice', brow='eyebrow002', browcol=[0.28, 0.17, 0.08], face=face(dirt=0.6, seed=121, blood=0.25, hairline=0.83, scalp=(0.24, 0.14, 0.07), stubble=0.5, rings=0.5),
    wear=[(C_ + 'male_casualsuit06', plain(C_ + 'male_casualsuit06/male_casualsuit06', norse, 122, 0.7, 0.2), 460), (C_ + 'shoes02', shoe((0.55, 0.42, 0.3), 2), 90), (H_ + 'long01', dyed(H_ + 'long01/long01_diffuse.png', [0.38, 0.22, 0.1]), 400, dict(hat=0.72)), (VIK + 'beard_viking', dyed(VIK + 'beard_viking/BeardViking.png', [0.37, 0.21, 0.09]), 200), (VIK + 'moustache_viking', dyed(VIK + 'moustache_viking/MoustacheViking.png', [0.37, 0.21, 0.09]), 80), custom(mantle, fur, 260), custom(helmet, iron, 400)]),
 'nietzsche': dict(tall=1.73, shape=[('caucasian-male-young', 0.45), ('caucasian-male-old', 0.55), (M + 'minmuscle-averageweight', 0.4)], skin='middleage_caucasian_male/middleage_lightskinned_male_diffuse.png', eyes='brownlight', eyein=0.006, brow='eyebrow002', browcol=[0.1, 0.07, 0.05], face=face(dirt=0.3, seed=131, pale=0.3, hairline=0.84, scalp=(0.12, 0.085, 0.06), stubble=0.12, rings=0.45),
    wear=[(C_ + 'male_elegantsuit01', plain(C_ + 'male_elegantsuit01/male_elegantsuit01', suit, 132, 0.45), 480), (C_ + 'shoes04', shoe((0.4, 0.35, 0.3), 4), 90), (H_ + 'short04', dyed(H_ + 'short04/short04_diffuse.png', [0.13, 0.09, 0.06]), 300), custom(walrus, bristle, 200)]),
}
