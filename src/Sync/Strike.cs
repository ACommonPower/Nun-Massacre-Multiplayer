using System.Linq;
using GrannyClone;
using UnityEngine;

namespace NunMP.Sync
{
    public class Strike : MonoBehaviour
    {
        static float facing, last; static Collider[] hers; static GameObject of;
        public static void Init()
        {
            Message.HumanoidEvents.DamageEvent += (hit, p, n, a) => { if (hit && PlayerSync.Local && hit.IsChildOf(PlayerSync.Local.transform)) facing = 0; };
        }

        public static Collider Body(Transform puppet)
        {
            var go = new GameObject("body"); go.layer = LayerMask.NameToLayer("Player"); go.transform.SetParent(puppet, false);
            var c = go.AddComponent<CapsuleCollider>(); c.radius = 0.32f; c.height = 1.7f; c.center = new Vector3(0, 0.87f, 0);
            var rb = go.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false;
            return c;
        }
        static float nextIgnore;
        void Update()
        {
            if (!GameFlow.InGame || !NunSync.Killer || !PlayerSync.Local) { facing = 0; return; }
            var me = PlayerSync.Local; var k = NunSync.Killer.transform;
            if (Targets.HostMP)
            {
                bool redo = Time.time >= nextIgnore; if (redo) nextIgnore = Time.time + 2f;
                foreach (var p in PlayerSync.Puppets.Values)
                {
                    if (!p || p.Dummy == null || !p.Dummy.Body) continue;
                    p.Dummy.Body.enabled = p.Dummy.Eligible && (p.Flags & PlayerFlags.Hiding) == 0 && ((p.Flags & PlayerFlags.InVent) == 0 || Vents.SheIsIn);
                    if (redo && me.characterController && p.Dummy.Body.enabled) { Physics.IgnoreCollision(p.Dummy.Body, me.characterController); foreach (var o in PlayerSync.Puppets.Values) if (o && o != p && o.Dummy != null && o.Dummy.Body && o.Dummy.Body.enabled) Physics.IgnoreCollision(p.Dummy.Body, o.Dummy.Body); }
                }
            }
            if (NunMode.Active || Down.Protected || LivesSync.Spectating || WireTrap.Caught || !me.health || !me.health.isAlive() || !NunSync.Anim || !NunSync.Anim.GetBool("Attack") || me.playerStates.StateCheck() == PlayerStates.States.Hiding) { facing = 0; return; }
            var d = me.transform.position - k.position; float dy = Mathf.Abs(d.y); d.y = 0;
            if (d.magnitude > 1.25f || dy > 1.6f || Physics.Linecast(k.position + Vector3.up * 1.2f, me.camera.transform.position, LayerMask.GetMask("Wall", "Door", "Ground", "Ceiling"), QueryTriggerInteraction.Ignore)) { facing = 0; return; }
            facing += Time.deltaTime;
            if (facing < 2.4f || Time.time - last < 2f) return;
            facing = 0; last = Time.time;
            var w = NunSync.Killer.GetComponentsInChildren<MeleeWeapon>().FirstOrDefault(x => x.isActiveAndEnabled); float amount = 50;
            if (w && HarmonyLib.AccessTools.Field(typeof(MeleeWeapon), "damageAmount")?.GetValue(w) is object v) amount = System.Convert.ToSingle(v);
            Plugin.Log.LogInfo($"she struck past me twice at {d.magnitude:0.0} m: this one lands ({amount})");
            Message.HumanoidEvents.DamageEvent?.Invoke(me.transform, me.camera.transform.position, -d.normalized, amount);
        }
    }
}
