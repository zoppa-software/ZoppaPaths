using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Text;

namespace ZoppaPaths.Models
{
    /// <summary>
    /// 登録項目をタブ区切りのテキストで読み書きする。
    /// 各行は説明、対象、任意の使用時刻の順。# で始まる行は読み飛ばす。
    /// </summary>
    internal sealed class PathStore
    {
        /// <summary>登録データを読み書きするファイルのパス。</summary>
        private readonly string _file;

        /// <summary>登録項目を保存順に保持する。</summary>
        private readonly List<PathEntry> _entries = new List<PathEntry>();

        /// <summary>
        /// 保存ファイルを指定して初期化し、ファイルがあれば登録項目を読み込む。
        /// </summary>
        /// <param name="file">登録データの保存先。</param>
        public PathStore(string file)
        {
            _file = file;
            Load();
        }

        /// <summary>
        /// 登録項目を保存順に参照する。登録・削除などによる変更はこの一覧にも反映される。
        /// </summary>
        public IReadOnlyList<PathEntry> Entries
        {
            get { return _entries; }
        }

        /// <summary>
        /// ファイルやフォルダーの存在を確認する。IsUri が認識する URI は疎通確認なしで受け付ける。
        /// </summary>
        public static bool TargetExists(string path)
        {
            return IsUri(path) || Directory.Exists(path) || File.Exists(path);
        }

        /// <summary>
        /// 2 文字以上のスキームを持つ、file: 以外の絶対 URI かを判定する。
        /// </summary>
        public static bool IsUri(string path)
        {
            Uri uri;
            return Uri.TryCreate(path, UriKind.Absolute, out uri)
                && !uri.IsFile && uri.Scheme.Length > 1;
        }

        /// <summary>
        /// 前後の空白を除き、ファイルシステム上の対象を絶対パスに変換する。
        /// IsUri が認識する URI は前後の空白だけを除く。
        /// </summary>
        public static string Normalize(string path)
        {
            // 前後の空白を除く
            path = path.Trim();
            Uri uri;
            if (IsUri(path))
            {
                return path;
            }

            // file: URI を Windows のファイルシステムパスに変換する。
            if (path.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
                && Uri.TryCreate(path, UriKind.Absolute, out uri) && uri.IsFile)
            {
                path = uri.LocalPath;
            }

            string full;
            try
            {
                // 絶対パスに変換する。
                full = Path.GetFullPath(path);
            }
            catch (ArgumentException)
            {
                // 絶対パスへの変換に失敗した場合は、変換前の値を使って末尾の処理に進む。
                full = path.Trim();
            }

            // ドライブルートを保つため、3 文字を超える場合だけ末尾のバックスラッシュを除く。
            if (full.Length > 3)
            {
                full = full.TrimEnd('\\');
            }

            return full;
        }

        /// <summary>
        /// 対象を登録し、最近使用順に反映する時刻を記録して保存する。
        /// </summary>
        /// <returns>新規登録できた場合は <see langword="true"/>、登録済みの場合は <see langword="false"/>。</returns>
        public bool Add(string path, string summary = "")
        {
            // パスを正規化して登録済かを確認する
            string normalized = Normalize(path);
            if (IndexOf(normalized) >= 0)
            {
                return false;
            }

            // 登録済みの項目の使用時刻を更新して保存する。保存に失敗した場合はメモリ上の一覧から追加した項目を取り除く
            _entries.Add(new PathEntry(normalized, summary, GetNextUsedTicks()));
            try
            {
                Save();
                return true;
            }
            catch
            {
                // 保存に失敗したため、メモリ上の一覧から追加した項目を取り除く。
                _entries.RemoveAt(_entries.Count - 1);
                throw;
            }
        }

        /// <summary>
        /// 登録項目の説明を更新して保存する。使用時刻は保持する。
        /// </summary>
        /// <returns>対象が登録済みの場合は <see langword="true"/>、未登録の場合は <see langword="false"/>。</returns>
        public bool SetSummary(string path, string summary)
        {
            // パスを正規化して登録済かを確認する
            int index = IndexOf(Normalize(path));
            if (index < 0)
            {
                return false;
            }

            // 登録済みの項目の説明を更新して保存する。保存に失敗した場合は元の説明に戻す
            PathEntry entry = _entries[index];
            string previousSummary = entry.Summary;
            _entries[index] = new PathEntry(entry.Path, summary, entry.LastUsedTicks);
            try
            {
                // 保存に成功した場合は更新を確定する。
                Save();
                return true;
            }
            catch
            {
                // 保存に失敗したため、メモリ上の説明を元に戻す。
                _entries[index] = new PathEntry(entry.Path, previousSummary, entry.LastUsedTicks);
                throw;
            }
        }

        /// <summary>
        /// 指定した登録項目を削除して保存する。
        /// </summary>
        /// <returns>対象を削除した場合は <see langword="true"/>、未登録の場合は <see langword="false"/>。</returns>
        public bool Remove(string path)
        {
            // パスを正規化して登録済かを確認する
            int index = IndexOf(Normalize(path));
            if (index < 0)
            {
                return false;
            }

            PathEntry entry = _entries[index];
            _entries.RemoveAt(index);
            try
            {
                // 保存に成功した場合は削除を確定する。
                Save();
                return true;
            }
            catch
            {
                // 保存に失敗したため、削除した項目をメモリ上の元の位置に戻す。
                _entries.Insert(index, entry);
                throw;
            }
        }

