using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Steamworks;

namespace NunMP.Net
{
    public static class SteamLobby
    {
        public static bool Ready;
        public static string Error = "";
        public static CSteamID Lobby = CSteamID.Nil;
        public static readonly HashSet<ulong> Members = new HashSet<ulong>();
        public static Action<ulong> OnEntered;

        static CallResult<LobbyCreated_t> created;
        static CallResult<LobbyEnter_t> entered;
        static Callback<LobbyChatUpdate_t> chat;
        static Callback<GameLobbyJoinRequested_t> joinReq;

        public static void Init(string pluginDir)
        {
            if (Ready) return;
            dir = pluginDir;
            try
            {
                Environment.SetEnvironmentVariable("SteamAppId", "480");
                Environment.SetEnvironmentVariable("SteamGameId", "480");
                Platform.LoadSteam(pluginDir);
                if (!SteamAPI.IsSteamRunning()) { Error = "Steam is not running"; return; }
                var r = SteamAPI.InitEx(out var msg);
                if (r != ESteamAPIInitResult.k_ESteamAPIInitResult_OK) { Error = $"SteamAPI init: {r} {msg}"; return; }
                SteamNetworkingUtils.InitRelayNetworkAccess();
                created = CallResult<LobbyCreated_t>.Create(OnCreated);
                entered = CallResult<LobbyEnter_t>.Create(OnEnter);
                chat = Callback<LobbyChatUpdate_t>.Create(_ => RefreshMembers());
                joinReq = Callback<GameLobbyJoinRequested_t>.Create(j => Join(j.m_steamIDLobby.m_SteamID));
                Ready = true;
                Plugin.Log.LogInfo("Steam ready as " + SteamFriends.GetPersonaName());
            }
            catch (Exception e) { var was = Error; Error = "Steam init failed: " + e.Message; if (Error != was) Plugin.Log.LogError(e); broken = true; }
        }

        public static int Ticks; public static SteamAPICall_t LastCall;
        static string dir; static bool broken; static float nextTry = 3;
        public static void Tick()
        {
            if (Ready) { SteamAPI.RunCallbacks(); Ticks++; KeepHostKnown(); return; }
            if (broken || UnityEngine.Time.unscaledTime < nextTry) return;
            nextTry = UnityEngine.Time.unscaledTime + 3f;
            Init(dir);
        }

