using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Steamworks;

namespace NunMP.Net
{
    public class SteamTransport : Transport
    {
        readonly IntPtr[] msgs = new IntPtr[64];
        readonly Func<ulong, bool> allowed;
        Callback<SteamNetworkingMessagesSessionRequest_t> onRequest;
        Callback<SteamNetworkingMessagesSessionFailed_t> onFailed;
        readonly HashSet<ulong> talkedTo = new HashSet<ulong>();
        struct Unsent { public ulong to; public byte[] d; }
        readonly Queue<Unsent> unsent = new Queue<Unsent>();
        bool closed;

        public SteamTransport(ulong host, Func<ulong, bool> allowed)
        {
            this.allowed = allowed;
            SelfId = SteamUser.GetSteamID().m_SteamID;
            HostId = host;
            onRequest = Callback<SteamNetworkingMessagesSessionRequest_t>.Create(r =>
            {
                var id = r.m_identityRemote;
                if (allowed(id.GetSteamID64())) SteamNetworkingMessages.AcceptSessionWithUser(ref id);
            });
            onFailed = Callback<SteamNetworkingMessagesSessionFailed_t>.Create(f =>
                Plugin.Log.LogWarning($"Steam route to {f.m_info.m_identityRemote.GetSteamID64()} broke ({f.m_info.m_eEndReason}); reopening on the next message"));
        }

        public override string Describe => "Steam";

        public override void Send(ulong to, byte[] b, int len, bool reliable)
        {
            if (closed) return;
            talkedTo.Add(to);
            if (reliable && unsent.Count > 0) { Queue(to, b, len); return; }
            var res = Try(to, b, len, reliable);
            if (reliable && res != EResult.k_EResultOK) Queue(to, b, len);
        }

        void Queue(ulong to, byte[] b, int len)
        {
            if (unsent.Count > 4096) { Plugin.Log.LogError("Steam send queue overflow"); unsent.Clear(); }
            var d = new byte[len]; Buffer.BlockCopy(b, 0, d, 0, len);
            unsent.Enqueue(new Unsent { to = to, d = d });
        }

        static EResult Try(ulong to, byte[] b, int len, bool reliable)
        {
            var id = new SteamNetworkingIdentity();
            id.SetSteamID64(to);
            var h = GCHandle.Alloc(b, GCHandleType.Pinned);
            try
            {
                return SteamNetworkingMessages.SendMessageToUser(ref id, h.AddrOfPinnedObject(), (uint)len,
                    (reliable ? Constants.k_nSteamNetworkingSend_Reliable : Constants.k_nSteamNetworkingSend_UnreliableNoDelay) | Constants.k_nSteamNetworkingSend_AutoRestartBrokenSession, 0);
            }
            finally { h.Free(); }
        }

        public override void Poll(Action<ulong, byte[], int> onMsg)
        {
            while (unsent.Count > 0)
            {
                var u = unsent.Peek();
                if (allowed(u.to) && Try(u.to, u.d, u.d.Length, true) != EResult.k_EResultOK) break;
                unsent.Dequeue();
            }
            int n;
            while (!closed && (n = SteamNetworkingMessages.ReceiveMessagesOnChannel(0, msgs, msgs.Length)) > 0)
                for (int i = 0; i < n; i++)
                {
                    var m = SteamNetworkingMessage_t.FromIntPtr(msgs[i]);
                    var d = new byte[m.m_cbSize];
                    Marshal.Copy(m.m_pData, d, 0, m.m_cbSize);
                    var from = m.m_identityPeer.GetSteamID64();
                    SteamNetworkingMessage_t.Release(msgs[i]);
                    if (!closed && allowed(from)) onMsg(from, d, d.Length);
                }
        }

        public override void Shutdown()
        {
            closed = true;
            onRequest?.Dispose(); onFailed?.Dispose();
            onRequest = null; onFailed = null;
        }
    }
}
