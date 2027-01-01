using System.Collections.Generic;
using System.IO;
using System.Linq;
using NunMP.Net;
using NavDist;
using UnityEngine;

namespace NunMP.Sync
{
    public static class NunAudio
    {
        static AudioSource[] srcs;
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();

        static AudioSource[] Sources()
        {
            if (srcs != null && srcs.Length > 0 && srcs.All(s => s)) return srcs;
            var root = GameObject.Find("Characters/Killer Stuff new/Audio Follow Killer");
            srcs = root ? root.GetComponentsInChildren<AudioSource>(true).OrderBy(s => Plugin.Path_(s.transform)).ToArray() : new AudioSource[0];
            foreach (var a in srcs) Louder.On(a); foreach (var c in Resources.FindObjectsOfTypeAll<NunController>()) if (c.gameObject.scene.IsValid() && hers.GetValue(c) is AudioSource[] l) foreach (var a in l) Louder.On(a);
            return srcs;
        }

        static bool Personal(AudioSource s) => s.spatialBlend < 0.5f && s.transform.parent && s.transform.parent.name == "Chase";

        static readonly System.Reflection.FieldInfo slider = HarmonyLib.AccessTools.Field(typeof(ControlsSettings), "_nunvolume"), hers = HarmonyLib.AccessTools.Field(typeof(NunController), "NunSounds");
        static float Mine() => Mathf.Clamp01((float)slider.GetValue(null));
        static HashSet<AudioSource> slid;
        static bool Slid(AudioSource a)
        {
            if (slid == null) { slid = new HashSet<AudioSource>(); foreach (var c in Resources.FindObjectsOfTypeAll<NunController>()) if (c.gameObject.scene.IsValid() && hers.GetValue(c) is AudioSource[] l) slid.UnionWith(l); }
            return slid.Contains(a);
        }
        static bool close;
        static bool Mine(bool target)
        {
            var cam = Camera.main; var k = NunSync.Killer; if (target || !cam || !k) return target;
            var d = cam.transform.position - k.transform.position; close = d.magnitude < (close ? 16f : 12f) && Mathf.Abs(d.y) < 4f; return close;
        }

        static float nextFull, nextLook; static int lastState;
        public static string Debug => string.Join(",", Sources().Where(Personal).Select(a => $"{a.name}:{(a.isPlaying ? "on" : "off")}/{a.volume:0.00}x{Fader.Of(a).Now:0.0}")) + $" of {Sources().Length}";

        public static void Write(BinaryWriter w)
        {
            var s = Sources();
            bool mine = Mine(Targets.Current == Targets.LocalSlot);
            int state = 17;
            foreach (var a in s)
            {
                if (Personal(a)) Fader.Of(a).Goal = mine || NunMode.Active ? 1 : 0;
                state = state * 31 + (a.isPlaying && a.clip ? a.clip.GetInstanceID() : 0);
            }
            if (state == lastState && Time.unscaledTime < nextFull) { w.Write((byte)0); return; }
            if (state != lastState) { lastState = state; nextFull = 0; } else nextFull = Time.unscaledTime + 0.2f;
            w.Write((byte)s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                var a = s[i];
                bool on = a.isPlaying && a.clip;
                w.Write((byte)(on ? 1 : 0));
                if (!on) continue;
                float set = Mine();
                w.Write((byte)Mathf.RoundToInt(Mathf.Clamp01(!Slid(a) ? a.volume : set > 0.001f ? a.volume / set : 1f) * 255));
                w.Write(a.clip.name);
            }
        }

        public static void Read(BinaryReader r, bool iAmTarget)
        {
            var s = Sources();
            int n = r.ReadByte(); bool mine = Mine(iAmTarget);
            foreach (var a in s) if (Personal(a)) Fader.Of(a).Goal = mine || NunMode.Active ? 1 : 0;
            for (int i = 0; i < n; i++)
            {
                bool playing = r.ReadByte() == 1;
                float vol = playing ? r.ReadByte() / 255f : 0;
                var clip = playing ? r.ReadString() : "";
                if (i >= s.Length) continue;
                var a = s[i];
                if (NunMode.Active && Personal(a)) continue;
                if (playing && !Around(a)) { float to = Slid(a) ? vol * Mine() : vol; if (!a.isPlaying) a.volume = to; wanted[a] = to; }
                if (playing && (!a.isPlaying || (a.clip ? a.clip.name : "") != clip))
                {
                    if (clip.Length > 0 && (!a.clip || a.clip.name != clip)) { var c = Clip(clip); if (c) a.clip = c; }
                    ending.Remove(a); a.Play();
                }
                else if (playing) ending.Remove(a);
                else if (a.isPlaying && !ending.ContainsKey(a)) ending[a] = !a.loop && a.clip && a.clip.length - a.time < 2f ? 0 : Time.unscaledTime + 0.7f;
            }
        }

        static readonly Dictionary<AudioSource, float> wanted = new Dictionary<AudioSource, float>(), ending = new Dictionary<AudioSource, float>(), heard = new Dictionary<AudioSource, float>();
        static HashSet<AudioSource> around;
        static bool Around(AudioSource a)
        {
            if (around == null) around = new HashSet<AudioSource>(Resources.FindObjectsOfTypeAll<OccludedAudio>().Where(o => o.gameObject.scene.IsValid()).SelectMany(o => o.AudioToOccludeMine.Select(x => x.AudioSourceMine)).Where(x => x));
            return around.Contains(a);
        }

