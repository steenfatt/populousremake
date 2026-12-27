using System;
using System.IO;
using PopulousRemake;

internal static class InstallationChecks
{
    internal static void Run()
    {
        // Only file markers are needed. Never edit an installed game or its registry entries.
        var temp = Directory.CreateTempSubdirectory("Populous-setup-");
        try
        {
            string root = temp.FullName;
            string gog = Path.Combine(root, "GOG game");
            string patch = Path.Combine(root, "Update only");
            string game = Path.Combine(root, "Jeux d'été #3 & 測試");
            string moved = Path.Combine(root, "Moved game");
            void Put(string dir, string file, string content = "x")
            {
                string path = Path.Combine(dir, file);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, content);
            }
            void Check(bool ok, string what)
            {
                if (!ok) throw new Exception("Game installation check failed: " + what);
            }

            Put(gog, "levels/levl2001.dat");
            Put(patch, "data/framestarts.json");
            var first = GameInstallation.Find(new[] { null, "", "bad\0name", moved, gog, patch }, out var problem);
            Check(first == gog && problem.Contains("Enhanced Edition"), "two partial installs must stay separate");
            Check(GameInstallation.Problem(patch).Contains("Original game"), "patch only");
            Check(GameInstallation.Problem(moved) == GameInstallation.Missing, "absent folder");

            foreach (string file in new[] {
                "levels/levl2001.dat", "levels/levl2023.hdr", "levels/levl2023.dat",
                "data/framestarts.json", "data/frames.json", "data/elements.json",
                "data/hspr0-0.dat", "data/hfx0-0.dat", "data/pal0-u.dat", "data/al0-u.dat",
                "data/point0-0.dat", "data/watdisp.dat", "data/bigf0-u.dat", "data/disp0-u.dat",
                "data/cliff0-u.dat", "data/fade0-u.dat", "data/bl320-u.dat",
                "objects/objs0-0.dat", "objects/facs0-0.dat", "objects/pnts0-0.dat",
                "pop3_x64.exe", "Sound/sounds.txt"
            }) Put(game, file);
            Check(GameInstallation.Problem(game).Contains("music"), "no audio");
            Put(game, "Sound/sample.wav");
            Check(GameInstallation.Problem(game).Contains("music"), "no music");
            Put(game, "Sound/sample.ogg");
            Check(GameInstallation.Problem(game) == null, "complete markers");
            File.Delete(Path.Combine(game, "pop3_x64.exe"));
            Check(GameInstallation.Problem(game) == null, "valid data without a Windows executable");
            Put(game, "pop3_x64.exe");
            var command = " \"" + Path.Combine(game, "pop3_x64.exe") + "\" ";
            Check(GameInstallation.Folder(command) == game, "quoted Copy as path");
            string oldHome = Environment.GetEnvironmentVariable("HOME");
            try
            {
                Environment.SetEnvironmentVariable("HOME", root);
                Check(GameInstallation.Folder("~/"+Path.GetFileName(game)) == game, "tilde path");
                Check(Environment.OSVersion.Platform == PlatformID.Win32NT ||
                    System.Linq.Enumerable.Contains(GameInstallation.Locations(root, null),
                        Path.Combine(root, "Library", "Application Support", "Populous Remake", "enhanced")),
                    "macOS default location");
            }
            finally { Environment.SetEnvironmentVariable("HOME", oldHome); }
            Check(GameInstallation.Folder(Path.Combine(game, "data")) == game, "data subfolder");
            Check(GameInstallation.Folder(Path.Combine(game, "Sound", "sounds.txt")) == game, "file in Sound");
            Check(GameInstallation.Find(new[] { gog, patch, command }, out problem) == game && problem == null,
                "skip incomplete installs");

            Directory.Move(game, moved);
            Check(GameInstallation.Find(new[] { game, moved }, out problem) == moved && problem == null, "moved install");
            Put(moved, "data/frames.json", "");
            Check(GameInstallation.Problem(moved).Contains("frames.json"), "empty animation table");
            Console.WriteLine("Installation checks passed for missing, split, quoted, moved and incomplete game folders.");
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }
}
