using System.Collections.Generic;
using UnityEngine;

namespace NunMP.Sync
{
    public class Interp
    {
        const float MinDelay = 0.1f, MaxDelay = 0.45f;
        struct Snap { public float t; public Vector3 p; public float yaw; }
        readonly List<Snap> buf = new List<Snap>();
        float offset, jitter, low = 1e9f, lowAt; int lows; bool synced;
        public static float Clock = -1; static float Now => Clock >= 0 ? Clock : Time.unscaledTime;
        public float LastRecv = -1;
        const float Guess = 0.25f; Vector3 shown, slip; float shownYaw, slipYaw, lastAt = -1, play = -1, playAt; public int Froze, Guessed, Jumps; public float Worst;
        public float Delay => Mathf.Clamp(0.065f + jitter * 1.05f, MinDelay, MaxDelay);

        public bool Push(Vector3 p, float yaw, float sent)
        {
            var now = Now;
            if (synced && buf.Count > 0 && sent <= buf[buf.Count - 1].t)
            {
                if (buf[buf.Count - 1].t - sent < 5f) return false;
                Clear();
            }
            var o = now - sent;
            if (!synced || now - LastRecv > 2f) { offset = o; jitter = 0; synced = true; low = 1e9f; lows = 0; lowAt = now; }
            else
            {
                float j = Mathf.Max(0, o - offset); jitter = j < 0.5f ? Mathf.Lerp(jitter, j, j > jitter ? 0.4f : 0.012f) : jitter;
                if (o < offset) offset = o;
                low = Mathf.Min(low, o); lows++;
                if (now - lowAt > 1.2f) { if (lows >= 6 && low > offset) offset = Mathf.Lerp(offset, low, low - offset > 0.1f ? 0.8f : 0.3f); low = 1e9f; lows = 0; lowAt = now; }
            }
            if (buf.Count > 0 && (buf[buf.Count - 1].p - p).sqrMagnitude > 25f && (buf[buf.Count - 1].p - p).magnitude > 10f * (sent - buf[buf.Count - 1].t)) buf.Clear();
            buf.Add(new Snap { t = sent, p = p, yaw = yaw });
            if (buf.Count > 30) buf.RemoveAt(0);
            LastRecv = now;
            return true;
        }

        public bool Sample(out Vector3 p, out float yaw, out Vector3 vel)
        {
            if (!Raw(out p, out yaw, out vel)) return false;
            float now = Now, dt = lastAt < 0 ? 0 : now - lastAt; lastAt = now;
            if (dt > 0 && dt < 0.5f)
            {
                var step = p + slip - shown; float most = Mathf.Max(9f, vel.magnitude * 1.6f) * dt + 0.02f, far = step.magnitude; float dy = Mathf.DeltaAngle(shownYaw, yaw + slipYaw);
                if (far > 4f) { slip = Vector3.zero; slipYaw = 0; Jumps++; Worst = Mathf.Max(Worst, far); }
                else
                {
                    if (far > most) slip -= step * (1 - most / far);
                    if (Mathf.Abs(dy) > 900f * dt + 1f) slipYaw -= dy - Mathf.Sign(dy) * (900f * dt + 1f);
                }
                float k = Mathf.Exp(-9f * dt); slip *= k; slipYaw *= k;
            }
            else { slip = Vector3.zero; slipYaw = 0; }
            p += slip; yaw += slipYaw; shown = p; shownYaw = yaw; return true;
        }

        bool Raw(out Vector3 p, out float yaw, out Vector3 vel)
        {
            p = vel = default; yaw = 0;
            if (buf.Count == 0) return false;
            float now = Now, aim = now - offset - Delay, dt = now - playAt; playAt = now;
            play = play < 0 || dt > 0.5f || Mathf.Abs(aim - play) > 0.6f ? aim : play + dt * Mathf.Clamp(1 + (aim - play) * 1.5f, 0.85f, 1.2f);
            var t = play;
            int i = buf.FindIndex(s => s.t >= t);
            if (i == 0) { p = buf[0].p; yaw = buf[0].yaw; return true; }
            if (i < 0)
            {
                var z = buf[buf.Count - 1]; p = z.p; yaw = z.yaw; float over = t - z.t; if (buf.Count < 2) return true;
                var y = buf[buf.Count - 2]; float gap = z.t - y.t; if (gap > 0.3f || gap < 0.01f) return true;
                var v = (z.p - y.p) / gap; if (v.sqrMagnitude < 0.01f) return true; if (over > Guess) Froze++; else Guessed++;
                float u = Mathf.Min(over, Guess); p += v * (u - u * u / (2 * Guess)); vel = v * (1 - u / Guess); return true;
            }
            var a = buf[i - 1]; var b = buf[i];
            var k = Mathf.InverseLerp(a.t, b.t, t);
            float h = Mathf.Max(b.t - a.t, 1e-4f); var line = (b.p - a.p) / h; vel = line;
            if (h > 0.2f) p = Vector3.Lerp(a.p, b.p, k);
            else
            {
                var va = i > 1 && a.t - buf[i - 2].t < 0.2f ? Ease((a.p - buf[i - 2].p) / Mathf.Max(a.t - buf[i - 2].t, 1e-4f), line) : line; var vb = i + 1 < buf.Count && buf[i + 1].t - b.t < 0.2f ? Ease(line, (buf[i + 1].p - b.p) / Mathf.Max(buf[i + 1].t - b.t, 1e-4f)) : line;
                float k2 = k * k, k3 = k2 * k; p = a.p * (2 * k3 - 3 * k2 + 1) + va * h * (k3 - 2 * k2 + k) + b.p * (3 * k2 - 2 * k3) + vb * h * (k3 - k2);
                vel = (a.p * (6 * k2 - 6 * k) + b.p * (6 * k - 6 * k2)) / h + va * (3 * k2 - 4 * k + 1) + vb * (3 * k2 - 2 * k);
            }
            yaw = Mathf.LerpAngle(a.yaw, b.yaw, k);
            return true;
        }

        static Vector3 Ease(Vector3 u, Vector3 v) => new Vector3(Ease(u.x, v.x), Ease(u.y, v.y), Ease(u.z, v.z));
        static float Ease(float u, float v) => u * v <= 0 ? 0 : 2 * u * v / (u + v);

        public void Clear() { buf.Clear(); synced = false; lastAt = play = -1; }
    }
}
