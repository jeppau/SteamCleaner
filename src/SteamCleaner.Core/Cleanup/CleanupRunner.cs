using System;
using System.Collections.Generic;
using System.Linq;

namespace SteamCleaner.Core.Cleanup
{
    /// <summary>The only thing in the program that can remove something, and only to the Recycle Bin.</summary>
    public interface IRecycleBin
    {
        /// <summary>Throws an IOException when the item could not be moved.</summary>
        void Recycle(string path);
    }

    public sealed class CleanupResult
    {
        public int Moved { get; internal set; }
        public long MovedSize { get; internal set; }
        public List<string> Problems { get; } = new List<string>();
    }

    public static class CleanupRunner
    {
        /// <param name="chosen">What the user ticked.</param>
        /// <param name="current">A plan built again just now; anything it no longer contains is left alone.</param>
        public static CleanupResult Run(ISystemView system, IEnumerable<CleanupItem> chosen, CleanupPlan current,
            IRecycleBin bin, Action<string> progress = null)
        {
            var result = new CleanupResult();
            foreach (var item in chosen)
            {
                progress?.Invoke(item.Owner);
                var now = current.Items.FirstOrDefault(i =>
                    string.Equals(i.Path, item.Path, StringComparison.OrdinalIgnoreCase));
                if (now == null || Changed(item, now) || !IsSafe(item.Path))
                {
                    result.Problems.Add("Mudou desde a procura, por isso ficou como estava: " + item.Path);
                    continue;
                }

                try
                {
                    bin.Recycle(item.Path);
                    if (item.IsFolder ? system.DirectoryExists(item.Path) : system.FileExists(item.Path))
                    {
                        result.Problems.Add("Não foi possível mover: " + item.Path);
                        continue;
                    }
                    result.Moved++;
                    result.MovedSize += now.Size;
                }
                catch (Exception e) when (LauncherScanner.IsReadProblem(e))
                {
                    result.Problems.Add("Não foi possível mover: " + item.Path + " (" + e.Message + ")");
                }
            }
            return result;
        }

        private static bool Changed(CleanupItem before, CleanupItem now)
            => before.Kind != now.Kind || before.IsFolder != now.IsFolder || before.Caution != now.Caution ||
               // Steam rewrites its shader cache all the time; everything else should be as the user saw it.
               before.Kind != CleanupKind.ShaderCache && before.Size != now.Size;

        /// <summary>A full path on a drive, well below its root, without the wildcards the shell would expand.</summary>
        internal static bool IsSafe(string path)
            => path != null && path == WinPath.Normalize(path) && path.Length > 3 && char.IsLetter(path[0]) &&
               path[1] == ':' && path[2] == '\\' && path.Count(c => c == '\\') >= 3 &&
               path.IndexOfAny(new[] { '*', '?', '\0' }) < 0 &&
               !path.Split('\\').Any(p => p == "." || p == ".." || p.Length == 0);
    }
}
