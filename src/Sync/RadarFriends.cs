using System.Collections.Generic;
using System.Linq;
using GrannyClone;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace NunMP.Sync
{
    [HarmonyPatch(typeof(Radar), nameof(Radar.mecUpdate))]
    static class RadarFriends
    {
        static readonly Color Friend = new Color(0.3f, 0.9f, 1f);
        static readonly Dictionary<Radar, Dictionary<byte, Image>> blips = new Dictionary<Radar, Dictionary<byte, Image>>();
        public static string Debug => string.Join(" ", blips.Where(b => b.Key).SelectMany(b => b.Value).Where(b => b.Value).Select(b => $"s{b.Key}:{(b.Value.enabled ? "on" : "off")}@{b.Value.rectTransform.localPosition:F0}"));

        static void Postfix(Radar __instance)
        {
            if (!__instance.blip || !__instance.center) return;
            if (!blips.TryGetValue(__instance, out var mine))
            {
                foreach (var old in blips.Keys.Where(k => !k).ToList()) blips.Remove(old);
                blips[__instance] = mine = new Dictionary<byte, Image>();
            }
            var c = __instance.center.position;
            foreach (var kv in PlayerSync.Puppets)
            {
                var p = kv.Value;
                bool show = GameFlow.InGame && p && (p.Flags & PlayerFlags.Dead) == 0 && !(NunMode.Active && kv.Key == Rules.NunSlot);
                if (!mine.TryGetValue(kv.Key, out var img) || !img)
                {
                    if (!show) continue;
                    var go = Object.Instantiate(__instance.blip.gameObject, __instance.blip.parent);
                    go.name = "NunMP Friend Blip " + kv.Key;
                    mine[kv.Key] = img = go.GetComponent<Image>();
                    img.color = Friend; go.transform.localScale *= 1.6f;
                }
                img.enabled = show;
                if (!show) continue;
                var t = p.transform.position;
                img.rectTransform.localPosition = new Vector3((c.x - t.x) * __instance.radarZoom, (c.z - t.z) * __instance.radarZoom, 0f);
            }
            foreach (var kv in mine) if (kv.Value && !PlayerSync.Puppets.ContainsKey(kv.Key)) kv.Value.enabled = false;
        }
    }
}
