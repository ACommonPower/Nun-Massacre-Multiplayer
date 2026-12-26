using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using UnityEngine;

namespace NunMP.Net
{
    public static class Platform
    {
        public static readonly bool IsMac = Application.platform == RuntimePlatform.OSXPlayer;

        [DllImport("kernel32", CharSet = CharSet.Unicode, EntryPoint = "LoadLibraryW")] static extern IntPtr WinLoad(string path);
        [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "dlopen")] static extern IntPtr MacLoad(string path, int mode);

        public static void LoadSteam(string pluginDir)
        {
            var file = Path.Combine(pluginDir, IsMac ? "libsteam_api.dylib" : "steam_api64.dll");
            if (!File.Exists(file)) throw new FileNotFoundException("missing " + Path.GetFileName(file) + " - run the installer again");
            var h = IsMac ? MacLoad(file, 2 | 8 /* RTLD_NOW | RTLD_GLOBAL */) : WinLoad(file);
            if (h == IntPtr.Zero) throw new Exception("could not load " + Path.GetFileName(file) + " - run the installer again");
        }

        static string ManagedDir => BepInEx.Paths.ManagedPath;

        static readonly Dictionary<string, string> Known = new Dictionary<string, string>
        {
            ["50FF7ED4B6BC7573A94E097EF34705DDCC4660A0"] = "DE-2022.06.08",
            ["9B5CFA378A68347C8DC80DDEB7BE0286DAD58533"] = "DE-2022.06.08",
        };

        static string build;
        public static string GameBuild
        {
            get
            {
                if (build != null) return build;
                try
                {
                    using (var s = SHA1.Create())
                    {
                        var h = BitConverter.ToString(s.ComputeHash(File.ReadAllBytes(Path.Combine(ManagedDir, "Assembly-CSharp.dll")))).Replace("-", "");
                        build = Known.TryGetValue(h, out var name) ? name : "unknown-" + h.Substring(0, 12);
                    }
                }
                catch (Exception e) { Plugin.Log.LogError("can't fingerprint the game: " + e.Message); build = "unreadable"; }
                return build;
            }
        }
    }
}
