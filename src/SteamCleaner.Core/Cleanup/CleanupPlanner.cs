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

        // Folders Steam itself keeps next to the games.
        private static readonly string[] SteamFolders = { "Steamworks Shared", "Steam Controller Configs" };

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
                    AddFolder(CleanupKind.ShaderCache, Owner(installed, folder), folder, null);

                foreach (var folder in AppFolders(library.Apps, "downloading").Concat(AppFolders(library.Apps, "temp")))
                    AddFolder(CleanupKind.Downloads, Owner(installed, folder), folder,
                        "Pode ser um download em pausa. Se apagares, a Steam recomeça do zero.");
            }

            if (!steam.Complete)
            {
                plan.Note("Não procurei restos de jogos desinstalados, porque parte da Steam não pôde ser lida: " +
                          steam.Problems[0]);
                return;
            }

            const string caution = "Confirma que já não usas isto: pode ter saves, mods ou jogos copiados à mão.";
            foreach (var library in steam.Libraries)
            {
                var known = new HashSet<string>(library.Installed.Select(a => WinPath.Name(a.Path))
                    .Concat(SteamFolders), StringComparer.OrdinalIgnoreCase);
                foreach (var folder in Folders(WinPath.Combine(library.Apps, "common")))
                    if (!known.Contains(WinPath.Name(folder)))
                        AddFolder(CleanupKind.Leftovers, WinPath.Name(folder), folder, caution);

                foreach (var folder in AppFolders(library.Apps, "workshop", "content"))
                    if (!installed.ContainsKey(WinPath.Name(folder)))
                        AddFolder(CleanupKind.Leftovers, "Workshop de um jogo desinstalado (" + WinPath.Name(folder) + ")",
                            folder, caution);
            }
        }

        private static string Owner(IReadOnlyDictionary<string, string> installed, string folder)
        {
            var id = WinPath.Name(folder);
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

        private void AddFolder(CleanupKind kind, string owner, string folder, string caution)
        {
            var size = Size(folder, 0);
            if (size > 0) plan.Add(new CleanupItem(kind, owner, folder, true, size, caution));
        }

        private long Size(string folder, int depth)
            => Files(folder).Sum(f => f.Size) + (depth < SizeDepth ? Folders(folder).Sum(f => Size(f, depth + 1)) : 0);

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
