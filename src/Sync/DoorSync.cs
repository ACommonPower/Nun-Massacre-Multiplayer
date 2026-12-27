using System.Collections.Generic;
using System.Linq;
using GrannyClone;
using UnityEngine;

namespace NunMP.Sync
{
    public class DoorSync : MonoBehaviour
    {
        class Owned { public float until, lastMove; public Vector3 p; public Quaternion r; }
        class Follow { public Vector3 p; public Quaternion r; public float until; public bool free; }
        static readonly Dictionary<MoveInteractable, Owned> mine = new Dictionary<MoveInteractable, Owned>();
        static readonly Dictionary<MoveInteractable, Follow> theirs = new Dictionary<MoveInteractable, Follow>();
        float next, nextScan;
        static MoveInteractable[] all;
        static readonly Dictionary<MoveInteractable, (Quaternion r, Vector3 p)> seen = new Dictionary<MoveInteractable, (Quaternion, Vector3)>();

        void DetectPushes()
        {
            if (Time.time < nextScan) return;
            nextScan = Time.time + 0.1f;
            if (all == null) { all = FindObjectsOfType<MoveInteractable>(); seen.Clear(); foreach (var m in all) if (m) seen[m] = (m.transform.rotation, m.transform.position); }
            var me = PlayerSync.Local ? PlayerSync.Local.transform.position : Vector3.one * 1e6f;
            bool driveNun = NunSync.Killer && (NunMode.IAmNun || (Net.Session.IsHost && !NunMode.Active));
            var nun = driveNun ? NunSync.Killer.transform.position : Vector3.one * 1e6f;
            foreach (var m in all)
            {
                if (!m) continue;
                var r = m.transform.rotation; var old = seen[m];
                if (Quaternion.Angle(r, old.r) < 0.5f && (m.transform.position - old.p).sqrMagnitude < 0.0004f) continue;
                seen[m] = (r, m.transform.position);
                if (theirs.ContainsKey(m) || mine.ContainsKey(m)) continue;
                var p = m.transform.position;
                if ((p - me).sqrMagnitude < 16f || (p - nun).sqrMagnitude < 16f) LocalDrag(m);
            }
        }

        public static string Describe(MoveInteractable m) => !m ? "" : mine.ContainsKey(m) ? "sync=mine" : theirs.ContainsKey(m) ? "sync=following" : "sync=free";

        public static void LocalDrag(MoveInteractable m)
        {
            if (!mine.ContainsKey(m)) mine[m] = new Owned();
            mine[m].until = Time.time + 3f;
            if (theirs.TryGetValue(m, out var f)) { theirs.Remove(m); Release(m, f.free); }
        }

        public static void Remote(MoveInteractable m, Vector3 p, Quaternion r)
        {
            if (mine.TryGetValue(m, out var o))
            {
                if (m.ismoving || Time.time - o.lastMove < 0.4f) return;
                mine.Remove(m);
            }
            if (!theirs.TryGetValue(m, out var f))
            {
                var rb = m.GetComponent<Rigidbody>();
                theirs[m] = f = new Follow { free = rb && !rb.isKinematic }; touched.Add(m);
                if (rb) rb.isKinematic = true;
            }
            f.p = p; f.r = r; f.until = Time.time + 1.5f;
        }

        static readonly HashSet<MoveInteractable> touched = new HashSet<MoveInteractable>();
        static void Release(MoveInteractable m, bool loose)
        {
            var rb = m ? m.GetComponent<Rigidbody>() : null; if (!rb) return;
            bool free = (loose || m.CanMove) && !Safety.Lost(m); rb.isKinematic = !free; rb.useGravity = free;
        }

        static float nextThaw; public static int Thawed;
        static void Thaw()
        {
            if (Time.time < nextThaw) return; nextThaw = Time.time + 1f;
            foreach (var m in touched)
            {
                if (!m || !m.CanMove || m.moveLimit || theirs.ContainsKey(m) || Safety.Lost(m)) continue;
                var rb = m.GetComponent<Rigidbody>(); if (rb && rb.isKinematic) { Release(m, true); Thawed++; }
            }
        }

