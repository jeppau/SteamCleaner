using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using SteamCleaner.Core.Launchers;

namespace SteamCleaner.Core.Tests
{
    /// <summary>Small test runner without packages: each public method below is one test.</summary>
    internal static class Program
    {
        private static int Main()
        {
            var failed = 0;
            var tests = typeof(DetectionTests).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
            foreach (var test in tests)
            {
                try
                {
                    test.Invoke(null, null);
                    Console.WriteLine("ok     " + test.Name);
                }
                catch (TargetInvocationException e)
                {
                    failed++;
                    Console.WriteLine("FALHOU " + test.Name + ": " + e.InnerException);
                }
            }
            Console.WriteLine(tests.Length - failed + "/" + tests.Length + " testes passaram");
            return failed == 0 ? 0 : 1;
        }
    }

    internal static class DetectionTests
    {
        private const RegistryRoot M32 = RegistryRoot.Machine32;
        private const RegistryRoot M64 = RegistryRoot.Machine64;
        private const string SteamRoot = @"C:\Program Files (x86)\Steam";

        // Steam

        public static void Steam_reads_libraries_on_other_drives_in_the_current_format()
        {
            var pc = SteamPc("\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"C:\\\\Program Files (x86)\\\\Steam\"\n\t\t\"apps\"\n\t\t{\n\t\t\t\"220\"\t\t\"1\"\n\t\t}\n\t}\n" +
                             "\t\"1\"\n\t{\n\t\t\"path\"\t\t\"E:\\\\SteamLibrary\"\n\t}\n\t\"2\"\n\t{\n\t\t\"path\"\t\t\"F:\\\\Jogos Steam\"\n\t}\n}\n");
            SteamGame(pc, SteamRoot, "220", "Half-Life 2");
            SteamGame(pc, @"E:\SteamLibrary", "10", "Counter-Strike");
            SteamGame(pc, @"F:\Jogos Steam", "20", "Jogo do disco F");
            Names(Detect(new Steam(), pc), "Counter-Strike", "Half-Life 2", "Jogo do disco F");
        }

        public static void Steam_reads_libraries_in_the_older_format()
        {
            var pc = SteamPc("\"LibraryFolders\"\n{\n\t\"TimeNextStatsReport\"\t\"1\"\n\t\"ContentStatsID\"\t\"2\"\n\t\"1\"\t\t\"D:\\\\Steam\"\n}\n");
            SteamGame(pc, @"D:\Steam", "10", "Counter-Strike");
            Names(Detect(new Steam(), pc), "Counter-Strike");
        }

        public static void Steam_ignores_shared_redistributables()
        {
            var pc = SteamPc("\"libraryfolders\"\n{\n}\n");
            SteamGame(pc, SteamRoot, "228980", "Steamworks Shared");
            True(Detect(new Steam(), pc).Status == LauncherStatus.NoGames, "a pasta partilhada não é um jogo");
        }

        public static void Steam_reports_a_disconnected_drive_and_a_broken_manifest()
        {
            var pc = SteamPc("\"libraryfolders\"\n{\n\t\"1\"\n\t{\n\t\t\"path\"\t\"G:\\\\Steam\"\n\t}\n}\n");
            SteamGame(pc, SteamRoot, "220", "Half-Life 2");
            pc.File(SteamRoot + @"\steamapps\appmanifest_9.acf", "x").Block(SteamRoot + @"\steamapps\appmanifest_9.acf");
            var report = Detect(new Steam(), pc);
            Names(report, "Half-Life 2");
            Noted(report, @"G:\Steam");
            Noted(report, "appmanifest_9.acf");
        }

        // Epic

