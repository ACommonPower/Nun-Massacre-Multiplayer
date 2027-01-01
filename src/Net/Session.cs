using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace NunMP.Net
{
    public enum Msg : byte
    {
        Hello = 1, Welcome, Reject, Roster, Ping, Start, Bye, Pref,
        Player = 10, Nun, Event, Voice, Door,
        Pong = 20, ToMenu, LeftGame, Rejoin, NewHost, Probe, Look, Log, Name, Has, Dropped,
    }

    public class Peer
    {
        public ulong Id, Who;
        public byte Slot;
        public string Name;
        public float LastHeard;
        public bool Playing;
        public byte Look = 255;
        public int Order;
        public int Nonce;
        public int Ping = -1;
        public byte Hears, Has; public float HearsAt = -99;
    }

    public static class Session
    {
        public const string Version = "0.9.6";
        public const int MaxPlayers = 8;
        const float Timeout = 25f, LoadingTimeout = 60f, ConnectTimeout = 25f, HostTimeout = 8f, AloneTimeout = 20f, ClaimStep = 4f;

        public static Transport T;
        public static byte MySlot, HostSlot;
        static int epoch, joinCount, nonce;
        static float heardByOthers = -999, othersAt = -999, asleep = -999, nextProbe;
        public static bool Connected;
        public static string Status = "offline";
        public static string Mode = "coop";
        public static readonly Dictionary<byte, Peer> Peers = new Dictionary<byte, Peer>();
        public static bool Active => T != null;
        public static bool IsHost => T != null && T.IsHost;
        public static bool GameStarted;
        public static bool HostPlaying;
        public static float StartedAt = -999;

        public static Action<byte> PeerLeft;
        public static Action HostChanged;
        public static Action<string> Ended;

        static readonly Dictionary<Msg, List<Action<byte, BinaryReader>>> handlers = new Dictionary<Msg, List<Action<byte, BinaryReader>>>();
        static float nextPing, nextHello, connectUntil;
        static string myName = "player";
        static ulong who;
        public static ulong Who
        {
            get
            {
                if (T is SteamTransport) return T.SelfId;
                if (who != 0 || ulong.TryParse(PlayerPrefs.GetString("nunmp_who"), out who) && who != 0) return who;
                who = BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0) | 1;
                PlayerPrefs.SetString("nunmp_who", who.ToString()); PlayerPrefs.Save();
                return who;
            }
        }

        public static string GameHash => Platform.GameBuild;

        public static void On(Msg m, Action<byte, BinaryReader> h)
        {
            if (!handlers.TryGetValue(m, out var l)) handlers[m] = l = new List<Action<byte, BinaryReader>>();
            l.Add(h);
        }

        public static void StartHost(Transport t, string name)
        {
            Stop();
            T = t; myName = Clean(name); MySlot = HostSlot = 0; Connected = true; epoch = 0; joinCount = 1; Sync.Scenarios.Enter();
            Peers[0] = new Peer { Has = Sync.Scenarios.Mine, Look = Sync.Characters.Mine, Id = t.SelfId, Who = Who, Slot = 0, Name = myName, LastHeard = Time.unscaledTime, Ping = 0 };
            Status = "hosting";
            Plugin.Log.LogInfo("hosting via " + t.Describe);
        }

        public static void StartClient(Transport t, string name)
        {
            Stop();
            T = t; myName = Clean(name); Connected = false; epoch = 0; nonce = Guid.NewGuid().GetHashCode() | 1; Sync.Scenarios.Enter();
            Status = "connecting...";
            connectUntil = Time.unscaledTime + ConnectTimeout;
            Plugin.Log.LogInfo("connecting via " + t.Describe);
            SendHello();
        }

        static void SendHello()
        {
            nextHello = Time.unscaledTime + 2f;
            if (T is SteamTransport) T.HostId = SteamLobby.HostId;
            if (T.HostId == 0) { if (T is DirectTransport) nextHello = 0; return; }
            Raw(T.HostId, Msg.Hello, w => { w.Write(Version); w.Write(GameHash); w.Write(myName); w.Write(nonce); w.Write(Sync.Characters.Mine); w.Write(Who); w.Write(Sync.Scenarios.Mine); }, true);
        }

        static string Clean(string s)
        {
            s = new string((s ?? "").Where(c => !char.IsControl(c) && c != '<' && c != '>').ToArray()).Trim();
            return s.Length == 0 ? "Player" : s.Length > MaxName ? s.Substring(0, MaxName).Trim() : s;
        }
        public const int MaxName = 20;
        static bool Same(string a, string b) => string.Equals(new string(a.Where(c => !char.IsWhiteSpace(c)).ToArray()), new string(b.Where(c => !char.IsWhiteSpace(c)).ToArray()), StringComparison.OrdinalIgnoreCase);
        public static bool Taken(string name, byte except) => Peers.Values.Any(p => p.Slot != except && Same(p.Name, name));
        static string Unique(string name, byte slot)
        {
            if (!Taken(name, slot)) return name;
            for (int i = 2; ; i++) { var t = " " + i; var n = (name.Length + t.Length > MaxName ? name.Substring(0, MaxName - t.Length).Trim() : name) + t; if (!Taken(n, slot)) return n; }
        }
        public static void SetName(string name)
        {
            myName = Clean(name);
            if (IsHost) Rename(Peers[MySlot], myName); else if (T != null && Connected) Raw(T.HostId, Msg.Name, w => w.Write(myName), true, MySlot);
        }
        static void Rename(Peer p, string to)
        {
            to = Unique(to, p.Slot); if (to == p.Name) return;
            UI.Hud.Feed($"{p.Name} is now {to}"); p.Name = to; SendRoster();
        }

        public static void Stop()
        {
            if (T != null)
            {
                var t = T;
                try { Broadcast(Msg.Bye, _ => { }, true); } catch (Exception e) { Plugin.Log.LogWarning("bye: " + e.Message); }
                T = null;
                t.Shutdown();
                Sync.Scenarios.Leave();
            }
            lastSeq.Clear(); said.Clear(); direct.Clear(); told = 0; heardByOthers = othersAt = asleep = -999; claim = default;
            Connected = false; Peers.Clear(); Status = "offline"; HostPlaying = false; GameStarted = false;
        }

        static void End(string why)
        {
            Plugin.Log.LogWarning("session ended: " + why);
            var was = GameStarted;
            Stop();
            Status = why;
            Ended?.Invoke(why);
            if (was) Sync.GameFlow.BackToMenu(why);
        }

        public static void Broadcast(Msg m, Action<BinaryWriter> body, bool reliable)
        {
            if (T == null) return;
            if (IsHost)
            {
                int len = 0; byte[] buf = null;
                if (m == Msg.Event) { buf = PackEvent(body, out len); Sync.Events.Record(MySlot, evSeq, Payload(buf, len)); }
                foreach (var p in Peers.Values)
                {
                    if (p.Slot == MySlot) continue;
                    if (buf == null) buf = Pack(m, MySlot, body, out len);
                    T.Send(p.Id, buf, len, reliable);
                }
            }
            else if (Connected && m == Msg.Event)
            {
                var b = PackEvent(body, out var len);
                Sync.Events.Record(MySlot, evSeq, Payload(b, len));
                T.Send(T.HostId, b, len, reliable);
            }
            else if (Connected && (m == Msg.Player || m == Msg.Nun))
            {
                var b = Pack(m, MySlot, body, out var len);
                T.Send(T.HostId, b, len, reliable);
                foreach (var p in Peers.Values) if (p.Slot != MySlot && p.Slot != HostSlot && p.Playing) T.Send(p.Id, b, len, reliable);
            }
            else if (Connected || m == Msg.Bye) Raw(T.HostId, m, body, reliable, MySlot);
        }

        public static void SendTo(Peer p, Msg m, Action<BinaryWriter> body, bool reliable)
        {
            if (T != null && Connected && p.Slot != MySlot) Raw(p.Id, m, body, reliable, MySlot);
        }

        static readonly Dictionary<byte, float> direct = new Dictionary<byte, float>();
        static byte told; static float nextTell; public static bool TestDeaf;
        static byte Hear() { byte b = 0; foreach (var x in direct) if (Time.unscaledTime - x.Value < 0.5f && x.Key < 8) b |= (byte)(1 << x.Key); return b; }
        static void SayPing(float now) { told = Hear(); Broadcast(Msg.Ping, w => { w.Write(now); w.Write(told); }, false); }
        static bool HearsDirectly(Peer o, byte from) => Time.unscaledTime - o.HearsAt < 3f && (o.Hears & (1 << from)) != 0;
        public static long Relayed; public static string Links => IsHost ? $"relayed={Relayed} " + string.Join(" ", Peers.Values.Where(p => p.Slot != MySlot).Select(p => $"s{p.Slot} hears {Convert.ToString(p.Hears, 2)}"))
            : string.Join(" ", Peers.Values.Where(p => p.Slot != MySlot && p.Slot != HostSlot).Select(p => $"s{p.Slot}:{(direct.TryGetValue(p.Slot, out var t) && Time.unscaledTime - t < 0.5f ? "direct" : "via host")}"));

        static int evSeq;
        static readonly Dictionary<byte, int> lastSeq = new Dictionary<byte, int>();
        static readonly List<(float t, byte[] d)> said = new List<(float, byte[])>();
        const int EventHead = 6;
        static byte[] PackEvent(Action<BinaryWriter> body, out int len)
        {
            evSeq++;
            var b = Pack(Msg.Event, MySlot, w => { w.Write(evSeq); body(w); }, out len);
            if (GameStarted && len > EventHead && !Sync.Events.HostOnly(b[EventHead]))
            {
                var c = new byte[len]; Buffer.BlockCopy(b, 0, c, 0, len);
                said.RemoveAll(x => x.t < Time.unscaledTime - 75f);
                said.Add((Time.unscaledTime, c));
            }
            return b;
        }
        static bool Fresh(byte slot, byte[] d, int len, out int seq)
        {
            seq = 0;
            if (len <= EventHead) return false;
            seq = BitConverter.ToInt32(d, 2);
            if (lastSeq.TryGetValue(slot, out var had) && seq <= had) return false;
            lastSeq[slot] = seq;
            return true;
        }
        public static void Seen(byte slot, int seq) { if (!lastSeq.TryGetValue(slot, out var had) || seq > had) lastSeq[slot] = seq; }

        static byte[] Pack(Msg m, byte slot, Action<BinaryWriter> body, out int len)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write((byte)m); w.Write(slot);
            body(w);
            len = (int)ms.Length;
            return ms.GetBuffer();
        }

        static void Raw(ulong to, Msg m, Action<BinaryWriter> body, bool reliable, byte slot = 0)
        {
            var b = Pack(m, slot, body, out var len);
            T.Send(to, b, len, reliable);
        }

        static float hostSeen = -999;
        static float HostLimit => GameStarted && hostSeen < StartedAt && Time.unscaledTime - StartedAt < LoadingTimeout ? LoadingTimeout : HostTimeout;
        static float Limit => GameStarted && Time.unscaledTime - StartedAt < LoadingTimeout ? LoadingTimeout : Timeout;

        public static void Tick()
        {
            if (T == null) return;
            var dt = Time.unscaledDeltaTime;
            if (dt > 0.5f) { foreach (var p in Peers.Values) p.LastHeard += dt; connectUntil += dt; }
            if (dt > HostTimeout) asleep = Time.unscaledTime;

            T.Poll(SafeReceive);
            if (T == null) return;
            var now = Time.unscaledTime;
            if (!IsHost && !Connected)
            {
                if (T is DirectTransport d && d.Searching && d.SearchTime < 600) connectUntil = now + ConnectTimeout;
                if (now > connectUntil) { End("could not reach the host - ask them to host again, then retry"); return; }
                if (now >= nextHello) SendHello();
                return;
            }
            if (now >= nextPing)
            {
                nextPing = now + 1f;
                SayPing(now);
                if (IsHost && Peers.Count > 1) SendRoster(false);
            }
            if (!IsHost && now >= nextTell && Hear() != told) { nextTell = now + 0.1f; SayPing(now); }
            if (IsHost)
            {
                foreach (var p in Peers.Values.Where(p => p.Slot != MySlot && now - p.LastHeard > Limit).ToList()) Drop(p, "lost connection");
            }
            else WatchHost(now);
        }

        static List<Peer> Line() => Peers.Values.Where(p => p.Slot != HostSlot && (!GameStarted && !HostPlaying || p.Playing)).OrderBy(p => p.Order).ToList();

        static bool Alone(float now) => now - othersAt > 4f && !Peers.Keys.Any(s => s != MySlot && s != HostSlot && direct.TryGetValue(s, out var t) && now - t < 4f);
        public static float Quiet => Connected && !IsHost && Peers.TryGetValue(HostSlot, out var h) ? Time.unscaledTime - h.LastHeard : 0;
        public static string HostName => Peers.TryGetValue(HostSlot, out var h) ? h.Name : "the host";

        static void WatchHost(float now)
        {
            if (!Peers.TryGetValue(HostSlot, out var h)) return;
            float silent = now - h.LastHeard;
            if (silent < 3f) return;
            if (claim.ep > epoch && now - claim.at < 15f && Peers.TryGetValue(claim.slot, out var c) && c.Id == claim.from) { Follow(claim.slot, claim.ep, false); return; }
            if (now >= nextProbe)
            {
                nextProbe = now + 1f;
                foreach (var p in Peers.Values) if (p.Slot != MySlot && p.Slot != HostSlot) Raw(p.Id, Msg.Probe, w => w.Write((byte)0), false, MySlot);
            }
            bool left = T is SteamTransport && SteamLobby.Lobby != CSteamIDNil && !SteamLobby.IsMember(h.Id);
            float limit = left ? 3f : Alone(now) ? Mathf.Max(HostLimit, AloneTimeout) : HostLimit;
            if (silent < limit) return;
            if (now - heardByOthers < 4f) { if (silent > limit + Timeout) End("lost connection to the host"); return; }
            var line = Line(); int me = line.FindIndex(p => p.Slot == MySlot);
            if (me >= 0 && silent > limit + me * ClaimStep) TakeOver(false);
            else if (me < 0 && silent > limit + (line.Count + 1) * ClaimStep) End("lost connection to the host");
        }
        static Steamworks.CSteamID CSteamIDNil => Steamworks.CSteamID.Nil;

        static void TakeOver(bool oldStays)
        {
            byte old = HostSlot; Peers.TryGetValue(old, out var was); byte with = (byte)(Alone(Time.unscaledTime) ? 0 : Peers.Values.Count(p => p.Slot != MySlot && p.Slot != old && (!GameStarted || p.Playing)));
            Plugin.Log.LogInfo($"taking over from {was?.Name} (slot {old}{(oldStays ? ", still in the lobby" : "")})");
            epoch++;
            T.HostId = T.SelfId; HostSlot = MySlot; HostPlaying = GameStarted; Status = "hosting";
            joinCount = Peers.Values.Max(p => p.Order) + 1;
            foreach (var p in Peers.Values) p.LastHeard = Time.unscaledTime;
            Peers[MySlot].Ping = 0;
            if (was != null) Raw(was.Id, Msg.NewHost, w => { w.Write(MySlot); w.Write(epoch); w.Write(oldStays); w.Write(with); }, true, MySlot);
            After(old, oldStays);
            Broadcast(Msg.NewHost, w => { w.Write(MySlot); w.Write(epoch); w.Write(oldStays); w.Write(with); }, true);
            SendRoster();
            Repeat(was);
            SteamLobby.PublishHost();
        }

        static void Follow(byte slot, int ep, bool oldStays)
        {
            byte old = HostSlot; Peers.TryGetValue(old, out var was); var now = Peers[slot];
            Plugin.Log.LogInfo($"{now.Name} is the host now");
            hostSeen = Time.unscaledTime; epoch = ep; T.HostId = now.Id; HostSlot = slot; now.LastHeard = Time.unscaledTime; Status = "connected"; Connected = true;
            After(old, oldStays);
            Repeat(was);
        }

        static void After(byte old, bool oldStays)
        {
            heardByOthers = -999;
            if (Peers.TryGetValue(old, out var was) && old != MySlot)
            {
                UI.Hud.Feed(was.Name + (oldStays ? " went back to the menu" : " left"));
                if (oldStays) was.Playing = false; else Peers.Remove(old);
            }
            UI.Hud.Feed(HostSlot == MySlot ? "You are the host now" : (Peers.TryGetValue(HostSlot, out var h) ? h.Name : "Someone") + " is the host now");
            HostChanged?.Invoke();
            if (old != MySlot) Gone(old);
        }
        static void Gone(byte slot) { PeerLeft?.Invoke(slot); if (!Peers.ContainsKey(slot)) lastSeq.Remove(slot); }

        static void Repeat(Peer was)
        {
            if (!GameStarted) return;
            float since = (was?.LastHeard ?? Time.unscaledTime - 20f) - 3f; int n = 0;
            foreach (var x in said.Where(x => x.t >= since).ToList())
            {
                n++;
                if (!IsHost) T.Send(T.HostId, x.d, x.d.Length, true);
                else foreach (var p in Peers.Values) if (p.Slot != MySlot) T.Send(p.Id, x.d, x.d.Length, true);
            }
            if (n > 0) Plugin.Log.LogInfo($"said my last {n} events again");
        }

        public static bool HandOver()
        {
            var next = IsHost ? Line().FirstOrDefault(p => p.Playing) : null;
            if (next == null) return false;
            Plugin.Log.LogInfo("handing the game over to " + next.Name);
            var b = Pack(Msg.NewHost, MySlot, w => { w.Write(next.Slot); w.Write(epoch + 1); w.Write(true); w.Write(Agreed); }, out var len);
            foreach (var p in Peers.Values) if (p.Slot != MySlot) T.Send(p.Id, b, len, true);
            Peers[MySlot].Playing = false; GameStarted = false; HostPlaying = true;
            epoch++; T.HostId = next.Id; HostSlot = next.Slot; next.LastHeard = Time.unscaledTime; Status = "connected";
            HostChanged?.Invoke();
            SteamLobby.PublishHost();
            return true;
        }

        const byte Agreed = 255; static (ulong from, byte slot, int ep, float at) claim;
        static bool Keep(ulong from, int ep, byte with)
        {
            float now = Time.unscaledTime;
            if (!IsHost || ep <= epoch || with == Agreed || now - asleep < 30f || with > Peers.Values.Count(p => p.Slot != MySlot && p.Id != from && now - p.LastHeard < 5f && (!GameStarted || p.Playing))) return false;
            epoch = ep + 1; Plugin.Log.LogInfo("somebody was cut off and went on alone; calling them back");
            Raw(from, Msg.NewHost, w => { w.Write(MySlot); w.Write(epoch); w.Write(false); w.Write(Agreed); }, true, MySlot);
            SendRoster(); return true;
        }

        static void Back(ulong to, int ep)
        {
            Plugin.Log.LogWarning("the others went on without me; rejoining");
            bool was = GameStarted;
            Connected = false; GameStarted = false; T.HostId = to; Peers.Clear(); lastSeq.Clear(); epoch = ep; nonce = Guid.NewGuid().GetHashCode() | 1;
            Status = "connecting..."; connectUntil = Time.unscaledTime + ConnectTimeout;
            if (was) Sync.GameFlow.BackToMenu("Connection trouble - going back in");
            SendHello();
        }

        static void NewHost(ulong from, BinaryReader r)
        {
            byte slot = r.ReadByte(); int ep = r.ReadInt32(); bool stays = r.ReadBoolean(); byte with = r.ReadByte();
            if (!Connected && !IsHost) return;
            Peers.TryGetValue(slot, out var p);
            bool handed = from == T.HostId && !IsHost && ep > epoch;
            bool claimed = p != null && p.Id == from || IsHost;
            if (!handed && !claimed || Keep(from, ep, with)) return;
            if (!handed && !stays && !IsHost && Quiet < 3f) { claim = (from, slot, ep, Time.unscaledTime); return; }
            if (ep < epoch || ep == epoch && !(IsHost && p != null && p.Order < Peers[MySlot].Order)) return;
            if (handed && slot == MySlot) { TakeOver(stays); return; }
            if (IsHost && ep > epoch || p == null) { Back(from, ep); return; }
            Follow(slot, ep, stays);
        }

        static void SafeReceive(ulong from, byte[] d, int len)
        {
            if (T == null) return;
            try { Receive(from, d, len); }
            catch (Exception e) { Plugin.Log.LogError($"bad packet {(len > 0 ? ((Msg)d[0]).ToString() : "?")} from {from}: {e}"); }
        }

        static void Receive(ulong from, byte[] d, int len)
        {
            if (len < 2) return;
            var m = (Msg)d[0];
            var r = new BinaryReader(new MemoryStream(d, 2, len - 2));
            if (m == Msg.NewHost) { NewHost(from, r); return; }
            if (m == Msg.Probe)
            {
                var q = Peers.Values.FirstOrDefault(x => x.Id == from);
                if (q == null) return;
                if (r.ReadByte() == 0) { byte ans = (byte)(IsHost || Peers.TryGetValue(HostSlot, out var hh) && Time.unscaledTime - hh.LastHeard < 2.5f ? 2 : 1); Raw(from, Msg.Probe, w => w.Write(ans), false, MySlot); }
                else { othersAt = Time.unscaledTime; if (d[2] == 2) heardByOthers = Time.unscaledTime; }
                return;
            }
            if (IsHost)
            {
                if (m == Msg.Hello) { HostHello(from, r); return; }
                var p = Peers.Values.FirstOrDefault(x => x.Id == from);
                if (p == null && m == Msg.Ping) Raw(from, Msg.Dropped, _ => { }, false, MySlot);
                if (p == null || p.Slot == MySlot) return;
                p.LastHeard = Time.unscaledTime;
                switch (m)
                {
                    case Msg.Bye: Drop(p, "left"); return;
                    case Msg.Ping: { var t = r.ReadSingle(); p.Hears = r.ReadByte(); p.HearsAt = Time.unscaledTime; Raw(from, Msg.Pong, w => w.Write(t), false); return; }
                    case Msg.Pong: p.Ping = Rtt(r.ReadSingle(), p.Ping); return;
                    case Msg.LeftGame:
                        if (!p.Playing) return;
                        p.Playing = false;
                        UI.Hud.Feed(p.Name + " went back to the menu");
                        PeerLeft?.Invoke(p.Slot); SendRoster(); return;
                    case Msg.Rejoin:
                        if (GameStarted && Mode != Sync.NunMode.Id && !p.Playing) { p.Playing = true; SendRoster(); Sync.GameFlow.SendLateStart(p); }
                        return;
                }
                int seq = 0;
                if (m == Msg.Event && !Fresh(p.Slot, d, len, out seq)) return;
                if (m == Msg.Player || (m == Msg.Event && !Sync.Events.HostOnly(d[EventHead])))
                {
                    d[1] = p.Slot;
                    foreach (var o in Peers.Values) if (o.Slot != MySlot && o.Slot != p.Slot && (m == Msg.Event || !HearsDirectly(o, p.Slot))) { T.Send(o.Id, d, len, m == Msg.Event); if (m == Msg.Player) Relayed++; }
                }
                else if (m == Msg.Nun)
                {
                    if (p.Slot != Sync.NunSync.Driver) return;
                    d[1] = p.Slot;
                    foreach (var o in Peers.Values) if (o.Slot != MySlot && o.Slot != p.Slot && !HearsDirectly(o, p.Slot)) T.Send(o.Id, d, len, false);
                }
                else if (m == Msg.Door) { d[1] = p.Slot; foreach (var o in Peers.Values) if (o.Slot != MySlot && o.Slot != p.Slot) T.Send(o.Id, d, len, false); }
                else if (m == Msg.Look) { p.Look = r.ReadByte(); SendRoster(); return; }
                else if (m == Msg.Has) { p.Has = r.ReadByte(); SendRoster(); return; }
                else if (m == Msg.Name) { Rename(p, Clean(r.ReadString())); return; }
                else if (m != Msg.Voice && m != Msg.Pref && m != Msg.Event) return;
                if (m == Msg.Event) Sync.Events.Incoming(p.Slot, seq, Payload(d, len)); else Dispatch(m, p.Slot, r);
                return;
            }
            if (from != T.HostId)
            {
                var src = Connected && (m == Msg.Voice || m == Msg.Player || m == Msg.Nun) ? Peers.Values.FirstOrDefault(x => x.Id == from) : null;
                if (src == null || TestDeaf && m != Msg.Voice || m == Msg.Nun && src.Slot != Sync.NunSync.Driver) return;
                if (m == Msg.Player) direct[src.Slot] = Time.unscaledTime;
                Dispatch(m, src.Slot, r);
                return;
            }
            if (Peers.TryGetValue(HostSlot, out var host)) host.LastHeard = Time.unscaledTime;
            if (m == Msg.Player && d[1] == HostSlot) hostSeen = Time.unscaledTime;
            switch (m)
            {
                case Msg.Welcome:
                    MySlot = r.ReadByte(); HostSlot = r.ReadByte(); epoch = r.ReadInt32();
                    if (!Connected) Plugin.Log.LogInfo($"connected as slot {MySlot}");
                    Connected = true; Status = "connected";
                    return;
                case Msg.Reject: End("the host said no: " + r.ReadString()); return;
                case Msg.Roster: ReadRoster(r); return;
                case Msg.Ping: { var t = r.ReadSingle(); Raw(T.HostId, Msg.Pong, w => w.Write(t), false); return; }
                case Msg.Pong: return;
                case Msg.Dropped: if (Connected) Back(from, epoch); return;
                case Msg.ToMenu: HostPlaying = false; if (GameStarted) { var end = r.ReadString(); GameStarted = false; Sync.GameFlow.BackToMenu(end); } return;
                case Msg.Bye:
                    {
                        if (!Connected) { End("the host closed the game"); return; }
                        var first = Line().FirstOrDefault();
                        if (first == null) { End("the host closed the game"); return; }
                        if (first.Slot == MySlot) TakeOver(false);
                        else if (host != null) host.LastHeard = Time.unscaledTime - HostLimit;
                        return;
                    }
            }
            if (!Connected) return;
            if (m == Msg.Event) { if (Fresh(d[1], d, len, out var seq)) Sync.Events.Incoming(d[1], seq, Payload(d, len)); } else Dispatch(m, d[1], r);
        }

        static byte[] Payload(byte[] d, int len) { var p = new byte[len - EventHead]; Buffer.BlockCopy(d, EventHead, p, 0, p.Length); return p; }
        public static void DispatchEvent(byte slot, byte[] payload) => Dispatch(Msg.Event, slot, new BinaryReader(new MemoryStream(payload)));

        static int Rtt(float sent, int old)
        {
            int ms = Mathf.Clamp(Mathf.RoundToInt((Time.unscaledTime - sent) * 1000), 0, 9999);
            return old < 0 ? ms : Mathf.RoundToInt(Mathf.Lerp(old, ms, 0.3f));
        }

        static void ReadRoster(BinaryReader r)
        {
            var old = Peers.Values.ToDictionary(p => p.Slot);
            Peers.Clear();
            int n = r.ReadByte();
            for (int i = 0; i < n; i++)
            {
                var p = new Peer { Slot = r.ReadByte(), Id = r.ReadUInt64(), Who = r.ReadUInt64(), Name = r.ReadString(), Playing = r.ReadBoolean(), Ping = r.ReadInt16(), Order = r.ReadInt32(), Look = r.ReadByte(), Has = r.ReadByte(), LastHeard = Time.unscaledTime };
                Peers[p.Slot] = p;
            }
            epoch = Mathf.Max(epoch, r.ReadInt32()); HostPlaying = r.ReadBoolean();
            Mode = r.ReadString();
            Sync.Rules.Read(r);
            byte diff = r.ReadByte(), tex = r.ReadByte(), skin = r.ReadByte(); bool rnd = r.ReadBoolean();
            if (!GameStarted) { DifficultyController.CurrentDifficulty = (DifficultyLevel)diff; TextureSwapper.CurrentID = (TextureSwapID)tex; SkinSwapper.CurrentID = (SkinID)skin; RandomizeItemLocationsMode.RandomModeEnabled = rnd; }
            if (old.Count > 1)
            {
                foreach (var p in Peers.Values) if (!old.TryGetValue(p.Slot, out var b) || b.Id != p.Id) UI.Hud.Feed(p.Name + " joined");
                foreach (var o in old.Values)
                    if (!Peers.TryGetValue(o.Slot, out var b) || b.Id != o.Id) UI.Hud.Feed(o.Name + " left");
                    else if (o.Name != b.Name) UI.Hud.Feed($"{o.Name} is now {b.Name}");
                    else if (o.Playing && !b.Playing && o.Slot != MySlot && HostPlaying) UI.Hud.Feed(o.Name + " went back to the menu");
            }
            foreach (var o in old.Values)
                if (o.Slot != MySlot && (!Peers.TryGetValue(o.Slot, out var now) || now.Id != o.Id || (o.Playing && !now.Playing))) Gone(o.Slot);
        }

        public static void Hear(Msg m, byte slot, byte[] d) => Dispatch(m, slot, new BinaryReader(new MemoryStream(d)));
        static void Dispatch(Msg m, byte slot, BinaryReader r)
        {
            if (!handlers.TryGetValue(m, out var hs)) return;
            var ms = (MemoryStream)r.BaseStream;
            var start = ms.Position;
            foreach (var h in hs)
            {
                ms.Position = start;
                try { h(slot, r); } catch (Exception e) { Plugin.Log.LogError($"handler {m}: {e}"); }
            }
        }

        static void HostHello(ulong from, BinaryReader r)
        {
            string ver = r.ReadString(), hash = r.ReadString(), name = Clean(r.ReadString()); int non = r.ReadInt32(); byte look = r.ReadByte();
            ulong person = ver == Version ? r.ReadUInt64() : 0; byte has = ver == Version ? r.ReadByte() : (byte)0;
            var existing = Peers.Values.FirstOrDefault(x => x.Id == from);
            if (existing != null && existing.Nonce != non) { Drop(existing, "restarted"); existing = null; }
            if (existing != null)
            {
                existing.LastHeard = Time.unscaledTime;
                Welcome(existing);
                SendRoster();
                return;
            }
            string why = ver != Version ? $"you have mod version {ver}, the host has {Version} - both install the same one"
                : hash != GameHash ? "different versions of Nun Massacre - everyone needs Definitive Edition 2022.06.08"
                : Peers.Count >= MaxPlayers ? "the lobby is full"
                : GameStarted && Mode == Sync.NunMode.Id ? "a Play as Nun round is running - join when it's over" : null;
            if (why != null) { Raw(from, Msg.Reject, w => w.Write(why), true); return; }
            name = Unique(name, 255);
            var p = new Peer { Id = from, Who = person, Slot = (byte)Enumerable.Range(0, MaxPlayers).First(s => !Peers.ContainsKey((byte)s)), Name = name, LastHeard = Time.unscaledTime, Playing = GameStarted, Look = look, Has = has, Order = joinCount++, Nonce = non };
            Peers[p.Slot] = p; lastSeq.Remove(p.Slot);
            UI.Hud.Feed(name + " joined");
            Welcome(p);
            SendRoster();
            Plugin.Log.LogInfo($"{name} joined as slot {p.Slot}{(GameStarted ? " (mid-game)" : "")}");
            if (GameStarted) Sync.GameFlow.SendLateStart(p);
        }

        static void Welcome(Peer p) => Raw(p.Id, Msg.Welcome, w => { w.Write(p.Slot); w.Write(HostSlot); w.Write(epoch); }, true, HostSlot);

        static void Drop(Peer p, string why)
        {
            Peers.Remove(p.Slot);
            Plugin.Log.LogInfo($"{p.Name} {why}");
            UI.Hud.Feed($"{p.Name} {why}");
            Gone(p.Slot);
            SendRoster();
        }

        public static void SetLook(byte look)
        {
            Sync.Characters.Mine = look;
            if (Peers.TryGetValue(MySlot, out var p)) p.Look = look;
            if (IsHost) SendRoster(); else if (T != null && Connected) Raw(T.HostId, Msg.Look, w => w.Write(look), true, MySlot);
        }
        public static void SetHas(byte has)
        {
            if (!Connected || !Peers.TryGetValue(MySlot, out var p) || p.Has == has) return; p.Has = has;
            if (IsHost) SendRoster(); else Raw(T.HostId, Msg.Has, w => w.Write(has), true, MySlot);
        }
        public static void SendPref(byte value) { if (T != null && !IsHost && Connected) Raw(T.HostId, Msg.Pref, w => w.Write(value), true, MySlot); }
        public static void AskRejoin() { if (T != null && !IsHost && Connected) Raw(T.HostId, Msg.Rejoin, _ => { }, true, MySlot); }
        public static void SayLeftGame() { if (T != null && !IsHost && Connected) Raw(T.HostId, Msg.LeftGame, _ => { }, true, MySlot); }
        public static void SendLog(Peer p, byte slot, Action<BinaryWriter> body) => Raw(p.Id, Msg.Log, body, true, slot);
        public static void SendStart(Peer p, Action<BinaryWriter> body) => Raw(p.Id, Msg.Start, body, true, MySlot);

        public static void SendRoster(bool reliable = true)
        {
            if (!IsHost) return;
            Broadcast(Msg.Roster, w =>
            {
                w.Write((byte)Peers.Count);
                foreach (var p in Peers.Values) { w.Write(p.Slot); w.Write(p.Id); w.Write(p.Who); w.Write(p.Name); w.Write(p.Playing); w.Write((short)Mathf.Clamp(p.Ping, -1, 9999)); w.Write(p.Order); w.Write(p.Look); w.Write(p.Has); }
                w.Write(epoch); w.Write(GameStarted);
                w.Write(Mode);
                Sync.Rules.Write(w);
                w.Write((byte)DifficultyController.CurrentDifficulty); w.Write((byte)TextureSwapper.CurrentID); w.Write((byte)SkinSwapper.CurrentID); w.Write(RandomizeItemLocationsMode.RandomModeEnabled);
            }, reliable);
        }
    }
}
