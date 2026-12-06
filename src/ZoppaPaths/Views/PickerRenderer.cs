using System;
using System.Collections.Generic;
using System.Text;
using ZoppaPaths.Localization;
using ZoppaPaths.Models;
using ZoppaPaths.ViewModels;

namespace ZoppaPaths.Views
{
    internal sealed class PickerRenderer
    {
        private const string Reset = "\u001b[0m";
        private readonly CommandColors _colors;

        public PickerRenderer(CommandColors colors)
        {
            _colors = colors;
        }

        public string Render(IReadOnlyList<PathEntry> items, int top, int selected, int rows, int width,
            string message, string status, CommandLineEditor command, string commandPrompt = null)
        {
            var frame = new StringBuilder("\u001b[?25l");
            for (int line = 0; line < rows; line++)
            {
                frame.Append("\u001b[").Append(line + 1).Append(";1H");
                frame.Append(BuildLine(items, top, selected, line, width));
                frame.Append("\u001b[K");
            }

            int statusRow = rows + 1;
            if (message != null)
            {
                frame.Append("\u001b[").Append(statusRow++).Append(";1H").Append(_colors.Style);
                frame.Append(Fit(message, width)).Append("\u001b[K");
            }

            frame.Append("\u001b[").Append(statusRow).Append(";1H").Append(_colors.Style);
            if (command == null)
            {
                frame.Append(Fit(status, width)).Append("\u001b[K").Append(Reset);
            }
            else
            {
                string prompt = Fit(commandPrompt ?? Resources.PickerCommandPrompt, width);
                string view = command.BuildView(prompt, width, out int caretOffset);
                frame.Append(view).Append("\u001b[K");
                // Replay the text before the caret so the terminal determines its actual column.
                frame.Append('\r').Append(view, 0, caretOffset).Append(Reset).Append("\u001b[?25h");
            }

            return frame.ToString();
        }

        private string BuildLine(IReadOnlyList<PathEntry> items, int top, int selected, int line, int width)
        {
            if (items.Count == 0 && line == 0)
            {
                return PadTo(Fit(Resources.NoMatchingEntries, width), width);
            }

            int index = top + line;
            return index < items.Count ? BuildEntry(items[index], index == selected, width) : string.Empty;
        }

        private string BuildEntry(PathEntry entry, bool selected, int width)
        {
            string path = entry.Path;
            bool exists = PathStore.TargetExists(path);

            string label = (selected ? "> " : "  ") + path;
            string summary = entry.Summary.Length == 0 ? string.Empty : "  " + entry.Summary;
            string text = Fit(label + summary + (exists ? string.Empty : Resources.MissingMarker), width);
            string rowStyle = selected ? "\u001b[7m" : exists ? string.Empty : "\u001b[90m";
            if (summary.Length == 0 || text.Length <= label.Length)
            {
                return rowStyle + PadTo(text, width) + (rowStyle.Length == 0 ? string.Empty : Reset);
            }

            string padded = PadTo(text, width);
            int summaryEnd = Math.Min(label.Length + summary.Length, text.Length);
            string summaryStyle = selected ? _colors.SelectedSummaryStyle : _colors.SummaryStyle;
            return rowStyle + padded.Substring(0, label.Length)
                + summaryStyle + padded.Substring(label.Length, summaryEnd - label.Length)
                + Reset + rowStyle + padded.Substring(summaryEnd) + Reset;
        }

        /// <summary>
        /// 表示幅 (ASCII=1, それ以外=2 とみなす) で width を超えないように切り詰める。
        /// </summary>
        private static string Fit(string s, int width)
        {
            var sb = new StringBuilder();
            int used = 0;
            foreach (char c in s)
            {
                int w = c < 0x80 ? 1 : 2;
                if (used + w > width)
                {
                    break;
                }

                sb.Append(char.IsControl(c) ? ' ' : c);
                used += w;
            }

            return sb.ToString();
        }

        /// <summary>
        /// 表示幅 (Fit と同じ計算) で width まで空白を埋める。ハイライトを行全体に広げるため。
        /// </summary>
        private static string PadTo(string s, int width)
        {
            int used = 0;
            foreach (char c in s)
            {
                used += c < 0x80 ? 1 : 2;
            }

            return used >= width ? s : s + new string(' ', width - used);
        }
    }
}
