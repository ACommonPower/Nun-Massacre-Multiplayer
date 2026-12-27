using System.Collections.Generic;
using System.Reflection;
using GrannyClone;
using HarmonyLib;
using NodeCanvas.Framework;
using NodeCanvas.StateMachines;
using NunMP.Net;
using UnityEngine;
using UnityEngine.AI;

namespace NunMP.Sync
{
    static class Stride
    {
        static bool on; static int gear; static float until, began, last; static byte who;
        static float Most => new[] { 25f, 35f, 50f, 75f }[Mathf.Clamp((int)DifficultyController.CurrentDifficulty - 1, 0, 3)];
        static readonly string[] Gears = { "RunQuick", "Run", "Walk" };
        public static string Debug => $"chase={on} gear={Gears[gear]} left={(on ? until - Time.time : 0):0.0} for={(on ? Time.time - began : 0):0}/{Most:0}s";
        static float hurry; static bool hurried;
        public static void Hurry() { hurry = Time.time + 6f; hurried = false; }
        static void Off(int n)
        {
            if (n != 93 || Time.time > hurry && !hurried) return;
            var nc = NunSync.Killer.GetComponent<Humanoid.Agent.NavigationController>(); if (!nc) return;
            hurried = Time.time < hurry; var want = hurried ? Humanoid.Agent.NavigationController.SpeedNav.RunQuick : Humanoid.Agent.NavigationController.SpeedNav.Walk;
            if (!nc.Speed.Equals(want)) nc.Speed = want;
        }
        public static void Clear() { on = hurried = false; hurry = 0; gear = 0; last = -99; }

        public static void Tick()
        {
            var g = NunSync.Fsm ? NunSync.Fsm.graph as FSM : null; int n = g == null || g.currentState == null ? -1 : g.allNodes.IndexOf(g.currentState);
            Off(n);
            if (PlayerSync.Puppets.Count == 0 || Crawl.Active || !(n >= 29 && n <= 34 || n == 37)) { on = false; return; }
            if (!on)
            {
                on = true; if (who != Targets.Current || Time.time - last > 12f) began = Time.time;
                if (gear == 0 || Time.time > until) { gear = 0; until = Time.time + Random.Range(4f, 8f); }
            }
            else if (Time.time > until) { gear = (gear + 1) % 3; until = Time.time + (gear == 2 ? Random.Range(5f, 8f) : Random.Range(4f, 8f)); }
            if (who != Targets.Current) { who = Targets.Current; began = Time.time; }
            last = Time.time;
            if (Time.time - began > Most && Targets.Gap(who) > 3f) { on = false; began = Time.time; Targets.GiveUp("is out of breath"); return; }
            var v = NunSync.Killer.GetComponent<Blackboard>().GetVariable("Speed"); if (v == null) return;
            var want = System.Enum.Parse(v.varType, Gears[gear]);
            if (!want.Equals(v.value)) v.value = want;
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
        static Vector3 Moves(NavMeshAgent her) => GameFlow.InGame && NunSync.Killer && her && her.gameObject == NunSync.Killer && Session.MySlot != NunSync.Driver ? NunSync.OnRadar ? Vector3.one : Vector3.zero : her ? her.velocity : Vector3.zero;
    }
}
