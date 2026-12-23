using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace SteamCleaner.Core.Cleanup
{
    /// <summary>
    ///     Decides whether a file is one of the public installers that games carry. Two things must both be true:
    ///     the whole file name is a known installer, and a folder inside the game is one where installers are kept.
    ///     The name of the game itself never counts, and an unknown file is always kept.
    /// </summary>
    public static class InstallerRules
    {
        private static readonly string[] Folders =
        {
            "_CommonRedist", "CommonRedist", "Redist", "_Redist", "__Redist", "Redists", "Redistributable",
            "Redistributables", "_Redistributables", "DirectX", "DirectX9", "DirectX_Redist", "DX", "DXRedist",
            "VCRedist", "VC_Redist", "DotNet", "DotNetFX", "PhysX", "OpenAL", "OALInst", "XNA", "XNAFX",
            "Prereq", "Prereqs", "Prerequisites", "Installer", "Installers", "_Installer", "__Installer",
            "Support", "__Support", "ThirdParty", "3rdParty", "Setup"
        };

        private static readonly Regex[] Files = new[]
        {
            // Visual C++
            @"vc_?redist([._ -]?(x86|x64|arm64|ia64|\d{4}))*\.exe",
            // DirectX, including the packages of the June 2010 release
            @"dxsetup\.exe", @"dxwebsetup\.exe", @"directx_jun2010_redist\.exe", @"dsetup(32)?\.dll",
            @"dxupdate\.cab", @"dxdllreg_x86\.cab", @"dxnt\.cab", @"bda(nt|xp)?\.cab",
            @"(jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)\d{4}_\w+_x(86|64)(_archive)?\.cab",
            // .NET
            @"dotnetfx\d*(_full|_client)?(_x86)?(_x64)?(_ia64)?\.exe", @"ndp\d+-[\w-]+\.exe",
            @"(windowsdesktop|dotnet|aspnetcore)-runtime-[\d.]+-win-(x86|x64|arm64)\.exe",
            // PhysX, OpenAL, XNA, Games for Windows
            @"physx[-_ ][\d.]+[-_ ]systemsoftware\.(exe|msi)", @"oalinst\.exe", @"xnafx\d+_redist\.msi",
            @"gfwlivesetup\.exe",
            // Unreal Engine
            @"ue[45]?prereqsetup_x(86|64)\.exe"
        }.Select(p => new Regex("^(" + p + ")$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)).ToArray();

        public static bool IsInstallerFolder(string name) => Folders.Contains(name, StringComparer.OrdinalIgnoreCase);

        public static bool IsInstallerFile(string name) => Files.Any(f => f.IsMatch(name));
    }
}