        static (Quaternion r, Vector3 p)[] first = new (Quaternion, Vector3)[0]; static int turn; static float nextRest;
        public static int Mended;
        public static void Begin() { first = WorldSync.Doors.Select(d => (d.transform.rotation, d.transform.position)).ToArray(); turn = 0; }
        static void Rest()
        {
            if (Time.time < nextRest || first.Length == 0) return; nextRest = Time.time + 0.25f;
            var l = new List<int>();
            if (!Net.Session.IsHost)
            {
                for (int k = 0; k < 40 && l.Count < 12; k++)
                {
                    int i = turn = (turn + 1) % first.Length; var m = WorldSync.Doors[i]; if (!m || theirs.ContainsKey(m) || mine.ContainsKey(m) || told.TryGetValue(i, out var t) && Time.time - t < 8f) continue;
                    if (Quaternion.Angle(m.transform.rotation, first[i].r) > 2f || (m.transform.position - first[i].p).sqrMagnitude > 4e-4f) l.Add(i);
                }
                if (l.Count > 0) Say(l, true); return;
            }
            for (int k = 0; k < first.Length && l.Count < 6; k++)
            {
                int i = turn = (turn + 1) % first.Length; var m = WorldSync.Doors[i]; if (!m || theirs.ContainsKey(m) || mine.TryGetValue(m, out var o) && (m.ismoving || Time.time - o.lastMove < 0.6f)) continue;
                if (Quaternion.Angle(m.transform.rotation, first[i].r) > 1f || (m.transform.position - first[i].p).sqrMagnitude > 1e-4f || moved.Contains(i)) { moved.Add(i); l.Add(i); }
            }
            if (l.Count == 0) return;
            Say(l, true);
        }
        static readonly Dictionary<int, float> told = new Dictionary<int, float>();
        static readonly HashSet<int> moved = new HashSet<int>();
        static readonly Dictionary<int, float> newest = new Dictionary<int, float>();
        static void Say(List<int> l, bool rest) => Net.Session.Broadcast(Net.Msg.Door, w =>
        {
            w.Write(rest); w.Write(Time.unscaledTime); w.Write((byte)l.Count);
            foreach (int i in l) { var t = WorldSync.Doors[i].transform; var p = t.position; var q = t.rotation; w.Write((ushort)i); w.Write(p.x); w.Write(p.y); w.Write(p.z); w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w); }
        }, false);
        public static void Init() => Net.Session.On(Net.Msg.Door, (slot, r) =>
        {
            if (!GameFlow.InGame || !WorldSync.Built) return;
            bool rest = r.ReadBoolean(); float sent = r.ReadSingle(); if (rest && slot != Net.Session.HostSlot && !Net.Session.IsHost) return;
            for (int n = r.ReadByte(); n > 0; n--)
            {
                int i = r.ReadUInt16(); var p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); var q = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                if (i >= WorldSync.Doors.Length || !WorldSync.Doors[i]) continue; var m = WorldSync.Doors[i]; int key = i << 8 | slot;
                if (newest.TryGetValue(key, out var t) && sent < t && t - sent < 5f) continue; newest[key] = sent;
                moved.Add(i); if (!rest) { Remote(m, p, q); continue; }
                if (Net.Session.IsHost) continue; told[i] = Time.time;
                if (theirs.ContainsKey(m) || mine.TryGetValue(m, out var o) && (m.ismoving || Time.time - o.lastMove < 1.2f)) continue;
                if (Quaternion.Angle(m.transform.rotation, q) < 2f && (m.transform.position - p).sqrMagnitude < 4e-4f) continue;
                Mended++; mine.Remove(m); Remote(m, p, q); if (theirs.TryGetValue(m, out var f)) f.until = Time.time + 0.7f;
            }
        });

        void Update()
        {
            if (!GameFlow.InGame) { mine.Clear(); theirs.Clear(); touched.Clear(); moved.Clear(); newest.Clear(); told.Clear(); all = null; return; }
            DetectPushes();
            foreach (var kv in theirs.ToList())
            {
                if (!kv.Key) { theirs.Remove(kv.Key); continue; }
                var t = kv.Key.transform; var body = kv.Key.GetComponent<Rigidbody>(); if (body && !body.isKinematic) { kv.Value.free = true; body.isKinematic = true; }
                t.position = Vector3.Lerp(t.position, kv.Value.p, 15f * Time.deltaTime);
                t.rotation = Quaternion.Slerp(t.rotation, kv.Value.r, 15f * Time.deltaTime);
                if (Time.time > kv.Value.until) { theirs.Remove(kv.Key); Release(kv.Key, kv.Value.free); }
            }
            Rest(); Thaw();
            if (Time.time < next) return;
            next = Time.time + 0.1f;
            foreach (var kv in mine.ToList())
            {
                var m = kv.Key; var o = kv.Value;
                if (!m || Time.time > o.until) { mine.Remove(m); continue; }
                var t = m.transform;
                if (m.ismoving) o.until = Time.time + 1.5f;
                if ((t.position - o.p).sqrMagnitude < 1e-6f && Quaternion.Angle(t.rotation, o.r) < 0.2f) continue;
                o.p = t.position; o.r = t.rotation; o.lastMove = Time.time; o.until = Mathf.Max(o.until, Time.time + 1f);
                int at = System.Array.IndexOf(WorldSync.Doors, m); if (at < 0) continue;
                Say(new List<int> { at }, false);
            }
        }
    }
}
