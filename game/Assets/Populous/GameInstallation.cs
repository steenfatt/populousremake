using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace PopulousRemake
{
    // The GOG game and the PopRe update must be in the same directory. Inspect
    // data, never start a selected executable or combine two partial installs.
    internal static class GameInstallation
    {
        internal const string GogUrl = "https://www.gog.com/en/game/populous_the_beginning";
        internal const string PatchUrl = "https://www.populous3.info/";
        internal const string Missing = "Choose the installed game data folder or its pop3_x64.exe file.";

        // Check the files used across the playable modes before showing the
        // main menu. Optional fonts and language packs can vary.
        private static readonly string[] Required =
        {
            "levels/levl2001.dat", "levels/levl2023.dat", "levels/levl2023.hdr",
            "data/framestarts.json", "data/frames.json", "data/elements.json",
            "data/hspr0-0.dat", "data/hfx0-0.dat", "data/pal0-u.dat", "data/al0-u.dat",
            "data/point0-0.dat", "data/watdisp.dat", "data/bigf0-u.dat", "data/disp0-u.dat",
            "data/cliff0-u.dat", "data/fade0-u.dat", "data/bl320-u.dat",
            "objects/objs0-0.dat", "objects/facs0-0.dat", "objects/pnts0-0.dat",
            "Sound/sounds.txt"
        };

        internal static string Folder(string input)
        {
            string path = input?.Trim().Trim('"').Trim();
            if (string.IsNullOrEmpty(path)) return "";
            try
            {
                if (path == "~" || path.StartsWith("~/", StringComparison.Ordinal))
                {
                    string home = Environment.GetEnvironmentVariable("HOME");
                    if (!string.IsNullOrEmpty(home))
                        path = path.Length == 1 ? home : Path.Combine(home, path.Substring(2));
                }
                path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path));
                if (File.Exists(path)) path = Path.GetDirectoryName(path);
                var folder = new DirectoryInfo(path);
                if (folder.Parent != null && (folder.Name.ToLowerInvariant() is "data" or "levels" or "objects" or "sound") &&
                    !Directory.Exists(Path.Combine(path, "levels")))
                    folder = folder.Parent;
                return folder.FullName;
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is IOException ||
                                      e is System.Security.SecurityException)
            {
                return "";
            }
        }

        private static bool Present(string folder, string file)
        {
            var info = new FileInfo(Path.Combine(folder, file));
            return info.Exists && info.Length > 0;
        }

        internal static string Problem(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return Missing;
            try
            {
                bool original = Present(folder, "levels/levl2001.dat");
                bool patch = Present(folder, "data/framestarts.json");
                if (original && !patch)
                    return "Found the original game. Install Enhanced Edition in this folder, then click Find again.";
                if (!original && !patch && !Present(folder, "pop3_x64.exe"))
                    return Missing;
                if (!original)
                    return "Original game data is missing. Install the GOG game first, then apply Enhanced Edition in that folder.";
                foreach (string file in Required)
                    if (!Present(folder, file))
                        return $"Missing {file}. Check the folder or repair the GOG game and reapply Enhanced Edition.";
                string sound = Path.Combine(folder, "Sound");
                if (!HasFiles(sound, "*.wav") || !HasFiles(sound, "*.ogg"))
                    return "The sounds or music are missing. Reapply Enhanced Edition in the GOG game folder.";
                return null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException ||
                                      e is System.Security.SecurityException)
            {
                return "Can't read the game files. Choose another folder or check your installation.";
            }
        }

        private static bool HasFiles(string folder, string pattern)
        {
            using var files = Directory.EnumerateFiles(folder, pattern).GetEnumerator();
            return files.MoveNext();
        }

        internal static string Find(IEnumerable<string> locations, out string problem)
        {
            var tried = new HashSet<string>(Environment.OSVersion.Platform == PlatformID.Win32NT
                ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            string partial = "";
            problem = Missing;
            foreach (string value in locations)
            {
                string folder = Folder(value);
                if (folder.Length == 0 || !tried.Add(folder)) continue;
                string reason = Problem(folder);
                if (reason == null)
                {
                    problem = null;
                    return folder;
                }
                if (partial.Length == 0 && reason != Missing)
                {
                    partial = folder;
                    problem = reason;
                }
            }
            return partial;
        }

        internal static IEnumerable<string> Locations(string player, string saved)
        {
            yield return Environment.GetEnvironmentVariable("POPULOUS_GAME_DIR");
            yield return saved;
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                const string patch = @"Software\Populous Reincarnated\Populous: The Beginning";
                yield return ReadInstallPath(true, patch, "PatchInstallPath");
                yield return ReadInstallPath(false, patch, "PatchInstallPath");
                yield return ReadInstallPath(false, @"Software\GOG.com\Games\1207659027", "path");
                yield return ReadInstallPath(false, @"Software\Bullfrog Productions Ltd\Populous: The Beginning", "InstallPath");
            }
            var dir = new DirectoryInfo(player);
            for (int i = 0; dir != null && i < 3; i++, dir = dir.Parent)
            {
                yield return dir.FullName;
                yield return Path.Combine(dir.FullName, "enhanced");
            }
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                foreach (var special in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
                {
                    string programs = Environment.GetFolderPath(special);
                    if (programs.Length == 0) continue;
                    yield return Path.Combine(programs, "GOG Galaxy", "Games", "Populous 3");
                    yield return Path.Combine(programs, "Bullfrog", "Populous");
                }
                if (Environment.SystemDirectory.Length != 0)
                    yield return Path.Combine(Path.GetPathRoot(Environment.SystemDirectory), "GOG Games", "Populous 3");
            }
            else
            {
                string home = Environment.GetEnvironmentVariable("HOME");
                if (!string.IsNullOrEmpty(home))
                {
                    yield return Path.Combine(home, "Library", "Application Support", "Populous Remake", "enhanced");
                    yield return Path.Combine(home, "Games", "Populous 3");
                    yield return Path.Combine(home, "Documents", "Populous 3");
                }
            }
        }

        // Both installers write 32-bit keys, including on 64-bit Windows.
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int RegGetValueW(IntPtr root, string key, string name, uint flags,
            IntPtr type, [Out] byte[] value, ref uint size);

        private static string ReadInstallPath(bool user, string key, string name)
        {
            var root = new IntPtr(unchecked((int)(user ? 0x80000001 : 0x80000002)));
            const uint string32 = 0x00020000 | 0x00000002; // RRF_SUBKEY_WOW6432KEY | RRF_RT_REG_SZ
            uint size = 0;
            if (RegGetValueW(root, key, name, string32, IntPtr.Zero, null, ref size) != 0 ||
                size < 2 || size > 65536) return null;
            var buffer = new byte[size];
            if (RegGetValueW(root, key, name, string32, IntPtr.Zero, buffer, ref size) != 0) return null;
            return Encoding.Unicode.GetString(buffer, 0, (int)size).TrimEnd('\0');
        }
    }
}
