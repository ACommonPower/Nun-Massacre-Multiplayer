using System.Collections.Generic;
using System.Linq;
using GrannyClone;
using UnityEngine;

namespace NunMP.Sync
{
    public class Grip
    {
        const float Let = 0.13f, Swing = 0.55f, Glide = 0.16f, Away = 0.3f; public const float Raise = 0.2f;
        static readonly float[][] Curl = { new[] { -14f, -8f, -6f }, new[] { -14f, -8f, -6f }, new[] { 62f, 80f, 40f }, new[] { 66f, 84f, 40f } };
        static readonly float[][] Nip = { new[] { 34f, 44f, 22f }, new[] { 50f, 58f, 34f }, new[] { 62f, 72f, 40f }, new[] { 68f, 78f, 40f } };
        PickLock door; bool there; float work, away; Vector3 pin, bar, face = Vector3.back; float twist;
        readonly Puppet p; string id = ""; GameObject prop; bool left0; Vector3 from; Quaternion spin; Vector3 mid, half, turn; bool head, wide, thin;
        float hold, reach, thrown = 9, blown = 99, tune, pipe, nod, miss; float[] beat; ItemInteractable flying; Animator of;
        class Arm { public bool whole; public Transform up, fore, hand; public Transform[][] fingers; public float a, b; public int side; }
        Arm right, left; Transform chest, skull;
        public static int Shown, Throws;
        public string Debug => $"holds={(id == "" ? "nothing" : id.Substring(id.LastIndexOf('/') + 1))} prop={(prop ? prop.activeSelf.ToString() : "none")} size={half * 2:F2} hold={hold:0.00} thrown={thrown:0.0} whistle={pipe:0.00} lock={work:0.00} beside the lips={miss * 1000:0}mm hand={(right?.hand ? right.hand.position.ToString("F2") : "-")} prop at={(prop ? prop.transform.TransformPoint(mid).ToString("F2") : "-")}";
        public Grip(Puppet of) { p = of; }

