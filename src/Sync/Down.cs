using System.Linq;
using GrannyClone;
using HarmonyLib;
using NunMP.Net;
using NunMP.UI;
using UnityEngine;

namespace NunMP.Sync
{
    public class Down : MonoBehaviour
    {
        const float Bleed = 60f, HelpTime = 4f, GiveUp = 2f, Near = 2f, Health = 50f, Grace = 2.5f;

        public static bool Active;
        static bool real, wasCrouching;
        static float left, giveUp, graceUntil;
        static byte helper = 255; static float helperUntil, helpedFor;

        static Puppet patient; static float helping;
        static bool told; static float toldAt;
        static Rewired.Player Keys => Rewired.ReInput.players.GetPlayer(0);
        public static bool God;
        public static bool Protected => God || Active || Time.time < graceUntil;
        public static string Debug => $"down={Active} left={left:0} helper={helper} helpedFor={helpedFor:0.0} | patient={(patient ? patient.Slot.ToString() : "-")} helping={helping:0.0}";
        public static bool TestHold;

        public static void Init()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, _) => { Active = real = false; patient = null; helping = 0; told = false; graceUntil = 0; };
            Session.On(Msg.Event, (slot, r) =>
            {
                var ev = (LEv)r.ReadByte();
                if (ev != LEv.Down && ev != LEv.Help && ev != LEv.Up) return;
                if (Events.CatchingUp || !GameFlow.InGame) return;
                if (ev == LEv.Down) { Pace.Fell(slot); Hud.Feed(Name(slot) + " is down"); }
                else if (ev == LEv.Help) { byte who = r.ReadByte(); bool on = r.ReadBoolean(); if (who == Session.MySlot) { helper = on ? slot : (byte)255; helperUntil = Time.time + 1.5f; } }
                else { byte who = r.ReadByte(); if (who == Session.MySlot) GetUp(); Hud.Feed($"{Name(slot)} helped {(who == Session.MySlot ? "you" : Name(who))} up"); }
            });
        }
        static string Name(byte s) => Session.Peers.TryGetValue(s, out var p) ? p.Name : "Someone";

        static bool HelpPossible => Session.Peers.Values.Any(p => p.Slot != Session.MySlot && p.Playing && !LivesSync.Out.Contains(p.Slot) && !(NunMode.Active && p.Slot == Rules.NunSlot)
            && PlayerSync.Puppets.TryGetValue(p.Slot, out var pup) && pup && (pup.Flags & PlayerFlags.Down) == 0);

        [HarmonyPatch(typeof(LivesSystem), nameof(LivesSystem.Die))]
        static class DieHook
        {
            static bool Prefix(LivesSystem __instance)
            {
                if (GameFlow.InGame) Hands.LeaveAll();
                if (real || !GameFlow.InGame || !Rules.Revive) return true;
                if (Active) return false;
                var me = PlayerSync.Local;
                if (!me || NunMode.IAmNun || LivesSync.Spectating || LivesSync.Ended || __instance.lostLife || __instance.isPukedOn || WireTrap.Caught || VentTrap.Killing || !HelpPossible) return true;
                if (!Physics.Raycast(me.transform.position + Vector3.up * 0.5f, Vector3.down, 3f, ~(1 << LayerMask.NameToLayer("Player")), QueryTriggerInteraction.Ignore)) return true;
                GoDown(me);
                return false;
            }
        }
        [HarmonyPatch(typeof(fpsHealth), nameof(fpsHealth.Damage), typeof(float))]
        static class Hit { static bool Prefix() => !GameFlow.InGame || !Protected && !LivesSync.Ended; }
        [HarmonyPatch(typeof(fpsHealth), nameof(fpsHealth.DamageLessShake))]
        static class LightHit { static bool Prefix() => !GameFlow.InGame || !Protected && !LivesSync.Ended; }

        static void GoDown(pReferences me)
        {
            Pace.Fell(Session.MySlot);
            Active = true; left = Bleed; giveUp = helpedFor = 0; helper = 255;
            wasCrouching = me.firstPersonController.IsCrouching;
            me.playerStates.ChangeState(PlayerStates.States.MouseLook);
            if (!wasCrouching) me.firstPersonController.Crouch();
            BleedBehavior.minBloodAmount = 0.3f;
            Session.Broadcast(Msg.Event, w => w.Write((byte)LEv.Down), true);
            Plugin.Log.LogInfo("I'm down");
        }

        static void GetUp()
        {
            if (!Active) return;
            var me = PlayerSync.Local; Active = false; graceUntil = Time.time + Grace;
            BleedBehavior.minBloodAmount = 0; BleedBehavior.BloodAmount = 0;
            if (!me) return;
            me.health.SetHealth(Health);
            me.interactionSystem.Fsm.ChangeState(InteractionSystem.States.CanInteract);
            me.playerStates.ChangeState(PlayerStates.States.Normal);
            if (!wasCrouching) me.firstPersonController.Stand();
            Plugin.Log.LogInfo("back on my feet");
        }

        static void Caught(string why)
        {
            Plugin.Log.LogInfo("caught for good: " + why);
            var me = PlayerSync.Local; Active = false; BleedBehavior.minBloodAmount = 0;
            if (!me || !LivesSystem.instance) return;
            me.interactionSystem.Fsm.ChangeState(InteractionSystem.States.CanInteract);
            if (!wasCrouching) me.firstPersonController.Stand();
            real = true;
            try { LivesSystem.instance.Die(); } finally { real = false; }
        }

        void Update()
        {
            if (!GameFlow.InGame || !PlayerSync.Local) { Active = false; patient = null; return; }
            var me = PlayerSync.Local;
            if (!Active) { HelpOthers(me); return; }
            if (LivesSync.Ended) { Active = false; BleedBehavior.minBloodAmount = 0; return; }
            if (me.playerStates.StateCheck() != PlayerStates.States.MouseLook) me.playerStates.ChangeState(PlayerStates.States.MouseLook);
            me.firstPersonController.canMouseLook = !LobbyMenu.Open;
            if (me.interactionSystem.Fsm.State != InteractionSystem.States.CanNotInteract && !me.interactionSystem.Fsm.IsInTransition) me.interactionSystem.Fsm.ChangeState(InteractionSystem.States.CanNotInteract);
            if (helper != 255 && Time.time > helperUntil) helper = 255;
            if (helper != 255) helpedFor += Time.deltaTime; else { helpedFor = 0; left -= Time.deltaTime; }
            giveUp = !LobbyMenu.Open && Keys.GetButton("Jump") ? giveUp + Time.deltaTime : 0;
            Drag(me);
            if (left <= 0) Caught("nobody came");
            else if (giveUp > GiveUp) Caught("gave up");
            else if (!HelpPossible) Caught("nobody left to help");
        }

        public static Vector2 TestMove;
        static void Drag(pReferences me)
        {
            var cc = me.characterController; if (!cc || !cc.enabled) return;
            var by = helper != 255 ? Vector2.zero : new Vector2(Keys.GetAxis("Move Horizontal"), Keys.GetAxis("Move Vertical")) + TestMove;
            by = Vector2.ClampMagnitude(by, 1f);
            float pull = 0.35f + 0.65f * Mathf.Abs(Mathf.Sin(Time.time * 2.6f));
            var go = me.transform.right * by.x + me.transform.forward * by.y; go.y = 0;
            cc.Move((go * 0.75f * pull + Vector3.down * 3f) * Time.deltaTime);
        }

        void HelpOthers(pReferences me)
        {
            Puppet near = null;
            var st = me.playerStates.StateCheck();
            if (!NunMode.IAmNun && !LivesSync.Spectating && st == PlayerStates.States.Normal && me.health.isAlive() && me.camera)
            {
                float best = Near;
                foreach (var p in PlayerSync.Puppets.Values)
                {
                    if (!p || (p.Flags & PlayerFlags.Down) == 0) continue;
                    var to = p.transform.position + Vector3.up * 0.3f - me.camera.transform.position;
                    float flat = new Vector2(to.x, to.z).magnitude;
                    if (flat > best || Mathf.Abs(to.y) > 2.2f || flat > 0.7f && Vector3.Angle(me.camera.transform.forward, to) > 50f) continue;
                    best = flat; near = p;
                }
            }
            if (near != patient) { Tell(false); patient = near; helping = 0; }
            bool hold = patient && (Keys.GetButton("Action") || TestHold) && !LobbyMenu.Open;
            if (!hold) { helping = 0; Tell(false); return; }
            Tell(true);
            helping += Time.deltaTime;
            if (helping < HelpTime) return;
            var who = patient.Slot; helping = 0; told = false;
            patient.Flags &= unchecked((ushort)~PlayerFlags.Down);
            patient = null;
            Session.Broadcast(Msg.Event, w => { w.Write((byte)LEv.Up); w.Write(who); }, true);
            Hud.Feed("You helped " + Name(who) + " up");
        }
        void Tell(bool on)
        {
            if (!patient || on == told && (!on || Time.time < toldAt + 0.5f)) { if (!patient) told = false; return; }
            told = on; toldAt = Time.time; var who = patient.Slot;
            Session.Broadcast(Msg.Event, w => { w.Write((byte)LEv.Help); w.Write(who); w.Write(on); }, true);
        }

        void OnGUI()
        {
            if (!GameFlow.InGame || LobbyMenu.Open || Event.current.type != EventType.Repaint) return;
            float y = Hud.H * 0.66f;
            if (Active)
            {
                if (helper != 255) { Hud.Center(Name(helper).ToUpperInvariant() + " IS HELPING YOU", y, false); Hud.Center(Hud.Meter(helpedFor / HelpTime, 20), y + 22, false); }
                else { Hud.Center($"YOU ARE DOWN - CRAWL TO A FRIEND - {Mathf.CeilToInt(left)}", y, false); Hud.Center(giveUp > 0 ? Hud.Meter(giveUp / GiveUp, 20) : "HOLD SPACE TO GIVE UP", y + 22, false); }
            }
            else if (patient)
            {
                if (helping > 0) { Hud.Center("HELPING " + patient.Name.ToUpperInvariant(), y, false); Hud.Center(Hud.Meter(helping / HelpTime, 20), y + 22, false); }
                else Hud.Center("HOLD LEFT MOUSE BUTTON TO HELP " + patient.Name.ToUpperInvariant(), y, false);
            }
        }
    }
}
