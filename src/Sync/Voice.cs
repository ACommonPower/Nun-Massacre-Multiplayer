using System.Collections.Generic;
using System.IO;
using System.Linq;
using NunMP.Net;
using Steamworks;
using UnityEngine;
using UnityEngine.Audio;

namespace NunMP.Sync
{
    public class Voice : MonoBehaviour
    {
        public const int Rate = 24000;
        const byte FlagDead = 1, FlagRawPcm = 2, FlagOpus = 8;

        public static bool PushToTalk = PlayerPrefs.GetInt("nunmp_ptt2", 0) == 1;
        public static float Volume = PlayerPrefs.GetFloat("nunmp_voicevol", 1f);
        public static KeyCode Key = KeyCode.V;
        public static bool Transmitting;
        public static float MyLevel;
        static readonly Dictionary<byte, Speaker> speakers = new Dictionary<byte, Speaker>();
        static Speaker own; public static Speaker Own => own;
        public static bool OwnEcho = PlayerPrefs.GetInt("nunmp_ownecho", 1) == 1;
        public static bool TestPTT;
        public static bool MicTest;
        public static EVoiceResult LastResult = EVoiceResult.k_EVoiceResultNotInitialized;
        public static float LastData = -99, KeyHeldSince = -1;
        public static EVoiceResult LastDecode; public static int LastPacket, LastPcm, Peak;
        static readonly byte[] capBuf = new byte[8192], pcmBuf = new byte[Rate * 2 * 2];
        static bool recording;
        static float stopAt, nextNoise, hangover, pttTail;
        static readonly Queue<(byte[] data, int frames)> preroll = new Queue<(byte[], int)>(); static int prerollFrames;
        static float toneUntil;

        public static void SaveSettings() { PlayerPrefs.SetInt("nunmp_ptt2", PushToTalk ? 1 : 0); PlayerPrefs.SetFloat("nunmp_voicevol", Volume); PlayerPrefs.SetInt("nunmp_ownecho", OwnEcho ? 1 : 0); }

        public static void Init()
        {
            Session.On(Msg.Voice, (slot, r) =>
            {
                if (!GameFlow.InGame || slot == Session.MySlot) return;
                var flags = r.ReadByte();
                var data = r.ReadBytes((int)(r.BaseStream.Length - r.BaseStream.Position));
                if ((flags & FlagDead) != 0 && !LivesSync.Spectating) return;
                bool raw = (flags & FlagRawPcm) != 0, dead = (flags & FlagDead) != 0;
                if ((flags & FlagOpus) != 0) { data = DirectMic.Decode(slot, data); raw = true; }
                GetSpeaker(slot)?.Feed(data, raw, dead);
            });
            Session.PeerLeft += slot =>
            {
                if (speakers.TryGetValue(slot, out var s) && s) Destroy(s.gameObject); speakers.Remove(slot);
                DirectMic.Forget(slot);
            };
        }

        static Speaker GetSpeaker(byte slot)
        {
            if (speakers.TryGetValue(slot, out var s) && s) return s;
            s = Speaker.Create(slot);
            speakers[slot] = s;
            return s;
        }

        static readonly bool Muted = System.Environment.GetEnvironmentVariable("NUNMP_DEV") == "1";
        public static void ToneTest(float secs) => toneUntil = Time.unscaledTime + secs;

