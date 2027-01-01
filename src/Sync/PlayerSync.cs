using System.Collections.Generic;
using System.Linq;
using GrannyClone;
using NunMP.Net;
using UnityEngine;

namespace NunMP.Sync
{
    public struct PlayerFlags
    {
        public const ushort Crouch = 1, Hiding = 2, Light = 4, Dead = 8, InVent = 16, SeesNun = 32, Lighter = 64, Grounded = 128, Down = 256;
    }

    public class PlayerSync : MonoBehaviour
    {
        public static readonly Dictionary<byte, Puppet> Puppets = new Dictionary<byte, Puppet>();
        public static pReferences Local;
        static bool flashOn, lighterOn, inVent; public static bool InVent => inVent;
        public static bool LocalLit => flashOn || lighterOn;
        public static bool LocalLighter => lighterOn;
        public static readonly Dictionary<byte, Vector3> LastGood = new Dictionary<byte, Vector3>();
        public static Vector3 MyLastGood;
        float nextSend;

        public static void Init()
        {
            Session.On(Msg.Player, (slot, r) =>
            {
                if (slot == Session.MySlot || !GameFlow.InGame) return;
                var sent = r.ReadSingle();
                var p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                float yaw = r.ReadSingle(), pitch = r.ReadSingle();
                var flags = r.ReadUInt16(); float eye = r.ReadByte() * 0.01f; byte tired = r.ReadByte(), fear = r.ReadByte();
                if (!Session.Peers.TryGetValue(slot, out var peer) || !peer.Playing) return;
                var pup = Get(slot);
                if (pup) { pup.Tired = tired; pup.Fear = fear; }
                if (pup && pup.Push(p, yaw, pitch, flags, eye, sent) && (flags & (PlayerFlags.Grounded | PlayerFlags.Dead)) == PlayerFlags.Grounded && Safety.Firm(p)) LastGood[slot] = p;
            });
            Session.PeerLeft += Remove;
            MessagesGranny.FlashlightToggleEvent += on => flashOn = on;
            MessagesGranny.LighterToggleEvent += on => lighterOn = on;
        }

        static Puppet Get(byte slot)
        {
            if (NunMode.Active && slot == Rules.NunSlot) return null;
            if (Puppets.TryGetValue(slot, out var pp) && pp) { if (pp.Look == Characters.Of(slot)) return pp; Remove(slot); }
            pp = Puppet.Create(slot);
            if (pp) Puppets[slot] = pp;
            return pp;
        }

        static void Remove(byte slot)
        {
            if (Puppets.TryGetValue(slot, out var pp) && pp) Destroy(pp.gameObject);
            Puppets.Remove(slot);
        }

        public static void Clear()
        {
            foreach (var s in Puppets.Keys.ToList()) Remove(s);
            LastGood.Clear();
            Local = null;
        }

        void Update()
        {
            if (!GameFlow.InGame) { if (Puppets.Count > 0 || Local) Clear(); return; }
            if (!Local) { var go = GameObject.FindGameObjectWithTag("Player"); Local = go ? go.GetComponent<pReferences>() : null; if (!Local) return; flashOn = lighterOn = false; inVent = false; }
            if (Time.unscaledTime < nextSend || NunMode.IAmNun) return;
            nextSend = Time.unscaledTime + 0.05f;
            var t = Local.transform;
            var cc = Local.characterController;
            var feet = cc ? t.position + cc.center - Vector3.up * (cc.height * 0.5f) : t.position;
            float pitch = Local.camera ? Local.camera.transform.eulerAngles.x : 0;
            ushort f = 0;
            float eye = Local.camera ? Local.camera.transform.position.y - feet.y : 1.6f;
            if (Local.firstPersonController && Local.firstPersonController.CheckIfPlayerCrouching()) f |= PlayerFlags.Crouch;
            if (Local.playerStates && Local.playerStates.StateCheck() == PlayerStates.States.Hiding) f |= PlayerFlags.Hiding;
            if (flashOn) f |= PlayerFlags.Light;
            if (lighterOn) f |= PlayerFlags.Lighter;
            if (inVent = Vents.At(feet)) f |= PlayerFlags.InVent;
            bool dead = !Down.Active && Local.health && !Local.health.isAlive() || LivesSync.Spectating;
            if (dead) f |= PlayerFlags.Dead;
            if (!cc || !cc.enabled || cc.isGrounded) { f |= PlayerFlags.Grounded; if (!dead && !WireTrap.Caught && Safety.Firm(feet)) MyLastGood = feet; }
            if (Down.Active) f |= PlayerFlags.Down;
            bool sees = ISeeHer = SeesNun(); if (sees) f |= PlayerFlags.SeesNun;
            Mood.Feel(Local, sees);
            Session.Broadcast(Msg.Player, w =>
            {
                w.Write(Time.unscaledTime);
                w.Write(feet.x); w.Write(feet.y); w.Write(feet.z);
                w.Write(t.eulerAngles.y); w.Write(pitch); w.Write(f); w.Write((byte)Mathf.Clamp(eye * 100f, 5f, 255f)); w.Write(Mood.MyTired); w.Write(Mood.MyFear);
            }, false);
        }

