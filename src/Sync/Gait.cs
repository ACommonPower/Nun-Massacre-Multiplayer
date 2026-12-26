using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace NunMP.Sync
{
    public class Gait
    {
        public class Tune
        {
            public float RunFrom = 2.002f, RunFull = 3.721f, HipShare = 0.571f, HipMost = 46.060f, HipSpring = 6.870f, Settle = 0.559f, Trigger = 0.222f, StepTime = 0.285f, StepLift = 0.077f, Lean = 2.291f, LeanSpring = 47.508f, LeanDamp = 0.888f, Duty = 1.112f, Sink = 0.044f, Fade = 5.120f, Quick = 1.384f, Trail = 0.348f, Ahead = 0.480f, Most = 0.995f;
            public static readonly (string n, float lo, float hi)[] Range =
            {
                (nameof(RunFrom), 1.4f, 2.6f), (nameof(RunFull), 3.2f, 6f), (nameof(HipShare), 0.35f, 1f), (nameof(HipMost), 30f, 70f), (nameof(HipSpring), 5f, 16f), (nameof(Settle), 0.3f, 0.95f), (nameof(Trigger), 0.1f, 0.26f), (nameof(StepTime), 0.18f, 0.36f),
                (nameof(StepLift), 0.04f, 0.12f), (nameof(Lean), 0.5f, 4f), (nameof(LeanSpring), 25f, 120f), (nameof(LeanDamp), 0.5f, 1.1f), (nameof(Duty), 0.75f, 1.2f), (nameof(Sink), 0f, 0.06f), (nameof(Fade), 3f, 12f), (nameof(Quick), 0.95f, 1.45f), (nameof(Trail), 0.28f, 0.6f), (nameof(Ahead), 0.2f, 0.55f), (nameof(Most), 0.9f, 1.9f),
            };
            public float this[int i] { get => (float)typeof(Tune).GetField(Range[i].n).GetValue(this); set => typeof(Tune).GetField(Range[i].n).SetValue(this, value); }
            public Tune Copy() => (Tune)MemberwiseClone();
        }
        public static Tune Now = new Tune();
        public Tune T = Now;

        const int N = 48; const int Idle = 0, Walk = 1, Run = 2, LowIdle = 3, LowWalk = 4, Air = 5;
        static readonly string[] Names = { "HumanoidIdle", "HumanoidWalk", "HumanoidRun", "HumanoidCrouchIdle", "HumanoidCrouchWalk", "HumanoidMidAir" };
        class Move { public AnimationClip clip; public float len, stride, start; public Vector3[][] foot = { new Vector3[N], new Vector3[N] }; public bool[][] down = { new bool[N], new bool[N] }; }
        static readonly Dictionary<string, Move[]> known = new Dictionary<string, Move[]>();

        class Foot
        {
            public Transform thigh, calf, foot; public float upper, lower; public bool planted; public Vector3 at, from, was; public float yaw, fromYaw, u = 1, time = 0.2f, ground, lift, turned, up; public bool idle;
            public Vector3 target; public Quaternion rot;
        }
        readonly Foot[] feet = { new Foot(), new Foot() };
        readonly Animator a; readonly Transform root, hips, spine, chest; PlayableGraph graph; AnimationMixerPlayable mix; readonly AnimationClipPlayable[] play = new AnimationClipPlayable[6];
        readonly Move[] m; readonly float[] w = new float[6]; readonly Vector3[] stand = new Vector3[2], low = new Vector3[2]; float ankle;
        float phase, crouch, air, move, hip, hipSpeed, pelvis, lean, leanV, side, sideV, idle, runW; bool back, fresh = true; Vector3 lastVel; float now = 0.016f;
        public System.Action<int, float> OnStep; public bool Ready; public int Mask;
        public Vector3 FootAt(int i) => feet[i].foot.position; public bool Planted(int i) => feet[i].planted; public float Knee(int i) => Vector3.Angle(feet[i].thigh.position - feet[i].calf.position, feet[i].foot.position - feet[i].calf.position); public Transform Hips => hips; public float Strain; public float Cadence; public float AirW => air; public float Ankle => ankle;

        public Gait(string who, Animator an, Transform rt, IEnumerable<AnimationClip> clips)
        {
            a = an; root = rt; Mask = LayerMask.GetMask("Ground", "Default", "Furniture", "ScenarioCollision", "Wall"); if (!a.isHuman) return;
            Transform B(HumanBodyBones b) => a.GetBoneTransform(b);
            hips = B(HumanBodyBones.Hips); spine = B(HumanBodyBones.Spine); chest = B(HumanBodyBones.Chest) ?? spine;
            for (int i = 0; i < 2; i++)
            {
                var f = feet[i]; f.thigh = B(i == 0 ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg); f.calf = B(i == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg); f.foot = B(i == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                f.upper = Vector3.Distance(f.thigh.position, f.calf.position); f.lower = Vector3.Distance(f.calf.position, f.foot.position);
            }
            var set = Names.Select(n => clips.FirstOrDefault(c => c && c.name == n)).ToArray(); if (set.Any(c => !c)) { Plugin.Log.LogWarning("walking clips missing"); return; }
            a.runtimeAnimatorController = null; a.applyRootMotion = false; a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create("NunMP " + who); graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mix = AnimationMixerPlayable.Create(graph, 6, true);
            for (int i = 0; i < 6; i++) { play[i] = AnimationClipPlayable.Create(graph, set[i]); play[i].SetSpeed(0); graph.Connect(play[i], 0, mix, i); }
            var o = AnimationPlayableOutput.Create(graph, "body", a); o.SetSourcePlayable(mix); graph.Play();
            if (!known.TryGetValue(who, out m) || m.Any(x => !x.clip)) known[who] = m = Learn(set);
            stand[0] = m[Idle].foot[0][0]; stand[1] = m[Idle].foot[1][0]; low[0] = m[LowIdle].foot[0][0]; low[1] = m[LowIdle].foot[1][0]; ankle = Mathf.Min(stand[0].y, stand[1].y);
            Ready = true;
        }
        public void Dispose() { if (graph.IsValid()) graph.Destroy(); Ready = false; }

        void Put(int i, float weight, float t) { mix.SetInputWeight(i, weight); if (weight > 0) play[i].SetTime(t); }

        Move[] Learn(AnimationClip[] set)
        {
            var r = new Move[6];
            for (int k = 0; k < 6; k++)
            {
                var x = r[k] = new Move { clip = set[k], len = Mathf.Max(0.05f, set[k].length) };
                for (int i = 0; i < N; i++)
                {
                    for (int j = 0; j < 6; j++) Put(j, j == k ? 1 : 0, x.len * i / N); graph.Evaluate(0);
                    for (int f = 0; f < 2; f++) x.foot[f][i] = root.InverseTransformPoint(feet[f].foot.position);
                }
                if (k != Walk && k != Run && k != LowWalk) continue;
                float sum = 0; int n = 0;
                for (int f = 0; f < 2; f++)
                {
                    float lo = x.foot[f].Min(p => p.y), hi = x.foot[f].Max(p => p.y);
                    for (int i = 0; i < N; i++)
                    {
                        float back = x.foot[f][i].z - x.foot[f][(i + 1) % N].z; bool on = x.foot[f][i].y < lo + 0.02f + (hi - lo) * 0.14f && back > 0; x.down[f][i] = on; if (on) { sum += back * N; n++; }
                    }
                }
                x.stride = n > 0 ? sum / n : set[k].averageSpeed.z * x.len; int best = 0; for (int i = 1; i < N; i++) if (x.foot[0][i].z > x.foot[0][best].z) best = i; x.start = (float)best / N;
            }
            Plugin.Log.LogInfo($"walks: walk {r[Walk].stride:0.00} m, run {r[Run].stride:0.00} m, crouched {r[LowWalk].stride:0.00} m a stride"); return r;
        }

        static float Rate(float v, float low) { float walk = 0.75f * Mathf.Pow(Mathf.Max(v, 0.05f), 0.55f), run = 1.1f + 0.085f * v; return Mathf.Lerp(Mathf.Lerp(walk, run, Mathf.InverseLerp(1.8f, 2.6f, v)), 0.92f * Mathf.Pow(Mathf.Max(v, 0.05f), 0.4f), low); }
        bool Down(int f, float p) { float s = 0, all = 0; foreach (int k in new[] { Walk, Run, LowWalk }) { if (w[k] <= 0.001f) continue; int i = (int)(Mathf.Repeat(p + m[k].start, 1f) * N) % N; all += w[k]; if (m[k].down[f][i]) s += w[k]; } return all > 0 && s > all * 0.5f * T.Duty; }

        public void Lie(float dt)
        {
            if (!Ready) return; idle += dt; for (int i = 0; i < 6; i++) Put(i, i == Idle ? 1 : 0, Mathf.Repeat(idle, m[i].len)); graph.Evaluate(0); fresh = true; lean = leanV = side = sideV = hip = hipSpeed = pelvis = move = crouch = air = 0; lastVel = Vector3.zero;
        }
        public void Step(Vector3 vel, bool crouched, bool inAir, float dt)
        {
            if (!Ready || dt <= 0) return; now = dt;
            vel.y = 0; float v = vel.magnitude; var fwd = root.forward; float yaw = root.eulerAngles.y;
            crouch = Mathf.MoveTowards(crouch, crouched ? 1 : 0, dt / 0.28f); air = Mathf.MoveTowards(air, inAir ? 1 : 0, dt / (inAir ? 0.16f : 0.1f)); move = Mathf.Lerp(move, Mathf.Clamp01(v / 0.5f), 1 - Mathf.Exp(-T.Fade * 2f * dt));
            float to = 0;
            if (v > 0.12f) { float ang = Vector3.SignedAngle(fwd, vel, Vector3.up); back = Mathf.Abs(ang) > (back ? 82f : 104f); to = back ? Mathf.DeltaAngle(0, ang - 180f) : ang; }
            hip = Mathf.SmoothDampAngle(hip, to * Mathf.Clamp01(v / 0.4f), ref hipSpeed, 1f / T.HipSpring, 900f, dt);
            float turned = Mathf.Clamp(hip * T.HipShare, -T.HipMost, T.HipMost), rest = Mathf.DeltaAngle(0, hip - turned);
            float cr = crouch * crouch * (3 - 2 * crouch); runW = Mathf.Lerp(runW, Mathf.InverseLerp(T.RunFrom, T.RunFull, v), 1 - Mathf.Exp(-T.Fade * dt));
            Cadence = v > 0.12f ? Rate(v, cr) * T.Quick : 0; float walkStride = Mathf.Lerp(Mathf.Lerp(m[Walk].stride, m[Run].stride, runW), m[LowWalk].stride, cr), scale = v > 0.12f ? Mathf.Clamp(v / Cadence / walkStride, 0.15f, T.Most) : 1;
            phase = Mathf.Repeat(phase + (back ? -1 : 1) * Cadence * dt, 1f); idle += dt;
            w[Idle] = (1 - move) * (1 - cr); w[Walk] = move * (1 - runW) * (1 - cr); w[Run] = move * runW * (1 - cr); w[LowIdle] = (1 - move) * cr; w[LowWalk] = move * cr; w[Air] = 0;
            for (int i = 0; i < 6; i++) w[i] *= 1 - air; w[Air] = air;
            for (int i = 0; i < 6; i++) Put(i, w[i], i == Idle || i == LowIdle ? Mathf.Repeat(idle, m[i].len) : i == Air ? 0 : Mathf.Repeat(phase + m[i].start, 1f) * m[i].len);
            graph.Evaluate(0);

            var acc = (vel - lastVel) / dt; lastVel = vel; acc = Vector3.ClampMagnitude(acc, 14f);
            float push = Vector3.Dot(acc, fwd) * T.Lean * 0.4f + (back ? -1 : 1) * (v * 0.35f - 2.4f * Mathf.Clamp01(v)) * T.Lean * (1 - cr), roll = -Vector3.Dot(acc, root.right) * T.Lean * 0.3f;
            leanV += ((push - lean) * T.LeanSpring - leanV * 2 * T.LeanDamp * Mathf.Sqrt(T.LeanSpring)) * dt; lean = Mathf.Clamp(lean + leanV * dt, -9f, 17f);
            sideV += ((roll - side) * T.LeanSpring - sideV * 2 * T.LeanDamp * Mathf.Sqrt(T.LeanSpring)) * dt; side = Mathf.Clamp(side + sideV * dt, -8f, 8f);

            hips.Rotate(Vector3.up, turned, Space.World); spine.Rotate(Vector3.up, -turned * 0.55f, Space.World); chest.Rotate(Vector3.up, -turned * 0.45f, Space.World);
            var q = Quaternion.Euler(0, rest, 0); var moving = Mathf.Clamp01(move * 1.4f) * (1 - air);
            for (int i = 0; i < 2; i++)
            {
                var f = feet[i]; var p = root.InverseTransformPoint(f.foot.position); var n = Vector3.Lerp(stand[i], low[i], cr); var d = p - n; d.y = 0;
                float s = Mathf.Lerp(1, scale, moving); var away = q * new Vector3(d.x, 0, d.z * s); f.lift = Mathf.Max(0, p.y - ankle);
                var want = root.TransformPoint(n.x + away.x, 0, n.z + away.z); f.turned = yaw + (turned + rest * 0.5f) * moving; bool feel = air < 0.5f;
                Ground(f, want);
                bool on = moving > 0.35f ? Down(i, phase) : true;
                if (moving > 0.35f && v > 0.5f) { var hp = root.TransformPoint(n.x, 0, n.z); float ahead = Vector3.Dot((f.planted ? f.at : want) - hp, vel / v); if (f.planted && ahead < -T.Trail || !f.planted && ahead > T.Ahead) on = false; }
                if (fresh) { f.planted = feel; f.at = want; f.yaw = f.turned; f.u = 1; }
                if (!feel) { if (f.planted) Release(f, 0.18f); }
                else if (moving > 0.35f)
                {
                    f.idle = false; float cycle = Cadence > 0 ? 1 / Cadence : 1;
                    if (f.planted && (!on || Flat(want - f.at) > Mathf.Lerp(0.3f, 0.55f, runW))) Release(f, Mathf.Clamp(cycle * T.Settle * 0.42f, 0.09f, 0.4f));
                    else if (!f.planted && on && f.u > 0.6f) { f.planted = true; f.at = f.was; f.at.y = 0; OnStep?.Invoke(i, v); }
                }
                else if (f.planted) { bool far = Flat(want - f.at) > T.Trigger || Mathf.Abs(Mathf.DeltaAngle(f.yaw, f.turned)) > 38f; if (far && feet[1 - i].planted) { Release(f, T.StepTime); f.idle = true; } }
                else if (f.u >= 1) { f.planted = true; f.at = want; f.yaw = f.turned; }
                float up = f.lift * moving + (1 - moving) * Mathf.Max(0, p.y - n.y) + (air > 0 ? air * f.lift : 0); Vector3 at; float fy;
                if (f.planted) { at = f.at; fy = f.yaw; up = Mathf.Min(up, 0.02f + 0.05f * runW); if (f.u < 1) f.u = Mathf.Min(1, f.u + dt / f.time); }
                else { f.u = Mathf.Min(1, f.u + dt / f.time); float k = f.u * f.u * (3 - 2 * f.u); at = Vector3.Lerp(f.from, want, k); fy = Mathf.LerpAngle(f.fromYaw, f.turned, k); if (f.idle) up = Mathf.Max(up, T.StepLift * Mathf.Sin(f.u * Mathf.PI)); f.yaw = fy; }
                if (!f.planted && !f.idle && moving > 0.35f) up = Mathf.Max(up, T.StepLift * 0.8f * Mathf.Sin(Mathf.Clamp01(f.u) * Mathf.PI));
                f.up = fresh ? up : Mathf.Lerp(f.up, up, 1 - Mathf.Exp(-38f * dt));
                f.was = at; at.y = root.position.y + ankle + f.ground * (1 - air) + f.up; f.target = at;
                f.rot = Quaternion.Euler(0, Mathf.DeltaAngle(yaw + turned, fy), 0) * f.foot.rotation;
            }
            fresh = false;
            hips.Rotate(root.right, lean * 0.45f, Space.World); hips.Rotate(fwd, side * 0.5f, Space.World); spine.Rotate(root.right, lean * 0.35f, Space.World); chest.Rotate(root.right, lean * 0.2f, Space.World);
            float need = Mathf.Min(0, Mathf.Min(feet[0].ground, feet[1].ground)) - T.Sink * moving; Strain = 0;
            for (int r = 0; r < 2; r++) for (int i = 0; i < 2; i++)
            {
                var f = feet[i]; if (!f.planted) continue; var h = f.thigh.position + Vector3.up * need; float reach = (f.upper + f.lower) * 0.992f; var d = f.target - h; float flat = Flat(d); if (flat > reach * 0.95f) flat = reach * 0.95f;
                float y = Mathf.Sqrt(reach * reach - flat * flat); if (-d.y > y) need -= -d.y - y;
            }
            need = Mathf.Max(need, -0.42f) * (1 - air); pelvis = Mathf.Lerp(pelvis, need, 1 - Mathf.Exp(-16f * dt)); hips.position += Vector3.up * pelvis;
            for (int i = 0; i < 2; i++) Bend(feet[i]);
        }
        static float Flat(Vector3 d) => Mathf.Sqrt(d.x * d.x + d.z * d.z);
        void Release(Foot f, float time) { f.planted = false; f.from = f.at; f.fromYaw = f.yaw; f.u = 0; f.time = time; f.idle = false; }

        void Ground(Foot f, Vector3 want)
        {
            var p = f.planted ? f.at : want; p.y = root.position.y + 0.45f; float g = 0;
            if (Physics.Raycast(p, Vector3.down, out var hit, 0.95f, Mask, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.5f) g = hit.point.y - root.position.y;
            f.ground = fresh ? g : Mathf.MoveTowards(f.ground, g, 2.6f * now);
        }

        void Bend(Foot f)
        {
            var h = f.thigh.position; var t = f.target; var d = t - h; float all = f.upper + f.lower, len = Mathf.Clamp(d.magnitude, 0.12f, all * 0.999f); if (f.planted) Strain = Mathf.Max(Strain, d.magnitude - all);
            var dir = d.normalized; var pole = f.calf.position - h; pole -= dir * Vector3.Dot(pole, dir); var ahead = Quaternion.Euler(0, Mathf.DeltaAngle(0, hip) * 0.4f, 0) * root.forward; ahead -= dir * Vector3.Dot(ahead, dir); pole = pole.normalized * 0.6f + ahead.normalized * 0.4f; pole = (pole - dir * Vector3.Dot(pole, dir)).normalized;
            float x = (f.upper * f.upper - f.lower * f.lower + len * len) / (2 * len), y = Mathf.Sqrt(Mathf.Max(0, f.upper * f.upper - x * x)); var knee = h + dir * x + pole * y;
            f.thigh.rotation = Quaternion.FromToRotation(f.calf.position - h, knee - h) * f.thigh.rotation; f.calf.rotation = Quaternion.FromToRotation(f.foot.position - f.calf.position, h + dir * len - f.calf.position) * f.calf.rotation; f.foot.rotation = f.rot;
        }
    }
}
