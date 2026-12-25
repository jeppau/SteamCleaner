namespace SteamCleaner.Core.Launchers
{
    public sealed class Gog : ILauncher
    {
        private const string Games = @"SOFTWARE\GOG.com\Games";

        public string Name => "GOG";

        public void Detect(ISystemView system, LauncherReport report)
        {
            foreach (var root in new[] { RegistryRoot.Machine32, RegistryRoot.Machine64 })
            {
                if (system.GetRegistrySubKeys(root, @"SOFTWARE\GOG.com").Count > 0) report.Installed = true;
                foreach (var id in system.GetRegistrySubKeys(root, Games))
                {
                    var key = Games + "\\" + id;
                    // Add-ons are registered like games but name the game they depend on.
                    if (!string.IsNullOrWhiteSpace(system.GetRegistryValue(root, key, "dependsOn"))) continue;
                    var name = system.GetRegistryValue(root, key, "gameName") ?? id;
                    var path = WinPath.Normalize(system.GetRegistryValue(root, key, "path"));
                    if (path == null) report.Note("Registo sem pasta: " + name);
                    else if (system.DirectoryExists(path)) report.AddIfInstalled(system, name, path);
                    else report.Note("Pasta não encontrada: " + name + " (" + path + ")");
                }
            }
        }
    }
}
