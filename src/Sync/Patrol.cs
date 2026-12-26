using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Humanoid.Agent.EnemyHunter.Tasks;
using NavDist;
using UnityEngine;
using UnityEngine.AI;

namespace NunMP.Sync
{
    static class Patrol
    {
        public static bool Off;
        static readonly Dictionary<NavPt, float> been = new Dictionary<NavPt, float>();
        public static void Clear() { been.Clear(); closest = 99; near = 0; }
        public static void Been(NavPt p) { if (p) been[p] = Time.time; }

        [HarmonyPatch(typeof(CreateSearchPtList), "OnExecute")]
        static class Rounds
        {
            static void Postfix(CreateSearchPtList __instance)
            {
                if (!Targets.HostMP || Off || !__instance.StartingNavPt.value) return;
                var list = __instance.SearchAgendaPts.value; int n = Mathf.Max(1, __instance.PtsToSearchCount.value); if (list == null) return;
                var cur = __instance.StartingNavPt.value; var way = new List<NavPt> { cur }; list.Clear(); list.Add(cur);
                float Fresh(NavPt p) => !been.TryGetValue(p, out var t) ? 1f : Mathf.Clamp((Time.time - t) / 150f, 0.06f, 1f);
                for (int i = 1; i < n; i++)
                {
                    if (way.Count > 2 && Random.value < 0.1f && list[list.Count - 1] != way[way.Count - 2]) { list.Add(way[way.Count - 2]); continue; }
                    NavPt next = null; float best = 0;
                    foreach (var s in cur.SearchPtsSurrounding)
                    {
                        if (s?.NavPt == null || way.Contains(s.NavPt)) continue;
                        float w = Fresh(s.NavPt) / (4f + Mathf.Max(0, s.DistNavMesh)) * Random.Range(0.35f, 1f);
                        if (w > best) { best = w; next = s.NavPt; }
                    }
                    if (!next) break;
                    way.Add(next); cur = next;
                    if (Random.Range(0f, 100f) < __instance.ThoroughnessProbability.value) list.Add(next);
                }
                __instance.SearchAgendaCount.value = list.Count; __instance.SearchAgendaIndex.value = 0;
            }
        }

        static float closest = 99, near; static int frame; static bool verdict;
        static bool ToAPlace { get { var g = NunSync.Fsm ? NunSync.Fsm.graph as NodeCanvas.StateMachines.FSM : null; int n = g == null || g.currentState == null ? -1 : g.allNodes.IndexOf(g.currentState); return n == 3 || n == 7 || n == 40 || n == 72 || n == 78 || n == 85 || n == 93 || n == 101 || n == 109; } }
        [HarmonyPatch(typeof(Humanoid.Agent.NavigationController), "isPathComplete")]
        static class Arrived
        {
            static void Postfix(Humanoid.Agent.NavigationController __instance, ref bool __result)
            {
                if (__result || Off || !NunSync.Killer || __instance.gameObject != NunSync.Killer) return;
                if (frame == Time.frameCount) { __result = verdict; return; }
                frame = Time.frameCount; verdict = false;
                if (!ToAPlace) { closest = 99; near = 0; return; }
                var nav = __instance.GetComponent<NavMeshAgent>(); if (!nav || !nav.enabled || !nav.isOnNavMesh || nav.pathPending || float.IsInfinity(nav.remainingDistance)) return;
                float d = nav.remainingDistance;
                if (d > 1.6f) { closest = 99; near = 0; return; }
                near += Time.deltaTime; closest = Mathf.Min(closest, d);
                if (d < 0.8f && d > closest + 0.06f || near > 2.5f) { __result = verdict = true; closest = 99; near = 0; }
            }
        }

        public static float GiveUp = -9, Started;
        [HarmonyPatch]
        static class ReallyThere
        {
            static readonly System.Type[] T = new[] { "Humanoid.Agent.EnemyHunter.Tasks.SetAndNavigateToTarget", "Humanoid.Agent.Tasks.SetAndNavigateToTarget", "Humanoid.Agent.Tasks.NavigateToTarget" }.Select(AccessTools.TypeByName).Where(t => t != null).ToArray();
            static IEnumerable<System.Reflection.MethodBase> TargetMethods() => T.Select(t => (System.Reflection.MethodBase)AccessTools.DeclaredMethod(t, "isComplete")).Where(m => m != null);
            static bool Prefix(NodeCanvas.Framework.ActionTask __instance, Transform agent)
            {
                if (!NunSync.Killer || agent != NunSync.Killer.transform || !(__instance.agent is Component me) || me.transform != agent) return true;
                if (!(AccessTools.Field(__instance.GetType(), "Target")?.GetValue(__instance) is NodeCanvas.Framework.BBParameter<Transform> goal) || !goal.value) return true;
                var d = goal.value.position - agent.position; d.y = 0;
                if (d.magnitude < 2f) return true;
                var nav = agent.GetComponent<NavMeshAgent>();
                bool hers = nav && nav.enabled && nav.isOnNavMesh && !nav.pathPending && nav.hasPath && Vector3.Distance(nav.destination, goal.value.position) < 2.5f && Vector3.Distance(nav.pathEndPosition, agent.position) < 1f;
                if (Time.time - GiveUp < 0.5f || hers && Time.time - Started > 1.5f)
                {
                    Plugin.Log.LogInfo($"nun can't get nearer than {d.magnitude:0.0} m to {goal.value.position:F0}");
                    AccessTools.Method(__instance.GetType(), "EndAction", new[] { typeof(bool) })?.Invoke(__instance, new object[] { true });
                }
                return false;
            }
        }
        [HarmonyPatch]
        static class SetsOff
        {
            static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new[] { "Humanoid.Agent.EnemyHunter.Tasks.SetAndNavigateToTarget", "Humanoid.Agent.Tasks.SetAndNavigateToTarget", "Humanoid.Agent.Tasks.NavigateToTarget" }.Select(AccessTools.TypeByName).Where(t => t != null).Select(t => (System.Reflection.MethodBase)AccessTools.DeclaredMethod(t, "OnExecute"));
            static void Postfix(NodeCanvas.Framework.ActionTask __instance) { if (NunSync.Killer && __instance.agent is Component c && c.gameObject == NunSync.Killer) Started = Time.time; }
        }
    }
}
