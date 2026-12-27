using System.Collections.Generic;
using System.Linq;
using GrannyClone;
using UnityEngine;

namespace NunMP.Sync
{
    public class Grip
    {
        const float Let = 0.13f, Swing = 0.55f, Glide = 0.16f;
        readonly Puppet p; string id = ""; GameObject prop; bool left0; Vector3 from; Quaternion spin; Vector3 mid, half, turn; bool head, wide, thin;
        float hold, reach, thrown = 9; ItemInteractable flying; Animator of;
        class Arm { public Transform up, fore, hand; public Transform[][] fingers; public float a, b; public int side; }
        Arm right, left; Transform chest;
        public static int Shown, Throws;
        public string Debug => $"holds={(id == "" ? "nothing" : id.Substring(id.LastIndexOf('/') + 1))} prop={(prop ? prop.activeSelf.ToString() : "none")} size={half * 2:F2} hold={hold:0.00} thrown={thrown:0.0} hand={(right?.hand ? right.hand.position.ToString("F2") : "-")} prop at={(prop ? prop.transform.TransformPoint(mid).ToString("F2") : "-")}";
        public Grip(Puppet of) { p = of; }

        public void Take(string what)
        {
            what = what ?? ""; if (what == id || flying) return;
            id = what; Drop(); if (id == "") return;
            var it = WorldSync.Find<ItemInteractable>(id); if (it) Make(it);
        }
        void Drop() { if (prop) Object.Destroy(prop); prop = null; }
        public void Hide() { if (prop) prop.SetActive(false); hold = reach = 0; Free(); }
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
            prop = new GameObject("held"); prop.transform.localScale = it.InitialScale.sqrMagnitude > 0 ? it.InitialScale : root.localScale;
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
            x.a = Vector3.Distance(x.up.position, x.fore.position); x.b = Vector3.Distance(x.fore.position, x.hand.position); return x;
        }

        public void Step(Animator a, bool flat, bool low, float dt)
        {
            if (of != a) { of = a; if (!a.isHuman) return; right = Limb(a, true); left = Limb(a, false); chest = a.GetBoneTransform(HumanBodyBones.Chest); }
            if (right == null) return;
            bool swinging = thrown < Swing; thrown += dt;
            if (flying && (thrown >= Let + Glide || thrown >= Let && !prop)) { Free(); id = ""; Drop(); }
            bool gone = flying && thrown >= Let;
            if (!gone) left0 = false;
            bool on = prop && !flat;
            if (prop && prop.activeSelf != on) prop.SetActive(on);
            hold = Mathf.MoveTowards(hold, (on || swinging) && !flat ? 1 : 0, dt / 0.22f); reach = Mathf.MoveTowards(reach, on && wide && !thin && !swinging ? 1 : 0, dt / 0.22f);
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

        static void Bend(Arm m, Vector3 to, Transform body, Quaternion tilt, float w, out Vector3 palm)
        {
            Quaternion u0 = m.up.rotation, f0 = m.fore.rotation, h0 = m.hand.rotation; var s = m.up.position; var d = to - s; float len = Mathf.Clamp(d.magnitude, 0.1f, (m.a + m.b) * 0.985f); var dir = d.normalized;
            var pole = body.rotation * new Vector3(0.45f * m.side, -1f, -0.35f); pole = (pole - dir * Vector3.Dot(pole, dir)).normalized;
            float x = (m.a * m.a - m.b * m.b + len * len) / (2 * len), y = Mathf.Sqrt(Mathf.Max(0, m.a * m.a - x * x)); var elbow = s + dir * x + pole * y;
            m.up.rotation = Quaternion.FromToRotation(m.fore.position - s, elbow - s) * m.up.rotation;
            m.fore.rotation = Quaternion.FromToRotation(m.hand.position - m.fore.position, s + dir * len - m.fore.position) * m.fore.rotation;
            Transform index = m.fingers[1][0], little = m.fingers[4][0], middle = m.fingers[2][0]; Vector3 f = tilt * new Vector3(-0.15f * m.side, 0.1f, 1).normalized, n = tilt * new Vector3(-m.side, 0.25f, 0).normalized;
            if (index && little && middle)
            {
                var h = m.hand.position; var along = middle.position - h; var inner = -m.side * Vector3.Cross(index.position - h, little.position - h);
                m.hand.rotation = Quaternion.LookRotation(f, n) * Quaternion.Inverse(Quaternion.LookRotation(along, inner)) * m.hand.rotation;
            }
            var u1 = m.up.rotation; var f1 = m.fore.rotation; var h1 = m.hand.rotation;
            m.up.rotation = Quaternion.Slerp(u0, u1, w); m.fore.rotation = Quaternion.Slerp(f0, f1, w); m.hand.rotation = Quaternion.Slerp(h0, h1, w);
            for (int i = 1; i < 5; i++) for (int j = 0; j < 3; j++) { var b = m.fingers[i][j]; if (b) b.Rotate(Vector3.Cross(f, n), (j == 0 ? 38f : 48f) * w, Space.World); }
            float reach = middle ? Vector3.Distance(m.hand.position, middle.position) : 0.09f; palm = m.hand.position + m.hand.rotation * Quaternion.Inverse(h1) * (f * reach * 0.85f + n * reach * 0.35f);
        }
    }
}
