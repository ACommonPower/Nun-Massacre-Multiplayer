using System.Security.Cryptography;
using NunMP.Net;

bool Part(int n) => args.Length == 0 || args.Contains(n.ToString());
int bad = 0; void Say(bool ok, string s) { if (!ok) bad++; Console.WriteLine((ok ? "PASS  " : "FAIL  ") + s); }
void Run(World w, double secs, IEnumerable<Player> all, Func<bool> until = null) { for (double e = w.Now + secs; w.Now < e && !(until?.Invoke() ?? false);) { w.Step(1 / 30.0); foreach (var p in all) p.Poll(); } }
Player Host(World w, Home h) { var p = new Player(w, h); Run(w, 10, new[] { p }, () => p.T.Code != null); return p; }
(Player p, double secs, bool answer) Join(World w, Home h, Player host, List<Player> all, double patience = 40)
{
    var p = new Player(w, h, host.T.Code); all.Add(p); var t = w.Now; bool ans = false;
    Run(w, 12, all, () => !p.T.Searching);
    if (p.T.Searching && p.T.AnswerCode is string a) { ans = true; host.T.Invite(a); Run(w, patience, all, () => !p.T.Searching); }
    return (p, w.Now - t, ans);
}
var kinds = Enum.GetValues<Nat>();

if (Part(1))
{
    var r = new Random(1); int slip = 0, wrong = 0, n = 20000;
    for (int i = 0; i < n; i++)
    {
        var ep = new Ep((uint)r.Next(1 << 24, int.MaxValue), r.Next(1, 65536)); ulong key = (ulong)r.NextInt64() & Codes.KeyMask;
        var c = Codes.MakeLobby(ep, key); var a = Codes.MakeAnswer(ep, key);
        if (!Codes.TryLobby(" " + Codes.Pretty(c).ToLower() + "\n", out var e2, out var k2) || !e2.Equals(ep) || k2 != key || c.Length != 18) wrong++;
        if (!Codes.TryAnswer(Codes.Pretty(a), key, out var e3) || !e3.Equals(ep) || a.Length != 12) wrong++;
        var m = c.ToCharArray(); int at = r.Next(18); char was = m[at]; while (m[at] == was) m[at] = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ"[r.Next(32)];
        if (Codes.TryLobby(new string(m), out _, out _)) slip++;
    }
    Say(wrong == 0, $"codes: {n} there and back"); Say(slip < n / 40, $"codes: a wrong character is noticed {100 - 100.0 * slip / n:0.0}% of the time");
}

if (Part(2)) foreach (var door in new[] { false, true })
{
    Console.WriteLine($"\nhost's router {(door ? "opens a port when asked" : "opens nothing")}: seconds until connected ('a' = answer code needed)\n{"host \\ friend",-15}" + string.Join("", kinds.Select(k => $"{k,15}")));
    foreach (var hk in kinds)
    {
        var line = $"{hk,-15}";
        foreach (var jk in kinds)
        {
            int ok = 0, ans = 0, n = 5; double secs = 0;
            for (int s = 0; s < n; s++)
            {
                var w = new World(s) { Loss = 0.02 }; var h = Host(w, new Home(w, hk, door)); var all = new List<Player> { h };
                var (p, t, a) = Join(w, new Home(w, jk), h, all); if (!p.T.Searching && p.T.HostId == h.T.SelfId) { ok++; secs += t; if (a) ans++; }
            }
            line += $"{(ok == 0 ? "no way" : $"{secs / ok:0.0}{(ans > 0 ? " a" : "")}{(ok < n ? $" ({ok}/{n})" : "")}"),15}";
            bool hopeless = !door && (hk == Nat.Moody && jk >= Nat.PortLocked || jk == Nat.Moody && hk == Nat.PortLocked);
            if (!hopeless && ok < n || door && ans > 0) { bad++; line += " <- FAIL"; }
        }
        Console.WriteLine(line);
    }
}
Console.WriteLine();

if (Part(3)) foreach (var net in new[] { true, false })
{
    var w = new World(3) { MirrorsUp = net }; var home = new Home(w, Nat.PortLocked); var h = Host(w, home); var all = new List<Player> { h };
    var (p, t, a) = Join(w, home, h, all); Say(!p.T.Searching && !a, $"same house{(net ? "" : ", no internet")}: connected after {t:0.0} s");
}

