using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using SteamCleaner.Core.Cleanup;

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
        public static string Build(IReadOnlyList<LauncherReport> reports, string userProfile, CleanupPlan plan = null)
        {
            var text = new StringBuilder("Steam Cleaner 3.2, relatório\r\n");
            text.Append(Summary(reports)).Append("\r\n");
            foreach (var report in reports)
            {
                text.Append("\r\n").Append(Headline(report)).Append("\r\n");
                foreach (var game in report.Games)
                    text.Append("  - ").Append(game.Name).Append("  [").Append(game.Path).Append("]\r\n");
                foreach (var note in report.Notes) text.Append("  * ").Append(note).Append("\r\n");
            }
            if (plan != null) AppendPlan(text, plan);
            return HideUser(text.ToString(), userProfile);
        }

        private static void AppendPlan(StringBuilder text, CleanupPlan plan)
        {
            text.Append("\r\nO QUE PODIA SER LIMPO\r\n").Append(PlanSummary(plan)).Append("\r\n");
            foreach (var kind in plan.Items.GroupBy(i => i.Kind).OrderBy(g => g.Key))
            {
                text.Append("\r\n").Append(Title(kind.Key)).Append(": ").Append(Size(kind.Sum(i => i.Size))).Append("\r\n");
                // One line per folder keeps the report short enough to paste.
                foreach (var folder in kind.GroupBy(i => i.IsFolder ? i.Path : WinPath.Parent(i.Path)))
                {
                    var first = folder.First();
                    text.Append("  - ").Append(first.Owner).Append("  [").Append(folder.Key).Append("]  ")
                        .Append(Size(folder.Sum(i => i.Size)));
                    if (!first.IsFolder)
                    {
                        text.Append("  ").Append(string.Join(", ", folder.Take(4).Select(i => WinPath.Name(i.Path))));
                        if (folder.Count() > 4) text.Append(" e mais ").Append(folder.Count() - 4);
                    }
                    if (!first.Suggested) text.Append("  (rever").Append(Contents(first.Contents)).Append(")");
                    text.Append("\r\n");
                }
            }
            foreach (var note in plan.Notes) text.Append("  * ").Append(note).Append("\r\n");
        }

        private static string Contents(LeftoverContents contents)
            => contents == LeftoverContents.Saves ? ": saves" : contents == LeftoverContents.Mods ? ": mods" : "";

        public static string PlanSummary(CleanupPlan plan)
        {
            if (plan.Items.Count == 0) return "Nada para limpar";
            return "Sugerido: " + Size(plan.SuggestedSize) + ". Para rever: " + Size(plan.ReviewSize) + ".";
        }

        public static string Title(CleanupKind kind)
        {
            switch (kind)
            {
                case CleanupKind.Installers: return "Instaladores que vêm com os jogos";
                case CleanupKind.ShaderCache: return "Cache de shaders da Steam";
                case CleanupKind.Downloads: return "Downloads por terminar";
                default: return "Restos de jogos desinstalados";
            }
        }

        public static string Explain(CleanupKind kind)
        {
            switch (kind)
            {
                case CleanupKind.Installers:
                    return "DirectX, Visual C++ e semelhantes. Abre cada jogo uma vez antes de os apagares.";
                case CleanupKind.ShaderCache:
                    return "A Steam volta a criá-la. O jogo pode demorar mais a abrir na primeira vez.";
                case CleanupKind.Downloads:
                    return "Descargas e atualizações que ficaram a meio.";
                default:
                    return "Pastas que já não pertencem a nenhum jogo instalado na Steam.";
            }
        }

        public static string Size(long bytes)
        {
            var culture = CultureInfo.GetCultureInfo("pt-PT");
            if (bytes >= 1L << 30) return (bytes / (double) (1L << 30)).ToString("0.0", culture) + " GB";
            if (bytes >= 1L << 20) return (bytes / (double) (1L << 20)).ToString("0", culture) + " MB";
            return Math.Max(1, bytes >> 10).ToString(culture) + " KB";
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
