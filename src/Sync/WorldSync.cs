using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GrannyClone;
using HarmonyLib;
using NodeCanvas;
using NodeCanvas.Framework;
using ParadoxNotion;
using NunMP.Net;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NunMP.Sync
{
    public enum WEv : byte { FsmEvent = 3, StateChange, Light, Glass, ItemTaken, ItemThrown, KillerEvent, Cabinet }

    public static class WorldSync
    {
        static readonly Dictionary<string, Component> byId = new Dictionary<string, Component>();
        static readonly Dictionary<Component, string> idOf = new Dictionary<Component, string>();
        static bool built;
        public static bool Built => built;
        public static GameObject RunningOwner => execOwners.Count > 0 ? execOwners.Peek() : null;
        static readonly Dictionary<string, Component> byName = new Dictionary<string, Component>();
        public static string Digest = ""; public static MoveInteractable[] Doors = new MoveInteractable[0];
        static float buildAt;

        public static bool Applying;
        public static int HookDepth, TaskDepth;
        static readonly Dictionary<GameObject, float> remoteCtx = new Dictionary<GameObject, float>();
        static readonly Stack<GameObject> execOwners = new Stack<GameObject>();
        static System.Action savedClear;

        public static bool IsTool(ItemInteractable it) => it.name.Contains("Flashlight");

        static readonly Regex LocalOnly = new Regex("Vent Death Acid|Killer(?! Hide Door)|CRT|Video_Cameras|Vhs|LoseLife|Death Scene|Intro Outro|Credits|CFV|Snapshot|Enter Building|Can Pass|Player Detect|Warp to|Ending [Tt]rigger|END Lid|RockingChair|EndTrigger|Scare|Ghost|Flashlight|Main menu|Bootup");

        public static void Init()
        {
            SceneManager.sceneLoaded += (s, _) => { built = false; byId.Clear(); idOf.Clear(); byName.Clear(); remoteCtx.Clear(); wanted.Clear(); execOwners.Clear(); HookDepth = TaskDepth = interacting = 0; buildAt = Time.unscaledTime + 2f; };
            Session.On(Msg.Event, (slot, r) =>
            {
                if (!GameFlow.InGame) return;
                var ev = (WEv)r.ReadByte();
                if (ev < WEv.FsmEvent || ev > WEv.Cabinet) return;
                Build();
                Applying = true;
                try { Apply(ev, r, slot); }
                catch (System.Exception e) { Plugin.Log.LogError($"world apply {ev}: {e}"); }
                finally { Applying = false; }
            });
        }

        public static void Tick()
        {
            if (!GameFlow.InGame) return;
            if (!built && Time.unscaledTime > buildAt) Build();
            if (wanted.Count == 0) return;
            foreach (var kv in wanted.ToList())
                if (!kv.Key || kv.Key.isOpen == kv.Value) wanted.Remove(kv.Key);
                else if (!kv.Key.isBusy)
                {
                    Applying = true;
                    try { kv.Key.Interact(); } finally { Applying = false; }
                    if (kv.Key.isOpen != kv.Value) wanted.Remove(kv.Key);
                }
        }
        static readonly Dictionary<CabinetsInteractable, bool> wanted = new Dictionary<CabinetsInteractable, bool>();

        static void Build()
        {
            if (built) return;
            built = true;
            SpawnLighters();
            foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
                foreach (var c in root.GetComponentsInChildren<Component>(true))
                    if (c is GraphOwner || c is StateInteractable || c is ItemInteractable || c is LightSwitchInteractable || c is BreakableGlass || c is CabinetsInteractable || c is MoveInteractable || c is HideBedInteractable)
                    {
                        var id = c.GetType().Name + ":" + PathOf(c.transform);
                        if (byId.ContainsKey(id)) continue;
                        byId[id] = c; idOf[c] = id;
                        var loose = Loose(id);
                        byName[loose] = byName.ContainsKey(loose) ? null : c;
                    }
            Doors = byId.Where(k => k.Value is MoveInteractable).OrderBy(k => k.Key, System.StringComparer.Ordinal).Select(k => (MoveInteractable)k.Value).ToArray(); DoorSync.Begin();
            LivesSync.FindFinals();
            uint h = 2166136261;
            foreach (var id in byId.Keys.OrderBy(k => k, System.StringComparer.Ordinal)) foreach (var ch in id) h = (h ^ ch) * 16777619;
            Digest = $"{byId.Count}-{h:x8}";
            Plugin.Log.LogInfo($"world ids: {Digest}");
        }

        public static IEnumerable<string> Truth()
        {
            foreach (var kv in byId.OrderBy(k => k.Key, System.StringComparer.Ordinal))
            {
                var c = kv.Value; string v = null; if (!c) { yield return kv.Key + " = gone"; continue; } var p = c.transform.position; bool on = c.gameObject.activeInHierarchy;
                if (c is StateInteractable s) v = "state " + s.stateIndexCurrent;
                else if (c is ItemInteractable it) v = on && !Items.Mine(it) ? $"lies {p.x:0} {p.y:0} {p.z:0}" : "taken";
                else if (c is LightSwitchInteractable l) v = l.isOn ? "on" : "off";
                else if (c is CabinetsInteractable b) v = b.isOpen ? "open" : "shut";
                else if (c is HideBedInteractable h) v = h.flipped ? "flipped" : "ok";
                else if (c is BreakableGlass) v = on ? "whole" : "broken";
                else if (c is MoveInteractable m) v = $"turned {Quaternion.Angle(Quaternion.identity, m.transform.rotation):0.0} at {p.x:0} {p.z:0}";
                else if (c is NodeCanvas.StateMachines.FSMOwner f && !LocalOnly.IsMatch(kv.Key)) v = "step " + (on ? f.currentRootStateName : "off");
                if (v != null) yield return kv.Key + " = " + v;
            }
        }

        public static ItemInteractable MainLighter() =>
            Object.FindObjectsOfType<ItemInteractable>().FirstOrDefault(i => i.GetComponent<LighterToggleTEMP>() && !i.name.Contains("MP"));

        public static int Survivors => DevSurvivors > 0 ? DevSurvivors : GameFlow.Players - (Session.Mode == NunMode.Id ? 1 : 0);
        static readonly int DevSurvivors = int.TryParse(System.Environment.GetEnvironmentVariable("NUNMP_SURVIVORS"), out var n) ? n : 0;

        static void SpawnLighters()
        {
            int extra = Survivors - 1;
            var orig = MainLighter();
            if (extra <= 0 || !orig) return;
            var drawer = DrawerOf(orig); var beside = drawer ? null : Beside(orig.transform, extra);
            for (int i = 0; i < extra; i++)
            {
                var c = Object.Instantiate(orig.gameObject, orig.transform.parent);
                c.name = "Lighter Item MP" + (i + 2);
                c.transform.position = drawer ? DrawerSpot(drawer, orig.transform.position, i + 1, 0.2f) : beside[i] + Vector3.up * 0.06f;
                c.transform.rotation = orig.transform.rotation;
            }
            Plugin.Log.LogInfo($"spawned {extra} extra lighter(s) {(drawer ? "in " + drawer.name : "beside it, at " + orig.transform.position)}");
        }

        public static Transform DrawerOf(ItemInteractable i) => i.transform.parent && i.transform.parent.GetComponent<CabinetsInteractable>() ? i.transform.parent : null;

        public static List<Vector3> Beside(Transform thing, int n)
        {
            Physics.SyncTransforms();
            bool Ground(Vector3 from, float depth, out Vector3 at)
            {
                foreach (var h in Physics.RaycastAll(from, Vector3.down, depth, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                    if (!h.transform.IsChildOf(thing) && !h.collider.GetComponentInParent<CharacterController>()) { at = h.point; return h.normal.y > 0.8f && !h.collider.GetComponent<ItemInteractable>(); }
                at = default; return false;
            }
            var p = thing.position; var top = new List<Vector3>(); var floor = new List<Vector3>();
            float level = Ground(p + Vector3.up * 0.1f, 2.5f, out var under) ? under.y : p.y;
            var grid = from x in Enumerable.Range(-6, 13) from z in Enumerable.Range(-6, 13) where x != 0 || z != 0 orderby x * x + z * z, x, z select new Vector3(x, 0, z) * 0.22f;
            foreach (var o in grid)
            {
                var eye = new Vector3(p.x, level + 0.25f, p.z);
                if (Physics.Linecast(eye, eye + o, out var wall, ~0, QueryTriggerInteraction.Ignore) && !wall.collider.GetComponentInParent<CharacterController>()) continue;
                if (Ground(eye + o, 1.6f, out var at)) (Mathf.Abs(at.y - level) < 0.1f ? top : floor).Add(at);
            }
            top.AddRange(floor); while (top.Count < n) top.Add(p + Vector3.up * 0.05f * top.Count);
            return top;
        }

        public static Vector3 DrawerSpot(Transform drawer, Vector3 start, int k, float step)
        {
            var col = drawer.GetComponent<Collider>();
            if (!col) return start + Vector3.up * 0.02f * k;
            var b = col.bounds;
            bool xLong = b.size.x >= b.size.z;
            Vector3 along = xLong ? Vector3.right : Vector3.forward, across = xLong ? Vector3.forward : Vector3.right;
            float half = Mathf.Max(0.05f, (xLong ? b.size.x : b.size.z) / 2f - 0.12f);
            float halfD = Mathf.Max(0f, (xLong ? b.size.z : b.size.x) / 2f - 0.08f);
            float c = Vector3.Dot(b.center, along), s0 = Vector3.Dot(start, along);
            float cd = Vector3.Dot(b.center, across), d0 = Vector3.Dot(start, across);
            float dir = s0 <= c ? 1 : -1;
            var row = new System.Collections.Generic.List<float> { 0 };
            for (int j = 1; j < 20; j++)
                foreach (var o in new[] { j * step * dir, -j * step * dir })
                    if (Mathf.Abs(s0 + o - c) <= half) row.Add(o);
            int r = k / row.Count;
            float od = Mathf.Clamp(d0 + step * ((r + 1) / 2) * (r % 2 == 1 ? 1 : -1), cd - halfD, cd + halfD) - d0;
            return start + along * row[k % row.Count] + across * od;
        }

        static string PathOf(Transform t)
        {
            var sb = new StringBuilder();
            for (; t; t = t.parent) sb.Insert(0, "/" + t.GetSiblingIndex() + "|" + t.name);
            return sb.ToString();
        }

        public static string Id(Component c) { Build(); return c && idOf.TryGetValue(c, out var id) ? id : null; }
        public static T Find<T>(string id) where T : Component { Build(); return Get<T>(id); }
        static readonly Regex Number = new Regex(@"/\d+\|");
        static string Loose(string id) => Number.Replace(id, "/");
        static T Get<T>(string id) where T : Component
        {
            if (byId.TryGetValue(id, out var c)) return c as T;
            return byName.TryGetValue(Loose(id), out c) ? c as T : null;
        }

        public static bool CanSend => GameFlow.InGame && !Applying;
        static bool Settled => built && Time.unscaledTime > buildAt + 8f;

        public static void Send(WEv ev, System.Action<System.IO.BinaryWriter> body) =>
            Session.Broadcast(Msg.Event, w =>
            {
                w.Write((byte)ev); w.Flush(); long at = w.BaseStream.Position;
                body(w); w.Flush();
                if (!Session.IsHost || !w.BaseStream.CanRead) return;
                long end = w.BaseStream.Position; w.BaseStream.Position = at;
                Pace.Progress(ev, new System.IO.BinaryReader(w.BaseStream).ReadString());
                w.BaseStream.Position = end;
            }, true);

        static void Apply(WEv ev, System.IO.BinaryReader r, byte slot)
        {
            var id = r.ReadString();
            Pace.Progress(ev, id);
            switch (ev)
            {
                case WEv.FsmEvent:
                    {
                        var name = r.ReadString();
                        var o = Get<GraphOwner>(id);
                        if (o) { Hands.Heard(o.gameObject, name); Mark(o.gameObject); Busy.From(o.gameObject, slot); o.SendEvent(name); }
                        Plugin.Log.LogInfo($"remote fsm event {name} -> {id} {(o ? "" : "(missing)")}");
                        break;
                    }
                case WEv.StateChange:
                    {
                        var idx = r.ReadInt32();
                        var usedId = r.ReadString();
                        Items.Release(usedId);
                        var si = Get<StateInteractable>(id);
                        if (si && Hands.Refuse(si, slot, idx)) { Plugin.Log.LogInfo($"slot {slot} was too late at {id}"); break; }
                        if (si)
                        {
                            var used = usedId.Length > 0 ? Get<ItemInteractable>(usedId) : null;
                            if (used)
                            {
                                Items.Loosen(used); used.gameObject.SetActive(true);
                                var urb = used.GetComponent<Rigidbody>(); if (urb) urb.isKinematic = true;
                                var ucol = used.GetComponent<Collider>(); if (ucol) ucol.enabled = false;
                                si.ItemUsed = used;
                            }
                            Mark(si.gameObject); Busy.From(si.gameObject, slot); si.StateChange(idx);
                        }
                        Plugin.Log.LogInfo($"remote state {idx} -> {id} {(si ? "" : "(missing)")}");
                        break;
                    }
                case WEv.Light: { var l = Get<LightSwitchInteractable>(id); if (l && l.isOn != r.ReadBoolean()) l.Interact(); break; }
                case WEv.Glass: { var g = Get<BreakableGlass>(id); if (g && g.gameObject.activeInHierarchy) g.BreakGlass(); break; }
                case WEv.Cabinet: { var c = Get<CabinetsInteractable>(id); if (c) wanted[c] = r.ReadBoolean(); break; }
                case WEv.ItemTaken:
                    {
                        var it = Get<ItemInteractable>(id);
                        if (!Items.Claim(id, slot) || !it || Items.Mine(it)) break;
                        Items.Loosen(it); it.gameObject.SetActive(false);
                        break;
                    }
                case WEv.ItemThrown:
                    {
                        var it = Get<ItemInteractable>(id);
                        var pos = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        var rot = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        var imp = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        var ammo = r.ReadInt32();
                        if (!Items.MayRelease(id, slot)) { Send(WEv.ItemTaken, w => w.Write(id)); break; }
                        if (it) Items.Place(it, pos, rot, imp, ammo);
                        Items.Empty(slot); if (it && !Events.CatchingUp && PlayerSync.Puppets.TryGetValue(slot, out var by) && by) by.Hand.Throw(it);
                        break;
                    }
                case WEv.KillerEvent:
                    Plugin.Log.LogInfo("client poked the nun: " + id);
                    Applying = false;
                    if (Session.IsHost && NunSync.Killer) NunSync.Killer.GetComponent<GraphOwner>()?.SendEvent(id);
                    break;
            }
        }

        public static void Mark(GameObject go) => remoteCtx[go] = Time.time + 8f;
        static bool InRemoteCtx(GameObject go) => go && remoteCtx.TryGetValue(go, out var until) && Time.time < until;

        [HarmonyPatch(typeof(Graph), nameof(Graph.SendEvent), typeof(EventData))]
        static class SendEventHook
        {
            static void Prefix(Graph __instance, EventData eventData)
            {
                if (!GameFlow.InGame || eventData == null || !(__instance.agent is Component ag) || !ag) return;
                var go = ag.gameObject;
                var src = execOwners.Count > 0 ? execOwners.Peek() : null;
                bool remote = Applying || InRemoteCtx(src);
                if (remote) { Mark(go); return; }
                if (go == NunSync.Killer)
                {
                    if (NunMode.Active) return;
                    if (!Session.IsHost) Send(WEv.KillerEvent, w => w.Write(eventData.name));
                    return;
                }
                if (!Settled && !Hands.IsMine(go) || TaskDepth > 0 || HookDepth > 0 || LocalOnly.IsMatch(PathOf(go.transform))) return;
                var id = Id(__instance.agent as GraphOwner ?? go.GetComponent<GraphOwner>());
                if (id == null) return;
                Plugin.Log.LogInfo($"send fsm event {eventData.name} -> {id}"); Hands.Said(go, eventData.name);
                Send(WEv.FsmEvent, w => { w.Write(id); w.Write(eventData.name); });
            }
        }

        [HarmonyPatch(typeof(ActionTask), nameof(ActionTask.ExecuteAction), typeof(Component), typeof(IBlackboard))]
        static class TaskHook
        {
            static readonly Regex PlayerTasks = new Regex(@"PlayerStateChange|CameraMoveToPt|PickupItem|PlayerInteractionUiToggle|\.Fade|FadeIn|FadeOut|CameraFader|TweenFov");

            static bool Prefix(ActionTask __instance, IBlackboard blackboard, ref Status __result, out bool __state)
            {
                __state = false;
                if (!GameFlow.InGame) return true;
                var owner = __instance.ownerSystem?.agent ? __instance.ownerSystem.agent.gameObject : null;
                LivesSync.FinalStep(owner);
                if (VentTrap.Is(owner)) { if (VentTrap.Step(__instance, owner)) return true; __result = Status.Success; return false; }
                if (WireTrap.Is(owner)) { if (WireTrap.Step(__instance, owner)) return true; __result = WireTrap.Wait ? Status.Running : Status.Success; return false; }
                if (Session.Active && !NunMode.Active && __instance.GetType().Name == "WarpTo" && RetreatWarp(__instance))
                {
                    Plugin.Log.LogInfo("nun retreat: running instead of warping (co-op)");
                    __result = Status.Success;
                    return false;
                }
                if (InRemoteCtx(owner) && __instance is GrannyClone.Tasks.PlaceItemTask && savedClear == null)
                {
                    savedClear = MessagesGranny.ClearHoldingItemPlayerEvent ?? (() => { });
                    MessagesGranny.ClearHoldingItemPlayerEvent = null;
                }
                if (InRemoteCtx(owner) && __instance.status != Status.Running)
                {
                    Component ag = null;
                    try { if (blackboard != null) SetBoard.Invoke(__instance, new object[] { blackboard }); ag = __instance.agent; } catch { }
                    var me = PlayerSync.Local ? PlayerSync.Local.transform : null;
                    bool touchesMe = ag && me && Mine(ag, me) || ParamsTouch(__instance, me);
                    if (touchesMe || PlayerTasks.IsMatch(__instance.GetType().FullName))
                    {
                        if (__instance is GrannyClone.Tasks.PlayerStateChange to) Busy.Theirs(owner, to.newState);
                        __result = Status.Success;
                        return false;
                    }
                }
                execOwners.Push(owner); TaskDepth++; __state = true;
                return true;
            }

            static readonly System.Reflection.MethodInfo SetBoard = AccessTools.PropertySetter(typeof(Task), "blackboard");

            static bool RetreatWarp(ActionTask t) =>
                t.GetType().GetField("Target")?.GetValue(t) is BBParameter bp && bp.name == "CurrentRetreat";

            static bool Mine(Component c, Transform me) => c.transform.IsChildOf(me) || (Camera.main && c.transform.IsChildOf(Camera.main.transform));

            static bool ParamsTouch(ActionTask t, Transform me)
            {
                if (!me) return false;
                foreach (var f in t.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                    if (typeof(BBParameter).IsAssignableFrom(f.FieldType) && f.GetValue(t) is BBParameter bp)
                    {
                        object v; try { v = bp.value; } catch { continue; }
                        if (v is Component c && c && Mine(c, me)) return true;
                        if (v is GameObject g && g && Mine(g.transform, me)) return true;
                    }
                return false;
            }

            static void Postfix(bool __state) { if (__state) { execOwners.Pop(); TaskDepth--; } Restore(); }
            static System.Exception Finalizer(System.Exception __exception, bool __state) { if (__state && __exception != null) { execOwners.Pop(); TaskDepth--; } Restore(); return __exception; }
            static void Restore() { if (savedClear != null) { MessagesGranny.ClearHoldingItemPlayerEvent = savedClear; savedClear = null; } }
        }

        static int interacting;
        [HarmonyPatch(typeof(StateInteractable), nameof(StateInteractable.Interact))]
        static class InteractGate
        {
            static bool Prefix(StateInteractable __instance, out KeyValuePair<ItemInteractable, string> __state)
            {
                interacting++; ItemInteractable held = null; __state = default; if (!Applying && Busy.Blocked(__instance.gameObject)) return false;
                if (GameFlow.InGame) MessagesGranny.ItemPlayerIsHoldingCallbackEvent?.Invoke(i => held = i);
                if (!held || !held.name.StartsWith("Lighter Item MP")) return true;
                __state = new KeyValuePair<ItemInteractable, string>(held, held.name);
                held.name = "Lighter Item"; return true;
            }
            static void Finalizer(KeyValuePair<ItemInteractable, string> __state) { interacting--; if (__state.Key) __state.Key.name = __state.Value; }
        }

        [HarmonyPatch(typeof(StateInteractable), nameof(StateInteractable.StateChange))]
        static class StateHook
        {
            static void Prefix(StateInteractable __instance, int index)
            {
                HookDepth++;
                if (interacting > 0 && TaskDepth == 0 && HookDepth == 1 && !Applying) remoteCtx.Remove(__instance.gameObject);
                if (!CanSend || (interacting == 0 && !Settled) || TaskDepth > 0 || HookDepth > 1 || index < 0 || InRemoteCtx(__instance.gameObject)) return;
                if (LocalOnly.IsMatch(PathOf(__instance.transform))) return;
                var id = Id(__instance);
                if (id == null) return;
                Plugin.Log.LogInfo($"send state {index} -> {id}"); Hands.Begin(__instance, index);
                var usedId = __instance.ItemUsed ? Id(__instance.ItemUsed) ?? "" : "";
                Send(WEv.StateChange, w => { w.Write(id); w.Write(index); w.Write(usedId); });
            }
            static void Finalizer() => HookDepth--;
        }

        [HarmonyPatch(typeof(LightSwitchInteractable), nameof(LightSwitchInteractable.Interact))]
        static class LightHook
        {
            static void Prefix() => HookDepth++;
            static void Postfix(LightSwitchInteractable __instance)
            {
                if (CanSend && HookDepth == 1 && Id(__instance) is string id) Send(WEv.Light, w => { w.Write(id); w.Write(__instance.isOn); });
            }
            static void Finalizer() => HookDepth--;
        }

        [HarmonyPatch(typeof(CabinetsInteractable), nameof(CabinetsInteractable.Interact))]
        static class CabinetHook
        {
            static void Prefix(CabinetsInteractable __instance, out bool __state) { __state = __instance.isOpen; HookDepth++; }
            static void Postfix(CabinetsInteractable __instance, bool __state)
            {
                if (CanSend && HookDepth == 1 && __instance.isOpen != __state && Id(__instance) is string id) Send(WEv.Cabinet, w => { w.Write(id); w.Write(__instance.isOpen); });
            }
            static void Finalizer() => HookDepth--;
        }

        [HarmonyPatch(typeof(MoveInteractable), nameof(MoveInteractable.Interact))]
        static class DragHook { static void Postfix(MoveInteractable __instance) { if (CanSend) DoorSync.LocalDrag(__instance); } }

        [HarmonyPatch(typeof(PlaceItem), nameof(PlaceItem.Place))]
        static class PlaceHook
        {
            static void Prefix(PlaceItem __instance)
            {
                if ((Applying || InRemoteCtx(__instance.gameObject)) && savedClear == null)
                { savedClear = MessagesGranny.ClearHoldingItemPlayerEvent ?? (() => { }); MessagesGranny.ClearHoldingItemPlayerEvent = null; }
            }
            static void Finalizer() { if (savedClear != null) { MessagesGranny.ClearHoldingItemPlayerEvent = savedClear; savedClear = null; } }
        }

        [HarmonyPatch(typeof(BreakableGlass), nameof(BreakableGlass.BreakGlass))]
        static class GlassHook
        {
            static void Prefix(BreakableGlass __instance)
            {
                HookDepth++;
                if (CanSend && HookDepth == 1 && Id(__instance) is string id) Send(WEv.Glass, w => w.Write(id));
            }
            static void Finalizer() => HookDepth--;
        }

        [HarmonyPatch(typeof(ItemInteractable), nameof(ItemInteractable.Interact))]
        static class TakeHook
        {
            static void Prefix(ItemInteractable __instance, out bool __state) { __state = !__instance.CantPickUp && !IsTool(__instance); HookDepth++; }
            static void Postfix(ItemInteractable __instance, bool __state)
            {
                if (!__state || !CanSend || !Items.Mine(__instance) || !(Id(__instance) is string id)) return;
                Items.Claim(id, Session.MySlot);
                Send(WEv.ItemTaken, w => w.Write(id));
            }
            static void Finalizer() => HookDepth--;
        }

        [HarmonyPatch(typeof(ItemInteractable), nameof(ItemInteractable.Throw))]
        static class ThrowHook
        {
            static void Prefix(ItemInteractable __instance, Vector3 direction)
            {
                if (!CanSend || IsTool(__instance) || !(Id(__instance) is string id)) return;
                var t = __instance.transform;
                var imp = direction * __instance.throwForce;
                int ammo = __instance is RevolverInteractable ? RevolverInteractable.Bullets : -1;
                Items.MayRelease(id, Session.MySlot); Items.Thrown(__instance);
                Send(WEv.ItemThrown, w =>
                {
                    w.Write(id);
                    w.Write(t.position.x); w.Write(t.position.y); w.Write(t.position.z);
                    w.Write(t.rotation.x); w.Write(t.rotation.y); w.Write(t.rotation.z); w.Write(t.rotation.w);
                    w.Write(imp.x); w.Write(imp.y); w.Write(imp.z); w.Write(ammo);
                });
            }
        }
    }
}
