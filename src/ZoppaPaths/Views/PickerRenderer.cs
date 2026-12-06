using System;
using System.Collections.Generic;
using System.Text;
using ZoppaPaths.Localization;
using ZoppaPaths.Models;
using ZoppaPaths.ViewModels;

namespace ZoppaPaths.Views
{
    /// <summary>ピッカーの一覧、メッセージ、ステータスや入力欄を、端末に書き込める描画文字列に組み立てる。</summary>
    internal sealed class PickerRenderer
    {
        /// <summary>端末の文字装飾や色を既定値へ戻す SGR シーケンス。</summary>
        private const string Reset = "\u001b[0m";
        /// <summary>メッセージ、ステータス、入力欄、項目の説明に適用する配色。</summary>
        private readonly CommandColors _colors;

        /// <summary>指定の配色でピッカーの描画を組み立てる。</summary>
        public PickerRenderer(CommandColors colors)
        {
            _colors = colors;
        }

        /// <summary>一覧と下部の表示領域を描画し、入力中はカーソルも表示する。</summary>
        /// <param name="items">現在の表示順に並んだ項目。</param>
        /// <param name="top">表示を開始する項目のインデックス。</param>
        /// <param name="selected">選択中の項目のインデックス。</param>
        /// <param name="rows">一覧に使える行数。</param>
        /// <param name="width">各行に使える表示列数。</param>
        /// <param name="message">上段のメッセージ。null の場合は上段を省く。</param>
        /// <param name="status">入力中以外に下段へ表示するステータス。</param>
        /// <param name="command">入力中のエディター。入力中以外は null。</param>
        /// <param name="commandPrompt">入力欄に付けるプロンプト。null の場合は既定のプロンプト。</param>
        /// <returns>端末の制御シーケンスを含む描画文字列。</returns>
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
                // 行頭からカーソル直前までを再出力し、端末自身の文字幅の計算でカーソル列を合わせる。
                frame.Append('\r').Append(view, 0, caretOffset).Append(Reset).Append("\u001b[?25h");
            }

            return frame.ToString();
        }

        /// <summary>
        /// ASCII を 1 列、それ以外の UTF-16 コード単位を 2 列と見なし、指定幅に切り詰める。制御文字は空白に置き換える。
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
        /// Fit と同じ幅の概算で右側を空白で埋め、選択行の反転表示を行末まで伸ばす。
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

        /// <summary>一覧の一行を組み立てる。表示項目がなければ、最初の行に案内を表示する。</summary>
        private string BuildLine(IReadOnlyList<PathEntry> items, int top, int selected, int line, int width)
        {
            if (items.Count == 0 && line == 0)
            {
                return PadTo(Fit(Resources.NoMatchingEntries, width), width);
            }

            int index = top + line;
            return index < items.Count ? BuildEntry(items[index], index == selected, width) : string.Empty;
        }

        /// <summary>パスと説明、存在しない場合の表示を組み立て、選択行の反転表示や説明の色を適用する。</summary>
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
    }
}
