using System;

namespace SteamCleaner.Core.Launchers
{
    public sealed class BattleNet : ILauncher
    {
        public string Name => "Battle.net";

        public void Detect(ISystemView system, LauncherReport report)
        {
            var database = WinPath.Combine(system.ProgramData, "Battle.net", "Agent", "product.db");
            if (system.FileExists(database))
            {
                report.Installed = true;
                try
                {
                    foreach (var data in ProtobufMessage.Parse(system.ReadFile(database)).Blocks(1))
                        AddProduct(system, ProtobufMessage.Parse(data), report);
                }
                catch (Exception e) when (LauncherScanner.IsReadProblem(e))
                {
                    report.Note("Não consegui ler a lista de jogos (" + e.Message + "); usei a lista de aplicações do Windows.");
                }
            }

            foreach (var entry in UninstallEntries.ByPublisher(system, "Blizzard Entertainment"))
            {
                if (IsClient(entry.Value) || !system.DirectoryExists(entry.Value)) continue;
                report.Installed = true;
                report.Add(entry.Key, entry.Value);
            }

            if (report.Installed && report.Games.Count == 0)
                report.Note("A lista da Battle.net e a do Windows não têm nenhum jogo instalado.");
        }

        private static void AddProduct(ISystemView system, ProtobufMessage product, LauncherReport report)
        {
            var code = product.Text(2);
            var path = WinPath.Normalize(product.Message(3)?.Text(1));
            if (path == null || code == "agent" || code == "bna" || IsClient(path)) return;
            if (system.DirectoryExists(path)) report.Add(null, path);
            else report.Note("Pasta não encontrada: " + path);
        }

        private static bool IsClient(string path)
            => string.Equals(WinPath.Name(path), "Battle.net", StringComparison.OrdinalIgnoreCase);
    }
}
