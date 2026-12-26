using System.Collections;
using System.IO;
using System.Linq;
using HarmonyLib;
using NodeCanvas.StateMachines;
using NunMP.Net;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace NunMP.Sync
{
    public static class GameFlow
    {
        public const string GameScene = "Nun scene", MenuScene = "Nun Bootup";
        public static int Seed;
        public static int Players = 1;
        public static bool InGame => Session.Active && Session.GameStarted && SceneManager.GetActiveScene().name == GameScene;
        static bool walking;
        static int startCount, myTimesPlayed = -1;

        public static void Init()
        {
            Session.On(Msg.Pref, (slot, r) =>
            {
                var skin = r.ReadByte();
                if (Session.IsHost && slot == Rules.NunSlot && !Session.GameStarted) { Rules.NunSkin = skin; Session.SendRoster(); }
            });
            Session.On(Msg.Start, (slot, r) =>
            {
                if (slot != Session.HostSlot) return;
                Seed = r.ReadInt32();
                DifficultyController.CurrentDifficulty = (DifficultyLevel)r.ReadInt32();
                RandomizeItemLocationsMode.RandomModeEnabled = r.ReadBoolean();
                TextureSwapper.CurrentID = (TextureSwapID)r.ReadInt32();
                SkinSwapper.CurrentID = (SkinID)r.ReadInt32();
                if (myTimesPlayed < 0) myTimesPlayed = PlayerPrefs.GetInt("timesPlayed", 0);
                PlayerPrefs.SetInt("timesPlayed", hostTimesPlayed = r.ReadInt32());
                Session.Mode = r.ReadString();
                Rules.Read(r);
                Players = r.ReadByte();
                bool late = r.ReadBoolean(), spectate = r.ReadBoolean(); int lost = r.ReadByte();
                Begin(late);
                LivesSync.SetLost(Session.Who, lost);
                LivesSync.SpectateWhenReady = spectate;
            });
            SceneManager.sceneLoaded += (s, _) =>
            {
                if (s.name == GameScene) { walking = false; if (myTimesPlayed >= 0) Plugin.Instance.StartCoroutine(RestoreTimesPlayed()); }
                if (s.name == MenuScene && Session.GameStarted && !walking) LeftRound();
            };
        }

        static IEnumerator RestoreTimesPlayed()
        {
            yield return new WaitForSecondsRealtime(3f);
            PlayerPrefs.SetInt("timesPlayed", myTimesPlayed + 1);
            myTimesPlayed = -1;
        }

        static void LeftRound()
        {
            Plugin.Log.LogInfo("back at menu");
            if (Session.IsHost && !LivesSync.Ended && Session.HandOver()) return;
            Session.GameStarted = false;
            if (Session.IsHost) TellEnd("The host went back to the menu");
            else Session.SayLeftGame();
        }

        static void TellEnd(string why)
        {
            foreach (var p in Session.Peers.Values) p.Playing = false;
            Session.Broadcast(Msg.ToMenu, w => w.Write(why), true);
            Session.SendRoster();
        }

        public static void HostEnd(string why)
        {
            if (!Session.IsHost || !Session.GameStarted) return;
            Session.GameStarted = false;
            TellEnd(why);
            BackToMenu(why);
        }

        public static void BackToMenu(string why)
        {
            UI.LobbyMenu.Notice(why);
            walking = false; startCount++;
            if (LivesSync.Ended) return;
            if (SceneManager.GetActiveScene().name == MenuScene) return;
            Time.timeScale = 1f;
            SceneManager.LoadScene(MenuScene);
        }

        static void WriteStart(BinaryWriter w, bool late, bool spectate, int lost)
        {
            w.Write(Seed);
            w.Write((int)DifficultyController.CurrentDifficulty);
            w.Write(RandomizeItemLocationsMode.RandomModeEnabled);
            w.Write((int)TextureSwapper.CurrentID);
            w.Write((int)SkinSwapper.CurrentID);
            w.Write(hostTimesPlayed);
            w.Write(Session.Mode);
            Rules.Write(w);
            w.Write((byte)Players); w.Write(late); w.Write(spectate); w.Write((byte)Mathf.Min(lost, 255));
        }
        static int hostTimesPlayed;

        public static void HostStart()
        {
            if (!Session.IsHost || Session.GameStarted) return;
            if (Session.Mode == NunMode.Id && Session.Peers.Count < 2) { UI.LobbyMenu.Notice("Play as Nun needs at least 2 players"); return; }
            Seed = Random.Range(1, int.MaxValue);
            Players = Session.Peers.Count;
            hostTimesPlayed = PlayerPrefs.GetInt("timesPlayed", 0);
            if (Session.Mode == NunMode.Id && (Rules.NunSlot == 255 || !Session.Peers.ContainsKey(Rules.NunSlot)))
                Rules.NunSlot = Session.Peers.Keys.ElementAt(Random.Range(0, Session.Peers.Count));
            if (Session.Mode == NunMode.Id && Rules.NunSkin != 255) SkinSwapper.CurrentID = (SkinID)Rules.NunSkin;
            Session.Broadcast(Msg.Start, w => WriteStart(w, false, false, 0), true);
            Begin(false);
            foreach (var p in Session.Peers.Values) p.Playing = true;
            Session.SendRoster();
        }

        public static void SendLateStart(Peer p)
        {
            Session.SendStart(p, w => WriteStart(w, true, LivesSync.WasOut(p.Who), LivesSync.Lost(p.Who)));
            Events.SendLogTo(p);
        }

        static void Begin(bool late)
        {
            UI.LobbyMenu.Close();
            Events.NewRound(late);
            LivesSync.NewRound();
            Session.GameStarted = true; Session.StartedAt = Time.unscaledTime;
            Plugin.Log.LogInfo($"start{(late ? " (joining a running game)" : "")}: rules={Rules.Describe} seed={Seed} players={Players} diff={DifficultyController.CurrentDifficulty} scenario={TextureSwapper.CurrentID} skin={SkinSwapper.CurrentID} random={RandomizeItemLocationsMode.RandomModeEnabled}");
            Plugin.Instance.StartCoroutine(WalkMenu(++startCount));
        }

        static IEnumerator WalkMenu(int id)
        {
            walking = true;
            if (SceneManager.GetActiveScene().name == GameScene) { Time.timeScale = 1f; SceneManager.LoadScene(MenuScene); yield return null; }
            bool settings = false; float since = 0;
            for (float t = 0; t < 60f; t += 0.5f)
            {
                yield return new WaitForSecondsRealtime(0.5f);
                if (id != startCount || !Session.GameStarted || SceneManager.GetActiveScene().name == GameScene) yield break;
                if (Click("Holder (1)/Skip")) yield break;
                if (Click("Main/GoToPlaySettings")) { settings = true; continue; }
                if (SceneManager.GetActiveScene().name != MenuScene) { if (t == 6f) SceneManager.LoadScene(MenuScene); continue; }
                if (SkipIntro()) { since = t; continue; }
                if (!settings && t - since > 5f) { since = t; SceneManager.LoadScene(MenuScene); }
            }
            Plugin.Log.LogWarning("could not reach the Skip button");
            BackToMenu("Could not enter the game - try again");
            LeftRound();
        }

        public static bool SkipIntro()
        {
            var menu = Object.FindObjectsOfType<FSMOwner>().FirstOrDefault(f => f.name == "Main menu");
            if (!menu || menu.transform.Find("Menu Canvas OFF") is var canvas && (!canvas || canvas.gameObject.activeSelf)) return false;
            var boot = Object.FindObjectsOfType<FSMOwner>().FirstOrDefault(f => f.name == "Bootup");
            var last = boot && boot.behaviour ? boot.behaviour.allNodes.OfType<ActionState>().FirstOrDefault(n => n.actionList.actions.Any(a => a.GetType().Name == "SendEvent")) : null;
            if (last == null) { menu.SendEvent("Start"); return true; }
            if (boot.behaviour.currentState != last) boot.behaviour.EnterState(last);
            return true;
        }

        static bool Click(string suffix)
        {
            var b = Object.FindObjectsOfType<Button>().FirstOrDefault(x => x.isActiveAndEnabled && Plugin.Path_(x.transform).EndsWith(suffix));
            if (!b) return false;
            b.onClick.Invoke();
            return true;
        }

        public static void Tick() { if (InGame && Time.timeScale == 0f && Session.Peers.Count > 1) Time.timeScale = 1f; }

        [HarmonyPatch(typeof(ArrangementModeController), "Awake")]
        static class SeedPatch
        {
            static void Prefix()
            {
                if (!Session.Active || !Session.GameStarted) return;
                Random.InitState(Seed);
                Plugin.Log.LogInfo("seeded " + Seed);
            }
        }
    }
}
