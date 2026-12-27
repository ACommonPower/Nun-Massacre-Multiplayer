using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Humanoid.Agent.EnemyHunter.Tasks;
using NodeCanvas.Framework;
using NodeCanvas.StateMachines;
using UnityEngine;
using UnityEngine.AI;

namespace NunMP.Sync
{
    static class Ears
    {
        static bool going, there; static Vector3 spot, raw; static float loud, began;
        static readonly List<(Vector3 p, float t)> nothing = new List<(Vector3, float)>();
        public static string Debug => $"going={going} spot={spot:F1} loud={loud:0.0} for={(going ? Time.time - began : 0):0}s nothing={nothing.Count}";
        public static bool Busy => going;
        public static void Drop() { going = there = remembered = false; }
        public static void Clear() { going = there = remembered = false; nothing.Clear(); Memory.Clear(); Stalk.Clear(); Mercy.Clear(); Patrol.Clear(); Vents.Clear(); Stride.Clear(); }

        static FSM Plan => NunSync.Fsm ? NunSync.Fsm.graph as FSM : null;
        static int Step { get { var g = Plan; return g == null || g.currentState == null ? -1 : g.allNodes.IndexOf(g.currentState); } }

        [HarmonyPatch(typeof(HeardNoiseAlert), nameof(HeardNoiseAlert.Alerted))]
        static class Heard
        {
            static bool Prefix(HeardNoiseAlert __instance, Transform agentAlerted, ref Vector3 alertPos, float alertRadius)
            {
                if (!Targets.HostMP) return true;
                if (!Rules.Sounds) return false;
                if (Targets.Engaged) Memory.Hear(alertPos, alertRadius);
                if (__instance.Ignore.value || !agentAlerted || agentAlerted != __instance.agent || __instance.isWindingDown) return true;
                var her = agentAlerted.position;
                if (Mercy.LetsBe(Vector3.Distance(her, alertPos)) || Vents.LetsBe(alertPos)) return false;
                if (Stalk.Active && alertRadius < 10f) return false;
                if (going && (Targets.Engaged || Time.time - began > 40f)) going = false;
                if (going)
                {
                    if (Vector3.Distance(alertPos, raw) < 5f)
                    {
                        bool moved = Vector3.Distance(alertPos, raw) > 1.5f; loud = Mathf.Max(loud, alertRadius); if (!moved) return false; raw = alertPos; Aim(her);
                        if (Step == 20) { __instance.Target.value.position = spot; var nav = NunSync.Killer.GetComponent<NavMeshAgent>(); if (nav && nav.enabled && nav.isOnNavMesh) nav.SetDestination(spot); }
                        return false;
                    }
                    if (alertRadius < loud * 0.8f && Vector3.Distance(her, alertPos) > 4f) return false;
                }
                var at = alertPos; nothing.RemoveAll(n => Time.time - n.t > 90f);
                if (nothing.Count(n => Vector3.Distance(n.p, at) < 5f) >= 3 && Vector3.Distance(her, at) > 4f) return false;
                raw = alertPos; loud = alertRadius; began = Time.time; going = true; there = remembered = false; Aim(her);
                alertPos = spot;
                Plugin.Log.LogInfo($"nun heard something (r={alertRadius:0.0}, {Vector3.Distance(her, raw):0.0} m away): goes to look at {spot:F1}");
                return true;
            }
        }

        static void Aim(Vector3 her)
        {
            float far = Vector3.Distance(her, raw) + Mathf.Abs(her.y - raw.y) * 2f, blur = Rules.RealEars ? Mathf.Clamp01(far / 6f) * 3.2f * Acoustics.Blur * Acoustics.Blur : Mathf.Clamp((far - 3f) * 0.12f * (6f / Mathf.Max(3f, loud)), 0f, 3f);
            spot = raw;
            for (int i = 0; i < 6; i++)
            {
                var r = Random.insideUnitCircle * blur; var p = raw + new Vector3(r.x, 0, r.y);
                if (NavMesh.SamplePosition(p, out var hit, 1.5f + i * 0.5f, 1) && Mathf.Abs(hit.position.y - raw.y) < 2f && Pace.SheCan(her, hit.position)) { spot = hit.position; return; }
            }
        }

        [HarmonyPatch]
        static class First
        {
            static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                foreach (var n in new[] { "NodeCanvas.Tasks.Actions.WarpTo", "NodeCanvasTasks.WarpTo" })
                {
                    var m = AccessTools.TypeByName(n) is System.Type t ? AccessTools.DeclaredMethod(t, "OnExecute") : null;
                    if (m != null) yield return m; else Plugin.Log.LogWarning("no such step in this version of the game: " + n);
                }
            }
            static void Postfix(ActionTask __instance)
            {
                if (!Targets.HostMP || Step != 19) return;
                Transform marker = null; try { marker = __instance.agent as Transform ?? __instance.agent?.transform; } catch { }
                if (!marker || marker != NunSync.Killer.GetComponent<Blackboard>().GetVariable<Transform>("Target")?.value) return;
                Patrol.Been(NunSync.Killer.GetComponent<Blackboard>().GetVariable<NavDist.NavPt>("SearchPtCurrent")?.value);
                if (Stalk.NextPoint(marker)) { Drop(); return; }
                if (going && there)
                {
                    going = there = false; nothing.Add((raw, Time.time));
                    Plugin.Log.LogInfo("nun found nobody there: searches around");
                    if (remembered) { remembered = false; marker.position = spot; Plugin.Instance.StartCoroutine(Around()); }
                    return;
                }
                if (!going)
                {
                    if (!Rules.Smart || !Memory.Better(NunSync.Killer.transform.position, out var better)) return;
                    spot = raw = better; loud = 6f; began = Time.time; going = remembered = true;
                }
                marker.position = spot; there = true;
                if (loud >= 12f || remembered && (int)DifficultyController.CurrentDifficulty >= (int)DifficultyLevel.Hard) { var sp = NunSync.Killer.GetComponent<Blackboard>().GetVariable("Speed"); if (sp != null) sp.value = System.Enum.Parse(sp.varType, "Run"); }
            }
            static System.Collections.IEnumerator Around() { yield return null; if (NunSync.Fsm && !Targets.Engaged) NunSync.Fsm.SendEvent("AlertedSearch"); }
        }
        static bool remembered;
        public static bool KeepWalking(Transform marker) => going && there && Targets.HostMP && Step == 20 && NunSync.Killer && Vector3.Distance(NunSync.Killer.transform.position, marker ? marker.position : spot) > 1.6f && Time.time - began < 30f;
        [HarmonyPatch(typeof(Humanoid.Agent.Tasks.CanSeeTarget), "OnCheck")]
        static class GoThere
        {
            static bool Prefix(Humanoid.Agent.Tasks.CanSeeTarget __instance, ref bool __result)
            {
                if (!going && !Stalk.Active || !__instance.target.value || __instance.target.name != "Target" || !(Stalk.Active ? Stalk.KeepWalking : KeepWalking(__instance.target.value))) return true;
                __result = false; return false;
            }
        }
    }
}
