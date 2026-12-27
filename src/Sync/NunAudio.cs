using System.Collections.Generic;
using System.IO;
using System.Linq;
using NunMP.Net;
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
        public static string Debug => string.Join(",", Sources().Where(Personal).Select(a => $"{a.name}:{(a.isPlaying ? "on" : "off")}/{(a.mute ? "mute" : a.volume.ToString("0.00"))}")) + $" of {Sources().Length}";

        public static void Write(BinaryWriter w)
        {
            var s = Sources();
            bool mine = Mine(Targets.Current == Targets.LocalSlot);
            int state = 17;
            foreach (var a in s)
            {
                if (Personal(a) && !NunMode.Active) a.mute = !mine;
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
            if (!NunMode.Active) foreach (var a in s) if (Personal(a)) a.mute = !mine;
            for (int i = 0; i < n; i++)
            {
                bool playing = r.ReadByte() == 1;
                float vol = playing ? r.ReadByte() / 255f : 0;
                var clip = playing ? r.ReadString() : "";
                if (i >= s.Length) continue;
                var a = s[i];
                if (NunMode.Active && Personal(a)) continue;
                if (playing) a.volume = Slid(a) ? vol * Mine() : vol;
                if (playing && (!a.isPlaying || (a.clip ? a.clip.name : "") != clip))
                {
                    if (clip.Length > 0 && (!a.clip || a.clip.name != clip)) { var c = Clip(clip); if (c) a.clip = c; }
                    a.Play();
                }
                else if (!playing && a.isPlaying) a.Stop();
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

        public static void Reset() { srcs = null; slid = null; lastState = 0; clips.Clear(); nextLook = 0; }
    }
}
