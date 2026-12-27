using System.Collections.Generic;
using System.Linq;
using GrannyClone;
using HarmonyLib;
using NavDist;
using NodeCanvas.Framework;
using NunMP.Net;
using UnityEngine;
using UnityEngine.AI;

namespace NunMP.Sync
{
    public class Pace : MonoBehaviour
    {
        const float Near = 13f, Floor = 3.2f, Calm = 45f, HintAfter = 420f, HintEvery = 50f;
        static readonly Dictionary<byte, float> strain = new Dictionary<byte, float>();
        static readonly List<(Vector3 p, float t)> falls = new List<(Vector3, float)>();
        static readonly List<Vector3> lastHides = new List<Vector3>();
        static readonly HashSet<string> done = new HashSet<string>();
        static float next, calmUntil, lastProgress, nextHint;
        static byte ambushed = 254;
        const byte HintEv = 70;

        static float Patience => DifficultyController.CurrentDifficulty == DifficultyLevel.Easy ? 45f : DifficultyController.CurrentDifficulty == DifficultyLevel.Medium ? 70f : DifficultyController.CurrentDifficulty == DifficultyLevel.Hard ? 100f : 130f;
        static bool HintsOn => Rules.Hints;
        public static string Debug => $"patience={Patience} strain={string.Join(" ", strain.Select(s => s.Key + ":" + s.Value.ToString("0.00")))} calm={Mathf.Max(0, calmUntil - Time.time):0} falls={falls.Count} hides={string.Join(" ", lastHides)} progress={Time.time - lastProgress:0}s ago ({done.Count})";
        public static void TestStrain(float v) { foreach (var k in strain.Keys.ToList()) strain[k] = v; calmUntil = 0; }
        public static void TestLost() { lastProgress = Time.time - HintAfter - 1; nextHint = 0; }

        public static void Init()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, _) => { Ears.Clear(); strain.Clear(); falls.Clear(); lastHides.Clear(); done.Clear(); calmUntil = 0; lastProgress = Time.time; ambushed = 254; };
            Session.HostChanged += () => lastProgress = Time.time;
            Session.On(Msg.Event, (slot, r) =>
            {
                if (r.ReadByte() != HintEv || !GameFlow.InGame || Events.CatchingUp) return;
                Whisper(new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
            });
        }

        public static void Progress(WEv ev, string id)
        {
            if (ev != WEv.ItemTaken && ev != WEv.StateChange && ev != WEv.FsmEvent && ev != WEv.Glass) return;
            if (id != null && done.Add(ev + id)) lastProgress = Time.time;
        }
        public static void Fell(byte slot)
        {
            var at = slot == Session.MySlot ? (PlayerSync.Local ? PlayerSync.Local.transform.position : Vector3.zero) : PlayerSync.Puppets.TryGetValue(slot, out var p) && p ? p.transform.position : Vector3.zero;
            if (at != Vector3.zero) falls.Add((at, Time.time));
        }

        static IEnumerable<(byte slot, Vector3 at, bool down)> Everyone()
        {
            if (PlayerSync.Local && (Targets.LocalEligible || Down.Active)) yield return (Targets.LocalSlot, PlayerSync.Local.transform.position, Down.Active);
            foreach (var p in PlayerSync.Puppets.Values)
                if (p && p.Dummy != null && (p.Dummy.Eligible || (p.Flags & PlayerFlags.Down) != 0)) yield return (p.Slot, p.transform.position, (p.Flags & PlayerFlags.Down) != 0);
        }

        void Update()
        {
            if (!Targets.HostMP || !NunSync.Killer || Time.time < next) return;
            float dt = 0.5f; next = Time.time + dt;
            falls.RemoveAll(f => Time.time - f.t > 300f);
            if (HintsOn) Hint();
            if (!Rules.Pacing || Crawl.Active) return;
            var her = NunSync.Killer.transform.position; bool chasing = Targets.Engaged; bool full = false, body = false;
            var all = Everyone().ToList();
            foreach (var gone in strain.Keys.Where(k => all.All(a => a.slot != k)).ToList()) strain.Remove(gone);
            foreach (var (slot, at, down) in all)
            {
                strain.TryGetValue(slot, out var s);
                bool close = Vector3.Distance(her, at) < (down ? 10f : Near) && Mathf.Abs(her.y - at.y) < Floor;
                if (close) s += dt / (down ? 6f : Patience); else if (down) s -= dt / 6f; else s -= dt / (Patience * 0.8f);
                strain[slot] = s = Mathf.Clamp01(s); full |= s >= 1f; body |= down && s >= 1f;
            }
            if (!full || chasing || !body && Time.time < calmUntil || Targets.SeenAgo < (body ? 2f : 6f) || Stalk.Active || !Free()) return;
            Leave(all.Select(a => a.at).ToList(), body ? "leaves the one who is down" : "ran out of patience");
        }

