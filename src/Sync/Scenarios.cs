using System.Collections.Generic;
using System.Linq;
using NunMP.Net;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NunMP.Sync
{
    public static class Scenarios
    {
        static TextureSwapID ownLook; static SkinID ownNun; static float next; static byte mine = 1;
        static byte Bit(TextureSwapID id) => (byte)(1 << (int)id);
        static bool InMenu => SceneManager.GetActiveScene().name == GameFlow.MenuScene;
        static IEnumerable<SkinUI> Listed => Resources.FindObjectsOfTypeAll<SkinUI>().Where(s => s.gameObject.scene.IsValid()).OrderBy(s => s.transform.GetSiblingIndex());

        public static byte Mine { get { if (InMenu) Look(); return mine; } }
        static void Look()
        {
            byte all = Bit(TextureSwapID.DefaultTextures); foreach (var s in Listed) if (MyPlayerPrefs.GetBool(s.unlockID + "_unlocked", s.defaultLockState)) all |= Bit(s.textureID);
            mine = all;
        }
        static bool Open(TextureSwapID id) => id == TextureSwapID.DefaultTextures || Session.Peers.Values.Any(p => (p.Has & Bit(id)) != 0);
        public static List<SkinUI> Choice => Listed.Where(s => !Session.IsHost || Open(s.textureID)).ToList();
        static void Set(TextureSwapID look, SkinID nun) { TextureSwapper.CurrentID = look; SkinSwapper.CurrentID = nun; }
        public static void Pick(SkinUI s) { Set(s.textureID, s.skinID); Session.SendRoster(); }

        public static void Enter() { ownLook = TextureSwapper.CurrentID; ownNun = SkinSwapper.CurrentID; }
        public static void Leave() => Set(ownLook, ownNun);

        public static void Tick()
        {
            if (!Session.Active || !Session.Connected || Session.GameStarted || !InMenu || Time.unscaledTime < next) return;
            next = Time.unscaledTime + 1f; Session.SetHas(Mine);
            if (!Session.IsHost || Open(TextureSwapper.CurrentID)) return;
            var gone = Listed.FirstOrDefault(s => s.textureID == TextureSwapper.CurrentID); Set(TextureSwapID.DefaultTextures, SkinID.DefaultNun); Session.SendRoster();
            if (gone) UI.LobbyMenu.Notice("Nobody here has unlocked " + LanguageManager.get_Localization(gone.displayName));
        }

        public static string Debug => $"mine={mine} now={TextureSwapper.CurrentID}/{SkinSwapper.CurrentID} open={string.Join(",", Listed.Where(s => Open(s.textureID)).Select(s => s.textureID))} all={string.Join(",", Listed.Select(s => s.textureID + ":" + s.unlockID))} has={string.Join(",", Session.Peers.Values.Select(p => p.Slot + ":" + p.Has))}";
    }
}
