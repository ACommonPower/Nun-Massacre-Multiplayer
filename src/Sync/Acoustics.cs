using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NunMP.Net;
using UnityEngine;
using UnityEngine.AI;

namespace NunMP.Sync
{
    public struct Heard { public float far, cutoff, loss, way, turn; public Vector3 dir; public int walls, doors, floors; }

    public class Acoustics : MonoBehaviour
    {
        const float Wall = 9f, Door = 5f, Slab = 13f, Most = 40f, Bend = 0.03f, HeadHigh = 1.3f;
        static int solid = -1, door;
        static int Solid { get { if (solid == -1) { door = LayerMask.NameToLayer("Door"); solid = LayerMask.GetMask("Wall", "Ground", "Ceiling", "Door", "Default"); } return solid; } }
        static readonly NavMeshPath path = new NavMeshPath(); static readonly Vector3[] corners = new Vector3[48];

        static float Through(Vector3 a, Vector3 b, ref Heard h)
        {
            var d = b - a; float left = d.magnitude; if (left < 0.05f) return 0; d /= left; float loss = 0; int mask = Solid;
            for (int i = 0; i < 9 && left > 0.05f && Physics.Raycast(a, d, out var hit, left, mask, QueryTriggerInteraction.Ignore); i++)
            {
                var s = hit.collider.bounds.size;
                if (hit.collider.gameObject.layer == door) { loss += Door; h.doors++; }
                else if (hit.collider.attachedRigidbody && !hit.collider.attachedRigidbody.isKinematic || Mathf.Max(s.x, s.y, s.z) < 1.2f) { }
                else if (Mathf.Abs(hit.normal.y) > 0.6f) { loss += Slab; h.floors++; }
                else { loss += Wall; h.walls++; }
                a = hit.point + d * 0.08f; left -= hit.distance + 0.08f;
            }
            return Mathf.Min(loss, Most);
        }

        public static Heard Hear(Vector3 from, Vector3 ear, float fromUp = 1.3f)
        {
            var h = new Heard(); var to = from - ear; float d = Mathf.Max(0.3f, to.magnitude); h.dir = to / d; h.loss = Through(from, ear, ref h);
            float direct = Mathf.Pow(10, -h.loss / 20f) / d, round = 0, pitch = 0; h.way = d; Vector3 door_ = h.dir;
            if (h.loss > 0 && Round(from - Vector3.up * fromUp, ear, out float len, out float turn, out var side, ref h))
            {
                h.way = len; h.turn = turn; pitch = turn * Bend; round = Mathf.Pow(10, -pitch / 20f) / Mathf.Max(1f, len); door_ = side;
            }
            float a = direct * direct, b = round * round; h.far = Mathf.Min(1f / Mathf.Sqrt(a + b), 400f);
            float k = b / (a + b); h.dir = Vector3.Slerp(h.dir, door_, k);
            h.cutoff = Mathf.Exp(Mathf.Lerp(Mathf.Log(Dull(h.loss)), Mathf.Log(Dull(pitch * 0.55f)), k));
            return h;
        }
        static float Dull(float loss) => Mathf.Clamp(22000f * Mathf.Pow(10, -loss * 0.13f), 350f, 22000f);