        static bool Free()
        {
            if (!(NunSync.Fsm && NunSync.Fsm.graph is NodeCanvas.StateMachines.FSM g) || g.currentState == null) return false;
            int n = g.allNodes.IndexOf(g.currentState);
            return n >= 18 && n <= 25 || n == 45 || n >= 67 && n <= 74 || n == 7;
        }

        public static void GoAway(string why = "has had her fun") { var all = Everyone().Select(a => a.at).ToList(); if (all.Count > 0) Leave(all, why); }
        static void Leave(List<Vector3> people, string why = "ran out of patience")
        {
            var bb = NunSync.Killer.GetComponent<Blackboard>(); var corners = bb.GetVariable<List<Transform>>("PossibleRetreat")?.value; var goal = bb.GetVariable<Transform>("RetreatPt"); var her = NunSync.Killer.transform.position;
            float Gap(Vector3 p) => people.Min(q => Vector3.Distance(p, q) + Mathf.Abs(p.y - q.y) * 2f);
            calmUntil = Time.time + Calm; foreach (var k in strain.Keys.ToList()) strain[k] = 0.2f;
            bb.SetValue("CanAttack", false); bb.SetValue("IgnoreSight", false);
            if (goal != null && corners != null)
            {
                var far = corners.Where(c => c && Vector3.Distance(c.position, her) > 6f && SheCan(her, c.position)).OrderByDescending(c => Gap(c.position)).FirstOrDefault();
                if (far) { var usual = goal.value; goal.value = far; Plugin.Instance.StartCoroutine(PutBack(goal, usual)); }
            }
            NunSync.Fsm.SendEvent("Off Map"); Stride.Hurry();
            Plugin.Log.LogInfo($"nun {why}: goes off to {(goal?.value ? goal.value.position.ToString("F0") : "?")}");
        }
        static System.Collections.IEnumerator PutBack(Variable<Transform> v, Transform usual) { yield return new WaitForSeconds(1.5f); v.value = usual; }

        [HarmonyPatch(typeof(Humanoid.Agent.EnemyHunter.Tasks.PickHidePt), "OnExecute")]
        static class HideSpot
        {
            [HarmonyPriority(Priority.Last)]
            static void Postfix(Humanoid.Agent.EnemyHunter.Tasks.PickHidePt __instance)
            {
                if (!Targets.HostMP || !Rules.Pacing || __instance.HideType.value != Humanoid.Agent.EnemyHunter.Tasks.HideType.CloseToPlayer) return;
                var all = Everyone().ToList(); var up = all.Where(a => !a.down).ToList();
                if (up.Count == 0) return;
                var prey = up.OrderBy(a => (strain.TryGetValue(a.slot, out var s) ? s : 0) + (a.slot == ambushed && up.Count > 1 ? 0.5f : 0)).First();
                bool Fine(Vector3 p) => lastHides.All(h => Vector3.Distance(h, p) > 6f) && all.Where(a => a.down).All(a => Vector3.Distance(a.at, p) > 12f)
                    && falls.Count(f => Vector3.Distance(f.p, p) < 14f) < 2;
                var spots = __instance.HidePtSceneOrdered_READONLY.value.Where(p => p).ToList();
                var ok = spots.Where(p => Fine(p.transform.position)).ToList(); if (ok.Count == 0) ok = spots;
                var pick = ok.OrderBy(p => Vector3.Distance(p.transform.position, prey.at) + Mathf.Abs(p.transform.position.y - prey.at.y) * 3f).Take(3).ToList();
                if (pick.Count == 0) return;
                var spot = pick[Random.Range(0, pick.Count)].transform;
                __instance.SaveAs.value = spot; ambushed = prey.slot;
                lastHides.Add(spot.position); if (lastHides.Count > 2) lastHides.RemoveAt(0);
                Plugin.Log.LogInfo($"nun waits near {(prey.slot == Targets.LocalSlot ? "host" : "slot " + prey.slot)} at {spot.position}");
            }
        }

