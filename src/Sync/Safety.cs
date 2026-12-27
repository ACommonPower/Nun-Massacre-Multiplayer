using System.Collections.Generic;
using System.Linq;
using GrannyClone;
using NunMP.Net;
using UnityEngine;
using UnityEngine.AI;

namespace NunMP.Sync
{
    public class Safety : MonoBehaviour
    {
        static float bottom = float.NaN; float next, nextThings, sheOff;
        static readonly Queue<(Vector3 p, float t)> stood = new Queue<(Vector3, float)>(); static Vector3 firm; static bool haveFirm;
        static readonly Dictionary<Transform, (Vector3 p, Quaternion r)> lay = new Dictionary<Transform, (Vector3, Quaternion)>();
        static MoveInteractable[] movables; static ItemInteractable[] things;
        public static string Debug => $"bottom={bottom:0.0} firm={firm:F1} things={lay.Count}";
        public static void Clear() { fell.Clear(); gone.Clear(); bottom = float.NaN; stood.Clear(); haveFirm = false; lay.Clear(); movables = null; things = null; }
        public static void Init() { UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, _) => Clear(); }

        public static bool Firm(Vector3 p) => NavMesh.SamplePosition(p, out var h, 0.7f, NavMesh.AllAreas) && Mathf.Abs(h.position.y - p.y) < 0.6f;
        static bool Broken(Vector3 p) => float.IsNaN(p.x + p.y + p.z) || float.IsInfinity(p.x + p.y + p.z) || p.y < bottom || p.sqrMagnitude > 4e6f;

        void Update()
        {
            if (GameFlow.InGame && WorldSync.Built) WireTrap.Tick();
            if (!GameFlow.InGame || !WorldSync.Built || Time.time < next) return;
            next = Time.time + 0.2f;
            if (float.IsNaN(bottom))
            {
                var v = NavMesh.CalculateTriangulation().vertices; if (v.Length == 0) return;
                bottom = v.Min(q => q.y) - 5f; Plugin.Log.LogInfo($"lowest floor {bottom + 5f:0.0}: anything below {bottom:0.0} is brought back");
            }
            Me(); if (Targets.HostMP) Her();
            if (Time.time >= nextThings) { nextThings = Time.time + 1f; Things(); }
        }

        void Me()
        {
            var me = PlayerSync.Local; if (!me || LivesSync.Spectating || NunMode.IAmNun) return;
            var p = me.transform.position; var cc = me.characterController;
            if (!Broken(p))
            {
                if (cc && cc.enabled && cc.isGrounded && !WireTrap.Caught && Firm(p)) stood.Enqueue((p, Time.time));
                while (stood.Count > 0 && Time.time - stood.Peek().t > 1.5f) { firm = stood.Dequeue().p; haveFirm = true; }
                return;
            }
            var to = haveFirm ? firm : LivesSystem.instance ? LivesSystem.instance.respawnLocation.position : p; stood.Clear();
            bool on = cc && cc.enabled; if (cc) cc.enabled = false; me.transform.position = to + Vector3.up * 0.1f; if (cc) cc.enabled = on;
            var rb = me.GetComponent<Rigidbody>(); if (rb && !rb.isKinematic) rb.velocity = Vector3.zero;
            Plugin.Log.LogWarning($"I fell out of the map at {p:F1}: back to {to:F1}");
        }

        void Her()
        {
            var k = NunSync.Killer; if (!k || !k.activeInHierarchy || Crawl.Active) { sheOff = 0; return; }
            var nav = k.GetComponent<NavMeshAgent>(); if (!nav || !nav.enabled) { sheOff = 0; return; }
            Stuck(k, nav);
            sheOff = nav.isOnNavMesh && !Broken(k.transform.position) ? 0 : sheOff + 0.2f;
            if (sheOff < 3f) return;
            sheOff = 0;
            foreach (var far in new[] { 2f, 8f, 30f, 80f }) if (NavMesh.SamplePosition(k.transform.position, out var hit, far, 1)) { nav.Warp(hit.position); Plugin.Log.LogWarning($"nun was off the floor: back at {hit.position:F1}"); return; }
            nav.Warp(new Vector3(203.9f, 0, 37.9f));
        }

