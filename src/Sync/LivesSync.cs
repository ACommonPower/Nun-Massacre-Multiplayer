using System.Collections.Generic;
using System.Linq;
using GrannyClone;
using HarmonyLib;
using NodeCanvas.Framework;
using NunMP.Net;
using UnityEngine;

namespace NunMP.Sync
{
    public enum LEv : byte { Lives = 20, LifeLost, GameOver, Escaped, Died, Out, PoolIs, Down, Help, Up, Wire = 80 }

    public class LivesSync : MonoBehaviour
    {
        public static int Pool = -1;
        public static bool Spectating;
        static bool roundInit;
        public static readonly HashSet<byte> Out = new HashSet<byte>();
        public static bool Ended;
        public static bool SpectateWhenReady;
        static readonly HashSet<ulong> outIds = new HashSet<ulong>();
        public static bool WasOut(ulong who) => outIds.Contains(who);
        static readonly Dictionary<ulong, int> lost = new Dictionary<ulong, int>();
        public static int Lost(ulong who) => lost.TryGetValue(who, out var n) ? n : 0;
        public static void SetLost(ulong who, int n) => lost[who] = n;
        static float nextCheck;
        public static void NewRound() { Out.Clear(); outIds.Clear(); lost.Clear(); Ended = SpectateWhenReady = Spectating = false; Pool = -1; }
        static int watch;

        public static void Init()
        {
            Session.On(Msg.Event, (slot, r) =>
            {
                if (!GameFlow.InGame) return;
                var ev = (LEv)r.ReadByte();
                switch (ev)
                {
                    case LEv.Lives: Pool = r.ReadInt32(); ApplyPool(); break;
                    case LEv.LifeLost:
                        if (!Session.IsHost) break;
                        Pool = Mathf.Max(0, Pool - 1);
                        BroadcastPool();
                        break;
                    case LEv.PoolIs:
                        { int n = r.ReadInt32(); if (Session.IsHost && n >= 0 && n < Pool) { Pool = n; BroadcastPool(); } }
                        break;
                    case LEv.Out:
                        Out.Add(slot);
                        if (Session.Peers.TryGetValue(slot, out var op)) outIds.Add(op.Who);
                        break;
                    case LEv.GameOver: if (Ended) break; Plugin.Log.LogInfo("game over (everyone caught)"); Banner(NunMode.IAmNun ? "THE NUN WINS" : "SHE GOT EVERYONE"); EndLocal(); break;
                    case LEv.Wire: UI.Hud.Feed((Session.Peers.TryGetValue(slot, out var wp) ? wp.Name : "Someone") + " is caught in the wire"); break;
                    case LEv.Died:
                        if (PlayerSync.Puppets.TryGetValue(slot, out var dead) && dead) dead.PlayDeath();
                        UI.Hud.Feed((Session.Peers.TryGetValue(slot, out var dp) ? dp.Name : "Someone") + " was caught");
                        if (dp != null) SetLost(dp.Who, Lost(dp.Who) + 1);
                        break;
                    case LEv.Escaped: if (Ended) break; Ended = true; Plugin.Log.LogInfo("a teammate escaped -> outro"); if (NunMode.Active) Banner(NunMode.IAmNun ? "THEY ESCAPED" : "SURVIVORS ESCAPED"); PlayEnding(r.ReadByte()); break;
                }
            });
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, _) => { Pool = -1; Spectating = false; roundInit = false; WireTrap.Clear(); VentTrap.Clear(); };
            Session.HostChanged += () => { if (GameFlow.InGame && !Session.IsHost && Rules.Mode == Rules.LivesMode.Shared) Session.Broadcast(Msg.Event, w => { w.Write((byte)LEv.PoolIs); w.Write(Pool); }, true); };
            Session.PeerLeft += slot => { Out.Remove(slot); Events.Forget(slot); };
        }

        static void BroadcastPool()
        {
            ApplyPool();
            Session.Broadcast(Msg.Event, w => { w.Write((byte)LEv.Lives); w.Write(Pool); }, true);
        }

        static void ApplyPool()
        {
            var ls = LivesSystem.instance;
            if (ls && Pool >= 0 && !Spectating) ls.currentLives = Mathf.Max(Pool, 1);
        }