        public static bool ISeeHer;
        static bool SeesNun()
        {
            var k = NunSync.Killer;
            var cam = Local.camera;
            if (!k || !cam || !k.activeInHierarchy) return false;
            var chest = k.transform.position + Vector3.up * 1.4f;
            var vp = cam.WorldToViewportPoint(chest);
            if (vp.z <= 0 || vp.z > 40 || vp.x < 0 || vp.x > 1 || vp.y < 0 || vp.y > 1) return false;
            int mask = ~(1 << LayerMask.NameToLayer("Player"));
            return !Physics.Linecast(cam.transform.position, chest, out var hit, mask, QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(k.transform);
        }

    }

    public class Puppet : MonoBehaviour
    {
        public byte Slot; public int Look;
        public ushort Flags;
        public string Name => Session.Peers.TryGetValue(Slot, out var pr) ? pr.Name : "Someone";
        public float Eye = 1.6f, EyeNow = 1.6f, PitchNow;
        public Dummy Dummy;
        public float Pitch;
        public readonly Interp Interp = new Interp();
        public byte Tired, Fear; public float Speed; readonly Mood mood = new Mood();
        void LateUpdate()
        {
            if (steps && steps.isPlaying) stepsAt.Place(steps.transform, stepsLp, transform.position + Vector3.up * 0.1f, 0.1f);
            if (!anim || !anim.enabled || !anim.gameObject.activeInHierarchy || Time.time < deadUntil) { Hand.Hide(); return; }
            bool flat = fallen > 0.02f, low = (Flags & PlayerFlags.Crouch) != 0 && !Hand.AtLock; if (gait != null && gait.Ready) { float dt = Mathf.Min(Time.deltaTime, 0.05f); if (flat) gait.Lie(dt); else gait.Step(vel, low, airborne > 0.12f, dt); }
            mood.Pose(anim, transform, Tired / 255f, Fear / 255f, Speed, fallen, low, Hand.Piping || Hand.Busy);
            Hand.Take(Items.InHand(Slot)); Hand.Step(anim, flat, low, Mathf.Min(Time.deltaTime, 0.05f));
        }
        Grip hand; public Grip Hand => hand ?? (hand = new Grip(this));
        float airborne;
        Animator anim; Gait gait; Vector3 vel; bool lying; Quaternion lieRot; AudioSource steps; AudioLowPassFilter stepsLp; readonly Acoustics.Spot stepsAt = new Acoustics.Spot(); int lastStep = -1;
        public Gait Walks => gait;
        public Vector3 Mouth => transform.position + Vector3.up * Mathf.Max(0.15f, EyeNow - 0.08f);
        void OnDestroy() { gait?.Dispose(); hand?.Dispose(); }
        Light lamp;
        Vector3 lastPos;
        float lastYaw;

        public static Puppet Create(byte slot)
        {
            var killer = GameObject.Find("Characters/Killer Stuff new/Killer");
            var template = killer ? killer.transform.Find("Model/Hillbilly2") : null;
            if (!template) { Plugin.Log.LogWarning("puppet template missing"); return null; }
            var root = new GameObject("NunMP Puppet " + slot);
            var ctrl = killer.GetComponent<Animator>().runtimeAnimatorController;
            var body = Characters.Create(Characters.Of(slot), killer.transform);
            if (!body) { Plugin.Log.LogWarning("no body for slot " + slot); Object.Destroy(root); return null; }
            body.transform.SetParent(root.transform, false);
            body.SetActive(true);
            body.transform.localPosition = Vector3.zero;
            body.transform.localRotation = Quaternion.identity;
            var a = body.GetComponentInChildren<Animator>() ?? body.AddComponent<Animator>();
            a.runtimeAnimatorController = ctrl;
            a.applyRootMotion = false;
            a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var lampGo = new GameObject("lamp");
            lampGo.transform.SetParent(root.transform, false);
            lampGo.transform.localPosition = new Vector3(0.2f, 1.4f, 0.3f);
            var l = lampGo.AddComponent<Light>();
            l.type = LightType.Spot; l.range = 15; l.spotAngle = 50; l.intensity = 1.2f; l.enabled = false;
            var p = root.AddComponent<Puppet>();
            p.Slot = slot; p.Look = Characters.Of(slot); p.anim = a; p.lamp = l;
            p.gait = new Gait(Characters.All[p.Look].file, a, body.transform, ctrl.animationClips); if (p.gait.Ready) p.gait.OnStep = p.Tread;
            if (Session.IsHost) p.Dummy = Dummy.Attach(p);
            Plugin.Log.LogInfo("puppet created for slot " + slot);
            return p;
        }

