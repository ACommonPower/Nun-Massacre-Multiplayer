using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace NunMP.Net
{
    public class Lock
    {
        public const int Extra = 24;
        readonly ICryptoTransform aes; readonly HMACSHA256 mac;
        readonly byte[] block = new byte[16], stream = new byte[16];

        public Lock(ulong key)
        {
            using (var kdf = new Rfc2898DeriveBytes(BitConverter.GetBytes(key), System.Text.Encoding.ASCII.GetBytes("NunMassacreMultiplayer direct 1"), 20000))
            {
                var a = new AesManaged { Mode = CipherMode.ECB, Padding = PaddingMode.None, Key = kdf.GetBytes(16) };
                aes = a.CreateEncryptor(); mac = new HMACSHA256(kdf.GetBytes(32));
            }
        }

        void Crypt(byte[] head, byte[] from, int fromAt, byte[] to, int toAt, int len)
        {
            Buffer.BlockCopy(head, 0, block, 0, 14);
            for (int i = 0; i < len; i++)
            {
                if ((i & 15) == 0) { block[14] = (byte)(i >> 4); block[15] = (byte)(i >> 12); aes.TransformBlock(block, 0, 16, stream, 0); }
                to[toAt + i] = (byte)(from[fromAt + i] ^ stream[i & 15]);
            }
        }

        public byte[] Seal(ulong sender, ulong number, byte[] plain, int len)
        {
            var w = new byte[len + Extra];
            for (int i = 0; i < 8; i++) { w[i] = (byte)(sender >> i * 8); w[8 + i] = (byte)(number >> i * 8); }
            Crypt(w, plain, 0, w, 16, len);
            Buffer.BlockCopy(mac.ComputeHash(w, 0, len + 16), 0, w, len + 16, 8);
            return w;
        }

        public byte[] Open(byte[] w, int at, int len, out ulong sender, out ulong number)
        {
            sender = number = 0;
            if (len <= Extra) return null;
            var h = mac.ComputeHash(w, at, len - 8); int bad = 0;
            for (int i = 0; i < 8; i++) bad |= h[i] ^ w[at + len - 8 + i];
            if (bad != 0) return null;
            for (int i = 0; i < 8; i++) { sender |= (ulong)w[at + i] << i * 8; number |= (ulong)w[at + 8 + i] << i * 8; }
            var head = new byte[16]; Buffer.BlockCopy(w, at, head, 0, 16);
            var p = new byte[len - Extra];
            Crypt(head, w, at + 16, p, 0, p.Length);
            return p;
        }
    }

    public interface IWire
    {
        int Port { get; }
        void Send(Ep to, byte[] b);
        bool Receive(out Ep from, out byte[] b);
        List<uint> Locals { get; }
        Task<Ep[]> Mirrors();
        Task<Ep> OpenDoor(uint publicIp);
        void Close();
    }

    public class DirectTransport : Transport
    {
        enum T : byte { Ping = 1, Pong, Loose, Sure, Got, Pass, Who, Gone }
        public const int FirstPort = 27963, Ports = 6;
        const int Piece = 1100, Window = 64;
        const double Alive = 6, Forgotten = 90, Broken = 120;

        class Way { public Ep ep; public double since, heard = -999, answered = -999, next, rtt = -1; }
        class Part { public uint seq; public byte[] d; public double sent = -1; public int tries; public bool twice; }
        class Other
        {
            public ulong id; public bool gone; public double bad;
            public readonly List<Way> ways = new List<Way>(); public Way best;
            public double heard = -999, named = -999;
            public readonly HashSet<ulong> near = new HashSet<ulong>();
            public ulong top; public readonly ulong[] seen = new ulong[16];
            public uint outRun = 1, outNext, inRun, inNext; public readonly List<Part> unsent = new List<Part>();
            public readonly Dictionary<uint, byte[]> early = new Dictionary<uint, byte[]>(); public MemoryStream whole; public bool confirm;
        }
        class Seed { public Ep ep; public double next, every, until; }

        readonly IWire wire; readonly Func<double> clock; readonly Action<string> log;
        readonly Dictionary<ulong, Other> others = new Dictionary<ulong, Other>();
        readonly List<Seed> seeds = new List<Seed>();
        readonly List<KeyValuePair<ulong, byte[]>> inbox = new List<KeyValuePair<ulong, byte[]>>();
        readonly Task<Lock> making; Lock seal;
        readonly ulong key; readonly bool host; readonly Ep target;
        ulong number; double now, last, began, nextWho, nextMirror, mirrorSince; bool closed;
        Task<Ep[]> mirrors; Task<Ep> door; double doorAt; Ep myDoor, hostAt, shown; bool doorDone;
        Ep mine; readonly Dictionary<Ep, Ep> reflections = new Dictionary<Ep, Ep>(); readonly byte[] ticket = new byte[12];
        public static long Sent, Received, Passed, Repeats;

        public DirectTransport(IWire wire, Func<double> clock, Action<string> log, string code = null)
        {
            this.wire = wire; this.clock = clock; this.log = log;
            var r = new byte[32]; using (var g = new RNGCryptoServiceProvider()) g.GetBytes(r);
            SelfId = BitConverter.ToUInt64(r, 0) | 0x80;
            Buffer.BlockCopy(r, 16, ticket, 0, 12);
            host = code == null;
            if (host) { key = BitConverter.ToUInt64(r, 8) & Codes.KeyMask; HostId = SelfId; }
            else if (!Codes.TryLobby(code, out target, out key)) throw new ArgumentException("not a lobby code");
            now = last = began = mirrorSince = clock();
            var k = key; making = Task.Run(() => new Lock(k));
            mirrors = wire.Mirrors();
            if (host) return;
            double wait = 10 * 60;
            Seek(target, 0.4, wait);
            for (int i = 0; i < Ports; i++)
            {
                Seek(new Ep(0x7F000001, FirstPort + i), 1, 10);
                Seek(new Ep(0xFFFFFFFF, FirstPort + i), 1, 10);
                foreach (var ip in wire.Locals) if (new Ep(ip, 1).Private && ip >> 24 != 127) Seek(new Ep(ip | 0xFF, FirstPort + i), 1, 10);
            }
        }
        void Seek(Ep ep, double every, double secs) { seeds.RemoveAll(s => s.ep.Equals(ep)); seeds.Add(new Seed { ep = ep, every = every, until = now + secs }); }

        public void Prepare() => making.Wait();
        public override string Describe => $"direct connection, port {wire.Port}";
        public bool Searching => !closed && HostId == 0;
        public double SearchTime => clock() - began;

        public override string Code
        {
            get
            {
                if (HostId != SelfId) return !hostAt.None ? Codes.MakeLobby(hostAt, key) : !target.None ? Codes.MakeLobby(target, key) : null;
                bool settled = doorDone && !mine.None || now - mirrorSince > 8;
                if (!settled && shown.None) return null;
                var best = !myDoor.None && (mine.None || mine.Ip == myDoor.Ip) ? myDoor : !mine.None ? mine : new Ep(wire.Locals.FirstOrDefault(i => i >> 24 != 127), wire.Port);
                if (best.None) best = new Ep(0x7F000001, wire.Port);
                shown = best;
                return Codes.MakeLobby(best, key);
            }
        }
        public string AnswerCode => Searching && !mine.None && SearchTime > 5 ? Codes.MakeAnswer(mine, key) : null;
        public bool IsAnswer(string s) => Codes.TryAnswer(s, key, out _);
        public bool Invite(string answer)
        {
            if (!Codes.TryAnswer(answer, key, out var ep)) return false;
            log("trying to reach a friend with their code"); Seek(ep, 0.25, 180);
            return true;
        }

        static byte[] Body(T t, Action<BinaryWriter> fill) { var ms = new MemoryStream(); var w = new BinaryWriter(ms); w.Write((byte)t); fill(w); return ms.ToArray(); }
        void Put(Ep to, byte[] plain) { Sent++; wire.Send(to, seal.Seal(SelfId, ++number, plain, plain.Length)); }
        bool Works(Way w) => w != null && now - w.answered < Alive;

        bool Route(Other o, byte[] plain)
        {
            if (Works(o.best)) { Put(o.best.ep, plain); return true; }
            Other via = null;
            foreach (var x in others.Values)
                if (x != o && !x.gone && Works(x.best) && x.near.Contains(o.id) && (via == null || x.id == HostId || via.id != HostId && x.best.rtt < via.best.rtt)) via = x;
            if (via != null) { Put(via.best.ep, Pass(o.id, seal.Seal(SelfId, ++number, plain, plain.Length))); return true; }
            if (o.best == null) return false;
            Put(o.best.ep, plain); return true;
        }
        static byte[] Pass(ulong to, byte[] inner) => Body(T.Pass, w => { w.Write(to); w.Write(inner); });

        Other Get(ulong id) { if (!others.TryGetValue(id, out var o)) others[id] = o = new Other { id = id }; return o; }

        public override void Send(ulong to, byte[] b, int len, bool reliable)
        {
            if (closed || to == 0 || to == SelfId || seal == null) return;
            var o = Get(to); if (o.gone) return;
            if (!reliable && len <= Piece) { var p = new byte[len + 1]; p[0] = (byte)T.Loose; Buffer.BlockCopy(b, 0, p, 1, len); Route(o, p); return; }
            if (o.unsent.Count > 8192) { log("send queue overflow"); Break(o); }
            for (int at = 0; at < len; at += Piece)
            {
                int n = Math.Min(Piece, len - at); var d = new byte[n + 10];
                d[0] = (byte)T.Sure; Put32(d, 1, o.outRun); Put32(d, 5, o.outNext); d[9] = (byte)(at + n >= len ? 1 : 0);
                Buffer.BlockCopy(b, at, d, 10, n);
                o.unsent.Add(new Part { seq = o.outNext++, d = d });
            }
            Push(o);
        }
        static void Put32(byte[] d, int at, uint v) { for (int i = 0; i < 4; i++) d[at + i] = (byte)(v >> i * 8); }
        void Break(Other o) { o.unsent.Clear(); o.outRun++; o.outNext = 0; }

        void Push(Other o)
        {
            double rtt = Works(o.best) && o.best.rtt >= 0 ? o.best.rtt : 0.15, again = Math.Min(1, rtt * 1.5 + 0.08);
            for (int i = 0; i < o.unsent.Count && i < Window; i++)
            {
                var p = o.unsent[i];
                if (o.bad > 0.06 && p.tries == 1 && !p.twice && p.d.Length < 500 && now - p.sent > 0.04) { p.twice = true; if (!Route(o, p.d)) return; }
                if (p.sent >= 0 && now - p.sent < Math.Min(1.5, again * (1 << Math.Min(p.tries - 1, 4)))) continue;
                if (!Route(o, p.d)) return;
                if (p.tries++ > 0) Repeats++;
                p.sent = now;
            }
        }

        public override void Poll(Action<ulong, byte[], int> onMsg)
        {
            if (closed) return;
            now = clock();
            if (seal == null)
            {
                if (making.IsFaulted) throw making.Exception;
                if (!making.IsCompleted) return;
                seal = making.Result;
            }
            var gap = now - last; last = now;
            if (gap > 0.5)
                foreach (var o in others.Values) { o.heard += gap; o.named += gap; foreach (var w in o.ways) { w.heard += gap; w.answered += gap; } }

            for (int i = 0; i < 4000 && wire.Receive(out var from, out var d); i++)
            {
                try { if (!Mirror(from, d)) Take(from, d, 0, d.Length, true); }
                catch (Exception e) { log("bad packet: " + e.Message); }
            }
            Tick();
            if (inbox.Count == 0) return;
            var got = inbox.ToArray(); inbox.Clear();
            foreach (var m in got) if (!closed) onMsg(m.Key, m.Value, m.Value.Length);
        }

        static bool Fresh(Other o, ulong n)
        {
            int size = o.seen.Length * 64;
            if (n > o.top)
            {
                if (n - o.top >= (ulong)size) Array.Clear(o.seen, 0, o.seen.Length);
                else for (ulong k = o.top + 1; k <= n; k++) o.seen[k / 64 % 16] &= ~(1UL << (int)(k & 63));
                o.top = n;
            }
            else if (o.top - n >= (ulong)size) return false;
            ulong bit = 1UL << (int)(n & 63); int at = (int)(n / 64 % 16);
            if ((o.seen[at] & bit) != 0) return false;
            o.seen[at] |= bit; return true;
        }

        void Take(Ep from, byte[] d, int at, int len, bool straight)
        {
            var p = seal.Open(d, at, len, out var id, out var n);
            if (p == null || id == SelfId || p.Length < 1) return;
            var o = Get(id);
            if (o.gone || !Fresh(o, n)) return;
            Received++; o.heard = now;
            Way way = null;
            if (straight)
            {
                way = o.ways.FirstOrDefault(w => w.ep.Equals(from)) ?? Add(o, from);
                if (way != null) way.heard = now;
            }
            var r = new BinaryReader(new MemoryStream(p, 1, p.Length - 1));
            switch ((T)p[0])
            {
                case T.Ping:
                    {
                        if (!straight) return;
                        ulong to = r.ReadUInt64(); if (to != 0 && to != SelfId) return;
                        uint t = r.ReadUInt32(); ulong h = r.ReadUInt64();
                        FoundHost(h, o);
                        Put(from, Body(T.Pong, w => { w.Write(t); w.Write(HostId); w.Write(from.Ip); w.Write(from.Port); }));
                        return;
                    }
                case T.Pong:
                    {
                        if (!straight || way == null) return;
                        double rtt = Math.Max(0.0005, (uint)(Ms() - r.ReadUInt32()) / 1000.0); if (rtt > 30) return;
                        bool first = way.answered < 0;
                        way.answered = now; way.rtt = way.rtt < 0 ? rtt : way.rtt * 0.8 + rtt * 0.2;
                        if (first) { log($"line to {id % 10000:0000}: {(from.Private ? "same network" : "internet")}, {rtt * 1000:0} ms"); nextWho = 0; }
                        Choose(o); FoundHost(r.ReadUInt64(), o);
                        var me = new Ep(r.ReadUInt32(), r.ReadUInt16());
                        if (mine.None && !me.Private && !from.Private) mine = me;
                        return;
                    }
                case T.Loose: { var b = new byte[p.Length - 1]; Buffer.BlockCopy(p, 1, b, 0, b.Length); Deliver(id, b); return; }
                case T.Sure:
                    {
                        uint run = r.ReadUInt32(), seq = r.ReadUInt32();
                        if (run < o.inRun) return;
                        if (run > o.inRun) { o.inRun = run; o.inNext = 0; o.early.Clear(); o.whole = null; }
                        o.confirm = true;
                        if (seq < o.inNext || seq >= o.inNext + 1024) return;
                        o.early[seq] = p;
                        while (o.early.TryGetValue(o.inNext, out var x))
                        {
                            o.early.Remove(o.inNext++);
                            if (o.whole == null) o.whole = new MemoryStream();
                            o.whole.Write(x, 10, x.Length - 10);
                            if (o.whole.Length > 8 << 20) { o.whole = null; throw new Exception("message too long"); }
                            if (x[9] == 1) { Deliver(id, o.whole.ToArray()); o.whole = null; }
                        }
                        return;
                    }
                case T.Got:
                    {
                        if (r.ReadUInt32() != o.outRun) return;
                        uint next = r.ReadUInt32(); ulong more = r.ReadUInt64();
                        bool Has(uint s) => s < next || s > next && s - next - 1 < 64 && (more >> (int)(s - next - 1) & 1) != 0;
                        uint high = 0; foreach (var x in o.unsent) if (Has(x.seq)) high = x.seq;
                        foreach (var x in o.unsent) if (Has(x.seq)) o.bad += ((x.tries > 1 ? 1 : 0) - o.bad) * 0.05;
                        o.unsent.RemoveAll(x => Has(x.seq));
                        double fast = (Works(o.best) && o.best.rtt >= 0 ? o.best.rtt : 0.15) * 1.1 + 0.02;
                        foreach (var x in o.unsent) if (x.seq < high && x.sent >= 0 && now - x.sent > fast && x.tries < 3) x.sent = -1;
                        Push(o); return;
                    }
                case T.Pass:
                    {
                        if (!straight) return;
                        ulong to = r.ReadUInt64();
                        if (to == SelfId) { Take(from, p, 9, p.Length - 9, false); return; }
                        if (others.TryGetValue(to, out var dst) && !dst.gone && Works(dst.best)) { Put(dst.best.ep, p); Passed++; }
                        return;
                    }
                case T.Who:
                    {
                        ulong h = r.ReadUInt64(); var at0 = new Ep(r.ReadUInt32(), r.ReadUInt16());
                        FoundHost(h, o); if (id == HostId && !at0.None) hostAt = at0;
                        o.near.Clear();
                        for (int c = r.ReadByte(); c > 0; c--)
                        {
                            ulong who = r.ReadUInt64(); bool direct = r.ReadBoolean(); var eps = new List<Ep>();
                            for (int k = r.ReadByte(); k > 0; k--) eps.Add(new Ep(r.ReadUInt32(), r.ReadUInt16()));
                            if (direct && who != id) o.near.Add(who);
                            if (who == SelfId || others.Count > 64) continue;
                            var x = Get(who); if (x.gone) continue;
                            x.named = now;
                            foreach (var ep in eps) if (ep.Sane && ep.Ip >> 24 != 127) Add(x, ep);
                        }
                        return;
                    }
                case T.Gone: o.gone = true; o.ways.Clear(); o.best = null; Break(o); o.early.Clear(); return;
            }
        }
        void Deliver(ulong id, byte[] b) => inbox.Add(new KeyValuePair<ulong, byte[]>(id, b));

        Way Add(Other o, Ep ep)
        {
            var w = o.ways.FirstOrDefault(x => x.ep.Equals(ep));
            if (w != null) return w;
            if (o.ways.Count >= 16) { var old = o.ways.Where(x => x != o.best && !Works(x)).OrderBy(x => x.heard).FirstOrDefault(); if (old == null) return null; o.ways.Remove(old); }
            o.ways.Add(w = new Way { ep = ep, since = now });
            return w;
        }

        void FoundHost(ulong h, Other by)
        {
            if (h == 0 || HostId != 0) return;
            HostId = h; seeds.Clear();
            if (h != by.id) { by.near.Add(h); var o = Get(h); o.named = now; if (!target.None) Add(o, target); }
            log($"found the host after {SearchTime:0.0} s");
        }

        void Choose(Other o)
        {
            Way b = null;
            foreach (var w in o.ways) if (Works(w) && (b == null || w.rtt < b.rtt)) b = w;
            if (b != null && (!Works(o.best) || b.rtt < o.best.rtt * 0.7 - 0.002)) o.best = b;
        }

        uint Ms() => (uint)(long)(now * 1000);
        void Ping(Ep ep, ulong to) => Put(ep, Body(T.Ping, w => { w.Write(to); w.Write(Ms()); w.Write(HostId); }));

        void Tick()
        {
            Mirrors();
            for (int i = 0; i < seeds.Count; i++)
            {
                var s = seeds[i];
                if (now > s.until || others.Values.Any(o => o.ways.Any(w => w.ep.Equals(s.ep) && Works(w)))) { seeds.RemoveAt(i--); continue; }
                if (now >= s.next) { s.next = now + s.every; Ping(s.ep, 0); }
            }
            foreach (var o in others.Values)
            {
                if (o.gone) continue;
                double quiet = now - Math.Max(o.heard, o.named);
                if (quiet > Broken && (o.unsent.Count > 0 || o.outNext > 0)) Break(o);
                if (quiet > Forgotten) { o.ways.Clear(); o.best = null; o.near.Clear(); continue; }
                foreach (var w in o.ways)
                    if (now >= w.next) { w.next = now + (Works(w) ? 1 : now - w.since < 15 ? 0.3 : 3); Ping(w.ep, o.id); }
                if (!Works(o.best)) Choose(o);
                if (o.confirm)
                {
                    o.confirm = false; ulong more = 0;
                    foreach (var s in o.early.Keys) if (s > o.inNext && s - o.inNext - 1 < 64) more |= 1UL << (int)(s - o.inNext - 1);
                    var (run, next) = (o.inRun, o.inNext);
                    Route(o, Body(T.Got, w => { w.Write(run); w.Write(next); w.Write(more); }));
                }
                Push(o);
            }
            if (now >= nextWho)
            {
                nextWho = now + 2;
                var live = others.Values.Where(o => !o.gone && now - o.heard < 10).ToList();
                var at = HostId == SelfId ? shown : hostAt;
                if (live.Count > 0)
                {
                    var self = wire.Locals.Where(i => i >> 24 != 127).Take(4).Select(i => new Ep(i, wire.Port)).Concat(new[] { mine, myDoor }).Where(e => !e.None).Distinct().ToList();
                    var p = Body(T.Who, w =>
                    {
                        void Line(ulong id, bool direct, List<Ep> eps) { w.Write(id); w.Write(direct); w.Write((byte)eps.Count); foreach (var e in eps) { w.Write(e.Ip); w.Write(e.Port); } }
                        w.Write(HostId); w.Write(at.Ip); w.Write(at.Port); w.Write((byte)(1 + Math.Min(live.Count, 10)));
                        Line(SelfId, true, self);
                        foreach (var o in live.Take(10)) Line(o.id, Works(o.best), o.ways.Where(Works).Take(4).Select(x => x.ep).ToList());
                    });
                    foreach (var o in live) Route(o, p);
                }
            }
        }

        void Mirrors()
        {
            if (mirrors != null && mirrors.IsCompleted && now >= nextMirror)
            {
                var all = mirrors.Status == TaskStatus.RanToCompletion ? mirrors.Result : new Ep[0];
                bool known = reflections.Count > 0;
                nextMirror = now + (known ? 20 : now - mirrorSince < 10 ? 0.5 : 10);
                foreach (var m in all)
                {
                    var q = new byte[20]; q[1] = 1; q[4] = 0x21; q[5] = 0x12; q[6] = 0xA4; q[7] = 0x42; Buffer.BlockCopy(ticket, 0, q, 8, 12);
                    wire.Send(m, q);
                }
                if (all.Length == 0 && now - mirrorSince > 10) { mirrors = wire.Mirrors(); mirrorSince = now; }
            }
            if (door == null && now >= doorAt && (HostId == SelfId || Searching && SearchTime > 3) && (!mine.None || now - mirrorSince > 2)) door = wire.OpenDoor(mine.Ip);
            if (door != null && !doorDone && door.IsCompleted)
            {
                doorDone = true; myDoor = door.Status == TaskStatus.RanToCompletion ? door.Result : default;
                log(myDoor.None ? "the router doesn't open a port by itself" : "the router opened a port");
                nextWho = 0;
            }
        }

        bool Mirror(Ep from, byte[] d)
        {
            if (d.Length < 20 || d[0] != 1 || d[1] != 1 || d[4] != 0x21 || d[5] != 0x12 || d[6] != 0xA4 || d[7] != 0x42) return false;
            for (int i = 0; i < 12; i++) if (d[8 + i] != ticket[i]) return true;
            for (int at = 20; at + 4 <= d.Length;)
            {
                int type = d[at] << 8 | d[at + 1], len = d[at + 2] << 8 | d[at + 3];
                if ((type == 0x20 || type == 1) && len >= 8 && at + 12 <= d.Length && d[at + 5] == 1)
                {
                    int port = d[at + 6] << 8 | d[at + 7]; uint ip = (uint)(d[at + 8] << 24 | d[at + 9] << 16 | d[at + 10] << 8 | d[at + 11]);
                    if (type == 0x20) { port ^= 0x2112; ip ^= 0x2112A442; }
                    var me = new Ep(ip, port); bool first = reflections.Count == 0 || reflections.Count == 1 && reflections.ContainsKey(from);
                    if (!me.Sane) return true;
                    reflections[from] = me;
                    if (first || mine.None) mine = me; else if (!reflections.Values.Any(x => x.Equals(mine))) mine = me;
                    return true;
                }
                at += 4 + (len + 3 & ~3);
            }
            return true;
        }
        public bool Moody => reflections.Values.Distinct().Count() > 1;

        public override void Shutdown()
        {
            if (closed) return;
            now = clock();
            if (seal != null)
                for (int round = 0; round < 3; round++)
                {
                    if (round > 0) System.Threading.Thread.Sleep(30);
                    foreach (var o in others.Values.Where(o => !o.gone && now - o.heard < Forgotten))
                    {
                        foreach (var p in o.unsent.Take(Window)) Route(o, p.d);
                        if (round == 2) Route(o, new[] { (byte)T.Gone });
                    }
                }
            closed = true; wire.Close();
        }

        public string Debug
        {
            get
            {
                string Line(Other o) => $"{o.id % 10000:0000}{(o.id == HostId ? "*" : "")} {(o.gone ? "gone" : Works(o.best) ? $"{o.best.ep.Address}:{o.best.ep.Port} {o.best.rtt * 1000:0}ms" : others.Values.Any(x => Works(x.best) && x.near.Contains(o.id)) ? "passed on" : "no way")} waiting={o.unsent.Count}";
                return $"me={SelfId % 10000:0000} host={HostId % 10000:0000} code={Codes.Pretty(Code)} answer={Codes.Pretty(AnswerCode)} door={(doorDone ? myDoor.None ? "no" : "open" : "-")} moody={Moody} sent={Sent} got={Received} passed={Passed} repeats={Repeats} | " + string.Join(" | ", others.Values.Select(Line));
            }
        }
        public bool Direct(ulong id) => others.TryGetValue(id, out var o) && Works(o.best);
    }
}