        public void Take(string what)
        {
            what = what ?? ""; if (what == id || flying) return;
            id = what; Drop(); if (id == "") return;
            var it = WorldSync.Find<ItemInteractable>(id); if (it) Make(it);
        }
        void Drop() { if (prop) Object.Destroy(prop); prop = null; }
        public void Hide() { if (prop) prop.SetActive(false); hold = reach = pipe = work = wind = 0; door = null; dial = null; blown = 99; Free(); }
        public bool Piping => blown < Raise + tune;
        public void Blow(float[] loud, float length) { beat = loud; tune = length; blown = 0; }
        public bool AtLock => door; public bool Busy => door || work > 0 || dial || wind > 0;
        Transform dial; bool near; float wind; Vector3 tip, rim, front = Vector3.back;
        public void Dial(Transform hand, Vector3 outward, Vector3 end, bool close)
        {
            bool first = !dial && wind <= 0; dial = hand; near = hand && close; if (!hand) return;
            front = outward; tip = first ? end : Vector3.Lerp(tip, end, 1 - Mathf.Exp(-16f * Time.deltaTime)); rim = hand.position;
        }
        public void Lock(PickLock k, bool near)
        {
            door = k; there = k && near; if (!k) return;
            face = Hands.Face(k); pin = k.placeLockpickPt.position + face * 0.055f; bar = k.lockCylinder.position + face * 0.03f - k.lockCylinder.up * 0.07f;
            twist = 24f * Mathf.Sin(k.lockpick.localEulerAngles.z * Mathf.Deg2Rad); away = Mathf.MoveTowards(away, k.lockpick.gameObject.activeSelf ? 0 : 1, Time.deltaTime / 0.25f);
        }
        void Free() { if (flying) Show(flying, true); flying = null; }
        public void Dispose() { Free(); Drop(); }
        static void Show(ItemInteractable it, bool on) { foreach (var r in it.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = !on; }

        public void Throw(ItemInteractable it)
        {
            Throws++; Free(); if (!prop) { id = WorldSync.Id(it) ?? ""; Make(it); }
            thrown = 0; flying = it; Show(it, false);
        }

        static readonly System.Text.RegularExpressions.Regex Body = new System.Text.RegularExpressions.Regex("arm|hand(?!le)|finger", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        void Make(ItemInteractable it)
        {
            var root = it.transform; var parts = new List<MeshRenderer>();
            foreach (var r in it.GetComponentsInChildren<MeshRenderer>(true))
            {
                var f = r.GetComponent<MeshFilter>(); if (!f || !f.sharedMesh || !r.enabled) continue;
                bool ok = true; for (var t = r.transform; t && t != root; t = t.parent) if (!t.gameObject.activeSelf || Body.IsMatch(t.name)) ok = false;
                if (ok) parts.Add(r);
            }
            if (parts.Count == 0) return;
            prop = new GameObject("held"); prop.transform.localScale = Items.Size(it);
            var look = p.GetComponentInChildren<SkinnedMeshRenderer>(true); int layer = look ? look.gameObject.layer : 0;
            var min = Vector3.one * 1e9f; var max = -min; var toRoot = root.worldToLocalMatrix;
            foreach (var r in parts)
            {
                var go = new GameObject(r.name) { layer = layer }; go.transform.SetParent(prop.transform, false);
                var m = toRoot * r.transform.localToWorldMatrix; var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                go.transform.localPosition = m.GetColumn(3); go.transform.localRotation = Quaternion.Inverse(root.rotation) * r.transform.rotation; go.transform.localScale = m.lossyScale;
                go.AddComponent<MeshFilter>().sharedMesh = mesh; var n = go.AddComponent<MeshRenderer>(); n.sharedMaterials = r.sharedMaterials; n.shadowCastingMode = r.shadowCastingMode; n.receiveShadows = r.receiveShadows;
                var b = mesh.bounds; for (int i = 0; i < 8; i++) { var c = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2 & 1) * 2 - 1))); min = Vector3.Min(min, c); max = Vector3.Max(max, c); }
            }
            mid = (min + max) / 2; half = (max - min) / 2; turn = it.HoldingRotation; head = it.HoldWith == ItemInteractable.HoldTypes.Head;
            var s = Vector3.Scale(half, prop.transform.localScale); wide = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)) > 0.3f; thin = Mathf.Min(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)) < 0.08f;
            prop.transform.SetParent(p.transform, true); prop.SetActive(false); Shown++;
        }

        Arm Limb(Animator a, bool r)
        {
            Transform B(HumanBodyBones b) => a.GetBoneTransform(b);
            var x = new Arm { side = r ? 1 : -1, up = B(r ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm), fore = B(r ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm), hand = B(r ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand) };
            int first = (int)(r ? HumanBodyBones.RightThumbProximal : HumanBodyBones.LeftThumbProximal); x.fingers = Enumerable.Range(0, 5).Select(f => Enumerable.Range(0, 3).Select(j => B((HumanBodyBones)(first + f * 3 + j))).ToArray()).ToArray();
            if (!x.up || !x.fore || !x.hand) return null;
            x.a = Vector3.Distance(x.up.position, x.fore.position); x.b = Vector3.Distance(x.fore.position, x.hand.position); x.whole = x.fingers.Skip(1).All(f => f.All(j => j)); return x;
        }

        public void Step(Animator a, bool flat, bool low, float dt)
        {
            if (of != a) { of = a; if (!a.isHuman) return; right = Limb(a, true); left = Limb(a, false); chest = a.GetBoneTransform(HumanBodyBones.Chest); skull = a.GetBoneTransform(HumanBodyBones.Head); }
            if (right != null) Carry(flat, low, dt);
            if (left != null && left.whole && skull) Pipe(flat, dt);
            if (left != null && right != null && left.whole && right.whole && skull) { Work(flat, dt); Wind(flat, dt); }
        }

        void Carry(bool flat, bool low, float dt)
        {
            bool swinging = thrown < Swing; thrown += dt;
            if (flying && (thrown >= Let + Glide || thrown >= Let && !prop)) { Free(); id = ""; Drop(); }
            bool gone = flying && thrown >= Let;
            if (!gone) left0 = false;
            bool on = prop && !flat && !Busy;
            if (prop && prop.activeSelf != on) prop.SetActive(on);
            hold = Mathf.MoveTowards(hold, (on || swinging) && !flat ? 1 : 0, dt / 0.22f); reach = Mathf.MoveTowards(reach, on && wide && !thin && !swinging && !Piping ? 1 : 0, dt / 0.22f);
            if (hold <= 0) return;
            var body = p.transform; var tilt = body.rotation * Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0, p.PitchNow), -50, 50) * 0.6f, 0, 0);
            var rest = new Vector3(-0.03f, low ? -0.16f : -0.24f, 0.34f) + new Vector3(0, Mathf.Sin(Time.time * 1.7f) * 0.006f, 0); float weight = hold;
            if (swinging)
            {
                var back = new Vector3(0.1f, 0.16f, -0.02f); var front = new Vector3(-0.06f, 0.06f, 0.56f); var after = new Vector3(-0.2f, -0.34f, 0.32f); float t = thrown;
                rest = t < 0.06f ? Vector3.Lerp(rest, back, t / 0.06f) : t < Let ? Vector3.Slerp(back, front, (t - 0.06f) / (Let - 0.06f)) : Vector3.Lerp(front, after, Mathf.SmoothStep(0, 1, (t - Let) / 0.25f));
                float twist = t < 0.06f ? 14f * t / 0.06f : Mathf.Lerp(14f, -16f, (t - 0.06f) / 0.12f) * Mathf.Clamp01((Swing - t) / 0.25f); if (chest) chest.Rotate(Vector3.up, twist, Space.World);
                weight = hold * Mathf.Clamp01((Swing - t) / 0.18f + (on && t > Let ? 1 : 0));
            }
            float size = body.lossyScale.y * (right.a + right.b) / 0.55f;
            Bend(right, right.up.position + tilt * rest * size, body, tilt, weight, out var palm);
            if (!prop || !on) return;
            if (gone && left0) { float g = (thrown - Let) / Glide; prop.transform.SetPositionAndRotation(Vector3.Lerp(from, flying.transform.position, g), Quaternion.Slerp(spin, flying.transform.rotation, g)); return; }
            var rot = (head ? tilt : body.rotation) * Quaternion.Euler(turn); prop.transform.rotation = rot;
            var own = Quaternion.Inverse(rot) * (tilt * new Vector3(wide ? 0.6f : 0.1f, wide ? -0.5f : -0.7f, -0.6f)); var at = mid + Vector3.Scale(half, new Vector3(Mathf.Clamp(own.x * 1.2f, -1, 1), Mathf.Clamp(own.y * 1.2f, -1, 1), Mathf.Clamp(own.z * 1.2f, -1, 1))) * 0.75f;
            prop.transform.position += palm - prop.transform.TransformPoint(at);
            if (gone) { left0 = true; from = prop.transform.position; spin = prop.transform.rotation; return; }
            if (reach <= 0 || left == null) return;
            var other = Quaternion.Inverse(rot) * (tilt * new Vector3(-0.7f, -0.4f, 0.2f)); var to = prop.transform.TransformPoint(mid + Vector3.Scale(half, other.normalized) * 0.7f);
            Bend(left, to - tilt * new Vector3(-0.03f, 0, 0.07f) * size, body, tilt, reach * hold, out _);
        }

        void Pipe(bool flat, float dt)
        {
            blown += dt; pipe = Mathf.MoveTowards(pipe, Piping ? 1 : 0, dt / (Piping ? Raise : Away)); if (pipe <= 0) return;
            float t = (blown - Raise) / Mathf.Max(tune, 0.1f), w = pipe * pipe * (3 - 2 * pipe); nod = Mathf.Lerp(nod, beat != null && t >= 0 && t < 1 ? beat[(int)(t * beat.Length)] : 0, 1 - Mathf.Exp(-22f * dt));
            if (chest) chest.Rotate(p.transform.right, Mathf.Lerp(-5f, 3f, t) * w, Space.World);
            skull.Rotate(skull.right, -(5f + 6f * nod + (flat ? 22f : 0)) * w, Space.World);
            var m = left; var face = skull.rotation; Quaternion u0 = m.up.rotation, f0 = m.fore.rotation, h0 = m.hand.rotation;
            var f = face * new Vector3(0.45f, 0.8f, -0.4f).normalized; var n = face * new Vector3(0.3f, -0.3f, -0.9f); n = (n - f * Vector3.Dot(n, f)).normalized; var over = Vector3.Cross(f, n);
            Face(m, f, n);
            for (int i = 1; i < 5; i++) for (int j = 0; j < 3; j++) { var b = m.fingers[i][j]; b.localRotation = Quaternion.Slerp(b.localRotation, Quaternion.identity, w); }
            for (int i = 1; i < 5; i++) for (int j = 0; j < 3; j++) m.fingers[i][j].Rotate(over, Curl[i - 1][j] * w, Space.World);
            var lips = skull.position + face * new Vector3(-0.008f, -0.036f, People.Lips(Characters.All[p.Look].file) + 0.004f) * p.transform.lossyScale.y;
            Fold(m, lips - (Tips(m) - m.hand.position), (chest ? chest.rotation : p.transform.rotation) * new Vector3(-0.55f, -1f, 0.05f)); Face(m, f, n);
            var u1 = m.up.rotation; var f1 = m.fore.rotation; var h1 = m.hand.rotation;
            m.up.rotation = Quaternion.Slerp(u0, u1, w); m.fore.rotation = Quaternion.Slerp(f0, f1, w); m.hand.rotation = Quaternion.Slerp(h0, h1, w); miss = Vector3.Distance(Tips(m), lips);
        }
        void Work(bool flat, float dt)
        {
            work = Mathf.MoveTowards(work, there && !flat ? 1 : 0, dt / 0.35f); if (work <= 0) return;
            float w = work * work * (3 - 2 * work), back = away * away * (3 - 2 * away); var q = Quaternion.LookRotation(-face, Vector3.up); var roll = Quaternion.AngleAxis(-twist, face);
            if (chest) chest.Rotate(p.transform.right, 11f * w, Space.World);
            var eye = skull.rotation * Vector3.forward; skull.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(eye, Vector3.RotateTowards(eye, pin - skull.position, 0.9f, 0)), 0.75f * w) * skull.rotation;
            Pinch(right, pin + q * new Vector3(0.05f, -0.07f, -0.11f) * back, roll * q * new Vector3(-0.41f, 0.71f, 0.58f).normalized, roll * q * new Vector3(-0.76f, -0.61f, 0.21f), q * new Vector3(0.75f, -1f, -0.15f), w);
            Pinch(left, bar, q * new Vector3(0.23f, 0.42f, 0.88f).normalized, q * new Vector3(0.89f, -0.45f, -0.02f), q * new Vector3(-0.75f, -1f, -0.1f), w * (1 - pipe));
        }
        void Wind(bool flat, float dt)
        {
            wind = Mathf.MoveTowards(wind, near && !flat ? 1 : 0, dt / 0.35f); if (wind <= 0) return;
            float w = wind * wind * (3 - 2 * wind); var q = Quaternion.LookRotation(-front, Vector3.up);
            var eye = skull.rotation * Vector3.forward; skull.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(eye, Vector3.RotateTowards(eye, (tip + rim) / 2 - skull.position, 0.9f, 0)), 0.8f * w) * skull.rotation;
            Pinch(right, tip + front * 0.012f, q * new Vector3(-0.3f, 0.5f, 0.8f).normalized, q * new Vector3(-0.7f, -0.6f, 0.2f), q * new Vector3(0.8f, -1f, -0.2f), w);
            Rest(left, rim + q * new Vector3(-0.2f, -0.34f, -0.02f), q * new Vector3(0.15f, 1f, 0.12f).normalized, q * Vector3.forward, q * new Vector3(-0.8f, -1f, -0.3f), w * (1 - pipe));
        }
        static void Rest(Arm m, Vector3 to, Vector3 f, Vector3 n, Vector3 pole, float w)
        {
            if (w <= 0) return; n = (n - f * Vector3.Dot(n, f)).normalized; Quaternion u0 = m.up.rotation, f0 = m.fore.rotation, h0 = m.hand.rotation;
            for (int i = 1; i < 5; i++) for (int j = 0; j < 3; j++) { var b = m.fingers[i][j]; b.localRotation = Quaternion.Slerp(b.localRotation, Quaternion.identity, w); }
            Face(m, f, n); Fold(m, to - (m.fingers[2][0].position - m.hand.position), pole); Face(m, f, n);
            var u1 = m.up.rotation; var f1 = m.fore.rotation; var h1 = m.hand.rotation;
            m.up.rotation = Quaternion.Slerp(u0, u1, w); m.fore.rotation = Quaternion.Slerp(f0, f1, w); m.hand.rotation = Quaternion.Slerp(h0, h1, w);
        }
        static Vector3 End(Arm m, int i) => m.fingers[i][2].position + (m.fingers[i][2].position - m.fingers[i][1].position) * 0.9f;
        static void Pinch(Arm m, Vector3 to, Vector3 f, Vector3 n, Vector3 pole, float w)
        {
            if (w <= 0) return; n = (n - f * Vector3.Dot(n, f)).normalized; var over = Vector3.Cross(f, n); Quaternion u0 = m.up.rotation, f0 = m.fore.rotation, h0 = m.hand.rotation; bool thumb = m.fingers[0].All(j => j);
            for (int i = thumb ? 0 : 1; i < 5; i++) for (int j = 0; j < 3; j++) { var b = m.fingers[i][j]; b.localRotation = Quaternion.Slerp(b.localRotation, Quaternion.identity, w); }
            Face(m, f, n);
            for (int i = 1; i < 5; i++) for (int j = 0; j < 3; j++) m.fingers[i][j].Rotate(over, Nip[i - 1][j] * w, Space.World);
            if (thumb) { var t = m.fingers[0][0]; t.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(End(m, 0) - t.position, End(m, 1) + n * 0.012f - t.position), w) * t.rotation; }
            var grip = thumb ? End(m, 1) * 0.6f + End(m, 0) * 0.4f : End(m, 1);
            Fold(m, to - (grip - m.hand.position), pole); Face(m, f, n);
            var u1 = m.up.rotation; var f1 = m.fore.rotation; var h1 = m.hand.rotation;
            m.up.rotation = Quaternion.Slerp(u0, u1, w); m.fore.rotation = Quaternion.Slerp(f0, f1, w); m.hand.rotation = Quaternion.Slerp(h0, h1, w);
        }
        static Vector3 Tips(Arm m) { Vector3 Tip(int i) => m.fingers[i][2].position + (m.fingers[i][2].position - m.fingers[i][1].position) * 0.9f; return (Tip(1) + Tip(2)) / 2; }

        static void Face(Arm m, Vector3 f, Vector3 n)
        {
            Transform index = m.fingers[1][0], little = m.fingers[4][0], middle = m.fingers[2][0]; if (!index || !little || !middle) return;
            var h = m.hand.position; var along = middle.position - h; var inner = -m.side * Vector3.Cross(index.position - h, little.position - h);
            m.hand.rotation = Quaternion.LookRotation(f, n) * Quaternion.Inverse(Quaternion.LookRotation(along, inner)) * m.hand.rotation;
        }

        static void Fold(Arm m, Vector3 to, Vector3 pole)
        {
            var s = m.up.position; var d = to - s; float len = Mathf.Clamp(d.magnitude, 0.1f, (m.a + m.b) * 0.985f); var dir = d.normalized; pole = (pole - dir * Vector3.Dot(pole, dir)).normalized;
            float x = (m.a * m.a - m.b * m.b + len * len) / (2 * len), y = Mathf.Sqrt(Mathf.Max(0, m.a * m.a - x * x)); var elbow = s + dir * x + pole * y;
            m.up.rotation = Quaternion.FromToRotation(m.fore.position - s, elbow - s) * m.up.rotation;
            m.fore.rotation = Quaternion.FromToRotation(m.hand.position - m.fore.position, s + dir * len - m.fore.position) * m.fore.rotation;
        }

        static void Bend(Arm m, Vector3 to, Transform body, Quaternion tilt, float w, out Vector3 palm)
        {
            Quaternion u0 = m.up.rotation, f0 = m.fore.rotation, h0 = m.hand.rotation; var middle = m.fingers[2][0]; Vector3 f = tilt * new Vector3(-0.15f * m.side, 0.1f, 1).normalized, n = tilt * new Vector3(-m.side, 0.25f, 0).normalized;
            Fold(m, to, body.rotation * new Vector3(0.45f * m.side, -1f, -0.35f)); Face(m, f, n);
            var u1 = m.up.rotation; var f1 = m.fore.rotation; var h1 = m.hand.rotation;
            m.up.rotation = Quaternion.Slerp(u0, u1, w); m.fore.rotation = Quaternion.Slerp(f0, f1, w); m.hand.rotation = Quaternion.Slerp(h0, h1, w);
            for (int i = 1; i < 5; i++) for (int j = 0; j < 3; j++) { var b = m.fingers[i][j]; if (b) b.Rotate(Vector3.Cross(f, n), (j == 0 ? 38f : 48f) * w, Space.World); }
            float reach = middle ? Vector3.Distance(m.hand.position, middle.position) : 0.09f; palm = m.hand.position + m.hand.rotation * Quaternion.Inverse(h1) * (f * reach * 0.85f + n * reach * 0.35f);
        }
    }
}
