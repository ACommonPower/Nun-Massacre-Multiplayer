using DG.Tweening;
using GrannyClone;
using HarmonyLib;
using UnityEngine;
using Eyes = GrannyClone.MouseLook;
using TweenTransform = NodeCanvas.Tasks.Actions.TweenTransform;

namespace NunMP.Sync
{
    static class View
    {
        const float Steepest = 80f;
        static bool behind;

        [HarmonyPatch(typeof(FirstPersonController), nameof(FirstPersonController.LookBehindPressed))]
        static class Back { static void Postfix(FirstPersonController __instance) => behind = __instance.CanLookBehind; }
        [HarmonyPatch(typeof(FirstPersonController), nameof(FirstPersonController.LookBehindReleased))]
        static class Front { static void Postfix() => behind = false; }

        [HarmonyPatch(typeof(Eyes), nameof(Eyes.LookRotation))]
        static class Look
        {
            static bool Prefix(Eyes __instance, Transform character, Transform head)
            {
                var m = __instance; float turn = 30f * Time.deltaTime;
                float side = m.rewireInput.GetAxis("Look Horizontal") * m.XSensitivity * turn, up = m.rewireInput.GetAxis(InputNames.LookVertical) * m.YSensitivity * turn;
                if (m.InvertVertical) up = -up;
                float pitch = Mathf.DeltaAngle(0f, m.cameraTargetRot.eulerAngles.x) - up;
                float top = m.ClampVerticalRotation ? Mathf.Max(m.VerticalAxisRange.Min, -Steepest) : -Steepest, low = m.ClampVerticalRotation ? Mathf.Min(m.VerticalAxisRange.Max, Steepest) : Steepest;
                m.cameraTargetRot = Quaternion.Euler(Mathf.Clamp(pitch, top, low), 0f, 0f);
                m.characterTargetRot = Quaternion.Euler(0f, character.localEulerAngles.y + side, 0f);
                float part = m.isSmooth ? m.SmoothTime * Time.deltaTime : 1f;
                character.localRotation = Quaternion.Slerp(character.localRotation, m.characterTargetRot, part);
                head.localRotation = Quaternion.Slerp(head.localRotation, m.cameraTargetRot, part);
                Settle(character);
                m.UpdateCursorLock();
                return false;
            }
        }

        static void Settle(Transform character)
        {
            var me = PlayerSync.Local; if (!me || !me.camera || me.transform != character || behind) return;
            var cam = me.camera.transform;
            if (cam.localRotation == Quaternion.identity || DOTween.IsTweening(cam) || DOTween.IsTweening(me.camera)) return;
            string id = TweenTransform.cameraTweenID; if (!string.IsNullOrEmpty(id) && DOTween.IsTweening(id)) return;
            cam.localRotation = Quaternion.RotateTowards(cam.localRotation, Quaternion.identity, 240f * Time.deltaTime);
        }
    }
}
