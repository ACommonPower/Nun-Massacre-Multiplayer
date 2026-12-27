using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NunMP.Sync
{
    public static class Characters
    {
        public class Kind { public string name, file; public Kind(string n, string f) { name = n; file = f; } }
        public static readonly Kind[] All =
        {
            new Kind("Drifter", "drifter"), new Kind("Babysitter", "babysitter"), new Kind("Butcher", "butcher"), new Kind("Night nurse", "nurse"), new Kind("Trucker", "trucker"),
            new Kind("Waitress", "waitress"), new Kind("Caretaker", "caretaker"), new Kind("Punk", "punk"), new Kind("Scarecrow", "scarecrow"), new Kind("Gravedigger", "gravedigger"),
            new Kind("Viking", "viking"), new Kind("Nietzsche", "nietzsche"), new Kind("Hynkel", "hynkel"),
        };
        public const byte Auto = 255;
        public static byte Mine { get => (byte)PlayerPrefs.GetInt("nunmp_character", Auto); set { PlayerPrefs.SetInt("nunmp_character", value); } }
        public static int Of(byte slot)
        {
            var peers = Net.Session.Peers.Values.OrderBy(p => p.Slot).ToList(); var got = new Dictionary<byte, int>();
            foreach (var p in peers) if (p.Look < All.Length && !got.ContainsValue(p.Look)) got[p.Slot] = p.Look;
            foreach (var p in peers) if (!got.ContainsKey(p.Slot)) got[p.Slot] = Enumerable.Range(0, All.Length).First(i => !got.ContainsValue(i));
            return got.TryGetValue(slot, out var k) ? k : slot % All.Length;
        }

        public static GameObject Create(int kind, Transform killer) => People.Create(All[kind].file, killer);
    }
}
