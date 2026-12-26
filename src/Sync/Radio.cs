using System.Collections.Generic;
using System.Linq;
using GrannyClone;
using NunMP.Net;
using UnityEngine;

namespace NunMP.Sync
{
    public static class Radio
    {
        public const byte TakenEv = 50, BackEv = 51;
        public static bool HasRadio => MyIndex >= 0;
        public static int MyIndex = -1;
        public static KeyCode Key = KeyCode.B;
        static readonly List<GameObject> radios = new List<GameObject>();

        public static void Init()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, _) => { MyIndex = -1; radios.Clear(); };
            Session.On(Msg.Event, (slot, r) =>
            {
                if (!GameFlow.InGame) return;
                var ev = r.ReadByte();
                if (ev != TakenEv && ev != BackEv) return;
                int i = r.ReadByte();
                if (ev == BackEv) { PutBack(i, new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), false); return; }
                if (i == MyIndex && slot < Session.MySlot) { MyIndex = -1; UI.Hud.Feed("Someone else grabbed it first"); }
                if (i != MyIndex) Hide(i);
            });
        }

        static void Hide(int i) { if (i < radios.Count && radios[i]) radios[i].SetActive(false); }

        public static void Spawn()
        {
            int n = WorldSync.Survivors;
            var tpl = Resources.FindObjectsOfTypeAll<ItemInteractable>().FirstOrDefault(i => i.name == "Radar Item" && i.gameObject.scene.IsValid());
            var lighter = WorldSync.MainLighter();
            if (n <= 0 || !tpl || !lighter) { Plugin.Log.LogWarning($"radios: n={n} model={(bool)tpl} lighter={(bool)lighter}"); return; }
            var ldrawer = WorldSync.DrawerOf(lighter); var beside = ldrawer ? null : WorldSync.Beside(lighter.transform, WorldSync.Survivors * 2).Skip(WorldSync.Survivors - 1).ToList();
            var drawer = ldrawer && ldrawer.parent ? ldrawer.parent.Cast<Transform>()
                .Where(t => t != ldrawer && t.GetComponent<CabinetsInteractable>() && t.GetComponent<Collider>() && t.position.y < ldrawer.position.y)
                .OrderBy(t => ldrawer.position.y - t.position.y).FirstOrDefault() : null;
            if (!drawer) drawer = ldrawer;
            var dcol = drawer ? drawer.GetComponent<Collider>() : null;
            var floor = dcol ? dcol.bounds.min.y + 0.03f : lighter.transform.position.y;
            var start = new Vector3(lighter.transform.position.x, floor, lighter.transform.position.z);
            for (int i = 0; i < n; i++)
            {
                var go = Object.Instantiate(tpl.gameObject, drawer ? drawer : lighter.transform.parent);
                go.name = "NunMP Radio " + i;
                foreach (var c in go.GetComponents<Component>())
                    if (!(c is Transform || c is MeshFilter || c is MeshRenderer || c is Collider)) Object.DestroyImmediate(c);
                foreach (Transform ch in go.transform) Object.Destroy(ch.gameObject);
                go.SetActive(true);
                var r = go.GetComponent<Renderer>();
                if (r) { float big = Mathf.Max(r.bounds.size.x, r.bounds.size.y, r.bounds.size.z); if (big > 0.22f) go.transform.localScale *= 0.22f / big; }
                go.transform.rotation = (drawer ? drawer.rotation : Quaternion.identity) * Quaternion.Euler(0, 90, 0);
                var p = drawer ? WorldSync.DrawerSpot(drawer, start, i, 0.22f) : beside[i];
                go.transform.position = p + Vector3.up * (r ? r.bounds.extents.y : 0.03f);
                var rp = go.AddComponent<RadioPickup>(); rp.Index = i; rp.InteractionString = "WALKIE-TALKIE";
                radios.Add(go);
            }
            Plugin.Log.LogInfo($"spawned {radios.Count} radio(s) {(drawer ? "in " + drawer.name : "beside the lighters")}");
        }

        public static void Take(int i)
        {
            if (HasRadio || NunMode.IAmNun) return;
            MyIndex = i; Hide(i);
            Session.Broadcast(Msg.Event, w => { w.Write(TakenEv); w.Write((byte)i); }, true);
            Plugin.Log.LogInfo("picked up a radio");
        }

        public static void Lose() => MyIndex = -1;

        public static void PutBack(int i, Vector3 p, bool tell)
        {
            if (tell) Session.Broadcast(Msg.Event, w => { w.Write(BackEv); w.Write((byte)i); w.Write(p.x); w.Write(p.y); w.Write(p.z); }, true);
            if (i < 0 || i >= radios.Count || !radios[i] || i == MyIndex) return;
            var t = radios[i].transform;
            t.SetParent(null, true); t.position = p + Vector3.down * 0.2f;
            radios[i].SetActive(true);
            Plugin.Log.LogInfo($"radio {i} dropped at {p}");
        }

        public static string Debug => $"hasRadio={HasRadio} radios={string.Join(",", radios.Select(r => r && r.activeSelf ? "1" : "0"))}";
    }

    public class RadioPickup : Interactable
    {
        public int Index;
        public override void Interact() => Radio.Take(Index);
    }
}
