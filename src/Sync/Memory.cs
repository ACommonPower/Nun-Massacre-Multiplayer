using System.Collections.Generic;
using System.Linq;
using NodeCanvas.StateMachines;
using UnityEngine;
using UnityEngine.AI;

namespace NunMP.Sync
{
    static class Memory
    {
        class Seen { public Vector3 at, going; public float t; public bool heard; }
        static readonly Dictionary<byte, Seen> seen = new Dictionary<byte, Seen>();
        static float lostAt = -99, nextLook; static bool hunting; static byte prey; static int searched; static bool asked;
        const byte Somebody = 254;
        static int Level => (int)DifficultyController.CurrentDifficulty == (int)DifficultyLevel.Easy ? 0 : DifficultyController.CurrentDifficulty == DifficultyLevel.Medium ? 1 : DifficultyController.CurrentDifficulty == DifficultyLevel.Hard ? 2 : 3;
        static float Keeps => new[] { 25f, 45f, 70f, 100f }[Level];
        static float Uses => new[] { 0.45f, 0.75f, 1f, 1f }[Level];
        static int First => new[] { 3, 2, 1, 1 }[Level];
        static float Ahead => new[] { 0f, 1f, 3f, 5f }[Level];
        public static string Debug => $"hunting={hunting} searched={searched} remembers={string.Join(" ", seen.Select(s => $"{s.Key}@{s.Value.at:F0} {Time.time - s.Value.t:0}s{(s.Value.heard ? " heard" : "")}"))}";
        public static void Clear() { seen.Clear(); hunting = asked = false; lostAt = -99; searched = 0; }
        public static void Forget(byte slot) => seen.Remove(slot);

        public static bool Due { get { if (Time.time < nextLook) return false; nextLook = Time.time + 0.2f; return true; } }
        public static void See(byte slot, Vector3 at)
        {
            if (!seen.TryGetValue(slot, out var s)) seen[slot] = s = new Seen { at = at, t = Time.time };
            float dt = Time.time - s.t;
            if (dt > 0.05f && dt < 1f) s.going = Vector3.Lerp(s.going, (at - s.at) / dt, 0.5f); else if (dt >= 1f) s.going = Vector3.zero;
            s.at = at; s.t = Time.time; s.heard = false;
        }
        public static void Hear(Vector3 at, float loud) { if (hunting && loud >= 6f) seen[Somebody] = new Seen { at = at, t = Time.time, heard = true }; }

        public static void Tick()
        {
            var st = NunSync.Fsm && NunSync.Fsm.graph is FSM g ? g.currentState : null; int step = st == null ? -1 : NunSync.Fsm.graph.allNodes.IndexOf(st as NodeCanvas.Framework.Node);
            bool now = Targets.Engaged && !(step >= 82 && step <= 109);
            if (now) { if (!hunting) { hunting = true; Ears.Drop(); } prey = Targets.Current; }
            else if (hunting) { hunting = false; lostAt = Time.time; searched = 0; asked = false; seen.Remove(prey); }
            ChangeOfMind();
            foreach (var old in seen.Where(s => Time.time - s.Value.t > Keeps || s.Key != Somebody && !Targets.CanBeHunted(s.Key)).Select(s => s.Key).ToList()) seen.Remove(old);
        }

        static float farFor, nextThrow, nextChange, lastT; public static float Odds = -1;
        const float Far = 15f;
        static void ChangeOfMind()
        {
            float dt = Time.time - lastT; lastT = Time.time; if (dt > 1f) dt = 0;
            if (!Rules.Smart || !hunting || Targets.Hopeless(Far) is false) { farFor = 0; return; }
            farFor += dt;
            if (farFor < 3f || Time.time < nextThrow || Time.time < nextChange) return;
            var her = NunSync.Killer.transform.position; float gap = Targets.Gap(prey);
            var other = seen.Where(s => s.Key != prey && Time.time - s.Value.t < 15f && Vector3.Distance(her, s.Value.at) < gap * 0.6f && Pace.SheCan(her, s.Value.at)).OrderBy(s => Vector3.Distance(her, s.Value.at)).ToList();
            if (other.Count == 0) return;
            nextThrow = Time.time + 8f;
            if (Random.value >= (Odds >= 0 ? Odds : 0.12f)) return;
            nextChange = Time.time + 120f; farFor = 0;
            var o = other[0]; seen.Remove(o.Key);
            Plugin.Log.LogInfo($"nun gives up on {(prey == Targets.LocalSlot ? "host" : "slot " + prey)} ({gap:0} m ahead): turns to {(o.Key == Somebody ? "a noise" : o.Key == Targets.LocalSlot ? "host" : "slot " + o.Key)}");
            Targets.Leave(o.Value.at, o.Key != Somebody && Time.time - o.Value.t < 0.6f ? o.Key : (byte)254);
        }

        public static bool Better(Vector3 her, out Vector3 spot)
        {
            spot = default; if (Mercy.On) return false; searched++;
            if (seen.Count == 0 || asked || Time.time - lostAt > Keeps + 20f || searched <= First) return false;
            asked = true;
            if (Random.value > Uses) return false;
            foreach (var s in seen.OrderBy(s => Time.time - s.Value.t + Vector3.Distance(her, s.Value.at) * 0.5f + (s.Value.heard ? 10f : 0)).ToList())
            {
                seen.Remove(s.Key);
                var to = s.Value.at; var dir = s.Value.going; dir.y = 0; if (Vents.LetsBe(to)) continue;
                if (dir.magnitude > 0.5f && Ahead > 0 && NavMesh.SamplePosition(to, out var a, 1.5f, 1)) { NavMesh.Raycast(a.position, a.position + dir.normalized * Ahead, out var wall, 1); if (wall.position.x < 1e6f) to = wall.position; }
                if (!NavMesh.SamplePosition(to, out var hit, 2f, 1) || !Pace.SheCan(her, hit.position)) continue;
                spot = hit.position; asked = false;
                Plugin.Log.LogInfo($"nun remembers {(s.Key == Somebody ? "a noise" : s.Key == Targets.LocalSlot ? "host" : "slot " + s.Key)} from {Time.time - s.Value.t:0} s ago: goes to look at {spot:F1}");
                return true;
            }
            return false;
        }
    }
}
