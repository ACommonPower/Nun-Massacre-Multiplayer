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
            if (srcs != null && srcs.All(s => s)) return srcs;
            var root = GameObject.Find("Characters/Killer Stuff new/Audio Follow Killer");
            srcs = root ? root.GetComponentsInChildren<AudioSource>(true).OrderBy(s => Plugin.Path_(s.transform)).ToArray() : new AudioSource[0];
            return srcs;
        }

        static bool Personal(AudioSource s) => s.spatialBlend < 0.5f && s.transform.parent && s.transform.parent.name == "Chase";

        static float nextFull; static int lastState;

        public static void Write(BinaryWriter w)
        {
            var s = Sources();
            bool hostIsTarget = Targets.Current == Targets.LocalSlot;
            int state = 17;
            foreach (var a in s)
            {
                if (Personal(a) && !NunMode.Active) a.mute = !hostIsTarget;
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
                w.Write((byte)Mathf.RoundToInt(Mathf.Clamp01(a.volume) * 255));
                w.Write(a.clip.name);
            }
        }

        public static void Read(BinaryReader r, bool iAmTarget)
        {
            var s = Sources();
            int n = r.ReadByte();
            for (int i = 0; i < n; i++)
            {
                bool playing = r.ReadByte() == 1;
                float vol = playing ? r.ReadByte() / 255f : 0;
                var clip = playing ? r.ReadString() : "";
                if (i >= s.Length) continue;
                var a = s[i];
                if (NunMode.Active && Personal(a)) continue;
                if (playing) a.volume = vol;
                if (Personal(a)) a.mute = !iAmTarget;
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
            if (clips.Count == 0) foreach (var c in Resources.FindObjectsOfTypeAll<AudioClip>()) clips[c.name] = c;
            clips.TryGetValue(name, out var clip);
            return clip;
        }

        public static void Reset() { srcs = null; lastState = 0; }
    }
}