        void Update()
        {
            bool live = (GameFlow.InGame || MicTest) && (!Muted || MicTest || TestPTT);
            if (Muted && !live && GameFlow.InGame && Time.unscaledTime < toneUntil) { SendTone(); NunHearsMe(); return; }
            if (!live)
            {
                if (recording) { SteamUser.StopVoiceRecording(); recording = false; }
                DirectMic.Stop();
                Transmitting = false;
                if (!GameFlow.InGame && (speakers.Count > 0 || own))
                {
                    foreach (var s in speakers.Values) if (s) Destroy(s.gameObject);
                    speakers.Clear(); if (own) Destroy(own.gameObject); own = null;
                }
                return;
            }
            bool keyHeld = Input.GetKey(Key) || TestPTT;
            if (keyHeld && KeyHeldSince < 0) KeyHeldSince = Time.unscaledTime; else if (!keyHeld) KeyHeldSince = -1;
            bool want = MicTest || !PushToTalk || keyHeld;
            if (DirectMic.InUse)
            {
                if (recording) { SteamUser.StopVoiceRecording(); recording = false; }
                DirectMic.Start();
                var mu = DirectMic.Read(out var lvl, out var frames, keyHeld || MicTest);
                if (mu != null)
                {
                    MyLevel = Mathf.Max(lvl, MyLevel * 0.8f);
                    if (DirectMic.Voiced) hangover = Time.unscaledTime + 0.5f; if (DirectMic.Howls) quietUntil = Time.unscaledTime + 8f;
                    if (keyHeld) pttTail = Time.unscaledTime + 0.35f;
                    bool send = GameFlow.InGame && (Time.unscaledTime < pttTail || (!PushToTalk && Time.unscaledTime < hangover));
                    if (send)
                    {
                        if (preroll.Count > 0) { foreach (var pr in preroll) Send(pr.data, FlagOpus); preroll.Clear(); prerollFrames = 0; }
                        LastData = Time.unscaledTime; Send(mu, FlagOpus); HearMyself(DirectMic.Pcm, DirectMic.PcmBytes);
                    }
                    else
                    {
                        preroll.Enqueue((mu, frames)); prerollFrames += frames;
                        if (MicTest) HearMyself(DirectMic.Pcm, DirectMic.PcmBytes);
                        while (prerollFrames > 12 && preroll.Count > 0) prerollFrames -= preroll.Dequeue().frames;
                    }
                }
                Transmitting = Time.unscaledTime - LastData < 0.3f;
                if (Time.unscaledTime < toneUntil && GameFlow.InGame) SendTone();
                NunHearsMe();
                return;
            }
            DirectMic.Stop();
            if (want && !recording) { SteamUser.StartVoiceRecording(); recording = true; }
            if (!want && recording && stopAt == 0) stopAt = Time.unscaledTime + 0.25f;
            if (want) stopAt = 0;
            if (recording && stopAt > 0 && Time.unscaledTime > stopAt) { SteamUser.StopVoiceRecording(); recording = false; stopAt = 0; }

            LastResult = SteamUser.GetAvailableVoice(out var avail);
            if (LastResult == EVoiceResult.k_EVoiceResultOK && avail > 0 &&
                (LastResult = SteamUser.GetVoice(true, capBuf, (uint)capBuf.Length, out var n)) == EVoiceResult.k_EVoiceResultOK && n > 0)
            {
                LastData = Time.unscaledTime;
                var pkt = new byte[n]; System.Array.Copy(capBuf, pkt, n);
                if (GameFlow.InGame) Send(pkt, 0);
                LastDecode = SteamUser.DecompressVoice(pkt, n, pcmBuf, (uint)pcmBuf.Length, out var pn, Rate);
                LastPacket = (int)n; LastPcm = (int)pn;
                if (LastDecode == EVoiceResult.k_EVoiceResultOK) { if (GameFlow.InGame) HearMyself(pcmBuf, (int)pn); MyLevel = Rms(pcmBuf, (int)pn); Peak = 0; for (int i = 0; i + 1 < pn; i += 2) Peak = Mathf.Max(Peak, Mathf.Abs((short)(pcmBuf[i] | (pcmBuf[i + 1] << 8)))); }
            }
            else MyLevel = Mathf.MoveTowards(MyLevel, 0, Time.unscaledDeltaTime * 2);
            Transmitting = Time.unscaledTime - LastData < 0.3f;

            if (Time.unscaledTime < toneUntil && GameFlow.InGame) SendTone();
            NunHearsMe();
        }

        static void Send(byte[] payload, byte extra)
        {
            byte flags = (byte)(extra | (LivesSync.Spectating ? FlagDead : 0));
            foreach (var p in Session.Peers.Values)
                if (p.Slot != Session.MySlot && ((flags & FlagDead) != 0 || InEarshot(p.Slot)))
                {
                    Session.SendTo(p, Msg.Voice, w => { w.Write(flags); w.Write(payload); }, true);
                    SentBytes += payload.Length + 3; SentTo++;
                }
        }

        public static long SentBytes, SentTo;
        public static bool InEarshot(byte slot)
        {
            var me = NunMode.IAmNun && NunSync.Killer ? NunSync.Killer.transform : PlayerSync.Local ? PlayerSync.Local.transform : null;
            Vector3? them = null;
            if (PlayerSync.Puppets.TryGetValue(slot, out var pz) && pz) { if ((pz.Flags & PlayerFlags.Dead) != 0) return true; them = pz.transform.position; }
            else if (NunMode.Active && slot == Rules.NunSlot && NunSync.Killer) them = NunSync.Killer.transform.position;
            if (!me || them == null) return true;
            return Vector3.Distance(me.position, them.Value) < (NunMode.IAmNun ? 45f : 35f);
        }

