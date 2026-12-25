using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using SteamCleaner.Core.Cleanup;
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
        private const string Common = SteamRoot + @"\steamapps\common\";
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

        public static void Epic_is_found_when_the_registry_points_at_a_folder_that_is_gone()
        {
            var pc = new FakeSystem().Folder(@"D:\Jogos\Epic Games\Control")
                .Reg(M32, @"SOFTWARE\Epic Games\EpicGamesLauncher", "AppDataPath", @"E:\Antigo\Epic\Data\")
                .File(@"C:\ProgramData\Epic\EpicGamesLauncher\Data\Manifests\a.item", "{\"DisplayName\":\"Control\",\"InstallLocation\":\"D:\\\\Jogos\\\\Epic Games\\\\Control\",\"AppName\":\"Calluna\"}");
            Names(Detect(new Epic(), pc), "Control");
        }

        public static void Epic_reads_utf16_manifests_and_the_folder_of_the_current_user()
        {
            var text = "{\"DisplayName\":\"Ação\",\"InstallLocation\":\"D:\\\\Epic\\\\Acao\",\"AppName\":\"A\"}";
            var pc = new FakeSystem().Folder(@"D:\Epic\Acao")
                .Reg(RegistryRoot.CurrentUser, @"SOFTWARE\Epic Games\EOS", "ModSdkMetadataDir", "E:/Dados/Manifests")
                .File(@"E:\Dados\Manifests\a.item", Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(text)).ToArray());
            Names(Detect(new Epic(), pc), "Ação");
        }

        public static void Epic_reads_the_new_launcher_of_december_2026()
        {
            const string root = @"C:\Users\Ana\AppData\Local\com.epicgames.eglv2\";
            Func<string, string, string, string> line = (id, dir, extra) => "{\"installationId\":\"" + id + "\",\"complete\":true,\"dir\":\"" + dir +
                "\",\"platform\":\"Windows\",\"namespace\":\"ns" + id + "\",\"itemId\":\"i" + id + "\",\"artifactId\":\"a" + id + "\",\"tags\":[]" + extra + "}\n";
            var pc = new FakeSystem().Folder(@"D:\Jogos\Epic Games\DarkestDungeonII").Folder(@"D:\Novo\PhantomBrigade").Folder(@"D:\Jogos\Epic Games\Apagado")
                .Folder(@"C:\Program Files (x86)\Epic Games\Epic Online Services").Folder(@"D:\Jogos\Epic Games\A descarregar")
                .File(root + "installations.jsonl", "{\"version\":1,\"writtenAt\":1,\"entries\":3}\n" + line("1", "D:/Jogos/Epic Games/DarkestDungeonII", "") +
                    line("2", "D:/Antigo/PhantomBrigade", "") + line("3", "D:/Jogos/Epic Games/Apagado", "") + line("2", "D:/Novo/PhantomBrigade", "") +
                    line("3", "D:/Jogos/Epic Games/Apagado", ",\"deleted\":true") + line("4", "C:/Program Files (x86)/Epic Games/Epic Online Services", "") +
                    line("5", "D:/Jogos/Epic Games/A descarregar", ",\"pendingVersion\":\"2\"") + "{\"installationId\":\"6\",\"dir\":\"D:/Jo")
                .File(root + @"cache\prod\catalog-cache.json", "{\"version\":3,\"items\":{\"ns1/i1:PT\":{\"at\":1,\"item\":{\"id\":\"i1\",\"namespace\":\"ns1\",\"title\":\"Darkest Dungeon® II\",\"keyImages\":[{\"url\":\"x\"}]}},\"z\":{\"item\":null}}}");
            var report = Detect(new Epic(), pc);
            Names(report, "A descarregar", "Darkest Dungeon® II", "PhantomBrigade");
            True(report.Leftovers.Count == 0 && report.Notes.Count == 1, "sem restos nem avisos: " + string.Join(" | ", report.Notes));
            pc.File(root + @"cache\prod\catalog-cache.json", "{estragado");
            Names(Detect(new Epic(), pc), "A descarregar", "DarkestDungeonII", "PhantomBrigade");
        }

        public static void Epic_uses_its_second_list_and_skips_the_unreal_engine()
        {
            var pc = new FakeSystem().Sized(@"D:\Epic\Hades\x64\Hades.exe", 1).Sized(@"D:\Epic\UE_5.0\Engine\UE.exe", 1)
                .File(@"C:\ProgramData\Epic\UnrealEngineLauncher\LauncherInstalled.dat", "{\"InstallationList\":[{\"InstallLocation\":\"D:\\\\Epic\\\\Hades\",\"AppName\":\"Min\"},{\"InstallLocation\":\"D:\\\\Epic\\\\UE_5.0\",\"AppName\":\"UE_5.0\"}]}");
            Names(Detect(new Epic(), pc), "Hades");
        }

        public static void Epic_searches_the_drives_when_its_lists_know_nothing()
        {
            var pc = new FakeSystem().Folder(@"D:\Jogos\Epic Games\Celeste\.egstore").Sized(@"D:\Jogos\Epic Games\Celeste\Celeste.exe", 1)
                .Folder(@"D:\Jogos\Epic Games\Apagado\.egstore").Folder(@"D:\Jogos\Steam\steamapps\common\X\.egstore")
                .Sized(@"D:\Jogos\Steam\steamapps\common\X\x.exe", 1).Folder(@"D:\Secreto").Block(@"D:\Secreto")
                // From a real report: part of the launcher, not a game.
                .Folder(@"C:\Program Files (x86)\Epic Games\Epic Online Services\.egstore").Sized(@"C:\Program Files (x86)\Epic Games\Epic Online Services\EOS.exe", 1);
            pc.Drives.Add(@"D:\");
            var report = Detect(new Epic(), pc);
            Names(report, "Celeste");
            True(report.Leftovers.Single().Name == "Apagado", "resto separado");
        }

        public static void Epic_says_where_it_looked_when_it_finds_nothing()
        {
            var report = Detect(new Epic(), new FakeSystem());
            Noted(report, @"Epic\EpicGamesLauncher\Data\Manifests");
            Noted(report, "LauncherInstalled.dat");
            Noted(report, ".egstore");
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
            var pc = new FakeSystem().Sized(@"D:\GOG\Witcher 3\bin\x64\witcher3.exe", 1)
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
            var pc = new FakeSystem().Sized(@"D:\Uplay\Far Cry 5\bin\FarCry5.exe", 1).Sized(client + @"\games\Anno 1800\Bin\Win64\Anno1800.exe", 1)
                .Reg(M32, @"SOFTWARE\Ubisoft\Launcher", "InstallDir", client + "\\")
                .Reg(M32, @"SOFTWARE\Ubisoft\Launcher\Installs\1803", "InstallDir", "D:/Uplay/Far Cry 5/")
                .Reg(M32, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Uplay Install 1803", "DisplayName", "Far Cry® 5");
            Names(Detect(new Ubisoft(), pc), "Anno 1800", "Far Cry® 5");
        }

        public static void Ubisoft_leftover_of_Far_Cry_3_is_not_a_game()
        {
            const string client = @"D:\Jogos\Ubisoft\Ubisoft Game Launcher";
            var pc = new FakeSystem().Reg(M32, @"SOFTWARE\Ubisoft\Launcher", "InstallDir", client)
                .Reg(M32, @"SOFTWARE\Ubisoft\Launcher\Installs\46", "InstallDir", client + "/games/Far Cry 3/")
                .Sized(client + @"\games\Far Cry 3\data_win32\resto.dat", 50).Sized(client + @"\games\Far Cry 3\Support\vcredist_x86.exe", 5)
                .Sized(client + @"\games\Anno 1800\Bin\Win64\Anno1800.exe", 9);
            var report = Detect(new Ubisoft(), pc);
            Names(report, "Anno 1800");
            Noted(report, "Far Cry 3 já não está instalado");
            var plan = Plan(pc);
            True(plan.Items.Count == 1 && plan.Items[0].Kind == CleanupKind.Leftovers && !plan.Items[0].Suggested &&
                 plan.Items[0].Path == client + @"\games\Far Cry 3" && plan.Items[0].Size == 55, string.Join(" | ", plan.Items.Select(i => i.Path)));
        }

        public static void A_leftover_that_holds_another_game_is_never_offered()
        {
            var game = new LauncherReport("A");
            game.Add("Jogo", @"D:\Jogos\Tudo\Jogo");
            var other = new LauncherReport("B");
            var pc = new FakeSystem().Sized(@"D:\Jogos\Tudo\Jogo\dados.bin", 5);
            other.AddIfInstalled(pc, "Tudo", @"D:\Jogos\Tudo");
            True(other.Leftovers.Count == 1 && CleanupPlanner.Build(pc, new[] { game, other }).Items.Count == 0, "pasta com outro jogo");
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
            True(reports.All(r => r.Status == LauncherStatus.NotInstalled && (r.Notes.Count == 0 || r.Launcher == "Epic Games")),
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

        // Cleaning rules: games that the old program damaged, as reported on GitHub

        public static void Keeps_Deathsmiles_default_exe_issue_70()
        {
            var pc = CleanPc("Deathsmiles");
            pc.Sized(Common + @"Deathsmiles\default.exe", 9).Sized(Common + @"Deathsmiles\_CommonRedist\DirectX\Jun2010\Apr2005_d3dx9_25_x64.cab", 5);
            Marked(Plan(pc), @"Deathsmiles\_CommonRedist\DirectX\Jun2010\Apr2005_d3dx9_25_x64.cab");
        }

        public static void Keeps_games_whose_names_contain_old_keywords()
        {
            foreach (var name in new[] { "Marvel's Spider-Man Miles Morales", "VHS Color Retro Racer Miles Challenge",
                "Tech Support Error Unknown", "Installer Simulator", "Redist", "DirectX" })
            {
                var pc = CleanPc(name);
                pc.Sized(Common + name + @"\Jogo.exe", 9).Sized(Common + name + @"\setup.exe", 9)
                    .Sized(Common + name + @"\dados\sons.cab", 9).Sized(Common + name + @"\vcredist_x64.exe", 9);
                Marked(Plan(pc));
            }
        }

        public static void Keeps_Penumbra_whose_game_lives_in_a_redist_folder_issues_32_and_51()
        {
            const string game = "Penumbra Black Plague";
            var pc = CleanPc(game);
            foreach (var file in new[] { "Penumbra.exe", @"sounds\a.ogg", "OpenAL32.dll", "resources.cfg" })
                pc.Sized(Common + game + @"\redist\" + file, 9);
            pc.Sized(Common + game + @"\redist\oalinst.exe", 5);
            Marked(Plan(pc), game + @"\redist\oalinst.exe");
        }

        public static void Keeps_Left_4_Dead_2_add_on_support_and_EA_help_files_issue_45()
        {
            var pc = CleanPc("left 4 dead 2 Add-on Support");
            pc.Sized(Common + @"left 4 dead 2 Add-on Support\bin\vpk.exe", 9)
                .Sized(Common + @"left 4 dead 2 Add-on Support\Support\EA Help\en-us.html", 9)
                .Sized(Common + @"left 4 dead 2 Add-on Support\Support\eula.rtf", 9)
                .Sized(Common + @"left 4 dead 2 Add-on Support\Support\vcredist_x86.exe", 5);
            Marked(Plan(pc), @"left 4 dead 2 Add-on Support\Support\vcredist_x86.exe");
        }

        public static void Keeps_Assassins_Creed_videos_from_Ubisoft_issue_52()
        {
            const string client = @"C:\Program Files (x86)\Ubisoft\Ubisoft Game Launcher";
            const string game = client + @"\games\Assassin's Creed";
            var pc = new FakeSystem().Reg(M32, @"SOFTWARE\Ubisoft\Launcher", "InstallDir", client)
                .Sized(game + @"\AssassinsCreed_Dx9.exe", 9).Sized(game + @"\Videos\intro.bik", 9).Sized(game + @"\Support\Videos\intro.bik", 9).Sized(game + @"\Support\manual.pdf", 9)
                .Sized(game + @"\Support\DirectX\DXSETUP.exe", 5);
            var plan = Plan(pc);
            True(plan.Items.Count == 1 && plan.Items[0].Path.EndsWith("DXSETUP.exe"), string.Join(" | ", plan.Items.Select(i => i.Path)));
        }

        public static void Keeps_GTA_V_social_club_installer_issue_53()
        {
            var pc = CleanPc("Grand Theft Auto V");
            pc.Sized(Common + @"Grand Theft Auto V\Installers\Social-Club-Setup.exe", 9)
                .Sized(Common + @"Grand Theft Auto V\Installers\Rockstar-Games-Launcher.exe", 9)
                .Sized(Common + @"Grand Theft Auto V\GTA5.exe", 9)
                .Sized(Common + @"Grand Theft Auto V\Installers\vcredist_x64.exe", 5);
            Marked(Plan(pc), @"Grand Theft Auto V\Installers\vcredist_x64.exe");
        }

        public static void Marks_the_real_directx_files_of_The_Talos_Principle_but_not_its_script_issue_18()
        {
            const string folder = @"The Talos Principle\_CommonRedist\DirectX\Jun2010\";
            var installers = new[] { "Apr2006_MDX1_x86_Archive.cab", "APR2007_xinput_x64.cab", "Aug2009_D3DCompiler_42_x86.cab",
                "DEC2006_XACT_x64.cab", "DSETUP.dll", "dsetup32.dll", "dxdllreg_x86.cab", "DXSETUP.exe", "dxupdate.cab",
                "Feb2010_X3DAudio_x86.cab", "Mar2009_XAudio_x64.cab", "Oct2005_xinput_x86.cab" };
            var pc = CleanPc("The Talos Principle");
            foreach (var file in installers.Concat(new[] { "installscript.vdf" })) pc.Sized(Common + folder + file, 5);
            Marked(Plan(pc), installers.Select(f => folder + f).ToArray());
        }

        public static void A_game_never_opened_is_not_suggested()
        {
            var pc = SteamPc("\"libraryfolders\"\n{\n}\n");
            pc.File(SteamRoot + @"\steamapps\appmanifest_1.acf", "\"AppState\"{\"appid\" \"1\" \"name\" \"Novo\" \"installdir\" \"Novo\" \"LastPlayed\" \"0\"}")
                .Sized(Common + @"Novo\_CommonRedist\vcredist\2015\vc_redist.x64.exe", 7);
            var plan = Plan(pc);
            True(plan.Items.Count == 1 && !plan.Items[0].Suggested && plan.SuggestedSize == 0 && plan.ReviewSize == 7, "só para rever");
        }

        // Cleaning rules: what should be found

        public static void Finds_known_installers_deep_inside_a_game()
        {
            var found = new[]
            {
                @"Jogo\_CommonRedist\vcredist\2012\vcredist_x86.exe", @"Jogo\_CommonRedist\vcredist\2022\VC_redist.x64.exe",
                @"Jogo\_CommonRedist\DotNet\4.0\dotNetFx40_Full_x86_x64.exe", @"Jogo\_CommonRedist\DotNet\4.7\NDP47-KB3186497-x86-x64-AllOS-ENU.exe",
                @"Jogo\_CommonRedist\PhysX\9.12\PhysX-9.12.1031-SystemSoftware.msi", @"Jogo\_CommonRedist\XNA\4.0\xnafx40_redist.msi",
                @"Jogo\Engine\Extras\Redist\en-us\UE4PrereqSetup_x64.exe", @"Jogo\Engine\Extras\Redist\en-us\UEPrereqSetup_x64.exe"
            };
            var kept = new[]
            {
                @"Jogo\vcredist_x64.exe", @"Jogo\_CommonRedist\vcredist\2012\vcredist_x86.exe.bak", @"Jogo\_CommonRedist\meu_vcredist_x86_mod.exe",
                @"Jogo\Redist\Jogo.exe", @"Jogo\Redist\dados.cab", @"Jogo\PhysX\PhysXCore.dll", @"Jogo\Support\Setup.exe",
                @"Jogo\_CommonRedist\EasyAntiCheat\EasyAntiCheat_Setup.exe", @"Jogo\bin\dxcompiler.dll"
            };
            var pc = CleanPc("Jogo");
            foreach (var file in found.Concat(kept)) pc.Sized(Common + file, 3);
            Marked(Plan(pc), found);
        }

        public static void Ea_installers_are_only_for_review()
        {
            var pc = new FakeSystem();
            EaGame(pc, @"C:\Program Files\EA Games\Battlefield");
            pc.Sized(@"C:\Program Files\EA Games\Battlefield\__Installer\vc\vc2015\redist\vc_redist.x64.exe", 5)
                .Sized(@"C:\Program Files\EA Games\Battlefield\__Installer\Touchup.exe", 5);
            var plan = Plan(pc);
            True(plan.Items.Count == 1 && !plan.Items[0].Suggested, "um ficheiro, para rever");
        }

        public static void Finds_steam_caches_downloads_and_leftovers()
        {
            const string apps = SteamRoot + @"\steamapps\";
            var pc = CleanPc("Jogo");
            pc.Sized(Common + @"Jogo\Jogo.exe", 50).Sized(apps + @"shadercache\1\fozpipelinesv4\a.foz", 3 << 20)
                .Sized(apps + @"shadercache\999\a.foz", 2 << 20).Sized(apps + @"shadercache\5\a.foz", 1000).Sized(apps + @"downloading\1\x", 20).Sized(apps + @"downloading\state_1_2.patch", 5)
                .Sized(Common + @"Jogo Antigo\save.dat", 30).Sized(Common + @"Steamworks Shared\_CommonRedist\vcredist\2012\vcredist_x86.exe", 40)
                .Sized(Common + @"Steam Controller Configs\a.vdf", 5).Folder(Common + "Pasta Vazia")
                .Sized(apps + @"workshop\content\1\5\mod.vpk", 60).Sized(apps + @"workshop\content\999\5\mod.vpk", 70)
                // Controller layouts, found in a real report: they belong to Steam.
                .Sized(apps + @"workshop\content\241100\7\layout.bin", 80);
            var plan = Plan(pc);
            var actual = plan.Items.Select(i => i.Kind + " " + i.Path.Substring(apps.Length) + " " + i.Size + (i.Suggested ? " s" : " r")).OrderBy(x => x, StringComparer.Ordinal);
            var expected = new[] { @"Downloads downloading\1 20 r", @"Leftovers common\Jogo Antigo 30 r", @"Leftovers workshop\content\999 70 r",
                @"ShaderCache shadercache\1 3145728 s", @"ShaderCache shadercache\999 2097152 s" };
            True(actual.SequenceEqual(expected), string.Join(" | ", actual));
        }

        public static void Does_not_call_anything_a_leftover_when_steam_cannot_be_fully_read()
        {
            // The same folder is a leftover with a healthy Steam and must be ignored in each broken case.
            Func<FakeSystem, bool> leftover = pc => Plan(pc.Sized(Common + @"Outro\x", 5)).Items.Any(i => i.Kind == CleanupKind.Leftovers);
            True(leftover(CleanPc("Jogo")), "com tudo legível é um resto");
            True(!leftover(CleanPc("Jogo").File(SteamRoot + @"\steamapps\appmanifest_2.acf", "\"AppState\"{\"appid\" \"2\"")), "registo cortado");
            var blocked = SteamRoot + @"\steamapps\appmanifest_2.acf";
            True(!leftover(CleanPc("Jogo").File(blocked, "x").Block(blocked)), "registo bloqueado");
            var missing = SteamPc("\"libraryfolders\"{\"1\"{\"path\" \"G:\\\\Steam\"}}");
            SteamGame(missing, SteamRoot, "1", "Jogo");
            True(!leftover(missing), "disco desligado");
            var damaged = SteamPc("lixo");
            SteamGame(damaged, SteamRoot, "1", "Jogo");
            True(!leftover(damaged), "lista danificada");
        }

        public static void Never_follows_links_out_of_a_game()
        {
            var pc = CleanPc("Jogo");
            pc.Link(Common + @"Jogo\Redist").Sized(Common + @"Jogo\Redist\vcredist_x64.exe", 5)
                .Link(SteamRoot + @"\steamapps\shadercache\1").Sized(SteamRoot + @"\steamapps\shadercache\1\a", 5);
            Marked(Plan(pc));
        }

        public static void Survives_a_folder_without_access_and_leaves_xbox_alone()
        {
            var pc = CleanPc("Jogo");
            pc.Sized(Common + @"Jogo\Redist\vcredist_x64.exe", 5).Folder(Common + @"Jogo\Segredo").Block(Common + @"Jogo\Segredo")
                .Sized(@"C:\XboxGames\Halo\Content\Redist\vcredist_x64.exe", 5);
            var plan = Plan(pc);
            Marked(plan, @"Jogo\Redist\vcredist_x64.exe");
            True(plan.Notes.Any(n => n.Contains("Segredo")) && plan.Notes.Any(n => n.Contains("Xbox")), string.Join(" | ", plan.Notes));
        }

        public static void Leftovers_with_saves_or_mods_are_set_apart()
        {
            var pc = CleanPc("Jogo");
            pc.Sized(Common + @"XCom UFO Defense\XCOM\GAME_1\SAVEINFO.DAT", 5).Sized(Common + @"skyrim\Data\a.ess", 5)
                .Sized(Common + @"Com Pasta\Profiles\1.dat", 5).Sized(Common + @"Fallout 4\Mods\x.esp", 5)
                .Sized(Common + @"Ambos\mods\x", 5).Sized(Common + @"Ambos\saves\y", 5)
                .Sized(Common + @"Saves\log.txt", 5).Sized(Common + @"Dead Cells\log.txt", 5);
            var plan = Plan(pc);
            Func<LeftoverContents, string> names = c => string.Join(",", plan.Items.Where(i => i.Contents == c).Select(i => i.Owner).OrderBy(n => n, StringComparer.Ordinal));
            True(names(LeftoverContents.Saves) == "Ambos,Com Pasta,XCom UFO Defense,skyrim", names(LeftoverContents.Saves));
            True(names(LeftoverContents.Mods) == "Fallout 4", names(LeftoverContents.Mods));
            True(names(LeftoverContents.None) == "Dead Cells,Saves", names(LeftoverContents.None));
            True(plan.Items.All(i => !i.Suggested), "nenhum resto é sugerido");
        }

        // Cleaning itself

        public static void Cleaning_moves_only_what_was_chosen()
        {
            var pc = CleaningPc();
            var plan = Plan(pc);
            var bin = new FakeBin(pc);
            var result = CleanupRunner.Run(pc, plan.Items.Where(i => i.Owner == "Antigo" || i.Path.EndsWith("vcredist_x64.exe")), Plan(pc), bin);
            True(result.Moved == 2 && result.MovedSize == 12 && result.Problems.Count == 0, string.Join(" | ", result.Problems));
            True(bin.Moved.OrderBy(p => p).SequenceEqual(new[] { Common + "Antigo", Common + @"Jogo\Redist\vcredist_x64.exe" }), string.Join(" | ", bin.Moved));
            True(pc.FileExists(Common + @"Jogo\Jogo.exe") && pc.FileExists(Common + @"Jogo\Redist\oalinst.exe"), "o resto fica");
        }

        public static void Cleaning_leaves_alone_what_changed_since_the_search()
        {
            var pc = CleaningPc();
            var chosen = Plan(pc).Items.ToList();
            // The old game is installed again and one installer is replaced by a different file.
            pc.File(SteamRoot + @"\steamapps\appmanifest_2.acf", "\"AppState\"{\"appid\" \"2\" \"name\" \"Antigo\" \"installdir\" \"Antigo\"}")
                .Sized(Common + @"Jogo\Redist\vcredist_x64.exe", 6);
            var bin = new FakeBin(pc);
            var result = CleanupRunner.Run(pc, chosen, Plan(pc), bin);
            True(bin.Moved.SequenceEqual(new[] { Common + @"Jogo\Redist\oalinst.exe" }), string.Join(" | ", bin.Moved));
            True(result.Moved == 1 && result.Problems.Count == 2, string.Join(" | ", result.Problems));
        }

        public static void Cleaning_reports_failures_and_carries_on()
        {
            var pc = CleaningPc();
            var plan = Plan(pc);
            var refused = CleanupRunner.Run(pc, plan.Items, plan, new FakeBin(pc) { Refuse = "vcredist" });
            True(refused.Moved == 2 && refused.Problems.Count == 1 && refused.Problems[0].Contains("em uso"), string.Join(" | ", refused.Problems));
            pc = CleaningPc();
            plan = Plan(pc);
            var ignored = CleanupRunner.Run(pc, plan.Items, plan, new FakeBin(pc) { Ignore = true });
            True(ignored.Moved == 0 && ignored.MovedSize == 0 && ignored.Problems.Count == 3, "não diz que moveu o que ainda lá está");
        }

        public static void Cleaning_never_passes_a_dangerous_path_to_windows()
        {
            foreach (var path in new[] { null, "", @"C:\", @"D:\Jogos", @"Jogos\a\b", @"\\servidor\a\b\c", @"D:\Jogos\*\a", @"D:\a\..\b\c",
                @"D:\Jogos\a\", "D:\\a\\b\\c\0D:\\x", @"D:\a\b?\c" })
            {
                var pc = new FakeSystem();
                var bin = new FakeBin(pc);
                var plan = new CleanupPlan();
                var item = new CleanupItem(CleanupKind.Leftovers, "x", path, true, 5, "x");
                plan.Add(item);
                CleanupRunner.Run(pc, new[] { item }, plan, bin);
                True(bin.Moved.Count == 0, "aceitou " + path);
            }
        }

        public static void The_report_is_readable()
        {
            var pc = CleanPc("Jogo");
            pc.Sized(Common + @"Jogo\Redist\vcredist_x64.exe", 3 << 20);
            var reports = new LauncherScanner(pc).Scan();
            var text = ReportText.Build(reports, null, CleanupPlanner.Build(pc, reports));
            True(text.Contains("Sugerido: 3 MB") && text.Contains("vcredist_x64.exe"), text);
            True(ReportText.Size(23L * (1 << 30) / 10) == "2,3 GB", ReportText.Size(23L * (1 << 30) / 10));
        }

        // Helpers

        /// <summary>A game with two installers and the remains of another one.</summary>
        private static FakeSystem CleaningPc() => CleanPc("Jogo").Sized(Common + @"Jogo\Jogo.exe", 9)
            .Sized(Common + @"Jogo\Redist\vcredist_x64.exe", 5).Sized(Common + @"Jogo\Redist\oalinst.exe", 3)
            .Sized(Common + @"Antigo\log.txt", 7);

        private sealed class FakeBin : IRecycleBin
        {
            private readonly FakeSystem pc;

            public FakeBin(FakeSystem pc)
            {
                this.pc = pc;
            }

            public List<string> Moved { get; } = new List<string>();
            public string Refuse { get; set; }
            public bool Ignore { get; set; }

            public void Recycle(string path)
            {
                if (Refuse != null && path.Contains(Refuse)) throw new System.IO.IOException("em uso");
                if (Ignore) return;
                Moved.Add(path);
                pc.Remove(path);
            }
        }

        private static FakeSystem CleanPc(string game)
        {
            var pc = SteamPc("\"libraryfolders\"\n{\n}\n");
            SteamGame(pc, SteamRoot, "1", game);
            return pc;
        }

        private static CleanupPlan Plan(ISystemView system) => CleanupPlanner.Build(system, new LauncherScanner(system).Scan());

        /// <summary>Exactly these files, given relative to steamapps\common, and nothing else.</summary>
        private static void Marked(CleanupPlan plan, params string[] expected)
        {
            var actual = plan.Items.Select(i => i.Path).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
            True(actual.SequenceEqual(expected.Select(p => Common + p).OrderBy(p => p, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase),
                "marcado: " + string.Join(" | ", actual));
        }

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
