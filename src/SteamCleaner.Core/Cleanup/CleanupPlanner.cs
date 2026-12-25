using System;
using System.Collections.Generic;
using System.Linq;
using SteamCleaner.Core.Launchers;

namespace SteamCleaner.Core.Cleanup
{
    /// <summary>Works out what could be cleaned. It only looks: nothing here can delete.</summary>
    public sealed class CleanupPlanner
    {
        // Deep enough for Engine\Extras\Redist\en-us and similar, without walking a game's whole tree.
        private const int InstallerDepth = 5;
        private const int SizeDepth = 64;

        // Many games leave a cache of a few bytes; listing those would only hide what matters.
        private const long SmallestCache = 1 << 20;

        // Folders Steam itself keeps next to the games.
        private static readonly string[] SteamFolders = { "Steamworks Shared", "Steam Controller Configs" };

        // The Workshop number of the controller layouts, which belong to Steam and not to a game.
        private const string ControllerConfigs = "241100";

        private static readonly string[] SaveFolders =
            { "save", "saves", "saved", "savegame", "savegames", "savedgames", "saved games", "profile", "profiles", "userdata" };

        private static readonly string[] SaveExtensions = { ".sav", ".save", ".ess", ".fos", ".sl2" };
        private static readonly string[] ModFolders = { "mod", "mods", "addons", "plugins", "custom", "workshop" };

        private readonly ISystemView system;
        private readonly CleanupPlan plan = new CleanupPlan();

        private CleanupPlanner(ISystemView system)
        {
            this.system = system;
        }

        public static CleanupPlan Build(ISystemView system, IReadOnlyList<LauncherReport> reports,
            Action<string> progress = null)
        {
            var planner = new CleanupPlanner(system);
            var steam = SteamInstall.Read(system);
            var neverPlayed = new HashSet<string>(
                steam?.Libraries.SelectMany(l => l.Installed).Where(a => a.NeverPlayed)
                    .Select(a => WinPath.Normalize(a.Path)) ?? Enumerable.Empty<string>(),
                StringComparer.OrdinalIgnoreCase);

            foreach (var report in reports)
            {
                if (report.Launcher == Xbox.LauncherName)
                {
                    if (report.Games.Count > 0)
                        planner.plan.Note("Os jogos da Xbox ficam de fora: o Windows protege essas pastas.");
                    continue;
                }
                foreach (var game in report.Games)
                {
                    progress?.Invoke(game.Name);
                    planner.FindInstallers(game, neverPlayed.Contains(game.Path));
                }
            }

            foreach (var leftover in reports.SelectMany(r => r.Leftovers))
            {
                // Never a drive, a link or a folder that also holds an installed game.
                if (WinPath.IsRoot(leftover.Path) || system.IsLinkSafe(leftover.Path) ||
                    reports.SelectMany(r => r.Games).Any(g => g.Path.StartsWith(leftover.Path + "\\",
                        StringComparison.OrdinalIgnoreCase))) continue;
                planner.AddLeftover(leftover.Name, leftover.Path);
            }

            if (steam != null)
            {
                progress?.Invoke("ficheiros temporários da Steam");
                planner.FindSteamFiles(steam);
            }
            return planner.plan;
        }

        private void FindInstallers(DetectedGame game, bool neverPlayed)
        {
            // A launcher that points at a drive or at a folder full of games must not be searched as one game.
            if (WinPath.IsRoot(game.Path) || system.IsLinkSafe(game.Path)) return;
            SearchInstallers(game, game.Path, false, false, neverPlayed, 0);
        }

        private void SearchInstallers(DetectedGame game, string folder, bool inInstallerFolder, bool eaInstaller,
            bool neverPlayed, int depth)
        {
            if (inInstallerFolder)
            {
                foreach (var file in Files(folder).Where(f => InstallerRules.IsInstallerFile(WinPath.Name(f.Path))))
                {
                    var caution = neverPlayed
                        ? "O jogo ainda não foi aberto neste computador e pode precisar destes instaladores."
                        : eaInstaller
                            ? "A EA App pode voltar a pedir estes ficheiros ao reparar ou atualizar o jogo."
                            : null;
                    plan.Add(new CleanupItem(CleanupKind.Installers, game.Name, file.Path, false, file.Size, caution));
                }
            }
            if (depth >= InstallerDepth) return;
            foreach (var child in Folders(folder))
            {
                var name = WinPath.Name(child);
                SearchInstallers(game, child, inInstallerFolder || InstallerRules.IsInstallerFolder(name),
                    eaInstaller || name.Equals("__Installer", StringComparison.OrdinalIgnoreCase), neverPlayed, depth + 1);
            }
        }

