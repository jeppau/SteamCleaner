using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace SteamCleaner.Core
{
    public sealed class WindowsSystemView : ISystemView
    {
        public string ProgramData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        public string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        public string GetRegistryValue(RegistryRoot root, string key, string name)
        {
            using (var hive = Open(root))
            using (var opened = OpenKey(hive, key))
            {
                return opened?.GetValue(name)?.ToString();
            }
        }

        public IReadOnlyList<string> GetRegistrySubKeys(RegistryRoot root, string key)
        {
            using (var hive = Open(root))
            using (var opened = OpenKey(hive, key))
            {
                return opened?.GetSubKeyNames() ?? new string[0];
            }
        }

        public bool FileExists(string path) => File.Exists(path);
        public bool DirectoryExists(string path) => Directory.Exists(path);

        public byte[] ReadFile(string path)
        {
            // Launchers may be running, so do not ask for exclusive access.
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete))
            using (var memory = new MemoryStream())
            {
                stream.CopyTo(memory);
                return memory.ToArray();
            }
        }

        public IReadOnlyList<string> GetFiles(string directory, string extension)
        {
            if (!Directory.Exists(directory)) return new string[0];
            // The filter "*.acf" also matches longer extensions on Windows, so compare again.
            return Directory.GetFiles(directory)
                .Where(f => f.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        public IReadOnlyList<string> GetDirectories(string directory)
            => Directory.Exists(directory) ? Directory.GetDirectories(directory) : new string[0];

        public IReadOnlyList<FileEntry> GetFileSizes(string directory)
            => new DirectoryInfo(directory).GetFiles()
                .Where(f => (f.Attributes & FileAttributes.ReparsePoint) == 0)
                .Select(f => new FileEntry(f.FullName, f.Length))
                .ToList();

        public bool IsLink(string directory)
            => (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0;

        public IReadOnlyList<string> GetDrives()
            => DriveInfo.GetDrives()
                .Where(d => (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) && d.IsReady)
                .Select(d => d.RootDirectory.FullName)
                .ToList();

        private static RegistryKey Open(RegistryRoot root)
        {
            switch (root)
            {
                case RegistryRoot.Machine32:
                    return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
                case RegistryRoot.Machine64:
                    return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
                default:
                    return RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
            }
        }

        private static RegistryKey OpenKey(RegistryKey hive, string key)
        {
            try
            {
                return hive.OpenSubKey(key, false);
            }
            catch (System.Security.SecurityException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
