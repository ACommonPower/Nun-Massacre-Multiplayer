using System.Collections.Generic;
using UnityEngine;

namespace NunMP.Sync
{
    public class Interp
    {
        const float MinDelay = 0.1f, MaxDelay = 0.35f;
        struct Snap { public float t; public Vector3 p; public float yaw; }
        readonly List<Snap> buf = new List<Snap>();
        float offset, jitter; bool synced;
        public float LastRecv = -1;
        public float Delay => Mathf.Clamp(0.06f + jitter * 2f, MinDelay, MaxDelay);

        public bool Push(Vector3 p, float yaw, float sent)
        {
            var now = Time.unscaledTime;
            if (synced && buf.Count > 0 && sent <= buf[buf.Count - 1].t)
            {
                if (buf[buf.Count - 1].t - sent < 5f) return false;
                Clear();
            }
            var o = now - sent;
            if (!synced || now - LastRecv > 2f) { offset = o; jitter = 0; synced = true; }
            else
            {
                jitter = Mathf.Lerp(jitter, Mathf.Max(0, o - offset), 0.1f);
                offset = o < offset ? o : offset + Mathf.Min((o - offset) * 0.02f, 0.002f);
            }
            if (buf.Count > 0 && (buf[buf.Count - 1].p - p).sqrMagnitude > 25f) buf.Clear();
            buf.Add(new Snap { t = sent, p = p, yaw = yaw });
            if (buf.Count > 30) buf.RemoveAt(0);
            LastRecv = now;
            return true;
        }

        public bool Sample(out Vector3 p, out float yaw)
        {
            p = default; yaw = 0;
            if (buf.Count == 0) return false;
            var t = Time.unscaledTime - offset - Delay;
            int i = buf.FindIndex(s => s.t >= t);
            if (i <= 0) { var s = i < 0 ? buf[buf.Count - 1] : buf[0]; p = s.p; yaw = s.yaw; return true; }
            var a = buf[i - 1]; var b = buf[i];
            var k = Mathf.InverseLerp(a.t, b.t, t);
            p = Vector3.Lerp(a.p, b.p, k);
            yaw = Mathf.LerpAngle(a.yaw, b.yaw, k);
            return true;
        }

        public void Clear() { buf.Clear(); synced = false; }
    }
}
