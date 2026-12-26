using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;

namespace NunMPInstall
{
    public static class Core
    {
        public const string Exe = "Nun Massacre.exe", Known = "50FF7ED4B6BC7573A94E097EF34705DDCC4660A0";
        const string List = @"BepInEx\plugins\NunMP\installed-files.txt";
        static string P(string dir, string rel) => Path.Combine(dir, rel.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar));

        public static string Asm(string game) => P(game, @"Nun Massacre_Data\Managed\Assembly-CSharp.dll");
        public static bool IsGame(string dir) { try { return !string.IsNullOrEmpty(dir) && Directory.Exists(dir) && Holds(dir, Exe) && Holds(Path.GetDirectoryName(Asm(dir)), "Assembly-CSharp.dll"); } catch { return false; } }
        static bool Holds(string dir, string file) => Directory.GetFiles(dir, "*" + Path.GetExtension(file)).Any(f => string.Equals(Path.GetFileName(f), file, StringComparison.OrdinalIgnoreCase));
        public static bool IsInstalled(string game) => File.Exists(P(game, @"BepInEx\plugins\NunMP\NunMP.dll"));
        public static bool IsKnown(string game)
        {
            using (var s = SHA1.Create()) using (var f = File.OpenRead(Asm(game))) return BitConverter.ToString(s.ComputeHash(f)).Replace("-", "") == Known;
        }

        public static IEnumerable<string> Places()
        {
            string F(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
            var user = F(Environment.SpecialFolder.UserProfile);
            yield return AppDomain.CurrentDomain.BaseDirectory;
            yield return Path.Combine(F(Environment.SpecialFolder.ApplicationData), "itch", "apps");
            foreach (var d in new[] { "Downloads", "Desktop", "Games", "Documents" }) yield return Path.Combine(user, d);
            yield return F(Environment.SpecialFolder.DesktopDirectory); yield return F(Environment.SpecialFolder.MyDocuments);
            yield return F(Environment.SpecialFolder.ProgramFiles); yield return F(Environment.SpecialFolder.ProgramFilesX86);
            DriveInfo[] drives; try { drives = DriveInfo.GetDrives(); } catch { yield break; }
            foreach (var d in drives) { bool ok; try { ok = d.IsReady && d.DriveType == DriveType.Fixed; } catch { ok = false; } if (ok) yield return d.RootDirectory.FullName; }
        }
        public static string Find(IEnumerable<string> places, int deep = 3)
        {
            foreach (var p in places) { var g = Look(p, deep); if (g != null) return g; }
            return null;
        }
        static readonly string[] Skip = { "windows", "$recycle.bin", "system volume information", "node_modules", "programdata", "users", ".git" };
        static string Look(string dir, int deep)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
            if (IsGame(dir)) return dir;
            if (deep == 0) return null;
            string[] subs; try { subs = Directory.GetDirectories(dir); } catch { return null; }
            foreach (var s in subs.OrderByDescending(x => Path.GetFileName(x).IndexOf("nun", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                if (Skip.Contains(Path.GetFileName(s).ToLowerInvariant())) continue;
                var g = Look(s, deep - 1); if (g != null) return g;
            }
            return null;
        }

        public static void Install(string game, Stream zip)
        {
            var before = ReadList(game); var mine = new List<string>(before);
            using (var z = new ZipArchive(zip, ZipArchiveMode.Read))
                foreach (var e in z.Entries)
                {
                    if (e.FullName.EndsWith("/")) continue;
                    var to = Path.GetFullPath(P(game, e.FullName));
                    if (!to.StartsWith(Path.GetFullPath(game).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!File.Exists(to) && !mine.Contains(e.FullName)) mine.Add(e.FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    var tmp = to + ".new"; using (var a = e.Open()) using (var b = File.Create(tmp)) a.CopyTo(b);
                    if (File.Exists(to)) { File.SetAttributes(to, FileAttributes.Normal); File.Delete(to); }
                    File.Move(tmp, to);
                }
            File.WriteAllLines(P(game, List), mine);
        }
        static List<string> ReadList(string game) => File.Exists(P(game, List)) ? File.ReadAllLines(P(game, List)).Where(l => l.Trim() != "").ToList() : new List<string>();

        public static int Remove(string game)
        {
            var mine = ReadList(game); int n = 0; var root = Path.GetFullPath(game).TrimEnd(Path.DirectorySeparatorChar);
            if (mine.Count == 0) throw new InvalidOperationException("There is no list of installed files here, so nothing was removed.");
            foreach (var r in mine.Concat(new[] { List, @"BepInEx\LogOutput.log", @"BepInEx\config\sargo.nunmp.cfg" }))
            { var f = Path.GetFullPath(P(game, r)); if (f.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(f)) { File.Delete(f); n++; } }
            if (mine.Any(m => m.Replace('\\', '/').EndsWith("core/BepInEx.dll")))
            {
                var cache = P(game, @"BepInEx\cache"); if (Directory.Exists(cache)) Directory.Delete(cache, true);
                var cfg = P(game, @"BepInEx\config\BepInEx.cfg"); if (File.Exists(cfg)) File.Delete(cfg);
            }
            var bep = P(game, "BepInEx");
            if (Directory.Exists(bep)) foreach (var d in Directory.GetDirectories(bep, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length).Concat(new[] { bep })) if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
            return n;
        }
    }
}
