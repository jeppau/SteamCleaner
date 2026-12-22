using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace SteamCleaner.Core.Launchers
{
    public sealed class Epic : ILauncher
    {
        public string Name => "Epic Games";

        public void Detect(ISystemView system, LauncherReport report)
        {
            var data = WinPath.Normalize(system.GetRegistryValue(RegistryRoot.Machine32,
                           @"SOFTWARE\Epic Games\EpicGamesLauncher", "AppDataPath"))
                       ?? WinPath.Combine(system.ProgramData, "Epic", "EpicGamesLauncher", "Data");
            var manifests = WinPath.Combine(data, "Manifests");
            if (!system.DirectoryExists(manifests)) return;
            report.Installed = true;
            report.Note("Lista de jogos: " + manifests);

            foreach (var file in system.GetFiles(manifests, ".item"))
            {
                try
                {
                    Manifest manifest;
                    using (var stream = new MemoryStream(system.ReadFile(file)))
                        manifest = (Manifest) new DataContractJsonSerializer(typeof(Manifest)).ReadObject(stream);

                    // Add-ons have a manifest of their own that points at the main game's folder.
                    var isAddOn = !string.IsNullOrEmpty(manifest.MainGameAppName) &&
                                  !string.Equals(manifest.MainGameAppName, manifest.AppName,
                                      StringComparison.OrdinalIgnoreCase);
                    var path = WinPath.Normalize(manifest.InstallLocation);
                    if (path == null || isAddOn) continue;
                    if (system.DirectoryExists(path)) report.Add(manifest.DisplayName, path);
                    else report.Note("Pasta não encontrada: " + manifest.DisplayName + " (" + path + ")");
                }
                catch (Exception e) when (LauncherScanner.IsReadProblem(e))
                {
                    report.Note("Não consegui ler " + WinPath.Name(file) + ": " + e.Message);
                }
            }
        }

        [DataContract]
        private sealed class Manifest
        {
            [DataMember] public string DisplayName = null;
            [DataMember] public string InstallLocation = null;
            [DataMember] public string AppName = null;
            [DataMember] public string MainGameAppName = null;
        }
    }
}