        static float tonePhase;
        public static void SendTone()
        {
            int samples = Mathf.RoundToInt(Rate * Mathf.Min(Time.unscaledDeltaTime, 0.1f));
            var b = new byte[samples * 2];
            for (int i = 0; i < samples; i++)
            {
                short v = (short)(Mathf.Sin(tonePhase) * 8000); tonePhase += 2 * Mathf.PI * 440 / Rate;
                b[i * 2] = (byte)v; b[i * 2 + 1] = (byte)(v >> 8);
            }
            Transmitting = true; MyLevel = 0.5f;
            Send(b, FlagRawPcm); HearMyself(b, b.Length);
        }

        public static string Status
        {
            get
            {
                if (DirectMic.InUse) return DirectMic.Error.Length > 0 ? DirectMic.Error : "direct mic: " + (DirectMic.Device ?? "none");
                if (!SteamLobby.Ready) return "Steam not ready: " + SteamLobby.Error;
                switch (LastResult)
                {
                    case EVoiceResult.k_EVoiceResultOK: return "receiving audio";
                    case EVoiceResult.k_EVoiceResultNoData: return "recording, but silence - check Steam > Settings > Voice > input device";
                    case EVoiceResult.k_EVoiceResultNotRecording: return "not recording";
                    case EVoiceResult.k_EVoiceResultNotInitialized: return "idle";
                    default: return LastResult.ToString().Replace("k_EVoiceResult", "");
                }
            }
        }

        static float quietUntil; public static bool OwnQuiet => Time.unscaledTime < quietUntil;
        public static float OthersLoud { get { float most = 0; foreach (var s in speakers.Values) if (s && s.Talking) most = Mathf.Max(most, s.OutLevel, 0.08f); return most; } }
        static void HearMyself(byte[] pcm, int bytes)
        {
            if (!OwnEcho && Volumes.Own <= 0 || !PlayerSync.Local && !NunMode.IAmNun && !MicTest) return;
            if (!own) own = Speaker.Create(Session.MySlot, true);
            own.Feed(pcm, bytes);
        }

        static void NunHearsMe()
        {
            if (!Rules.NunHearsVoice || !Transmitting || LivesSync.Spectating || MyLevel < 0.03f || Time.unscaledTime < nextNoise || !PlayerSync.Local) return;
            nextNoise = Time.unscaledTime + 0.5f;
            var radius = Mathf.Lerp(3f, 16f, Mathf.Clamp01(MyLevel * 4f));
            Message.Detectable.NoiseMadeEvent?.Invoke(PlayerSync.Local.transform.position, radius);
        }

        public static float Rms(byte[] pcm, int bytes)
        {
            int n = bytes / 2; if (n == 0) return 0;
            double sum = 0;
            for (int i = 0; i < n; i++) { float s = (short)(pcm[i * 2] | (pcm[i * 2 + 1] << 8)) / 32768f; sum += s * s; }
            return Mathf.Sqrt((float)(sum / n));
        }

        void OnGUI()
        {
            if (!GameFlow.InGame || UI.LobbyMenu.Open || Event.current.type != EventType.Repaint) return;
            float x = UI.Hud.W - 30, y = UI.Hud.H - 34;
            if (Transmitting) UI.Hud.Text((LivesSync.Spectating ? "MIC (only the dead hear you) " : "MIC ") + UI.Hud.Meter(MyLevel * 4, 6), x, y, TextAnchor.UpperRight, 14);
            else if (KeyHeldSince >= 0 && Time.unscaledTime - KeyHeldSince > 0.7f) UI.Hud.Text("NO SOUND FROM THE MICROPHONE", x, y, TextAnchor.UpperRight, 14);
            var cam = Camera.main;
            if (!cam) return;
            foreach (var s in speakers.Values)
                if (s && s.Talking && !s.Dead)
                {
                    var sp = cam.WorldToScreenPoint(s.Mouth + Vector3.up * 0.5f);
                    if (sp.z > 0 && sp.z < 40) UI.Hud.Text("))", sp.x * UI.Hud.PerPixel, (Screen.height - sp.y) * UI.Hud.PerPixel, TextAnchor.MiddleCenter, 16);
                }
        }