        static void Hint()
        {
            if (Time.time - lastProgress < HintAfter || Time.time < nextHint || Targets.Engaged || Targets.SeenAgo < 20f) return;
            nextHint = Time.time + HintEvery;
            var up = Everyone().Where(a => !a.down).ToList();
            if (up.Count == 0) return;
            var open = new HashSet<string>(done.Where(d => d.StartsWith("ItemTaken")).Select(d => d.Substring(9)));
            ItemInteractable best = null; float bestD = 1e9f;
            var wanted = new HashSet<string>(FindObjectsOfType<StateInteractable>().Where(s => s.states != null && s.stateIndexCurrent >= 0 && s.stateIndexCurrent < s.states.Length)
                .Select(s => s.states[s.stateIndexCurrent]).Where(s => s != null && s.ItemRequired).Select(s => s.ItemRequired.name));
            foreach (var it in FindObjectsOfType<ItemInteractable>())
            {
                if (!wanted.Contains(it.name) || WorldSync.IsTool(it) || it is DocumentItem || it.name.Contains("Lighter") || Items.Mine(it)) continue;
                var id = WorldSync.Id(it); if (id == null || open.Contains(id)) continue;
                foreach (var a in up) { float d = Vector3.Distance(a.at, it.transform.position) + (Reach(a.at, it.transform.position) ? 0 : 60f); if (d < bestD) { bestD = d; best = it; } }
            }
            if (!best) return;
            var pos = best.transform.position;
            Plugin.Log.LogInfo($"lost for {Time.time - lastProgress:0}s: whisper at {best.name} {pos}");
            Session.Broadcast(Msg.Event, w => { w.Write(HintEv); w.Write(pos.x); w.Write(pos.y); w.Write(pos.z); }, true);
            Whisper(pos);
        }
        public static bool Reach(Vector3 a, Vector3 b) => Way(a, b, NavMesh.AllAreas);
        public static bool SheCan(Vector3 a, Vector3 b) => Way(a, b, HerWays);
        public static int HerWays { get { var nav = NunSync.Killer ? NunSync.Killer.GetComponent<NavMeshAgent>() : null; return nav ? nav.areaMask : NavMesh.AllAreas; } }
        static bool Way(Vector3 a, Vector3 b, int mask)
        {
            if (!NavMesh.SamplePosition(a, out var ha, 1.2f, mask) || !NavMesh.SamplePosition(b, out var hb, 2.2f, mask) || Mathf.Abs(hb.position.y - b.y) > 1.5f) return false;
            var path = new NavMeshPath(); return NavMesh.CalculatePath(ha.position, hb.position, mask, path) && path.status == NavMeshPathStatus.PathComplete;
        }

        static AudioSource voice;
        static void Whisper(Vector3 at)
        {
            if (!voice)
            {
                var clip = Resources.FindObjectsOfTypeAll<AudioClip>().FirstOrDefault(c => c.name.StartsWith("Whisper")); if (!clip) return;
                var src = Resources.FindObjectsOfTypeAll<AudioSource>().FirstOrDefault(a => a.gameObject.scene.IsValid() && a.clip == clip);
                voice = new GameObject("NunMP whisper").AddComponent<AudioSource>();
                voice.clip = clip; if (src) voice.outputAudioMixerGroup = src.outputAudioMixerGroup; voice.playOnAwake = false;
                voice.spatialBlend = 1; voice.rolloffMode = AudioRolloffMode.Linear; voice.minDistance = 1.5f; voice.maxDistance = 22f; voice.volume = 0.55f; voice.dopplerLevel = 0;
            }
            voice.transform.position = at; voice.time = Random.Range(0f, Mathf.Max(0, voice.clip.length - 9f)); voice.volume = 0; voice.Play();
            Plugin.Instance.StartCoroutine(Fade(voice));
        }
        static System.Collections.IEnumerator Fade(AudioSource v)
        {
            for (float t = 0; t < 8f && v; t += Time.deltaTime) { v.volume = 0.6f * Mathf.Clamp01(t) * Mathf.Clamp01((8f - t) / 2f); yield return null; }
            if (v) v.Stop();
        }
    }
}
