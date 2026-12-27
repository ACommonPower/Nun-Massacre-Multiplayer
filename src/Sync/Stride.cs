using System.Collections.Generic;
using System.Reflection;
using GrannyClone;
using HarmonyLib;
using NodeCanvas.Framework;
using NodeCanvas.StateMachines;
using UnityEngine;
using UnityEngine.AI;

namespace NunMP.Sync
{
    static class Stride
    {
        static bool on, sprint; static float until; static byte who;
        static float Breath => new[] { 3.5f, 2f, 1.2f, 0.8f }[Mathf.Clamp((int)DifficultyController.CurrentDifficulty - 1, 0, 3)];
        public static string Debug => $"chase={on} sprint={sprint} left={(on ? until - Time.time : 0):0.0}";
        static float hurry; static bool hurried;
        public static void Hurry() { hurry = Time.time + 6f; hurried = false; }
        static void Off(int n)
        {
            if (n != 93 || Time.time > hurry && !hurried) return;
            var nc = NunSync.Killer.GetComponent<Humanoid.Agent.NavigationController>(); if (!nc) return;
            hurried = Time.time < hurry; var want = hurried ? Humanoid.Agent.NavigationController.SpeedNav.RunQuick : Humanoid.Agent.NavigationController.SpeedNav.Walk;
            if (!nc.Speed.Equals(want)) nc.Speed = want;
        }
        static float Sense => new[] { 0.7f, 1.2f, 1.6f, 2f }[Mathf.Clamp((int)DifficultyController.CurrentDifficulty - 1, 0, 3)];
        static void Corner(int n)
        {
            if (n != 30 && n != 34 || SensePatches.Sight.LostFor > Sense || !Targets.CanBeHunted(who)) return;
            var them = Targets.CurDummy; bool local = who == Targets.LocalSlot;
            if (!local && them == null || (local ? PlayerSync.InVent : them.Flag(PlayerFlags.InVent) || them.Flag(PlayerFlags.Hiding))) return;
            if (local && PlayerSync.Local.playerStates.StateCheck() != PlayerStates.States.Normal) return;
            var spot = NunSync.Killer.GetComponent<Blackboard>().GetVariable<Transform>("Target")?.value;
            if (spot) spot.position = local ? PlayerSync.Local.transform.position : them.Root.position;
        }
        public static void Clear() { on = hurried = false; hurry = 0; }

        public static void Tick()
        {
            var g = NunSync.Fsm ? NunSync.Fsm.graph as FSM : null; int n = g == null || g.currentState == null ? -1 : g.allNodes.IndexOf(g.currentState);
            Off(n);
            if (PlayerSync.Puppets.Count == 0 || Crawl.Active || !(n >= 29 && n <= 34 || n == 37)) { on = false; return; }
            if (!on || who != Targets.Current) { on = sprint = true; who = Targets.Current; until = Time.time + Random.Range(5f, 9f); }
            else if (Time.time > until) { sprint = !sprint; until = Time.time + (sprint ? Random.Range(5f, 9f) : Breath); }
            var v = NunSync.Killer.GetComponent<Blackboard>().GetVariable("Speed"); if (v == null) return;
            var want = System.Enum.Parse(v.varType, sprint ? "RunQuick" : "Run");
            if (!want.Equals(v.value)) v.value = want;
            Corner(n);
        }
    }

    [HarmonyPatch]
    static class RadarSeesHer
    {
        static MethodBase TargetMethod() => AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(Radar), "blinking"));
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> all)
        {
            var real = AccessTools.PropertyGetter(typeof(NavMeshAgent), "velocity"); var ours = AccessTools.Method(typeof(RadarSeesHer), nameof(Moves));
            foreach (var i in all) { if (i.Calls(real)) { i.opcode = System.Reflection.Emit.OpCodes.Call; i.operand = ours; } yield return i; }
        }
        static Vector3 Moves(NavMeshAgent her) => GameFlow.InGame && NunSync.Killer && her && her.gameObject == NunSync.Killer ? NunSync.Going : her ? her.velocity : Vector3.zero;
    }
}
