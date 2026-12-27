using GrannyClone;
using UnityEngine;

namespace NunMP.Sync
{
    public class Mood
    {
        static float tired, fear, testT = -1, testF = -1, seenAt = -99;
        public static byte MyTired => (byte)(255 * (testT >= 0 ? testT : tired));
        public static byte MyFear => (byte)(255 * (testF >= 0 ? testF : fear));
        public static void Test(float t, float f) { testT = t; testF = f; }

        public static void Feel(pReferences me, bool seesHer)
        {
            var ls = LivesSystem.instance;
            float now = ls && ls.stamina ? 1f - Mathf.Clamp01(ls.stamina.GetMeter()) : 0;
            tired = now > tired ? Mathf.MoveTowards(tired, now, 0.05f * 1.2f) : Mathf.MoveTowards(tired, now, 0.05f * 0.12f);
            float d = NunSync.Killer && NunSync.Killer.activeInHierarchy ? Vector3.Distance(NunSync.Killer.transform.position, me.transform.position) : 99;
            if (seesHer && d < 20f) seenAt = Time.time;
            float want = Down.Active ? 0.6f : seesHer && d < 20f ? Mathf.Lerp(1f, 0.5f, d / 20f) : d < 6f && Mathf.Abs(NunSync.Killer.transform.position.y - me.transform.position.y) < 2.5f ? 0.7f : Time.time - seenAt < 6f ? 0.6f : 0;
            fear = want > fear ? Mathf.MoveTowards(fear, want, 0.05f * 2.5f) : Mathf.MoveTowards(fear, want, 0.05f * 0.15f);
        }

        float breath, t, f, run, look, lookTo, nextLook, seed = -1;
        Transform spine, chest, neck, head, lArm, rArm, lFore, rFore, lSh, rSh; Animator of;
        static void Turn(Transform b, Vector3 axis, float deg) { if (b && Mathf.Abs(deg) > 0.01f) b.Rotate(axis, deg, Space.World); }

        public void Pose(Animator a, Transform root, float tiredTo, float fearTo, float speed, float down, bool crouched, bool still)
        {
            if (of != a)
            {
                of = a; if (!a.isHuman) return;
                Transform B(HumanBodyBones b) => a.GetBoneTransform(b);
                spine = B(HumanBodyBones.Spine); chest = B(HumanBodyBones.Chest); neck = B(HumanBodyBones.Neck); head = B(HumanBodyBones.Head);
                lSh = B(HumanBodyBones.LeftShoulder); rSh = B(HumanBodyBones.RightShoulder); lArm = B(HumanBodyBones.LeftUpperArm); rArm = B(HumanBodyBones.RightUpperArm); lFore = B(HumanBodyBones.LeftLowerArm); rFore = B(HumanBodyBones.RightLowerArm);
            }
            if (!spine) return;
            if (seed < 0) seed = Random.value * 50f;
            float dt = Time.deltaTime;
            t = Mathf.MoveTowards(t, tiredTo, dt); f = Mathf.MoveTowards(f, fearTo, dt * 2f); run = Mathf.Clamp01((speed - 1.5f) / 2.5f);
            Vector3 right = root.right, up = Vector3.up, fwd = root.forward;
            if (down > 0.01f)
            {
                float pull = Mathf.Clamp01(speed / 0.25f), swing = Mathf.Sin((Time.time + seed) * 2.6f);
                Turn(lArm, right, -(125f + 30f * swing * pull) * down); Turn(rArm, right, -(125f - 30f * swing * pull) * down);
                Turn(lFore, right, -25f * down); Turn(rFore, right, -25f * down);
                Turn(spine, up, 7f * swing * pull * down); Turn(neck, right, -38f * down);
                Turn(chest, right, Mathf.Sin(Time.time * 5f + seed) * 1.6f * down);
                return;
            }
            breath += dt * Mathf.Lerp(1.5f, 7.5f, Mathf.Max(t, f * 0.8f)); float heave = Mathf.Sin(breath + seed);
            float bow = t * (run > 0.3f ? 18f : 27f) + f * (crouched ? 3f : 7f);
            Turn(spine, right, bow * 0.6f); Turn(chest, right, bow * 0.4f + heave * (0.8f + 4.5f * t + 1.2f * f));
            Turn(neck, right, t * 9f - f * 6f - bow * 0.35f + heave * 2.5f * t);
            if (lSh) { Turn(lSh, fwd, -(heave * 3f * t + 8f * f)); Turn(rSh, fwd, heave * 3f * t + 8f * f); }
            Turn(spine, fwd, Mathf.Sin(Time.time * 5.5f + seed) * 5f * t * run);
            Turn(lArm, right, (12f * t - 24f * f) * (1f - 0.4f * run)); Turn(rArm, right, (12f * t - 24f * f) * (1f - 0.4f * run));
            float tuck = f * (1f - 0.45f * run);
            Turn(lArm, fwd, 20f * tuck); Turn(rArm, fwd, -20f * tuck);
            Turn(lFore, right, -78f * tuck); Turn(rFore, right, -70f * tuck);
            Turn(lFore, up, 42f * tuck); Turn(rFore, up, -42f * tuck);
            float shake = f * f * 1.6f * (1f - run); float n(float o) => (Mathf.PerlinNoise(Time.time * 14f, seed + o) - 0.5f) * 2f;
            Turn(chest, up, n(1) * shake); Turn(lFore, fwd, n(2) * shake * 2.5f); Turn(rFore, fwd, n(3) * shake * 2.5f); Turn(head, up, n(4) * shake);
            if (f > 0.35f && Time.time > nextLook)
            {
                bool turned = Mathf.Abs(lookTo) > 1f;
                lookTo = turned ? 0 : (Random.value < 0.5f ? -1 : 1) * (run > 0.3f ? 75f : Random.Range(35f, 70f));
                nextLook = Time.time + (turned ? Random.Range(1.6f, 4f) : run > 0.3f ? 0.45f : Random.Range(0.6f, 1.3f));
            }
            if (f <= 0.35f || still) lookTo = 0;
            look = Mathf.MoveTowards(look, lookTo, dt * 330f);
            Turn(chest, up, look * 0.25f); Turn(neck, up, look * 0.35f); Turn(head, up, look * 0.4f);
        }
    }
}
