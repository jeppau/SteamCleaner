using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using SteamCleaner.Core.Cleanup;

namespace SteamCleaner.Core.Launchers
{
    /// <summary>
    ///     Epic keeps its records in more than one place and the registry may point at a folder that is gone,
    ///     so every known place is read. If none knows a game, the drives are searched for the .egstore folder
    ///     that Epic puts inside each game.
    /// </summary>
    public sealed class Epic : ILauncher
    {
        private const string Marker = ".egstore";
        private const int SearchDepth = 4;

        private static readonly string[] NeverSearched =
        {
            "Windows", "Windows.old", "ProgramData", "Users", "Recovery", "System Volume Information", "WindowsApps",
            "PerfLogs", "steamapps", "XboxGames"
        };

        public string Name => "Epic Games";

        public void Detect(ISystemView system, LauncherReport report)
        {
            report.Installed = new[] { RegistryRoot.Machine32, RegistryRoot.Machine64, RegistryRoot.CurrentUser }
                .Any(r => system.GetRegistrySubKeys(r, @"SOFTWARE\Epic Games").Count > 0);

            foreach (var folder in ManifestFolders(system)) ReadManifests(system, folder, report);
            ReadInstalledList(system,
                WinPath.Combine(system.ProgramData, "Epic", "UnrealEngineLauncher", "LauncherInstalled.dat"), report);

            if (report.Games.Count > 0) return;
            foreach (var drive in system.GetDrives()) Search(system, drive, report, 1);
            report.Note(report.Games.Count > 0
                ? "Os registos da Epic não tinham jogos; encontrei estes pela pasta " + Marker + "."
                : "Também procurei nos discos pastas com " + Marker + ", sem resultado.");
            if (report.Games.Count > 0) report.Installed = true;
        }

        private static IEnumerable<string> ManifestFolders(ISystemView system)
        {
            const string launcher = @"SOFTWARE\Epic Games\EpicGamesLauncher";
            var folders = new List<string>
            {
                WinPath.Combine(system.ProgramData, "Epic", "EpicGamesLauncher", "Data", "Manifests"),
                WinPath.Normalize(system.GetRegistryValue(RegistryRoot.CurrentUser, @"SOFTWARE\Epic Games\EOS", "ModSdkMetadataDir"))
            };
            foreach (var root in new[] { RegistryRoot.Machine32, RegistryRoot.Machine64, RegistryRoot.CurrentUser })
            {
                var data = WinPath.Normalize(system.GetRegistryValue(root, launcher, "AppDataPath"));
                if (data != null) folders.Add(WinPath.Combine(data, "Manifests"));
            }
            return folders.Where(f => f != null).Distinct(StringComparer.OrdinalIgnoreCase);
        }

        private static void ReadManifests(ISystemView system, string folder, LauncherReport report)
        {
            if (!system.DirectoryExists(folder))
            {
                report.Note("Não existe: " + folder);
                return;
            }
            report.Installed = true;
            IReadOnlyList<string> files;
            try
            {
                files = system.GetFiles(folder, ".item");
            }
            catch (Exception e) when (LauncherScanner.IsReadProblem(e))
            {
                report.Note("Sem acesso a " + folder + ": " + e.Message);
                return;
            }
            report.Note("Lista da Epic: " + folder + " (" + files.Count + ")");

            foreach (var file in files)
            {
                try
                {
                    var manifest = ReadJson<Manifest>(system, file);
                    // Add-ons have a manifest of their own that points at the main game's folder.
                    var isAddOn = !string.IsNullOrEmpty(manifest.MainGameAppName) &&
                                  !string.Equals(manifest.MainGameAppName, manifest.AppName,
                                      StringComparison.OrdinalIgnoreCase);
                    var path = WinPath.Normalize(manifest.InstallLocation);
                    if (path == null || isAddOn || IsUnrealEngine(manifest.AppName)) continue;
                    if (system.DirectoryExists(path)) report.Add(manifest.DisplayName, path);
                    else report.Note("Pasta não encontrada: " + manifest.DisplayName + " (" + path + ")");
                }
                catch (Exception e) when (LauncherScanner.IsReadProblem(e))
                {
                    report.Note("Não consegui ler " + WinPath.Name(file) + ": " + e.Message);
                }
            }
        }

        private static void ReadInstalledList(ISystemView system, string file, LauncherReport report)
        {
            if (!system.FileExists(file))
            {
                report.Note("Não existe: " + file);
                return;
            }
            report.Installed = true;
            try
            {
                var entries = ReadJson<InstalledList>(system, file).InstallationList ?? new List<InstalledEntry>();
                report.Note("Lista da Epic: " + file + " (" + entries.Count + ")");
                foreach (var entry in entries)
                {
                    var path = WinPath.Normalize(entry.InstallLocation);
                    // This list has no readable names, so the folder's name is used.
                    if (path != null && !IsUnrealEngine(entry.AppName) && system.DirectoryExists(path))
                        report.AddIfInstalled(system, null, path);
                }
            }
            catch (Exception e) when (LauncherScanner.IsReadProblem(e))
            {
                report.Note("Não consegui ler " + WinPath.Name(file) + ": " + e.Message);
            }
        }

        private static void Search(ISystemView system, string folder, LauncherReport report, int depth)
        {
            IReadOnlyList<string> children;
            try
            {
                children = system.GetDirectories(folder);
            }
            catch (Exception e) when (LauncherScanner.IsReadProblem(e))
            {
                return;
            }
            foreach (var child in children)
            {
                var name = WinPath.Name(child);
                if (name.StartsWith("$", StringComparison.Ordinal) ||
                    NeverSearched.Contains(name, StringComparer.OrdinalIgnoreCase) || system.IsLinkSafe(child)) continue;
                if (system.DirectoryExists(WinPath.Combine(child, Marker))) report.AddIfInstalled(system, null, child);
                else if (depth < SearchDepth) Search(system, child, report, depth + 1);
            }
        }

        /// <summary>The engine's own installers are parts it copies into games, so it is not treated as a game.</summary>
        private static bool IsUnrealEngine(string appName)
            => appName != null && appName.StartsWith("UE_", StringComparison.OrdinalIgnoreCase);

        private static T ReadJson<T>(ISystemView system, string file)
        {
            // Epic writes UTF-16 when a name has accents and plain text otherwise; the parser wants plain UTF-8.
            string text;
            using (var reader = new StreamReader(new MemoryStream(system.ReadFile(file)), Encoding.UTF8, true))
                text = reader.ReadToEnd();
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(text)))
                return (T) new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
        }

        [DataContract]
        private sealed class Manifest
        {
            [DataMember] public string DisplayName = null;
            [DataMember] public string InstallLocation = null;
            [DataMember] public string AppName = null;
            [DataMember] public string MainGameAppName = null;
        }

        [DataContract]
        private sealed class InstalledList
        {
            [DataMember] public List<InstalledEntry> InstallationList = null;
        }

        [DataContract]
        private sealed class InstalledEntry
        {
            [DataMember] public string InstallLocation = null;
            [DataMember] public string AppName = null;
        }
    }
}
