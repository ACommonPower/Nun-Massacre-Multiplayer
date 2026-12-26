using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using GrannyClone;
using HarmonyLib;
using UnityEngine;

namespace NunMP
{
    public class Bot : MonoBehaviour
    {
        public static bool On; public static string Goal = "coffin", Doing = "-"; public static float Forward; public static bool Sprint;
        public static int Steps, Nudges, Caught, Scares; static float began, met; public static readonly List<string> Diary = new List<string>();
        static pReferences Me => Sync.PlayerSync.Local; static Vector3 Feet => Me.characterController.bounds.min + new Vector3(Me.characterController.bounds.extents.x, 0, Me.characterController.bounds.extents.z);
        static void Note(string s) { Diary.Add($"{Time.time - began:0}s {s}"); Plugin.Log.LogInfo("bot: " + s); }

        [HarmonyPatch(typeof(FirstPersonController), "handleMovement")]
        static class Drive { static bool Prepare() => Plugin.Dev; static void Prefix(ref float horizontalInput, ref float verticalInput, ref bool runInput) { if (!On) return; horizontalInput = 0; verticalInput = Forward; runInput = Sprint; } }

        static bool press;
        [HarmonyPatch] static class Key { static bool Prepare() => Plugin.Dev; static System.Reflection.MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("NodeCanvas.Tasks.Conditions.RewiredCheckButton") ?? AccessTools.AllTypes().First(t => t.Name == "RewiredCheckButton"), "OnCheck"); static void Postfix(ref bool __result) { if (On && press) __result = true; } }

        public static string Report() => $"on={On} goal={Goal} doing={Doing} steps={Steps} nudges={Nudges} scares={Scares} caught={Caught} t={Time.time - began:0} nun={(Nun ? Vector3.Distance(Nun.position, Feet) : -1):0}m closest={met:0.0} ended={Sync.LivesSync.Ended} fps={(Time.frameCount - frames) / Mathf.Max(1, Time.realtimeSinceStartup - realAt):0} step={(Time.time - began) / Mathf.Max(1, Time.frameCount - frames) * 1000:0}ms at={(Me ? Feet.ToString("F1") : "-")}";
        static Transform Nun => Sync.NunSync.Killer ? Sync.NunSync.Killer.transform : null;