        public bool Push(Vector3 pos, float yaw, float pitch, ushort flags, float eye, float sent)
        {
            if (!Interp.Push(pos, yaw, sent)) return false;
            Pitch = pitch; Flags = flags; Eye = eye;
            return true;
        }

        float fallen;
        public static int Trodden;
        void Tread(int foot, float speed)
        {
            if ((Flags & (PlayerFlags.Crouch | PlayerFlags.Hiding | PlayerFlags.Dead | PlayerFlags.Down)) != 0 || speed < 0.6f || foot == lastStep && steps && steps.isPlaying) return;
            var fp = PlayerSync.Local ? PlayerSync.Local.firstPersonController : null; if (!fp) return; lastStep = foot; Trodden++;
            if (!steps)
            {
                var go = new GameObject("NunMP steps"); go.transform.SetParent(transform, false); steps = go.AddComponent<AudioSource>(); steps.spatialBlend = 1; steps.playOnAwake = false; steps.dopplerLevel = 0; steps.minDistance = 1.2f; steps.maxDistance = 40f;
                steps.rolloffMode = AudioRolloffMode.Logarithmic; steps.outputAudioMixerGroup = Speaker.Mixer; stepsLp = go.AddComponent<AudioLowPassFilter>();
            }
            var set = fp.footstepSounds;
            if (Physics.Raycast(transform.position + Vector3.up * 0.5f, Vector3.down, out var h, 1.5f, LayerMask.GetMask("Ground"), QueryTriggerInteraction.Ignore)) set = h.collider.CompareTag("GroundCarpet") ? fp.rubbleSteps : h.collider.CompareTag("GroundTile") ? fp.tileSteps : h.collider.CompareTag("GroundWood") ? fp.woodSteps : set;
            if (set == null || set.Length == 0) return;
            if (!steps.isPlaying) stepsAt.Reset(); stepsAt.Place(steps.transform, stepsLp, transform.position + Vector3.up * 0.1f, 0.1f);
            steps.pitch = Random.Range(0.94f, 1.06f); steps.PlayOneShot(set[Random.Range(0, set.Length)], (speed > 4f ? 0.3f : 0.15f) * Volumes.Steps);
        }
        Vector3 shift, facing = Vector3.forward; float turned;
        void Approach(Vector3 pos, bool cant, float dt)
        {
            var k = cant ? null : Hands.Lock(Slot); var want = Vector3.zero;
            if (k)
            {
                facing = -Hands.Face(k); facing.y = 0; want = k.placeLockpickPt.position - facing.normalized * 0.46f - pos; want.y = 0;
                if (want.magnitude > 2.2f) { k = null; want = Vector3.zero; }
            }
            Vector3 front = Vector3.zero, end = Vector3.zero; var h = cant || k ? null : Hands.Clock(Slot, pos, out front, out end);
            if (h)
            {
                want = h.position + front * 0.37f - pos; want.y = 0;
                if (want.magnitude > 2.2f) { h = null; want = Vector3.zero; } else facing = -front;
            }
            var was = shift; shift = Vector3.MoveTowards(shift, want, (cant ? 7f : k || h ? 1.7f : 0.6f + vel.magnitude) * dt); if (!cant) vel += (shift - was) / dt;
            turned = cant ? 0 : Mathf.MoveTowards(turned, k || h ? 1 : 0, dt / 0.4f); Hand.Lock(k, (shift - want).magnitude < 0.2f); Hand.Dial(h, front, end, (shift - want).magnitude < 0.2f);
            if (turned > 0) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(facing), turned * turned * (3 - 2 * turned));
            if (shift != Vector3.zero) anim.transform.localPosition += transform.InverseTransformVector(shift);
        }
        float deadUntil; Quaternion deadRot; Vector3 deadPos;
        public void PlayDeath()
        {
            deadUntil = Time.time + 4.5f;
            deadPos = transform.position; deadRot = transform.rotation;
            anim.enabled = false;
            var blood = Resources.FindObjectsOfTypeAll<ParticleSystem>().FirstOrDefault(p => p.name.StartsWith("PS_Blood_Burst_Omni") && p.gameObject.scene.IsValid());
            if (blood)
            {
                var b = Instantiate(blood.gameObject, transform.position + Vector3.up * 1.1f, Quaternion.identity);
                b.SetActive(true); b.GetComponent<ParticleSystem>().Play(true); Destroy(b, 4f);
            }
        }

