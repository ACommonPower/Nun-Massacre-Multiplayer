using System.Linq;
using GrannyClone;
using HarmonyLib;
using NunMP.Net;
using NunMP.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NunMP.Sync
{
    public class MenuPlay : MonoBehaviour
    {
        static bool InRound => GameFlow.InGame && Session.GameStarted && PlayerSync.Local;
        static bool Aside => InRound && (NunMode.IAmNun || LivesSync.Spectating || Down.Active);
        public static bool Walking => InRound && Time.timeScale > 0 && !Aside && PlayerSync.Local.playerStates.StateCheck() == PlayerStates.States.Menu;
        static bool asideOpen, muted;

        void Update()
        {
            if (!InRound) { asideOpen = false; Mute(false); return; }
            var ps = PlayerSync.Local.playerStates;
            if (asideOpen && (!Aside || !ps.MenuCanvas.activeSelf)) { asideOpen = false; if (!Aside) ps.MenuCanvas.SetActive(false); }
            if (Aside && Rewired.ReInput.players.GetPlayer(0).GetButtonDown("MenuOn")) { if (asideOpen) CloseAside(); else OpenAside(); }
            bool walk = Walking;
            if (walk)
            {
                var f = PlayerSync.Local.firstPersonController;
                f.canMove = true; f.canCrouch = !Pad;
                f.canMouseLook = Input.GetMouseButton(1);
            }
            Mute(ps.MenuCanvas.activeSelf);
        }
        static bool Pad => ConfigData.InputTypeCurrent == ConfigData.InputType.Joystick;
        static void Mute(bool on)
        {
            if (on == muted || !EventSystem.current) return;
            muted = on; EventSystem.current.sendNavigationEvents = !on;
        }

        public static void OpenAside()
        {
            var ps = PlayerSync.Local.playerStates; asideOpen = true;
            ps.MenuCanvas.SetActive(true); ps.menuPanelMain.SetActive(true); ps.menuPanelControls.SetActive(false);
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            PlayerSync.Local.firstPersonController.mouseLook.SetCursorLock(false);
        }
        static void CloseAside()
        {
            asideOpen = false; ControlsSettings.save();
            PlayerSync.Local.playerStates.MenuCanvas.SetActive(false);
            PlayerSync.Local.firstPersonController.mouseLook.SetCursorLock(true);
        }

        [HarmonyPatch(typeof(PlayerStates), nameof(PlayerStates.ResumeGame))]
        static class Resume { static bool Prefix() { if (!asideOpen) return true; CloseAside(); return false; } }

        [HarmonyPatch(typeof(MenuNavigation), "Update")]
        static class Steer
        {
            static bool Prefix(MenuNavigation __instance)
            {
                if (!InRound) return true;
                var n = __instance; var es = EventSystem.current;
                if (!es || n._buttons == null || n._buttons.Length == 0) return false;
                if (n._idx < 0 || n._idx >= n._buttons.Length || !es.currentSelectedGameObject || es.currentSelectedGameObject.transform.parent != n.transform) { n.highlight(Mathf.Clamp(n._idx, 0, n._buttons.Length - 1)); return false; }
                if (Pressed(KeyCode.UpArrow, "Up")) n.highlight(n._idx - 1);
                else if (Pressed(KeyCode.DownArrow, "Down")) n.highlight(n._idx + 1);
                else if (n._buttons[n._idx] is Slider s)
                {
                    float step = (s.maxValue - s.minValue) * 0.05f;
                    if (Pressed(KeyCode.LeftArrow, "Left")) s.value -= step; else if (Pressed(KeyCode.RightArrow, "Right")) s.value += step;
                }
                var keys = Rewired.ReInput.players.GetPlayer(0);
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || (DetectEnterButton.useCircleButton() ? keys.GetButtonDown("Crouch") : keys.GetButtonDown("Jump"))) n.select_menu(n._idx);
                return false;
            }
            static bool Pressed(KeyCode key, string pad)
            {
                if (Input.GetKeyDown(key)) return true;
                foreach (var j in Rewired.ReInput.controllers.Joysticks)
                    foreach (var e in j.ButtonElementIdentifiers)
                        if (e.name == "D-Pad " + pad && j.GetButtonDownById(e.id)) return true;
                return false;
            }
        }
    }
}
