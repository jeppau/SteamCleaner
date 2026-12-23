using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SteamCleaner.Core.Launchers
{
    public sealed class SteamApp
    {
        public string Id { get; internal set; }
        public string Name { get; internal set; }

        /// <summary>Full path of the game's folder, whether or not it exists.</summary>
        public string Path { get; internal set; }

        /// <summary>True only when Steam recorded that the game was never started on this computer.</summary>
        public bool NeverPlayed { get; internal set; }
    }

    public sealed class SteamLibrary
    {
        public string Path { get; internal set; }
        public string Apps => WinPath.Combine(Path, "steamapps");
        public List<SteamApp> Installed { get; } = new List<SteamApp>();
    }

    /// <summary>What Steam's own files say is installed. Shared by detection and by the cleaning rules.</summary>
    public sealed class SteamInstall
    {
        /// <summary>Holds the installers shared by all games; Steam downloads it again when it is missing.</summary>
        public const string SharedRedistributables = "228980";

        public List<SteamLibrary> Libraries { get; } = new List<SteamLibrary>();
        public List<string> Problems { get; } = new List<string>();

        /// <summary>
        ///     True when every library and every game record could be read. Only then can something be
        ///     called a leftover, because an unreadable record looks just like an uninstalled game.
        /// </summary>
        public bool Complete => Problems.Count == 0;

        /// <summary>Returns null when Steam is not installed.</summary>
        public static SteamInstall Read(ISystemView system)
        {
            var root = new[]
                {
                    system.GetRegistryValue(RegistryRoot.Machine32, @"SOFTWARE\Valve\Steam", "InstallPath"),
                    system.GetRegistryValue(RegistryRoot.Machine64, @"SOFTWARE\Valve\Steam", "InstallPath"),
                    system.GetRegistryValue(RegistryRoot.CurrentUser, @"SOFTWARE\Valve\Steam", "SteamPath")
                }
                .Select(WinPath.Normalize)
                .FirstOrDefault(p => p != null && system.DirectoryExists(p));
            if (root == null) return null;

            var install = new SteamInstall();
            foreach (var path in install.LibraryPaths(system, root))
            {
                var library = new SteamLibrary { Path = path };
                try
                {
                    if (!system.DirectoryExists(library.Apps))
                    {
                        if (path != root)
                            install.Problems.Add("Biblioteca sem acesso (disco desligado ou pasta removida): " + path);
                        continue;
                    }
                    install.Libraries.Add(library);
                    foreach (var manifest in system.GetFiles(library.Apps, ".acf"))
                        install.ReadApp(system, library, manifest);
                }
                catch (Exception e) when (LauncherScanner.IsReadProblem(e))
                {
                    install.Problems.Add("Sem acesso a " + library.Apps + ": " + e.Message);
                }
            }
            return install;
        }

        private IEnumerable<string> LibraryPaths(ISystemView system, string root)
        {
            var libraries = new List<string> { root };
            // The copy in config is the current one; steamapps holds the older location.
            var file = new[] { "config", "steamapps" }
                .Select(folder => WinPath.Combine(root, folder, "libraryfolders.vdf"))
                .FirstOrDefault(system.FileExists);
            if (file == null)
            {
                Problems.Add("Não encontrei a lista de bibliotecas da Steam; só vi a pasta principal.");
                return libraries;
            }

            VdfNode list;
            try
            {
                list = VdfNode.Parse(Encoding.UTF8.GetString(system.ReadFile(file)))["libraryfolders"];
            }
            catch (Exception e) when (LauncherScanner.IsReadProblem(e))
            {
                Problems.Add("Não consegui ler a lista de bibliotecas da Steam: " + e.Message);
                return libraries;
            }
            if (list == null)
            {
                Problems.Add("A lista de bibliotecas da Steam está vazia ou danificada.");
                return libraries;
            }
            foreach (var entry in list.Children)
            {
                if (!int.TryParse(entry.Key, out _)) continue;
                // Since 2021 each entry is a block with a "path"; before that it was the path itself.
                var path = WinPath.Normalize(entry.Value["path"]?.Value ?? entry.Value.Value);
                if (path != null && !libraries.Contains(path, StringComparer.OrdinalIgnoreCase)) libraries.Add(path);
            }
            return libraries;
        }

        private void ReadApp(ISystemView system, SteamLibrary library, string manifest)
        {
            try
            {
                var app = VdfNode.Parse(Encoding.UTF8.GetString(system.ReadFile(manifest)))["AppState"];
                var id = app?["appid"]?.Value;
                var folder = app?["installdir"]?.Value;
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(folder))
                    throw new FormatException("registo incompleto");
                library.Installed.Add(new SteamApp
                {
                    Id = id,
                    Name = app["name"]?.Value,
                    Path = WinPath.Combine(library.Apps, "common", folder),
                    NeverPlayed = app["LastPlayed"]?.Value == "0"
                });
            }
            catch (Exception e) when (LauncherScanner.IsReadProblem(e))
            {
                Problems.Add("Não consegui ler " + WinPath.Name(manifest) + ": " + e.Message);
            }
        }
    }
}
