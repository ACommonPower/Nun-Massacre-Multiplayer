using System.Collections.Generic;
using System.Linq;
using NodeCanvas.StateMachines;
using UnityEngine;

namespace NunMP.Sync
{
    static class Vents
    {
        const float Stay = 5f, Near = 8f, Rest = 45f;
        static float stood, stuck, last, until, leaveAt; static Vector3 anchor;
        static readonly Dictionary<byte, (Vector3 p, float until)> havens = new Dictionary<byte, (Vector3, float)>();
        public static int Times; public static bool SheIsIn;
        public static string Debug => $"at the vent {stood:0.0}s, stuck {stuck:0.0}s, she is in one: {SheIsIn}, lets them be for {Mathf.Max(0, until - Time.time):0}s, left {Times}x, step {Step}, inside: {string.Join(" ", PlayerSync.Puppets.Keys.Concat(new[] { Targets.LocalSlot }).Where(Inside))}";
        public static void Clear() { stood = stuck = until = leaveAt = 0; SheIsIn = false; havens.Clear(); }

        public static bool At(Vector3 feet) => Physics.Raycast(feet + Vector3.up * 0.4f, Vector3.down, out var h, 1.2f, LayerMask.GetMask("Ground"), QueryTriggerInteraction.Ignore) && h.collider.CompareTag("Vent");
        static int Step => NunSync.Fsm && NunSync.Fsm.graph is FSM g && g.currentState != null ? g.allNodes.IndexOf(g.currentState) : -1;
        static Vector3 Where(byte slot) => slot == Targets.LocalSlot ? PlayerSync.Local.transform.position : PlayerSync.Puppets[slot].transform.position;
        static bool Inside(byte slot)
        {
            if (!Targets.CanBeHunted(slot)) return false;
            if (slot == Targets.LocalSlot ? PlayerSync.InVent : (PlayerSync.Puppets[slot].Flags & PlayerFlags.InVent) != 0) return true;
            return havens.TryGetValue(slot, out var h) && Time.time < h.until && Vector3.Distance(h.p, Where(slot)) < 2.5f;
        }
        static bool Resting => !Rules.NoSafe && Time.time < until;
        static bool Around(Vector3 p, float far)
        {
            if (Inside(Targets.LocalSlot) && Vector3.Distance(PlayerSync.Local.transform.position, p) < far) return true;
            foreach (var u in PlayerSync.Puppets) if (Inside(u.Key) && Vector3.Distance(u.Value.transform.position, p) < far) return true;
            return false;
        }
        public static bool LetsBe(byte slot) => Resting && Inside(slot);
        public static bool LetsBe(Vector3 noise) => Resting && Around(noise, 2.5f);

        static void Reached(int step, Vector3 her, bool still, float dt)
        {
            byte who = Targets.Current;
            if (!(step >= 28 && step <= 34 || step == 37) || !Targets.CanBeHunted(who)) { stuck = 0; return; }
            bool vent = Inside(who); float far = Targets.Gap(who);
            stuck = still && far < Near && (vent || far > 1.3f) ? stuck + dt : 0;
            if (vent ? far > 3.5f && !SheIsIn && stuck < 1f : stuck < Stay) return;
            if (!vent) havens[who] = (Where(who), Time.time + Stay + Rest);
            stuck = stood = 0; until = Time.time + Stay + Rest; leaveAt = Time.time + Stay; Times++;
            Targets.GiveUp(vent ? "can't get into the vent" : "can't get to them", her);
        }

        public static void Tick()
        {
            float dt = Time.time - last; last = Time.time; if (dt > 0.5f) dt = 0;
            int step = Step; var her = NunSync.Killer.transform.position; SheIsIn = At(her);
            if (Rules.NoSafe || Crawl.Active || step < 0 || step >= 92) { stood = stuck = leaveAt = 0; return; }
            bool still = Vector3.Distance(her, anchor) < 1.2f; if (!still) anchor = her;
            Reached(step, her, still, dt);
            if (leaveAt > 0 && Time.time >= leaveAt) { leaveAt = 0; if (!Targets.Engaged) { stood = Stay; Times--; } }
            else if (step >= 57 && step <= 61 || still && step != 56 && Around(her, Near)) stood += dt;
            else if (step != 56) stood = Mathf.Max(0, stood - dt);
            if (stood < Stay) return;
            stood = leaveAt = 0; until = Time.time + Rest; Times++;
            Ears.Drop(); Pace.GoAway("leaves the vent");
        }
    }
}
