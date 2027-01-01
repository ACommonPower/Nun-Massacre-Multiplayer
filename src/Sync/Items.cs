using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GrannyClone;
using NunMP.Net;
using UnityEngine;

namespace NunMP.Sync
{
    public static class Items
    {
        public const byte HoldEv = 60, DeniedEv = 61, DropEv = 62, RestEv = 63;

        class Held { public List<string> ids = new List<string>(); public int ammo = -1; public string hand = ""; }
        public static string InHand(byte slot) => held.TryGetValue(slot, out var h) ? h.hand : "";
        public static void Empty(byte slot) { if (held.TryGetValue(slot, out var h)) h.hand = ""; }
        static readonly Dictionary<byte, Held> held = new Dictionary<byte, Held>();
        static readonly Dictionary<string, byte> owner = new Dictionary<string, byte>();
        static string lastSent = "";
        static readonly Dictionary<ItemInteractable, Vector3> sizes = new Dictionary<ItemInteractable, Vector3>();
        static void Measure(UnityEngine.SceneManagement.Scene s)
        {
            sizes.Clear(); if (!Session.Active || s.name != GameFlow.GameScene) return;
            foreach (var it in s.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<ItemInteractable>(true))) sizes[it] = it.InitialScale_Override.x > 0 ? it.InitialScale_Override : it.transform.localScale;
        }
        public static Vector3 Size(ItemInteractable it) => sizes.TryGetValue(it, out var s) && s.sqrMagnitude > 0 ? s : it.InitialScale.sqrMagnitude > 0 ? it.InitialScale : it.transform.localScale;

        [HarmonyLib.HarmonyPatch(typeof(ItemInteractable), "Start")]
        static class Sized { static System.Exception Finalizer(ItemInteractable __instance, System.Exception __exception) { if (GameFlow.InGame) __instance.InitialScale = Size(__instance); return __exception; } }
        static float next, nextFull;