        void Update()
        {
            if (!GameFlow.InGame) return;
            var ls = LivesSystem.instance;
            if (ls && !roundInit)
            {
                roundInit = true;
                int start = Rules.Lives > 0 ? Rules.Lives : ls.totalLives;
                if (Rules.Mode == Rules.LivesMode.PerPlayer) ls.currentLives = Mathf.Max(1, start - Lost(Session.Who));
                else if (Session.IsHost) { if (Pool < 0) { Pool = start; BroadcastPool(); } }
            }
            if (Spectating && !UI.LobbyMenu.Open && Input.GetKeyDown(KeyCode.Mouse0)) watch++;
            if (SpectateWhenReady && WorldSync.Built && !Events.CatchingUp && PlayerSync.Local) { SpectateWhenReady = false; StartSpectating(); }
            if (Session.IsHost && !Ended && WorldSync.Built && Time.unscaledTime > nextCheck) { nextCheck = Time.unscaledTime + 0.5f; HostCheck(); }
        }

        static void HostCheck()
        {
            if (NunMode.Active && !(Session.Peers.TryGetValue(Rules.NunSlot, out var nun) && nun.Playing)) { GameFlow.HostEnd("The nun player left"); return; }
            var alive = Session.Peers.Values.Any(p => p.Playing && !Out.Contains(p.Slot) && !(NunMode.Active && p.Slot == Rules.NunSlot));
            if (alive) return;
            Plugin.Log.LogInfo("nobody left -> game over");
            Session.Broadcast(Msg.Event, w => w.Write((byte)LEv.GameOver), true);
            Banner(NunMode.IAmNun ? "THE NUN WINS" : "SHE GOT EVERYONE");
            EndLocal();
        }

        static bool AnyTeammateAlive() => Session.Peers.Values.Any(p => p.Slot != Session.MySlot && p.Playing && !Out.Contains(p.Slot) && !(NunMode.Active && p.Slot == Rules.NunSlot));

        static Puppet watched;
        public static bool EyesOf(Puppet p) => Spectating && watched == p;
        void LateUpdate()
        {
            if (!Spectating || !GameFlow.InGame) { watched = null; return; }
            var alive = PlayerSync.Puppets.Values.Where(p => p && (p.Flags & PlayerFlags.Dead) == 0 && !Out.Contains(p.Slot)).OrderBy(p => p.Slot).ToList();
            var cam = Camera.main;
            watched = alive.Count == 0 ? null : alive[watch % alive.Count];
            if (!watched || !cam) return;
            if (PlayerSync.Local) foreach (var l in PlayerSync.Local.GetComponentsInChildren<Light>()) l.enabled = false;
            cam.transform.SetPositionAndRotation(watched.transform.position + Vector3.up * watched.EyeNow, Quaternion.Euler(watched.PitchNow, watched.transform.eulerAngles.y, 0));
        }

        static string banner = ""; static float bannerUntil;
        public static void Banner(string s, float secs = 8f) { banner = s; bannerUntil = Time.unscaledTime + secs; }

        void OnGUI()
        {
            if (Time.unscaledTime < bannerUntil) UI.Hud.Center(banner, UI.Hud.H * 0.3f, true);
            if (Events.CatchingUp) UI.Hud.Center("CATCHING UP WITH THE OTHERS...", UI.Hud.H * 0.5f, true);
            if (!Spectating || UI.LobbyMenu.Open) return;
            if (watched && Session.Peers.TryGetValue(watched.Slot, out var wp)) UI.Hud.Center("WATCHING " + wp.Name.ToUpperInvariant(), UI.Hud.H - 72, false);
            UI.Hud.Center("YOU WERE CAUGHT - CLICK TO WATCH SOMEONE ELSE", UI.Hud.H - 50, false);
        }

        static void StartSpectating()
        {
            Items.DropMine();
            Spectating = true;
            Out.Add(Session.MySlot);
            outIds.Add(Session.Who);
            Session.Broadcast(Msg.Event, w => w.Write((byte)LEv.Out), true);
            var me = PlayerSync.Local;
            if (me && me.playerStates) me.playerStates.ChangeState(PlayerStates.States.Cutscene);
            BleedBehavior.minBloodAmount = 0; BleedBehavior.BloodAmount = 0;
            Plugin.Log.LogInfo("out of lives -> spectating");
        }

        static void EndLocal()
        {
            Spectating = false; Ended = true;
            var h = PlayerSync.Local ? PlayerSync.Local.health : null;
            if (h) h.GameOver();
        }

