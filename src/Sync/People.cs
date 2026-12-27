using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace NunMP.Sync
{
    public static class People
    {
        class Part { public string name; public bool cut; public Mesh mesh; public Texture2D tex; }
        class Body { public string[] bones; public int[] parent; public Vector3[] at; public List<Part> parts = new List<Part>(); public Avatar avatar; public float lips; }
        static readonly Dictionary<string, Body> ready = new Dictionary<string, Body>();
        static readonly Dictionary<Texture, Material> mats = new Dictionary<Texture, Material>();

        static readonly (string human, string bone)[] Human =
        {
            ("Hips", "pelvis"), ("Spine", "spine_01"), ("Chest", "spine_02"), ("UpperChest", "spine_03"), ("Neck", "neck_01"), ("Head", "head"),
            ("LeftShoulder", "clavicle_l"), ("LeftUpperArm", "upperarm_l"), ("LeftLowerArm", "lowerarm_l"), ("LeftHand", "hand_l"), ("RightShoulder", "clavicle_r"), ("RightUpperArm", "upperarm_r"), ("RightLowerArm", "lowerarm_r"), ("RightHand", "hand_r"),
            ("LeftUpperLeg", "thigh_l"), ("LeftLowerLeg", "calf_l"), ("LeftFoot", "foot_l"), ("LeftToes", "ball_l"), ("RightUpperLeg", "thigh_r"), ("RightLowerLeg", "calf_r"), ("RightFoot", "foot_r"), ("RightToes", "ball_r"),
        };
        static IEnumerable<(string human, string bone)> AllHuman()
        {
            foreach (var h in Human) yield return h;
            foreach (var side in new[] { ("Left", "_l"), ("Right", "_r") }) foreach (var f in new[] { ("Thumb", "thumb"), ("Index", "index"), ("Middle", "middle"), ("Ring", "ring"), ("Little", "pinky") })
                for (int i = 1; i <= 3; i++) yield return ($"{side.Item1} {f.Item1} {(i == 1 ? "Proximal" : i == 2 ? "Intermediate" : "Distal")}", $"{f.Item2}_0{i}{side.Item2}");
        }

        public static float Lips(string who) => Load(who)?.lips ?? 0.12f;
        public static GameObject Create(string who, Transform killer)
        {
            var like = killer.Find("Model/Hillbilly2")?.GetComponentInChildren<SkinnedMeshRenderer>(true); if (!like) return null;
            var b = Load(who); if (b == null) return null;
            var root = new GameObject("body"); root.SetActive(false);
            var t = Skeleton(b, root.transform);
            if (!b.avatar)
            {
                Stretch(b, t);
                b.avatar = AvatarBuilder.BuildHumanAvatar(root, new HumanDescription
                {
                    human = AllHuman().Where(h => b.bones.Contains(h.bone)).Select(h => new HumanBone { humanName = h.human, boneName = h.bone, limit = new HumanLimit { useDefaultValues = true } }).ToArray(),
                    skeleton = new[] { Bone(root.transform) }.Concat(t.Select(Bone)).ToArray(),
                    upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f, armStretch = 0.05f, legStretch = 0.05f, feetSpacing = 0,
                });
                b.avatar.hideFlags = HideFlags.DontUnloadUnusedAsset;
                if (!b.avatar.isValid || !b.avatar.isHuman) Plugin.Log.LogError("no human skeleton for " + who);
                for (int i = 0; i < t.Length; i++) { t[i].localPosition = Local(b, i); t[i].localRotation = Quaternion.identity; }
            }
            foreach (var p in b.parts)
            {
                var go = new GameObject(p.name); go.transform.SetParent(root.transform, false);
                var r = go.AddComponent<SkinnedMeshRenderer>(); r.sharedMesh = p.mesh; r.bones = t; r.rootBone = t[System.Array.IndexOf(b.bones, "pelvis")]; r.updateWhenOffscreen = true;
                r.sharedMaterial = Mat(p, like, killer); r.shadowCastingMode = like.shadowCastingMode; r.receiveShadows = like.receiveShadows; r.lightProbeUsage = like.lightProbeUsage;
            }
            foreach (var x in root.GetComponentsInChildren<Transform>(true)) x.gameObject.layer = like.gameObject.layer;
            root.AddComponent<Animator>().avatar = b.avatar;
            return root;
        }
        public static GameObject Figure(string who, SkinnedMeshRenderer like, Renderer[] near)
        {
            var b = Load(who); if (b == null) return null;
            var root = new GameObject("NunMP figure " + who); root.SetActive(false); var t = Skeleton(b, root.transform); Stretch(b, t);
            void Turn(string bone, Vector3 axis, float by) { int i = System.Array.IndexOf(b.bones, bone); if (i >= 0) t[i].Rotate(axis, by, Space.World); }
            Turn("upperarm_l", Vector3.forward, 74f); Turn("upperarm_r", Vector3.forward, -74f); Turn("lowerarm_l", Vector3.right, -14f); Turn("lowerarm_r", Vector3.right, -14f);
            var clear = near.Select(r => r ? r.sharedMaterial : null).FirstOrDefault(x => x && x.shader.name.StartsWith("psx/trasparent"))?.shader ?? Shader.Find("psx/trasparent/vertexlit color");
            foreach (var p in b.parts)
            {
                var go = new GameObject(p.name); go.transform.SetParent(root.transform, false);
                var r = go.AddComponent<SkinnedMeshRenderer>(); r.sharedMesh = p.mesh; r.bones = t; r.rootBone = t[System.Array.IndexOf(b.bones, "pelvis")]; r.updateWhenOffscreen = true;
                var m = new Material(like.sharedMaterial); if (p.cut && clear) m.shader = clear; m.mainTexture = p.tex; if (m.HasProperty("_Color")) m.color = Color.white; r.sharedMaterial = m;
            }
            return root;
        }
        static SkeletonBone Bone(Transform t) => new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = Vector3.one };
        static Vector3 Local(Body b, int i) => b.parent[i] < 0 ? b.at[i] : b.at[i] - b.at[b.parent[i]];
        static Transform[] Skeleton(Body b, Transform root)
        {
            var t = new Transform[b.bones.Length];
            for (int i = 0; i < t.Length; i++) { t[i] = new GameObject(b.bones[i]).transform; t[i].SetParent(b.parent[i] < 0 ? root : t[b.parent[i]], false); t[i].localPosition = Local(b, i); }
            return t;
        }
        static void Stretch(Body b, Transform[] t)
        {
            Transform T(string n) { int i = System.Array.IndexOf(b.bones, n); return i < 0 ? null : t[i]; }
            void Aim(string bone, string to, Vector3 dir) { var a = T(bone); var c = T(to); if (a && c) a.rotation = Quaternion.FromToRotation(c.position - a.position, dir) * a.rotation; }
            foreach (var s in new[] { ("_l", Vector3.left), ("_r", Vector3.right) })
            {
                Aim("upperarm" + s.Item1, "lowerarm" + s.Item1, s.Item2); Aim("lowerarm" + s.Item1, "hand" + s.Item1, s.Item2); Aim("hand" + s.Item1, "middle_01" + s.Item1, s.Item2);
                foreach (var f in new[] { "index", "middle", "ring", "pinky" }) { Aim($"{f}_01{s.Item1}", $"{f}_02{s.Item1}", s.Item2); Aim($"{f}_02{s.Item1}", $"{f}_03{s.Item1}", s.Item2); }
                Aim("thigh" + s.Item1, "calf" + s.Item1, Vector3.down); Aim("calf" + s.Item1, "foot" + s.Item1, Vector3.down); T("foot" + s.Item1).rotation = Quaternion.identity;
            }
        }

        static Material Mat(Part p, Renderer like, Transform killer)
        {
            if (mats.TryGetValue(p.tex, out var m) && m) return m;
            Shader s = null; if (p.cut) s = killer.GetComponentsInChildren<Renderer>(true).Select(r => r.sharedMaterial).FirstOrDefault(x => x && x.shader.name.StartsWith("psx/trasparent"))?.shader ?? Shader.Find("psx/trasparent/vertexlit color");
            m = new Material(like.sharedMaterial); if (s) m.shader = s;
            m.mainTexture = p.tex; if (m.HasProperty("_Color")) m.color = Color.white; m.hideFlags = HideFlags.DontUnloadUnusedAsset; return mats[p.tex] = m;
        }

        static Body Load(string who)
        {
            if (ready.TryGetValue(who, out var had)) return had;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("NunMP.people." + who + ".nmc"))
            {
                if (s == null) { Plugin.Log.LogError("no such character: " + who); return null; }
                var r = new BinaryReader(s); r.ReadBytes(4); var b = new Body(); int n = r.ReadByte(); b.bones = new string[n]; b.parent = new int[n]; b.at = new Vector3[n];
                for (int i = 0; i < n; i++) { b.bones[i] = r.ReadString(); b.parent[i] = r.ReadSByte(); b.at[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); }
                var binds = b.at.Select(a => Matrix4x4.Translate(-a)).ToArray();
                for (int k = r.ReadByte(); k > 0; k--)
                {
                    var p = new Part { name = r.ReadString(), cut = r.ReadBoolean() }; int vs = r.ReadUInt16(), ts = r.ReadUInt16();
                    var v = new Vector3[vs]; var no = new Vector3[vs]; var uv = new Vector2[vs]; var w = new BoneWeight[vs];
                    for (int i = 0; i < vs; i++)
                    {
                        v[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); no[i] = new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()).normalized; uv[i] = new Vector2(r.ReadUInt16() / 65535f, r.ReadUInt16() / 65535f);
                        w[i] = new BoneWeight { boneIndex0 = r.ReadByte(), boneIndex1 = r.ReadByte(), boneIndex2 = r.ReadByte(), boneIndex3 = r.ReadByte() }; float a = r.ReadByte(), c = r.ReadByte(), d = r.ReadByte(), e = r.ReadByte(), sum = a + c + d + e; w[i].weight0 = a / sum; w[i].weight1 = c / sum; w[i].weight2 = d / sum; w[i].weight3 = e / sum;
                    }
                    if (p.name == "skin" || p.name == "sack") foreach (var x in v) { var d = x - b.at[System.Array.IndexOf(b.bones, "head")]; if (Mathf.Abs(d.x) < 0.022f && d.y > -0.05f && d.y < -0.02f) b.lips = Mathf.Max(b.lips, d.z); }
                    var tri = new int[ts * 3]; for (int i = 0; i < tri.Length; i++) tri[i] = r.ReadUInt16();
                    if (p.cut) tri = tri.Concat(Enumerable.Range(0, ts).SelectMany(i => new[] { tri[i * 3], tri[i * 3 + 2], tri[i * 3 + 1] })).ToArray();
                    p.mesh = new Mesh { name = who + " " + p.name, vertices = v, normals = no, uv = uv, triangles = tri, boneWeights = w, bindposes = binds, hideFlags = HideFlags.DontUnloadUnusedAsset }; p.mesh.RecalculateBounds();
                    p.tex = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = who + " " + p.name, wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.DontUnloadUnusedAsset }; p.tex.LoadImage(r.ReadBytes(r.ReadInt32()), true); p.tex.filterMode = FilterMode.Point;
                    b.parts.Add(p);
                }
                return ready[who] = b;
            }
        }
    }
}
