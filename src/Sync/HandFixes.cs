using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using GrannyClone;
using HarmonyLib;
using UnityEngine;

namespace NunMP.Sync
{
    static class HandFixes
    {
        public static bool TestHold;

        [HarmonyPatch(typeof(Rewired.Player), nameof(Rewired.Player.GetButton), typeof(string))]
        static class TestButton { static bool Prepare() => Plugin.Dev; static void Postfix(string actionName, ref bool __result) { if (TestHold && actionName == "Action") __result = true; } }

        public static float TestLook, TestMove, TestPitch;
        [HarmonyPatch(typeof(Rewired.Player), nameof(Rewired.Player.GetAxis), typeof(string))]
        static class TestAxis { static bool Prepare() => Plugin.Dev; static void Postfix(string actionName, ref float __result) { if (TestLook != 0 && actionName == "Look Horizontal") __result = TestLook * Time.unscaledDeltaTime; else if (TestMove != 0 && actionName == "Move Horizontal") __result = TestMove; else if (TestPitch != 0 && actionName == InputNames.LookVertical) __result = TestPitch; } }

        [HarmonyPatch(typeof(DragRigidbody), "Update")]
        static class Grab
        {
            static bool Prepare() => Net.Platform.IsMac;
            static bool Prefix(DragRigidbody __instance)
            {
                var d = __instance; if (d.rewireInput == null) d.rewireInput = Rewired.ReInput.players.GetPlayer(0);
                if (!Input.GetMouseButtonDown(0) && !d.rewireInput.GetButton("Action")) return false;
                var cam = d.FindCamera().transform;
                if (!Physics.Raycast(cam.position, cam.forward, out var hit, 100f, -5)) { d.obj = null; return false; }
                if (!hit.rigidbody || hit.rigidbody.isKinematic) return false;
                if (!d.springJoint)
                {
                    var go = new GameObject("Rigidbody dragger"); var body = go.AddComponent<Rigidbody>();
                    d.springJoint = go.AddComponent<SpringJoint>(); body.isKinematic = true;
                }
                if (d.obj != null && hit.transform.gameObject != d.obj) return false;
                var j = d.springJoint; j.transform.position = hit.point; j.anchor = Vector3.zero;
                j.spring = d.spring; j.damper = d.damper; j.maxDistance = d.distance; j.connectedBody = hit.rigidbody;
                d.obj = hit.transform.gameObject; d.StartCoroutine("DragObject", hit.distance);
                return false;
            }
        }
        [HarmonyPatch(typeof(DragRigidbody), "DragObject")]
        static class Drag
        {
            static bool Prepare() => Net.Platform.IsMac;
            static bool Prefix(DragRigidbody __instance, float distance, ref System.Collections.IEnumerator __result) { __result = Pull(__instance, distance); return false; }
            static System.Collections.IEnumerator Pull(DragRigidbody d, float distance)
            {
                var j = d.springJoint; float drag = j.connectedBody.drag, turn = j.connectedBody.angularDrag;
                j.connectedBody.drag = d.drag; j.connectedBody.angularDrag = d.angularDrag;
                var cam = d.FindCamera().transform; var move = d.obj.GetComponent<MoveInteractable>(); bool end = false;
                while (d.rewireInput.GetButton("Action") && !end)
                {
                    bool door = move != null && move.isDoor;
                    if (door && move.moveLimit) end = true; else j.transform.position = cam.position + cam.forward * distance;
                    if (door) { move.transform.rotation = Quaternion.Euler(0f, move.transform.rotation.eulerAngles.y, 0f); move.transform.position = move.originalPos; }
                    yield return null;
                }
                if (!j.connectedBody) yield break;
                j.connectedBody.drag = drag; j.connectedBody.angularDrag = turn; j.connectedBody = null;
                if (d.obj && d.obj.GetComponent<MoveInteractable>()) d.obj.GetComponent<MoveInteractable>().Release();
                d.obj = null;
            }
        }

        static float MouseStep()
        {
            bool stick = ConfigData.InputTypeCurrent == ConfigData.InputType.Joystick;
            return stick ? Time.deltaTime : 1f / 60f;
        }
        [HarmonyPatch(typeof(PickLock), "picking", MethodType.Enumerator)]
        static class Pick
        {
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> c)
            {
                var dt = AccessTools.PropertyGetter(typeof(Time), nameof(Time.deltaTime)); bool first = true;
                foreach (var i in c)
                {
                    if (first && i.Calls(dt)) { i.operand = AccessTools.Method(typeof(HandFixes), nameof(MouseStep)); first = false; }
                    if (i.Calls(AccessTools.Method(typeof(Rewired.Player), nameof(Rewired.Player.GetButton), new[] { typeof(string) }))) { i.opcode = System.Reflection.Emit.OpCodes.Call; i.operand = AccessTools.Method(typeof(Hands), nameof(Hands.Quit)); }
                    if (i.Calls(AccessTools.Method(typeof(Rewired.Player), nameof(Rewired.Player.GetAxis), new[] { typeof(string) }))) { i.opcode = System.Reflection.Emit.OpCodes.Call; i.operand = AccessTools.Method(typeof(Hands), nameof(Hands.Axis)); }
                    yield return i;
                }
            }
        }
        [HarmonyPatch(typeof(GrannyClone.Tasks.ClockTurn), "OnUpdate")]
        static class Clock { static void Prefix(GrannyClone.Tasks.ClockTurn __instance) { __instance.multi = Mathf.Min(1f, Time.deltaTime * 60f); } }

        static readonly List<(Transform t, Vector3 p, Quaternion r)> clips = new List<(Transform, Vector3, Quaternion)>();
        [HarmonyPatch(typeof(LockpickItem), nameof(LockpickItem.Interact))]
        static class Found { static void Prefix(LockpickItem __instance) { clips.RemoveAll(c => !c.t || c.t == __instance.transform); clips.Add((__instance.transform, __instance.transform.position, __instance.transform.rotation)); } }
        [HarmonyPatch(typeof(PickLock), "pickBreak", MethodType.Enumerator)]
        static class Broke
        {
            static void Postfix(bool __result) { if (!__result && GameFlow.InGame) Plugin.Instance.StartCoroutine(Check()); }
            static System.Collections.IEnumerator Check()
            {
                yield return new WaitForSeconds(1f);
                if (LockpickItem.lockpickCount > 0 || Object.FindObjectsOfType<LockpickItem>().Length > 0) yield break;
                clips.RemoveAll(c => !c.t);
                if (clips.Count == 0) yield break;
                var c0 = clips[Random.Range(0, clips.Count)];
                c0.t.SetPositionAndRotation(c0.p, c0.r); c0.t.gameObject.SetActive(true);
                Plugin.Log.LogInfo("out of paperclips: one is back at " + c0.p);
            }
        }
    }
}
