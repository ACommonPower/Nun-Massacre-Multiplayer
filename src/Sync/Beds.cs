using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using GrannyClone;
using HarmonyLib;
using NunMP.Net;
using UnityEngine;

namespace NunMP.Sync
{
    public class Beds : MonoBehaviour
    {
        public const int Room = 2; const float Inner = 0.2f, Outer = 0.25f;
        static HideBedInteractable mine; static HideBedInteractable[] all = new HideBedInteractable[0]; static float since, at, want;
        public static HideBedInteractable Mine => mine;
        static bool Hiding => PlayerSync.Local && PlayerSync.Local.playerStates && PlayerSync.Local.playerStates.StateCheck() == PlayerStates.States.Hiding;
        public static string Debug => $"bed={(mine ? mine.name + mine.hidePt.position.ToString("F1") : "-")} offset={at:0.00}/{want:0.00} with me: {string.Join(",", mine ? Others(mine) : new List<byte>())}";

        public static void Init()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, _) => { mine = null; at = want = 0; all = new HideBedInteractable[0]; };
            MessagesGranny.HidingPlayerEvent += (pt, bed) => { if (!GameFlow.InGame) return; mine = bed ? bed.GetComponent<HideBedInteractable>() : null; since = Time.time; at = want = 0; };
            MessagesGranny.HideExitEvent += () => mine = null;
        }

        public static HideBedInteractable Of(Vector3 p, float reach = 2.7f)
        {
            if (all.Length == 0 || all.Any(b => !b)) all = Resources.FindObjectsOfTypeAll<HideBedInteractable>().Where(b => b.gameObject.scene.IsValid()).ToArray();
            HideBedInteractable best = null; foreach (var b in all) { var d = b.hidePt.position - p; if (Mathf.Abs(d.y) < 1.6f && d.magnitude < reach) { reach = d.magnitude; best = b; } } return best;
        }
        public static List<byte> Others(HideBedInteractable bed) => PlayerSync.Puppets.Values.Where(p => p && (p.Flags & PlayerFlags.Hiding) != 0 && (p.Flags & PlayerFlags.Dead) == 0 && Of(p.transform.position) == bed).Select(p => p.Slot).ToList();

        static Vector3 Side(HideBedInteractable b)
        {
            var c = b.GetComponent<Collider>().bounds; var s = c.size.x < c.size.z ? Vector3.right : Vector3.forward; var o = b.exitPt.position - b.hidePt.position; o.y = 0;
            return Vector3.Dot(o, s) >= 0 ? s : -s;
        }
        const float Edge = 0.34f;
        public static void Lie(Puppet p, HideBedInteractable b, out Vector3 aside, out Quaternion rot)
        {
            var s = Side(b); aside = b == mine && Hiding ? Vector3.zero : s * Mathf.Max(0, Edge - Vector3.Dot(p.transform.position - b.hidePt.position, s)); var along = Vector3.Cross(s, Vector3.up); var mid = b.GetComponent<Collider>().bounds.center - b.hidePt.position; if (Vector3.Dot(mid, along) > 0) along = -along;
            rot = Quaternion.LookRotation(along);
        }

        [HarmonyPatch(typeof(HideBedInteractable), nameof(HideBedInteractable.Interact))]
        static class Full
        {
            static bool Prefix(HideBedInteractable __instance)
            {
                if (!GameFlow.InGame || __instance.flipped || Others(__instance).Count < Room) return true;
                UI.Hud.Feed("No room left under this bed"); return false;
            }
        }

        void Update()
        {
            if (!mine || !GameFlow.InGame || !Hiding) return;
            var with = Others(mine); int rank = with.Count(s => s < Session.MySlot);
            if (rank >= Room && Time.time - since > 1.6f) { UI.Hud.Feed("No room left under this bed"); Out(); return; }
            want = with.Count == 0 ? 0 : rank == 0 ? -Inner : Outer;
            var me = PlayerSync.Local.transform; if (Time.time - since < 1.7f || DOTween.IsTweening(me)) return;
            at = Mathf.MoveTowards(at, want, Time.deltaTime * 0.35f); var h = mine.hidePt.position; var to = h + Side(mine) * at;
            if ((me.position - to).sqrMagnitude > 1e-6f && (me.position - h).sqrMagnitude < 1f) me.position = to;
        }

        static void Out() { if (Hiding) MEC.Timing.RunCoroutine(PlayerSync.Local.playerStates.exitHiding()); }

        public static void Flipped(HideBedInteractable bed, byte prey, float delay)
        {
            if (!bed || bed != mine || prey == Session.MySlot || !Hiding) return;
            Plugin.Log.LogInfo("the bed above me goes, she wants somebody else");
            Plugin.Instance.StartCoroutine(Later(bed, delay + 0.25f));
        }
        static System.Collections.IEnumerator Later(HideBedInteractable bed, float s) { yield return new WaitForSeconds(s); if (mine == bed) Out(); }
    }
}
