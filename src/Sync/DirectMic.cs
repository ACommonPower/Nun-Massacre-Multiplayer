using System.Collections.Generic;
using Concentus.Enums;
using Concentus.Structs;
using UnityEngine;

namespace NunMP.Sync
{
    public static class DirectMic
    {
        public static bool SteamToo => Net.SteamLobby.Ready && !(Net.Session.T is Net.DirectTransport);
        public static bool InUse => UseDirect || !SteamToo;
        public static bool UseDirect = PlayerPrefs.GetInt("nunmp_directmic", 1) == 1;
        public static float Boost = PlayerPrefs.GetFloat("nunmp_micboost", 3f);
        public static bool AutoBoost = PlayerPrefs.GetInt("nunmp_autoboost", 1) == 1;
        public static float AutoGain = 8f;
        static float speechRms = 0.01f;
        public static int DeviceIndex = PlayerPrefs.GetInt("nunmp_micdev", 0);
        public static string Device => Microphone.devices.Length == 0 ? null : Microphone.devices[Mathf.Clamp(DeviceIndex, 0, Microphone.devices.Length - 1)];
        public static string Error = "";

        public const int Frame = Voice.Rate / 50;
        const int Bitrate = 24000;
        static OpusEncoder enc;
        static readonly short[] frame = new short[Frame]; static int framed;
        static readonly byte[] opusOut = new byte[255];
        public static byte[] Pcm = new byte[Voice.Rate * 2]; public static int PcmBytes;

        public static float ToneUntil; static float tonePh;
        static AudioClip clip;
        static string clipDevice;
        static int readPos;
        static float[] tmp = new float[Voice.Rate];

        public static void Save() { PlayerPrefs.SetInt("nunmp_directmic", UseDirect ? 1 : 0); PlayerPrefs.SetFloat("nunmp_micboost", Boost); PlayerPrefs.SetInt("nunmp_micdev", DeviceIndex); PlayerPrefs.SetInt("nunmp_autoboost", AutoBoost ? 1 : 0); }

        public static void Start()
        {
            if (clip && clipDevice == Device && Microphone.IsRecording(clipDevice)) return;
            Stop();
            if (Microphone.devices.Length == 0) { Error = "no microphone found"; return; }
            clipDevice = Device;
            clip = Microphone.Start(clipDevice, true, 1, Voice.Rate);
            Deaf();
            readPos = 0; framed = 0; Error = clip ? "" : "could not open " + clipDevice;
        }

        public static void Stop()
        {
            if (clipDevice != null && Microphone.IsRecording(clipDevice)) Microphone.End(clipDevice);
            clip = null; clipDevice = null;
        }

        const int Parts = 10; static readonly float[] low = new float[Parts], high = new float[Parts]; static int part, filled; static float nextPart, soft, slow, heardAt, loud, leak = 0.2f;
        public static void Deaf() { filled = 0; soft = loud = 0; leak = 0.2f; nextPart = 0; Voiced = Howls = false; }
        public static bool Voiced, Howls; public static float Floor;
        public static void Listen(float r, float now, float others)
        {
            float dt = Mathf.Clamp(now - heardAt, 0, 0.1f); heardAt = now; loud = Mathf.Max(others, loud * Mathf.Exp(-6f * dt));
            slow = filled == 0 ? r : Mathf.Lerp(slow, r, 0.15f);
            soft = filled == 0 ? r : Mathf.Lerp(soft, r, 0.4f);
            if (now >= nextPart || filled == 0) { nextPart = now + 0.5f; part = (part + 1) % Parts; low[part] = high[part] = soft; if (filled < Parts) filled++; }
            low[part] = Mathf.Min(low[part], soft); high[part] = Mathf.Max(high[part], soft);
            Floor = float.MaxValue; for (int i = 0; i < filled; i++) Floor = Mathf.Min(Floor, low[(part - i + Parts) % Parts]);
            float least = float.MaxValue, most = 0; for (int i = 0; i < 4 && i < filled; i++) { int k = (part - i + Parts) % Parts; least = Mathf.Min(least, low[k]); most = Mathf.Max(most, high[k]); }
            Howls = filled > 4 && most > 0.02f && least > most * 0.6f;
            float echo = 0;
            if (loud > 0.01f)
            {
                float ratio = slow / loud; leak = Mathf.Lerp(leak, ratio, 1f - Mathf.Exp((ratio < leak ? -2f : Voiced ? -0.05f : -0.3f) * dt));
                echo = leak * loud * 3.5f;
            }
            Voiced = filled > 1 && r > Mathf.Max(Mathf.Clamp(Floor * 3f, 0.002f, 0.02f), echo);
        }

