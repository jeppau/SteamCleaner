namespace SteamCleaner.Core.Launchers
{
    public sealed class Ubisoft : ILauncher
    {
        private const string Installs = @"SOFTWARE\Ubisoft\Launcher\Installs";

        public string Name => "Ubisoft Connect";

        public void Detect(ISystemView system, LauncherReport report)
        {
            foreach (var root in new[] { RegistryRoot.Machine32, RegistryRoot.Machine64 })
            {
                var client = WinPath.Normalize(
                    system.GetRegistryValue(root, @"SOFTWARE\Ubisoft\Launcher", "InstallDir"));
                if (client != null) report.Installed = true;

                foreach (var id in system.GetRegistrySubKeys(root, Installs))
                {
                    report.Installed = true;
                    var path = WinPath.Normalize(system.GetRegistryValue(root, Installs + "\\" + id, "InstallDir"));
                    if (path == null) report.Note("Registo sem pasta: jogo n.º " + id);
                    else if (system.DirectoryExists(path))
                        report.AddIfInstalled(system, UninstallEntries.DisplayName(system, "Uplay Install " + id), path);
                    else report.Note("Pasta não encontrada: " + path);
                }

                // Games whose registry entry was lost, for example after reinstalling Windows.
                if (client == null) continue;
                foreach (var folder in system.GetDirectories(WinPath.Combine(client, "games")))
                    report.AddIfInstalled(system, null, folder);
            }
        }
    }
}
