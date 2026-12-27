using System.IO;
using NunMP.Net;
using UnityEngine;

namespace NunMP.Sync
{
    public class Whistle : MonoBehaviour
    {
        public const KeyCode Key = KeyCode.Alpha2; const float Loud = 14f, Every = 1.6f, Fades = 3f; const int Rate = 22050;
        static float next, seen; static bool told; static AudioClip[] tunes; static float[][] beats; static float[] lasts; static byte last = 255;
        public static int Heard, Blown;

        public static void Init()
        {
            Session.On(Msg.Event, (slot, r) =>
            {
                if (r.ReadByte() != (byte)Ev.Whistle || !GameFlow.InGame || Events.CatchingUp) return;
                if (PlayerSync.Puppets.TryGetValue(slot, out var p) && p) { Heard++; Play(slot, p, r.ReadByte()); }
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
            var which = Pick(); next = Time.time + Mathf.Max(Every, Length(which) + 0.4f); Blown++; Play(Session.MySlot, null, which);
            Session.Broadcast(Msg.Event, w => { w.Write((byte)Ev.Whistle); w.Write(which); }, true);
            Message.Detectable.NoiseMadeEvent?.Invoke(me.transform.position, Loud);
            return true;
        }

        static void Play(byte slot, Puppet p, byte which)
        {
            var go = new GameObject("NunMP whistle"); var a = go.AddComponent<AudioSource>(); a.clip = Tunes()[which % Tunes().Length]; a.pitch = 0.94f + slot % 8 * 0.02f; a.dopplerLevel = 0; a.outputAudioMixerGroup = Speaker.Mixer;
            if (p) { a.spatialBlend = 1; a.rolloffMode = AudioRolloffMode.Logarithmic; a.minDistance = 3f; a.maxDistance = 60f; var c = go.AddComponent<Carried>(); c.P = p; c.Lp = go.AddComponent<AudioLowPassFilter>(); c.Now(); } else { a.spatialBlend = 0; a.volume = 0.45f; }
            a.volume = Mathf.Clamp01(a.volume * Volumes.Whistles);
            float wait = p ? Grip.Raise : 0; if (p) p.Hand.Blow(beats[which % beats.Length], Length(which) / a.pitch);
            Echo(go, p ? Speaker.RoomAt(p.Mouth, (p.Flags & PlayerFlags.InVent) != 0) : Speaker.RoomAt(PlayerSync.Local.camera.transform.position, PlayerSync.InVent));
            a.PlayDelayed(wait); Destroy(go, wait + a.clip.length / a.pitch);
        }

        static void Echo(GameObject go, string room)
        {
            float after, stays, loud;
            switch (room)
            {
                case "hall": after = 260; stays = 0.42f; loud = 0.42f; break;
                case "corridor": after = 190; stays = 0.45f; loud = 0.4f; break;
                case "vent": after = 95; stays = 0.5f; loud = 0.36f; break;
                case "room": after = 145; stays = 0.32f; loud = 0.32f; break;
                case "small room": after = 85; stays = 0.22f; loud = 0.24f; break;
                default: after = 330; stays = 0.3f; loud = 0.26f; break;
            }
            var e = go.AddComponent<AudioEchoFilter>(); e.delay = after; e.decayRatio = stays; e.dryMix = 1; e.wetMix = loud;
            go.AddComponent<AudioReverbFilter>().reverbPreset = Speaker.Sounds(room);
        }
        static float Length(int which) { Tunes(); return lasts[which % lasts.Length]; }

        class Carried : MonoBehaviour
        {
            public Puppet P; public AudioLowPassFilter Lp; readonly Acoustics.Spot spot = new Acoustics.Spot();
            public void Now() { if (P) spot.Place(transform, Lp, P.Mouth, P.EyeNow); }
            void LateUpdate() => Now();
        }

        static AudioClip[] Tunes()
        {
            if (tunes != null && tunes[0]) return tunes;
            using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("NunMP.sounds.whistles.bin"))
            {
                var r = new BinaryReader(s); var all = new AudioClip[r.ReadByte()]; beats = new float[all.Length][]; lasts = new float[all.Length];
                for (int k = 0; k < all.Length; k++)
                {
                    var d = new float[r.ReadInt32()]; for (int i = 0; i < d.Length; i++) d[i] = r.ReadInt16() / 32768f;
                    lasts[k] = (float)d.Length / Rate; beats[k] = Beat(d); System.Array.Resize(ref d, d.Length + (int)(Rate * Fades));
                    all[k] = AudioClip.Create("NunMP whistle " + k, d.Length, 1, Rate, false); all[k].SetData(d, 0); all[k].hideFlags = HideFlags.DontUnloadUnusedAsset;
                }
                return tunes = all;
            }
        }
        static float[] Beat(float[] d)
        {
            const int Bit = Rate / 20; var b = new float[d.Length / Bit + 1]; float most = 1e-4f;
            for (int i = 0; i < d.Length; i++) b[i / Bit] += d[i] * d[i];
            for (int i = 0; i < b.Length; i++) most = Mathf.Max(most, b[i] = Mathf.Sqrt(b[i] / Bit));
            for (int i = 0; i < b.Length; i++) b[i] /= most;
            return b;
        }
        static byte Pick() { int n = Tunes().Length; return last = (byte)(last < n ? (last + Random.Range(1, n)) % n : Random.Range(0, n)); }
        public static AudioClip Clip => Tunes()[1];
    }
}
