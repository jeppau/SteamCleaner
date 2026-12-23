using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SteamCleaner.Core.Launchers
{
    public sealed class Xbox : ILauncher
    {
        private const uint GamingRootMagic = 0x58424752; // "RGBX"

        public const string LauncherName = "Xbox";

        public string Name => LauncherName;

        public void Detect(ISystemView system, LauncherReport report)
        {
            foreach (var drive in system.GetDrives())
            {
                foreach (var library in Libraries(system, drive, report).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (!system.DirectoryExists(library)) continue;
                    report.Installed = true;
                    report.Note("Biblioteca: " + library);
                    try
                    {
                        // Each game keeps its files in a Content folder; GameSave has none.
                        foreach (var folder in system.GetDirectories(library))
                            if (system.DirectoryExists(WinPath.Combine(folder, "Content"))) report.Add(null, folder);
                    }
                    catch (Exception e) when (LauncherScanner.IsReadProblem(e))
                    {
                        report.Note("Sem acesso a " + library + ": " + e.Message);
                    }
                }
            }
        }

        private static List<string> Libraries(ISystemView system, string drive, LauncherReport report)
        {
            var libraries = new List<string> { WinPath.Combine(drive, "XboxGames") };
            var file = WinPath.Combine(drive, ".GamingRoot");
            if (!system.FileExists(file)) return libraries;
            report.Installed = true;
            try
            {
                libraries.AddRange(ParseGamingRoot(system.ReadFile(file)).Select(f => WinPath.Combine(drive, f)));
            }
            catch (Exception e) when (LauncherScanner.IsReadProblem(e))
            {
                report.Note("Não consegui ler " + file + ": " + e.Message);
            }
            return libraries;
        }

        /// <summary>Layout: magic, number of folders, then that many zero-terminated UTF-16 paths.</summary>
        public static IReadOnlyList<string> ParseGamingRoot(byte[] data)
        {
            if (data.Length < 8 || BitConverter.ToUInt32(data, 0) != GamingRootMagic)
                throw new FormatException("formato desconhecido");
            var count = BitConverter.ToUInt32(data, 4);
            return Encoding.Unicode.GetString(data, 8, (data.Length - 8) / 2 * 2)
                .Split('\0').Where(f => f.Trim('\\', ' ').Length > 0).Take((int) Math.Min(count, 255)).ToList();
        }
    }
}
