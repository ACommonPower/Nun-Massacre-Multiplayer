using GrannyClone;
using HarmonyLib;
using NodeCanvas.Framework;
using NunMP.Net;
using UnityEngine;

namespace NunMP.Sync
{
    static class WireTrap
    {
        public static bool Caught;
        static GraphOwner fsm; static StateInteractable wire; static GameObject bar; static bool barOn;
        static int state; static float since, quiet;
        const float Blood = 4.5f;
        public static string Debug => $"caught={Caught} for={(Caught ? Time.time - since : 0):0.0}s";

        public static bool Is(GameObject owner) => owner && owner.name == "Ending trigger" && owner.transform.parent && owner.transform.parent.name.StartsWith("Barbed Wire Puzzle");

        public static bool Step(ActionTask task, GameObject owner)
        {
            if (NunMode.IAmNun || LivesSync.Spectating || LivesSync.Ended) { owner.GetComponent<GraphOwner>().StopBehaviour(); return false; }
            if (Time.time < quiet) return false;
            if (!Caught) Begin(owner);
            string what = task.GetType().Name; Component on = null; try { on = task.agent; } catch { }
            if (on && on.name == "Killer Stuff new") { wait = true; return false; }
            if (what.StartsWith("ExecuteFunction") && on && on.name == "LivesSystem") return false;
            return true;
        }

        static void Begin(GameObject owner)
        {
            Caught = true; since = Time.time; fsm = owner.GetComponent<GraphOwner>(); wire = owner.transform.parent.GetComponent<StateInteractable>(); state = wire ? wire.stateIndexCurrent : 0;
            bar = GameObject.Find("Global/Ui/Stamina Bar"); barOn = bar && bar.activeSelf;
            UI.Hud.Feed("You are caught in the wire");
            Session.Broadcast(Msg.Event, w => w.Write((byte)LEv.Wire), true);
            Plugin.Log.LogInfo("caught in the barbed wire: a life, not the ending");
        }

        public static void Reset()
        {
            if (!Caught) return;
            Caught = false; quiet = Time.time + 1f; BleedBehavior.minBloodAmount = 0;
            if (fsm) fsm.StopBehaviour();
            if (bar) bar.SetActive(barOn);
            if (wire && wire.stateIndexCurrent == 3) wire.StateSetNoEvent(state);
            Plugin.Log.LogInfo($"wire pit ready again (after {Time.time - since:0.0} s)");
        }
        public static void Clear() { Caught = wait = false; quiet = 0; fsm = null; bar = null; wire = null; }

        static bool wait; public static bool Wait { get { var w = wait; wait = false; return w; } }

        public static void Tick()
        {
            if (!Caught) return;
            float t = Time.time - since; var me = PlayerSync.Local; if (!me) return;
            BleedBehavior.minBloodAmount = Mathf.Lerp(0.2f, 0.9f, t / Blood);
            if (t > Blood) { Plugin.Log.LogInfo($"died in the wire after {t:0.0} s"); since = Time.time; me.health.Damage(1000f); }
        }
    }

    static class VentTrap
    {
        static GraphOwner fsm; static bool on; static float quiet;
        static readonly System.Collections.Generic.List<(GameObject o, bool was, Vector3 p)> before = new System.Collections.Generic.List<(GameObject, bool, Vector3)>();
        public static bool Is(GameObject owner) => owner && owner.name == "Vent Death Acid";
        public static bool Killing => on && fsm && PlayerSync.Local && Vector3.Distance(PlayerSync.Local.transform.position, fsm.transform.position) < 6f;

        public static bool Step(ActionTask task, GameObject owner)
        {
            if (NunMode.IAmNun || LivesSync.Spectating || LivesSync.Ended) { owner.GetComponent<GraphOwner>().StopBehaviour(); return false; }
            if (Time.time < quiet) return false;
            if (!on)
            {
                on = true; fsm = owner.GetComponent<GraphOwner>(); before.Clear();
                foreach (var t in owner.GetComponentsInChildren<Transform>(true)) if (t != owner.transform && !Is(t.gameObject)) before.Add((t.gameObject, t.gameObject.activeSelf, t.localPosition));
                Plugin.Log.LogInfo("in the acid vent: a life at most, not the ending");
            }
            string what = task.GetType().Name; Component to = null; try { to = task.agent; } catch { }
            return !(what.StartsWith("SendEvent") && to && to.name == "Killer") && !(what.StartsWith("ExecuteFunction") && to && to.name == "LivesSystem");
        }
        public static void Reset()
        {
            if (!on) return;
            on = false; quiet = Time.time + 1f; if (fsm) fsm.StopBehaviour();
            foreach (var (o, was, p) in before) if (o) { if (o.name == "Nun watch you") { DG.Tweening.DOTween.Kill(o.transform); o.transform.localPosition = p; } if (o.activeSelf != was) o.SetActive(was); }
            Plugin.Log.LogInfo("acid vent ready again");
        }
        public static void Clear() { on = false; quiet = 0; fsm = null; before.Clear(); }
    }
}
