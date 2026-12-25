using System.Collections.Generic;
using System.Linq;

namespace SteamCleaner.Core.Cleanup
{
    public enum CleanupKind
    {
        Installers,
        ShaderCache,
        Downloads,
        Leftovers
    }

    /// <summary>What a leftover folder seems to hold. Anything but None is never ticked along with the rest.</summary>
    public enum LeftoverContents
    {
        None,
        Mods,
        Saves
    }

    /// <summary>One file or one whole folder that could be cleaned.</summary>
    public sealed class CleanupItem
    {
        public CleanupItem(CleanupKind kind, string owner, string path, bool isFolder, long size, string caution = null,
            LeftoverContents contents = LeftoverContents.None)
        {
            Kind = kind;
            Owner = owner;
            Path = path;
            IsFolder = isFolder;
            Size = size;
            Caution = caution;
            Contents = contents;
        }

        public CleanupKind Kind { get; }

        /// <summary>The game it belongs to, as shown to the user.</summary>
        public string Owner { get; }

        public string Path { get; }
        public bool IsFolder { get; }
        public long Size { get; }

        /// <summary>Why a person should look before choosing it, or null when it can be suggested.</summary>
        public string Caution { get; }

        public LeftoverContents Contents { get; }

        public bool Suggested => Caution == null;
    }

    public sealed class CleanupPlan
    {
        private readonly List<CleanupItem> items = new List<CleanupItem>();
        private readonly List<string> notes = new List<string>();

        public IReadOnlyList<CleanupItem> Items => items;
        public IReadOnlyList<string> Notes => notes;
        public long SuggestedSize => items.Where(i => i.Suggested).Sum(i => i.Size);
        public long ReviewSize => items.Where(i => !i.Suggested).Sum(i => i.Size);

        internal void Add(CleanupItem item) => items.Add(item);

        internal void Note(string text)
        {
            if (!notes.Contains(text)) notes.Add(text);
        }
    }
}
