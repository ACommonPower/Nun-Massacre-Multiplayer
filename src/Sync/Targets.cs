using System.Collections.Generic;
using System.Linq;
using GrannyClone;
using HarmonyLib;
using NodeCanvas.Framework;
using NunMP.Net;
using UnityEngine;

namespace NunMP.Sync
{
    public enum Ev : byte { Noise = 2, BedHide = 30, FlipBed = 31, Alarm = 32, Gunshot = 33, Whistle = 34, Pulled = 35 }

    public class Targets : MonoBehaviour
    {
        public const byte LocalSlot = 255;
        public static byte Current = LocalSlot;
        static bool gotOne; static byte dropped; static float droppedUntil, droppedNear = 8f;
        public static bool Dropped(byte slot) => slot == dropped && Time.time < droppedUntil && Dist(slot) > droppedNear;
        static float lastSpot = -99;
        public static float SeenAgo => Time.time - lastSpot;
        static Blackboard bb;
        static Transform localPlayer, localHit;
        static byte applied = LocalSlot;

        public static bool HostMP => Session.IsHost && GameFlow.InGame && !NunMode.Active;
        public static Dummy CurDummy => Current != LocalSlot && PlayerSync.Puppets.TryGetValue(Current, out var p) && p ? p.Dummy : null;
        public static IEnumerable<Dummy> Dummies => PlayerSync.Puppets.Values.Where(p => p && p.Dummy != null && p.Dummy.Eligible).Select(p => p.Dummy);