        const float G = 0.3f, R = 0.19f;
        class Spot { public Vector3 at; public bool low; public Edge[] to; public float cost; public Spot from; public int mark; public float extra; }
        class Edge { public Spot to; public float cost; public Collider wall; public Vector3 wallAt; public bool jump, hopeless; }
        static readonly Dictionary<(int, int, int), Spot> spots = new Dictionary<(int, int, int), Spot>(); static int mark; static int Mask;
        static (int, int, int) K(Vector3 p) => (Mathf.RoundToInt(p.x / G), Mathf.RoundToInt(p.y / 0.4f), Mathf.RoundToInt(p.z / G));
        static readonly Vector3[] Dirs = { Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
        static readonly Collider[] hit = new Collider[8];

        static bool Passable(Collider c)
        {
            if (!c || !c.enabled || !c.gameObject.activeInHierarchy) return true;
            var m = c.GetComponentInParent<MoveInteractable>(); if (m && m.CanMove) return true;
            var it = c.GetComponentInParent<ItemInteractable>(); if (it) return !it.CantPickUp;
            var rb = c.attachedRigidbody; if (rb && !rb.isKinematic && !m) return true;
            return Nun && c.transform.IsChildOf(Nun);
        }
        static Collider Blocks(Vector3 at, float r)
        {
            int n = Physics.OverlapSphereNonAlloc(at, r, hit, Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (!Passable(hit[i])) return hit[i];
            return null;
        }
        static bool Floor(Vector3 from, float down, out RaycastHit h)
        {
            var o = from; for (int i = 0; i < 5; i++) { if (!Physics.Raycast(o, Vector3.down, out h, down, Mask, QueryTriggerInteraction.Ignore)) return false; if (!Passable(h.collider)) return true; down -= o.y - h.point.y + 0.01f; o = h.point + Vector3.down * 0.01f; }
            h = default; return false;
        }
        static Collider Between(Vector3 a, Vector3 b)
        {
            var d = b - a; foreach (var h in Physics.RaycastAll(a, d.normalized, d.magnitude, Mask, QueryTriggerInteraction.Ignore)) if (!Passable(h.collider)) return h.collider;
            return null;
        }
        static Spot At(Vector3 p) { var k = K(p); if (!spots.TryGetValue(k, out var s)) spots[k] = s = new Spot { at = p, low = Blocks(p + Vector3.up * 1.25f, R) || Blocks(p + Vector3.up * 1.6f, R) }; return s; }
        static Edge Try(Spot s, Vector3 d)
        {
            var e = new Edge(); var q = s.at + d * G;
            if (Flat(q - Acid) < 1.3f && Mathf.Abs(q.y - Acid.y) < 2.5f) { e.hopeless = true; return e; }
            if (!Bridged && Flat(q - Wire) < 1.25f && Mathf.Abs(q.y - Wire.y) < 2f) return e;
            if (!Floor(q + Vector3.up * 0.95f, 5f, out var h) && !Floor(q + Vector3.up * 0.4f, 4.4f, out h)) { e.hopeless = true; return e; }
            var at = h.point; if (at.y < 9f && at.y > 5.3f && Flat(q - Wire) < 3f && h.collider.GetComponentInParent<ItemInteractable>()) return e;
            if (at.y < 6.4f && at.y > 5.3f && Flat(q - Wire) < 3f && q.z > 50.5f) return e;
            float up = at.y - s.at.y; if (up > 0.95f) { e.hopeless = true; return e; }
            Collider c = Blocks(at + Vector3.up * (R + 0.37f), R) ?? Blocks(at + Vector3.up * 0.7f, R);
            float y = Mathf.Max(s.at.y, at.y) + 0.42f; if (!c) c = Between(new Vector3(s.at.x, y, s.at.z), new Vector3(at.x, y, at.z));
            if (c) { e.wall = c; e.wallAt = c.transform.position; return e; }
            e.to = At(at); e.jump = up > 0.36f; e.cost = G * (e.to.low ? 3f : 1f) + (e.jump ? 3f : 0) + (up < -1.5f ? 6f : 0); return e;
        }
        static bool bridgeWas; static readonly Vector3 Acid = new Vector3(216.1f, 9.9f, 47.5f), Wire = new Vector3(238.4f, 6.4f, 51.6f); static StateInteractable[] wires;
        static bool Bridged { get { if (wires == null || wires.Any(w => !w)) wires = Resources.FindObjectsOfTypeAll<StateInteractable>().Where(x => x.gameObject.scene.IsValid() && Plugin.Path_(x.transform).StartsWith("Scripted Main") && x.name.StartsWith("Barbed Wire Puzzle")).ToArray(); return !wires.Any(w => w.gameObject.activeInHierarchy && w.stateIndexCurrent == 0 || w.gameObject.activeInHierarchy && w.stateIndexCurrent == 3); } }
        static readonly Vector3[] Line = { new Vector3(236.25f, 7.4f, 50.3f), new Vector3(236f, 7.5f, 50.8f), new Vector3(235.95f, 7.5f, 51.4f), new Vector3(236.6f, 7.5f, 52f), new Vector3(237.2f, 7.65f, 52f), new Vector3(237.8f, 7.72f, 51.5f), new Vector3(238.4f, 7.8f, 51f), new Vector3(239f, 7.9f, 50.5f), new Vector3(239.6f, 8f, 50f) };
        static Spot[] plank;
        static void Plank(Spot s)
        {
            if (s.to == null) s.to = new Edge[6]; if (plank == null) { plank = Line.Select(v => new Spot { at = v, to = Enumerable.Range(0, 6).Select(_ => new Edge { hopeless = true }).ToArray() }).ToArray(); for (int i = 0; i < plank.Length; i++) { if (i > 0) plank[i].to[4] = new Edge { to = plank[i - 1], cost = 0.8f }; if (i < plank.Length - 1) plank[i].to[5] = new Edge { to = plank[i + 1], cost = 0.8f }; } }
            var last = plank[Line.Length - 1]; if (last.to[5].to == null && Floor(new Vector3(239.25f, 9f, 49.5f), 2f, out var up)) last.to[5] = new Edge { to = At(up.point), cost = 0.6f };
            if (s.to[4] != null || plank.Contains(s)) return;
            foreach (var (end, k) in new[] { (plank[0], 0), (plank[Line.Length - 1], 5) }) if (Flat(s.at - end.at) < (k == 0 ? 0.4f : 0.7f) && Mathf.Abs(s.at.y - end.at.y) < 0.6f) { s.to[4] = new Edge { to = end, cost = 0.3f }; if (k == 0) end.to[4] = new Edge { to = s, cost = 0.3f }; }
        }
        static bool Still(Edge e) => e.wall && e.wall.enabled && e.wall.gameObject.activeInHierarchy && (e.wall.transform.position - e.wallAt).sqrMagnitude < 0.01f && !Passable(e.wall);

        static List<Spot> Flood()
        {
            Mask = ~((1 << LayerMask.NameToLayer("Player")) | (1 << 2)); mark++; bool br = Bridged; if (br != bridgeWas) { bridgeWas = br; spots.Clear(); plank = null; } var all = new List<Spot>(); var heap = new SortedSet<(float, int, Spot)>(Comparer<(float, int, Spot)>.Create((a, b) => a.Item1 != b.Item1 ? a.Item1.CompareTo(b.Item1) : a.Item2.CompareTo(b.Item2))); int n = 0;
            var p = Feet; if (Floor(p + Vector3.up * 0.4f, 3f, out var f)) p = f.point; var s0 = At(p); if (br && Flat(p - Wire) < 3f && p.y > 6.8f && p.y < 9f) { Plank(s0); if (plank.Min(k => Flat(k.at - p)) < 0.6f) s0 = plank.OrderBy(k => Flat(k.at - p)).First(); }
            s0.cost = 0; s0.from = null; s0.mark = mark; heap.Add((0, n++, s0)); var done = new HashSet<Spot>(); var nun = Nun ? Nun.position : Vector3.one * 9999;
            while (heap.Count > 0 && done.Count < 250000)
            {
                var top = heap.Min; heap.Remove(top); var s = top.Item3; if (!done.Add(s)) continue; all.Add(s);
                if (s.to == null) s.to = new Edge[6]; if (br) Plank(s);
                for (int i = 0; i < 6; i++)
                {
                    if (i > 3 && s.to[i] == null) continue;
                    var e = s.to[i]; if (i < 4 && (e == null || e.to == null && !e.hopeless && !Still(e))) { if (!(plank != null && plank.Contains(s))) e = s.to[i] = Try(s, Dirs[i]); }
                    if (e.to == null || done.Contains(e.to)) continue;
                    float dn = Vector3.Distance(e.to.at, nun), c = s.cost + e.cost * (dn < 12 ? 1 + 30f / (1 + dn * dn * 0.12f) : 1);
                    if (e.to.mark == mark && e.to.cost <= c) continue;
                    e.to.mark = mark; e.to.cost = c; e.to.from = s; heap.Add((c, n++, e.to));
                }
            }
            return all;
        }
        static Spot Near(List<Spot> all, Vector3 c, float reach, Transform sight, float up = 2.5f)
        {
            Spot best = null; float bc = float.MaxValue;
            foreach (var s in all)
            {
                float dx = s.at.x - c.x, dz = s.at.z - c.z, dy = c.y - s.at.y; if (dx * dx + dz * dz > reach * reach || dy < -0.6f || dy > up || s.cost >= bc) continue;
                if (sight && !Sees(s.at + Vector3.up * (s.low ? 0.55f : 1.45f), c, sight) && !Sees(s.at + Vector3.up * 0.6f, c, sight)) continue;
                best = s; bc = s.cost;
            }
            return best;
        }
        static bool Sees(Vector3 eye, Vector3 c, Transform t)
        {
            var d = c - eye; foreach (var h in Physics.RaycastAll(eye, d.normalized, d.magnitude - 0.05f, Mask, QueryTriggerInteraction.Ignore))
            {
                var x = h.collider.transform; if (x.IsChildOf(t) || t.IsChildOf(x) || t.parent && x.IsChildOf(t.parent) || h.collider.GetComponentInParent<ItemInteractable>() || h.collider.GetComponentInParent<CabinetsInteractable>()) continue;
                if (h.distance > d.magnitude - 0.3f) continue; return false;
            }
            return true;
        }

        static void Face(Vector3 p) { var d = p - Feet; d.y = 0; if (d.sqrMagnitude < 0.0004f) return; var fp = Me.firstPersonController; Me.transform.rotation = Quaternion.LookRotation(d); try { fp.mouseLook.Init(Me.transform, Me.head); } catch { } }
        static readonly HashSet<Collider> opened = new HashSet<Collider>(); static float nextDoors;
        static void Doors()
        {
            if (Time.time < nextDoors) return; nextDoors = Time.time + 0.2f; var cc = Me.characterController;
            foreach (var c in Physics.OverlapSphere(Feet + Vector3.up, 1.6f, Mask, QueryTriggerInteraction.Ignore)) if (!opened.Contains(c) && c.name != "Wooden Plank Item" && Passable(c) && !(Nun && c.transform.IsChildOf(Nun))) { Physics.IgnoreCollision(cc, c); opened.Add(c); }
        }
        static bool Danger(out float d) { d = Nun ? Vector3.Distance(Nun.position, Feet) : 99; if (d < met) met = d; return d < 4.5f || d < 13f && !Physics.Linecast(Nun.position + Vector3.up * 1.6f, Feet + Vector3.up * 0.9f, Mask, QueryTriggerInteraction.Ignore); }
        static bool Free => Me && Me.firstPersonController.canMove && !Sync.Down.Active && !Sync.LivesSync.Ended;
        static bool arrived;
        IEnumerator Go(Spot to, bool fleeing)
        {
            arrived = false; var way = new List<Spot>(); for (var s = to; s != null && way.Count < 5000; s = s.from) way.Add(s); way.Reverse(); int i = 0; float stuck = 0, bestD = 99; int tries = 0; float check = 0;
            var fp = Me.firstPersonController;
            while (i < way.Count && On)
            {
                if (!Free) { Forward = 0; yield return new WaitForFixedUpdate(); if (Sync.Down.Active || Sync.LivesSync.Ended || !Me) yield break; stuck = 0; continue; }
                Doors(); var feet = Feet;
                bool thin = Flat(feet - Wire) < 3.2f && feet.y > 6.8f && feet.y < 9f;
                if (!thin) for (int j = Mathf.Min(way.Count - 1, i + 6); j > i; j--) if (Flat(way[j].at - feet) < 0.24f && Mathf.Abs(way[j].at.y - feet.y) < 0.7f) { i = j; break; }
                var w = way[i]; float d = Flat(w.at - feet); if (d > 2.5f || w.at.y - feet.y > 2.2f && Me.characterController.isGrounded) { Forward = 0; yield break; }
                if (d < 0.14f && Mathf.Abs(w.at.y - feet.y) < 0.6f) { i++; bestD = 99; stuck = 0; continue; }
                bool low = w.low || i + 1 < way.Count && way[i + 1].low || i > 0 && way[i - 1].low && Blocks(feet + Vector3.up * 1.4f, R);
                if (low != fp.IsCrouching && !fp.middleOfCrouch) { if (low) fp.Crouch(); else fp.Stand(); }
                if (w.at.y - feet.y > 0.36f && Me.characterController.isGrounded && d < 0.75f) fp.jumpInput = true;
                if (thin && Trace) Diary.Add($"{Time.time - began:0.0} on {feet:F2} -> {w.at:F2} g={Me.characterController.isGrounded}"); Face(w.at); Forward = Mathf.Clamp(d * 5f, 0.35f, thin ? 0.6f : 1f); Sprint = !thin && (fleeing || hurry && (!Nun || Vector3.Distance(Nun.position, feet) > 22f));
                yield return new WaitForFixedUpdate();
                if (d < bestD - 0.02f) { bestD = d; stuck = 0; } else stuck += Time.fixedDeltaTime;
                if (stuck > 1.2f) { stuck = 0; bestD = 99; tries++; Nudges++; Note($"nudged {feet:F2} -> {w.at:F2}{(w.low ? " low" : "")}"); if (tries > 6) { Note($"stuck at {feet:F1} -> {w.at:F1}"); Forward = 0; yield break; } var cc = Me.characterController; cc.enabled = false; Me.transform.position += w.at - feet + Vector3.up * 0.05f; cc.enabled = true; }
                if (!fleeing && !thin && Time.time > check) { check = Time.time + 0.3f; if (Danger(out _)) { Forward = 0; yield break; } }
            }
            Forward = 0; arrived = i >= way.Count;
        }
        static Vector3 Flat3(Vector3 v) { v.y = 0; return v.normalized; }
        static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z); static bool hurry = true;

        static bool Safe(Vector3 p) => !UnityEngine.AI.NavMesh.SamplePosition(p, out var h, 1.2f, 1) || Mathf.Abs(h.position.y - p.y) > 0.9f;
        IEnumerator Flee()
        {
            Scares++; Doing = "running from her"; var all = Flood(); var nun = Nun.position; Spot far = null; float bs = float.MinValue; int i = 0;
            foreach (var s in all)
            {
                if (s.cost > 60 || i++ % (s.low ? 6 : 40) != 0) continue; bool safe = s.low && Safe(s.at); if (s.low && !safe) continue;
                float v = Vector3.Distance(s.at, nun) - s.cost * 0.35f + (Physics.Linecast(nun + Vector3.up * 1.6f, s.at + Vector3.up * 0.5f, Mask) ? 8 : 0) + (safe ? 14 : 0); if (v > bs) { bs = v; far = s; }
            }
            if (far == null) { yield return new WaitForSeconds(0.5f); yield break; }
            yield return Go(far, true);
            if (arrived && far.low) { Doing = "hiding in a vent"; for (float t = 0; t < 30f && Free && Nun && Vector3.Distance(Nun.position, Feet) < 15f; t += 0.5f) yield return new WaitForSeconds(0.5f); }
        }

        static readonly Dictionary<string, string> Needed = new Dictionary<string, string>
        {
            ["coffin"] = "Barbed Wire Puzzle|Bolt Lock|Candle_Holder|Rope puzzle$|Padlock|Mary_Statue_Body|/Coffin$|END Lid",
            ["all"] = "Barbed Wire Puzzle|Bolt Lock|Nail Puzzle|Vent Cover Puzzle/Screw|Candle_Holder|Rope puzzle$|Padlock|Sink Scenario|keyhole|Wire Puzzle|Mary_Statue_Body|/Coffin$|END Lid",
            ["heaven"] = "Barbed Wire Puzzle|Bolt Lock|Nail Puzzle|Vent Cover Puzzle/Screw|Padlock|Sink Scenario|keyhole|Wire Puzzle|Vcr Puzzle|Float Cross|Nun cage Puzzle/Nun$|Clown Doll",
        };
        static readonly Dictionary<StateInteractable, float> later = new Dictionary<StateInteractable, float>();
        static ItemInteractable Held { get { ItemInteractable h = null; MessagesGranny.ItemPlayerIsHoldingCallbackEvent?.Invoke(i => h = i); return h; } }
        static bool SameItem(ItemInteractable i, string n) => i && (i.name == n || n == "Lighter Item" && i.name.StartsWith(n));
        static float Worth(string path) => path.Contains("Bolt Lock") ? 25 : path.Contains("Mary_Statue") || path.Contains("Coffin") || path.Contains("END Lid") || path.Contains("Float") || path.Contains("Clown") || path.Contains("Nun cage") ? -200 : 0;

        static Spot Stand(List<Spot> reach, StateInteractable s, string p) => p.Contains("Barbed") ? Near(reach, s.CenterPt, 2.4f, null) : Near(reach, s.CenterPt, 1.8f, s.transform);

        IEnumerator Play()
        {
            var want = new Regex(Needed[Goal]); var all = Resources.FindObjectsOfTypeAll<StateInteractable>().Where(s => s.gameObject.scene.IsValid() && !Plugin.Path_(s.transform).StartsWith("Alternate") && want.IsMatch(Plugin.Path_(s.transform))).Select(s => (s, p: Plugin.Path_(s.transform).Replace("Scripted Main Game OFF/", ""))).ToList(); int idle = 0;
            while (On && !Sync.LivesSync.Ended)
            {
                if (!Me) break;
                if (Sync.Down.Active) { Doing = "down"; if (!wasDown) { wasDown = true; Caught++; Note("caught: down"); } yield return new WaitForSeconds(0.5f); continue; }
                wasDown = false; var lid = all.FirstOrDefault(x => x.s && x.p.EndsWith("END Lid Scenario") && x.s.gameObject.activeInHierarchy && x.s.stateIndexCurrent == 0 && Vector3.Distance(x.s.transform.position, Feet) < 4f); if (lid.s) { yield return new WaitForSeconds(1.5f); lid.s.Interact(); Steps++; Note("closed the lid"); yield return new WaitForSeconds(20f); continue; }
                if (!Free) { yield return new WaitForSeconds(0.25f); continue; }
                if (Danger(out _)) { yield return Flee(); continue; }
                var reach = Flood();
                var fallen = Sync.PlayerSync.Puppets.Values.FirstOrDefault(q => q && (q.Flags & Sync.PlayerFlags.Down) != 0 && !(Nun && Vector3.Distance(Nun.position, q.transform.position) < 9f)); var by = fallen ? Near(reach, fallen.transform.position, 1.1f, null) : null;
                if (by != null && by.cost < 110)
                {
                    Doing = "going to help"; hurry = true; yield return Go(by, false); if (!arrived || !fallen) continue;
                    Doing = "helping"; Sync.Down.TestHold = true; for (float t = 0; t < 12f && On && fallen && (fallen.Flags & Sync.PlayerFlags.Down) != 0 && !Danger(out _); t += 0.2f) { Face(fallen.transform.position); yield return new WaitForSeconds(0.2f); }
                    Sync.Down.TestHold = false; Note(fallen && (fallen.Flags & Sync.PlayerFlags.Down) == 0 ? "helped a friend up" : "could not help"); continue;
                } var held = Held; float best = float.MaxValue; StateInteractable pick = null; Spot spot = null; ItemInteractable fetch = null; string pickPath = "";
                foreach (var (s, p) in all)
                {
                    if (!s || !s.gameObject.activeInHierarchy || s.IsBusy || later.TryGetValue(s, out var t) && Time.time < t) continue;
                    int now = s.stateIndexCurrent; if (s.states == null || now < 0 || now >= s.states.Length) continue; var st = s.states[now];
                    if (p.EndsWith("Bolt Lock") || p.EndsWith("Bolt Lock (1)")) { if (now != 0) continue; }
                    else if (!st.ItemRequired && st.NextState < 0) continue;
                    if (finished.Contains(s)) continue; if (p.EndsWith("Rope puzzle") && now == 2) { finished.Add(s); continue; }
                    if (p.Contains("Clown Doll") && now != 1 || p.Contains("Screw") && now != 0) continue;
                    var need = st.ItemRequired ? st.ItemRequired.name : null; ItemInteractable it = null; float cost = Worth(p); Spot target;
                    if (need != null && !SameItem(held, need))
                    {
                        it = Resources.FindObjectsOfTypeAll<ItemInteractable>().Where(i => i.gameObject.scene.IsValid() && i.gameObject.activeInHierarchy && !i.CantPickUp && SameItem(i, need)).Select(i => (i, n: Near(reach, i.transform.position, 1.5f, null, i.name.StartsWith("Mary") ? 3.2f : 2.5f))).Where(x => x.n != null).OrderBy(x => x.n.cost).Select(x => x.i).FirstOrDefault();
                        if (!it) continue; target = Near(reach, it.transform.position, 1.5f, null, it.name.StartsWith("Mary") ? 3.2f : 2.5f); cost += target.cost + Vector3.Distance(it.transform.position, s.CenterPt); if (held && Time.time < keep) cost += 120;
                        if (Stand(reach, s, p) == null) continue;
                    }
                    else { target = Stand(reach, s, p); if (target == null) continue; cost += target.cost; if (need != null) cost -= 150; }
                    if (Sync.PlayerSync.Puppets.Values.Any(q => q && Vector3.Distance(q.transform.position, target.at) < 4f)) cost += 60;
                    if (cost < best) { best = cost; pick = s; spot = target; fetch = it; pickPath = p; }
                }
                if (!pick) { Doing = "nothing to do"; if (++idle % 6 == 0) { spots.Clear(); plank = null; } if (idle == 7) Note($"nothing I can do from {Feet:F1}: {reach.Count} spots"); hurry = false; yield return new WaitForSeconds(1.5f); hurry = true; continue; }
                idle = 0; Doing = fetch ? $"fetching {fetch.name} for {pickPath}" : pickPath; yield return Go(spot, false);
                if (!arrived) { if (!Danger(out _) && Free) later[pick] = Time.time + 20f; continue; }
                if (fetch)
                {
                    if (!fetch.gameObject.activeInHierarchy) continue;
                    if (Held) { var iv = Me.inventory; iv.EquippedItem.transform.position = iv.itemDropPt.position; iv.EquippedItem.Throw(Vector3.zero); iv.ClearEquippedItem(); yield return new WaitForSeconds(0.3f); }
                    Face(fetch.transform.position); fetch.Interact(); yield return new WaitForSeconds(0.9f); if (Held == fetch) keep = Time.time + 45f; Note(Held == fetch ? "took " + fetch.name : $"could not take {fetch.name}"); if (Held != fetch) later[pick] = Time.time + 8f; continue;
                }
                int before = pick.stateIndexCurrent; Face(pick.CenterPt); if (Me.inventory.isBusy) { yield return new WaitForSeconds(0.4f); if (Me.inventory.isBusy) continue; }
                pick.Interact(); Steps++; yield return new WaitForSeconds(0.3f); yield return Special(pick, pickPath);
                for (float t = 0; t < 14f && !Sync.LivesSync.Ended && !Sync.Down.Active && (!Me.firstPersonController.canMove || pick && pick.IsBusy); t += 0.2f) { press = t > 2f && Mathf.Repeat(t, 1f) < 0.3f; yield return new WaitForSeconds(0.2f); }
                press = false;
                yield return new WaitForSeconds(0.3f); bool ok = !pick || pick.stateIndexCurrent != before || !pick.gameObject.activeInHierarchy; Note($"{pickPath}: {before} -> {(pick ? pick.stateIndexCurrent : -1)}"); later[pick] = Time.time + (ok ? 2f : 12f); if (pickPath.Contains("Mary")) { yield return new WaitForSeconds(6f); spots.Clear(); plank = null; }
            }
            Forward = 0; Doing = Sync.LivesSync.Ended ? "the end" : "stopped"; Note(Doing);
        }
        public static bool Trace; static bool wasDown; static float keep; static readonly HashSet<StateInteractable> finished = new HashSet<StateInteractable>();
        static float wish = 1, smooth = 0.02f; void Update() { if (!On) return; smooth = Mathf.Lerp(smooth, Mathf.Min(Time.unscaledDeltaTime, 0.2f), 0.1f); if (Time.timeScale > 0) Time.timeScale = Mathf.Clamp(0.033f / smooth, 1f, wish); }

        IEnumerator Special(StateInteractable s, string p)
        {
            if (p.Contains("Padlock")) { yield return new WaitForSeconds(1.2f); var l = s.GetComponentInChildren<CombinationLock>() ?? s.GetComponentInParent<CombinationLock>(); if (l) l.solvedEvent.Invoke(); }
            else if (p.Contains("keyhole"))
            {
                yield return new WaitForSeconds(2.2f); var pk = s.GetComponentInChildren<PickLock>() ?? s.GetComponentInParent<PickLock>();
                for (float t = 0; pk && t < 8f && s.stateIndexCurrent != 2; t += Time.deltaTime) { pk.lockpick.localEulerAngles = new Vector3(pk.lockpick.localEulerAngles.x, pk.lockpick.localEulerAngles.y, pk.solveAngle); Sync.HandFixes.TestMove = 1; yield return null; }
                Sync.HandFixes.TestMove = 0;
            }
        }

        public static string Begin(string goal, float speed)
        {
            var b = Plugin.Instance.GetComponent<Bot>() ?? Plugin.Instance.gameObject.AddComponent<Bot>(); b.StopAllCoroutines(); Goal = Needed.ContainsKey(goal) ? goal : "coffin"; Forward = 0; Steps = Nudges = Caught = Scares = 0; began = Time.time; met = 99; Diary.Clear(); later.Clear(); finished.Clear(); spots.Clear(); plank = null; opened.Clear(); wasDown = false;
            Time.timeScale = speed; frames = Time.frameCount; realAt = Time.realtimeSinceStartup; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; wish = speed;
            foreach (var c in Camera.allCameras) if (!masks.ContainsKey(c)) { masks[c] = c.cullingMask; c.cullingMask = 0; if (!c.targetTexture) c.targetTexture = new RenderTexture(64, 36, 16); } if (!black) { black = new GameObject("NunMP Black").AddComponent<Camera>(); black.cullingMask = 0; black.clearFlags = CameraClearFlags.SolidColor; black.backgroundColor = Color.black; black.depth = 100; } On = true; b.StartCoroutine(b.Play()); return $"playing for the {Goal} at {speed}x";
        }
        public static string Walls(string[] at)
        {
            var v = at.Select(float.Parse).ToArray(); var a = Flood(); if (v.Length == 4) a = a.Where(s => Vector3.Distance(s.at, new Vector3(v[0], v[1], v[2])) < v[3]).ToList();
            return $"{a.Count} spots; stopped by:\n" + string.Join("\n", a.SelectMany(s => Enumerable.Range(0, 4).Select(i => (s, i, e: s.to[i])).Where(x => x.e != null && x.e.to == null)).GroupBy(x => x.e.wall ? Plugin.Path_(x.e.wall.transform) : x.e.hopeless ? "no floor or too high" : "wire").OrderByDescending(g => g.Count()).Take(40).Select(g => { var x = g.OrderBy(y => v.Length < 3 ? 0 : Vector3.Distance(y.s.at, new Vector3(v[0], v[1], v[2]))).First(); return $"{g.Count()} {g.Key} from {x.s.at:F2} to {Dirs[x.i]:F0}"; }));
        }
        static Camera black;
        static readonly Dictionary<Camera, int> masks = new Dictionary<Camera, int>(); static int frames; static float realAt;
        public static string End() { foreach (var m in masks) if (m.Key) { m.Key.cullingMask = m.Value; m.Key.targetTexture = null; } masks.Clear(); if (black) Destroy(black.gameObject); On = false; Forward = 0; Time.timeScale = 1; return "stopped"; }
        public static string Reach() { var sw = System.Diagnostics.Stopwatch.StartNew(); var a = Flood(); return $"{a.Count} spots in {sw.ElapsedMilliseconds} ms, x {a.Min(s => s.at.x):0}..{a.Max(s => s.at.x):0} y {a.Min(s => s.at.y):0}..{a.Max(s => s.at.y):0} z {a.Min(s => s.at.z):0}..{a.Max(s => s.at.z):0}\n" + string.Join("\n", Resources.FindObjectsOfTypeAll<Interactable>().Where(i => i.gameObject.scene.IsValid() && i.gameObject.activeInHierarchy && (i is ItemInteractable || i is StateInteractable) && Near(a, i.CenterPt, 1.7f, i is StateInteractable ? i.transform : null) != null).Select(i => Plugin.Path_(i.transform).Replace("Scripted Main Game OFF/", "")).OrderBy(x => x)); }
    }
}
