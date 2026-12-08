using System;
using System.Collections.Generic;
using ZoppaPaths.Models;

namespace ZoppaPaths.ViewModels
{
    /// <summary>ピッカーに表示する項目を絞り込み、並び順、選択位置、スクロール位置を管理する。</summary>
    internal sealed class PickerViewModel
    {
        /// <summary>絞り込み前の登録項目の参照。</summary>
        private readonly IReadOnlyList<PathEntry> _entries;
        /// <summary>絞り込みと並べ替えを適用した表示用の一覧。</summary>
        private readonly List<PathEntry> _visible = new List<PathEntry>();
        private PathFilter _filter;

        /// <summary>登録項目と初期検索語から表示一覧を作る。</summary>
        public PickerViewModel(IReadOnlyList<PathEntry> entries, string filter = "")
            : this(entries, new PathFilter(new[] { filter }))
        {
        }

        public PickerViewModel(IReadOnlyList<PathEntry> entries, PathFilter filter)
        {
            _entries = entries;
            _filter = filter;
            Refresh();
        }

        /// <summary>現在の表示順に並んだ項目。</summary>
        public IReadOnlyList<PathEntry> Items => _visible;
        /// <summary>絞り込み前の登録件数。</summary>
        public int TotalCount => _entries.Count;
        /// <summary>表示一覧での選択位置。先頭は 0 で、空の一覧でも 0 を保持する。</summary>
        public int SelectedIndex { get; private set; }
        /// <summary>画面の先頭行に表示する項目のインデックス。</summary>
        public int Top { get; private set; }
        /// <summary>最近使用順なら true、名前順なら false。</summary>
        public bool SortByRecent { get; private set; } = true;
        /// <summary>パスまたは説明を絞り込む検索語。空文字列は全件表示を表す。</summary>
        public string Filter => _filter.DisplayText;
        /// <summary>選択中の項目のパスまたは URI。表示一覧が空なら null。</summary>
        public string SelectedPath => _visible.Count == 0 ? null : _visible[SelectedIndex].Path;

        /// <summary>検索語を変更し、登録項目から表示一覧を作り直す。</summary>
        public void SetFilter(string filter)
        {
            SetFilter(new PathFilter(new[] { filter }));
        }

        public void SetFilter(PathFilter filter)
        {
            _filter = filter;
            Refresh();
        }

        /// <summary>並び順を切り替え、表示中の一覧に適用する。</summary>
        public void SetSort(bool sortByRecent)
        {
            SortByRecent = sortByRecent;
            Resort();
        }

        /// <summary>登録項目から一覧を作り直し、選択していた項目が残っていれば選択を維持する。</summary>
        public void Refresh()
        {
            // 選択中のパスを保持しておき、絞り込み後に同じパスが残っていれば選択を維持する
            string keepPath = SelectedPath;

            // 絞り込みを適用して表示一覧を作る
            _visible.Clear();
            foreach (PathEntry entry in _entries)
            {
                if (_filter.Matches(entry))
                {
                    _visible.Add(entry);
                }
            }

            // 並び順を適用し、選択位置を調整する
            ApplySort(keepPath);
        }

        /// <summary>表示中の項目に現在の並び順を適用し、選択した項目を維持する。</summary>
        public void Resort()
        {
            ApplySort(SelectedPath);
        }

        /// <summary>指定位置を表示一覧の範囲内に収めて選択する。</summary>
        public void Select(int index)
        {
            SelectedIndex = Math.Max(0, Math.Min(index, _visible.Count - 1));
        }

        /// <summary>選択項目を表示一覧から外し、残った項目に合わせて選択位置を調整する。</summary>
        public void RemoveSelectedFromView()
        {
            _visible.RemoveAt(SelectedIndex);
            Select(SelectedIndex);
        }

        /// <summary>画面上の行番号を、スクロール位置を考慮した表示一覧のインデックスに変換する。</summary>
        /// <returns>対応する項目のインデックス。表示範囲外や空行の場合は -1。</returns>
        public int IndexAtLine(int line, int rows)
        {
            // 行番号が表示範囲外なら -1 を返す
            if (line < 0 || line >= rows)
            {
                return -1;
            }

            // スクロール位置を考慮して表示一覧のインデックスに変換する
            int index = Top + line;
            return index < _visible.Count ? index : -1;
        }

        /// <summary>選択行が見えるように表示開始位置を調整し、一覧の範囲内に収める。</summary>
        public void EnsureVisible(int rows)
        {
            // 選択行が表示範囲の上端より上にある場合は、選択行を上端に合わせる
            if (SelectedIndex < Top)
            {
                Top = SelectedIndex;
            }

            // 選択行が表示範囲の下端より下にある場合は、選択行を下端に合わせる
            if (SelectedIndex >= Top + rows)
            {
                Top = SelectedIndex - rows + 1;
            }

            Top = Math.Max(0, Math.Min(Top, _visible.Count - rows));
        }

        /// <summary>現在のカルチャを使い、大文字と小文字を区別せずにパスを比較する。</summary>
        internal static int CompareName(PathEntry a, PathEntry b)
        {
            return string.Compare(a.Path, b.Path, StringComparison.CurrentCultureIgnoreCase);
        }

        /// <summary>使用時刻の降順で比較し、同じ時刻の項目は名前順で比較する。</summary>
        internal static int CompareRecent(PathEntry a, PathEntry b)
        {
            int byTime = b.LastUsedTicks.CompareTo(a.LastUsedTicks);
            return byTime != 0 ? byTime : CompareName(a, b);
        }

        /// <summary>指定のパスを選択したまま並べ替える。対象が一覧から外れた場合は先頭に戻す。</summary>
        private void ApplySort(string keepPath)
        {
            // 並び順を決める比較関数を選ぶ
            Comparison<PathEntry> comparison = SortByRecent
                ? (Comparison<PathEntry>)CompareRecent
                : CompareName;
            _visible.Sort(comparison);

            // 選択中のパスが残っていれば選択を維持し、なければ先頭を選択する
            int index = keepPath == null ? -1 : _visible.FindIndex(
                item => string.Equals(item.Path, keepPath, StringComparison.OrdinalIgnoreCase));
            SelectedIndex = Math.Max(0, index);
        }
    }
}
