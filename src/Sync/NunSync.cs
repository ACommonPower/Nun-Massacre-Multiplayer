using NodeCanvas.StateMachines;
using NunMP.Net;
using UnityEngine;
using UnityEngine.AI;

namespace NunMP.Sync
{
    public class NunSync : MonoBehaviour
    {
        public static GameObject Killer;
        public static string HostState = "";
        public static byte TargetSlot;
        static readonly Interp interp = new Interp();
        static float lean; static byte hostNode = 255;
        static NunSync me;
        void Awake() => me = this;
        static float fwd, turn; static bool crouch, attack, active = true;
        Animator anim;
        bool puppeted;
        float nextSend;

        public static void Init()
        {
            Session.HostChanged += () =>
            {
                interp.Clear();
                if (GameFlow.InGame && !NunMode.Active && Killer && Session.IsHost) me.StartAI();
                else if (!Session.IsHost && !NunMode.Active && Killer) me.puppeted = false;
            };
            Session.On(Msg.Nun, (slot, r) =>
            {
                if (slot != Driver || Session.MySlot == Driver) return;
                var sent = r.ReadSingle();
                var p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                var yaw = r.ReadSingle();
                if (!interp.Push(p, yaw, sent)) return;
                fwd = r.ReadSingle(); turn = r.ReadSingle();
                var b = r.ReadByte();
                crouch = (b & 1) != 0; attack = (b & 2) != 0; active = (b & 4) != 0;
                NunMode.Sneaking = (b & 8) != 0; NunMode.Sprinting = (b & 16) != 0; Scares = (b & 32) != 0; OnRadar = (b & 64) != 0;
                HostState = r.ReadString(); hostNode = r.ReadByte();
                TargetSlot = r.ReadByte();
                lean = r.ReadSByte() / 100f;
                NunAudio.Read(r, TargetSlot == Session.MySlot);
            });
        }

        public static byte Driver => NunMode.Active ? Rules.NunSlot : Session.HostSlot;

        internal static FSMOwner Fsm => Killer ? Killer.GetComponent<FSMOwner>() : null;

        public static bool Scares, OnRadar;
        public static Vector3 Going; static Vector3 wasAt;
        static void Track()
        {
            float dt = Time.deltaTime; if (dt <= 0) return; var p = Killer.transform.position; var v = (p - wasAt) / dt; wasAt = p;
            Going = v.sqrMagnitude > 400f ? Vector3.zero : Vector3.Lerp(Going, v, 1 - Mathf.Exp(-8f * dt));
        }

        void Update()
        {
            if (!GameFlow.InGame) { Killer = null; TargetSlot = 0; puppeted = false; interp.Clear(); NunAudio.Reset(); return; }
            if (!Killer) { Killer = GameObject.Find("Characters/Killer Stuff new/Killer"); if (!Killer) return; anim = Killer.GetComponent<Animator>(); }
            if (Session.MySlot == Driver) { if (NunMode.Active) StopAI(keepAgent: true); HostSend(); }
            else ClientDrive();
            Track(); NunAudio.Tick(); Tape.Tick();
        }

        void HostSend()
        {
            if (Time.unscaledTime < nextSend) return;
            nextSend = Time.unscaledTime + 0.05f;
            var t = Killer.transform;
            Scares = !NunMode.Active && Targets.Scaring; var agent = Killer.GetComponent<NavMeshAgent>(); OnRadar = (NunMode.Active || !agent || !agent.enabled ? Going : agent.velocity).sqrMagnitude >= 0.1f;
            var state = Fsm && Fsm.graph is FSM f && f.currentState != null ? f.currentStateName : "";
            HostState = state;
            byte node = Fsm && Fsm.graph is FSM g && g.currentState != null ? (byte)g.allNodes.IndexOf(g.currentState) : (byte)255;
            Session.Broadcast(Msg.Nun, w =>
            {
                w.Write(Time.unscaledTime);
                w.Write(t.position.x); w.Write(t.position.y); w.Write(t.position.z);
                w.Write(t.eulerAngles.y);
                w.Write(anim.GetFloat("Forward")); w.Write(anim.GetFloat("Turn"));
                w.Write((byte)((anim.GetBool("Crouch") ? 1 : 0) | (anim.GetBool("Attack") ? 2 : 0) | (Killer.activeInHierarchy ? 4 : 0) | (NunMode.Sneaking ? 8 : 0) | (NunMode.Sprinting ? 16 : 0) | (Scares ? 32 : 0) | (OnRadar ? 64 : 0)));
                w.Write(state ?? ""); w.Write(node);
                w.Write(NunMode.Active ? NunPlayer.AimSlot : Targets.Current == Targets.LocalSlot ? Session.MySlot : Targets.Current);
                w.Write((sbyte)Mathf.RoundToInt(NunPlayer.Lean * 100));
                NunAudio.Write(w);
            }, false);
        }

