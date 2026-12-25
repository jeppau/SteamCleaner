using System;
using System.Linq;
using SteamCleaner.Core.Cleanup;

namespace SteamCleaner.Core
{
    internal static class GameFolder
    {
        private const int Depth = 6;

        /// <summary>
        ///     Tells an installed game from the folder an uninstaller left behind, which holds no program other
        ///     than installers. When the folder cannot be read the game counts as installed.
        /// </summary>
        public static bool HasProgram(ISystemView system, string folder, int depth = 0)
        {
            try
            {
                if (system.GetFiles(folder, ".exe").Select(WinPath.Name).Any(IsProgram)) return true;
                return depth < Depth && system.GetDirectories(folder)
                    .Any(child => !system.IsLinkSafe(child) && HasProgram(system, child, depth + 1));
            }
            catch (Exception e) when (LauncherScanner.IsReadProblem(e))
            {
                return true;
            }
        }

        private static bool IsProgram(string name)
            => !InstallerRules.IsInstallerFile(name) && !name.StartsWith("unins", StringComparison.OrdinalIgnoreCase);
    }
}