        public static void Init()
        {
            Session.HostChanged += HostChanged;
            Message.HumanoidEvents.DamageEvent += (hit, pt, n, amount) =>
            {
                if (GameFlow.InGame && hit && PlayerSync.Local && hit == PlayerSync.Local.transform) Plugin.Log.LogInfo($"local player damaged {amount}");
            };
            Message.Detectable.NoiseMadeEvent += (pos, radius) =>
            {
                if (!GameFlow.InGame || Session.IsHost || relaying || WorldSync.Applying) return;
                Session.Broadcast(Msg.Event, w => { w.Write((byte)Ev.Noise); w.Write(pos.x); w.Write(pos.y); w.Write(pos.z); w.Write(radius); }, true);
            };
            MessagesGranny.AlarmAlertEvent += from =>
            {
                if (!GameFlow.InGame || relaying || WorldSync.Applying || !from) return;
                var pos = from.position;
                if (from.GetComponent<RevolverInteractable>()) Session.Broadcast(Msg.Event, w => { w.Write((byte)Ev.Gunshot); w.Write(pos.x); w.Write(pos.y); w.Write(pos.z); }, true);
                if (!Session.IsHost) Session.Broadcast(Msg.Event, w => { w.Write((byte)Ev.Alarm); w.Write(pos.x); w.Write(pos.y); w.Write(pos.z); }, true);
            };
            MessagesGranny.HidingPlayerEvent += (killerPt, bed) =>
            {
                if (!GameFlow.InGame) return;
                var id = WorldSync.Id(bed ? bed.GetComponent<HideBedInteractable>() : null) ?? "";
                myBed = id;
                if (Session.IsHost) return;
                Session.Broadcast(Msg.Event, w => { w.Write((byte)Ev.BedHide); w.Write(id); }, true);
            };
            MessagesGranny.HideExitEvent += () =>
            {
                myBed = "";
                if (!GameFlow.InGame || Session.IsHost) return;
                Session.Broadcast(Msg.Event, w => { w.Write((byte)Ev.BedHide); w.Write(""); }, true);
            };
            Session.On(Msg.Event, (slot, r) =>
            {
                if (!GameFlow.InGame) return;
                var ev = (Ev)r.ReadByte();
                switch (ev)
                {
                    case Ev.BedHide:
                        {
                            var id = r.ReadString();
                            if (!Session.IsHost || !PlayerSync.Puppets.TryGetValue(slot, out var pp) || !pp || pp.Dummy == null) break;
                            var d = pp.Dummy;
                            d.Bed = id.Length > 0 ? WorldSync.Find<HideBedInteractable>(id) : null;
                            Plugin.Log.LogInfo($"slot {slot} {(d.Bed ? "hides under " + d.Bed.name : "left the bed")}");
                            break;
                        }
                    case Ev.FlipBed:
                        {
                            var bed = WorldSync.Find<HideBedInteractable>(r.ReadString());
                            float delay = r.ReadSingle(), dur = r.ReadSingle(); byte prey = r.ReadByte();
                            if (!Events.CatchingUp) Beds.Flipped(bed, prey, delay);
                            if (!Session.IsHost && bed) MessagesGranny.FlipBedEvent?.Invoke(bed.transform, delay, dur);
                            break;
                        }
                    case Ev.Alarm:
                        {
                            var ap = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                            if (!Session.IsHost) break;
                            if (!alarmPt) alarmPt = new GameObject("NunMP alarm").transform;
                            alarmPt.position = ap; relaying = true;
                            try { MessagesGranny.AlarmAlertEvent?.Invoke(alarmPt); } finally { relaying = false; }
                            break;
                        }
                    case Ev.Pulled:
                        {
                            byte who = r.ReadByte(); var to = (PlayerStates.States)r.ReadByte();
                            if (who != Session.MySlot || !PlayerSync.Local || Events.CatchingUp) break;
                            Plugin.Log.LogInfo($"she pulls me out: {to}"); PlayerSync.Local.playerStates.ChangeState(to);
                            break;
                        }
                    case Ev.Gunshot: Gunshot(new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle())); break;
                    case Ev.Noise:
                        var pos = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); var rad = r.ReadSingle();
                        if (Session.IsHost) { if (Time.time > nextNoiseLog) { nextNoiseLog = Time.time + 2; Plugin.Log.LogInfo($"client noise r={rad:0.0} at {pos}"); } relaying = true; try { Message.Detectable.NoiseMadeEvent?.Invoke(pos, rad); } finally { relaying = false; } }
                        break;
                }
            });
        }
        static string myBed = "";
        static void HostChanged()
        {
            if (!GameFlow.InGame) return;
            if (Session.IsHost) { foreach (var p in PlayerSync.Puppets.Values) if (p && p.Dummy == null) p.Dummy = Dummy.Attach(p); }
            else if (myBed != "") Session.Broadcast(Msg.Event, w => { w.Write((byte)Ev.BedHide); w.Write(myBed); }, true);
        }
        static bool relaying;
        static Transform alarmPt;

        static void Gunshot(Vector3 at)
        {
            var gun = Resources.FindObjectsOfTypeAll<RevolverInteractable>().FirstOrDefault(g => g.gameObject.scene.IsValid());
            var clip = gun && gun.gunshotAudio ? gun.gunshotAudio.clip : null;
            if (!clip) return;
            var go = new GameObject("NunMP gunshot"); go.transform.position = at;
            var a = go.AddComponent<AudioSource>();
            a.clip = clip; a.spatialBlend = 1; a.minDistance = 4; a.maxDistance = 60; a.outputAudioMixerGroup = gun.gunshotAudio.outputAudioMixerGroup;
            a.Play(); Object.Destroy(go, clip.length + 0.5f);
        }
        static float nextNoiseLog;

        public static void Spotted(List<byte> seen)
        {
            if (seen.Count == 0) return;
            lastSpot = Time.time;
            if (seen.Contains(Current)) return;
            Current = seen.OrderBy(Dist).First();
            Apply();
        }

        static float Dist(byte slot)
        {
            var k = NunSync.Killer;
            if (!k) return 0;
            if (slot == LocalSlot) return localPlayer ? Vector3.Distance(k.transform.position, localPlayer.position) : 999;
            return PlayerSync.Puppets.TryGetValue(slot, out var p) && p ? Vector3.Distance(k.transform.position, p.transform.position) : 999;
        }

        public static string Debug => !HostMP ? "" :
            $"target={(Current == LocalSlot ? "host" : "slot " + Current)} engaged={Engaged} spot={Time.time - lastSpot:0}s ago host={Dist(LocalSlot):0.0}m " +
            string.Join(" ", PlayerSync.Puppets.Values.Where(p => p && p.Dummy != null).Select(p => $"s{p.Slot}={Dist(p.Slot):0.0}m{(p.Dummy.Eligible ? "" : "(x)")} f={p.Flags}")) +
            " | " + SensePatches.LastSight;

        public static bool LocalEligible => PlayerSync.Local && PlayerSync.Local.health && PlayerSync.Local.health.isAlive() && !LivesSync.Spectating && !Down.Active;

        public static bool CanBeHunted(byte slot) => slot == LocalSlot ? LocalEligible : PlayerSync.Puppets.TryGetValue(slot, out var p) && p && p.Dummy != null && p.Dummy.Eligible;
        static bool Var(string name) { var v = bb ? bb.GetVariable<bool>(name) : null; return v != null && v.value; }
        public static bool Engaged => Var("IgnoreSight") || Var("CanAttack");

        void Update()
        {
            if (!HostMP || !NunSync.Killer) { bb = null; Current = applied = LocalSlot; return; }
            if (!bb)
            {
                bb = NunSync.Killer.GetComponent<Blackboard>();
                localPlayer = bb.GetVariable<Transform>("Player").value;
                localHit = bb.GetVariable<Transform>("Hit Target for killer").value;
            }
            Memory.Tick(); Stalk.Tick(); Mercy.Tick(); Vents.Tick(); Stride.Tick();
            foreach (var p in PlayerSync.Puppets.Values) if (p && p.Dummy != null) p.Dummy.Crouch((p.Flags & PlayerFlags.Hiding) != 0);
            bool valid = Current == LocalSlot ? LocalEligible : CurDummy != null && CurDummy.Eligible;
            if (!valid && Engaged && Gap(Current) < 5f) gotOne = true;
            if (!valid && Engaged && (Current == LocalSlot ? Down.Active : CurDummy != null && (CurDummy.P.Flags & PlayerFlags.Down) != 0) && !Crawl.Active) LeaveThem();
            if (gotOne) { gotOne = false; if (PlayerSync.Puppets.Count > 0) Mercy.Start(); }
            if (!valid || !Engaged && SeenAgo > 0.6f)
            {
                var all = Dummies.Select(d => d.Slot).ToList();
                if (LocalEligible) all.Add(LocalSlot);
                if (all.Count > 0)
                {
                    var near = all.OrderBy(Dist).First();
                    if (!valid || Dist(near) < 1.5f || Dist(near) < Dist(Current) - 2f) Current = near;
                }
            }
            Apply();
        }

        public static float Gap(byte slot) => Dist(slot);
        public static bool Hopeless(float far) => NunSync.Fsm && NunSync.Fsm.graph is NodeCanvas.StateMachines.FSM g && g.currentState != null && g.allNodes.IndexOf(g.currentState) is int n && n >= 28 && n <= 37 && n != 35 && n != 36 && Dist(Current) > far;
        public static void EndChase()
        {
            if (!bb || !NunSync.Fsm) return; bool was = Engaged || Var("Jumpscared");
            bb.SetValue("CanAttack", false); bb.SetValue("IgnoreSight", false);
            if (was) NunSync.Fsm.SendEvent("StopChase");
        }
        public static bool Scaring => Var("Jumpscared");
        public static void GiveUp(string why, Vector3? at = null)
        {
            var spot = bb ? bb.GetVariable<Transform>("Target")?.value : null;
            Plugin.Log.LogInfo($"nun {why}: lets {(Current == LocalSlot ? "host" : "slot " + Current)} go");
            Leave(at ?? (spot ? spot.position : NunSync.Killer.transform.position), 254); droppedNear = 3f;
        }
        public static void Leave(Vector3 at, byte who)
        {
            var spot = bb.GetVariable<Transform>("Target")?.value; if (spot) spot.position = at;
            dropped = Current; droppedUntil = Time.time + 12f; droppedNear = 8f;
            if (!(NunSync.Fsm.graph is NodeCanvas.StateMachines.FSM g)) return;
            if (who != 254 && CanBeHunted(who)) { Current = who; lastSpot = Time.time; Apply(); g.TriggerState("Chase"); return; }
            EndChase();
            g.TriggerState("Goto Last Visible Pt");
        }

        static void LeaveThem()
        {
            var fsm = NunSync.Fsm; if (!fsm || !(fsm.graph is NodeCanvas.StateMachines.FSM g)) return;
            var spot = bb.GetVariable<Transform>("Target")?.value; var body = Current == LocalSlot ? localPlayer : CurDummy.Root;
            if (spot && body) spot.position = body.position;
            EndChase();
            if (Mercy.Start()) Pace.GoAway("has beaten somebody down"); else g.TriggerState("Goto Last Visible Pt");
            Plugin.Log.LogInfo("nun leaves the one she beat down");
        }

        static string Why() => $"{(Engaged ? "engaged" : "free")} host {(LocalEligible ? Dist(LocalSlot) : -1):0} " + string.Join(" ", PlayerSync.Puppets.Keys.Select(k => $"s{k} {(CanBeHunted(k) ? Dist(k) : -1):0}")) + (Plugin.Dev ? " " + string.Join("<", new System.Diagnostics.StackTrace().GetFrames().Skip(2).Take(4).Select(f => f.GetMethod().Name)) : "");
        static void Apply()
        {
            if (Current == applied || !bb) return;
            var d0 = CurDummy;
            bb.SetValue("Player", d0 != null ? d0.Root : localPlayer);
            bb.SetValue("Hit Target for killer", d0 != null ? d0.Head : localHit);
            applied = Current;
            Plugin.Log.LogInfo("nun target -> " + (d0 != null ? "slot " + Current : "host") + $" [{Why()}]");
        }
    }

    public class Dummy
    {
        public byte Slot;
        public Puppet P;
        public Transform Root, Head, Sight;
        public Transform[] Points;
        public Collider Col, Body;
        public Detectable.SightDetectable Sd;
        float nextScan;
        public bool Eligible => (P.Flags & (PlayerFlags.Dead | PlayerFlags.Down)) == 0 && !LivesSync.Out.Contains(Slot);
        public HideBedInteractable Bed;
        static readonly float[] standY = { 0.9f, 1.3f, 1.3f };
        public void Crouch(bool low) { if (Points == null) return; for (int i = 0; i < Points.Length; i++) { var lp = Points[i].localPosition; lp.y = low ? 0.25f : standY[i]; Points[i].localPosition = lp; } }
        public bool Flag(ushort f) => (P.Flags & f) != 0;

        public static Dummy Attach(Puppet p)
        {
            int layer = LayerMask.NameToLayer("Player");
            var d = new Dummy { Slot = p.Slot, P = p, Root = p.transform };
            d.Sight = new GameObject("sight").transform;
            d.Sight.SetParent(p.transform, false);
            d.Sight.localPosition = new Vector3(0, 0.9f, 0);
            d.Sight.gameObject.layer = layer;
            var c = d.Sight.gameObject.AddComponent<CapsuleCollider>();
            c.isTrigger = true; c.radius = 0.35f; c.height = 1.8f;
            d.Col = c; d.Body = Strike.Body(p.transform);
            d.Head = new GameObject("head").transform;
            d.Head.SetParent(p.transform, false);
            d.Head.localPosition = new Vector3(0, 1.6f, 0);
            int camLayer = LayerMask.NameToLayer("CameraTrigger");
            d.Points = new[] { new Vector3(0, 0.9f, 0), new Vector3(0.1f, 1.3f, 0), new Vector3(-0.1f, 1.3f, 0) }.Select((lp, i) =>
            {
                var t = new GameObject("sightpt" + i).transform;
                t.SetParent(p.transform, false); t.localPosition = lp; t.gameObject.layer = camLayer;
                var s = t.gameObject.AddComponent<SphereCollider>(); s.radius = 0.15f; s.isTrigger = true;
                return t;
            }).ToArray();
            var sdGo = new GameObject("sd"); sdGo.transform.SetParent(p.transform, false);
            sdGo.SetActive(false);
            d.Sd = sdGo.AddComponent<Detectable.SightDetectable>();
            d.Sd.SightColliders = d.Points;
            return d;
        }

        public void Tick()
        {
            if (Time.time < nextScan) return;
            nextScan = Time.time + 0.25f;
            Sd.Illumination = 0;
            Message.Detectable.IlluminationScanEvent?.Invoke(Sd);
        }
    }

    static class SensePatches
    {
        static readonly List<byte> seen = new List<byte>();
        public static string LastSight = "sight never checked";
        static int calls;

        static readonly Dictionary<byte, float> noticing = new Dictionary<byte, float>();
        static LayerMask lighterMask, darkMask; static bool haveMasks;
        public static string Masks => $"{haveMasks} light={Names(lighterMask)} dark={Names(darkMask)}";
        static string Names(int m) => string.Join(",", Enumerable.Range(0, 32).Where(i => (m >> i & 1) == 1).Select(LayerMask.LayerToName));

        [HarmonyPatch(typeof(Humanoid.Agent.EnemyHunter.Tasks.CanSeeSightDetectable), "OnCheck")]
        internal static class Sight
        {
            static byte held; static float heldAt, tempted, nextSwap;
            public static float LostFor => held == Targets.Current ? Time.time - heldAt : 99;
            const float Hold = 1.5f, Beside = 2.5f;
            static bool Closer(byte slot) { float a = Targets.Gap(slot), b = Targets.Gap(Targets.Current); return a < Beside && b > 5f || a + 3f < b * 0.75f; }
            static bool Prefix(Humanoid.Agent.EnemyHunter.Tasks.CanSeeSightDetectable __instance, ref bool __result)
            {
                if (!Targets.HostMP || !NunSync.Killer || !__instance.agent || !__instance.agent.IsChildOf(NunSync.Killer.transform)) return true;
                if (PlayerSync.Puppets.Count == 0) { if (!Vents.LetsBe(Targets.LocalSlot)) return true; __result = false; return false; }
                __result = false;
                bool searching = __instance.Ignore.name == "IgnoreSight";
                if (__instance.Ignore.value || __instance.IgnoreDebug.value) { if (searching) noticing.Clear(); return false; }
                seen.Clear();
                if (searching)
                {
                    if (Targets.LocalEligible) Notice(__instance, Targets.LocalSlot, null);
                    foreach (var d in Targets.Dummies) Notice(__instance, d.Slot, d);
                    if (seen.Count > 0) noticing.Clear();
                }
                else
                {
                    if (Memory.Due)
                    {
                        bool beside = false;
                        if (Targets.Current != Targets.LocalSlot && Targets.LocalEligible && Look(__instance, null)) { Memory.See(Targets.LocalSlot, PlayerSync.Local.transform.position); if (!Vents.LetsBe(Targets.LocalSlot) && !Targets.Dropped(Targets.LocalSlot) && Closer(Targets.LocalSlot)) { beside = true; seen.Add(Targets.LocalSlot); } }
                        foreach (var d in Targets.Dummies) if (d.Slot != Targets.Current && Look(__instance, d)) { Memory.See(d.Slot, d.Root.position); if (!Vents.LetsBe(d.Slot) && !Targets.Dropped(d.Slot) && Closer(d.Slot)) { beside = true; seen.Add(d.Slot); } }
                        tempted = beside ? tempted + 0.2f : 0;
                        if (tempted >= 0.6f && Time.time > nextSwap) { tempted = 0; nextSwap = Time.time + 6f; Plugin.Log.LogInfo("nun takes the one who is closer"); Targets.Spotted(seen); __result = true; return false; }
                        seen.Clear();
                    }
                    if (held != Targets.Current) { held = Targets.Current; heldAt = Time.time; }
                    if (Look(__instance, Targets.CurDummy)) { heldAt = Time.time; __result = true; return false; }
                    if (Time.time - heldAt < Hold && Targets.CanBeHunted(held)) return false;
                    if (Targets.Current != Targets.LocalSlot && Targets.LocalEligible && !Targets.Dropped(Targets.LocalSlot) && !Vents.LetsBe(Targets.LocalSlot) && Near(Targets.LocalSlot) && Look(__instance, null)) seen.Add(Targets.LocalSlot);
                    foreach (var d in Targets.Dummies) if (d.Slot != Targets.Current && !Targets.Dropped(d.Slot) && !Vents.LetsBe(d.Slot) && Near(d.Slot) && Look(__instance, d)) seen.Add(d.Slot);
                }
                Targets.Spotted(seen);
                __result = seen.Count > 0;
                return false;
            }

            static void Notice(Humanoid.Agent.EnemyHunter.Tasks.CanSeeSightDetectable t, byte slot, Dummy d)
            {
                bool lit = d == null ? PlayerSync.LocalLit : d.Flag(PlayerFlags.Light) || d.Flag(PlayerFlags.Lighter);
                var bb = NunSync.Killer.GetComponent<GraphOwner>().graph.blackboard;
                var dv = bb.GetVariable<float>(lit ? "sightDelay_Light" : "sightDelay");
                float need = dv != null ? dv.value : t.delayToSpot.value;
                if (Stalk.LetsBe(slot) || Vents.LetsBe(slot) || Targets.Dropped(slot) || Mercy.LetsBe(Targets.Gap(slot)) || !Look(t, d)) { noticing.Remove(slot); return; }
                noticing.TryGetValue(slot, out var had);
                noticing[slot] = had += Time.deltaTime;
                LastSight = $"slot {(d == null ? "host" : slot.ToString())} lit={lit} {had:0.00}/{need:0.00}s calls={++calls}";
                if (had >= need) { seen.Add(slot); Plugin.Log.LogInfo($"nun noticed {(d == null ? "host" : "slot " + slot)} after {had:0.00}s (lit={lit}, needs {need:0.00}s)"); }
            }

            static readonly int points = 1 << LayerMask.NameToLayer("CameraTrigger");
            static bool Walled(Vector3 from, Transform her, Vector3 eye, int mask) => Physics.Linecast(from, her.position + eye, out var h, mask & ~points, QueryTriggerInteraction.Ignore) && !h.collider.transform.IsChildOf(her);
            static bool Near(byte slot) => Targets.Gap(slot) < Mathf.Max(20f, Targets.Gap(Targets.Current));
            static bool Look(Humanoid.Agent.EnemyHunter.Tasks.CanSeeSightDetectable t, Dummy d)
            {
                var a = t.agent;
                var me = t.SightDetectableTarget.value;
                if (d == null && !me) return false;
                var at = d == null ? me.transform.position : d.Sight.position;
                if (Vector3.Distance(a.position, at) < t.awarnessDistance.value) return true;
                if (Vector3.Angle(at - a.position, a.forward) >= t.viewAngle.value) return false;
                bool lighter = d == null ? PlayerSync.LocalLighter : d.Flag(PlayerFlags.Lighter);
                int mask = haveMasks ? (lighter ? lighterMask : darkMask).value : t.sightLayers.value.value;
                foreach (var pt in d == null ? me.SightColliders : d.Points)
                    if (Physics.Linecast(a.position + t.offsetAgent, pt.position + t.offsetTarget, out var hit, mask) && hit.collider.transform == pt && !Walled(pt.position, a, t.offsetAgent, mask)) return true;
                return false;
            }
        }

        [HarmonyPatch(typeof(NodeCanvas.Tasks.Conditions.CheckDistanceToGameObject), "OnCheck")]
        static class Near
        {
            static void Postfix(NodeCanvas.Tasks.Conditions.CheckDistanceToGameObject __instance, ref bool __result)
            {
                var d = Targets.HostMP ? Targets.CurDummy : null;
                if (d == null || !PlayerSync.Local || __instance.checkTarget.value != PlayerSync.Local.gameObject || !NunSync.Killer || !__instance.agent.IsChildOf(NunSync.Killer.transform)) return;
                __result = ParadoxNotion.OperationTools.Compare(Vector3.Distance(__instance.agent.position, d.Root.position), __instance.distance.value, __instance.checkType, __instance.floatingPoint);
            }
        }

        [HarmonyPatch(typeof(FirstPersonController), nameof(FirstPersonController.CheckIfPlayerCrouching))]
        static class CrouchAsk
        {
            static void Postfix(ref bool __result)
            {
                var d = Targets.HostMP ? Targets.CurDummy : null;
                if (d != null && NunSync.Killer && WorldSync.RunningOwner == NunSync.Killer) __result = d.Flag(PlayerFlags.Crouch);
            }
        }

        [HarmonyPatch(typeof(Humanoid.Agent.EnemyHunter.Tasks.PickHidePt), "OnExecute")]
        static class HideSpot
        {
            static void Postfix(Humanoid.Agent.EnemyHunter.Tasks.PickHidePt __instance)
            {
                var d = Targets.HostMP ? Targets.CurDummy : null;
                if (d == null || __instance.HideType.value != Humanoid.Agent.EnemyHunter.Tasks.HideType.CloseToPlayer) return;
                var near = __instance.HidePtSceneOrdered_READONLY.value.OrderBy(p => (p.transform.position - d.Root.position).sqrMagnitude).Take(3).ToList();
                if (near.Count > 0) __instance.SaveAs.value = near[Random.Range(0, near.Count)].transform;
            }
        }

        [HarmonyPatch(typeof(Humanoid.Agent.Tasks.CanSeeTarget), "OnCheck")]
        static class SeeTarget
        {
            static void Postfix(Humanoid.Agent.Tasks.CanSeeTarget __instance, ref bool __result)
            {
                var d = Targets.HostMP ? Targets.CurDummy : null;
                var of = __instance.target.value;
                if (d == null || !of || !of.IsChildOf(d.Root) && !(PlayerSync.Local && of.IsChildOf(PlayerSync.Local.transform))) return;
                var a = __instance.agent;
                var tp = d.Sight.position;
                float dist = Vector3.Distance(a.position, tp);
                __result = dist < __instance.awarnessDistance.value ||
                    (dist <= __instance.maxDistance.value && Vector3.Angle(tp - a.position, a.forward) < __instance.viewAngle.value &&
                     Physics.Linecast(a.position + __instance.offsetAgent, tp + __instance.offsetTarget, out var hit) && (hit.collider == d.Col || hit.collider == d.Body));
            }
        }

        [HarmonyPatch(typeof(Humanoid.Agent.EnemyHunter.Tasks.CheckIlluminationSightDetectabke), "OnCheck")]
        static class Illum
        {
            static void Postfix(Humanoid.Agent.EnemyHunter.Tasks.CheckIlluminationSightDetectabke __instance, ref bool __result)
            {
                var d = Targets.HostMP ? Targets.CurDummy : null;
                if (d == null) return;
                d.Tick();
                var dist = Vector3.Distance(__instance.agent.position, d.Sight.position);
                __result = d.Sd.Illumination > __instance.SightCurve.value.Evaluate(dist / __instance.SightDistanceMax.value);
            }
        }

        [HarmonyPatch(typeof(Humanoid.Agent.EnemyHunter.Tasks.IsOnCamera), "OnCheck")]
        static class OnCam
        {
            static void Postfix(ref bool __result)
            {
                var d = Targets.HostMP ? Targets.CurDummy : null;
                if (d != null) __result = d.Flag(PlayerFlags.SeesNun);
            }
        }

        [HarmonyPatch(typeof(GrannyClone.Tasks.PlayerCrouchingCheck), "OnExecute")]
        static class Crouch
        {
            static void Postfix(GrannyClone.Tasks.PlayerCrouchingCheck __instance)
            {
                var d = Targets.HostMP ? Targets.CurDummy : null;
                if (d != null) __instance.AttackStoppingDistanceVar.value = d.Flag(PlayerFlags.Crouch) ? __instance.CrouchStoppingDist : __instance.StandStoppingDist;
            }
        }

        [HarmonyPatch(typeof(GrannyClone.Tasks.PlayerInVentCheck), "OnExecute")]
        static class Vent
        {
            static void Postfix(GrannyClone.Tasks.PlayerInVentCheck __instance)
            {
                var d = Targets.HostMP ? Targets.CurDummy : null;
                if (d != null) __instance.ventStatus.value = d.Flag(PlayerFlags.InVent);
            }
        }

        [HarmonyPatch(typeof(GrannyClone.Tasks.LighterCheck), "OnExecute")]
        static class Lighter
        {
            static void Postfix(GrannyClone.Tasks.LighterCheck __instance)
            {
                lighterMask = __instance.onLighter; darkMask = __instance.offLighter; haveMasks = true;
                var d = Targets.HostMP ? Targets.CurDummy : null;
                if (d == null) return;
                var lighter = d.Flag(PlayerFlags.Lighter);
                __instance.LighterStatus.value = lighter || d.Flag(PlayerFlags.Light);
                __instance.SightLayers.value = lighter ? __instance.onLighter : __instance.offLighter;
            }
        }

        [HarmonyPatch(typeof(GrannyClone.Tasks.UnderBedHidingCheck), "OnExecute")]
        static class Bed
        {
            static void Postfix(GrannyClone.Tasks.UnderBedHidingCheck __instance)
            {
                var d = Targets.HostMP ? Targets.CurDummy : null;
                if (d == null) return;
                bool under = d.Bed && (d.P.Flags & PlayerFlags.Hiding) != 0;
                __instance.isUnderBed.value = under;
                if (under) { __instance.KillerPt.value = d.Bed.killerPt; __instance.BedPlayerHidingUnder.value = d.Bed.transform; }
            }
        }

        [HarmonyPatch(typeof(GrannyClone.Tasks.PlayerStateChange), "OnExecute")]
        static class PullOut
        {
            static bool Prefix(GrannyClone.Tasks.PlayerStateChange __instance)
            {
                if (!Targets.HostMP || !NunSync.Killer) return true;
                var by = __instance.ownerSystem?.agent; if (!by || !by.transform.IsChildOf(NunSync.Killer.transform)) return true;
                var d = Targets.CurDummy; if (d == null) return true;
                byte slot = d.P.Slot; var to = __instance.newState;
                Plugin.Log.LogInfo($"she pulls slot {slot} out: {to}");
                Session.Broadcast(Msg.Event, w => { w.Write((byte)Ev.Pulled); w.Write(slot); w.Write((byte)to); }, true);
                __instance.EndAction(true); return false;
            }
        }

        [HarmonyPatch(typeof(GrannyClone.Tasks.FlipBed), "OnExecute")]
        static class FlipHook
        {
            static void Prefix(GrannyClone.Tasks.FlipBed __instance)
            {
                if (!Targets.HostMP) return;
                var bed = __instance.BedToFlip.value;
                var id = WorldSync.Id(bed ? bed.GetComponent<HideBedInteractable>() : null);
                if (id == null) return;
                float delay = __instance.Delay.value, dur = __instance.Duration.value;
                byte prey = Targets.Current == Targets.LocalSlot ? Session.MySlot : Targets.Current;
                Plugin.Log.LogInfo("nun flips " + bed.name);
                Session.Broadcast(Msg.Event, w => { w.Write((byte)Ev.FlipBed); w.Write(id); w.Write(delay); w.Write(dur); w.Write(prey); }, true);
                Beds.Flipped(bed.GetComponent<HideBedInteractable>(), prey, delay);
            }
        }
    }
}
