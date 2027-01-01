using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace NunMP
{
    static class Lab
    {
        static GameObject Body(int kind, out Animator a)
        {
            var killer = Sync.NunSync.Killer; var root = new GameObject("lab"); var body = Sync.Characters.Create(kind, killer.transform); body.transform.SetParent(root.transform, false); body.SetActive(true);
            a = body.GetComponentInChildren<Animator>(); a.runtimeAnimatorController = killer.GetComponent<Animator>().runtimeAnimatorController; a.applyRootMotion = false; a.cullingMode = AnimatorCullingMode.AlwaysAnimate; a.enabled = false; return root;
        }
        public static float Hush;
        class Meter : MonoBehaviour
        {
            public GameObject Only; Sink sink; int calm;
            public double Sum { get => sink ? sink.Sum : 0; set { if (sink) sink.Sum = value; } }
            public int N { get => sink ? sink.N : 0; set { if (sink) sink.N = value; } }
            public float Peak { get => sink ? sink.Peak : 0; set { if (sink) sink.Peak = value; } }
            void Update()
            {
                foreach (var s in FindObjectsOfType<AudioSource>()) { s.mute = s.gameObject != Only; s.ignoreListenerVolume = false; s.bypassListenerEffects = false; }
                var ear = FindObjectOfType<AudioListener>();
                if (!ear || !sink || sink.gameObject != ear.gameObject) { Hush = 0; AudioListener.volume = 0; calm = 0; sink = ear ? ear.GetComponent<Sink>() ?? ear.gameObject.AddComponent<Sink>() : null; }
                else if (++calm > 20 && sink.Runs > 5) Hush = 1;
            }
        }
        class Sink : MonoBehaviour
        {
            public double Sum; public int N, Runs; public float Peak;
            void OnAudioFilterRead(float[] d, int channels) { foreach (var x in d) { Sum += x * x; Peak = Mathf.Max(Peak, Mathf.Abs(x)); } N += d.Length; Runs++; System.Array.Clear(d, 0, d.Length); }
        }
        static Meter meter;
        public static System.Collections.IEnumerator Nun()
        {
            Result = ""; var a = Resources.FindObjectsOfTypeAll<Sync.Louder>().Select(x => x.GetComponent<AudioSource>()).FirstOrDefault(x => x.gameObject.activeInHierarchy && x.clip && x.spatialBlend < 0.5f); if (!a) { Result = "no source"; yield break; }
            if (!meter) meter = new GameObject("meter").AddComponent<Meter>(); meter.Only = a.gameObject; int was = Time.captureFramerate; bool tape = AudioRenderer.Start(); Time.captureFramerate = 30; float vol = a.volume; int pumped = 0;
            for (int i = 0; i < 150; i++)
            {
                yield return new WaitForEndOfFrame(); int n = tape ? AudioRenderer.GetSampleCountForCaptureFrame() * 2 : 0; if (n > 0) using (var b = new Unity.Collections.NativeArray<float>(n, Unity.Collections.Allocator.Temp)) { AudioRenderer.Render(b); pumped += n; }
                if (i == 60) { a.volume = 1; a.Play(); }
            }
            a.Stop(); a.volume = vol; if (tape) AudioRenderer.Stop(); Time.captureFramerate = was; Result = $"measured {a.name}/{a.clip.name} at the ear peak={meter.Peak:0.000} tape={tape} samples={pumped} open={Hush}"; Object.Destroy(meter.gameObject); Hush = 0; AudioListener.volume = 0;
        }
        public static string Mic()
        {
            var T = typeof(Sync.DirectMic); System.Reflection.FieldInfo F(string n) => HarmonyLib.AccessTools.Field(T, n);
            if (Microphone.devices.Any(d => Microphone.IsRecording(d))) return "a microphone is running";
            var was = F("clip").GetValue(null); var at = F("readPos").GetValue(null); var until = F("ToneUntil").GetValue(null); var sb = new StringBuilder();
            F("clip").SetValue(null, AudioClip.Create("lab mic", Sync.Voice.Rate, 1, Sync.Voice.Rate, false)); F("ToneUntil").SetValue(null, Time.unscaledTime + 9f);
            foreach (var n in new[] { 1, 7, 800, 333, 960, 4800, 12000, Sync.Voice.Rate - 1, 800 })
            {
                F("readPos").SetValue(null, Sync.Voice.Rate - n); var enc = Sync.DirectMic.Read(out var level, out var frames, true); var back = enc == null ? new byte[0] : Sync.DirectMic.Decode(250, enc);
                sb.Append($"{n}: echo={Sync.DirectMic.PcmBytes / 2} rms={Sync.Voice.Rms(Sync.DirectMic.Pcm, Sync.DirectMic.PcmBytes):0.000} level={level:0.000} frames={frames} sent={back.Length / 2} rms={(back.Length == 0 ? 0 : Sync.Voice.Rms(back, back.Length)):0.000}\n");
            }
            F("clip").SetValue(null, was); F("readPos").SetValue(null, at); F("ToneUntil").SetValue(null, until); Sync.DirectMic.Forget(250); return sb.ToString();
        }
        public static string Ear()
        {
            var sb = new StringBuilder(); var rnd = new System.Random(4);
            float Noise(float level) => level * (0.75f + 0.5f * (float)rnd.NextDouble());
            void Run(string name, System.Func<float, float> at, System.Func<float, bool> talks, System.Func<float, float> others = null)
            {
                Sync.DirectMic.Deaf(); float open = -1; int talk = 0, heard = 0, quiet = 0, wrong = 0, howl = 0; float firstHowl = -1;
                for (float t = 0; t < 40f; t += 1f / 60f)
                {
                    Sync.DirectMic.Listen(at(t), 1000f + t, others == null ? 0 : Mathf.Max(others(Mathf.Floor(t * 4f) / 4f), others(t + 0.15f) > 0 ? 0.08f : 0)); if (Sync.DirectMic.Voiced) open = t + 0.5f; bool on = t < open;
                    if (Sync.DirectMic.Howls) { howl++; if (firstHowl < 0) firstHowl = t; }
                    if (t < 2f) continue; if (talks(t)) { talk++; if (on) heard++; } else if (!talks(t - 0.6f)) { quiet++; if (on) wrong++; }
                }
                sb.AppendLine($"{name}: speech sent {(talk == 0 ? 0 : 100f * heard / talk):0}%, silence sent {(quiet == 0 ? 0 : 100f * wrong / quiet):0}%, howl seen {(firstHowl < 0 ? "never" : $"after {firstHowl:0.0} s")}");
            }
            bool Says(float t) => t % 8f > 3f; float Voice(float t, float loud) => Says(t) ? loud * Mathf.Pow(Mathf.Abs(Mathf.Sin(t * 9f)), 0.7f) * (Mathf.Sin(t * 1.9f) > -0.85f ? 1f : 0.05f) : 0;
            Run("quiet room, normal voice", t => Noise(0.0006f) + Voice(t, 0.05f), Says);
            Run("quiet room, soft voice", t => Noise(0.0006f) + Voice(t, 0.012f), Says);
            Run("loud fan, normal voice", t => Noise(0.006f) + Voice(t, 0.05f), Says);
            Run("loud fan, nobody talks", t => Noise(0.006f), t => false);
            Run("nobody talks", t => Noise(0.0006f), t => false);
            Run("muted microphone", t => 0, t => false);
            Run("fan switched on after 20 s", t => Noise(t < 20f ? 0.0006f : 0.008f), t => false);
            Run("howling", t => 0.2f + Noise(0.02f), t => false);
            Run("talks without a pause", t => Noise(0.0006f) + 0.05f * (0.25f + 0.75f * Mathf.Abs(Mathf.Sin(t * 9f))), t => true);
            float Friend(float t) => t % 6f > 2f ? 0.12f * (0.3f + 0.7f * Mathf.Abs(Mathf.Sin(t * 7f))) : 0;
            Run("screaming", t => Noise(0.0006f) + (t > 5f ? 0.12f + Noise(0.03f) : 0), t => t > 5f);
            foreach (var g in new[] { 0.03f, 0.1f, 0.25f }) Run($"friend out of the speakers x{g}", t => Noise(0.0006f) + g * Friend(t - 0.12f), t => false, Friend);
            Run("friend out of the speakers, you talk too", t => Noise(0.0006f) + 0.05f * Friend(t - 0.12f) + Voice(t, 0.05f), Says, Friend);
            Run("friend in headphones, you talk too", t => Noise(0.0006f) + Voice(t, 0.05f), Says, Friend);
            Run("friend in headphones, you stay quiet", t => Noise(0.0006f), t => false, Friend);
            Sync.DirectMic.Deaf(); return sb.ToString();
        }
        public static string Rooms()
        {
            var o = Sync.Voice.Own; if (!o) return "talk first"; var room = HarmonyLib.AccessTools.Method(typeof(Sync.Speaker), "Room"); var mouth = HarmonyLib.AccessTools.Field(typeof(Sync.Speaker), "mouth"); var name = HarmonyLib.AccessTools.Field(typeof(Sync.Speaker), "room");
            var her = Sync.NunSync.Killer.transform.position; var by = new Dictionary<string, List<Vector3>>();
            foreach (var p in Object.FindObjectsOfType<NavDist.NavPt>().OrderByDescending(p => Vector3.Distance(p.transform.position, her)))
            { var at = p.transform.position; mouth.SetValue(o, at + Vector3.up * 1.6f); room.Invoke(o, new object[] { null }); var k = (string)name.GetValue(o); if (!by.TryGetValue(k, out var l)) by[k] = l = new List<Vector3>(); l.Add(at); }
            return string.Join("\n", by.Select(k => $"{k.Key} {k.Value.Count} {string.Join(" ; ", k.Value.Take(3).Select(v => $"{v.x:0.0} {v.y + 1.2f:0.0} {v.z:0.0}"))}"));
        }
        public static string Echo(string set)
        {
            var o = set.StartsWith("friend") ? Object.FindObjectsOfType<Sync.Speaker>().FirstOrDefault(s => !s.IsOwn) : Sync.Voice.Own; if (!o) return "nobody";
            if (!meter) meter = new GameObject("meter").AddComponent<Meter>(); meter.Only = o.gameObject; var rv = o.GetComponent<AudioReverbFilter>();
            if (set == "off") { rv.enabled = false; return "reverb off"; } if (set == "on") { rv.enabled = true; return "reverb on"; }
            if (set.StartsWith("as ")) { HarmonyLib.AccessTools.Method(typeof(Sync.Speaker), "Answer").Invoke(o, new object[] { set.Substring(3) }); HarmonyLib.AccessTools.Field(typeof(Sync.Speaker), "nextEnv").SetValue(o, Time.unscaledTime + 60f); return "as " + set.Substring(3); }
            if (set.StartsWith("vol ")) { HarmonyLib.AccessTools.Field(typeof(Sync.Speaker), "back").SetValue(o, float.Parse(set.Substring(4), System.Globalization.CultureInfo.InvariantCulture)); return "set"; }
            var r = $"rms={(meter.N == 0 ? 0 : System.Math.Sqrt(meter.Sum / meter.N)):0.0000} peak={meter.Peak:0.000} full={Hush} volume={o.GetComponent<AudioSource>().volume:0.00} | {o.Describe}";
            meter.Sum = 0; meter.N = 0; meter.Peak = 0; return r;
        }
        public static string Speeds()
        {
            var me = Sync.PlayerSync.Local; var f = me.firstPersonController; var sb = new StringBuilder($"walk={f.walkSpeed} run={f.runSpeed} crouch={f.crouchSpeed} interval={f.stepInterval} runlen={f.runStepLength}\n");
            var k = Sync.NunSync.Killer.GetComponent<Animator>(); sb.AppendLine(string.Join(" ", k.parameters.Select(p => p.name + ":" + p.type))); sb.AppendLine(string.Join(" ", k.runtimeAnimatorController.animationClips.Select(c => $"{c.name}({c.length:0.00}s v={c.averageSpeed.z:0.00} {(c.isLooping ? "loop" : "")})").Distinct()));
            foreach (var s in me.GetComponentsInChildren<AudioSource>(true)) sb.AppendLine($"{Plugin.Path_(s.transform)} clip={(s.clip ? s.clip.name : "-")} vol={s.volume} blend={s.spatialBlend} {s.rolloffMode} {s.minDistance}-{s.maxDistance} out={(s.outputAudioMixerGroup ? s.outputAudioMixerGroup.name : "-")}");
            sb.AppendLine("clips: " + string.Join(" ", f.footstepSounds.Concat(f.woodSteps).Concat(f.rubbleSteps).Concat(f.tileSteps).Select(c => c.name)));
            return sb.ToString();
        }
        public static string Beds()
        {
            var sb = new StringBuilder();
            foreach (var b in Object.FindObjectsOfType<GrannyClone.HideBedInteractable>())
            {
                var c = b.GetComponent<Collider>(); var inv = b.hidePt.position;
                bool up = Physics.Raycast(inv + Vector3.up * 0.05f, Vector3.up, out var h, 2f, ~(1 << LayerMask.NameToLayer("Player")), QueryTriggerInteraction.Ignore);
                sb.AppendLine($"{Plugin.Path_(b.transform)} hide={b.hidePt.position:F2} rot={b.hidePt.eulerAngles.y:0} exit={b.exitPt.position:F2} killer={b.killerPt.position:F2} head={b.headHeight} size={(c ? c.bounds.size.ToString("F1") : "-")} centre={(c ? c.bounds.center.ToString("F2") : "-")} above={(up ? h.distance.ToString("0.00") + " " + h.collider.name : "-")} pivot={b.pivotMine.position:F2} id={Sync.WorldSync.Id(b)}");
                foreach (var d in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back }) sb.Append(Physics.Raycast(inv + Vector3.up * 0.12f, d, out var q, 3f, ~(1 << LayerMask.NameToLayer("Player")), QueryTriggerInteraction.Ignore) ? $" {d}:{q.distance:0.00}({q.collider.name})" : $" {d}:free"); sb.AppendLine();
            }
            var cnt = new Dictionary<string, int>(); foreach (var c in Object.FindObjectsOfType<Collider>()) if (!c.isTrigger) { var k = LayerMask.LayerToName(c.gameObject.layer); cnt.TryGetValue(k, out var n); cnt[k] = n + 1; }
            sb.AppendLine("layers " + string.Join(" ", cnt.OrderByDescending(x => x.Value).Select(x => x.Key + "=" + x.Value)));
            var tg = new Dictionary<string, int>(); foreach (var c in Object.FindObjectsOfType<Collider>()) if (!c.isTrigger && LayerMask.LayerToName(c.gameObject.layer) == "Ground") { tg.TryGetValue(c.tag, out var n); tg[c.tag] = n + 1; }
            sb.AppendLine("ground tags " + string.Join(" ", tg.Select(x => x.Key + "=" + x.Value)));
            var au = Object.FindObjectsOfType<AudioSource>(); sb.AppendLine($"sources {au.Length}, 3D {au.Count(a => a.spatialBlend > 0.9f)}, playing {au.Count(a => a.isPlaying)}, with filter {au.Count(a => a.GetComponent<AudioLowPassFilter>())}");
            sb.AppendLine("playing 3D: " + string.Join(" | ", au.Where(a => a.isPlaying && a.spatialBlend > 0.5f).Select(a => $"{Plugin.Path_(a.transform)} {a.clip?.name} loop={a.loop} max={a.maxDistance}")));
            sb.AppendLine("doors " + string.Join(" ", Object.FindObjectsOfType<GrannyClone.MoveInteractable>().Take(4).Select(m => Plugin.Path_(m.transform) + ":" + LayerMask.LayerToName(m.gameObject.layer))));
            foreach (var r in Sync.NunSync.Killer.GetComponentsInChildren<NavDist.OccludedAudio>(true)) foreach (var x in r.AudioToOccludeMine) sb.AppendLine($"nun sound {Plugin.Path_(x.AudioSourceMine.transform)} max={x.DistanceNavMax} vol={x.VolumeMax}");
            return sb.ToString();
        }
        public static string Gait(int kind)
        {
            var root = Body(kind, out var a); var sb = new StringBuilder(); a.enabled = true;
            Transform L = a.GetBoneTransform(HumanBodyBones.LeftFoot), R = a.GetBoneTransform(HumanBodyBones.RightFoot), H = a.GetBoneTransform(HumanBodyBones.Hips);
            sb.AppendLine($"legs thigh={Vector3.Distance(a.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position, a.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position):0.000} calf={Vector3.Distance(a.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position, L.position):0.000}");
            foreach (bool crouch in new[] { false, true })
                for (float f = 0; f <= 1.001f; f += 0.1f)
                {
                    a.Rebind(); a.SetBool("OnGround", true); a.SetBool("Crouch", crouch); a.SetFloat("Forward", f); for (int i = 0; i < 120; i++) a.Update(1 / 60f);
                    float dt = 1 / 120f; var st = a.GetCurrentAnimatorStateInfo(0); float len = st.length / Mathf.Max(0.01f, st.speed * st.speedMultiplier); int n = Mathf.Clamp(Mathf.RoundToInt(len / dt), 20, 600); var l = new List<Vector3>(); var r = new List<Vector3>(); float hy = 0;
                    for (int i = 0; i < n; i++) { a.Update(dt); l.Add(L.position); r.Add(R.position); hy += H.position.y / n; }
                    float V(List<Vector3> p, out float share, out float lift) { float lo = p.Min(q => q.y), hi = p.Max(q => q.y); lift = hi - lo; float sum = 0; int c = 0; for (int i = 1; i < p.Count; i++) if (p[i].y < lo + 0.02f + lift * 0.1f) { sum += -(p[i].z - p[i - 1].z) / dt; c++; } share = (float)c / p.Count; return c > 0 ? sum / c : 0; }
                    float vl = V(l, out var sl, out var ll), vr = V(r, out var sr, out var lr);
                    sb.AppendLine($"crouch={(crouch ? 1 : 0)} f={f:0.0} cycle={len:0.00}s ground speed L={vl:0.00} R={vr:0.00} contact={sl:0.00}/{sr:0.00} lift={ll:0.00} reach={l.Max(q => q.z) - l.Min(q => q.z):0.00} width={r.Average(q => q.x) - l.Average(q => q.x):0.00} hips={hy:0.00} ankle={l.Min(q => q.y):0.00}");
                }
            Object.Destroy(root); return sb.ToString();
        }

        public class Course { public string n; public float len; public System.Func<float, (Vector2 v, float yawRate, bool low)> go; public bool stairs; }
        public static readonly Course[] Courses =
        {
            new Course { n = "walk", len = 5, go = t => (new Vector2(0, t < 0.4f || t > 4.2f ? 0 : 3), 0, false) },
            new Course { n = "run", len = 5, go = t => (new Vector2(0, t < 0.4f || t > 4.2f ? 0 : 6), 0, false) },
            new Course { n = "crouch", len = 5, go = t => (new Vector2(0, t < 0.4f || t > 4.2f ? 0 : 2), 0, true) },
            new Course { n = "sideways", len = 6, go = t => (new Vector2(t < 0.4f || t > 5.4f ? 0 : t < 3 ? 3 : -3, 0), 0, false) },
            new Course { n = "back", len = 5, go = t => (new Vector2(0, t < 0.4f || t > 4.2f ? 0 : -3), 0, false) },
            new Course { n = "diagonal", len = 6, go = t => (new Vector2(2.1f, 2.1f) * (t < 0.4f || t > 5.4f ? 0 : t < 3 ? 1 : -1), 0, false) },
            new Course { n = "circle", len = 6, go = t => (new Vector2(0, t < 0.4f ? 0 : 6), t < 0.4f ? 0 : 110, false) },
            new Course { n = "turn", len = 5, go = t => (Vector2.zero, t < 0.5f ? 0 : t < 2 ? 120 : t < 3 ? 0 : -200, false) },
            new Course { n = "stop and go", len = 7, go = t => (new Vector2(0, (int)(t / 0.7f) % 2 == 0 ? 0 : (int)(t / 1.4f) % 2 == 0 ? 3 : 6), 0, (int)(t / 2.8f) % 2 == 1 && false) },
            new Course { n = "player", len = 9, go = t => { int k = (int)(t / 0.9f); var r = new System.Random(k * 77 + 5); return (new Vector2(r.Next(3) - 1, r.Next(4) == 0 ? -1 : 1).normalized * (r.Next(3) == 0 ? 6 : 3), (float)(r.NextDouble() - 0.5) * 260, r.Next(5) == 0); } },
            new Course { n = "stairs", len = 5, stairs = true, go = t => (new Vector2(0, t < 0.4f || t > 4.2f ? 0 : 3), 0, false) },
        };
        public class Score { public float slip, skate, snap, pop, duty, bob, strain, sunk, cross, reach, total; public override string ToString() => $"slip={slip * 100:0.0}cm/m skate={skate * 100:0.0}cm/m knee-snap={snap:0.000} pop={pop:0.000} duty-off={duty:0.00} bob={bob * 100:0.0}cm strain={strain * 100:0.00}cm sunk={sunk * 100:0.00}cm cross={cross:0.000} total={total:0.000}"; }
        static readonly Vector3 Place = new Vector3(0, -80, 0); static GameObject steps;
        static float Height(float z) => Mathf.Clamp(Mathf.Floor((z - 3f) / 0.29f) + 1, 0, 14) * 0.175f;

        public static Score Run(Course c, Sync.Gait.Tune tune, GameObject root, Animator a, Sync.Gait g, float fps, Score sum, System.Action<float> each = null)
        {
            float dt = 1 / fps; var s = new Score(); var body = a.transform; root.transform.SetPositionAndRotation(Place + (c.stairs ? Vector3.right * 50 : Vector3.zero), Quaternion.identity); var pos = root.transform.position; float yaw = 0, dist = 0, planted = 0, moving = 0, lo = 99, hi = -99, wantDuty = 0; int n = 0;
            var ip = new Sync.Interp(); float send = 0; var rnd = new System.Random(3); var late = new Queue<(float at, Vector3 p, float yaw, float sent, bool low)>(); Sync.Interp.Clock = 0; bool low = false, was = false; var wasFoot = new Vector3[2]; var wasPlant = new bool[2]; var wasKnee = new float[2]; var wasUp = Vector3.up; var acc = Vector3.zero; Vector3 lastHip = default; if (g != null) { g.T = tune; g.Lie(0.01f); }
            Transform[] ft = { a.GetBoneTransform(HumanBodyBones.LeftFoot), a.GetBoneTransform(HumanBodyBones.RightFoot) }, kn = { a.GetBoneTransform(HumanBodyBones.LeftLowerLeg), a.GetBoneTransform(HumanBodyBones.RightLowerLeg) }, th = { a.GetBoneTransform(HumanBodyBones.LeftUpperLeg), a.GetBoneTransform(HumanBodyBones.RightUpperLeg) }; var hips = a.GetBoneTransform(HumanBodyBones.Hips); var chest = a.GetBoneTransform(HumanBodyBones.Chest); float ankle = g != null ? g.Ankle : 0.082f; var lastPos = pos; bool begun = false;
            for (float t = 0; t < c.len; t += dt)
            {
                Sync.Interp.Clock = t + 1; var (v, yr, lw) = c.go(t); yaw += yr * dt; var mv = Quaternion.Euler(0, yaw, 0) * new Vector3(v.x, 0, v.y); pos += mv * dt; if (c.stairs) pos.y = Mathf.MoveTowards(pos.y, Place.y + Height(pos.z - Place.z + 0.12f), 4f * dt);
                if (t >= send) { send = t + 0.05f; late.Enqueue((t + 0.03f + (float)rnd.NextDouble() * 0.02f, pos, yaw, t + 1, lw)); }
                while (late.Count > 0 && late.Peek().at <= t) { var x = late.Dequeue(); ip.Push(x.p, x.yaw, x.sent); low = x.low; }
                if (!ip.Sample(out var p, out var y, out var vel)) continue; vel.y = 0; root.transform.SetPositionAndRotation(p, Quaternion.Euler(0, y, 0));
                if (g != null) g.Step(vel, low, false, dt); else { a.SetFloat("Forward", Mathf.Clamp01(vel.magnitude / 5f), 0.1f, dt); a.SetFloat("Turn", 0); a.SetBool("Crouch", low); a.SetBool("OnGround", true); a.Update(dt); }
                float step = begun ? Vector3.Distance(new Vector3(p.x, 0, p.z), new Vector3(lastPos.x, 0, lastPos.z)) : 0; lastPos = p; dist += step; n++; float sp = vel.magnitude; if (sp > 0.5f) { moving++; wantDuty += low || sp < 2 ? 0.6f : Mathf.Lerp(0.4f, 0.3f, Mathf.InverseLerp(2.4f, 6f, sp)); }
                for (int i = 0; i < 2; i++)
                {
                    var f = ft[i].position; float floor = c.stairs ? Place.y + Height(f.z - Place.z) : p.y, h = f.y - floor - ankle; float knee = Vector3.Angle(th[i].position - kn[i].position, f - kn[i].position);
                    if (begun)
                    {
                        var d = f - wasFoot[i]; d.y = 0; bool pl = g != null ? g.Planted(i) : h < 0.03f; if (pl && wasPlant[i]) s.slip += d.magnitude; if (h < 0.025f) s.skate += d.magnitude; if (pl && sp > 0.5f) planted += 0.5f;
                        float w = Mathf.Abs(knee - wasKnee[i]) / dt; s.snap += Mathf.Max(0, w - 950f) / 950f; s.sunk += Mathf.Max(0, -h - 0.01f); float fs = d.magnitude / dt; s.pop += Mathf.Max(0, fs - 2.3f * sp - 3.2f) / 5f; wasPlant[i] = pl;
                    }
                    wasFoot[i] = f; wasKnee[i] = knee;
                }
                var gap = ft[0].position - ft[1].position; s.cross += Mathf.Max(0, 0.1f - gap.magnitude) * 10; if (g != null) s.strain += Mathf.Max(0, g.Strain); float hy = hips.position.y - p.y; if (sp > 0.5f && t > 1.2f && !c.stairs && c.n != "player" && c.n != "stop and go") { lo = Mathf.Min(lo, hy); hi = Mathf.Max(hi, hy); }
                var up = chest.up; s.reach += Vector3.Angle(up, wasUp) / dt > 260 && begun ? 1 : 0; wasUp = up; begun = true; each?.Invoke(t);
            }
            Sync.Interp.Clock = -1; float dd = Mathf.Max(dist, 2f); s.slip /= dd; s.skate /= dd; s.snap /= n; s.pop /= n; s.strain /= n; s.sunk /= n; s.cross /= n; s.reach /= n; s.duty = moving > 0 ? Mathf.Abs(planted / moving - wantDuty / moving) : 0; s.bob = hi > lo ? hi - lo : 0.06f;
            s.total = s.slip * 6 + s.skate * 1.5f + s.snap * 6 + s.pop * 6 + s.duty * 1.2f + Mathf.Max(0, Mathf.Abs(s.bob - 0.07f) - 0.035f) * 6 + s.strain * 60 + s.sunk * 40 + s.cross * 2 + s.reach * 4;
            if (sum != null) { sum.slip += s.slip; sum.skate += s.skate; sum.snap += s.snap; sum.pop += s.pop; sum.duty += s.duty; sum.bob += s.bob; sum.strain += s.strain; sum.sunk += s.sunk; sum.cross += s.cross; sum.total += s.total; }
            return s;
        }
        static void Stairs()
        {
            if (steps) return; steps = new GameObject("lab stairs"); for (int i = 0; i < 14; i++) { var b = new GameObject("step") { layer = LayerMask.NameToLayer("Ground") }; b.transform.SetParent(steps.transform); var c = b.AddComponent<BoxCollider>(); float h = (i + 1) * 0.175f, len = i == 13 ? 12f : 0.29f; c.size = new Vector3(6, h, len); b.transform.position = Place + new Vector3(50, h / 2, 3f + i * 0.29f + len / 2); }
            Physics.SyncTransforms();
        }
        public static string Walks(int kind, bool old, float fps)
        {
            Stairs(); var root = Body(kind, out var a); a.enabled = true; var clips = Sync.NunSync.Killer.GetComponent<Animator>().runtimeAnimatorController.animationClips; Sync.Gait g = old ? null : new Sync.Gait(Sync.Characters.All[kind].file, a, a.transform, clips); if (g != null && !g.Ready) return "not ready";
            var sb = new StringBuilder(); var all = new Score(); var sw = System.Diagnostics.Stopwatch.StartNew(); foreach (var c in Courses) sb.AppendLine($"{c.n,-12} {Run(c, Sync.Gait.Now, root, a, g, fps, all)}"); all.slip /= Courses.Length; all.skate /= Courses.Length; all.bob /= Courses.Length; all.duty /= Courses.Length;
            sb.AppendLine($"ALL {all}  ({sw.ElapsedMilliseconds} ms)"); g?.Dispose(); Object.DestroyImmediate(root); return sb.ToString();
        }
        public static string Film(int kind, string course, string path, float from, float step, float turn)
        {
            Stairs(); var root = Body(kind, out var a); a.enabled = true; var clips = Sync.NunSync.Killer.GetComponent<Animator>().runtimeAnimatorController.animationClips; var g = new Sync.Gait(Sync.Characters.All[kind].file, a, a.transform, clips);
            const int W = 190, H = 330, N = 10; var tex = new Texture2D(W * N, H, TextureFormat.RGB24, false); var rt = new RenderTexture(W, H, 24); var cam = new GameObject("lab cam").AddComponent<Camera>(); cam.enabled = false; cam.targetTexture = rt; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.6f, 0.65f); cam.fieldOfView = 34; cam.nearClipPlane = 0.05f; cam.farClipPlane = 30;
            var sun = new GameObject("lab sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.1f; sun.transform.rotation = Quaternion.Euler(40, 60, 0); var amb = RenderSettings.ambientLight; var fog = RenderSettings.fog; RenderSettings.ambientLight = Color.white * 0.7f; RenderSettings.fog = false; int k = 0;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.DestroyImmediate(floor.GetComponent<Collider>()); floor.transform.rotation = Quaternion.Euler(90, 0, 0); floor.transform.localScale = Vector3.one * 60; floor.transform.position = Place; floor.GetComponent<Renderer>().material.color = new Color(0.35f, 0.33f, 0.3f);
            var c = Courses.First(x => x.n.StartsWith(course)); Run(c, Sync.Gait.Now, root, a, g, 60, null, t =>
            {
                if (k >= N || t < from + k * step) return; var p = root.transform.position; cam.transform.position = p + Quaternion.Euler(0, turn, 0) * new Vector3(3.6f, 1.15f, 0); cam.transform.LookAt(p + Vector3.up * 0.9f); foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>()) { r.updateWhenOffscreen = true; r.forceMatrixRecalculationPerRender = true; }
                cam.Render(); var was = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), k * W, 0); RenderTexture.active = was; k++;
            });
            tex.Apply(); System.IO.File.WriteAllBytes(path, tex.EncodeToPNG()); RenderSettings.ambientLight = amb; RenderSettings.fog = fog; g.Dispose(); cam.targetTexture = null; Object.DestroyImmediate(cam.gameObject); Object.DestroyImmediate(sun.gameObject); Object.DestroyImmediate(floor); Object.DestroyImmediate(root); rt.Release(); Object.Destroy(tex); return path + " " + k;
        }
        public static string Lag()
        {
            var sb = new StringBuilder();
            foreach (var (n, lag, jit, loss, spike) in new[] { ("good", 0.02f, 0.005f, 0f, 0f), ("far away", 0.12f, 0.02f, 0.01f, 0f), ("wifi", 0.05f, 0.08f, 0.05f, 0f), ("bad", 0.15f, 0.15f, 0.15f, 0f), ("awful", 0.25f, 0.25f, 0.3f, 0f), ("hiccups", 0.05f, 0.02f, 0.02f, 0.35f), ("dropouts", 0.05f, 0.02f, 0.02f, 1.2f), ("rising", 0.05f, 0.03f, 0.02f, -1f) })
            {
                float worstSpeed = 0, jerk = 0, err = 0, worstErr = 0; int frames = 0, stopped = 0, back = 0; int froze = 0, jumps = 0;
                for (int seed = 0; seed < 12; seed++)
                {
                    var rnd = new System.Random(seed * 31 + 7); var ip = new Sync.Interp(); var air = new List<(float at, Vector3 p, float yaw, float sent)>(); var truth = new List<(float t, Vector3 p)>(); Vector3 pos = Vector3.zero, was = Vector3.zero, wasV = Vector3.zero, dir = Vector3.forward * 3; float send = 0, turn = 0, yaw = 0; bool begun = false; const float dt = 1 / 60f;
                    for (float t = 0; t < 30; t += dt)
                    {
                        if (t >= turn) { turn = t + 0.6f + (float)rnd.NextDouble() * 1.6f; yaw += ((float)rnd.NextDouble() - 0.5f) * 180; dir = Quaternion.Euler(0, yaw, 0) * Vector3.forward * (rnd.Next(5) == 0 ? 0 : rnd.Next(2) == 0 ? 3 : 6); }
                        pos += dir * dt; truth.Add((t, pos));
                        if (t >= send) { send = t + 0.05f; if (rnd.NextDouble() >= loss) { float hold = spike > 0 && t % 6 < spike ? spike - t % 6 : 0; air.Add((t + lag + (spike < 0 && t > 10 && t < 20 ? 0.6f : 0) + (float)rnd.NextDouble() * jit + hold, pos, yaw, t + 100)); } }
                        Sync.Interp.Clock = t + 500; air.Sort((x, y) => x.at.CompareTo(y.at)); while (air.Count > 0 && air[0].at <= t) { ip.Push(air[0].p, air[0].yaw, air[0].sent); air.RemoveAt(0); }
                        if (!ip.Sample(out var p, out _, out _)) continue; if (begun && t > 2) { var v = (p - was) / dt; worstSpeed = Mathf.Max(worstSpeed, v.magnitude); jerk += (v - wasV).magnitude; frames++; if (v.magnitude < 0.05f && dir.magnitude > 1) stopped++; if (Vector3.Dot(v, wasV) < -1f) back++; wasV = v; float e = truth.Skip(System.Math.Max(0, truth.Count - 60)).Min(x => (x.p - p).magnitude); err += e; worstErr = Mathf.Max(worstErr, e); }
                        was = p; begun = true;
                    }
                    froze += ip.Froze; jumps += ip.Jumps;
                }
                sb.AppendLine($"{n,-9} top speed={worstSpeed:0.0} m/s change per frame={jerk / frames:0.000} stood still={100f * stopped / frames:0.0}% reversed={back} off path avg={err / frames * 100:0.0}cm worst={worstErr:0.00}m jumps={jumps} froze={100f * froze / frames:0.0}%");
            }
            Sync.Interp.Clock = -1; return sb.ToString();
        }
        public static string Hearing(int count, int seed)
        {
            var rnd = new System.Random(seed); var tri = UnityEngine.AI.NavMesh.CalculateTriangulation(); int nt = tri.indices.Length / 3; var area = new float[nt]; float sum = 0; for (int i = 0; i < nt; i++) { var a = tri.vertices[tri.indices[i * 3]]; sum += Vector3.Cross(tri.vertices[tri.indices[i * 3 + 1]] - a, tri.vertices[tri.indices[i * 3 + 2]] - a).magnitude; area[i] = sum; }
            Vector3 Pick() { int i = System.Array.BinarySearch(area, (float)rnd.NextDouble() * sum); if (i < 0) i = ~i; i = Mathf.Min(i, nt - 1); float u = (float)rnd.NextDouble(), v = (float)rnd.NextDouble(); if (u + v > 1) { u = 1 - u; v = 1 - v; } var a = tri.vertices[tri.indices[i * 3]]; return a + (tri.vertices[tri.indices[i * 3 + 1]] - a) * u + (tri.vertices[tri.indices[i * 3 + 2]] - a) * v; }
            var radii = new[] { 4f, 6f, 8f, 10f, 14f, 20f }; var was = new int[radii.Length]; var now = new int[radii.Length]; var open = new int[radii.Length]; var openAll = new int[radii.Length]; int floors = 0, floorsWas = 0, walls1 = 0, walls1Was = 0, made = 0, tries = 0; var sw = System.Diagnostics.Stopwatch.StartNew(); double ms = 0;
            while (made < count && tries++ < count * 60)
            {
                var her = Pick(); var at = Pick(); float line = Vector3.Distance(her, at); if (line > 27) continue; made++; double t0 = sw.Elapsed.TotalMilliseconds; Sync.Acoustics.ToHer(at, her, 8, out var h); ms += sw.Elapsed.TotalMilliseconds - t0;
                for (int k = 0; k < radii.Length; k++) { float r = radii[k]; bool w = line <= r, n = Sync.Acoustics.ToHer(at, her, r, out _) <= r + 0.15f; if (w) was[k]++; if (n) now[k]++; if (h.loss <= 0) { if (w) openAll[k]++; if (n) open[k]++; } if (k == 2) { if (h.floors > 0) { if (w) floorsWas++; if (n) floors++; } else if (h.walls > 0) { if (w) walls1Was++; if (n) walls1++; } } }
            }
            var sb = new StringBuilder($"{made} pairs, {ms / made:0.000} ms each, scale {Sync.Acoustics.Scale} air {Sync.Acoustics.Air}\n"); for (int k = 0; k < radii.Length; k++) sb.AppendLine($"radius {radii[k],4}: original {was[k],5} now {now[k],5} = {100f * now[k] / Mathf.Max(1, was[k]):0}% | nothing between {openAll[k]} -> {open[k]}"); sb.AppendLine($"at 8 m: through floors {floorsWas} -> {floors}, through walls {walls1Was} -> {walls1}"); return sb.ToString();
        }
        public static string Result = "";
        public static System.Collections.IEnumerator Search(int seed, float secs)
        {
            Stairs(); var rnd = new System.Random(seed); double Gauss() => System.Math.Sqrt(-2 * System.Math.Log(1 - rnd.NextDouble())) * System.Math.Cos(6.2831853 * rnd.NextDouble()); var clips = Sync.NunSync.Killer.GetComponent<Animator>().runtimeAnimatorController.animationClips; int kinds = 3; var roots = new GameObject[kinds]; var an = new Animator[kinds]; var g = new Sync.Gait[kinds];
            for (int k = 0; k < kinds; k++) { int kind = new[] { 0, 1, 10 }[k]; roots[k] = Body(kind, out an[k]); an[k].enabled = true; g[k] = new Sync.Gait(Sync.Characters.All[kind].file, an[k], an[k].transform, clips); }
            int n = Sync.Gait.Tune.Range.Length, walks = 0, tries = 0; var elite = new List<(float s, Sync.Gait.Tune t)>(); var mean = new float[n]; var dev = new float[n]; for (int i = 0; i < n; i++) { var r = Sync.Gait.Tune.Range[i]; mean[i] = Sync.Gait.Now[i]; dev[i] = (r.hi - r.lo) * 0.3f; }
            float Try(Sync.Gait.Tune t) { float s = 0; int k = tries++ % kinds; foreach (var c in Courses) { s += Run(c, t, roots[k], an[k], g[k], walks % 3 == 0 ? 100 : 50, null).total; walks++; } return s; }
            float first = 0; for (int k = 0; k < kinds; k++) first += Try(Sync.Gait.Now) / kinds; float end = Time.realtimeSinceStartup + secs; const int Pop = 24, Best = 6;
            while (Time.realtimeSinceStartup < end)
            {
                elite.Clear(); for (int j = 0; j < Pop; j++) { var t = new Sync.Gait.Tune(); for (int i = 0; i < n; i++) { var r = Sync.Gait.Tune.Range[i]; t[i] = Mathf.Clamp(mean[i] + dev[i] * (float)Gauss(), r.lo, r.hi); } tries = 0; float s = Try(t); s = (s + Try(t)) / 2; elite.Add((s, t)); if (j % 2 == 1) yield return null; }
                elite.Sort((x, y) => x.s.CompareTo(y.s)); for (int i = 0; i < n; i++) { float mu = 0, sd = 0; for (int e = 0; e < Best; e++) mu += elite[e].t[i] / Best; for (int e = 0; e < Best; e++) sd += Mathf.Pow(elite[e].t[i] - mu, 2) / Best; mean[i] = Mathf.Lerp(mean[i], mu, 0.7f); var r = Sync.Gait.Tune.Range[i]; dev[i] = Mathf.Max(Mathf.Lerp(dev[i], Mathf.Sqrt(sd), 0.6f), (r.hi - r.lo) * 0.015f); }
                Result = $"walks={walks} start={first:0.000} best={elite[0].s:0.000} | " + string.Join(" ", Enumerable.Range(0, n).Select(i => $"{Sync.Gait.Tune.Range[i].n}={mean[i]:0.000}"));
            }
            var last = new Sync.Gait.Tune(); for (int i = 0; i < n; i++) last[i] = mean[i]; float fin = 0; for (int k = 0; k < kinds; k++) { tries = k; fin += Try(last) / kinds; } Result = "DONE final=" + fin.ToString("0.000") + " " + Result; for (int k = 0; k < kinds; k++) { g[k].Dispose(); Object.Destroy(roots[k]); }
        }
    }
}