if (Part(4)) foreach (var (loss, twice, jit) in new[] { (0.0, 0.0, 0.005), (0.05, 0.02, 0.03), (0.2, 0.1, 0.08), (0.35, 0.1, 0.1) })
{
    int wrong = 0; double worst = 0; long total = 0;
    for (int s = 0; s < 6; s++)
    {
        var w = new World(s) { Loss = 0.02 }; var h = Host(w, new Home(w, Nat.FullCone)); var all = new List<Player> { h }; var (p, _, _) = Join(w, new Home(w, Nat.PortLocked), h, all);
        w.Loss = loss; w.Twice = twice; w.Jitter = jit; h.Got.Clear(); p.Got.Clear();
        var sent = new Dictionary<Player, List<byte[]>> { [h] = new(), [p] = new() };
        for (int i = 0; i < 400; i++)
        {
            foreach (var x in all) { var b = new byte[w.R.Next(20) == 0 ? w.R.Next(1, 20000) : w.R.Next(1, 300)]; w.R.NextBytes(b); b[0] = 1; sent[x].Add(b); total += b.Length; x.T.Send((x == h ? p : h).T.SelfId, b, b.Length, true); var l = new byte[50]; x.T.Send((x == h ? p : h).T.SelfId, l, 50, false); }
            Run(w, 0.05, all);
        }
        var t0 = w.Now; bool Done() => all.All(x => x.Got.Count(m => m.d[0] == 1) >= 400); Run(w, 60, all, Done); worst = Math.Max(worst, w.Now - t0);
        foreach (var x in all) { var got = x.Got.Where(m => m.d[0] == 1).Select(m => m.d).ToList(); var want = sent[x == h ? p : h]; if (got.Count != want.Count || !got.Zip(want).All(z => z.First.AsSpan().SequenceEqual(z.Second))) wrong++; }
    }
    Say(wrong == 0, $"{loss * 100:0}% lost, {twice * 100:0}% doubled: all {total / 1000} kB there, in order; the last one {worst:0.0} s behind");
}

if (Part(5)) foreach (bool polite in new[] { true, false })
{
    int failed = 0, passedOn = 0, n = 8; double silence = 0;
    for (int s = 0; s < n; s++)
    {
        var w = new World(s) { Loss = 0.03 }; var all = new List<Player>(); var h = Host(w, new Home(w, Nat.PortLocked, true)); all.Add(h);
        var a = Join(w, new Home(w, Nat.Moody), h, all).p; var b = Join(w, new Home(w, Nat.Moody), h, all).p; var c = Join(w, new Home(w, Nat.FullCone), h, all).p;
        if (all.Any(p => p.T.HostId != h.T.SelfId)) { failed++; continue; }
        Run(w, 5, all);
        void Everyone(List<Player> l, string what)
        {
            foreach (var p in l) p.Got.Clear();
            foreach (var p in l) foreach (var q in l) if (p != q) for (int i = 0; i < 20; i++) p.T.Send(q.T.SelfId, new[] { (byte)i }, 1, true);
            Run(w, 4, l); foreach (var p in l) foreach (var q in l) if (p != q && !p.Got.Where(m => m.from == q.T.SelfId).Select(m => (int)m.d[0]).SequenceEqual(Enumerable.Range(0, 20))) { failed++; Console.WriteLine($"   seed {s} {what}: {all.IndexOf(q)} -> {all.IndexOf(p)} broken: {q.T.Debug}"); }
        }
        Everyone(all, "with host"); if (!a.T.Direct(b.T.SelfId)) passedOn++;
        var rest = new List<Player> { a, b, c };
        if (polite) h.T.Shutdown(); else h.W.Dead = h.W.Closed = true;
        c.T.HostId = a.T.HostId = b.T.HostId = c.T.SelfId; var t0 = w.Now; Run(w, polite ? 1 : 8, rest); Everyone(rest, "host gone");
        var code = c.T.Code; Run(w, 10, rest); code = c.T.Code; var d = new Player(w, new Home(w, Nat.PortLocked), code); rest.Add(d); all.Add(d); Run(w, 10, rest, () => !d.T.Searching);
        if (d.T.HostId != c.T.SelfId || a.T.Code != code) { failed++; Console.WriteLine($"   seed {s}: newcomer didn't find the new host"); }
        Run(w, 3, rest); Everyone(rest, "newcomer");
    }
    Say(failed == 0, $"four players, host {(polite ? "leaves" : "crashes")}: everybody reaches everybody, before and after ({passedOn} of {n} rounds passed packets on)");
}

