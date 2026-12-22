namespace SteamCleaner.Core
{
    public interface ILauncher
    {
        string Name { get; }

        /// <summary>May throw: the scanner turns the exception into a note and carries on.</summary>
        void Detect(ISystemView system, LauncherReport report);
    }
}
