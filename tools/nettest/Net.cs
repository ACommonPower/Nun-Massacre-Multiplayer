using NunMP.Net;

public class World
{
    public double Now = 100; public Random R; public double Lag = 0.03, Jitter = 0.01, Loss = 0, Twice = 0;
    readonly PriorityQueue<(Ep from, Ep to, byte[] d, Action<Ep, Ep, byte[]> go), double> air = new();
    public readonly Dictionary<uint, Action<Ep, Ep, byte[]>> Public = new();
    public static readonly Ep[] Mirrors = { new Ep(0x08080808, 19302), new Ep(0x01010101, 3478) };
    public bool MirrorsUp = true; public long Packets;
    uint nextIp = 0x50000001;
    public World(int seed)
    {
        R = new Random(seed);
        foreach (var m in Mirrors) Public[m.Ip] = (from, to, d) =>
        {
            if (!MirrorsUp || d.Length != 20) return;
            var a = new byte[32]; Array.Copy(d, a, 20); a[0] = 1; a[1] = 1; a[3] = 12; a[21] = 0x20; a[23] = 8; a[25] = 1;
            int p = from.Port ^ 0x2112; uint ip = from.Ip ^ 0x2112A442; a[26] = (byte)(p >> 8); a[27] = (byte)p; for (int i = 0; i < 4; i++) a[28 + i] = (byte)(ip >> 24 - i * 8);
            Internet(to, from, a);
        };
    }
    public uint NewIp() => nextIp++;
    public void Fly(Ep from, Ep to, byte[] d, double lag, Action<Ep, Ep, byte[]> go)
    {
        Packets++;
        if (R.NextDouble() < Loss) return;
        for (int i = R.NextDouble() < Twice ? 2 : 1; i > 0; i--) air.Enqueue((from, to, (byte[])d.Clone(), go), Now + lag + R.NextDouble() * Jitter);
    }
    public void Internet(Ep from, Ep to, byte[] d) { if (to.Private) return; Fly(from, to, d, Lag, (f, t, b) => { if (Public.TryGetValue(t.Ip, out var g)) g(f, t, b); }); }
    public void Step(double dt) { var end = Now + dt; while (air.TryPeek(out _, out var at) && at <= end) { var x = air.Dequeue(); Now = Math.Max(Now, at); x.go(x.from, x.to, x.d); } Now = end; }
}

public enum Nat { Open, FullCone, AddressLocked, PortLocked, Moody }

public class Home
{
    readonly World w; public Nat Kind; public bool Door, Hairpin; public uint Ip; public readonly Dictionary<uint, SimWire> Lan = new();
    readonly Dictionary<(Ep, Ep), ushort> outMap = new(); readonly Dictionary<ushort, Ep> inMap = new(); readonly Dictionary<ushort, Dictionary<Ep, double>> talked = new(); ushort next = 40000; public double Memory = 60;
    readonly HashSet<ushort> doors = new(); readonly Dictionary<ushort, double> used = new();
    public Home(World w, Nat kind, bool door = false, bool hairpin = false) { this.w = w; Kind = kind; Door = door; Hairpin = hairpin; Ip = w.NewIp(); w.Public[Ip] = In; }
    public void NewAddress() { w.Public.Remove(Ip); Ip = w.NewIp(); w.Public[Ip] = In; outMap.Clear(); inMap.Clear(); talked.Clear(); used.Clear(); }
    public void Out(Ep from, Ep to, byte[] d)
    {
        if (to.Ip == 0xFFFFFFFF || (to.Ip & 0xFFFFFF00) == 0xC0A80000)
        {
            foreach (var x in Lan.Values) if (to.Ip == x.Ip || (to.Ip & 0xFF) == 0xFF) w.Fly(from, to, d, 0.001, (f, t, b) => { if (t.Port == x.Port) x.Arrive(f, b); });
            return;
        }
        if (to.Private || Kind == Nat.Open && to.Ip == Ip) return;
        var key = (from, Kind == Nat.Moody ? to : default);
        if (!outMap.TryGetValue(key, out var p) || w.Now - used[p] > Memory && !doors.Contains(p))
        {
            p = Kind == Nat.Open ? from.Port : (ushort)(next += (ushort)w.R.Next(1, 40)); outMap[key] = p; inMap[p] = from; talked[p] = new();
        }
        used[p] = w.Now; talked[p][to] = w.Now;
        if (to.Ip == Ip) { if (Hairpin) In(new Ep(Ip, p), to, d); return; }
        w.Internet(new Ep(Ip, p), to, d);
    }
    void In(Ep from, Ep to, byte[] d)
    {
        if (!inMap.TryGetValue(to.Port, out var me)) return;
        var t = talked[to.Port]; bool Fresh(double at) => w.Now - at < Memory;
        bool ok = Kind <= Nat.FullCone || doors.Contains(to.Port) || t.Any(x => Fresh(x.Value) && x.Key.Ip == from.Ip && (Kind == Nat.AddressLocked || x.Key.Port == from.Port));
        if (!ok || !Lan.TryGetValue(me.Ip, out var x2) || x2.Port != me.Port) return;
        used[to.Port] = w.Now;
        if (doors.Contains(to.Port)) { outMap[(me, Kind == Nat.Moody ? from : default)] = to.Port; t[from] = w.Now; }
        x2.Arrive(from, d);
    }
    public Ep Open(Ep inside) { if (!Door) return default; ushort p = inside.Port; while (inMap.ContainsKey(p)) p += 1000; inMap[p] = inside; talked[p] = new(); used[p] = w.Now; doors.Add(p); return new Ep(Ip, p); }
}

public class SimWire : IWire
{
    readonly World w; public readonly Home Home; public readonly uint Ip; readonly Queue<(Ep, byte[])> q = new(); public bool Closed, Dead;
    public SimWire(World w, Home h) { this.w = w; Home = h; Ip = 0xC0A80002 + (uint)h.Lan.Count; h.Lan[Ip] = this; }
    public int Port => DirectTransport.FirstPort;
    public void Arrive(Ep from, byte[] d) { if (!Closed) q.Enqueue((from, d)); }
    public void Send(Ep to, byte[] b) { if (!Closed && !Dead) Home.Out(new Ep(Ip, Port), to, b); }
    public bool Receive(out Ep from, out byte[] b) { from = default; b = null; if (q.Count == 0) return false; (from, b) = q.Dequeue(); return true; }
    public List<uint> Locals => new() { Ip };
    public Task<Ep[]> Mirrors() => Task.FromResult(World.Mirrors);
    public Task<Ep> OpenDoor(uint ip) => Task.FromResult(Home.Open(new Ep(Ip, Port)));
    public void Close() => Closed = true;
}

public class Player
{
    public DirectTransport T; public SimWire W; public readonly List<(ulong from, byte[] d)> Got = new(); public bool Frozen;
    public Player(World w, Home h, string code = null) { W = new SimWire(w, h); T = new DirectTransport(W, () => w.Now, _ => { }, code); T.Prepare(); }
    public void Poll() { if (!Frozen) T.Poll((f, d, n) => Got.Add((f, d))); }
}
