using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NunMP.Net;
using UnityEngine;

namespace NunMP.Sync
{
    public static class Events
    {
        struct Rec { public byte slot; public int seq; public byte[] d; public float t; public string key; }
        static readonly List<Rec> log = new List<Rec>();
        static readonly Queue<Rec> waiting = new Queue<Rec>();
        static readonly List<Rec> past = new List<Rec>();
        public static bool Late;
        public static bool CatchingUp;
        static bool ready, running;
        public static int LogCount => log.Count;

        public static void Init()
        {
            Session.On(Msg.Log, (slot, r) =>
            {
                if (Session.IsHost || !Late) return;
                var t = r.ReadSingle(); var seq = r.ReadInt32(); Session.Seen(slot, seq);
                var x = new Rec { slot = slot, seq = seq, t = t, d = r.ReadBytes((int)(r.BaseStream.Length - r.BaseStream.Position)) };
                past.Add(x); Record(slot, seq, x.d);
            });
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, _) => ready = oldWorld = false;
        }

        public static void NewRound(bool late) { log.Clear(); waiting.Clear(); past.Clear(); ready = running = CatchingUp = false; Late = late; oldWorld = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == GameFlow.GameScene; }
        static bool oldWorld;

        public static bool HostOnly(byte ev) =>
            ev == (byte)Ev.Noise || ev == (byte)Ev.BedHide || ev == (byte)Ev.Pulled || ev == (byte)Ev.Alarm || ev == (byte)WEv.KillerEvent || ev == (byte)LEv.LifeLost || ev == (byte)LEv.PoolIs;

        public static void Record(byte slot, int seq, byte[] d)
        {
            if (!Session.GameStarted || d.Length == 0 || Session.Mode == NunMode.Id) return;
            if (d[0] == (byte)LEv.Again) { log.RemoveAll(x => x.key != null && x.key.StartsWith("out")); return; }
            string key;
            try { if (!Key(slot, d, out key)) return; } catch (EndOfStreamException) { return; }
            if (key != null) log.RemoveAll(x => x.key == key);
            if (d[0] == (byte)NEv.TrapGone) return;
            log.Add(new Rec { slot = slot, seq = seq, d = d, t = Time.time, key = key });
        }

        static bool Key(byte slot, byte[] d, out string key)
        {
            var r = new BinaryReader(new MemoryStream(d));
            var ev = r.ReadByte();
            key = null;
            switch (ev)
            {
                case (byte)WEv.FsmEvent: case (byte)WEv.StateChange: case (byte)WEv.Glass: case (byte)Ev.FlipBed: case Hands.LeaveEv: return true;
                case (byte)WEv.Light: case (byte)WEv.Cabinet: key = ev + r.ReadString(); return true;
                case (byte)WEv.ItemTaken: case (byte)WEv.ItemThrown: case Items.DropEv: key = "item" + r.ReadString(); return true;
                case (byte)NEv.Trap: case (byte)NEv.TrapGone: key = "trap" + r.ReadInt32(); return true;
                case (byte)NEv.Gas: key = "gas"; return true;
                case (byte)LEv.Lives: key = "lives"; return true;
                case (byte)LEv.Out: key = "out" + slot; return true;
                default: return false;
            }
        }

        public static string List => string.Join("\n", log.OrderBy(x => x.slot).ThenBy(x => x.seq).Select(x => $"slot {x.slot} #{x.seq} ev {x.d[0]} {x.key}"));
        public static void Forget(byte slot) => log.RemoveAll(x => x.key == "out" + slot);

        public static void SendLogTo(Peer p)
        {
            foreach (var x in log) Session.SendLog(p, x.slot, w => { w.Write(x.t); w.Write(x.seq); w.Write(x.d); });
            Plugin.Log.LogInfo($"sent {log.Count} past events to {p.Name}");
        }

        public static void Incoming(byte slot, int seq, byte[] d)
        {
            Record(slot, seq, d);
            if (!Session.GameStarted) return;
            if (!ready) { waiting.Enqueue(new Rec { slot = slot, d = d }); return; }
            if (!Busy.Hold(slot, d)) Session.DispatchEvent(slot, d);
        }

        public static void Tick()
        {
            if (ready || running || oldWorld || !GameFlow.InGame || !WorldSync.Built) return;
            if (Late && past.Count > 0) { running = true; Plugin.Instance.StartCoroutine(CatchUp()); }
            else Open();
        }

        static void Open()
        {
            ready = true; running = CatchingUp = false;
            while (waiting.Count > 0) { var x = waiting.Dequeue(); Session.DispatchEvent(x.slot, x.d); }
        }

        static IEnumerator CatchUp()
        {
            CatchingUp = true;
            Plugin.Log.LogInfo($"catching up: {past.Count} events");
            var vol = AudioListener.volume;
            float started = Time.unscaledTime;
            var last = new Dictionary<string, (float orig, float applied)>();
            try
            {
                AudioListener.volume = 0;
                for (float t = 0; t < 1.5f; t += Time.unscaledDeltaTime) { Hold(true); yield return null; }
                foreach (var x in past)
                {
                    if (!GameFlow.InGame) yield break;
                    if (x.d[0] == (byte)WEv.FsmEvent || x.d[0] == (byte)WEv.StateChange || x.d[0] == Hands.LeaveEv)
                    {
                        var r = new BinaryReader(new MemoryStream(x.d)); r.ReadByte();
                        var id = r.ReadString();
                        id = id.Substring(id.IndexOf(':') + 1);
                        if (last.TryGetValue(id, out var l))
                        {
                            float cap = Time.unscaledTime - started > 40f ? 0.3f : 3f;
                            float due = l.applied + Mathf.Min(x.t - l.orig, cap);
                            while (Time.time < due && GameFlow.InGame) { Hold(true); yield return null; }
                        }
                        last[id] = (x.t, Time.time);
                    }
                    Session.DispatchEvent(x.slot, x.d);
                }
                for (float end = Time.time + 3f; Time.time < end;) { Hold(true); yield return null; }
            }
            finally
            {
                Hold(false);
                AudioListener.volume = vol;
                past.Clear();
                Plugin.Log.LogInfo($"caught up in {Time.unscaledTime - started:0.0}s");
                if (GameFlow.InGame) Open(); else running = CatchingUp = false;
            }
        }

        static void Hold(bool on)
        {
            Time.timeScale = on ? 6f : 1f;
            var me = PlayerSync.Local;
            if (me && me.firstPersonController && !LivesSync.Spectating) me.firstPersonController.canMove = !on;
        }
    }
}