        public static void Epic_reads_manifests_and_skips_add_ons()
        {
            const string folder = @"C:\ProgramData\Epic\EpicGamesLauncher\Data\Manifests\";
            var pc = new FakeSystem().Folder(@"D:\Epic\Rocket").Folder(@"D:\Epic\Celeste")
                .File(folder + "a.item", "{\"FormatVersion\":0,\"DisplayName\":\"Ação & Jogo\",\"InstallLocation\":\"D:\\\\Epic\\\\Rocket\",\"AppName\":\"Sugar\",\"MainGameAppName\":\"Sugar\",\"BaseURLs\":[\"x\"],\"InstallSize\":123}")
                .File(folder + "b.item", "{\"DisplayName\":\"DLC\",\"InstallLocation\":\"D:\\\\Epic\\\\Rocket\",\"AppName\":\"Dlc1\",\"MainGameAppName\":\"Sugar\"}")
                .File(folder + "c.item", "{\"DisplayName\":\"Celeste\",\"InstallLocation\":\"D:/Epic/Celeste\",\"AppName\":\"Salt\",\"MainGameAppName\":\"\"}")
                .File(folder + "d.item", "isto não é json");
            var report = Detect(new Epic(), pc);
            Names(report, "Ação & Jogo", "Celeste");
            Noted(report, "d.item");
        }

        // EA