        static Vector3 stood0; static float stuckFor;
        static void Stuck(GameObject k, NavMeshAgent nav)
        {
            var g = NunSync.Fsm ? NunSync.Fsm.graph as NodeCanvas.StateMachines.FSM : null; int n = g == null || g.currentState == null ? -1 : g.allNodes.IndexOf(g.currentState);
            bool walking = n == 20 || n == 40 || n == 72 || n == 78 || n == 85 || n == 93 || n == 101 || n == 7 || n == 14;
            if (!walking || Vector3.Distance(k.transform.position, stood0) > 0.6f) { stood0 = k.transform.position; stuckFor = 0; return; }
            stuckFor += 0.2f; if (stuckFor < 7f) return;
            stuckFor = 0; Plugin.Log.LogInfo($"nun got nowhere at {k.transform.position:F1} (step {n}): goes on");
            if (n == 20) { Ears.Drop(); var t = k.GetComponent<NodeCanvas.Framework.Blackboard>().GetVariable<Transform>("Target")?.value; if (t) t.position = k.transform.position; }
            else { Patrol.GiveUp = Time.time; Message.Agent.ReachedNavigationTargetEvent?.Invoke(k.transform); }
        }

        static readonly System.Collections.Generic.Dictionary<MoveInteractable, float> fell = new System.Collections.Generic.Dictionary<MoveInteractable, float>(); static readonly System.Collections.Generic.HashSet<MoveInteractable> gone = new System.Collections.Generic.HashSet<MoveInteractable>();
        public static bool Lost(MoveInteractable m) => gone.Contains(m);
        static readonly System.Collections.Generic.Dictionary<ItemInteractable, float> sank = new System.Collections.Generic.Dictionary<ItemInteractable, float>();
        [HarmonyLib.HarmonyPatch(typeof(ThrowableItem), "dontFallForever")]
        static class Rocks
        {
            static bool Prefix(ref System.Collections.Generic.IEnumerator<float> __result) { if (!Session.Active) return true; __result = None(); return false; }
            static System.Collections.Generic.IEnumerator<float> None() { yield break; }
        }
        void Things()
        {
            if (movables == null) { movables = FindObjectsOfType<MoveInteractable>(); foreach (var m in movables) lay[m.transform] = (m.transform.position, m.transform.rotation); }
            things = Resources.FindObjectsOfTypeAll<ItemInteractable>().Where(i => i.gameObject.scene.IsValid() && i.gameObject.activeInHierarchy).ToArray();
            foreach (var m in movables)
            {
                if (!m || !Broken(m.transform.position) || gone.Contains(m)) continue;
                var home = lay[m.transform]; var rb = m.GetComponent<Rigidbody>();
                if (fell.TryGetValue(m, out var last) && Time.time - last < 60f) { gone.Add(m); if (rb) rb.isKinematic = true; continue; }
                fell[m] = Time.time; m.transform.SetPositionAndRotation(home.p, home.r); Plugin.Log.LogWarning($"{m.name} fell out of the map: back in its place");
            }
            foreach (var i in things)
            {
                if (Items.Mine(i)) continue;
                var rb = i.GetComponent<Rigidbody>(); var p = i.transform.position;
                if (!Broken(p)) { if ((!rb || rb.isKinematic || rb.IsSleeping()) && Reachable(p) || !lay.ContainsKey(i.transform)) lay[i.transform] = (p, i.transform.rotation); continue; }
                if (!lay.TryGetValue(i.transform, out var was)) continue;
                if (Session.IsHost) { Plugin.Log.LogWarning($"{i.name} fell out of the map: back at {was.p:F1}"); var to = was.p; if (!Reachable(to) && NavMesh.SamplePosition(new Vector3(to.x, Mathf.Max(to.y, 0), to.z), out var floor, 15f, 1)) to = floor.position; lay[i.transform] = (to, was.r); Items.PutBack(i, to); if (rb && sank.TryGetValue(i, out var before) && Time.time - before < 60f) { rb.velocity = Vector3.zero; rb.isKinematic = true; } sank[i] = Time.time; }
            }
        }
        static bool Reachable(Vector3 p) => NavMesh.SamplePosition(p, out var h, 2.5f, NavMesh.AllAreas) && p.y > h.position.y - 0.4f;
    }
}
