using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NunMP.Sync
{
    public class Volumes : MonoBehaviour
    {
        public static float All = PlayerPrefs.GetFloat("nunmp_vol_all", 1f), Steps = PlayerPrefs.GetFloat("nunmp_vol_steps", 1f), Whistles = PlayerPrefs.GetFloat("nunmp_vol_whistles", 1f), Own = PlayerPrefs.GetFloat("nunmp_vol_echo", PlayerPrefs.GetInt("nunmp_ownecho", 1) == 1 ? 0.6f : 0);
        const float OwnSteps = 0.55f;
        static readonly FieldInfo nun = AccessTools.Field(typeof(ControlsSettings), "_nunvolume"), told = AccessTools.Field(typeof(ControlsSettings), "nunVolumeEvent");
        static readonly System.Collections.Generic.Dictionary<ulong, float> people = new System.Collections.Generic.Dictionary<ulong, float>();

        public static void Save(string what, float v) { PlayerPrefs.SetFloat("nunmp_vol_" + what, v); if (what == "all") Apply(); }
        static void Apply() { if (!Events.CatchingUp && !Plugin.Dev) AudioListener.volume = All; }

        public static float Nun
        {
            get => Mathf.Clamp01((float)nun.GetValue(null));
            set { nun.SetValue(null, value); (told?.GetValue(null) as System.Action<float>)?.Invoke(value); ControlsSettings.save(); }
        }

        public static float Of(ulong who) { if (!people.TryGetValue(who, out var v)) people[who] = v = PlayerPrefs.GetFloat("nunmp_vol_" + who, 1f); return v; }
        public static float Of(byte slot) => Net.Session.Peers.TryGetValue(slot, out var p) ? Of(p.Who) : 1f;
        public static void Set(ulong who, float v) { people[who] = v; PlayerPrefs.SetFloat("nunmp_vol_" + who, v); }

        void Awake() => UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, _) => { if (All < 0.999f) Apply(); };

        static AudioSource feet; static float usual;
        void Update()
        {
            var me = GameFlow.InGame && PlayerSync.Local ? PlayerSync.Local.firstPersonController : null; if (!me || !me.audioSource) { feet = null; return; }
            if (feet != me.audioSource) { feet = me.audioSource; usual = feet.volume; }
            float want = Mathf.Clamp01(usual * OwnSteps * Steps); if (Mathf.Abs(feet.volume - want) > 0.001f) feet.volume = want;
        }
    }
}
