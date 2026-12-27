using System.Linq;
using NodeCanvas.StateMachines;
using UnityEngine;

namespace NunMP.Sync
{
    static class Vents
    {
        const float Stay = 5f, Near = 8f, Rest = 45f;
        static float stood, last, until; static Vector3 anchor;
        public static int Times;
        public static string Debug => $"at the vent {stood:0.0}s, lets them be for {Mathf.Max(0, until - Time.time):0}s, left {Times}x, step {Step}, inside: {string.Join(" ", PlayerSync.Puppets.Keys.Concat(new[] { Targets.LocalSlot }).Where(Inside))}";
        public static void Clear() { stood = until = 0; }

        static int Step => NunSync.Fsm && NunSync.Fsm.graph is FSM g && g.currentState != null ? g.allNodes.IndexOf(g.currentState) : -1;
        static bool Inside(byte slot) => slot == Targets.LocalSlot ? PlayerSync.InVent && Targets.LocalEligible : PlayerSync.Puppets.TryGetValue(slot, out var p) && p && (p.Flags & PlayerFlags.InVent) != 0 && Targets.CanBeHunted(slot);
        static bool Resting => !Rules.NoSafe && Time.time < until;
        static bool Around(Vector3 p, float far)
        {
            if (Inside(Targets.LocalSlot) && Vector3.Distance(PlayerSync.Local.transform.position, p) < far) return true;
            foreach (var u in PlayerSync.Puppets) if (Inside(u.Key) && Vector3.Distance(u.Value.transform.position, p) < far) return true;
            return false;
        }
        public static bool LetsBe(byte slot) => Resting && Inside(slot);
        public static bool LetsBe(Vector3 noise) => Resting && Around(noise, 2.5f);

        static float stuck;
        static void Reached(int step, Vector3 her, bool still, float dt)
        {
            if (!(step >= 28 && step <= 34 || step == 37) || !Inside(Targets.Current)) { stuck = 0; return; }
            stuck = still ? stuck + dt : 0; float far = Targets.Gap(Targets.Current);
            if (far > 3.5f && !(stuck > 1f && far < Near)) return;
            stuck = 0; until = Mathf.Max(until, Time.time + 15f); Times++; Targets.GiveUp("can't get into the vent");
        }

        public static void Tick()
        {
            float dt = Time.time - last; last = Time.time; if (dt > 0.5f) dt = 0;
            int step = Step;
            if (Rules.NoSafe || Crawl.Active || step < 0 || step >= 92) { stood = 0; return; }
            var her = NunSync.Killer.transform.position;
            bool still = Vector3.Distance(her, anchor) < 1.2f; if (!still) anchor = her;
            Reached(step, her, still, dt);
            if (step >= 57 && step <= 61 || still && step != 56 && Around(her, Near)) stood += dt;
            else if (step != 56) stood = Mathf.Max(0, stood - dt);
            if (stood < Stay) return;
            stood = 0; until = Time.time + Rest; Times++;
            Ears.Drop(); Pace.GoAway("leaves the vent");
        }
    }
}
