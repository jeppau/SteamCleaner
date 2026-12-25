using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SteamCleaner.Core.Tests
{
    /// <summary>A pretend Windows computer held in memory.</summary>
    internal sealed class FakeSystem : ISystemView
    {
        private readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Dictionary<string, string>> registry =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> links = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public List<string> Drives { get; } = new List<string> { @"C:\" };
        public string ProgramData => @"C:\ProgramData";
        public string LocalAppData => @"C:\Users\Ana\AppData\Local";

        public FakeSystem Folder(string path)
        {
            for (path = WinPath.Normalize(path); path != null && !WinPath.IsRoot(path); path = WinPath.Parent(path))
                folders.Add(path);
            return this;
        }

        public FakeSystem File(string path, byte[] data)
        {
            Folder(WinPath.Parent(path));
            files[WinPath.Normalize(path)] = data;
            return this;
        }

        public FakeSystem File(string path, string text) => File(path, Encoding.UTF8.GetBytes(text));

        public FakeSystem Block(string path)
        {
            blocked.Add(WinPath.Normalize(path));
            return this;
        }

        public FakeSystem Reg(RegistryRoot root, string key, string name, string value)
        {
            var full = root + "\\" + key;
            if (!registry.TryGetValue(full, out var values))
                registry[full] = values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            values[name] = value;
            return this;
        }

        public string GetRegistryValue(RegistryRoot root, string key, string name)
            => registry.TryGetValue(root + "\\" + key, out var values) && values.TryGetValue(name, out var value) ? value : null;

        public IReadOnlyList<string> GetRegistrySubKeys(RegistryRoot root, string key)
        {
            var prefix = root + "\\" + key + "\\";
            return registry.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Select(k => k.Substring(prefix.Length).Split('\\')[0])
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public bool FileExists(string path) => files.ContainsKey(WinPath.Normalize(path));
        public bool DirectoryExists(string path) => WinPath.IsRoot(path) || folders.Contains(WinPath.Normalize(path));

        public byte[] ReadFile(string path)
        {
            Check(path);
            return files.TryGetValue(WinPath.Normalize(path), out var data) ? data : throw new FileNotFoundException(path);
        }

        public IReadOnlyList<string> GetFiles(string directory, string extension)
        {
            Check(directory);
            return files.Keys.Where(f => Same(WinPath.Parent(f), directory) &&
                                         f.EndsWith(extension, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        public IReadOnlyList<string> GetDirectories(string directory)
        {
            Check(directory);
            return folders.Where(f => Same(WinPath.Parent(f), directory)).ToList();
        }

        public IReadOnlyList<FileEntry> GetFileSizes(string directory)
        {
            Check(directory);
            return files.Where(f => Same(WinPath.Parent(f.Key), directory))
                .Select(f => new FileEntry(f.Key, f.Value.Length)).ToList();
        }

        public bool IsLink(string directory) => links.Contains(WinPath.Normalize(directory));

        public FakeSystem Link(string path)
        {
            Folder(path);
            links.Add(WinPath.Normalize(path));
            return this;
        }

        public void Remove(string path)
        {
            foreach (var file in files.Keys.Where(f => Inside(f, path)).ToList()) files.Remove(file);
            folders.RemoveWhere(f => Inside(f, path));
        }

        private static bool Inside(string item, string path)
            => Same(item, path) || item.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase);

        public FakeSystem Sized(string path, int size) => File(path, new byte[size]);

        public IReadOnlyList<string> GetDrives() => Drives;

        private void Check(string path)
        {
            if (blocked.Contains(WinPath.Normalize(path))) throw new UnauthorizedAccessException("Acesso negado");
        }

        private static bool Same(string a, string b)
            => string.Equals(WinPath.Normalize(a), WinPath.Normalize(b), StringComparison.OrdinalIgnoreCase);
    }
}
