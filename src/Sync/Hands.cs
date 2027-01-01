using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DG.Tweening;
using GrannyClone;
using GrannyClone.Tasks;
using HarmonyLib;
using NodeCanvas.Framework;
using NunMP.Net;
using UnityEngine;

namespace NunMP.Sync
{
    public class Hands : MonoBehaviour
    {
        const byte TurnEv = 64; public const byte LeaveEv = 65;
        const float Same = 2f; const int None = 999;

        struct Use { public byte slot; public int state; public float t; }
        struct Out { public bool solved; public int hour; public float minutes; }
        static readonly Dictionary<GameObject, Use> theirs = new Dictionary<GameObject, Use>(), mine = new Dictionary<GameObject, Use>();
        static readonly Dictionary<GameObject, Out> leave = new Dictionary<GameObject, Out>();
        static readonly Dictionary<GameObject, bool> kinds = new Dictionary<GameObject, bool>();
        static readonly HashSet<ClockTurn> watched = new HashSet<ClockTurn>();
        static readonly Regex ByHand = new Regex("RewiredCheckButton|CheckKeyboardInput|CheckButtonInput|ClockTurn|StartLockPicking");
        static float nextTurn, sentMinutes, search; static int sentHour; static bool ready;
        static readonly Dictionary<PickLock, Out> turns = new Dictionary<PickLock, Out>();

        public static string Debug => $"mine=[{string.Join(", ", mine.Keys.Where(g => g).Select(g => g.name))}] theirs=[{string.Join(", ", theirs.Where(k => k.Key).Select(k => $"{k.Key.name}:{k.Value.slot}"))}] leave=[{string.Join(", ", leave.Keys.Where(g => g).Select(g => g.name))}] watched={watched.Count} turns=[{string.Join(", ", turns.Where(k => k.Key).Select(k => $"{k.Value.minutes:0}/{k.Value.hour}"))}] by itself={Rules.AutoPick} ready={ready}";

