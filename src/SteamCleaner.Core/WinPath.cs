using System;

namespace SteamCleaner.Core
{
    /// <summary>Windows path helpers that behave the same wherever the tests run.</summary>
    public static class WinPath
    {
        public static string Combine(params string[] parts)
        {
            var result = "";
            foreach (var part in parts)
            {
                if (string.IsNullOrEmpty(part)) continue;
                result = result.Length == 0 ? part : result.TrimEnd('\\', '/') + "\\" + part.Trim('\\', '/');
            }
            return result;
        }

        /// <summary>One spelling per folder: backslashes, no quotes, no trailing slash except for a drive root.</summary>
        public static string Normalize(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            path = path.Trim().Trim('"').Replace('/', '\\');
            var unc = path.StartsWith("\\\\", StringComparison.Ordinal);
            while (path.Contains("\\\\")) path = path.Replace("\\\\", "\\");
            if (unc) path = "\\" + path;
            path = path.TrimEnd('\\');
            if (path.Length == 0) return null;
            return path.EndsWith(":", StringComparison.Ordinal) ? path + "\\" : path;
        }

        public static string Name(string path)
        {
            path = Normalize(path) ?? "";
            return path.Substring(path.LastIndexOf('\\') + 1);
        }

        public static string Parent(string path)
        {
            path = Normalize(path) ?? "";
            var cut = path.LastIndexOf('\\');
            return cut <= 0 ? null : Normalize(path.Substring(0, cut));
        }

        public static bool IsRoot(string path)
        {
            path = Normalize(path);
            return path != null && path.Length == 3 && path[1] == ':';
        }
    }
}
