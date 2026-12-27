using System.Linq;
using HarmonyLib;
using NodeCanvas.Framework;
using NunMP.Net;
using UnityEngine;

namespace NunMP.Sync
{
    static class Tape
    {
        const string Where = "Global/Video_Cameras/Vhs Damage Cam Fsm";
        static GraphOwner cam; static float looked, offAt; static string now = ""; static bool ours;
        public static string Debug => $"{(cam ? "found" : "missing")} now={now} scares={NunSync.Scares}";

        static bool Together => GameFlow.InGame && !NunMode.Active && PlayerSync.Puppets.Count > 0;

        public static void Tick()
        {
            if (!cam)
            {
                if (Time.time < looked) return; looked = Time.time + 1f; now = "";
                cam = Resources.FindObjectsOfTypeAll<GraphOwner>().FirstOrDefault(o => o.gameObject.scene.IsValid() && Plugin.Path_(o.transform) == Where);
                if (!cam) return;
            }
            if (!Together) { now = ""; return; }
            bool me = Session.IsHost ? Targets.Current == Targets.LocalSlot : NunSync.TargetSlot == Session.MySlot;
            bool chased = NunSync.Scares && me && !LivesSync.Spectating && !LivesSync.Ended && NunSync.Killer && Vector3.Distance(NunSync.Killer.transform.position, PlayerSync.Local ? PlayerSync.Local.transform.position : Vector3.zero) < 30f;
            if (chased) offAt = Time.time + 0.5f;
            var want = LivesSync.Spectating ? "Pause" : chased || Time.time < offAt && now == "Chase" ? "Chase" : "Normal";
            if (want == now) return;
            now = want; ours = true;
            try { cam.SendEvent(want); } finally { ours = false; }
        }

        [HarmonyPatch(typeof(Graph), nameof(Graph.SendEvent), typeof(ParadoxNotion.EventData))]
        static class Only
        {
            static bool Prefix(Graph __instance) => ours || !cam || !Together || (__instance.agent as Component)?.gameObject != cam.gameObject;
        }
    }
}
