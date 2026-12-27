using NunMP.Net;
using UnityEngine;

namespace NunMP.Sync
{
    public class Whistle : MonoBehaviour
    {
        public const KeyCode Key = KeyCode.Alpha2; const float Loud = 14f, Every = 1.6f; const int Rate = 44100;
        static float next, seen; static bool told; static AudioClip tune;
        public static int Heard, Blown;

        public static void Init()
        {
            Session.On(Msg.Event, (slot, r) =>
            {
                if (r.ReadByte() != (byte)Ev.Whistle || !GameFlow.InGame || Events.CatchingUp) return;
                if (PlayerSync.Puppets.TryGetValue(slot, out var p) && p) { Heard++; Play(slot, p); }
            });
        }

        void Update()
        {
            if (Input.GetKeyDown(Key) && !UI.LobbyMenu.Open) Blow();
            if (told || !GameFlow.InGame || !PlayerSync.Local || NunMode.IAmNun) return;
            if ((seen += Time.deltaTime) < 12f) return; told = true;
            if (PlayerPrefs.GetInt("nunmp_whistle2", 0) == 0) { PlayerPrefs.SetInt("nunmp_whistle2", 1); UI.Hud.Feed("Press 2 to whistle"); }
        }

        public static bool Blow()
        {
            var me = PlayerSync.Local;
            if (!GameFlow.InGame || !me || NunMode.IAmNun || LivesSync.Spectating || LivesSync.Ended || WireTrap.Caught || !me.health || !Down.Active && !me.health.isAlive() || Time.time < next || Time.timeScale == 0) return false;
            next = Time.time + Every; Blown++; Play(Session.MySlot, null);
            Session.Broadcast(Msg.Event, w => w.Write((byte)Ev.Whistle), true);
            Message.Detectable.NoiseMadeEvent?.Invoke(me.transform.position, Loud);
            return true;
        }

        static void Play(byte slot, Puppet p)
        {
            var go = new GameObject("NunMP whistle"); var a = go.AddComponent<AudioSource>(); a.clip = Tune(); a.pitch = 0.9f + slot % 8 * 0.035f; a.dopplerLevel = 0; a.outputAudioMixerGroup = Speaker.Mixer;
            if (p) { a.spatialBlend = 1; a.rolloffMode = AudioRolloffMode.Logarithmic; a.minDistance = 3f; a.maxDistance = 60f; var c = go.AddComponent<Carried>(); c.P = p; c.Lp = go.AddComponent<AudioLowPassFilter>(); c.Now(); } else { a.spatialBlend = 0; a.volume = 0.45f; }
            a.Play(); Destroy(go, a.clip.length / a.pitch + 0.2f);
        }

        class Carried : MonoBehaviour
        {
            public Puppet P; public AudioLowPassFilter Lp; readonly Acoustics.Spot spot = new Acoustics.Spot();
            public void Now() { if (P) spot.Place(transform, Lp, P.Mouth, P.EyeNow); }
            void LateUpdate() => Now();
        }

        static AudioClip Tune()
        {
            if (tune) return tune;
            const float len = 0.95f; int n = (int)(Rate * len); var d = new float[n]; var rnd = new System.Random(7); double ph = 0; float bp1 = 0, bp2 = 0, was = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate, f, e;
                if (t < 0.2f) { f = Mathf.SmoothStep(1250, 1750, t / 0.2f); e = Mathf.SmoothStep(0, 1, t / 0.03f) * Mathf.SmoothStep(1, 0, (t - 0.15f) / 0.05f); }
                else if (t < 0.25f) { f = 1500; e = 0; }
                else if (t < 0.5f) { f = Mathf.SmoothStep(1500, 2350, (t - 0.25f) / 0.25f); e = Mathf.SmoothStep(0, 1, (t - 0.25f) / 0.03f); }
                else { f = Mathf.SmoothStep(2350, 1450, (t - 0.5f) / 0.38f); e = Mathf.SmoothStep(1, 0, (t - 0.66f) / 0.27f); }
                f *= 1 + 0.004f * Mathf.Sin(2 * Mathf.PI * 6.2f * t) + 0.0015f * (float)(rnd.NextDouble() - 0.5);
                ph += 2 * System.Math.PI * f / Rate; float nz = (float)(rnd.NextDouble() * 2 - 1), w = 2 * Mathf.Sin(Mathf.PI * f / Rate); bp1 += w * bp2; float hp = nz - bp1 - 0.12f * bp2; bp2 += w * hp;
                float x = (float)(System.Math.Sin(ph) + 0.09 * System.Math.Sin(2 * ph) + 0.025 * System.Math.Sin(3 * ph)) + bp2 * 0.16f; x *= e * 0.6f; d[i] = x * 0.9f + was * 0.1f; was = x;
            }
            tune = AudioClip.Create("NunMP whistle", n, 1, Rate, false); tune.SetData(d, 0); tune.hideFlags = HideFlags.DontUnloadUnusedAsset; return tune;
        }
        public static AudioClip Clip => Tune();
    }
}