        public static void Init()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, _) => { theirs.Clear(); mine.Clear(); leave.Clear(); kinds.Clear(); watched.Clear(); turns.Clear(); ends.Clear(); ready = false; };
            Session.On(Msg.Event, (slot, r) =>
            {
                var ev = r.ReadByte();
                if (ev != TurnEv && ev != LeaveEv || !GameFlow.InGame) return;
                var si = WorldSync.Find<StateInteractable>(r.ReadString()); if (!si) return;
                var go = si.gameObject; var x = new Out { hour = r.ReadInt32(), minutes = r.ReadSingle() };
                if (ev == TurnEv && go.GetComponent<PickLock>() is PickLock lk && lk) { Follow(lk, x); return; }
                if (ev == TurnEv) { foreach (var c in watched) if (Of(c) == go) Turn(c, x, true); return; }
                x.solved = r.ReadBoolean(); byte who = r.ReadByte();
                if (mine.ContainsKey(go) || !theirs.TryGetValue(go, out var u) || u.slot != who) return;
                Left(si, x, who != slot);
            });
        }

        public static Vector3 Face(PickLock k) => (k.resetLockpickPt.position - k.placeLockpickPt.position).normalized;
        public static PickLock Lock(byte slot)
        {
            foreach (var u in theirs) if (u.Value.slot == slot && u.Key && u.Key.activeInHierarchy && !leave.ContainsKey(u.Key) && u.Key.GetComponent<PickLock>() is PickLock k && k) return k;
            return null;
        }
        static void Follow(PickLock k, Out x)
        {
            if (!theirs.ContainsKey(k.gameObject)) return;
            bool had = turns.TryGetValue(k, out var o) && o.hour != None, has = x.hour != None; turns[k] = x;
            if (had && !has) k.BreakAudio.Play(); k.lockpick.gameObject.SetActive(has);
        }
        static void Picking()
        {
            float ease = 1 - Mathf.Exp(-12f * Time.deltaTime);
            if (turns.Count > 0) foreach (var t in turns.ToList())
            {
                var k = t.Key; if (!k || !theirs.ContainsKey(k.gameObject)) { turns.Remove(k); continue; }
                if (t.Value.hour == None) continue;
                k.lockpick.localEulerAngles = new Vector3(0, 0, Mathf.LerpAngle(k.lockpick.localEulerAngles.z, t.Value.minutes, ease));
                var c = k.lockCylinder.localEulerAngles; k.lockCylinder.localEulerAngles = new Vector3(c.x, c.y, Mathf.LerpAngle(c.z, t.Value.hour, ease));
            }
            ready = false; PickLock mineK = null; foreach (var g in mine.Keys) if (g && g.GetComponent<PickLock>() is PickLock q && q) mineK = q;
            if (!mineK) { search = 0; return; }
            bool up = mineK.lockpick.gameObject.activeSelf; var e = mineK.lockpick.localEulerAngles; search = up ? search + Time.deltaTime : 0;
            if (Rules.AutoPick && search > 0.7f)
            {
                float to = mineK.solveAngle + (mineK.solveAngle > 180f ? -0.2f : 0.2f) * mineK.solveRange; ready = Mathf.Abs(e.z - mineK.solveAngle) < mineK.solveRange * 0.6f;
                if (!ready) mineK.lockpick.localEulerAngles = new Vector3(e.x, e.y, Mathf.MoveTowardsAngle(e.z, to, Time.deltaTime * 150f * (0.3f + Mathf.Abs(Mathf.Sin(search * 4f)))));
            }
            int h = up ? Mathf.RoundToInt(Mathf.DeltaAngle(0, mineK.lockCylinder.localEulerAngles.z)) : None; float m = mineK.lockpick.localEulerAngles.z;
            if (Time.unscaledTime < nextTurn || h == sentHour && Mathf.Abs(Mathf.DeltaAngle(m, sentMinutes)) < 1f) return;
            var id = WorldSync.Id(mineK.GetComponent<StateInteractable>()); if (id == null) return;
            nextTurn = Time.unscaledTime + 0.12f; sentHour = h; sentMinutes = m;
            Session.Broadcast(Msg.Event, w => { w.Write(TurnEv); w.Write(id); w.Write(h); w.Write(m); }, true);
        }
        public static float Axis(Rewired.Player p, string name) => !Rules.AutoPick ? p.GetAxis(name) : ready && name == "Move Horizontal" ? 1f : 0f;

        static GameObject Of(Task t) => t.ownerSystem?.agent ? t.ownerSystem.agent.gameObject : null;
        public static bool Kind(GameObject go)
        {
            if (kinds.TryGetValue(go, out var k)) return k;
            var o = go.GetComponent<GraphOwner>();
            return kinds[go] = o && o.graph && ByHand.IsMatch(o.graph.Serialize(false, new List<Object>()) ?? "");
        }

        public static void Begin(StateInteractable si, int state)
        {
            var go = si.gameObject; if (!Kind(go)) return;
            theirs.Remove(go); leave.Remove(go); mine[go] = new Use { slot = Session.MySlot, state = state, t = Time.time }; sentHour = -999;
        }

        public static bool Refuse(StateInteractable si, byte slot, int state)
        {
            var go = si.gameObject; if (!Kind(go)) return false;
            if (mine.TryGetValue(go, out var m))
            {
                if (m.state == state && Time.time - m.t < Same && Session.MySlot < slot) return true;
                mine.Remove(go); GiveWay();
            }
            else if (theirs.TryGetValue(go, out var u) && u.state == state && Time.time - u.t < Same && u.slot < slot) return true;
            leave.Remove(go); theirs[go] = new Use { slot = slot, state = state, t = Time.time };
            return false;
        }

        public static bool Idle(GameObject go) => !go.GetComponent<PickLock>() && go.GetComponent<GraphOwner>()?.graph is NodeCanvas.StateMachines.FSM f && f.currentState != null && f.currentState == f.primeNode;

        static void GiveWay()
        {
            var me = PlayerSync.Local; if (!me || Down.Active || LivesSync.Spectating) return;
            var cam = me.camera.transform; cam.DOKill(); me.camera.DOKill(); cam.localRotation = Quaternion.identity;
            me.playerStates.ChangeState(PlayerStates.States.Normal);
        }

        public static void LeaveAll()
        {
            foreach (var go in mine.Keys) if (go) leave[go] = default;
        }

        public static void Heard(GameObject go, string name)
        {
            var pk = go.GetComponent<PickLock>(); if (!pk || !theirs.ContainsKey(go)) return;
            if (name == "Solve") pk.UnlockAudio.Play();
            else if (name == "End") { pk.lockpick.gameObject.SetActive(false); theirs.Remove(go); }
        }
        public static bool IsMine(GameObject go) => mine.ContainsKey(go);
        public static void Said(GameObject go, string name) { if (name == "End" && mine.Remove(go)) leave.Remove(go); }

        static void Tell(GameObject go, Out x, byte who)
        {
            var id = WorldSync.Id(go.GetComponent<StateInteractable>()); if (id == null) return;
            Session.Broadcast(Msg.Event, w => { w.Write(LeaveEv); w.Write(id); w.Write(x.hour); w.Write(x.minutes); w.Write(x.solved); w.Write(who); }, true);
        }

        static void Left(StateInteractable si, Out x, bool gone)
        {
            var go = si.gameObject; WorldSync.Mark(go); leave[go] = x;
            if (!gone || !go.GetComponent<PickLock>()) return;
            Heard(go, "End"); leave.Remove(go);
            WorldSync.Applying = true; try { go.GetComponent<GraphOwner>()?.SendEvent("End"); } finally { WorldSync.Applying = false; }
            var it = si.ItemUsed; si.ItemUsed = null; if (!it) return;
            it.CantPickUp = false; it.isBusy = false; it.PlacedInPuzzle = null;
            var col = it.GetComponent<Collider>(); if (col) col.enabled = true;
        }

        void Update()
        {
            if (GameFlow.InGame) { Picking(); Winding(); }
            if (mine.Count > 0) foreach (var kv in mine.ToList()) if (!kv.Key || Time.time - kv.Value.t > 1.5f && Idle(kv.Key)) { mine.Remove(kv.Key); if (kv.Key) leave.Remove(kv.Key); }
            if (!Session.IsHost || theirs.Count == 0 || !GameFlow.InGame || Events.CatchingUp) return;
            foreach (var kv in theirs.ToList())
            {
                if (!kv.Key) { theirs.Remove(kv.Key); continue; }
                if (leave.ContainsKey(kv.Key) || Session.Peers.TryGetValue(kv.Value.slot, out var p) && p.Playing) continue;
                Plugin.Log.LogInfo($"slot {kv.Value.slot} left in the middle of {kv.Key.name}");
                var c = watched.FirstOrDefault(y => Of(y) == kv.Key); var x = new Out { hour = c?.hour ?? 0, minutes = c?.minutes ?? 0 };
                Tell(kv.Key, x, kv.Value.slot); Left(kv.Key.GetComponent<StateInteractable>(), x, true);
            }
        }

        public static bool Quit(Rewired.Player p, string button) =>
            p.GetButton(button) || leave.Count > 0 && mine.Keys.Any(g => g && leave.ContainsKey(g) && g.GetComponent<PickLock>());

        [HarmonyPatch(typeof(PickLock), nameof(PickLock.StartLockPicking))]
        static class Pick
        {
            static bool Prefix(PickLock __instance)
            {
                if (!theirs.ContainsKey(__instance.gameObject)) return true;
                __instance.InsertPickAudio.Play();
                __instance.lockpick.SetPosRotLocal(__instance.placeLockpickPt); __instance.lockpick.gameObject.SetActive(true);
                return false;
            }
        }

        static bool Theirs => WorldSync.RunningOwner && theirs.ContainsKey(WorldSync.RunningOwner);
        [HarmonyPatch(typeof(CombinationLock), nameof(CombinationLock.ActivatePuzzleMode))]
        static class Padlock { static bool Prefix(bool value) => !(value && Theirs); }
        [HarmonyPatch(typeof(MousePuzzleUIHandler), nameof(MousePuzzleUIHandler.ShowPuzzleUI))]
        static class Hint { static bool Prefix(bool value) => !(value && Theirs); }

        [HarmonyPatch]
        static class Keys_
        {
            static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                foreach (var t in new[] { typeof(NodeCanvas.Tasks.Conditions.RewiredCheckButton), typeof(NodeCanvas.Tasks.Conditions.CheckKeyboardInput), typeof(NodeCanvas.Tasks.Conditions.CheckButtonInput) })
                    yield return AccessTools.DeclaredMethod(t, "OnCheck");
            }
            static void Postfix(ConditionTask __instance, ref bool __result)
            {
                if (mine.Count == 0 && theirs.Count == 0) return;
                var go = Of(__instance); if (!go) return;
                if (theirs.ContainsKey(go))
                {
                    __result = leave.Remove(go);
                    if (__result) { theirs.Remove(go); WorldSync.Mark(go); }
                }
                else if (mine.ContainsKey(go))
                {
                    __result |= leave.ContainsKey(go);
                    if (!__result) return;
                    mine.Remove(go); leave.Remove(go); Tell(go, default, Session.MySlot);
                }
            }
        }

        static readonly Dictionary<Transform, Vector3> ends = new Dictionary<Transform, Vector3>();
        public static Transform Clock(byte slot, Vector3 from, out Vector3 outward, out Vector3 end)
        {
            outward = end = Vector3.zero;
            foreach (var c in watched)
            {
                var go = Of(c); var h = c.MinutesHand.value; if (!go || !h || !h.gameObject.activeInHierarchy || leave.ContainsKey(go) || !theirs.TryGetValue(go, out var u) || u.slot != slot) continue;
                outward = h.forward; outward.y = 0; outward.Normalize(); if (Vector3.Dot(outward, from - h.position) < 0) outward = -outward;
                end = h.TransformPoint(End(h)); return h;
            }
            return null;
        }
        static Vector3 End(Transform h)
        {
            if (ends.TryGetValue(h, out var e)) return e; float far = 0;
            foreach (var f in h.GetComponentsInChildren<MeshFilter>())
            {
                if (!f.sharedMesh) continue; var m = h.worldToLocalMatrix * f.transform.localToWorldMatrix; var b = f.sharedMesh.bounds;
                for (int i = 0; i < 6; i++) { var d = Vector3.zero; d[i / 2] = (i & 1) * 2 - 1; var p = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, d)); float l = new Vector2(p.x, p.y).sqrMagnitude; if (l > far) { far = l; e = p; } }
            }
            return ends[h] = new Vector3(e.x * 0.7f, e.y * 0.7f, e.z);
        }
        static void Winding()
        {
            float ease = 1 - Mathf.Exp(-14f * Time.deltaTime);
            foreach (var c in watched) if (Of(c) is GameObject go && go && theirs.ContainsKey(go) && !leave.ContainsKey(go)) Point(c, ease);
        }
        static void Point(ClockTurn c, float ease)
        {
            Transform m = c.MinutesHand.value, h = c.HoursHand.value; if (!m || !h) return;
            m.localEulerAngles = new Vector3(0f, 0f, Mathf.LerpAngle(m.localEulerAngles.z, 6f * c.minutes, ease)); h.localEulerAngles = new Vector3(0f, 0f, Mathf.LerpAngle(h.localEulerAngles.z, 30f * c.hour + 0.5f * c.minutes, ease));
        }
        static void Turn(ClockTurn c, Out x, bool sound)
        {
            bool moved = c.hour != x.hour || c.minutes != x.minutes; c.hour = x.hour; c.minutes = c.cachedMinutes = x.minutes;
            if (!sound) Point(c, 1);
            if (sound && moved && !c.WindupAudio.value.isPlaying) c.WindupAudio.value.Play();
        }

        [HarmonyPatch(typeof(ClockTurn), "OnExecute")]
        static class ClockBegin
        {
            static bool Prefix(ClockTurn __instance)
            {
                var go = Of(__instance); if (!go || !theirs.ContainsKey(go)) return true;
                watched.Add(__instance); return false;
            }
        }
        [HarmonyPatch(typeof(ClockTurn), "OnUpdate")]
        static class ClockHands
        {
            static bool Prefix(ClockTurn __instance)
            {
                var go = Of(__instance); if (!go) return true;
                if (watched.Contains(__instance))
                {
                    if (!leave.TryGetValue(go, out var x)) return false;
                    leave.Remove(go); theirs.Remove(go); WorldSync.Mark(go); Turn(__instance, x, false);
                    __instance.isSolved.value = x.solved; if (x.solved) __instance.ClickAudio.value.Play();
                    __instance.EndAction(); return false;
                }
                if (!mine.ContainsKey(go) || !leave.ContainsKey(go)) return true;
                if (MousePuzzleUIHandler.instance) MousePuzzleUIHandler.instance.ShowPuzzleUI(false);
                __instance.EndAction(true); return false;
            }
            static void Postfix(ClockTurn __instance)
            {
                if (Time.unscaledTime < nextTurn || sentHour == __instance.hour && sentMinutes == __instance.minutes) return;
                var go = Of(__instance); if (!go || !mine.ContainsKey(go)) return;
                var id = WorldSync.Id(go.GetComponent<StateInteractable>()); if (id == null) return;
                nextTurn = Time.unscaledTime + 0.12f; int h = sentHour = __instance.hour; float m = sentMinutes = __instance.minutes;
                Session.Broadcast(Msg.Event, w => { w.Write(TurnEv); w.Write(id); w.Write(h); w.Write(m); }, true);
            }
        }
        [HarmonyPatch(typeof(ClockTurn), "OnStop", new System.Type[0])]
        static class ClockEnd
        {
            static bool Prefix(ClockTurn __instance)
            {
                if (watched.Remove(__instance)) return false;
                var go = Of(__instance); if (!GameFlow.InGame || !go || !mine.Remove(go)) return true;
                leave.Remove(go); Tell(go, new Out { hour = __instance.hour, minutes = __instance.minutes, solved = __instance.isSolved.value }, Session.MySlot);
                return true;
            }
        }
    }
}
