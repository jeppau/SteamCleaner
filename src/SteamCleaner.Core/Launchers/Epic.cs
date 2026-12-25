using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using SteamCleaner.Core.Cleanup;

namespace SteamCleaner.Core.Launchers
{
    /// <summary>
    ///     The launcher released in December 2026 keeps its games in %LOCALAPPDATA%\com.epicgames.eglv2 and deletes
    ///     the records of the old one, so both generations are read. If none knows a game, the drives are searched
    ///     for the .egstore folder that Epic puts inside each game.
    /// </summary>
    public sealed class Epic : ILauncher
    {
        private const string Marker = ".egstore";
        private const int SearchDepth = 4;

        private static readonly string[] NeverSearched =
        {
            "Windows", "Windows.old", "ProgramData", "Users", "Recovery", "System Volume Information", "WindowsApps",
            "PerfLogs", "steamapps", "XboxGames",
            // A part of the launcher that is packed like a game.
            "Epic Online Services"
        };

        public string Name => "Epic Games";

        public void Detect(ISystemView system, LauncherReport report)
        {
            report.Installed = new[] { RegistryRoot.Machine32, RegistryRoot.Machine64, RegistryRoot.CurrentUser }
                .Any(r => system.GetRegistrySubKeys(r, @"SOFTWARE\Epic Games").Count > 0);

            var missing = new List<string>();
            ReadNewLauncher(system, WinPath.Combine(system.LocalAppData, "com.epicgames.eglv2"), report, missing);
            foreach (var folder in ManifestFolders(system)) ReadManifests(system, folder, report, missing);
            ReadInstalledList(system,
                WinPath.Combine(system.ProgramData, "Epic", "UnrealEngineLauncher", "LauncherInstalled.dat"), report, missing);

            if (report.Games.Count > 0) return;
            foreach (var place in missing) report.Note("Não existe: " + place);
            foreach (var drive in system.GetDrives()) Search(system, drive, report, 1);
            report.Note(report.Games.Count > 0
                ? "Os registos da Epic não tinham jogos; encontrei estes pela pasta " + Marker + "."
                : "Também procurei nos discos pastas com " + Marker + ", sem resultado.");
            if (report.Games.Count > 0) report.Installed = true;
        }

        /// <summary>
        ///     installations.jsonl is a log: a header, then one line each time an install changes. The last line of
        ///     an install is how it stands now. Titles are in a separate cache.
        /// </summary>
        private static void ReadNewLauncher(ISystemView system, string root, LauncherReport report, List<string> missing)
        {
            var file = WinPath.Combine(root, "installations.jsonl");
            if (!system.FileExists(file))
            {
                missing.Add(file);
                return;
            }
            report.Installed = true;
            var installs = new Dictionary<string, Install>();
            try
            {
                foreach (var line in ReadText(system, file).Split('\n').Where(l => l.Trim().Length > 0))
                {
                    try
                    {
                        var install = ParseJson<Install>(line);
                        if (install.installationId != null) installs[install.installationId] = install;
                    }
                    catch (Exception e) when (LauncherScanner.IsReadProblem(e))
                    {
                        // The launcher may be writing the last line at this moment.
                    }
                }
            }
            catch (Exception e) when (LauncherScanner.IsReadProblem(e))
            {
                report.Note("Não consegui ler " + file + ": " + e.Message);
                return;
            }

            var current = installs.Values.Where(i => !i.deleted && !i.removed).ToList();
            report.Note("Lista da Epic: " + file + " (" + current.Count + ")");
            var titles = ReadTitles(system, WinPath.Combine(root, "cache", "prod", "catalog-cache.json"), report);
            foreach (var install in current)
            {
                var path = WinPath.Normalize(install.dir);
                if (path == null || IsUnrealEngine(install.artifactId) ||
                    NeverSearched.Contains(WinPath.Name(path), StringComparer.OrdinalIgnoreCase)) continue;
                titles.TryGetValue(install.@namespace + "/" + install.itemId, out var title);
                // Listed even without a program inside: it may still be downloading.
                if (system.DirectoryExists(path)) report.Add(title, path);
                else report.Note("Pasta não encontrada: " + (title ?? install.artifactId) + " (" + path + ")");
            }
        }

        private static Dictionary<string, string> ReadTitles(ISystemView system, string file, LauncherReport report)
        {
            var titles = new Dictionary<string, string>();
            if (!system.FileExists(file)) return titles;
            try
            {
                var data = Encoding.UTF8.GetBytes(ReadText(system, file));
                using (var reader = JsonReaderWriterFactory.CreateJsonReader(data, XmlDictionaryReaderQuotas.Max))
                {
                    var items = XElement.Load(reader).Element("items");
                    foreach (var item in items?.Elements().Select(e => e.Element("item")).Where(i => i != null) ??
                                         Enumerable.Empty<XElement>())
                    {
                        var title = item.Element("title")?.Value;
                        if (!string.IsNullOrWhiteSpace(title))
                            titles[item.Element("namespace")?.Value + "/" + item.Element("id")?.Value] = title;
                    }
                }
            }
            catch (Exception e) when (LauncherScanner.IsReadProblem(e) || e is XmlException)
            {
                report.Note("Não consegui ler os nomes dos jogos da Epic; usei os das pastas.");
            }
            return titles;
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

        private static void ReadManifests(ISystemView system, string folder, LauncherReport report, List<string> missing)
        {
            if (!system.DirectoryExists(folder))
            {
                missing.Add(folder);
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

        private static void ReadInstalledList(ISystemView system, string file, LauncherReport report, List<string> missing)
        {
            if (!system.FileExists(file))
            {
                missing.Add(file);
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

        private static T ReadJson<T>(ISystemView system, string file) where T : class
            => ParseJson<T>(ReadText(system, file));

        /// <summary>The old launcher writes UTF-16 when a name has accents and plain text otherwise.</summary>
        private static string ReadText(ISystemView system, string file)
        {
            using (var reader = new StreamReader(new MemoryStream(system.ReadFile(file)), Encoding.UTF8, true))
                return reader.ReadToEnd();
        }

        private static T ParseJson<T>(string text) where T : class
        {
            try
            {
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(text)))
                    return (T) new DataContractJsonSerializer(typeof(T)).ReadObject(stream) ??
                           throw new SerializationException("conteúdo vazio");
            }
            catch (Exception e) when (!(e is SerializationException))
            {
                // Damaged text can surface as several kinds of exception.
                throw new SerializationException("conteúdo danificado", e);
            }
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
        private sealed class Install
        {
            [DataMember] public string installationId = null;
            [DataMember] public string dir = null;
            [DataMember] public string @namespace = null;
            [DataMember] public string itemId = null;
            [DataMember] public string artifactId = null;
            [DataMember] public bool deleted = false;
            [DataMember] public bool removed = false;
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