        public static void Tick()
        {
            float dt = Time.unscaledDeltaTime; if (GameFlow.InGame && NunSync.Killer) Sources();
            foreach (var k in heard) if (k.Key) k.Key.volume = Mathf.MoveTowards(k.Key.volume, k.Value, dt * 1.6f);
            if (NunMode.Active || Session.MySlot == NunSync.Driver) { wanted.Clear(); ending.Clear(); return; }
            foreach (var k in wanted) if (k.Key && !ending.ContainsKey(k.Key)) k.Key.volume = Mathf.MoveTowards(k.Key.volume, k.Value, dt * 4f);
            foreach (var k in ending.ToList())
            {
                var a = k.Key; if (!a || !a.isPlaying) { ending.Remove(a); continue; }
                if (k.Value == 0) continue;
                a.volume = Mathf.MoveTowards(a.volume, 0, dt * 1.5f);
                if (Time.unscaledTime < k.Value && a.volume > 0.001f) continue;
                ending.Remove(a); a.Stop();
            }
        }

        [HarmonyLib.HarmonyPatch(typeof(OccludedAudio), nameof(OccludedAudio.UpdateAudio))]
        static class Smooth
        {
            static void Prefix(OccludedAudio __instance, out float[] __state)
            {
                __state = null; if (!GameFlow.InGame) return;
                var d = __instance.DistanceToPlayerMine; if (d && !d.OutOfRange && d.DistanceNavMesh <= 0) d.DistanceNavMesh = Mathf.Max(0.1f, d.DistanceVector3 * 1.2f);
                var l = __instance.AudioToOccludeMine; __state = new float[l.Length];
                for (int i = 0; i < l.Length; i++) if (l[i].AudioSourceMine) __state[i] = l[i].AudioSourceMine.volume;
            }
            static void Postfix(OccludedAudio __instance, float[] __state)
            {
                if (__state == null) return; var l = __instance.AudioToOccludeMine;
                for (int i = 0; i < l.Length; i++) if (l[i].AudioSourceMine) { heard[l[i].AudioSourceMine] = l[i].AudioSourceMine.volume; l[i].AudioSourceMine.volume = __state[i]; }
            }
        }

        static AudioClip Clip(string name)
        {
            if (clips.TryGetValue(name, out var clip) && clip) return clip;
            if (Time.unscaledTime < nextLook) return null;
            nextLook = Time.unscaledTime + 1f; clips.Clear();
            foreach (var c in Resources.FindObjectsOfTypeAll<AudioClip>()) clips[c.name] = c;
            return clips.TryGetValue(name, out clip) ? clip : null;
        }

        public static void Reset() { srcs = null; slid = around = null; wanted.Clear(); ending.Clear(); heard.Clear(); lastState = 0; clips.Clear(); nextLook = 0; }
    }

    class Louder : MonoBehaviour
    {
        const float Gain = 1.26f;
        public static void On(AudioSource a) { if (a && !a.GetComponent<Louder>()) a.gameObject.AddComponent<Louder>(); }
        public static float Of(float x) { x *= Gain; float a = System.Math.Abs(x); return a <= 0.8f ? x : System.Math.Sign(x) * (0.8f + 0.2f * (float)System.Math.Tanh((a - 0.8f) / 0.2f)); }
        static volatile float loudIn, loudOut; public static string Debug => $"on {Resources.FindObjectsOfTypeAll<Louder>().Length} sources, loudest in {loudIn:0.000} out {loudOut:0.000}, curve {Of(0.1f):0.000} {Of(0.5f):0.000} {Of(0.64f):0.000} {Of(1f):0.000} {Of(-1f):0.000}";
        void OnAudioFilterRead(float[] d, int n) { for (int i = 0; i < d.Length; i++) if (d[i] != 0) { if (d[i] > loudIn) loudIn = d[i]; d[i] = Of(d[i]); if (d[i] > loudOut) loudOut = d[i]; } }
    }

    class Fader : MonoBehaviour
    {
        static readonly Dictionary<AudioSource, Fader> all = new Dictionary<AudioSource, Fader>();
        public static Fader Of(AudioSource a)
        {
            if (all.TryGetValue(a, out var f) && f) return f;
            foreach (var old in all.Keys.Where(k => !k).ToList()) all.Remove(old);
            f = a.gameObject.AddComponent<Fader>(); f.of = a; f.step = 1f / (1.2f * Mathf.Max(8000, AudioSettings.outputSampleRate)); return all[a] = f;
        }
        AudioSource of; float step; volatile float goal = 1, now = 1;
        public float Now => now;
        public float Goal { set => goal = value; }
        void Update() { if (of && !of.isPlaying) now = goal; }
        void OnAudioFilterRead(float[] d, int n)
        {
            float to = goal, at = now; if (at == 1 && to == 1) return;
            for (int i = 0; i < d.Length; i += n)
            {
                at = at < to ? System.Math.Min(to, at + step) : System.Math.Max(to, at - step);
                for (int k = 0; k < n && i + k < d.Length; k++) d[i + k] *= at;
            }
            now = at;
        }
    }
}
