using System;
using System.Linq;
using System.Net;

namespace NunMP.Net
{
    public struct Ep : IEquatable<Ep>
    {
        public readonly uint Ip; public readonly ushort Port;
        public Ep(uint ip, int port) { Ip = ip; Port = (ushort)port; }
        public Ep(IPAddress a, int port) : this(ToUint(a), port) { }
        public static uint ToUint(IPAddress a) { var b = a.GetAddressBytes(); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
        public IPAddress Address => new IPAddress(new[] { (byte)(Ip >> 24), (byte)(Ip >> 16), (byte)(Ip >> 8), (byte)Ip });
        public IPEndPoint EndPoint => new IPEndPoint(Address, Port);
        public bool None => Ip == 0 || Port == 0;
        public bool Private => Ip >> 24 == 10 || Ip >> 24 == 127 || Ip >> 20 == 0xAC1 || Ip >> 16 == 0xC0A8 || Ip >> 16 == 0xA9FE || Ip >> 22 == 0x191;
        public bool Sane => !None && Ip >> 28 < 14 && Ip >> 24 != 0;
        public bool Equals(Ep o) => Ip == o.Ip && Port == o.Port;
        public override bool Equals(object o) => o is Ep e && Equals(e);
        public override int GetHashCode() => (int)(Ip * 397) ^ Port;
        public override string ToString() => Address + ":" + Port;
    }

    public static class Codes
    {
        const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
        public const int Lobby = 18, Answer = 12;
        public const ulong KeyMask = (1UL << 36) - 1;

        public static string Clean(string s) => new string((s ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        public static string Pretty(string s) => s == null ? "" : s.Length == Lobby || s.Length == Answer ? string.Join("-", Enumerable.Range(0, s.Length / 6).Select(i => s.Substring(i * 6, 6))) : s;

        static uint Check(uint ip, ushort port, ulong key, int bits)
        {
            ulong h = 14695981039346656037UL;
            void Add(ulong v) { for (int i = 0; i < 8; i++) { h = (h ^ (byte)(v >> i * 8)) * 1099511628211UL; } }
            Add(ip); Add(port); Add(key);
            return (uint)((h ^ h >> 29) & ((1UL << bits) - 1));
        }

        static string Write(params (ulong v, int bits)[] parts)
        {
            var o = ""; int acc = 0, n = 0;
            foreach (var (v, bits) in parts)
                for (int i = bits - 1; i >= 0; i--) { acc = acc << 1 | (int)(v >> i & 1); if (++n == 5) { o += Alphabet[acc]; acc = n = 0; } }
            return o;
        }
        static bool Read(string s, int len, int[] bits, out ulong[] v)
        {
            v = new ulong[bits.Length]; s = Clean(s);
            if (s.Length != len) return false;
            int part = 0, left = bits[0];
            foreach (var ch in s)
            {
                int k = Alphabet.IndexOf(ch); if (k < 0) return false;
                for (int i = 4; i >= 0; i--) { while (left == 0) left = bits[++part]; v[part] = v[part] << 1 | (uint)(k >> i & 1); left--; }
            }
            return true;
        }

        public static string MakeLobby(Ep at, ulong key) => Write((at.Ip, 32), (at.Port, 16), (key & KeyMask, 36), (Check(at.Ip, at.Port, key & KeyMask, 6), 6));
        public static bool TryLobby(string s, out Ep at, out ulong key)
        {
            at = default; key = 0;
            if (!Read(s, Lobby, new[] { 32, 16, 36, 6 }, out var v)) return false;
            at = new Ep((uint)v[0], (int)v[1]); key = v[2];
            return at.Sane && v[3] == Check(at.Ip, at.Port, key, 6);
        }
        public static string MakeAnswer(Ep at, ulong key) => Write((at.Ip, 32), (at.Port, 16), (Check(at.Ip, at.Port, key & KeyMask, 12), 12));
        public static bool TryAnswer(string s, ulong key, out Ep at)
        {
            at = default;
            if (!Read(s, Answer, new[] { 32, 16, 12 }, out var v)) return false;
            at = new Ep((uint)v[0], (int)v[1]);
            return at.Sane && v[2] == Check(at.Ip, at.Port, key & KeyMask, 12);
        }
    }
}
