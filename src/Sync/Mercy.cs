using GrannyClone;
using UnityEngine;

namespace NunMP.Sync
{
    static class Mercy
    {
        static float until;
        static float Length => DifficultyController.CurrentDifficulty == DifficultyLevel.Easy ? 50f : DifficultyController.CurrentDifficulty == DifficultyLevel.Medium ? 32f : DifficultyController.CurrentDifficulty == DifficultyLevel.Hard ? 16f : 0f;
        public static bool On => Rules.Breather && Time.time < until;
        public static float Left => Mathf.Max(0, until - Time.time);
        static bool was;
        public static void Clear() { until = 0; was = false; }
        public static void Tick()
        {
            if (On) { was = true; return; }
            if (!was) return;
            was = false;
            if (NunSync.Fsm && NunSync.Fsm.graph is NodeCanvas.StateMachines.FSM g && g.currentState != null && g.allNodes.IndexOf(g.currentState) is int n && (n == 93 || n == 94))
            { var bb = NunSync.Killer.GetComponent<NodeCanvas.Framework.Blackboard>(); bb.SetValue("IgnoreHearing", false); NunSync.Fsm.SendEvent("SearchState"); Plugin.Log.LogInfo("nun is looking for people again"); }
        }
        public static bool Start()
        {
            if (!Rules.Breather || Length <= 0 || On) return On;
            until = Time.time + Length;
            Plugin.Log.LogInfo($"nun has got somebody: leaves the others be for {Length:0} s");
            return true;
        }
        public static bool LetsBe(float distance) => On && distance > 3f;
    }
}
