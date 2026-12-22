using System;
using System.Collections.Generic;
using System.Linq;

namespace SteamCleaner.Core
{
    public sealed class DetectedGame
    {
        public DetectedGame(string name, string path)
        {
            Path = WinPath.Normalize(path);
            Name = string.IsNullOrWhiteSpace(name) ? WinPath.Name(path) : name.Trim();
        }

        public string Name { get; }
        public string Path { get; }
    }

    public enum LauncherStatus
    {
        NotInstalled,
        NoGames,
        Found
    }

    public sealed class LauncherReport
    {
        private readonly List<DetectedGame> games = new List<DetectedGame>();
        private readonly List<string> notes = new List<string>();

        public LauncherReport(string launcher)
        {
            Launcher = launcher;
        }

        public string Launcher { get; }
        public bool Installed { get; set; }
        public IReadOnlyList<DetectedGame> Games => games;

        /// <summary>What was read and what went wrong, in the words shown to the user.</summary>
        public IReadOnlyList<string> Notes => notes;

        public LauncherStatus Status => games.Count > 0
            ? LauncherStatus.Found
            : Installed ? LauncherStatus.NoGames : LauncherStatus.NotInstalled;

        public void Note(string text)
        {
            if (!notes.Contains(text)) notes.Add(text);
        }

        public bool Has(string path)
        {
            path = WinPath.Normalize(path);
            return games.Any(g => string.Equals(g.Path, path, StringComparison.OrdinalIgnoreCase));
        }

        public void Add(string name, string path)
        {
            if (WinPath.Normalize(path) != null && !Has(path)) games.Add(new DetectedGame(name, path));
        }

        internal int RemoveGames(Predicate<DetectedGame> match) => games.RemoveAll(match);
        internal void Sort() => games.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
    }
}
