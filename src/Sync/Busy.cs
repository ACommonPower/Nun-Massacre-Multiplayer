using System.Collections.Generic;
using System.IO;
using GrannyClone;
using HarmonyLib;
using NunMP.Net;
using UnityEngine;

namespace NunMP.Sync
{
    public static class Busy
    {
        const float Longest = 12f;
        struct Late { public byte slot; public byte[] d; public float t; }
        static readonly Dictionary<GameObject, (byte slot, float at)> theirs = new Dictionary<GameObject, (byte, float)>();
        static readonly Dictionary<GameObject, byte> by = new Dictionary<GameObject, byte>();
        static readonly List<Late> later = new List<Late>(); static readonly HashSet<string> about = new HashSet<string>();
        static GameObject mine; static float since, free, idle, told;

        public static void Init() => UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, _) => { theirs.Clear(); by.Clear(); later.Clear(); about.Clear(); mine = null; idle = 0; };

        static bool Counts(GameObject go) => go && go.GetComponent<StateInteractable>() && !WireTrap.Is(go) && !VentTrap.Is(go) && !Hands.Kind(go);
        static bool Frozen => PlayerSync.Local && PlayerSync.Local.playerStates && PlayerSync.Local.playerStates.StateCheck() == PlayerStates.States.ItemCutscene;
        static bool Holding => mine && Frozen && Time.time - since < Longest;
        static string Tail(string id) => id == null ? "" : id.Substring(id.IndexOf(':') + 1);

        public static void From(GameObject go, byte slot) => by[go] = slot;
        public static void Theirs(GameObject go, PlayerStates.States to)
        {
            if (to != PlayerStates.States.ItemCutscene) theirs.Remove(go);
            else if (by.TryGetValue(go, out var slot) && Counts(go)) theirs[go] = (slot, Time.time);
        }
        public static bool Blocked(GameObject go)
        {
            if (!GameFlow.InGame || !theirs.TryGetValue(go, out var u)) return false;
            if (Time.time - u.at > Longest || !Session.Peers.TryGetValue(u.slot, out var p) || !p.Playing) { theirs.Remove(go); return false; }
            if (Time.unscaledTime - told > 2f) { told = Time.unscaledTime; UI.Hud.Feed(p.Name + " is still busy here"); }
            return true;
        }

        public static bool Hold(byte slot, byte[] d)
        {
            if (d.Length < 2 || later.Count == 0 && !Holding) return false;
            bool step = d[0] == (byte)WEv.StateChange || d[0] == (byte)WEv.FsmEvent; if (!step && d[0] != (byte)WEv.ItemTaken && d[0] != (byte)WEv.ItemThrown && d[0] != Items.DropEv) return false;
            var r = new BinaryReader(new MemoryStream(d)); r.ReadByte(); var id = Tail(r.ReadString());
            if (!about.Contains(id) && !(step && Holding && id == Tail(WorldSync.Id(mine.GetComponent<StateInteractable>())))) return false;
            about.Add(id); if (d[0] == (byte)WEv.StateChange) { r.ReadInt32(); var used = Tail(r.ReadString()); if (used != "") about.Add(used); }
            later.Add(new Late { slot = slot, d = d, t = Time.time }); return true;
        }

        public static void Tick()
        {
            if (!GameFlow.InGame) return;
            if (mine)
            {
                if (!Frozen) { mine = null; free = Time.time; }
                else if (later.Count > 0 && Time.time - since >= Longest) { var go = mine; LetGo(go); }
                else { idle = Time.time - since > 1.5f && Hands.Idle(mine) ? idle + Time.deltaTime : 0; if (idle > 1.5f) LetGo(mine); }
            }
            if (mine || later.Count == 0) return;
            float first = later[0].t - free; int n = 0;
            while (n < later.Count && Time.time >= later[n].t - first) { var x = later[n++]; Session.DispatchEvent(x.slot, x.d); }
            if (n == 0) return;
            free += n < later.Count ? later[n].t - later[0].t : 0; later.RemoveRange(0, n); if (later.Count == 0) about.Clear();
        }

        static void LetGo(GameObject go)
        {
            Plugin.Log.LogInfo("my hands were still at " + go.name + ", letting go"); mine = null; idle = 0; free = Time.time;
            var si = go.GetComponent<StateInteractable>(); var it = si.ItemUsed; si.ItemUsed = null; si.IsBusy = false;
            MessagesGranny.PlayerStateChangeEvent?.Invoke(PlayerStates.States.Normal); PlayerSync.Local.playerStates.ChangeState(PlayerStates.States.Normal);
            if (!it) return; it.CantPickUp = false; it.isBusy = false; it.PlacedInPuzzle = null; var col = it.GetComponent<Collider>(); if (col) col.enabled = true;
        }

        public static string Debug => $"mine={(mine ? mine.name : "-")} frozen={Frozen} waiting={later.Count} theirs={theirs.Count}";

        [HarmonyPatch(typeof(GrannyClone.Tasks.PlayerStateChange), "OnExecute")]
        static class Mine
        {
            static void Postfix(GrannyClone.Tasks.PlayerStateChange __instance)
            {
                if (!GameFlow.InGame || !Session.Active) return; var go = __instance.ownerSystem?.agent ? __instance.ownerSystem.agent.gameObject : null; if (!go) return;
                if (__instance.newState == PlayerStates.States.ItemCutscene) { if (Counts(go)) { mine = go; since = Time.time; idle = 0; } }
                else if (go == mine) { mine = null; free = Time.time; }
            }
        }
    }
}