        public static void Init()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, _) => { held.Clear(); owner.Clear(); loose.Clear(); lastSent = ""; Measure(s); };
            Session.PeerLeft += slot => { if (Session.IsHost && GameFlow.InGame) DropFor(slot); else held.Remove(slot); };
            Session.HostChanged += () =>
            {
                nextFull = 0; owner.Clear();
                if (Session.IsHost) foreach (var h in held) foreach (var id in h.Value.ids) owner[id] = h.Key;
            };
            Session.On(Msg.Event, (slot, r) =>
            {
                if (!GameFlow.InGame) return;
                switch (r.ReadByte())
                {
                    case HoldEv:
                        {
                            var h = new Held { ammo = r.ReadInt32(), hand = r.ReadString() };
                            int n = r.ReadByte();
                            for (int i = 0; i < n; i++) h.ids.Add(r.ReadString());
                            held[slot] = h;
                            foreach (var id in owner.Where(kv => kv.Value == slot && !h.ids.Contains(kv.Key)).Select(kv => kv.Key).ToList()) owner.Remove(id);
                            break;
                        }
                    case DeniedEv:
                        {
                            var it = WorldSync.Find<ItemInteractable>(r.ReadString());
                            var who = r.ReadByte();
                            if (who == Session.MySlot && it && Mine(it))
                            {
                                Plugin.Log.LogInfo("someone else grabbed " + it.name + " first");
                                UI.Hud.Feed("Someone else grabbed it first");
                                Plugin.Instance.StartCoroutine(TakeAway(it));
                            }
                            break;
                        }
                    case DropEv: ReadDrop(r); break;
                    case RestEv: ReadRest(slot, r); break;
                }
            });
        }

        static Inventory Inv => PlayerSync.Local ? PlayerSync.Local.inventory : null;
        public static bool Mine(ItemInteractable it) => Inv && Inv.items.Contains(it);

        public static void Tick()
        {
            if (Time.unscaledTime < next || !GameFlow.InGame || !WorldSync.Built || !Inv) return;
            next = Time.unscaledTime + 0.2f; if (Session.IsHost) SayRests(); Fit();
            var ids = Inv.items.Where(i => i && !WorldSync.IsTool(i)).Select(WorldSync.Id).Where(id => id != null).ToList();
            int ammo = Inv.items.Any(i => i is RevolverInteractable) ? RevolverInteractable.Bullets : -1;
            var hand = Inv.EquippedItem && !Inv.isOpen() ? WorldSync.Id(Inv.EquippedItem) ?? "" : "";
            var now = ammo + "|" + hand + "|" + string.Join("|", ids);
            if (now == lastSent && Time.unscaledTime < nextFull) return;
            lastSent = now; nextFull = Time.unscaledTime + 6f;
            Session.Broadcast(Msg.Event, w =>
            {
                w.Write(HoldEv); w.Write(ammo); w.Write(hand);
                w.Write((byte)ids.Count); foreach (var id in ids) w.Write(id);
            }, true);
        }

        static Inventory fitted; static int usual;
        public static int Space => fitted ? fitted.maxItems : 0;
        static void Fit()
        {
            var inv = Inv; if (fitted != inv) { fitted = inv; usual = inv.maxItems; }
            int want = Mathf.Max(usual, Rules.Space); if (inv.maxItems == want) return;
            var pts = inv.itemPts.ToList();
            while (pts.Count < want + 1) { var t = new GameObject("NunMP slot " + pts.Count) { layer = pts[0].gameObject.layer }.transform; t.SetParent(pts[0].parent, false); t.localScale = pts[0].localScale; pts.Add(t); }
            inv.itemPts = pts.ToArray(); inv.maxItems = want; Plugin.Log.LogInfo($"room for {want} items (usually {usual})");
        }

        public static bool Claim(string id, byte slot)
        {
            if (!Session.IsHost) return true;
            var it = WorldSync.Find<ItemInteractable>(id);
            bool taken = it && Mine(it) && slot != Session.MySlot || owner.TryGetValue(id, out var o) && o != slot;
            if (taken)
            {
                Session.Broadcast(Msg.Event, w => { w.Write(DeniedEv); w.Write(id); w.Write(slot); }, true);
                return false;
            }
            owner[id] = slot;
            return true;
        }

        public static bool MayRelease(string id, byte slot)
        {
            if (!Session.IsHost) return true;
            var it = WorldSync.Find<ItemInteractable>(id);
            if (it && Mine(it) && slot != Session.MySlot || owner.TryGetValue(id, out var o) && o != slot) return false;
            owner.Remove(id);
            return true;
        }
        public static void Release(string id) { if (id.Length > 0) owner.Remove(id); }

        static void DropFor(byte slot)
        {
            held.TryGetValue(slot, out var h);
            var ids = (h?.ids ?? new List<string>()).Union(owner.Where(kv => kv.Value == slot).Select(kv => kv.Key)).ToList();
            held.Remove(slot);
            foreach (var id in ids) owner.Remove(id);
            if (ids.Count == 0) return;
            var pos = PlayerSync.LastGood.TryGetValue(slot, out var p) ? p : LivesSystem.instance ? LivesSystem.instance.respawnLocation.position : Vector3.zero;
            Plugin.Log.LogInfo($"slot {slot} is gone: dropping {ids.Count} item(s) at {pos}");
            Drop(ids, pos, h?.ammo ?? -1);
        }

        public static void PutBack(ItemInteractable it, Vector3 p) { var id = WorldSync.Id(it); if (id != null) Drop(new List<string> { id }, p, -1); }

        public static void DropMine()
        {
            var inv = Inv;
            if (!inv) return;
            var mine = inv.items.Where(i => i && !WorldSync.IsTool(i) && WorldSync.Id(i) != null).ToList();
            int ammo = mine.Any(i => i is RevolverInteractable) ? RevolverInteractable.Bullets : -1;
            var ids = mine.Select(WorldSync.Id).ToList();
            foreach (var it in mine) Remove(it);
            if (ids.Count == 0) return;
            Plugin.Log.LogInfo($"out of lives: dropping {ids.Count} item(s)");
            Drop(ids, PlayerSync.MyLastGood, ammo);
        }

        static readonly int Solid = ~LayerMask.GetMask("Player", "UI", "Ignore Raycast", "CameraTrigger", "Agent", "Ragdoll");

        static void Drop(List<string> ids, Vector3 feet, int ammo)
        {
            var c = feet + Vector3.up * 0.4f;
            int n = ids.Count;
            for (int i = 0; i < n; i++)
            {
                var dir = Quaternion.Euler(0, 360f / n * i, 0) * Vector3.forward * (n == 1 ? 0f : 0.35f);
                var p = dir != Vector3.zero && Physics.Raycast(c, dir, 0.5f, Solid, QueryTriggerInteraction.Ignore) ? c : c + dir;
                p.y = Physics.Raycast(p, Vector3.down, out var hit, 4f, Solid, QueryTriggerInteraction.Ignore) ? hit.point.y + 0.25f : feet.y + 0.25f;
                var ms = new MemoryStream(); var bw = new BinaryWriter(ms);
                bw.Write(ids[i]); bw.Write(p.x); bw.Write(p.y); bw.Write(p.z); bw.Write(ammo);
                var body = ms.ToArray();
                Session.Broadcast(Msg.Event, w => { w.Write(DropEv); w.Write(body); }, true);
                ReadDrop(new BinaryReader(new MemoryStream(body)));
            }
        }

        static void ReadDrop(BinaryReader r)
        {
            var id = r.ReadString();
            var p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            int ammo = r.ReadInt32();
            owner.Remove(id);
            var it = WorldSync.Find<ItemInteractable>(id);
            if (!it) { Plugin.Log.LogWarning("dropped item not found: " + id); return; }
            Place(it, p, Quaternion.Euler(0, it.transform.eulerAngles.y, 0), Vector3.zero, ammo);
            Plugin.Log.LogInfo($"{it.name} dropped at {p}");
        }

        class Loose { public float at, told = -99; }
        static readonly Dictionary<ItemInteractable, Loose> loose = new Dictionary<ItemInteractable, Loose>();
        public static int Rested;
        public static void Thrown(ItemInteractable it) => loose[it] = new Loose { at = Time.time };

        static void SayRests()
        {
            foreach (var it in loose.Keys.Where(k => !k || !k.gameObject.activeInHierarchy || Mine(k) || k.PlacedInPuzzle || k.CantPickUp).ToList()) loose.Remove(it);
            int n = 0;
            foreach (var kv in loose)
            {
                float age = Time.time - kv.Value.at; if (age < 0.8f || Time.time - kv.Value.told < 5f || n >= 4) continue;
                var rb = kv.Key.GetComponent<Rigidbody>(); if (rb && !rb.isKinematic && rb.velocity.sqrMagnitude > 0.01f && age < 6f) continue;
                var id = WorldSync.Id(kv.Key); if (id == null || owner.ContainsKey(id)) continue;
                kv.Value.told = Time.time; n++; var p = kv.Key.transform.position; var q = kv.Key.transform.rotation;
                Session.Broadcast(Msg.Event, w => { w.Write(RestEv); w.Write(id); w.Write(p.x); w.Write(p.y); w.Write(p.z); w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w); }, true);
            }
        }

        static void ReadRest(byte slot, BinaryReader r)
        {
            var it = WorldSync.Find<ItemInteractable>(r.ReadString()); var p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); var q = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            if (slot != Session.HostSlot || !it || !it.gameObject.activeInHierarchy || Mine(it) || it.PlacedInPuzzle || it.CantPickUp || loose.TryGetValue(it, out var l) && Time.time - l.at < 0.8f) return;
            if ((it.transform.position - p).sqrMagnitude < 0.01f) return;
            Rested++; Plugin.Instance.StartCoroutine(Glide(it, p, q));
        }

        static IEnumerator Glide(ItemInteractable it, Vector3 p, Quaternion q)
        {
            var rb = it.GetComponent<Rigidbody>(); var a = it.transform.position; var b = it.transform.rotation; float s = Vector3.Distance(a, p) > 2.5f ? 0 : 0.25f; if (rb) rb.isKinematic = true;
            for (float t = 0; t < s; t += Time.deltaTime) { if (!it || !it.gameObject.activeInHierarchy || Mine(it)) yield break; it.transform.SetPositionAndRotation(Vector3.Lerp(a, p, t / s), Quaternion.Slerp(b, q, t / s)); yield return null; }
            if (!it || !it.gameObject.activeInHierarchy || Mine(it)) yield break;
            it.transform.SetPositionAndRotation(p, q); if (rb) { rb.isKinematic = false; rb.velocity = rb.angularVelocity = Vector3.zero; rb.Sleep(); }
        }

        public static void Loosen(ItemInteractable it) { foreach (var f in it.GetComponents<FollowPositionAndRotation>()) f.enabled = false; foreach (var j in it.GetComponents<Joint>()) Object.Destroy(j); }
        public static void Place(ItemInteractable it, Vector3 p, Quaternion rot, Vector3 impulse, int ammo)
        {
            if (Mine(it)) return; Loosen(it); Thrown(it);
            it.gameObject.SetActive(true);
            it.transform.SetParent(null, true);
            it.transform.localScale = Size(it);
            it.transform.SetPositionAndRotation(p, rot);
            it.CantPickUp = false; it.isBusy = false; it.PlacedInPuzzle = null;
            var flare = it.GetComponentInChildren<LensFlare>(true); if (flare) flare.gameObject.SetActive(true);
            var col = it.GetComponent<Collider>(); if (col) { col.enabled = true; col.isTrigger = false; }
            var rb = it.GetComponent<Rigidbody>();
            if (rb)
            {
                rb.isKinematic = false; rb.useGravity = true; rb.velocity = rb.angularVelocity = Vector3.zero;
                rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
                if (impulse != Vector3.zero) rb.AddForce(impulse, ForceMode.Impulse);
                Plugin.Instance.StartCoroutine(Settle(it, rb, p));
            }
            if (ammo >= 0 && it is RevolverInteractable && !(Inv && Inv.items.Any(i => i is RevolverInteractable))) RevolverInteractable.Bullets = ammo;
        }

        static IEnumerator Settle(ItemInteractable it, Rigidbody rb, Vector3 p)
        {
            for (float t = 0; t < 4f; t += 0.25f)
            {
                yield return new WaitForSeconds(0.25f);
                if (!it || !rb || rb.isKinematic || !it.gameObject.activeSelf) yield break;
                if (it.transform.position.y < p.y - 6f) { rb.velocity = Vector3.zero; it.transform.position = p; rb.isKinematic = true; yield break; }
            }
            if (rb) rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
        }

        static IEnumerator TakeAway(ItemInteractable it)
        {
            for (float t = 0; t < 2f && Inv && Inv.isBusy; t += Time.unscaledDeltaTime) yield return null;
            if (!it || !Mine(it)) yield break;
            Remove(it);
            it.transform.SetParent(null, true);
            it.gameObject.SetActive(false);
        }

        static void Remove(ItemInteractable it)
        {
            var inv = Inv;
            foreach (var rd in it.GetComponentsInChildren<Renderer>(true)) rd.gameObject.layer = LayerMask.NameToLayer("ScenarioCollision");
            inv.items.Remove(it);
            if (inv.EquippedItem == it) { try { it.Unequip(); } catch (System.Exception e) { Plugin.Log.LogWarning("unequip: " + e.Message); } inv.EquippedItem = null; }
        }

        public static string Debug => $"mine=[{(Inv ? string.Join(", ", Inv.items.Where(i => i).Select(i => i.name)) : "")}] ammo={RevolverInteractable.Bullets} clips={LockpickItem.lockpickCount}" +
            (Session.IsHost ? " | " + string.Join(" ", held.Select(kv => $"s{kv.Key}=[{string.Join(", ", kv.Value.ids.Select(i => i.Substring(i.LastIndexOf('/') + 1)))}] ammo={kv.Value.ammo}")) + " owners=" + owner.Count : "");
    }
}
