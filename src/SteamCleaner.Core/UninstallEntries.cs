using System;
using System.Collections.Generic;

namespace SteamCleaner.Core
{
    /// <summary>The list behind Windows' "Installed apps". Used as a second source and for display names.</summary>
    internal static class UninstallEntries
    {
        private const string Root = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

        private static readonly RegistryRoot[] Hives =
            { RegistryRoot.Machine32, RegistryRoot.Machine64, RegistryRoot.CurrentUser };

        public static string DisplayName(ISystemView system, string id)
        {
            foreach (var hive in Hives)
            {
                var name = system.GetRegistryValue(hive, Root + "\\" + id, "DisplayName");
                if (!string.IsNullOrWhiteSpace(name)) return name;
            }
            return null;
        }

        public static IEnumerable<KeyValuePair<string, string>> ByPublisher(ISystemView system, string publisher)
        {
            foreach (var hive in Hives)
            foreach (var id in system.GetRegistrySubKeys(hive, Root))
            {
                var key = Root + "\\" + id;
                var value = system.GetRegistryValue(hive, key, "Publisher");
                if (value == null || value.IndexOf(publisher, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var path = WinPath.Normalize(system.GetRegistryValue(hive, key, "InstallLocation"));
                if (path == null) continue;
                yield return new KeyValuePair<string, string>(
                    system.GetRegistryValue(hive, key, "DisplayName"), path);
            }
        }
    }
}