        static bool Round(Vector3 a, Vector3 ear, out float len, out float turn, out Vector3 dir, ref Heard h)
        {
            len = turn = 0; dir = default; var b = ear - Vector3.up * HeadHigh;
            if (!NavMesh.SamplePosition(a, out var ha, 1.6f, NavMesh.AllAreas) || !NavMesh.SamplePosition(b, out var hb, 1.6f, NavMesh.AllAreas)) return false;
            if (!NavMesh.CalculatePath(hb.position, ha.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) return false;
            int n = path.GetCornersNonAlloc(corners); if (n < 2) return false;
            var up = Vector3.up * HeadHigh; int shut = 0;
            for (int i = 1; i < n; i++)
            {
                var s = corners[i] - corners[i - 1]; len += s.magnitude; if (i > 1) turn += Vector3.Angle(corners[i - 1] - corners[i - 2], s);
                if (len > 70f) return false;
                var x = new Heard(); if (i < 14 && s.sqrMagnitude > 0.04f) { var o = corners[i - 1] + up; float left = s.magnitude; var u = s / left; for (int j = 0; j < 3 && Physics.Raycast(o, u, out var hit, left, 1 << door, QueryTriggerInteraction.Ignore); j++) { shut++; o = hit.point + u * 0.2f; left -= hit.distance + 0.2f; } }
            }
            turn += Mathf.Min(shut, 6) * Door / Bend; h.doors = Mathf.Max(h.doors, shut);
            for (int i = 1; i < n; i++) { dir = corners[i] + up - ear; if (dir.magnitude > 1.2f) break; }
            dir = dir.sqrMagnitude > 0.01f ? dir.normalized : (a - ear).normalized; return true;
        }

        public static Vector3 Ear => Camera.main ? Camera.main.transform.position : Vector3.zero;

        public class Spot
        {
            Vector3 dir; float far = -1, cut = 22000, next; Heard h;
            public Heard Last => h;
            public void Place(Transform source, AudioLowPassFilter lp, Vector3 at, float fromUp, float top = 22000)
            {
                var cam = Camera.main; if (!cam) return; var ear = cam.transform.position;
                if (Time.unscaledTime >= next) { next = Time.unscaledTime + Random.Range(0.12f, 0.18f); h = Hear(at, ear, fromUp); }
                bool first = far < 0; float k = first ? 1 : 1 - Mathf.Exp(-9f * Time.unscaledDeltaTime);
                var want = h.loss > 0 ? h.dir : (at - ear).normalized; float d = h.loss > 0 ? h.far : Vector3.Distance(at, ear);
                dir = first ? want : Vector3.Slerp(dir, want, k); far = first ? d : Mathf.Lerp(far, d, k); cut = first ? h.cutoff : Mathf.Exp(Mathf.Lerp(Mathf.Log(cut), Mathf.Log(h.cutoff), k));
                source.position = ear + dir.normalized * far; if (lp) lp.cutoffFrequency = Mathf.Min(top, cut);
            }
            public void Reset() { far = -1; next = 0; }
        }

        static readonly float[] Reach = { 1f, 1f, 1f, 1.1f, 1.2f };
        public static float Scale = 0.5f, Air = 1.15f; public static string LastNoise = "-";
        public static float ToHer(Vector3 at, Vector3 her, float loud, out Heard h)
        {
            h = Hear(at + Vector3.up * 0.3f, her + Vector3.up * 1.6f, 0.3f);
            float d = Vector3.Distance(at, her); return h.loss <= 0 ? d / Air : Mathf.Max(d / Air, h.far / (Scale * Mathf.Clamp(loud, 3f, 22f)));
        }
        static float Ears => Reach[Mathf.Clamp((int)DifficultyController.CurrentDifficulty, 0, Reach.Length - 1)];
        public static float Blur;

        [HarmonyPatch(typeof(Detectable.NoiseAlertMaster), nameof(Detectable.NoiseAlertMaster.SendAlert))]
        static class HerEars
        {
            static bool Prefix(Detectable.NoiseAlertMaster __instance, Vector3 alertPos, float alertRadius)
            {
                if (!Targets.HostMP || !Rules.RealEars || !NunSync.Killer) return true;
                if (__instance.prevPos == alertPos && __instance.prevRad == alertRadius) return false;
                __instance.prevPos = alertPos; __instance.prevRad = alertRadius;
                var her = NunSync.Killer.transform; float reach = alertRadius * Ears + 0.3f;
                if (Vector3.Distance(her.position, alertPos) > reach * Air) return false;
                float d = ToHer(alertPos, her.position, alertRadius, out var h); bool hears = d <= reach;
                LastNoise = $"r={alertRadius:0.0} {Vector3.Distance(her.position, alertPos):0.0} m away, sounds like {d:0.0} (walls {h.walls} doors {h.doors} floors {h.floors} round {h.way:0.0}) {(hears ? "HEARD" : "not heard")}";
                if (!hears) return false;
                Blur = Mathf.Clamp01(d / reach); Message.Detectable.NoiseAlertEvent?.Invoke(her, alertPos, alertRadius);
                return false;
            }
        }

        class Source { public AudioSource a; public AudioLowPassFilter lp; public bool on; public float cut = 22000, want = 22000, next; }
        static readonly Dictionary<AudioSource, Source> world = new Dictionary<AudioSource, Source>(); float nextLook;
        public static string Debug => $"{world.Count} world sounds, {world.Values.Count(s => s.on)} playing, {world.Values.Count(s => s.on && s.cut < 20000)} muffled | her: {LastNoise}";

        void LateUpdate()
        {
            if (!GameFlow.InGame) { if (world.Count > 0) world.Clear(); return; }
            var cam = Camera.main; if (!cam) return; var ear = cam.transform.position;
            if (Time.unscaledTime >= nextLook) { nextLook = Time.unscaledTime + 2.5f; Collect(); }
            foreach (var s in world.Values)
            {
                if (!s.a) continue;
                bool on = s.a.isPlaying; if (!on) { s.on = false; continue; }
                float d = Vector3.Distance(s.a.transform.position, ear);
                if (!s.on || Time.unscaledTime >= s.next)
                {
                    bool fresh = !s.on; s.on = true; s.next = Time.unscaledTime + Random.Range(0.2f, 0.3f);
                    s.want = d < 0.8f || d > Mathf.Min(45f, s.a.maxDistance * 1.2f) ? 22000 : Hear(s.a.transform.position, ear, 0.8f).cutoff;
                    if (fresh) s.cut = s.want;
                    if (s.want < 20000 && !s.lp) s.lp = s.a.gameObject.AddComponent<AudioLowPassFilter>();
                }
                s.cut = Mathf.Exp(Mathf.Lerp(Mathf.Log(s.cut), Mathf.Log(s.want), 1 - Mathf.Exp(-9f * Time.unscaledDeltaTime)));
                if (s.lp) { s.lp.cutoffFrequency = s.cut; s.lp.enabled = s.cut < 21000; }
            }
        }

        static void Collect()
        {
            foreach (var gone in world.Keys.Where(k => !k).ToList()) world.Remove(gone);
            var me = PlayerSync.Local ? PlayerSync.Local.transform : null; var her = NunSync.Killer ? NunSync.Killer.transform.parent : null;
            foreach (var a in FindObjectsOfType<AudioSource>())
            {
                if (world.ContainsKey(a) || a.spatialBlend < 0.9f || a.bypassEffects || a.name.StartsWith("NunMP") || a.GetComponent<AudioLowPassFilter>()) continue;
                if (me && a.transform.IsChildOf(me) || her && a.transform.IsChildOf(her)) continue;
                world[a] = new Source { a = a };
            }
        }
    }
}