        void Update()
        {
            if (Time.time < deadUntil)
            {
                float k = Mathf.Clamp01((4.5f - (deadUntil - Time.time)) / 0.4f);
                transform.SetPositionAndRotation(deadPos + Vector3.up * 0.15f * k, deadRot * Quaternion.Euler(-88f * k * k, 0, 0));
                return;
            }
            float ease = 1 - Mathf.Exp(-14f * Time.deltaTime);
            EyeNow = Mathf.Lerp(EyeNow, Eye, ease); PitchNow = Mathf.LerpAngle(PitchNow, Pitch, ease);
            bool down = (Flags & PlayerFlags.Down) != 0;
            if (!anim.enabled) anim.enabled = true;
            fallen = Mathf.MoveTowards(fallen, down || lying ? 1 : 0, Time.deltaTime / 0.4f);
            anim.transform.localRotation = Quaternion.Euler(84f * fallen * fallen, 0, 0); anim.transform.localPosition = new Vector3(0, 0.16f, -1.25f) * fallen;
            if (!Interp.Sample(out var pos, out var yaw, out var go)) return;
            var dt = Mathf.Max(Time.deltaTime, 1e-4f);
            vel = go; vel.y = 0; airborne = (Flags & PlayerFlags.Grounded) != 0 ? 0 : airborne + Time.deltaTime;
            var turn = Mathf.DeltaAngle(lastYaw, yaw) / dt;
            lastPos = pos; lastYaw = yaw;
            transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            Approach(pos, (Flags & (PlayerFlags.Hiding | PlayerFlags.Dead | PlayerFlags.Down)) != 0, dt);
            bool hidden = (Flags & (PlayerFlags.Hiding | PlayerFlags.Dead)) != 0;
            if ((Flags & PlayerFlags.Hiding) != 0 && (Flags & PlayerFlags.Dead) == 0 && Beds.Of(pos) is var bed && bed)
            {
                Beds.Lie(this, bed, out var aside, out lieRot); lying = true; hidden = false; vel = Vector3.zero; float u = fallen * fallen * (3 - 2 * fallen);
                transform.rotation = Quaternion.Slerp(transform.rotation, lieRot, u); transform.position += aside * u;
                anim.transform.localRotation = Quaternion.Euler(87f * u, 0, 0); anim.transform.localPosition = new Vector3(0, 0.1f, -1.25f) * u;
            }
            else lying = false;
            anim.gameObject.SetActive(!hidden && !LivesSync.EyesOf(this));
            if (hidden) { lamp.enabled = false; return; }
            Speed = Mathf.Lerp(Speed, vel.magnitude, ease);
            if (gait == null || !gait.Ready)
            {
                anim.SetFloat("Forward", down ? 0 : Mathf.Clamp01(vel.magnitude / 5f), 0.1f, Time.deltaTime);
                anim.SetFloat("Turn", Mathf.Clamp(turn / 360f, -1, 1), 0.1f, Time.deltaTime);
                anim.SetBool("Crouch", !down && (Flags & PlayerFlags.Crouch) != 0);
                anim.SetBool("OnGround", true);
            }
            bool flash = (Flags & PlayerFlags.Light) != 0, lighter = (Flags & PlayerFlags.Lighter) != 0;
            lamp.enabled = (flash || lighter) && !lying;
            if (flash) { lamp.type = LightType.Spot; lamp.range = 15; lamp.spotAngle = 50; lamp.intensity = 1.2f; lamp.color = Color.white; lamp.transform.localPosition = new Vector3(0.2f, 1.4f, 0.3f); lamp.transform.localRotation = Quaternion.Euler(Pitch, 0, 0); }
            else if (lighter) { lamp.type = LightType.Point; lamp.range = 3.5f; lamp.intensity = 0.9f; lamp.color = new Color(1f, 0.7f, 0.35f); lamp.transform.localPosition = new Vector3(0.25f, 1.2f, 0.35f); }
        }
    }
}
