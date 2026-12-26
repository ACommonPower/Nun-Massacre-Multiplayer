using System.Collections.Generic;
using System.Linq;
using NunMP.Net;
using UnityEngine;
using UnityEngine.AI;

namespace NunMP.Sync
{
    public class Crawl : MonoBehaviour
    {
        struct Step { public Vector3 p; public bool low; }
        const float Spacing = 0.3f, Wait = 7f, Knows = 30f, MaxTime = 100f, Hit = 1.15f;
        static readonly Dictionary<byte, List<Step>> trails = new Dictionary<byte, List<Step>>();
        static float unreachable, nextCheck, began, attackUntil, nextHit;
        static byte prey; static int at; static bool back;
        static Vector3 from; static float hop = -1, hopTime;
        public static bool Active, TestAllTheWay;
        public static string Debug => $"crawl={Active} prey={prey} step={at}/{(trails.TryGetValue(prey, out var t) ? t.Count : 0)} back={back} unreachable={unreachable:0.0} trails={string.Join(" ", trails.Select(x => x.Key + ":" + x.Value.Count))}";

        public static void Init()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, _) => { trails.Clear(); Active = false; unreachable = 0; };
            Session.PeerLeft += slot => trails.Remove(slot);
            Session.HostChanged += () => { Active = false; unreachable = 0; };
        }

        static float Fast => DifficultyController.CurrentDifficulty == DifficultyLevel.Easy ? 1.1f : DifficultyController.CurrentDifficulty == DifficultyLevel.Medium ? 1.5f : 2f;

        static bool Where(byte slot, out Vector3 p, out bool low)
        {
            p = default; low = false;
            if (slot == Targets.LocalSlot)
            {
                var me = PlayerSync.Local; if (!me || !Targets.LocalEligible) return false;
                var cc = me.characterController; p = cc ? me.transform.position + cc.center - Vector3.up * (cc.height * 0.5f) : me.transform.position; low = me.firstPersonController.IsCrouching; return true;
            }
            if (!PlayerSync.Puppets.TryGetValue(slot, out var u) || !u || u.Dummy == null || !u.Dummy.Eligible) return false;
            p = u.transform.position; low = (u.Flags & PlayerFlags.Crouch) != 0; return true;
        }

        void Update()
        {
            if (!Targets.HostMP || !NunSync.Killer || !Rules.NoSafe) { if (Active) Stop("switched off"); return; }
            Record(Targets.LocalSlot); foreach (var s in PlayerSync.Puppets.Keys.ToList()) Record(s);
            if (Active) { Go(); return; }
            if (Time.time < nextCheck) return;
            nextCheck = Time.time + 0.5f;
            var who = Targets.Current;
            bool knows = Targets.Engaged || Targets.SeenAgo < Knows;
            if (Mercy.On || !knows && !AtGrille || !Where(who, out var p, out _) || !AtGrille && !LowHere(p) && Pace.SheCan(NunSync.Killer.transform.position, p)) { unreachable = 0; return; }
            unreachable += 0.5f;
            if (unreachable >= Wait) Begin(who);
        }

        static bool AtGrille { get { if (!(NunSync.Fsm && NunSync.Fsm.graph is NodeCanvas.StateMachines.FSM g) || g.currentState == null) return false; int n = g.allNodes.IndexOf(g.currentState); return n >= 55 && n <= 61; } }
        static bool LowHere(Vector3 p) { int m = 1 << NavMesh.GetAreaFromName("Crouch"); return m > 0 && NavMesh.SamplePosition(p, out var h, 0.6f, NavMesh.AllAreas) && h.mask == m; }

        static void Record(byte slot)
        {
            if (!Where(slot, out var p, out var low)) return;
            if (!trails.TryGetValue(slot, out var t)) trails[slot] = t = new List<Step>();
            if (t.Count > 0)
            {
                float d = Vector3.Distance(t[t.Count - 1].p, p);
                if (d < Spacing) return;
                if (d > 4f) t.Clear();
            }
            t.Add(new Step { p = p, low = low });
            if (t.Count > 3000) { t.RemoveRange(0, 500); if (Active && prey == slot) at = Mathf.Max(0, at - 500); }
        }

        public static string Begin(byte who)
        {
            unreachable = 0;
            if (!trails.TryGetValue(who, out var t) || t.Count < 2) return "no trail";
            int i = t.Count - 1; var her = NunSync.Killer.transform.position; int tries = 0;
            for (; i >= 0; i -= tries < 40 ? 1 : 5) { tries++; if (NavMesh.SamplePosition(t[i].p, out var h, 0.5f, Pace.HerWays) && Mathf.Abs(h.position.y - t[i].p.y) < 0.35f && Pace.SheCan(her, t[i].p)) break; }
            if (i < 0) return "no way in";
            prey = who; at = i; back = false; began = Time.time; hop = -1; Active = true;
            NunSync.TakeOver();
            path = null;
            Plugin.Log.LogInfo($"nun follows {(who == Targets.LocalSlot ? "host" : "slot " + who)}: in at {t[i].p}, {t.Count - i} steps");
            return "following";
        }

        static NavMeshPath path; static int corner;
        static void Go()
        {
            var k = NunSync.Killer.transform; var anim = NunSync.Anim;
            if (!trails.TryGetValue(prey, out var t) || t.Count == 0) { Stop("trail gone"); return; }
            at = Mathf.Clamp(at, 0, t.Count - 1);
            if (path == null)
            {
                path = new NavMeshPath(); corner = 1;
                NavMesh.SamplePosition(k.position, out var a, 2f, Pace.HerWays); NavMesh.SamplePosition(t[at].p, out var b, 1f, Pace.HerWays);
                NavMesh.CalculatePath(a.position, b.position, Pace.HerWays, path);
            }
            if (corner < path.corners.Length)
            {
                bool crawl = LowHere(k.position);
                if (Walk(k, path.corners[corner], crawl ? Fast : Fast * 1.9f)) corner++;
                Show(anim, crawl, crawl ? 0.5f : 0.8f);
                if (corner >= path.corners.Length || !Where(prey, out var now, out _) || Vector3.Distance(k.position, now) > Hit) return;
                corner = path.corners.Length;
            }
            if (hop >= 0)
            {
                hop += Time.deltaTime / hopTime; var goal = t[at].p; Face(k, goal);
                k.position = Vector3.Lerp(from, goal, hop) + Vector3.up * Mathf.Sin(Mathf.Clamp01(hop) * Mathf.PI) * 0.45f;
                anim.SetBool("Crouch", false); anim.SetBool("OnGround", hop >= 1); anim.SetFloat("Jump", 3f * (1 - 2 * hop));
                if (hop >= 1) { hop = -1; k.position = goal; }
                return;
            }
            bool there = Where(prey, out var them, out _);
            if (!back && (!there || Time.time - began > MaxTime)) { back = true; Plugin.Log.LogInfo("nun turns back"); }
            if (!back && Mathf.Abs(k.position.y - them.y) < 0.7f && Vector3.Distance(k.position, them) < Hit)
            {
                Face(k, them); Show(anim, t[at].low || LowHere(k.position), 0);
                if (Time.time > nextHit) { nextHit = Time.time + 1.6f; attackUntil = Time.time + 0.7f; }
                anim.SetBool("Attack", Time.time < attackUntil);
                return;
            }
            anim.SetBool("Attack", Time.time < attackUntil);
            int to = at + (back ? -1 : 1);
            bool onFloor = !LowHere(k.position) && NavMesh.SamplePosition(k.position, out _, 0.45f, Pace.HerWays);
            if (back && (to < 0 || onFloor && Home(k.position))) { Stop("out again"); return; }
            if (to >= t.Count) { if (!TestAllTheWay && there && onFloor && !LowHere(them) && Pace.SheCan(k.position, them)) { Stop("they're back on the floor"); return; } Show(anim, t[at].low || LowHere(k.position), 0); return; }
            if (!TestAllTheWay && !back && at > 0 && onFloor && (at & 7) == 0 && there && !LowHere(them) && Pace.SheCan(k.position, them) && Home(k.position)) { Stop("can walk from here"); return; }
            var s = t[to];
            float rise = s.p.y - k.position.y;
            if (hop < 0 && rise > 0.35f && !s.low)
            {
                int land = to; while (land + (back ? -1 : 1) is int n && n >= 0 && n < t.Count && Mathf.Abs(n - to) < 8 && t[n].p.y > t[land].p.y + 0.02f) land = n;
                from = k.position; hop = 0; at = land; hopTime = Mathf.Clamp(Vector3.Distance(from, t[land].p) / 3.5f, 0.35f, 0.9f);
            }
            bool low = s.low || t[at].low || LowHere(k.position);
            if (Walk(k, s.p, low ? Fast : Fast * 1.9f)) at = to;
            Show(anim, low, 0.5f);
        }
        static bool Home(Vector3 p) { var bed = LivesSystem.instance ? LivesSystem.instance.respawnLocation : null; return !bed || Pace.SheCan(p, bed.position) || Pace.SheCan(p, entry); }
        static Vector3 entry => path != null && path.corners.Length > 0 ? path.corners[0] : Vector3.zero;

        static bool Walk(Transform k, Vector3 to, float speed)
        {
            Face(k, to);
            k.position = Vector3.MoveTowards(k.position, to, speed * Time.deltaTime);
            return (k.position - to).sqrMagnitude < 0.0025f;
        }
        static void Face(Transform k, Vector3 to)
        {
            var d = to - k.position; d.y = 0;
            if (d.sqrMagnitude > 0.0004f) k.rotation = Quaternion.RotateTowards(k.rotation, Quaternion.LookRotation(d), 420f * Time.deltaTime);
        }
        static void Show(Animator a, bool low, float forward)
        { a.SetBool("Crouch", low); a.SetBool("OnGround", true); a.SetFloat("Forward", forward, 0.1f, Time.deltaTime); a.SetFloat("Turn", 0); }

        static System.Collections.IEnumerator Off() { yield return new WaitForSeconds(0.3f); if (!Active && Mercy.On && Targets.HostMP) Pace.GoAway("has got somebody"); }
        static void Stop(string why)
        {
            Active = false; unreachable = 0; Ears.Drop();
            if (NunSync.Anim) { NunSync.Anim.SetBool("Crouch", false); NunSync.Anim.SetBool("Attack", false); NunSync.Anim.SetBool("OnGround", true); }
            Plugin.Log.LogInfo("nun walks again: " + why);
            NunSync.GiveBack(back ? (byte)66 : (byte)40);
            if (Mercy.On) Plugin.Instance.StartCoroutine(Off());
        }
    }
}
