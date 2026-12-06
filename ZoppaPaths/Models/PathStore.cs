using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Text;

namespace ZoppaPaths.Models
{
    /// <summary>
    /// 登録パス 1 件。LastUsedTicks は登録時または最後に使用した日時 (UTC の Ticks)。0 は未使用。
    /// </summary>
    internal sealed class PathEntry
    {
        public string Path { get; set; }
        public string Summary { get; set; } = string.Empty;

        public bool Matches(string filter)
        {
            return Path.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0
                || Summary.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public long LastUsedTicks { get; set; }
    }

    /// <summary>
    /// 登録データを概要、パス、使用時刻の順で保存する。
    /// 「パス&lt;TAB&gt;最終使用日時(Ticks)」の形式も読める。# で始まる行はコメント。
    /// </summary>
    internal sealed class PathStore
    {
        private readonly string _file;
        private readonly List<PathEntry> _entries = new List<PathEntry>();

        public PathStore(string file)
        {
            _file = file;
            Load();
        }

        public IReadOnlyList<PathEntry> Entries
        {
            get { return _entries; }
        }

        public bool Add(string path, string summary = "")
        {
            string normalized = Normalize(path);
            if (IndexOf(normalized) >= 0)
            {
                return false;
            }

            _entries.Add(new PathEntry { Path = normalized, Summary = summary, LastUsedTicks = GetNextUsedTicks() });
            try
            {
                Save();
                return true;
            }
            catch
            {
                _entries.RemoveAt(_entries.Count - 1);
                throw;
            }
        }

        public bool SetSummary(string path, string summary)
        {
            int index = IndexOf(Normalize(path));
            if (index < 0)
            {
                return false;
            }

            PathEntry entry = _entries[index];
            string previousSummary = entry.Summary;
            entry.Summary = summary;
            try
            {
                Save();
                return true;
            }
            catch
            {
                entry.Summary = previousSummary;
                throw;
            }
        }

        private long GetNextUsedTicks()
        {
            long ticks = DateTime.UtcNow.Ticks;
            foreach (PathEntry entry in _entries)
            {
                if (entry.LastUsedTicks >= ticks && entry.LastUsedTicks < long.MaxValue)
                {
                    ticks = entry.LastUsedTicks + 1;
                }
            }

            return ticks;
        }

        public bool Remove(string path)
        {
            int index = IndexOf(Normalize(path));
            if (index < 0)
            {
                return false;
            }

            PathEntry entry = _entries[index];
            _entries.RemoveAt(index);
            try
            {
                Save();
                return true;
            }
            catch
            {
                _entries.Insert(index, entry);
                throw;
            }
        }

        /// <summary>
        /// 指定パスを「今使用した」ことにする。並び順 (最近使用順) に反映される。
        /// </summary>
        public void MarkUsed(string path)
        {
            int index = IndexOf(Normalize(path));
            if (index < 0)
            {
                return;
            }

            _entries[index].LastUsedTicks = GetNextUsedTicks();
            Save();
        }

        private void Load()
        {
            if (!File.Exists(_file))
            {
                return;
            }

            foreach (string raw in File.ReadAllLines(_file, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(raw) || raw.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                string[] fields = raw.Split('\t');
                // 旧形式の二列は「絶対パスまたは URI<TAB>時刻」。
                bool legacyTimestamp = fields.Length == 2
                    && IsAbsoluteTarget(fields[0]) && !IsAbsoluteTarget(fields[1]);
                bool hasSummary = fields.Length >= 2 && !legacyTimestamp;
                int pathIndex = hasSummary ? 1 : 0;
                string summary = hasSummary ? fields[0].Trim() : string.Empty;
                string pathPart = fields[pathIndex].Trim();
                long ticks = 0;
                if (fields.Length > pathIndex + 1)
                {
                    long.TryParse(fields[pathIndex + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks);
                }

                if (pathPart.Length == 0)
                {
                    continue;
                }

                string normalized = Normalize(pathPart);
                if (IndexOf(normalized) < 0)
                {
                    _entries.Add(new PathEntry { Path = normalized, Summary = summary, LastUsedTicks = Math.Max(0, ticks) });
                }
            }
        }

        private void Save()
        {
            var lines = new List<string>(_entries.Count);
            foreach (PathEntry entry in _entries)
            {
                string summary = entry.Summary.StartsWith("#", StringComparison.Ordinal)
                    ? " " + entry.Summary : entry.Summary;
                string line = summary + "\t" + entry.Path;
                if (entry.LastUsedTicks > 0)
                {
                    line += "\t" + entry.LastUsedTicks.ToString(CultureInfo.InvariantCulture);
                }

                lines.Add(line);
            }

            File.WriteAllLines(_file, lines, new UTF8Encoding(false));
        }

        private int IndexOf(string normalized)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (string.Equals(_entries[i].Path, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// 絶対パスに正規化する。末尾の '\' は除去 (ドライブルートは除く)。
        /// </summary>
        private static bool IsAbsoluteTarget(string path)
        {
            path = path.Trim();
            return IsUri(path) || path.StartsWith(@"\\", StringComparison.Ordinal)
                || (path.Length >= 3 && path[1] == ':' && (path[2] == '\\' || path[2] == '/'));
        }

        public static bool TargetExists(string path)
        {
            return IsUri(path) || Directory.Exists(path) || File.Exists(path);
        }

        public static bool IsUri(string path)
        {
            Uri uri;
            return Uri.TryCreate(path, UriKind.Absolute, out uri)
                && !uri.IsFile && uri.Scheme.Length > 1;
        }

        public static string Normalize(string path)
        {
            path = path.Trim();
            Uri uri;
            if (IsUri(path))
            {
                return path;
            }

            if (path.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
                && Uri.TryCreate(path, UriKind.Absolute, out uri) && uri.IsFile)
            {
                path = uri.LocalPath;
            }

            string full;
            try
            {
                full = Path.GetFullPath(path);
            }
            catch (ArgumentException)
            {
                full = path.Trim();
            }

            if (full.Length > 3)
            {
                full = full.TrimEnd('\\');
            }

            return full;
        }
    }
}