        /// <summary>
        /// 登録済みの対象の使用時刻を更新して保存する。対象が未登録の場合は何も更新しない。
        /// </summary>
        public void MarkUsed(string path)
        {
            // パスを正規化して登録済かを確認する
            int index = IndexOf(Normalize(path));
            if (index < 0)
            {
                return;
            }

            // 登録済みの項目の使用時刻を更新して保存する。保存に失敗した場合は元の使用時刻に戻す
            _entries[index] = new PathEntry(_entries[index].Path, _entries[index].Summary, GetNextUsedTicks());
            Save();
        }

        /// <summary>
        /// 保存データの対象が絶対 URI、UNC パス、またはドライブから始まる絶対パスかを判定する。
        /// </summary>
        private static bool IsAbsoluteTarget(string path)
        {
            // UNC パスは \\ で始まる。ドライブから始まる絶対パスは 3 文字以上で、2 文字目が :、3 文字目が \ または /。
            return Uri.TryCreate(path, UriKind.Absolute, out _) || path.StartsWith(@"\\", StringComparison.Ordinal)
                || (path.Length >= 3 && path[1] == ':' && (path[2] == '\\' || path[2] == '/'));
        }

        /// <summary>
        /// 現在の UTC 時刻を基準に、同時刻や未来の記録より後になるよう、加算できる範囲で調整する。
        /// </summary>
        private long GetNextUsedTicks()
        {
            // 現在の UTC 時刻を基準に、同時刻や未来の記録より後になるよう、加算できる範囲で調整する。
            long ticks = DateTime.UtcNow.Ticks;

            // 登録済みの項目の使用時刻を確認し、現在時刻より後の記録があれば、最大値を超えない範囲で 1 ずつ加算する。
            foreach (PathEntry entry in _entries)
            {
                // 現在時刻より後の記録があれば、最大値を超えない範囲で 1 ずつ加算する
                if (entry.LastUsedTicks >= ticks && entry.LastUsedTicks < long.MaxValue)
                {
                    ticks = entry.LastUsedTicks + 1;
                }
            }

            return ticks;
        }

        /// <summary>
        /// 保存順に項目を読み込み、重複したパスは最初の項目を採用する。
        /// </summary>
        private void Load()
        {
            string[] lines;
            try
            {
                // 保存先が存在する場合は、登録項目を読み込む。BOM なしの UTF-8 で保存されていることを前提とする。
                lines = File.ReadAllLines(_file, Encoding.UTF8);
            }
            catch (IOException ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException)
            {
                // 保存先がまだ存在しない場合は、登録項目を空のままにする。
                return;
            }

            foreach (string raw in lines)
            {
                // 空行や # で始まる行はコメントとして読み飛ばす
                if (string.IsNullOrWhiteSpace(raw) || raw.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                // 説明と対象の2列が必要。3列目の使用時刻は省略できる。
                string[] fields = raw.Split('\t');
                if (fields.Length < 2 || fields.Length > 3)
                {
                    continue;
                }

                // 対象が絶対 URI、UNC パス、またはドライブから始まる絶対パスでなければ読み飛ばす
                string pathPart = fields[1].Trim();
                if (!IsAbsoluteTarget(pathPart))
                {
                    continue;
                }

                // 説明と対象を正規化し、使用時刻があれば long に変換する。重複したパスは最初の項目を採用する。
                string summary = fields[0].Trim();
                long ticks = 0;
                if (fields.Length == 3)
                {
                    long.TryParse(fields[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks);
                }

                string normalized = Normalize(pathPart);
                if (IndexOf(normalized) < 0)
                {
                    _entries.Add(new PathEntry(normalized, summary, Math.Max(0, ticks)));
                }
            }
        }

        /// <summary>
        /// 全登録項目を BOM なしの UTF-8 で書き出す。使用時刻がある項目は時刻も記録する。
        /// </summary>
        private void Save()
        {
            // 保存順に項目を文字列化する。説明が # で始まる行を、読み込み時にコメントとして扱わないようにする。
            var lines = new List<string>(_entries.Count);

            foreach (PathEntry entry in _entries)
            {
                // 説明が # で始まる行を、読み込み時にコメントとして扱わないようにする。
                string summary = entry.Summary.StartsWith("#", StringComparison.Ordinal)
                    ? " " + entry.Summary : entry.Summary;

                // 使用時刻がある項目は時刻も記録する
                string line = summary + "\t" + entry.Path;
                if (entry.LastUsedTicks > 0)
                {
                    line += "\t" + entry.LastUsedTicks.ToString(CultureInfo.InvariantCulture);
                }

                lines.Add(line);
            }

            File.WriteAllLines(_file, lines, new UTF8Encoding(false));
        }

        /// <summary>
        /// 正規化済みパスを大文字と小文字を区別せずに検索する。
        /// </summary>
        /// <returns>最初に一致した項目のインデックス。未登録の場合は -1。</returns>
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
    }
}