if (Part(6))
{
    var w = new World(9); var h = Host(w, new Home(w, Nat.FullCone)); var all = new List<Player> { h }; var home = new Home(w, Nat.PortLocked) { Memory = 30 }; var p = Join(w, home, h, all).p; Run(w, 2, all);
    bool Talk() { h.Got.Clear(); p.Got.Clear(); for (int i = 0; i < 50; i++) { h.T.Send(p.T.SelfId, new[] { (byte)i }, 1, true); p.T.Send(h.T.SelfId, new[] { (byte)i }, 1, true); } Run(w, 12, all, () => h.Got.Count + p.Got.Count >= 100); return h.Got.Select(m => (int)m.d[0]).SequenceEqual(Enumerable.Range(0, 50)) && p.Got.Select(m => (int)m.d[0]).SequenceEqual(Enumerable.Range(0, 50)); }
    p.Frozen = true; for (int i = 0; i < 30; i++) h.T.Send(p.T.SelfId, new byte[3000], 3000, true); Run(w, 25, all); p.Frozen = false; p.Got.Clear(); Run(w, 3, all); Say(p.Got.Count == 30 && Talk(), "25 s loading screen: nothing lost");
    home.NewAddress(); Say(Talk(), "a friend's internet address changes: goes on"); Run(w, 200, all); Say(Talk(), "200 quiet seconds: line still open");
    var was = h.T.Code; h.W.Home.NewAddress(); Run(w, 60, all); var (q, _, _) = Join(w, home, h, all); Say(h.T.Code != was && q.T.HostId == h.T.SelfId, "the host's internet address changes: there is a new code, and it works");
}

if (Part(7))
{
    var w = new World(5); var hh = new Home(w, Nat.FullCone); var h = Host(w, hh); var all = new List<Player> { h }; Codes.TryLobby(h.T.Code, out var at, out var key);
    var rec = new List<byte[]>(); var real = w.Public[hh.Ip]; w.Public[hh.Ip] = (f, t, d) => { rec.Add(d); real(f, t, d); };
    var p = Join(w, new Home(w, Nat.PortLocked), h, all).p; Run(w, 1, all); for (int i = 0; i < 20; i++) p.T.Send(h.T.SelfId, new[] { (byte)i }, 1, i % 2 == 0); Run(w, 1, all); w.Public[hh.Ip] = real;
    int before = h.Got.Count; var evil = new Ep(w.NewIp(), 666);
    foreach (var d in rec.ToArray()) w.Internet(evil, at, d);
    for (int i = 0; i < 3000; i++) { var g = new byte[w.R.Next(0, 1300)]; w.R.NextBytes(g); w.Internet(evil, at, g); if (i < rec.Count) { var f = (byte[])rec[i].Clone(); f[w.R.Next(f.Length)] ^= 1; w.Internet(evil, at, f); } }
    Run(w, 2, all); Say(before == 20 && h.Got.Count == before, $"strangers: {rec.Count} recorded, 3000 made-up and {Math.Min(3000, rec.Count)} changed packets do nothing");
    var x = new Player(w, new Home(w, Nat.Open), Codes.MakeLobby(at, key ^ 1)); all.Add(x); Run(w, 20, all); Say(x.T.Searching && h.T.Debug.Split('|').Length == 2, "a wrong secret doesn't get in"); all.Remove(x);
    var seal = new Lock(key); for (ulong i = 1; i < 3000; i++) { var g = new byte[w.R.Next(1, 200)]; w.R.NextBytes(g); g[0] = (byte)(i % 9); w.Internet(evil, at, seal.Seal(0x1234567890abcd80, i, g, g.Length)); } Run(w, 3, all); p.Got.Clear(); h.T.Send(p.T.SelfId, new byte[] { 7 }, 1, true); Run(w, 1, all); Say(p.Got.Count == 1, "nonsense from somebody with the code: the game goes on");
}

if (Part(8))
{
    var w = new World(8) { Loss = 0.02 }; var h = Host(w, new Home(w, Nat.PortLocked, true)); var all = new List<Player> { h }; for (int i = 0; i < 7; i++) Join(w, new Home(w, kinds[1 + i % 4]), h, all);
    Run(w, 5, all); w.Packets = 0; var t0 = w.Now; Run(w, 10, all); Say(all.All(p => p.T.HostId == h.T.SelfId), $"eight players: in; {w.Packets / (w.Now - t0) / 8:0} packets a second each just to keep the lines open");
    int direct = all.Sum(p => all.Count(q => q != p && p.T.Direct(q.T.SelfId))); Say(all.All(p => all.All(q => q == p || p.T.Direct(q.T.SelfId))) || direct >= 40, $"eight players: {direct / 2} of 28 lines are direct");
}
if (Part(9)) await Real.Test(Say);
Console.WriteLine($"\n{bad} failed"); return bad;
