using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SteamCleaner.Core.Launchers
{
    /// <summary>
    ///     The EA app encrypts its list of games, so they are recognised by the file every EA game carries
    ///     (__Installer\installerdata.xml), looking wherever Windows or the EA app say games were installed.
    /// </summary>
    public sealed class Ea : ILauncher
    {
        private static readonly RegistryRoot[] Machine = { RegistryRoot.Machine64, RegistryRoot.Machine32 };

        private static readonly string[] UsualFolders =
        {
            @"Program Files\EA Games", @"Program Files (x86)\EA Games", @"Program Files\Origin Games",
            @"Program Files (x86)\Origin Games", "EA Games", "Origin Games", @"Games\EA Games", @"Jogos\EA Games"
        };

        public string Name => "EA (EA App e Origin)";

        public void Detect(ISystemView system, LauncherReport report)
        {
            var settings = WinPath.Combine(system.LocalAppData, "Electronic Arts", "EA Desktop");
            report.Installed = system.DirectoryExists(WinPath.Combine(system.ProgramData, "EA Desktop")) ||
                               system.DirectoryExists(settings) ||
                               Machine.Any(m => system.GetRegistryValue(m, @"SOFTWARE\Origin", "ClientPath") != null);

            var parents = new List<string>();
            foreach (var candidate in FromRegistry(system).ToList())
            {
                if (!IsEaGame(system, candidate)) continue;
                report.Add(GameName(system, candidate), candidate);
                parents.Add(WinPath.Parent(candidate));
            }

            parents.AddRange(ConfiguredFolders(system, settings, report));
            parents.AddRange(system.GetDrives().SelectMany(d => UsualFolders.Select(f => WinPath.Combine(d, f))));

            foreach (var parent in parents.Where(p => p != null).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                // Never sweep a whole drive or another store's library.
                if (WinPath.IsRoot(parent) || parent.EndsWith(@"steamapps\common", StringComparison.OrdinalIgnoreCase))
                    continue;
                try
                {
                    foreach (var folder in system.GetDirectories(parent).Where(f => IsEaGame(system, f)))
                        report.Add(GameName(system, folder), folder);
                }
                catch (Exception e) when (LauncherScanner.IsReadProblem(e))
                {
                    report.Note("Sem acesso a " + parent + ": " + e.Message);
                }
            }

            if (report.Games.Count > 0) report.Installed = true;
            else if (report.Installed)
                report.Note("Não há jogos da EA no registo do Windows nem nas pastas habituais.");
        }

        private static bool IsEaGame(ISystemView system, string folder)
            => folder != null && system.FileExists(WinPath.Combine(folder, "__Installer", "installerdata.xml"));

        /// <summary>Games register as SOFTWARE\studio\game; the studio varies (EA Games, BioWare, Respawn...).</summary>
        private static IEnumerable<string> FromRegistry(ISystemView system)
        {
            foreach (var machine in Machine)
            foreach (var studio in system.GetRegistrySubKeys(machine, "SOFTWARE"))
            {
                if (studio.Equals("Microsoft", StringComparison.OrdinalIgnoreCase) ||
                    studio.Equals("Classes", StringComparison.OrdinalIgnoreCase) ||
                    studio.Equals("Wow6432Node", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var game in system.GetRegistrySubKeys(machine, "SOFTWARE\\" + studio))
                {
                    var path = system.GetRegistryValue(machine, "SOFTWARE\\" + studio + "\\" + game, "Install Dir");
                    if (path != null) yield return WinPath.Normalize(path);
                }
            }

            foreach (var entry in UninstallEntries.ByPublisher(system, "Electronic Arts")) yield return entry.Value;
        }

        private static List<string> ConfiguredFolders(ISystemView system, string settings, LauncherReport report)
        {
            const string key = "user.downloadinplacedir=";
            var folders = new List<string>();
            try
            {
                foreach (var file in system.GetFiles(settings, ".ini"))
                foreach (var line in Encoding.UTF8.GetString(system.ReadFile(file)).Split('\r', '\n'))
                {
                    if (!line.Trim().StartsWith(key, StringComparison.OrdinalIgnoreCase)) continue;
                    var folder = WinPath.Normalize(line.Trim().Substring(key.Length));
                    if (folder == null) continue;
                    report.Note("Pasta de jogos definida na EA App: " + folder);
                    folders.Add(folder);
                }
            }
            catch (Exception e) when (LauncherScanner.IsReadProblem(e))
            {
                report.Note("Não consegui ler as definições da EA App: " + e.Message);
            }
            return folders;
        }

        private static string GameName(ISystemView system, string folder)
        {
            // Folder names are readable for EA games; the uninstall list has the full title when there is one.
            return UninstallEntries.ByPublisher(system, "Electronic Arts")
                .Where(e => string.Equals(e.Value, WinPath.Normalize(folder), StringComparison.OrdinalIgnoreCase))
                .Select(e => e.Key).FirstOrDefault() ?? WinPath.Name(folder);
        }
    }
}
