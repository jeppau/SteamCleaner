using System.Collections.Generic;

namespace SteamCleaner.Core
{
    public enum RegistryRoot
    {
        /// <summary>HKLM as 32-bit programs see it (Wow6432Node on 64-bit Windows).</summary>
        Machine32,

        /// <summary>HKLM as 64-bit programs see it.</summary>
        Machine64,

        CurrentUser
    }

    public sealed class FileEntry
    {
        public FileEntry(string path, long size)
        {
            Path = path;
            Size = size;
        }

        public string Path { get; }
        public long Size { get; }
    }

    /// <summary>
    ///     Everything the program is allowed to do with the computer. It is read-only on purpose:
    ///     there is no way to write, move or delete anything through this interface.
    /// </summary>
    public interface ISystemView
    {
        /// <summary>Returns null when the key or the value does not exist.</summary>
        string GetRegistryValue(RegistryRoot root, string key, string name);

        /// <summary>Returns an empty list when the key does not exist or cannot be opened.</summary>
        IReadOnlyList<string> GetRegistrySubKeys(RegistryRoot root, string key);

        bool FileExists(string path);
        bool DirectoryExists(string path);
        byte[] ReadFile(string path);
        IReadOnlyList<string> GetFiles(string directory, string extension);
        IReadOnlyList<string> GetDirectories(string directory);

        /// <summary>Files directly inside a folder, with their sizes. Links to elsewhere are left out.</summary>
        IReadOnlyList<FileEntry> GetFileSizes(string directory);

        /// <summary>True for junctions and symbolic links, whose contents live somewhere else.</summary>
        bool IsLink(string directory);

        /// <summary>Roots of the drives that are ready to use, such as C:\.</summary>
        IReadOnlyList<string> GetDrives();

        string ProgramData { get; }
        string LocalAppData { get; }
    }
}