        private void FindSteamFiles(SteamInstall steam)
        {
            var installed = steam.Libraries.SelectMany(l => l.Installed).GroupBy(a => a.Id)
                .ToDictionary(g => g.Key, g => g.First().Name);

            foreach (var library in steam.Libraries)
            {
                foreach (var folder in AppFolders(library.Apps, "shadercache"))
                {
                    var size = Size(folder, 0);
                    if (size >= SmallestCache)
                        plan.Add(new CleanupItem(CleanupKind.ShaderCache, Owner(installed, folder), folder, true, size));
                }

                foreach (var folder in AppFolders(library.Apps, "downloading").Concat(AppFolders(library.Apps, "temp")))
                {
                    var size = Size(folder, 0);
                    if (size > 0)
                        plan.Add(new CleanupItem(CleanupKind.Downloads, Owner(installed, folder), folder, true, size,
                            "Pode ser um download em pausa. Se o apagares, a Steam recomeça do zero."));
                }
            }

            if (!steam.Complete)
            {
                plan.Note("Não procurei restos de jogos desinstalados, porque parte da Steam não pôde ser lida: " +
                          steam.Problems[0]);
                return;
            }

            foreach (var library in steam.Libraries)
            {
                var known = new HashSet<string>(library.Installed.Select(a => WinPath.Name(a.Path))
                    .Concat(SteamFolders), StringComparer.OrdinalIgnoreCase);
                foreach (var folder in Folders(WinPath.Combine(library.Apps, "common")))
                    if (!known.Contains(WinPath.Name(folder)))
                        AddLeftover(WinPath.Name(folder), folder);

                foreach (var folder in AppFolders(library.Apps, "workshop", "content"))
                    if (!installed.ContainsKey(WinPath.Name(folder)) && WinPath.Name(folder) != ControllerConfigs)
                        AddLeftover("Workshop de um jogo desinstalado (" + WinPath.Name(folder) + ")", folder);
            }
        }

        private static string Owner(IReadOnlyDictionary<string, string> installed, string folder)
        {
            var id = WinPath.Name(folder);
            if (id == "0") return "Steam (geral)";
            return installed.TryGetValue(id, out var name) && !string.IsNullOrWhiteSpace(name)
                ? name
                : "Jogo desinstalado (" + id + ")";
        }

        /// <summary>Only folders named after a Steam app number, such as shadercache\220.</summary>
        private IEnumerable<string> AppFolders(string apps, params string[] parts)
        {
            var parent = WinPath.Combine(new[] { apps }.Concat(parts).ToArray());
            return Folders(parent).Where(f => WinPath.Name(f).All(c => c >= '0' && c <= '9'));
        }

        private void AddLeftover(string owner, string folder)
        {
            var contents = LeftoverContents.None;
            var size = Size(folder, 0, path =>
            {
                // Only what is inside counts: a game may itself be called "Saves".
                var found = Contents(path.Substring(folder.Length));
                if (found > contents) contents = found;
            });
            if (size == 0) return;
            plan.Add(new CleanupItem(CleanupKind.Leftovers, owner, folder, true, size,
                contents == LeftoverContents.Saves
                    ? "Parece ter saves. Abre a pasta e confirma antes de a escolheres."
                    : contents == LeftoverContents.Mods
                        ? "Parece ter mods ou ficheiros que juntaste à mão. Confirma antes de a escolheres."
                        : "Não vi saves nem mods, mas dá uma vista de olhos se o jogo ainda te interessa.",
                contents));
        }

        /// <summary>Errs on the side of calling something a save: any file with "save" in its name counts.</summary>
        private static LeftoverContents Contents(string relativePath)
        {
            var parts = relativePath.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            var file = parts[parts.Length - 1];
            var folders = parts.Take(parts.Length - 1).ToList();
            if (file.IndexOf("save", StringComparison.OrdinalIgnoreCase) >= 0 ||
                SaveExtensions.Any(e => file.EndsWith(e, StringComparison.OrdinalIgnoreCase)) ||
                folders.Any(f => SaveFolders.Contains(f, StringComparer.OrdinalIgnoreCase))) return LeftoverContents.Saves;
            return folders.Any(f => ModFolders.Contains(f, StringComparer.OrdinalIgnoreCase))
                ? LeftoverContents.Mods
                : LeftoverContents.None;
        }

        private long Size(string folder, int depth, Action<string> visit = null)
        {
            long size = 0;
            foreach (var file in Files(folder))
            {
                size += file.Size;
                visit?.Invoke(file.Path);
            }
            return size + (depth < SizeDepth ? Folders(folder).Sum(f => Size(f, depth + 1, visit)) : 0);
        }

        private IReadOnlyList<FileEntry> Files(string folder) => Try(folder, () => system.GetFileSizes(folder));

        /// <summary>Real subfolders only: following a link could lead out of the game.</summary>
        private IReadOnlyList<string> Folders(string folder) => Try(folder, () => system.DirectoryExists(folder)
            ? system.GetDirectories(folder).Where(f => !system.IsLinkSafe(f)).ToList()
            : (IReadOnlyList<string>) new string[0]);

        private IReadOnlyList<T> Try<T>(string folder, Func<IReadOnlyList<T>> read)
        {
            try
            {
                return read();
            }
            catch (Exception e) when (LauncherScanner.IsReadProblem(e))
            {
                plan.Note("Sem acesso a " + folder + ": " + e.Message);
                return new T[0];
            }
        }
    }

    internal static class SystemViewExtensions
    {
        /// <summary>When it cannot be told, assume it is a link, so the folder is left alone.</summary>
        public static bool IsLinkSafe(this ISystemView system, string folder)
        {
            try
            {
                return system.IsLink(folder);
            }
            catch (Exception e) when (LauncherScanner.IsReadProblem(e))
            {
                return true;
            }
        }
    }
}
