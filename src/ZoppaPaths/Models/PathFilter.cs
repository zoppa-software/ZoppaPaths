using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace ZoppaPaths.Models
{
    /// <summary>登録項目に対する検索語と一致条件を保持する。</summary>
    internal sealed class PathFilter
    {
        private const string AnyOption = "--any";
        // \G で直前の語の末尾から検索し、不正な引用符を読み飛ばさない。
        private static readonly Regex TermPattern = new Regex(
            "\\G\\s*(?:\"([^\"]*)\"|([^\\s\"]+))(?=\\s|$)");

        private readonly string[] _terms;
        private readonly bool _matchAny;

        public PathFilter(string[] terms, bool matchAny = false)
        {
            _terms = terms;
            _matchAny = matchAny;
            DisplayText = (matchAny ? AnyOption + " " : string.Empty) +
                string.Join(" ", terms.Select(term =>
                    term.Any(char.IsWhiteSpace) ? "\"" + term + "\"" : term));
        }

        public string DisplayText { get; }

        public static PathFilter FromArguments(string[] args, int startIndex)
        {
            bool matchAny = startIndex < args.Length &&
                string.Equals(args[startIndex], AnyOption, StringComparison.OrdinalIgnoreCase);
            int firstTerm = matchAny ? startIndex + 1 : startIndex;
            return firstTerm == args.Length
                ? null
                : new PathFilter(args.Skip(firstTerm).ToArray(), matchAny);
        }

        public static PathFilter FromCommandText(string text)
        {
            text = text.Trim();
            if (text.Length == 0)
            {
                return new PathFilter(Array.Empty<string>());
            }

            MatchCollection matches = TermPattern.Matches(text);
            if (matches.Count == 0)
            {
                return null;
            }

            Match last = matches[matches.Count - 1];
            if (last.Index + last.Length != text.Length)
            {
                return null;
            }

            string[] args = matches.Cast<Match>()
                .Select(match => match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value)
                .ToArray();
            return FromArguments(args, 0);
        }

        public bool Matches(PathEntry entry)
        {
            return _matchAny ? _terms.Any(entry.Matches) : _terms.All(entry.Matches);
        }
    }
}
