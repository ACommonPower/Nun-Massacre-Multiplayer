using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace NunMP.Net
{
    public class Wire : IWire
    {
        readonly Socket s; readonly byte[] buf = new byte[65536]; EndPoint any = new IPEndPoint(IPAddress.Any, 0);
        List<uint> locals; Router router; bool closed;
        static readonly string TestMirror = Environment.GetEnvironmentVariable("NUNMP_DEV") == "1" ? Environment.GetEnvironmentVariable("NUNMP_MIRROR") : null;

        public Wire()
        {
            s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false, EnableBroadcast = true };
            s.ReceiveBufferSize = s.SendBufferSize = 1 << 20;
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) try { s.IOControl(-1744830452, new byte[] { 0 }, null); } catch (Exception) { }
            var at = TestMirror != null ? IPAddress.Loopback : IPAddress.Any;
            for (int i = 0; ; i++)
                try { s.Bind(new IPEndPoint(at, i < DirectTransport.Ports ? DirectTransport.FirstPort + i : 0)); break; }
                catch (SocketException) { if (i > DirectTransport.Ports) throw; }
            Port = ((IPEndPoint)s.LocalEndPoint).Port;
        }

        public int Port { get; }
        public static class Bad
        {
            public static double Lag, Jitter, Loss, Twice, CutUntil, SpikeEvery, SpikeLen; public static long Sent, Lost; public static bool On => TestMirror != null && (Lag + Jitter + Loss + Twice + SpikeEvery > 0 || CutUntil > Now);
            static readonly System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew(); public static double Now => w.Elapsed.TotalSeconds; public static readonly Random R = new Random();
        }
        readonly List<(double at, Ep to, byte[] b)> late = new List<(double, Ep, byte[])>();
        void Flush() { for (int i = 0; i < late.Count;) if (late[i].at <= Bad.Now) { var x = late[i]; late.RemoveAt(i); Out(x.to, x.b); } else i++; }
        void Out(Ep to, byte[] b) { try { s.SendTo(b, 0, b.Length, SocketFlags.None, to.EndPoint); } catch (SocketException) { } catch (ObjectDisposedException) { } }
        public void Send(Ep to, byte[] b)
        {
            if (closed || TestMirror != null && to.Ip != 0x7F000001) return;
            if (!Bad.On) { Out(to, b); return; }
            Bad.Sent++; if (Bad.CutUntil > Bad.Now || Bad.R.NextDouble() < Bad.Loss) { Bad.Lost++; return; }
            double hold = Bad.SpikeEvery > 0 && Bad.Now % Bad.SpikeEvery < Bad.SpikeLen ? Bad.SpikeLen - Bad.Now % Bad.SpikeEvery : 0;
            for (int i = Bad.R.NextDouble() < Bad.Twice ? 2 : 1; i > 0; i--) late.Add((Bad.Now + hold + Bad.Lag + Bad.R.NextDouble() * Bad.Jitter, to, (byte[])b.Clone()));
        }
        public bool Receive(out Ep from, out byte[] b)
        {
            from = default; b = null; if (late.Count > 0) Flush();
            for (int i = 0; i < 100 && !closed; i++)
                try
                {
                    if (s.Available <= 0) return false;
                    int n = s.ReceiveFrom(buf, ref any); var e = (IPEndPoint)any;
                    b = new byte[n]; Buffer.BlockCopy(buf, 0, b, 0, n); from = new Ep(e.Address, e.Port); return true;
                }
                catch (SocketException e) { if (e.SocketErrorCode == SocketError.WouldBlock) return false; }
            return false;
        }

        public List<uint> Locals => locals ?? (locals = TestMirror != null ? new List<uint> { 0x7F000001 } : Mine().Select(Ep.ToUint).ToList());
        public static List<IPAddress> Mine()
        {
            var l = new List<IPAddress>();
            void Add(IPAddress a) { if (a != null && a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a) && !a.Equals(IPAddress.Any) && !l.Contains(a)) l.Add(a); }
            Add(Towards(new IPAddress(new byte[] { 1, 1, 1, 1 })));
            try { foreach (var n in NetworkInterface.GetAllNetworkInterfaces()) if (n.OperationalStatus != OperationalStatus.Down) foreach (var u in n.GetIPProperties().UnicastAddresses) Add(u.Address); } catch (Exception) { }
            return l;
        }
        public static IPAddress Towards(IPAddress a)
        {
            try { using (var t = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)) { t.Connect(new IPEndPoint(a, 9)); return ((IPEndPoint)t.LocalEndPoint).Address; } }
            catch (Exception) { return null; }
        }

        public Task<Ep[]> Mirrors() => Task.Run(() =>
        {
            if (TestMirror != null) { var v = TestMirror.Split(':'); return v.Length < 2 ? new Ep[0] : new[] { new Ep(IPAddress.Parse(v[0]), int.Parse(v[1])) }; }
            return new[] { "stun.l.google.com:19302", "stun.cloudflare.com:3478", "global.stun.twilio.com:3478" }.AsParallel().WithDegreeOfParallelism(3).Select(h =>
            {
                var v = h.Split(':');
                try { var a = Dns.GetHostAddresses(v[0]).FirstOrDefault(x => x.AddressFamily == AddressFamily.InterNetwork); return a == null ? default : new Ep(a, int.Parse(v[1])); }
                catch (Exception) { return default; }
            }).Where(e => !e.None).ToArray();
        });

        public Task<Ep> OpenDoor(uint publicIp)
        {
            if (TestMirror != null) return Task.FromResult(default(Ep));
            router = new Router(Port, publicIp);
            return router.Open();
        }
        public void Close() { foreach (var x in late) Out(x.to, x.b); late.Clear(); closed = true; s.Close(); router?.Close(); }
    }

    public class Router
    {
        const int Hour = 3600;
        readonly int port; readonly uint publicIp; readonly CancellationTokenSource stop = new CancellationTokenSource();
        Action undo; Func<Ep> again; readonly object one = new object();
        public static Task Closing;
        public static IPEndPoint Search = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900); public static int PmpPort = 5351; public static List<IPAddress> TestGateways;

        public Router(int port, uint publicIp) { this.port = port; this.publicIp = publicIp; }

        public Task<Ep> Open() => Task.Run(() =>
        {
            lock (one)
            {
                Ep r = default;
                foreach (var way in new Func<Ep>[] { Upnp, Pmp })
                {
                    if (stop.IsCancellationRequested) break;
                    try { r = way(); } catch (Exception) { }
                    if (!r.None) { again = way; break; }
                }
                if (!r.None) Task.Run(Renew);
                return r;
            }
        });
        async Task Renew()
        {
            try { while (true) { await Task.Delay(Hour / 2 * 1000, stop.Token).ConfigureAwait(false); lock (one) if (!stop.IsCancellationRequested) again(); } }
            catch (Exception) { }
        }
        public void Close()
        {
            stop.Cancel();
            Closing = Task.Run(() => { lock (one) { try { undo?.Invoke(); } catch (Exception) { } undo = null; } });
        }

        string control, service, inside; int outside;
        Ep Upnp()
        {
            if (control == null && !Find()) return default;
            var shown = Regex.Match(Ask("GetExternalIPAddress", "") ?? "", @"<NewExternalIPAddress>\s*([\d.]+)").Groups[1].Value;
            var ip = IPAddress.TryParse(shown, out var a) ? Ep.ToUint(a) : publicIp;
            foreach (int p in outside != 0 ? new[] { outside } : new[] { port, port + 1000, port + 2000, port + 3000 })
                foreach (int secs in new[] { Hour, 0 })
                {
                    var ok = Ask("AddPortMapping", $"<NewRemoteHost></NewRemoteHost><NewExternalPort>{p}</NewExternalPort><NewProtocol>UDP</NewProtocol><NewInternalPort>{port}</NewInternalPort><NewInternalClient>{inside}</NewInternalClient><NewEnabled>1</NewEnabled><NewPortMappingDescription>Nun Massacre Multiplayer</NewPortMappingDescription><NewLeaseDuration>{secs}</NewLeaseDuration>");
                    if (ok == null) continue;
                    outside = p; undo = () => Ask("DeletePortMapping", $"<NewRemoteHost></NewRemoteHost><NewExternalPort>{p}</NewExternalPort><NewProtocol>UDP</NewProtocol>");
                    return new Ep(ip, p);
                }
            return default;
        }

        bool Find()
        {
            var found = new List<Uri>();
            var socks = new List<Socket>();
            try
            {
                foreach (var me in TestGateways ?? Wire.Mine())
                    try
                    {
                        var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false }; socks.Add(s);
                        s.Bind(new IPEndPoint(me, 0));
                        try { s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 2); } catch (SocketException) { }
                    }
                    catch (SocketException) { }
                var buf = new byte[4096];
                for (int t = 0; t < 25 && !stop.IsCancellationRequested; t++)
                {
                    if (t % 8 == 0)
                        foreach (var s in socks) foreach (var st in new[] { "urn:schemas-upnp-org:device:InternetGatewayDevice:1", "urn:schemas-upnp-org:device:InternetGatewayDevice:2" })
                                try { s.SendTo(Encoding.ASCII.GetBytes($"M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 1\r\nST: {st}\r\n\r\n"), Search); } catch (SocketException) { }
                    Thread.Sleep(100);
                    foreach (var s in socks)
                        while (true)
                        {
                            EndPoint from = new IPEndPoint(IPAddress.Any, 0); int n;
                            try { if (s.Available <= 0) break; n = s.ReceiveFrom(buf, ref from); } catch (SocketException) { break; }
                            var m = Regex.Match(Encoding.ASCII.GetString(buf, 0, n), @"^LOCATION:\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
                            if (m.Success && Uri.TryCreate(m.Groups[1].Value, UriKind.Absolute, out var u) && u.Scheme == "http" && IPAddress.TryParse(u.Host, out var ip)
                                && ip.Equals(((IPEndPoint)from).Address) && new Ep(ip, 1).Private && !found.Contains(u)) { found.Add(u); if (Read(u)) return true; }
                        }
                }
            }
            finally { foreach (var s in socks) s.Close(); }
            return false;
        }

        bool Read(Uri u)
        {
            string xml; try { xml = Http(u, null, null); } catch (Exception) { return false; }
            foreach (Match m in Regex.Matches(xml, @"<service>(.*?)</service>", RegexOptions.Singleline))
            {
                var type = Regex.Match(m.Value, @"<serviceType>\s*(urn:schemas-upnp-org:service:WAN(?:IP|PPP)Connection:\d)\s*<").Groups[1].Value;
                var path = Regex.Match(m.Value, @"<controlURL>\s*(.*?)\s*<").Groups[1].Value;
                if (type == "" || path == "" || !Uri.TryCreate(u, WebUtility.HtmlDecode(path), out var c) || c.Host != u.Host) continue;
                control = c.ToString(); service = type; inside = Wire.Towards(IPAddress.Parse(u.Host))?.ToString();
                if (inside == null) continue;
                var state = Ask("GetStatusInfo", "") ?? "";
                if (!state.Contains("Disconnected")) return true;
            }
            control = null; return false;
        }

        string Ask(string what, string args)
        {
            try { return Http(new Uri(control), $"\"{service}#{what}\"", $"<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body><u:{what} xmlns:u=\"{service}\">{args}</u:{what}></s:Body></s:Envelope>"); }
            catch (Exception) { return null; }
        }

        static string Http(Uri u, string action, string body)
        {
            var q = (HttpWebRequest)WebRequest.Create(u);
            q.Proxy = null; q.Timeout = q.ReadWriteTimeout = 3000; q.KeepAlive = false; q.AllowAutoRedirect = false; q.ServicePoint.Expect100Continue = false;
            if (body != null)
            {
                var b = Encoding.UTF8.GetBytes(body);
                q.Method = "POST"; q.ContentType = "text/xml; charset=\"utf-8\""; q.Headers["SOAPAction"] = action; q.ContentLength = b.Length;
                using (var o = q.GetRequestStream()) o.Write(b, 0, b.Length);
            }
            using (var a = (HttpWebResponse)q.GetResponse()) using (var r = new StreamReader(a.GetResponseStream()))
            {
                if (a.StatusCode != HttpStatusCode.OK) throw new Exception("HTTP " + (int)a.StatusCode);
                var c = new char[1 << 18]; int n = 0, k; while (n < c.Length && (k = r.Read(c, n, c.Length - n)) > 0) n += k;
                return new string(c, 0, n);
            }
        }

        IPAddress gateway;
        static IEnumerable<IPAddress> Gateways()
        {
            var l = new List<IPAddress>();
            try { foreach (var n in NetworkInterface.GetAllNetworkInterfaces()) foreach (var g in n.GetIPProperties().GatewayAddresses) l.Add(g.Address); } catch (Exception) { }
            foreach (var m in Wire.Mine()) foreach (byte last in new byte[] { 1, 254 }) { var b = m.GetAddressBytes(); b[3] = last; l.Add(new IPAddress(b)); }
            return l.Where(a => a.AddressFamily == AddressFamily.InterNetwork && new Ep(a, 1).Private).Distinct().Take(8);
        }
        Ep Pmp()
        {
            foreach (var g in gateway != null ? new List<IPAddress> { gateway } : (TestGateways ?? Gateways()).ToList())
                using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ReceiveTimeout = 250 })
                {
                    byte[] Talk(byte[] q, int len)
                    {
                        var b = new byte[64];
                        for (int i = 0; i < 2; i++)
                            try { s.Send(q); int n = s.Receive(b); if (n >= len && b[0] == 0 && b[1] == (q[1] | 128) && b[2] == 0 && b[3] == 0) return b; } catch (SocketException) { }
                        return null;
                    }
                    try { s.Connect(new IPEndPoint(g, PmpPort)); } catch (SocketException) { continue; }
                    var a = Talk(new byte[] { 0, 0 }, 12); if (a == null) continue;
                    byte[] Map(int ext, int secs) => new byte[] { 0, 1, 0, 0, (byte)(port >> 8), (byte)port, (byte)(ext >> 8), (byte)ext, 0, 0, (byte)(secs >> 8), (byte)secs };
                    var ip = new IPAddress(new[] { a[8], a[9], a[10], a[11] });
                    var r = Talk(Map(outside != 0 ? outside : port, Hour), 16); if (r == null) continue;
                    gateway = g; outside = r[10] << 8 | r[11];
                    undo = () => { using (var u = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)) { u.Connect(new IPEndPoint(g, PmpPort)); u.Send(Map(0, 0)); } };
                    return new Ep(ip, outside);
                }
            return default;
        }
    }
}
