using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SteamCleaner.Core.Launchers
{
    public sealed class Steam : ILauncher
    {
        // Steam keeps the shared redistributables here and downloads them again when they are missing.
        private const string SharedRedistributables = "228980";

        public string Name => "Steam";

        public void Detect(ISystemView system, LauncherReport report)
        {
            var root = new[]
                {
                    system.GetRegistryValue(RegistryRoot.Machine32, @"SOFTWARE\Valve\Steam", "InstallPath"),
                    system.GetRegistryValue(RegistryRoot.Machine64, @"SOFTWARE\Valve\Steam", "InstallPath"),
                    system.GetRegistryValue(RegistryRoot.CurrentUser, @"SOFTWARE\Valve\Steam", "SteamPath")
                }
                .Select(WinPath.Normalize)
                .FirstOrDefault(p => p != null && system.DirectoryExists(p));
            if (root == null) return;
            report.Installed = true;

            foreach (var library in Libraries(system, root, report))
            {
                var apps = WinPath.Combine(library, "steamapps");
                if (!system.DirectoryExists(apps))
                {
                    if (library != root)
                        report.Note("Biblioteca sem acesso (disco desligado ou pasta removida): " + library);
                    continue;
                }
                report.Note("Biblioteca: " + library);
                foreach (var manifest in system.GetFiles(apps, ".acf")) AddGame(system, apps, manifest, report);
            }
        }

        private static IEnumerable<string> Libraries(ISystemView system, string root, LauncherReport report)
        {
            var libraries = new List<string> { root };
            // The copy in config is the current one; steamapps holds the older location.
            var file = new[] { "config", "steamapps" }
                .Select(folder => WinPath.Combine(root, folder, "libraryfolders.vdf"))
                .FirstOrDefault(system.FileExists);
            if (file == null)
            {
                report.Note("Não encontrei a lista de bibliotecas da Steam; só vi a pasta principal.");
                return libraries;
            }

            VdfNode list;
            try
            {
                list = VdfNode.Parse(Encoding.UTF8.GetString(system.ReadFile(file)))["libraryfolders"];
            }
            catch (Exception e) when (LauncherScanner.IsReadProblem(e))
            {
                report.Note("Não consegui ler a lista de bibliotecas da Steam: " + e.Message);
                return libraries;
            }
            foreach (var entry in list?.Children ?? Enumerable.Empty<KeyValuePair<string, VdfNode>>())
            {
                if (!int.TryParse(entry.Key, out _)) continue;
                // Since 2021 each entry is a block with a "path"; before that it was the path itself.
                var path = WinPath.Normalize(entry.Value["path"]?.Value ?? entry.Value.Value);
                if (path != null && !libraries.Contains(path, StringComparer.OrdinalIgnoreCase))
                    libraries.Add(path);
            }
            return libraries;
        }

        private static void AddGame(ISystemView system, string apps, string manifest, LauncherReport report)
        {
            VdfNode app;
            try
            {
                app = VdfNode.Parse(Encoding.UTF8.GetString(system.ReadFile(manifest)))["AppState"];
            }
            catch (Exception e) when (LauncherScanner.IsReadProblem(e))
            {
                report.Note("Não consegui ler " + WinPath.Name(manifest) + ": " + e.Message);
                return;
            }
            var folder = app?["installdir"]?.Value;
            if (string.IsNullOrWhiteSpace(folder) || app["appid"]?.Value == SharedRedistributables) return;
            var path = WinPath.Combine(apps, "common", folder);
            if (system.DirectoryExists(path)) report.Add(app["name"]?.Value, path);
        }
    }
}
