using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Security;
using SteamCleaner.Core.Launchers;

namespace SteamCleaner.Core
{
    public sealed class LauncherScanner
    {
        private readonly ISystemView system;
        private readonly IReadOnlyList<ILauncher> launchers;

        public LauncherScanner(ISystemView system, IReadOnlyList<ILauncher> launchers = null)
        {
            this.system = system;
            this.launchers = launchers ?? new ILauncher[]
                { new Steam(), new Epic(), new Ea(), new Gog(), new Ubisoft(), new BattleNet(), new Xbox() };
        }

        public IReadOnlyList<LauncherReport> Scan(Action<string> progress = null)
        {
            var reports = new List<LauncherReport>();
            foreach (var launcher in launchers)
            {
                progress?.Invoke(launcher.Name);
                var report = new LauncherReport(launcher.Name);
                try
                {
                    launcher.Detect(system, report);
                }
                catch (Exception e)
                {
                    // One launcher failing must never hide the others, and the reason must be visible.
                    report.Installed = true;
                    report.Note("Erro: " + e.Message);
                }
                RemoveAlreadyListed(report, reports);
                report.Sort();
                reports.Add(report);
            }
            return reports;
        }

        internal static bool IsReadProblem(Exception e)
            => e is IOException || e is UnauthorizedAccessException || e is SecurityException ||
               e is FormatException || e is SerializationException;

        /// <summary>A game bought on Steam can also register itself with EA or Ubisoft.</summary>
        private static void RemoveAlreadyListed(LauncherReport report, IEnumerable<LauncherReport> earlier)
        {
            foreach (var other in earlier)
            {
                var removed = report.RemoveGames(g => other.Has(g.Path));
                if (removed > 0)
                    report.Note(removed + (removed == 1 ? " jogo já aparece em " : " jogos já aparecem em ") + other.Launcher + ".");
            }
        }
    }
}
