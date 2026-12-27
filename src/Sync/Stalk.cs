using System.Collections.Generic;
using System.Linq;
using GrannyClone;
using NodeCanvas.Framework;
using NodeCanvas.StateMachines;
using UnityEngine;

namespace NunMP.Sync
{
    static class Stalk
    {
        public static bool Active;
        static byte prey; static float until, busySince, nextRoll, nextThink, seenFor, nextStep; static Vector3 spot;
        static readonly Dictionary<byte, List<(Vector3 p, float t)>> ways = new Dictionary<byte, List<(Vector3, float)>>();
        static int Level => (int)DifficultyController.CurrentDifficulty == (int)DifficultyLevel.Easy ? 0 : DifficultyController.CurrentDifficulty == DifficultyLevel.Medium ? 1 : DifficultyController.CurrentDifficulty == DifficultyLevel.Hard ? 2 : 3;
        static float Chance => new[] { 0.10f, 0.18f, 0.25f, 0.30f }[Level];
        static float Pounce => new[] { 0.25f, 0.40f, 0.60f, 0.70f }[Level];
        static float Gap => new[] { 11f, 9.5f, 8f, 7f }[Level];
        public static string Debug => $"stalk={Active} step={Step} prey={prey} spot={spot:F1} left={(Active ? until - Time.time : 0):0} caughtFor={seenFor:0.0} away={(Active && Where(prey, out var p) ? Vector3.Distance(p, NunSync.Killer.transform.position) : 0):0.0}";
        public static void Clear() { Active = false; ways.Clear(); nextRoll = 0; seenFor = 0; }

        static bool Where(byte slot, out Vector3 p)
        {
            p = default; if (!Targets.CanBeHunted(slot)) return false;
            p = slot == Targets.LocalSlot ? PlayerSync.Local.transform.position : PlayerSync.Puppets[slot].transform.position; return true;
        }
        static bool Looks(byte slot) => slot == Targets.LocalSlot ? PlayerSync.ISeeHer : PlayerSync.Puppets.TryGetValue(slot, out var u) && u && (u.Flags & PlayerFlags.SeesNun) != 0;
        static int Step { get { var g = NunSync.Fsm ? NunSync.Fsm.graph as FSM : null; return g == null || g.currentState == null ? -1 : g.allNodes.IndexOf(g.currentState); } }
        static bool Searching { get { int n = Step; return n >= 13 && n <= 26 || n == 45; } }

        public static bool LetsBe(byte slot) => Active && slot == prey && Where(slot, out var p) && Vector3.Distance(p, NunSync.Killer.transform.position) > 3f;

        public static void Tick()
        {
            if (Time.time < nextThink) return;
            nextThink = Time.time + 0.25f;
            if (!Rules.Stalks) { Active = false; return; }
            var slots = PlayerSync.Puppets.Keys.Append(Targets.LocalSlot).Where(Targets.CanBeHunted).ToList();
            foreach (var s in slots)
            {
                Where(s, out var p); if (!ways.TryGetValue(s, out var w)) ways[s] = w = new List<(Vector3, float)>();
                if (w.Count > 0 && Vector3.Distance(w[w.Count - 1].p, p) > 6f) w.Clear();
                if (w.Count == 0 || Vector3.Distance(w[w.Count - 1].p, p) > 0.8f) w.Add((p, Time.time));
                if (w.Count > 120) w.RemoveAt(0);
            }
            if (Active) { Follow(); return; }
            if (nextRoll == 0) nextRoll = Time.time + 60f;
            if (Time.time < nextRoll) return;
            if (Targets.Engaged || Crawl.Active || Mercy.On || Ears.Busy || Targets.SeenAgo < 10f || !Searching) return;
            nextRoll = Time.time + 20f;
            if (Random.value < Chance) Begin();
        }

        public static string Begin(int only = -1)
        {
            var her = NunSync.Killer.transform.position;
            float best = -1; byte who = 0;
            foreach (var s in PlayerSync.Puppets.Keys.Append(Targets.LocalSlot).Where(Targets.CanBeHunted).ToList())
            {
                if (only >= 0 && s != only || Vents.LetsBe(s)) continue;
                Where(s, out var p); if (Vector3.Distance(p, her) > 60f || !Pace.SheCan(her, p)) continue;
                float alone = 20f; foreach (var o in PlayerSync.Puppets.Keys.Append(Targets.LocalSlot)) if (o != s && Where(o, out var q)) alone = Mathf.Min(alone, Vector3.Distance(p, q));
                float v = alone + Random.Range(0f, 12f); if (v > best) { best = v; who = s; }
            }
            if (best < 0) return "nobody to follow";
            prey = who; Active = true; until = Time.time + Random.Range(35f, 65f); seenFor = 0; busySince = Time.time; spot = her; Think(); Plan(true);
            Plugin.Log.LogInfo($"nun starts stalking {(who == Targets.LocalSlot ? "host" : "slot " + who)}");
            return "stalking";
        }

