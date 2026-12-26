using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using UnityEngine;

namespace NunMP.Net
{
    public class UdpTransport : Transport
    {
        public const int HostPort = 27960;
        readonly UdpClient udp;
        readonly float lag, jitter, loss;
        struct Pending { public float at; public byte[] d; public int to; }
        readonly List<Pending> pending = new List<Pending>();
        readonly Dictionary<int, float> lastReliable = new Dictionary<int, float>();
        public static long BytesOut, PacketsOut; public static int Largest;

        public UdpTransport(bool host)
        {
            udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, host ? HostPort : 0));
            udp.Client.ReceiveBufferSize = udp.Client.SendBufferSize = 1 << 20;
            if (!Platform.IsMac) udp.Client.IOControl(-1744830452, new byte[] { 0 }, null);
            SelfId = (ulong)((IPEndPoint)udp.Client.LocalEndPoint).Port;
            HostId = HostPort;
            var v = (Environment.GetEnvironmentVariable("NUNMP_NET") ?? "").Split(',');
            if (v.Length == 3) { lag = float.Parse(v[0]) / 1000f; jitter = float.Parse(v[1]) / 1000f; loss = float.Parse(v[2]) / 100f; }
        }

        public override string Describe => $"UDP loopback :{SelfId}{(lag > 0 ? $" (simulated {lag * 1000:0}ms +-{jitter * 1000:0} {loss * 100:0}% loss)" : "")}";

        static readonly System.Random rnd = new System.Random();
        public override void Send(ulong to, byte[] b, int len, bool reliable)
        {
            BytesOut += len; PacketsOut++; Largest = Math.Max(Largest, len);
            if (lag <= 0) { Out(b, len, (int)to); return; }
            if (!reliable && rnd.NextDouble() < loss) return;
            var at = Time.unscaledTime + lag + (float)rnd.NextDouble() * jitter;
            if (reliable)
            {
                if (rnd.NextDouble() < loss) at += lag * 2 + 0.05f;
                if (lastReliable.TryGetValue((int)to, out var last) && at < last) at = last;
                lastReliable[(int)to] = at;
            }
            var d = new byte[len]; Buffer.BlockCopy(b, 0, d, 0, len);
            pending.Add(new Pending { at = at, d = d, to = (int)to });
        }

        void Out(byte[] b, int len, int to) { try { udp.Send(b, len, new IPEndPoint(IPAddress.Loopback, to)); } catch (SocketException) { } }

        void Flush(bool all)
        {
            var now = Time.unscaledTime;
            for (int i = 0; i < pending.Count;)
                if (all || pending[i].at <= now) { Out(pending[i].d, pending[i].d.Length, pending[i].to); pending.RemoveAt(i); } else i++;
        }

        public override void Poll(Action<ulong, byte[], int> onMsg)
        {
            Flush(false);
            while (!closed && udp.Available > 0)
            {
                var ep = new IPEndPoint(IPAddress.Any, 0);
                byte[] d;
                try { d = udp.Receive(ref ep); } catch (SocketException) { continue; }
                onMsg((ulong)ep.Port, d, d.Length);
            }
        }

        bool closed;
        public override void Shutdown() { Flush(true); closed = true; udp.Close(); }
    }
}