        static readonly string[] finalPaths = { "Mary Statue Puzzle Ending/END Lid Scenario", "Nun cage Puzzle/Doll puzzle/Ending Trigger" };
        static readonly GraphOwner[] finals = new GraphOwner[2];
        public static void FindFinals()
        {
            foreach (var o in Resources.FindObjectsOfTypeAll<GraphOwner>())
                if (o.gameObject.scene.IsValid() && o.transform.root.name == "Scripted Main Game OFF")
                    for (int i = 0; i < finals.Length; i++) if (Plugin.Path_(o.transform).EndsWith(finalPaths[i])) finals[i] = o;
        }

        public static void FinalStep(GameObject owner)
        {
            if (Ended || !owner) return;
            for (int i = 0; i < finals.Length; i++)
                if (finals[i] && finals[i].gameObject == owner)
                {
                    Ended = true;
                    Plugin.Log.LogInfo($"I reached ending {i + 1} -> everyone gets it");
                    Session.Broadcast(Msg.Event, w => { w.Write((byte)LEv.Escaped); w.Write((byte)(i + 1)); }, true);
                    CallOff();
                    return;
                }
        }

        static void PlayEnding(int which)
        {
            CallOff();
            var f = which > 0 && which <= finals.Length ? finals[which - 1] : null;
            if (!f) { PlayOutro(); return; }
            var me = PlayerSync.Local;
            if (me && me.playerStates) me.playerStates.ChangeState(PlayerStates.States.Cutscene);
            for (var t = f.transform; t; t = t.parent) t.gameObject.SetActive(true);
            if (!f.isRunning) f.StartBehaviour();
        }

        static void CallOff()
        {
            Spectating = false;
            if (Session.IsHost && !NunMode.Active && NunSync.Killer) NunSync.Killer.GetComponent<GraphOwner>()?.SendEvent("Go Away Forever");
        }

        static void PlayOutro()
        {
            var io = Object.FindObjectOfType<IntroOutroController>();
            if (!io) return;
            var me = PlayerSync.Local;
            if (me && me.playerStates) me.playerStates.ChangeState(PlayerStates.States.Cutscene);
            playingRemoteOutro = true;
            try { io.PlayOutro(); } finally { playingRemoteOutro = false; }
        }

        [HarmonyPatch(typeof(LivesSystem), nameof(LivesSystem.ChangeLives))]
        static class LifeHook
        {
            static void Prefix(LivesSystem __instance, int amount)
            {
                if (amount < 0) { WireTrap.Reset(); VentTrap.Reset(); }
                if (GameFlow.InGame && amount < 0) { SetLost(Session.Who, Lost(Session.Who) + 1); Session.Broadcast(Msg.Event, w => w.Write((byte)LEv.Died), true); }
                if (!GameFlow.InGame || amount >= 0 || Rules.Mode != Rules.LivesMode.Shared) return;
                if (Pool >= 0) __instance.currentLives = Pool;
                if (Session.IsHost) { Pool = Mathf.Max(0, Pool - 1); Session.Broadcast(Msg.Event, w => { w.Write((byte)LEv.Lives); w.Write(Pool); }, true); }
                else { Pool = Mathf.Max(0, Pool - 1); Session.Broadcast(Msg.Event, w => w.Write((byte)LEv.LifeLost), true); }
                Plugin.Log.LogInfo($"life lost, pool now {Pool}");
            }
        }

        [HarmonyPatch(typeof(LivesSystem), "CheckIfDead")]
        static class DeadHook
        {
            static bool Prefix(LivesSystem __instance)
            {
                if (!GameFlow.InGame || __instance.currentLives > 0) return true;
                if (Rules.Out == Rules.OutMode.Spectate && AnyTeammateAlive()) { StartSpectating(); return false; }
                Ended = true;
                Banner("SHE GOT EVERYONE");
                Session.Broadcast(Msg.Event, w => w.Write((byte)LEv.GameOver), true);
                return true;
            }
        }

        static bool playingRemoteOutro;
        [HarmonyPatch(typeof(IntroOutroController), nameof(IntroOutroController.StartScroll))]
        static class OutroHook
        {
            static void Prefix(bool isIntro)
            {
                if (isIntro || !GameFlow.InGame || playingRemoteOutro) return;
                Ended = true;
                Plugin.Log.LogInfo("I escaped -> outro for everyone");
                Session.Broadcast(Msg.Event, w => { w.Write((byte)LEv.Escaped); w.Write((byte)0); }, true);
                CallOff();
            }
        }
    }
}