        static void Follow()
        {
            if (Searching || Step < 0) busySince = Time.time;
            if (Targets.Engaged || !Where(prey, out var them) || Crawl.Active || Time.time - busySince > 1.5f) { End($"something else came up (step {Step}, hunting {Targets.Engaged})"); return; }
            float d = Vector3.Distance(them, NunSync.Killer.transform.position);
            seenFor = Looks(prey) && d < 22f ? seenFor + 0.25f : Mathf.Max(0, seenFor - 0.1f);
            if (seenFor >= 0.7f || Time.time > until)
            {
                bool go = Random.value < Pounce && d < 25f; End(go ? "now she comes" : "she turns away");
                if (go) { Targets.Spotted(new List<byte> { prey }); NunSync.Fsm.SendEvent("SightAlert"); } else Pace.GoAway();
                return;
            }
            Think();
            if (Step != 20 || Time.time < nextStep) return;
            nextStep = Time.time + 0.5f;
            var marker = NunSync.Killer.GetComponent<Blackboard>().GetVariable<Transform>("Target")?.value; var nav = NunSync.Killer.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (marker && Vector3.Distance(marker.position, spot) > 1f) { marker.position = spot; if (nav && nav.enabled && nav.isOnNavMesh && nav.hasPath) nav.SetDestination(spot); }
        }

        static void Think()
        {
            Where(prey, out var them); var her = NunSync.Killer.transform.position; var eye = them + Vector3.up * 1.5f;
            if (Vector3.Distance(her, them) < Gap && Mathf.Abs(her.y - them.y) < 3f) { spot = her; return; }
            int mask = ~LayerMask.GetMask("Player", "UI", "Ignore Raycast", "CameraTrigger", "Agent", "Ragdoll"); Vector3? open = null;
            if (ways.TryGetValue(prey, out var w))
                for (int i = w.Count - 1, n = 0; i >= 0 && n < 14; i--)
                {
                    if (Vector3.Distance(w[i].p, them) < Gap) continue;
                    n++; if (!Pace.SheCan(her, w[i].p)) continue;
                    if (Physics.Linecast(eye, w[i].p + Vector3.up * 1.4f, mask, QueryTriggerInteraction.Ignore)) { spot = w[i].p; return; }
                    if (open == null) open = w[i].p;
                }
            if (open != null) { spot = open.Value; return; }
            var path = new UnityEngine.AI.NavMeshPath();
            if (!UnityEngine.AI.NavMesh.SamplePosition(them, out var h, 2f, Pace.HerWays) || !UnityEngine.AI.NavMesh.CalculatePath(her, h.position, Pace.HerWays, path) || path.corners.Length < 2) { spot = her; return; }
            float left = Gap; var c = path.corners; spot = her;
            for (int i = c.Length - 1; i > 0; i--) { float l = Vector3.Distance(c[i], c[i - 1]); if (l >= left) { spot = Vector3.Lerp(c[i], c[i - 1], left / l); return; } left -= l; }
        }

        static void Plan(bool on) { var bb = NunSync.Killer ? NunSync.Killer.GetComponent<Blackboard>() : null; if (!bb) return; bb.SetValue("SearchIndex", 0); bb.SetValue("SearchCount", on ? 99 : Mathf.Max(1, bb.GetVariable<List<NavDist.NavPt>>("SearchPts")?.value?.Count ?? 1)); }
        static void End(string why) { Active = false; Plan(false); nextRoll = Time.time + Random.Range(90f, 200f); Plugin.Log.LogInfo("nun stops stalking: " + why); }

        public static bool NextPoint(Transform marker)
        {
            if (!Active) return false;
            var bb = NunSync.Killer.GetComponent<Blackboard>(); marker.position = spot; Plan(true);
            var sp = bb.GetVariable("Speed"); if (sp != null) sp.value = System.Enum.Parse(sp.varType, "Walk");
            return true;
        }
        public static bool KeepWalking => Active && Step == 20 && Vector3.Distance(NunSync.Killer.transform.position, spot) > 1.6f;
    }
}
