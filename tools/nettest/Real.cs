using System.Net;
using System.Net.Sockets;
using System.Text;
using NunMP.Net;

public static class Real
{
    public static async Task Test(Action<bool, string> say)
    {
        var lo = IPAddress.Loopback; Router.TestGateways = new() { lo };
        foreach (var kind in new[] { "normal", "only forever", "port taken", "refuses", "unused line first" })
        {
            var asked = new List<string>(); var map = new Dictionary<int, string>();
            var http = new HttpListener(); int hp = Free(); http.Prefixes.Add($"http://127.0.0.1:{hp}/"); http.Start();
            var ssdp = new UdpClient(new IPEndPoint(lo, 0)); Router.Search = (IPEndPoint)ssdp.Client.LocalEndPoint; Router.PmpPort = Free();
            _ = Task.Run(async () => { try { while (true) { var q = await ssdp.ReceiveAsync(); if (!Encoding.ASCII.GetString(q.Buffer).Contains("ssdp:discover")) continue; foreach (var loc in new[] { "http://203.0.113.9/evil.xml", $"http://127.0.0.1:{hp}/desc.xml" }) await ssdp.SendAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nCACHE-CONTROL: max-age=120\r\nLocation: {loc}\r\nST: x\r\n\r\n"), q.RemoteEndPoint); } } catch { } });
            _ = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        var c = await http.GetContextAsync(); string body = await new StreamReader(c.Request.InputStream).ReadToEndAsync(), act = c.Request.Headers["SOAPAction"] ?? "", a = ""; int code = 200;
                        string V(string n) => System.Text.RegularExpressions.Regex.Match(body, $"<{n}>(.*?)</{n}>").Groups[1].Value;
                        string Svc(string t, string p) => $"<service><serviceType>urn:schemas-upnp-org:service:{t}</serviceType><serviceId>x</serviceId><controlURL>{p}</controlURL></service>";
                        if (c.Request.HttpMethod == "GET") a = "<?xml version=\"1.0\"?><root><device><serviceList>" + Svc("Layer3Forwarding:1", "/l3") + (kind == "unused line first" ? Svc("WANPPPConnection:1", "/ppp") : "") + Svc("WANIPConnection:1", "/ip?a=1&amp;b=2") + "</serviceList></device></root>";
                        else
                        {
                            lock (asked) asked.Add(c.Request.RawUrl + " " + act.Trim('"').Split('#')[1]);
                            if (act.Contains("GetStatusInfo")) a = $"<NewConnectionStatus>{(c.Request.RawUrl == "/ppp" ? "Disconnected" : "Connected")}</NewConnectionStatus>";
                            else if (act.Contains("GetExternal")) a = "<NewExternalIPAddress>80.1.2.3</NewExternalIPAddress>";
                            else if (act.Contains("AddPort")) { int p = int.Parse(V("NewExternalPort")); if (kind == "refuses" || kind == "only forever" && V("NewLeaseDuration") != "0" || kind == "port taken" && p == 27963) { code = 500; a = "<errorCode>718</errorCode>"; } else map[p] = V("NewInternalClient") + ":" + V("NewInternalPort") + V("NewProtocol"); }
                            else if (act.Contains("DeletePort")) map.Remove(int.Parse(V("NewExternalPort")));
                        }
                        c.Response.StatusCode = code; var b = Encoding.UTF8.GetBytes(a); c.Response.OutputStream.Write(b); c.Response.Close();
                    }
                }
                catch { }
            });
            var r = new Router(27963, new Ep(IPAddress.Parse("80.1.2.3"), 1).Ip); var got = await r.Open(); int want = kind == "port taken" ? 28963 : 27963;
            bool ok = kind == "refuses" ? got.None && map.Count == 0 : got.ToString() == "80.1.2.3:" + want && map.TryGetValue(want, out var to) && to == "127.0.0.1:27963UDP" && asked.Where(x => x.Contains("AddPort")).All(x => x.StartsWith("/ip?a=1&b=2"));
            r.Close(); await Router.Closing; say(ok && map.Count == 0, $"UPnP router, {kind}: {(got.None ? "no port" : got.ToString())}, and closed again after the game"); http.Close(); ssdp.Close();
        }
        {
            Router.Search = new IPEndPoint(lo, Free()); var u = new UdpClient(new IPEndPoint(lo, 0)); Router.PmpPort = ((IPEndPoint)u.Client.LocalEndPoint).Port; int life = -1;
            _ = Task.Run(async () => { try { while (true) { var q = await u.ReceiveAsync(); var b = q.Buffer; if (b.Length == 2) await u.SendAsync(new byte[] { 0, 128, 0, 0, 0, 0, 0, 9, 80, 1, 2, 3 }, q.RemoteEndPoint); else { life = b[10] << 8 | b[11]; await u.SendAsync(new byte[] { 0, 129, 0, 0, 0, 0, 0, 9, b[4], b[5], 0x9C, 0x40, 0, 0, b[10], b[11] }, q.RemoteEndPoint); } } } catch { } });
            var r = new Router(27963, 0); var got = await r.Open(); bool ok = got.ToString() == "80.1.2.3:40000" && life == 3600; r.Close(); await Router.Closing; await Task.Delay(100); say(ok && life == 0, $"NAT-PMP router: {got}, and closed again after the game"); u.Close();
        }
        {
            Environment.SetEnvironmentVariable("NUNMP_DEV", "1"); Environment.SetEnvironmentVariable("NUNMP_MIRROR", "off");
            var t0 = System.Diagnostics.Stopwatch.StartNew(); var h = new DirectTransport(new Wire(), () => t0.Elapsed.TotalSeconds, _ => { }); while (h.Code == null) { h.Poll((_, _, _) => { }); await Task.Delay(10); }
            var c = new DirectTransport(new Wire(), () => t0.Elapsed.TotalSeconds, _ => { }, h.Code); var s = t0.Elapsed.TotalSeconds; int n = 0; bool sent = false;
            while (n < 200 && t0.Elapsed.TotalSeconds < s + 10) { h.Poll((_, _, _) => n++); c.Poll((_, _, _) => { }); if (!c.Searching && !sent) { sent = true; for (int i = 0; i < 200; i++) c.Send(c.HostId, new byte[2500], 2500, true); } await Task.Delay(5); }
            say(n == 200, $"two real sockets on this computer: connected, 500 kB after {t0.Elapsed.TotalSeconds - s:0.0} s"); h.Shutdown(); c.Shutdown();
        }
    }
    static int Free() { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); int p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }
}