        public static Animator Anim => me ? me.anim : null;
        public static void TakeOver() => me.StopAI(false);
        public static void GiveBack(byte node) { hostNode = node; me.StartAI(); }

        void StartAI()
        {
            if (!puppeted) return;
            puppeted = false; byte node = hostNode;
            var nav = Killer.GetComponent<NavMeshAgent>();
            if (nav)
            {
                nav.enabled = true;
                foreach (var far in new[] { 0.6f, 3f, 12f, 40f }) if (NavMesh.SamplePosition(Killer.transform.position, out var hit, far, nav.areaMask)) { nav.Warp(hit.position); break; }
            }
            var rb = Killer.GetComponent<Rigidbody>(); if (rb) rb.isKinematic = wasKinematic;
            foreach (var mb in off) if (mb) mb.enabled = true;
            anim.applyRootMotion = wasRoot; anim.SetBool("Attack", false);
            NunAudio.Reset();
            var fsm = Fsm;
            if (!fsm) return;
            fsm.enabled = true; fsm.StartBehaviour();
            StartCoroutine(Resume(fsm, node));
        }

        static System.Collections.IEnumerator Resume(FSMOwner fsm, byte node)
        {
            yield return null; yield return null;
            if (!fsm || !(fsm.graph is FSM g) || !Session.IsHost || me.puppeted) yield break;
            string how;
            if (node >= 29 && node <= 40 || node == 9 || node >= 55 && node <= 60)
            {
                how = "last seen spot";
                var bb = Killer.GetComponent<NodeCanvas.Framework.Blackboard>();
                var spot = bb.GetVariable<Transform>("Target")?.value; var who = TargetSlot == Session.MySlot ? PlayerSync.Local?.transform : PlayerSync.Puppets.TryGetValue(TargetSlot, out var p) && p ? p.transform : null;
                if (spot && who) spot.position = who.position;
                fsm.SendEvent("StopChase"); g.TriggerState("Goto Last Visible Pt");
            }
            else
            {
                how = node == 117 ? "StartDelay" : node >= 105 && node <= 109 ? "Go Away Forever" : node >= 81 && node <= 104 ? "HideState" : node >= 13 && node <= 26 || node >= 41 && node <= 45 || node >= 78 && node <= 80 ? "SearchState" : "Idle State Pick";
                fsm.SendEvent(how);
            }
            Plugin.Log.LogInfo($"nun AI is mine now (was at step {node} -> {how})");
        }
        readonly System.Collections.Generic.List<MonoBehaviour> off = new System.Collections.Generic.List<MonoBehaviour>();
        bool wasKinematic, wasRoot;

        void StopAI(bool keepAgent)
        {
            if (puppeted) return;
            var fsm = Fsm;
            if (fsm) { fsm.StopBehaviour(); fsm.enabled = false; }
            var nav = Killer.GetComponent<NavMeshAgent>(); if (nav && !keepAgent) nav.enabled = false;
            var rb = Killer.GetComponent<Rigidbody>(); if (rb) { wasKinematic = rb.isKinematic; rb.isKinematic = true; }
            off.Clear(); wasRoot = anim.applyRootMotion;
            foreach (var mb in Killer.GetComponents<MonoBehaviour>())
                if (mb is Humanoid.Motor2d || mb is Humanoid.Agent.NavigationController || mb is Humanoid.Agent.aAnimationController) { if (mb.enabled) off.Add(mb); mb.enabled = false; }
            anim.applyRootMotion = false;
            puppeted = true;
            Plugin.Log.LogInfo(keepAgent ? "nun AI off (I drive her)" : "nun puppeted");
        }

        void LateUpdate()
        {
            if (!GameFlow.InGame || !Killer || !anim || !anim.isHuman || NunMode.IAmNun || Mathf.Abs(lean) < 0.01f) return;
            var fwdAxis = Killer.transform.forward;
            foreach (var b in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest })
            {
                var t = anim.GetBoneTransform(b);
                if (t) t.rotation = Quaternion.AngleAxis(-14f * lean, fwdAxis) * t.rotation;
            }
        }

        void ClientDrive()
        {
            StopAI(keepAgent: false);
            if (!interp.Sample(out var p, out var yaw, out _)) return;
            Killer.transform.SetPositionAndRotation(p, Quaternion.Euler(0, yaw, 0));
            anim.SetFloat("Forward", fwd); anim.SetFloat("Turn", turn);
            anim.SetBool("Crouch", crouch); anim.SetBool("Attack", attack);
            anim.SetBool("OnGround", true);
        }
    }
}
