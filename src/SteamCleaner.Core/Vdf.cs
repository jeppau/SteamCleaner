using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SteamCleaner.Core
{
    /// <summary>Reader for Valve's text format, used by libraryfolders.vdf and appmanifest_*.acf.</summary>
    public sealed class VdfNode
    {
        private readonly List<KeyValuePair<string, VdfNode>> children = new List<KeyValuePair<string, VdfNode>>();

        public string Value { get; private set; }
        public IEnumerable<KeyValuePair<string, VdfNode>> Children => children;

        public VdfNode this[string key] => children
            .Where(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase))
            .Select(c => c.Value).FirstOrDefault();

        public static VdfNode Parse(string text)
        {
            var position = 0;
            return ParseChildren(text, ref position, 0);
        }

        private static VdfNode ParseChildren(string text, ref int position, int depth)
        {
            if (depth > 64) throw new FormatException("VDF nested too deeply");
            var node = new VdfNode();
            while (true)
            {
                var key = NextToken(text, ref position, out var quoted);
                if (key == null || !quoted && key == "}") return node;
                var value = NextToken(text, ref position, out quoted);
                if (value == null) return node;
                node.children.Add(new KeyValuePair<string, VdfNode>(key, !quoted && value == "{"
                    ? ParseChildren(text, ref position, depth + 1)
                    : new VdfNode { Value = value }));
            }
        }

        private static string NextToken(string text, ref int position, out bool quoted)
        {
            quoted = false;
            while (position < text.Length)
            {
                var c = text[position];
                if (char.IsWhiteSpace(c) || c == '\uFEFF')
                {
                    position++;
                }
                else if (c == '/' && position + 1 < text.Length && text[position + 1] == '/')
                {
                    while (position < text.Length && text[position] != '\n') position++;
                }
                else
                {
                    break;
                }
            }
            if (position >= text.Length) return null;

            if (text[position] == '{' || text[position] == '}') return text[position++].ToString();

            var token = new StringBuilder();
            if (text[position] == '"')
            {
                quoted = true;
                for (position++; position < text.Length && text[position] != '"'; position++)
                {
                    if (text[position] == '\\' && position + 1 < text.Length &&
                        (text[position + 1] == '\\' || text[position + 1] == '"')) position++;
                    token.Append(text[position]);
                }
                position++;
                return token.ToString();
            }

            while (position < text.Length && !char.IsWhiteSpace(text[position]) &&
                   "{}\"".IndexOf(text[position]) < 0) token.Append(text[position++]);
            return token.ToString();
        }
    }
}