        public static void Ea_finds_games_without_origin_whatever_the_studio()
        {
            var pc = new FakeSystem().Folder(@"C:\ProgramData\EA Desktop");
            EaGame(pc, @"D:\Coisas\Titanfall2");
            EaGame(pc, @"D:\Coisas\Mass Effect");
            EaGame(pc, @"C:\Program Files\EA Games\Battlefield 2042");
            pc.Reg(M64, @"SOFTWARE\Respawn\Titanfall2", "Install Dir", @"D:\Coisas\Titanfall2\");
            pc.Reg(M64, @"SOFTWARE\OutraEmpresa\Programa", "Install Dir", @"C:\Program Files\Programa").Folder(@"C:\Program Files\Programa");
            // Mass Effect has no registry entry, but sits next to a game that has one.
            Names(Detect(new Ea(), pc), "Battlefield 2042", "Mass Effect", "Titanfall2");
        }

        public static void Ea_uses_the_folder_chosen_in_the_app()
        {
            var pc = new FakeSystem().File(@"C:\Users\Ana\AppData\Local\Electronic Arts\EA Desktop\user_1.ini",
                "user.autopatch=1\r\nuser.downloadinplacedir=E:\\Os meus EA\\\r\n");
            EaGame(pc, @"E:\Os meus EA\The Sims 4");
            Names(Detect(new Ea(), pc), "The Sims 4");
        }

        public static void Ea_does_not_sweep_a_drive_root()
        {
            var pc = new FakeSystem();
            pc.Drives.Add(@"D:\");
            EaGame(pc, @"D:\Titanfall2");
            pc.Reg(M64, @"SOFTWARE\Respawn\Titanfall2", "Install Dir", @"D:\Titanfall2");
            Names(Detect(new Ea(), pc.Block(@"D:\")), "Titanfall2");
        }

        // GOG, Ubisoft

        public static void Gog_reads_games_and_skips_add_ons()
        {
            var pc = new FakeSystem().Folder(@"D:\GOG\Witcher 3")
                .Reg(M32, @"SOFTWARE\GOG.com\Games\1", "gameName", "The Witcher 3").Reg(M32, @"SOFTWARE\GOG.com\Games\1", "path", @"D:\GOG\Witcher 3")
                .Reg(M32, @"SOFTWARE\GOG.com\Games\2", "gameName", "Expansão").Reg(M32, @"SOFTWARE\GOG.com\Games\2", "path", @"D:\GOG\Witcher 3")
                .Reg(M32, @"SOFTWARE\GOG.com\Games\2", "dependsOn", "1")
                .Reg(M32, @"SOFTWARE\GOG.com\Games\3", "gameName", "Apagado").Reg(M32, @"SOFTWARE\GOG.com\Games\3", "path", @"D:\GOG\Apagado");
            var report = Detect(new Gog(), pc);
            Names(report, "The Witcher 3");
            Noted(report, "Apagado");
        }

        public static void Ubisoft_reads_registry_and_its_own_games_folder()
        {
            const string client = @"C:\Program Files (x86)\Ubisoft\Ubisoft Game Launcher";
            var pc = new FakeSystem().Folder(@"D:\Uplay\Far Cry 5").Folder(client + @"\games\Anno 1800")
                .Reg(M32, @"SOFTWARE\Ubisoft\Launcher", "InstallDir", client + "\\")
                .Reg(M32, @"SOFTWARE\Ubisoft\Launcher\Installs\1803", "InstallDir", "D:/Uplay/Far Cry 5/")
                .Reg(M32, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Uplay Install 1803", "DisplayName", "Far Cry® 5");
            Names(Detect(new Ubisoft(), pc), "Anno 1800", "Far Cry® 5");
        }

        // Battle.net

        public static void BattleNet_reads_paths_of_any_length()
        {
            // The old program lost paths whose length byte happened to be a printable character.
            var games = new[] { "Call of Duty", "Diablo IV", "Heroes of the Storm", "Overwatch", "StarCraft II", "World of Warcraft" };
            var pc = new FakeSystem();
            var database = new List<byte>();
            foreach (var game in games)
            {
                pc.Folder(@"C:\Program Files (x86)\" + game);
                database.AddRange(Product("game", "C:/Program Files (x86)/" + game));
            }
            var longPath = @"D:\" + new string('p', 150) + @"\Diablo III";
            pc.Folder(longPath).Folder(@"D:\Jogos\Ação");
            database.AddRange(Product("d3", longPath));
            database.AddRange(Product("w3", "D:/Jogos/Ação"));
            database.AddRange(Product("agent", @"C:\ProgramData\Battle.net\Agent"));
            database.AddRange(Product("bna", @"C:\Program Files (x86)\Battle.net"));
            pc.Folder(@"C:\Program Files (x86)\Battle.net").File(@"C:\ProgramData\Battle.net\Agent\product.db", database.ToArray());
            Names(Detect(new BattleNet(), pc), games.Concat(new[] { "Diablo III", "Ação" }).ToArray());
        }

        public static void BattleNet_falls_back_to_the_windows_list_when_the_database_is_broken()
        {
            var pc = new FakeSystem().Folder(@"D:\Hearthstone")
                .File(@"C:\ProgramData\Battle.net\Agent\product.db", new byte[] { 0x0A, 0xFF, 0x01, 0x02 });
            const string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Hearthstone";
            pc.Reg(M32, key, "Publisher", "Blizzard Entertainment").Reg(M32, key, "InstallLocation", @"D:\Hearthstone").Reg(M32, key, "DisplayName", "Hearthstone");
            var report = Detect(new BattleNet(), pc);
            Names(report, "Hearthstone");
            Noted(report, "lista de aplicações");
        }

        // Xbox

        public static void Xbox_reads_default_and_custom_folders()
        {
            var pc = new FakeSystem().Folder(@"C:\XboxGames\Halo Infinite\Content").Folder(@"C:\XboxGames\GameSave")
                .Folder(@"D:\Jogos\Xbox\Forza\Content").File(@"D:\.GamingRoot", GamingRoot(@"\Jogos\Xbox"));
            pc.Drives.Add(@"D:\");
            Names(Detect(new Xbox(), pc), "Forza", "Halo Infinite");
        }

        public static void Xbox_explains_an_unknown_file()
        {
            var pc = new FakeSystem().File(@"C:\.GamingRoot", "outra coisa");
            Noted(Detect(new Xbox(), pc), ".GamingRoot");
        }

        // Scanner and report

        public static void An_empty_computer_finds_nothing_and_does_not_fail()
        {
            var reports = new LauncherScanner(new FakeSystem()).Scan();
            True(reports.Count == 7, "sete launchers");
            True(reports.All(r => r.Status == LauncherStatus.NotInstalled && r.Notes.Count == 0),
                "nada encontrado: " + ReportText.Build(reports, null));
        }

        public static void One_failing_launcher_does_not_hide_the_others()
        {
            var pc = new FakeSystem().Folder(@"C:\XboxGames\Halo\Content");
            var reports = new LauncherScanner(pc, new ILauncher[] { new Broken(), new Xbox() }).Scan();
            Noted(reports[0], "avariado");
            Names(reports[1], "Halo");
        }

        public static void A_steam_game_registered_with_ea_is_listed_once()
        {
            var pc = SteamPc("\"libraryfolders\"\n{\n}\n");
            SteamGame(pc, SteamRoot, "1237970", "Titanfall2");
            SteamGame(pc, SteamRoot, "1", "Outro EA");
            EaGame(pc, SteamRoot + @"\steamapps\common\Titanfall2");
            EaGame(pc, SteamRoot + @"\steamapps\common\Outro EA");
            pc.Reg(M64, @"SOFTWARE\Respawn\Titanfall2", "Install Dir", SteamRoot + @"\steamapps\common\Titanfall2\");
            var reports = new LauncherScanner(pc).Scan();
            Names(reports.Single(r => r.Launcher == "Steam"), "Outro EA", "Titanfall2");
            var ea = reports.Single(r => r.Launcher.StartsWith("EA"));
            True(ea.Games.Count == 0, "sem repetidos");
            Noted(ea, "já aparece em Steam");
        }

        public static void The_report_hides_the_user_name()
        {
            var report = new LauncherReport("Teste") { Installed = true };
            report.Add("Jogo", @"C:\Users\Ana\Jogos\Jogo");
            var text = ReportText.Build(new[] { report }, @"C:\Users\Ana");
            True(!text.Contains("Ana") && text.Contains(@"%USERPROFILE%\Jogos\Jogo"), text);
        }

        public static void The_code_has_no_way_to_change_files_or_registry()
        {
            var forbidden = new[] { "Delete", "Write", "Move", "Create", "Set", "Replace", "Append" };
            var methods = typeof(ISystemView).GetMethods().Select(m => m.Name);
            True(!methods.Any(m => forbidden.Any(f => m.StartsWith(f, StringComparison.Ordinal))), "ISystemView só lê");
        }

        // Helpers

        private sealed class Broken : ILauncher
        {
            public string Name => "Avariado";
            public void Detect(ISystemView system, LauncherReport report) => throw new InvalidOperationException("avariado");
        }

        private static LauncherReport Detect(ILauncher launcher, ISystemView system)
            => new LauncherScanner(system, new[] { launcher }).Scan()[0];

        private static FakeSystem SteamPc(string libraries) => new FakeSystem().Folder(SteamRoot)
            .Reg(M32, @"SOFTWARE\Valve\Steam", "InstallPath", SteamRoot)
            .File(SteamRoot + @"\config\libraryfolders.vdf", libraries);

        private static void SteamGame(FakeSystem pc, string library, string id, string name) => pc
            .Folder(library + @"\steamapps\common\" + name)
            .File(library + @"\steamapps\appmanifest_" + id + ".acf",
                "\"AppState\"\n{\n\t\"appid\"\t\t\"" + id + "\"\n\t\"name\"\t\t\"" + name + "\"\n\t\"installdir\"\t\t\"" + name + "\"\n}\n");

        private static void EaGame(FakeSystem pc, string path) => pc.File(path + @"\__Installer\installerdata.xml", "<DiPManifest/>");

        private static byte[] Block(int field, byte[] data)
        {
            var result = new List<byte> { (byte) (field << 3 | 2) };
            var length = data.Length;
            for (; length > 127; length >>= 7) result.Add((byte) (length & 0x7F | 0x80));
            result.Add((byte) length);
            result.AddRange(data);
            return result.ToArray();
        }

        private static byte[] Product(string code, string path)
        {
            var settings = Block(1, Encoding.UTF8.GetBytes(path)).Concat(Block(2, Encoding.UTF8.GetBytes("eu"))).Concat(new byte[] { 0x18, 0x01 });
            return Block(1, Block(1, Encoding.UTF8.GetBytes(code + "_uid")).Concat(Block(2, Encoding.UTF8.GetBytes(code)))
                .Concat(Block(3, settings.ToArray())).ToArray());
        }

        private static byte[] GamingRoot(string folder)
            => Encoding.ASCII.GetBytes("RGBX").Concat(BitConverter.GetBytes(1u)).Concat(Encoding.Unicode.GetBytes(folder + "\0")).ToArray();

        private static void Names(LauncherReport report, params string[] expected)
        {
            var actual = report.Games.Select(g => g.Name).OrderBy(n => n, StringComparer.Ordinal);
            True(actual.SequenceEqual(expected.OrderBy(n => n, StringComparer.Ordinal)),
                "esperado [" + string.Join(", ", expected) + "], obtido " + ReportText.Build(new[] { report }, null));
        }

        private static void Noted(LauncherReport report, string text)
            => True(report.Notes.Any(n => n.Contains(text)), "falta a nota \"" + text + "\": " + string.Join(" | ", report.Notes));

        private static void True(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }
    }
}
