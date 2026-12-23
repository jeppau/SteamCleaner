namespace SteamCleaner.Core.Launchers
{
    public sealed class Steam : ILauncher
    {
        public const string LauncherName = "Steam";

        public string Name => LauncherName;

        public void Detect(ISystemView system, LauncherReport report)
        {
            var install = SteamInstall.Read(system);
            if (install == null) return;
            report.Installed = true;
            foreach (var library in install.Libraries)
            {
                report.Note("Biblioteca: " + library.Path);
                foreach (var app in library.Installed)
                    if (app.Id != SteamInstall.SharedRedistributables && system.DirectoryExists(app.Path))
                        report.Add(app.Name, app.Path);
            }
            foreach (var problem in install.Problems) report.Note(problem);
        }
    }
}
