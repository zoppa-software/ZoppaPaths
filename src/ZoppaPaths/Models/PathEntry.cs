using System;

namespace ZoppaPaths.Models
{
    /// <summary>
    /// ファイル、フォルダー、または URI の登録項目を表す。
    /// </summary>
    internal sealed class PathEntry
    {
        /// <summary>
        /// <see cref="PathEntry"/> クラスの新しいインスタンスを初期化します。
        /// </summary>
        /// <param name="path">登録するパス。</param>
        /// <param name="summary">パスの概要。</param>
        /// <param name="lastUsedTicks">パスが最後に使用された日時を表すTicks値。</param>
        public PathEntry(string path, string summary, long lastUsedTicks)
        {
            Path = path;
            Summary = summary;
            LastUsedTicks = lastUsedTicks;
        }

        /// <summary>
        /// 登録したファイル、フォルダー、または URI の正規化済みの文字列。
        /// </summary>
        public string Path { get; }

        /// <summary>
        /// 登録項目の説明。未設定の場合は空文字列。
        /// </summary>
        public string Summary { get; }

        /// <summary>
        /// 最近使用順に使う UTC の Ticks。登録時と使用時に記録する。
        /// 時刻が記録されていない項目は 0。
        /// </summary>
        public long LastUsedTicks { get; }

        /// <summary>
        /// パスまたは説明に検索文字列が含まれるかを、大文字と小文字を区別せずに判定する。
        /// </summary>
        public bool Matches(string filter)
        {
            return Path.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0
                || Summary.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