        public static byte[] Read(out float level, out int frames, bool talking = false)
        {
            level = 0; frames = 0;
            if (!clip) return null;
            int pos = Microphone.GetPosition(clipDevice);
            int n = (pos - readPos + clip.samples) % clip.samples;
            if (n <= 0) return null;
            if (tmp.Length < n) tmp = new float[n];
            if (readPos + n <= clip.samples) clip.GetData(tmp, readPos);
            else
            {
                var a = new float[clip.samples - readPos]; clip.GetData(a, readPos);
                var b = new float[n - a.Length]; clip.GetData(b, 0);
                a.CopyTo(tmp, 0); b.CopyTo(tmp, a.Length);
            }
            readPos = pos;
            if (Time.unscaledTime < ToneUntil) for (int i = 0; i < n; i++) { tmp[i] = Mathf.Sin(tonePh) * 0.02f; tonePh += 2 * Mathf.PI * 440 / Voice.Rate; }
            double raw = 0; for (int i = 0; i < n; i++) raw += tmp[i] * tmp[i];
            float r = Mathf.Sqrt((float)(raw / n)); Listen(r, Time.unscaledTime, Voice.OthersLoud);
            if (AutoBoost && (talking || Voiced))
            {
                if (r > 0.0015f) { speechRms = Mathf.Lerp(speechRms, r, r > speechRms ? 0.25f : 0.03f); AutoGain = Mathf.Clamp(0.12f / speechRms, 1f, 40f); }
            }
            if (enc == null)
            {
                enc = OpusEncoder.Create(Voice.Rate, 1, OpusApplication.OPUS_APPLICATION_VOIP);
                enc.Bitrate = Bitrate; enc.UseVBR = true; enc.SignalType = OpusSignal.OPUS_SIGNAL_VOICE; enc.Complexity = 5;
            }
            float gain = AutoBoost ? AutoGain : Boost;
            double sum = 0; PcmBytes = 0; if (Pcm.Length < n * 2) Pcm = new byte[n * 2];
            List<byte> outb = null;
            for (int i = 0; i < n; i++)
            {
                float x = tmp[i] * gain;
                x = x / (1f + Mathf.Abs(x) * 0.35f) * 1.35f;
                x = Mathf.Clamp(x, -1f, 1f);
                sum += x * x;
                var s = (short)(x * 32767); frame[framed++] = s; Pcm[PcmBytes++] = (byte)s; Pcm[PcmBytes++] = (byte)(s >> 8);
                if (framed < Frame) continue;
                framed = 0;
                int len = enc.Encode(frame, 0, Frame, opusOut, 0, opusOut.Length);
                if (len <= 0) continue;
                if (outb == null) outb = new List<byte>(128);
                outb.Add((byte)len); for (int j = 0; j < len; j++) outb.Add(opusOut[j]);
                frames++;
            }
            level = Mathf.Sqrt((float)(sum / n));
            return outb?.ToArray();
        }

        static readonly Dictionary<byte, OpusDecoder> decoders = new Dictionary<byte, OpusDecoder>();
        static readonly short[] dec = new short[Frame * 2];

        public static byte[] Decode(byte slot, byte[] payload)
        {
            if (!decoders.TryGetValue(slot, out var d)) decoders[slot] = d = OpusDecoder.Create(Voice.Rate * 2, 1);
            var pcm = new List<byte>(payload.Length * 16);
            for (int i = 0; i < payload.Length;)
            {
                int len = payload[i++];
                if (len == 0 || i + len > payload.Length) break;
                int got;
                try { got = d.Decode(payload, i, len, dec, 0, Frame * 2); } catch (System.Exception) { got = 0; }
                i += len;
                for (int k = 0; k + 1 < got; k += 2) { var v = (short)((dec[k] + dec[k + 1]) / 2); pcm.Add((byte)v); pcm.Add((byte)(v >> 8)); }
            }
            return pcm.ToArray();
        }

        public static void Forget(byte slot) => decoders.Remove(slot);
    }
}