        public static string ShortStats => speakers.Count == 0 ? "nobody has talked yet" : string.Join("  ", speakers.Where(kv => kv.Value).Select(kv => $"{(Session.Peers.TryGetValue(kv.Key, out var p) ? p.Name : "#" + kv.Key)}: {kv.Value.Packets} pk, {kv.Value.Underruns} gaps, {kv.Value.Dropped * 1000 / Rate} ms dropped"));

        public static string Debug => string.Join(" ", speakers.Select(kv => kv.Value ? kv.Value.Describe : "")) + (own ? " | me: " + own.Describe : "");
    }

    public class Speaker : MonoBehaviour
    {
        public byte Slot; public Vector3 Mouth => mouth;
        public bool Dead, Talking, IsOwn;
        AudioDistortionFilter dist; AudioEchoFilter echo;
        bool demonOn;
        AudioSource src;
        AudioLowPassFilter lp;
        AudioReverbFilter rev;
        readonly float[] ring = new float[Voice.Rate * 2];
        int wr, rd, buffered;
        bool primed;
        float lastFeed, nextEnv;
        readonly object gate = new object();
        static AudioMixerGroup mixer;
        public static AudioMixerGroup Mixer => mixer ? mixer : mixer = Resources.FindObjectsOfTypeAll<AudioMixerGroup>().FirstOrDefault(g => g.name == "Foley");
        static readonly byte[] pcm = new byte[Voice.Rate * 2 * 2];
        string room = "-"; int walls; Vector3 mouth; float high = 1.6f; readonly Acoustics.Spot spot = new Acoustics.Spot();

        public static Speaker Create(byte slot, bool own = false)
        {
            var go = new GameObject((own ? "NunMP Echo " : "NunMP Voice ") + slot);
            DontDestroyOnLoad(go);
            var s = go.AddComponent<Speaker>();
            s.Slot = slot;
            s.src = go.AddComponent<AudioSource>();
            s.src.outputAudioMixerGroup = Mixer;
            s.src.clip = AudioClip.Create("voice" + slot, Voice.Rate, 1, Voice.Rate, true, s.OnRead);
            s.src.loop = true;
            s.src.spatialBlend = 1f;
            s.src.rolloffMode = AudioRolloffMode.Logarithmic;
            s.src.minDistance = 1.5f; s.src.maxDistance = 60f;
            s.src.dopplerLevel = 0;
            s.lp = go.AddComponent<AudioLowPassFilter>(); s.lp.cutoffFrequency = 22000;
            s.rev = go.AddComponent<AudioReverbFilter>(); s.rev.reverbPreset = AudioReverbPreset.Off;
            s.IsOwn = own;
            if (own) { s.src.spatialBlend = 0; s.src.volume = 0; s.lp.cutoffFrequency = 5000; }
            s.src.Play();
            return s;
        }

        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        long lastFeedTicks;
        int catchUp; bool wasPlaying; public int Underruns, Dropped, Packets;
        float agc = 1f, outSum; int outN; public float OutLevel;

        public void Feed(byte[] data, bool raw, bool dead)
        {
            Dead = dead;
            int bytes;
            if (raw) { bytes = Mathf.Min(data.Length, pcm.Length); System.Array.Copy(data, pcm, bytes); }
            else if (SteamUser.DecompressVoice(data, (uint)data.Length, pcm, (uint)pcm.Length, out var n, Voice.Rate) == EVoiceResult.k_EVoiceResultOK) bytes = (int)n;
            else return;
            Feed(pcm, bytes);
        }

        public void Feed(byte[] pcm, int bytes)
        {
            float rms = Voice.Rms(pcm, bytes);
            if (rms > 0.002f && !IsOwn) agc = Mathf.Lerp(agc, Mathf.Clamp(0.12f / rms, 1f, 8f), 0.3f);
            float g = IsOwn ? 1f : agc * Voice.Volume * Volumes.Of(Slot); int ahead = Voice.Rate / (IsOwn ? 14 : 5);
            lock (gate)
            {
                for (int i = 0; i + 1 < bytes; i += 2)
                {
                    { float v = (short)(pcm[i] | (pcm[i + 1] << 8)) / 32768f * g; ring[wr] = v / (1f + Mathf.Abs(v) * 0.3f) * 1.3f; }
                    wr = (wr + 1) % ring.Length;
                    if (buffered < ring.Length) buffered++; else rd = (rd + 1) % ring.Length;
                }
                if (!primed && buffered > ahead) primed = true;
                if (buffered > Voice.Rate * 12 / 10) { int drop = buffered - Voice.Rate / 5; rd = (rd + drop) % ring.Length; buffered -= drop; Dropped += drop; }
            }
            lastFeed = Time.unscaledTime; Packets++;
            lastFeedTicks = clock.ElapsedMilliseconds;
        }

        void OnRead(float[] data)
        {
            lock (gate)
            {
                for (int i = 0; i < data.Length; i++)
                {
                    if (!primed && buffered > 0 && clock.ElapsedMilliseconds - lastFeedTicks > 120) primed = true;
                    bool have = primed && buffered > 0;
                    float x = 0;
                    if (have)
                    {
                        x = ring[rd]; rd = (rd + 1) % ring.Length; buffered--;
                        if (buffered > Voice.Rate * 4 / 10 && (++catchUp & 15) == 0 && buffered > 1) { x = (x + ring[rd]) * 0.5f; rd = (rd + 1) % ring.Length; buffered--; }
                    }
                    else
                    {
                        if (wasPlaying) Underruns++;
                        if (clock.ElapsedMilliseconds - lastFeedTicks > 400) primed = false;
                    }
                    wasPlaying = have;
                    if (demonOn) x = PitchShift(x);
                    data[i] = x;
                    outSum += x * x; if (++outN >= Voice.Rate / 4) { OutLevel = Mathf.Sqrt(outSum / outN); outSum = 0; outN = 0; }
                }
            }
        }

        const int W = 1600; const float Ratio = 0.68f;
        readonly float[] dl = new float[W * 2]; int dw; float dd;
        float PitchShift(float x)
        {
            dl[dw] = x;
            dd += 1f - Ratio; if (dd >= W) dd -= W;
            float d2 = dd + W / 2f; if (d2 >= W) d2 -= W;
            float y = Tap(dd) * (1 - Mathf.Abs(2 * dd / W - 1)) + Tap(d2) * (1 - Mathf.Abs(2 * d2 / W - 1));
            dw = (dw + 1) % dl.Length;
            return y * 1.4f;
        }
        float Tap(float delay)
        {
            float pos = dw - delay; if (pos < 0) pos += dl.Length;
            int i0 = (int)pos % dl.Length; float f = pos - (int)pos; int i1 = (i0 + 1) % dl.Length;
            return dl[i0] * (1 - f) + dl[i1] * f;
        }

        void Demon(bool on)
        {
            if (on == demonOn) return;
            demonOn = on;
            if (on)
            {
                if (!dist) dist = gameObject.AddComponent<AudioDistortionFilter>();
                dist.distortionLevel = 0.6f; dist.enabled = true;
                if (!echo) echo = gameObject.AddComponent<AudioEchoFilter>();
                echo.delay = 90; echo.decayRatio = 0.3f; echo.wetMix = 0.3f; echo.dryMix = 1f; echo.enabled = true;
            }
            else { if (dist) dist.enabled = false; if (echo) echo.enabled = false; }
        }

        void Update()
        {
            Talking = Time.unscaledTime - lastFeed < 0.3f;
            if (IsOwn)
            {
                if (Camera.main) { transform.position = mouth = Camera.main.transform.position; }
                float hall = Voice.OwnEcho && !LivesSync.Spectating && !NunMode.IAmNun && !Voice.OwnQuiet ? back : 0, near = Voice.OwnQuiet ? 0 : Volumes.Own * 0.6f;
                wet = Mathf.MoveTowards(wet, hall, Time.unscaledDeltaTime); dry = Mathf.MoveTowards(dry, near, Time.unscaledDeltaTime * 2f); float most = Mathf.Max(wet, dry);
                src.volume = most; rev.room = Part(wet, most); rev.dryLevel = Part(dry, most);
                if (Time.unscaledTime >= nextEnv) { nextEnv = Time.unscaledTime + 0.3f; Room(null); }
                return;
            }
            src.volume = 1f;
            Demon(NunMode.Active && Slot == Rules.NunSlot);
            if (Dead) { src.spatialBlend = 0; lp.cutoffFrequency = 22000; rev.reverbPreset = AudioReverbPreset.Off; return; }
            src.spatialBlend = 1;
            if (PlayerSync.Puppets.TryGetValue(Slot, out var p) && p) { mouth = p.Mouth; high = p.EyeNow; }
            else if (demonOn && NunSync.Killer) { mouth = NunSync.Killer.transform.position + Vector3.up * 1.7f; high = 1.7f; }
            spot.Place(transform, lp, mouth, high, demonOn ? 3200 : 22000); walls = spot.Last.walls + spot.Last.doors + spot.Last.floors;
            if (Time.unscaledTime < nextEnv) return;
            nextEnv = Time.unscaledTime + 0.3f;
            Room(p);
        }

        static int envMask = -1;
        static int EnvMask
        {
            get
            {
                if (envMask == -1)
                {
                    envMask = 0;
                    foreach (var l in new[] { "Wall", "Ground", "Ceiling", "Door", "Furniture", "Default" }) { int i = LayerMask.NameToLayer(l); if (i >= 0) envMask |= 1 << i; }
                }
                return envMask;
            }
        }

        void Room(Puppet p)
        {
            var at = mouth;
            if (p && (p.Flags & PlayerFlags.InVent) != 0 || IsOwn && PlayerSync.InVent) { Set(AudioReverbPreset.SewerPipe, "vent"); return; }
            bool roof = Physics.Raycast(at, Vector3.up, 25f, EnvMask, QueryTriggerInteraction.Ignore);
            if (!roof) { Set(AudioReverbPreset.Plain, "outside"); return; }
            var d = new List<float>();
            for (int i = 0; i < 8; i++)
            {
                var dir = Quaternion.Euler(0, i * 45, 0) * Vector3.forward;
                d.Add(Physics.Raycast(at, dir, out var h, 25f, EnvMask, QueryTriggerInteraction.Ignore) ? h.distance : 25f);
            }
            float avg = d.Average(), min = d.Min(), max = d.Max();
            if (min < 1.6f && max > 7f) Set(AudioReverbPreset.StoneCorridor, "corridor");
            else if (avg < 2.5f) Set(AudioReverbPreset.Bathroom, "small room");
            else if (avg < 6f) Set(AudioReverbPreset.Stoneroom, "room");
            else Set(AudioReverbPreset.Auditorium, "hall");
        }

        void Set(AudioReverbPreset preset, string name)
        {
            if (IsOwn) { if (room != name) Answer(name); room = name; return; }
            if (rev.reverbPreset != preset) rev.reverbPreset = preset; room = name;
        }

        float back, wet, dry; static float Part(float a, float of) => a <= 0.0001f || of <= 0 ? -10000f : Mathf.Clamp(2000f * Mathf.Log10(a / of), -10000f, 0f);
        void Answer(string name)
        {
            rev.reverbPreset = AudioReverbPreset.User; rev.diffusion = 100; rev.density = 100;
            switch (name)
            {
                case "hall": back = 0.2f; Tail(4.3f, 0.59f, -476, -789, 0.02f, -289, 0.03f); break;
                case "corridor": back = 0.1f; Tail(2.7f, 0.79f, -237, -1214, 0.013f, 395, 0.02f); break;
                case "vent": back = 0.07f; Tail(2.8f, 0.14f, -1000, 429, 0.014f, 1023, 0.021f); break;
                case "room": back = 0.05f; Tail(2.3f, 0.64f, -300, -711, 0.012f, 83, 0.017f); break;
                default: back = 0; break;
            }
        }
        void Tail(float decay, float decayHigh, float high, float first, float firstAfter, float rest, float restAfter)
        {
            rev.decayTime = decay; rev.decayHFRatio = decayHigh; rev.roomHF = high; rev.reflectionsLevel = first; rev.reflectionsDelay = firstAfter; rev.reverbLevel = rest; rev.reverbDelay = restAfter;
        }

        public string Describe { get { lock (gate) return $"s{Slot}{(IsOwn ? "(me)" : "")}{(demonOn ? "(demon)" : "")}:{(Talking ? "talking" : "quiet")} buf={buffered * 1000 / Voice.Rate}ms pk={Packets} gaps={Underruns} dropped={Dropped * 1000 / Voice.Rate}ms gain={agc:0.0} out={OutLevel:0.000} vol={src.volume:0.00} dry={dry:0.00} wet={wet:0.00} walls={walls} room={room} lp={lp.cutoffFrequency:0}{(Dead ? " DEAD" : "")}"; } }
    }
}
