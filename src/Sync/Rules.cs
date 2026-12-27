using System.IO;
using UnityEngine;

namespace NunMP.Sync
{
    public static class Rules
    {
        public enum LivesMode : byte { Shared, PerPlayer }
        public enum OutMode : byte { Spectate, GameOverAll }

        public static int Lives;
        public static LivesMode Mode = LivesMode.Shared;
        public static OutMode Out = OutMode.Spectate;
        public static bool NunHearsVoice = true;
        public static bool Revive = true;
        public static bool Pacing = true;
        public static bool Hints = true;
        public static bool NoSafe = false;
        public static bool Sounds = true;
        public static bool Smart = true;
        public static bool Stalks = false;
        public static bool Breather = true;
        public static bool RealEars = true;
        public static bool AutoPick = false;
        public static byte Space = 0;
        public static byte NunSlot = 255;
        public static byte NunSkin = 255;
        public static readonly (SkinID id, string label)[] Skins = { (SkinID.DefaultNun, "Nun"), (SkinID.Clown, "Clown"), (SkinID.Backrooms, "Backrooms"), (SkinID.PDM, "Driller") };

        public static void Write(BinaryWriter w) { w.Write((byte)Lives); w.Write((byte)Mode); w.Write((byte)Out); w.Write(NunHearsVoice); w.Write(Revive); w.Write((byte)((Pacing ? 1 : 0) | (Hints ? 2 : 0) | (NoSafe ? 4 : 0) | (Sounds ? 8 : 0) | (Smart ? 16 : 0) | (Stalks ? 32 : 0) | (Breather ? 64 : 0) | (RealEars ? 128 : 0))); w.Write(NunSlot); w.Write(NunSkin); w.Write(Space); w.Write(AutoPick); }
        public static void Read(BinaryReader r) { Lives = r.ReadByte(); Mode = (LivesMode)r.ReadByte(); Out = (OutMode)r.ReadByte(); NunHearsVoice = r.ReadBoolean(); Revive = r.ReadBoolean(); int more = r.ReadByte(); Pacing = (more & 1) != 0; Hints = (more & 2) != 0; NoSafe = (more & 4) != 0; Sounds = (more & 8) != 0; Smart = (more & 16) != 0; Stalks = (more & 32) != 0; Breather = (more & 64) != 0; RealEars = (more & 128) != 0; NunSlot = r.ReadByte(); NunSkin = r.ReadByte(); Space = r.ReadByte(); AutoPick = r.ReadBoolean(); }

        public static bool NunChanged => !Pacing || NoSafe || !Sounds || !Smart || Stalks || !Breather || !RealEars;
        public static bool Changed => Lives != 0 || Mode != LivesMode.Shared || Out != OutMode.Spectate || !NunHearsVoice || !Revive || !Pacing || !Hints || NoSafe || !Sounds || !Smart || Stalks || !Breather || !RealEars || Space != 0 || AutoPick;
        public static string Describe =>
            $"{(Lives == 0 ? "default" : Lives.ToString())} lives, {(Mode == LivesMode.Shared ? "shared pool" : "each player")}, out = {(Out == OutMode.Spectate ? "spectate" : "game over for all")}, nun {(NunHearsVoice ? "hears" : "ignores")} voices, nun player {(NunSlot == 255 ? "random" : NunSlot.ToString())}";
    }
}