        const ulong LobbyBase = 0x0186000000000000UL;
        const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
        public static string Code
        {
            get
            {
                var id = Lobby.m_SteamID;
                if ((id & 0xFFFFFFFF00000000UL) != LobbyBase) return id.ToString();
                var low = (uint)id; var c = new char[7];
                for (int i = 6; i >= 0; i--) { c[i] = Alphabet[(int)(low & 31)]; low >>= 5; }
                return new string(c);
            }
        }
        public static bool TryCode(string s, out ulong id)
        {
            s = new string((s ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
            if (s.Length > 10) return ulong.TryParse(s, out id);
            id = 0;
            if (s.Length != 7) return false;
            ulong v = 0;
            foreach (var ch in s) { int k = Alphabet.IndexOf(ch); if (k < 0) return false; v = v << 5 | (uint)k; }
            if (v > uint.MaxValue) return false;
            id = LobbyBase | v;
            return true;
        }
        public static string Debug => $"ticks={Ticks} call={LastCall.m_SteamAPICall} done={(LastCall.m_SteamAPICall != 0 && SteamUtils.IsAPICallCompleted(LastCall, out var f) ? "yes failed=" + f + " reason=" + SteamUtils.GetAPICallFailureReason(LastCall) : "no")}";

        public static void Create(string mode)
        {
            pendingMode = mode; Error = ""; Leave();
            var call = SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, Session.MaxPlayers);
            Plugin.Log.LogInfo($"CreateLobby call={call.m_SteamAPICall} loggedOn={SteamUser.BLoggedOn()}");
            LastCall = call;
            created.Set(call);
        }
        static string pendingMode;

        static bool mine;
        public static ulong HostId
        {
            get
            {
                if (Lobby == CSteamID.Nil) return 0;
                var self = SteamUser.GetSteamID().m_SteamID;
                if (!ulong.TryParse(SteamMatchmaking.GetLobbyData(Lobby, "host"), out var h) || h == 0) h = SteamMatchmaking.GetLobbyOwner(Lobby).m_SteamID;
                return h == self && !mine && SteamMatchmaking.GetNumLobbyMembers(Lobby) > 1 ? 0 : h;
            }
        }
        static float nextPublish;
        public static void PublishHost() { nextPublish = 0; }
        static void KeepHostKnown()
        {
            if (Lobby == CSteamID.Nil || !Session.Connected || Session.T == null || UnityEngine.Time.unscaledTime < nextPublish) return;
            nextPublish = UnityEngine.Time.unscaledTime + 2f;
            var self = SteamUser.GetSteamID(); var host = new CSteamID(Session.T.HostId);
            if (SteamMatchmaking.GetLobbyOwner(Lobby) != self) return;
            if (SteamMatchmaking.GetLobbyData(Lobby, "host") != host.m_SteamID.ToString()) SteamMatchmaking.SetLobbyData(Lobby, "host", host.m_SteamID.ToString());
            if (host != self && IsMember(host.m_SteamID)) SteamMatchmaking.SetLobbyOwner(Lobby, host);
        }

        static void OnCreated(LobbyCreated_t r, bool fail)
        {
            if (fail || r.m_eResult != EResult.k_EResultOK) { Error = "Steam could not create a lobby (" + r.m_eResult + ") - try again"; return; }
            var id = new CSteamID(r.m_ulSteamIDLobby);
            SteamMatchmaking.SetLobbyData(id, "nunmp", Session.Version);
            SteamMatchmaking.SetLobbyData(id, "mode", pendingMode);
            Plugin.Log.LogInfo("lobby created " + id.m_SteamID);
            mine = true;
            SteamMatchmaking.SetLobbyData(id, "host", SteamUser.GetSteamID().m_SteamID.ToString());
            Entered(id);
        }

        public static void Join(ulong lobby)
        {
            if (!Ready) return;
            Error = ""; Session.Stop(); Leave();
            Session.Status = "joining the lobby...";
            entered.Set(SteamMatchmaking.JoinLobby(new CSteamID(lobby)));
        }

        static void OnEnter(LobbyEnter_t r, bool fail)
        {
            if (fail || r.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
            {
                Error = (EChatRoomEnterResponse)r.m_EChatRoomEnterResponse == EChatRoomEnterResponse.k_EChatRoomEnterResponseFull ? "that lobby is full"
                    : (EChatRoomEnterResponse)r.m_EChatRoomEnterResponse == EChatRoomEnterResponse.k_EChatRoomEnterResponseDoesntExist ? "that lobby is closed - ask for a new code"
                    : "could not join the lobby - you need to be Steam friends with someone in it";
                Session.Status = "offline";
                return;
            }
            Entered(new CSteamID(r.m_ulSteamIDLobby));
        }

        static void Entered(CSteamID id)
        {
            Lobby = id;
            RefreshMembers();
            SteamFriends.SetRichPresence("status", "Nun Massacre co-op");
            OnEntered?.Invoke(HostId);
        }

        static void RefreshMembers()
        {
            Members.Clear();
            if (Lobby == CSteamID.Nil) return;
            int n = SteamMatchmaking.GetNumLobbyMembers(Lobby);
            for (int i = 0; i < n; i++) Members.Add(SteamMatchmaking.GetLobbyMemberByIndex(Lobby, i).m_SteamID);
        }

        public static bool IsMember(ulong id)
        {
            if (Lobby == CSteamID.Nil) return false;
            int n = SteamMatchmaking.GetNumLobbyMembers(Lobby);
            for (int i = 0; i < n; i++) if (SteamMatchmaking.GetLobbyMemberByIndex(Lobby, i).m_SteamID == id) return true;
            return false;
        }

        public static void Leave()
        {
            if (Lobby != CSteamID.Nil) SteamMatchmaking.LeaveLobby(Lobby);
            Lobby = CSteamID.Nil; mine = false;
            Members.Clear();
            if (Ready) SteamFriends.ClearRichPresence();
        }

        public static List<(string name, ulong lobby)> FriendLobbies()
        {
            var list = new List<(string, ulong)>();
            if (!Ready) return list;
            int n = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate);
            for (int i = 0; i < n; i++)
            {
                var f = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
                if (SteamFriends.GetFriendGamePlayed(f, out var g) && g.m_gameID.AppID().m_AppId == 480 && g.m_steamIDLobby.IsValid())
                {
                    if (SteamMatchmaking.GetLobbyData(g.m_steamIDLobby, "nunmp") != "") list.Add((SteamFriends.GetFriendPersonaName(f), g.m_steamIDLobby.m_SteamID));
                    else SteamMatchmaking.RequestLobbyData(g.m_steamIDLobby);
                }
            }
            return list;
        }

        public static string Name(ulong id) => Ready ? SteamFriends.GetFriendPersonaName(new CSteamID(id)) : id.ToString();
    }
}
