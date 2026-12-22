using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SteamCleaner.Core
{
    public static class ReportText
    {
        public static string Headline(LauncherReport report)
        {
            switch (report.Status)
            {
                case LauncherStatus.Found:
                    return report.Launcher + ": " + Games(report.Games.Count);
                case LauncherStatus.NoGames:
                    return report.Launcher + ": instalado, mas sem jogos encontrados";
                default:
                    return report.Launcher + ": não encontrado neste computador";
            }
        }

        public static string Summary(IReadOnlyList<LauncherReport> reports)
        {
            var found = reports.Count(r => r.Status == LauncherStatus.Found);
            return Games(reports.Sum(r => r.Games.Count)) + " em " + found +
                   (found == 1 ? " launcher" : " launchers");
        }

        /// <summary>Plain text to paste elsewhere. The Windows user name is hidden from the paths.</summary>
        public static string Build(IReadOnlyList<LauncherReport> reports, string userProfile)
        {
            var text = new StringBuilder("Steam Cleaner 3.0, relatório de deteção\r\n");
            text.Append(Summary(reports)).Append("\r\n");
            foreach (var report in reports)
            {
                text.Append("\r\n").Append(Headline(report)).Append("\r\n");
                foreach (var game in report.Games)
                    text.Append("  - ").Append(game.Name).Append("  [").Append(game.Path).Append("]\r\n");
                foreach (var note in report.Notes) text.Append("  * ").Append(note).Append("\r\n");
            }
            return HideUser(text.ToString(), userProfile);
        }

        private static string HideUser(string text, string userProfile)
        {
            userProfile = WinPath.Normalize(userProfile);
            if (userProfile == null || WinPath.IsRoot(userProfile)) return text;
            for (var at = text.IndexOf(userProfile, StringComparison.OrdinalIgnoreCase); at >= 0;
                at = text.IndexOf(userProfile, at, StringComparison.OrdinalIgnoreCase))
                text = text.Substring(0, at) + "%USERPROFILE%" + text.Substring(at + userProfile.Length);
            return text;
        }

        private static string Games(int count) => count + (count == 1 ? " jogo" : " jogos");
    }
}
