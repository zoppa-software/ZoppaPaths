using System;
using System.Collections.Generic;
using ZoppaPaths.Models;

namespace ZoppaPaths.ViewModels
{
    internal sealed class PickerViewModel
    {
        private readonly IReadOnlyList<PathEntry> _entries;
        private readonly List<PathEntry> _visible = new List<PathEntry>();

        public PickerViewModel(IReadOnlyList<PathEntry> entries)
        {
            _entries = entries;
            Refresh();
        }

        public IReadOnlyList<PathEntry> Items => _visible;
        public int TotalCount => _entries.Count;
        public int SelectedIndex { get; private set; }
        public int Top { get; private set; }
        public bool SortByRecent { get; private set; } = true;
        public string Filter { get; private set; } = string.Empty;
        public string SelectedPath => _visible.Count == 0 ? null : _visible[SelectedIndex].Path;

        public void SetFilter(string filter)
        {
            Filter = filter;
            Refresh();
        }

        public void SetSort(bool sortByRecent)
        {
            SortByRecent = sortByRecent;
            Resort();
        }

        public void Refresh()
        {
            string keepPath = SelectedPath;
            _visible.Clear();
            foreach (PathEntry entry in _entries)
            {
                if (entry.Matches(Filter))
                {
                    _visible.Add(entry);
                }
            }

            ApplySort(keepPath);
        }

        public void Resort()
        {
            ApplySort(SelectedPath);
        }

        public void Select(int index)
        {
            SelectedIndex = Math.Max(0, Math.Min(index, _visible.Count - 1));
        }

        public void RemoveSelectedFromView()
        {
            _visible.RemoveAt(SelectedIndex);
            Select(SelectedIndex);
        }

        public int IndexAtLine(int line, int rows)
        {
            if (line < 0 || line >= rows)
            {
                return -1;
            }

            int index = Top + line;
            return index < _visible.Count ? index : -1;
        }

        public void EnsureVisible(int rows)
        {
            if (SelectedIndex < Top)
            {
                Top = SelectedIndex;
            }

            if (SelectedIndex >= Top + rows)
            {
                Top = SelectedIndex - rows + 1;
            }

            Top = Math.Max(0, Math.Min(Top, _visible.Count - rows));
        }

        private void ApplySort(string keepPath)
        {
            Comparison<PathEntry> comparison = SortByRecent
                ? (Comparison<PathEntry>)CompareRecent
                : CompareName;
            _visible.Sort(comparison);

            int index = keepPath == null ? -1 : _visible.FindIndex(
                item => string.Equals(item.Path, keepPath, StringComparison.OrdinalIgnoreCase));
            SelectedIndex = Math.Max(0, index);
        }

        internal static int CompareName(PathEntry a, PathEntry b)
        {
            return string.Compare(a.Path, b.Path, StringComparison.CurrentCultureIgnoreCase);
        }

        internal static int CompareRecent(PathEntry a, PathEntry b)
        {
            int byTime = b.LastUsedTicks.CompareTo(a.LastUsedTicks);
            return byTime != 0 ? byTime : CompareName(a, b);
        }
    }
}
