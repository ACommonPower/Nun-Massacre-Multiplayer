"""Reads MakeHuman's CC0 files (base body, targets, clothes, skeleton) and thins meshes out to what a 1998 console could draw."""
import os, json, heapq, numpy as np

class Body:
    def __init__(s, core):
        s.core = core; V, T, F, g = [], [], [], None; s.groups = {}
        for l in open(os.path.join(core, 'base.obj')):
            p = l.split()
            if not p: continue
            if p[0] == 'v': V.append([float(x) for x in p[1:4]])
            elif p[0] == 'vt': T.append([float(x) for x in p[1:3]])
            elif p[0] == 'g': g = p[1]; s.groups[g] = []
            elif p[0] == 'f': s.groups[g].append([tuple(int(y) - 1 for y in x.split('/')[:2]) for x in p[1:]])
        s.v = np.array(V); s.vt = np.array(T)
    def target(s, name, w=1.0):
        for l in open(os.path.join(s.core, name + '.target')):
            if l[0] == '#' or not l.strip(): continue
            i, x, y, z = l.split(); s.v[int(i)] += w * np.array([float(x), float(y), float(z)])
    def joint(s, spec):
        st = spec['strategy']
        if st == 'CUBE': ix = sorted({c[0] for f in s.groups[spec['cube_name']] for c in f})
        elif st == 'VERTEX': ix = [spec['vertex_index']]
        elif st in ('MEAN', 'XYZ'): ix = spec['vertex_indices']
        else: raise Exception(st)
        if st == 'XYZ': return np.array([s.v[ix[0]][0], s.v[ix[1]][1], s.v[ix[2]][2]])
        return s.v[ix].mean(0)

def tris(faces): return [(f[0], f[i], f[i + 1]) for f in faces for i in range(1, len(f) - 1)]

class Wear:
    """clothes, hair, eyes: every point hangs on three points of the body"""
    def __init__(s, folder, body, weights):
        mh = [f for f in os.listdir(folder) if f.endswith('.mhclo')][0]; sc = {}; rows = []; s.hides = set(); mode = None; obj = None
        for l in open(os.path.join(folder, mh), encoding='utf-8', errors='replace'):
            p = l.split()
            if not p or p[0][0] == '#': continue
            if p[0] == 'obj_file': obj = p[1]
            elif p[0] in ('x_scale', 'y_scale', 'z_scale'): sc[p[0][0]] = (int(p[1]), int(p[2]), float(p[3]))
            elif p[0] == 'verts': mode = 'v'
            elif p[0] == 'delete_verts': mode = 'd'
            elif mode == 'v' and (p[0].isdigit()): rows.append([float(x) for x in p])
            elif mode == 'd' and all(c.isdigit() or c == '-' for c in p):
                i = 0
                while i < len(p):
                    if i + 2 < len(p) and p[i + 1] == '-': s.hides |= set(range(int(p[i]), int(p[i + 2]) + 1)); i += 3
                    else: s.hides.add(int(p[i])); i += 1
        k = np.array([abs(body.v[sc[a][0]][i] - body.v[sc[a][1]][i]) / sc[a][2] if a in sc else 1.0 for i, a in enumerate('xyz')])
        s.v = np.zeros((len(rows), 3)); s.w = np.zeros((len(rows), weights.shape[1]))
        for n, r in enumerate(rows):
            if len(r) == 1: s.v[n] = body.v[int(r[0])]; s.w[n] = weights[int(r[0])]
            else:
                ix = [int(x) for x in r[:3]]; b = np.array(r[3:6]); s.v[n] = b @ body.v[ix] + np.array(r[6:9]) * k; b = np.clip(b, 0, None); s.w[n] = b @ weights[ix] / max(b.sum(), 1e-6)
        T, F = [], []
        for l in open(os.path.join(folder, obj)):
            p = l.split()
            if p and p[0] == 'vt': T.append([float(x) for x in p[1:3]])
            elif p and p[0] == 'f': F.append([tuple(int(y) - 1 for y in x.split('/')[:2]) for x in p[1:]])
        s.vt = np.array(T); s.t = tris(F)

def thin(P, T, tri, want, care=None):
    """Quadric edge collapse onto existing points; texture seams and open edges only shrink along themselves, so pictures stay in place."""
    P = np.asarray(P); care = np.ones(len(P)) if care is None else care
    faces = {i: list(t) for i, t in enumerate(tri) if len({c[0] for c in t}) == 3}; at = {}
    for i, f in faces.items():
        for c in f: at.setdefault(c[0], set()).add(i)
    Q = {v: np.zeros((4, 4)) for v in at}; edge = {}
    def normal(a, b, c): n = np.cross(P[b] - P[a], P[c] - P[a]); l = np.linalg.norm(n); return n / l if l > 1e-12 else n, l
    for i, f in faces.items():
        a, b, c = [x[0] for x in f]; n, l = normal(a, b, c); q = np.append(n, -n @ P[a]); K = np.outer(q, q) * l
        for v in (a, b, c): Q[v] += K * care[v]
        for x, y in ((a, b), (b, c), (c, a)): edge.setdefault((min(x, y), max(x, y)), []).append(i)
    rim = set()
    for (x, y), fs in edge.items():
        if len(fs) == 1:
            rim.add((x, y)); n, l = normal(*[c[0] for c in faces[fs[0]]]); e = P[y] - P[x]; m = np.cross(e, n); ml = np.linalg.norm(m)
            if ml > 1e-12: m /= ml; q = np.append(m, -m @ P[x]); K = np.outer(q, q) * (e @ e) * 6; Q[x] += K; Q[y] += K
    rimv = {v for e in rim for v in e}
    def cost(u, v): p = np.append(P[v], 1); return float(p @ (Q[u] + Q[v]) @ p) + 1e-7 * float((P[u] - P[v]) @ (P[u] - P[v])) * care[u]
    heap = []; stamp = dict.fromkeys(at, 0)
    def push(u, v): heapq.heappush(heap, (cost(u, v), u, v, stamp[u], stamp[v]))
    for x, y in edge: push(x, y); push(y, x)
    while len(faces) > want and heap:
        c, u, v, su, sv = heapq.heappop(heap)
        if u not in at or v not in at or stamp[u] != su or stamp[v] != sv: continue
        both = at[u] & at[v]
        if not both or (u in rimv and (len(both) != 1 or v not in rimv)): continue
        m = {}; ok = True
        for i in both:
            wu = [x[1] for x in faces[i] if x[0] == u][0]; wv = [x[1] for x in faces[i] if x[0] == v][0]
            if m.setdefault(wu, wv) != wv: ok = False
        rest = at[u] - both
        for i in rest:
            f = faces[i]
            if [x[1] for x in f if x[0] == u][0] not in m: ok = False; break
            a = [x[0] for x in f]; n0, l0 = normal(*a); n1, l1 = normal(*[v if x == u else x for x in a])
            if l1 < 1e-9 or n0 @ n1 < 0.25: ok = False; break
        if not ok: continue
        nu = {x[0] for i in at[u] for x in faces[i]} - {u}; nv = {x[0] for i in at[v] for x in faces[i]} - {v}
        if len(nu & nv) > len(both): continue
        for i in both:
            for x in faces[i]: at[x[0]].discard(i)
            del faces[i]
        for i in rest: faces[i] = [(v, m[x[1]]) if x[0] == u else x for x in faces[i]]; at[v].add(i)
        Q[v] = Q[v] + Q[u]; del at[u]; stamp[v] += 1
        for w in {x[0] for i in at[v] for x in faces[i]} - {v}: push(w, v); push(v, w)
    return [tuple(f) for f in faces.values()]
