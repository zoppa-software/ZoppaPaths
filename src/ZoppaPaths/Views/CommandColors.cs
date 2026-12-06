using System;
using System.Collections.Specialized;
using System.Configuration;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ZoppaPaths.Infrastructure;

namespace ZoppaPaths.Views
{
    /// <summary>
    /// コンソールや端末から取得した色を基に、コマンド欄と項目の説明に使う色指定を組み立てる。
    /// </summary>
    internal sealed class CommandColors
    {
        /// <summary>端末の既定の前景色と背景色を問い合わせる OSC 10、OSC 11 の制御シーケンス。</summary>
        internal const string Query = "\u001b]10;?\a\u001b]11;?\a";

        /// <summary>前景色を表す OSC 10 応答の先頭部分。</summary>
        private const string ForegroundReply = "\u001b]10;rgb:";

        /// <summary>背景色を表す OSC 11 応答の先頭部分。</summary>
        private const string BackgroundReply = "\u001b]11;rgb:";

        /// <summary>OSC 10 または OSC 11 の応答から、応答種別と RGB の各成分を取り出す。</summary>
        private static readonly Regex ColorReply = new Regex(
            @"\A\x1B\](10|11);rgb:([0-9a-f]{1,4})/([0-9a-f]{1,4})/([0-9a-f]{1,4})(?:\x07|\x9C|\x1B\\)\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>入力イベントを通じて分割して届く色応答を一時的に蓄積する。</summary>
        private readonly StringBuilder _reply = new StringBuilder();

        /// <summary>コマンド欄に対して設定ファイルで指定した前景色。</summary>
        private readonly int? _foregroundOverride;

        /// <summary>コマンド欄に対して設定ファイルで指定した背景色。</summary>
        private readonly int? _backgroundOverride;

        /// <summary>設定で上書きする前の前景色。端末からの応答で更新する。</summary>
        private int _foreground;

        /// <summary>設定で上書きする前の背景色。端末からの応答で更新する。</summary>
        private int _background;

        //// <summary>端末の基準色と設定ファイルの上書き指定から、最初の表示色を決める。</summary>
        /// <summary>
        /// 端末の基準色と設定ファイルの上書き指定から、初期表示色を設定します。
        /// </summary>
        /// <param name="settings">コマンドの前景色と背景色の上書き設定を含むコレクション。</param>
        /// <param name="foreground">端末の基準前景色を表す RGB 値。</param>
        /// <param name="background">端末の基準背景色を表す RGB 値。</param>
        internal CommandColors(NameValueCollection settings, int foreground, int background)
        {
            _foregroundOverride = ReadRgb(settings["CommandForegroundColor"]);
            _backgroundOverride = ReadRgb(settings["CommandBackgroundColor"]);
            _foreground = foreground;
            _background = background;
            UpdateStyle();
        }

        /// <summary>コマンド欄とステータス欄に適用する前景色と背景色の制御シーケンス。</summary>
        internal string Style { get; private set; }

        /// <summary>通常行の説明に適用する前景色の制御シーケンス。</summary>
        internal string SummaryStyle { get; private set; }

        /// <summary>反転表示された選択行の説明に適用する色の制御シーケンス。</summary>
        internal string SelectedSummaryStyle { get; private set; }

        /// <summary>
        /// コンソールの基準色とアプリケーション設定から、初期配色を組み立てる。
        /// </summary>
        /// <param name="output">コンソール画面バッファーのハンドル。</param>
        /// <returns>基準色と上書き指定を反映した配色。</returns>
        internal static CommandColors Load(IntPtr output)
        {
            // 画面バッファーの配色を初期値にする。取得できない場合は白の前景色と黒の背景色を使う。
            int foreground;
            int background;
            if (!NativeConsole.TryReadColors(output, out foreground, out background))
            {
                foreground = 0xFFFFFF;
                background = 0;
            }

            // 設定が読み込めない場合は、上書き指定なしで配色を初期化する。
            NameValueCollection settings;
            try
            {
                settings = ConfigurationManager.AppSettings;
            }
            catch (ConfigurationErrorsException)
            {
                settings = new NameValueCollection();
            }

            // 取得した基準色に、設定ファイルの上書き指定を適用できる状態にする。
            return new CommandColors(settings, foreground, background);
        }

        /// <summary>入力イベントから端末の色応答を組み立て、有効な応答がそろったときに配色を更新する。</summary>
        /// <param name="key">入力イベントのキー情報。</param>
        /// <returns>入力を色応答の一部として消費した場合は <see langword="true"/>。</returns>
        internal bool ReadReply(NativeConsole.KEY_EVENT_RECORD key)
        {
            // 仮想キーコードのない文字イベントと、Unicode 入力の VK_PACKET を色応答の候補にする。
            if (key.wVirtualKeyCode != 0 && key.wVirtualKeyCode != 0xE7)
            {
                _reply.Clear();
                return false;
            }

            // 1 文字の OSC 開始記号を ESC と ] の組み合わせに揃える。
            char character = (char)key.UnicodeChar;
            if (_reply.Length == 0 && character == '\u009D')
            {
                _reply.Append("\u001b]");
                return true;
            }

            // 応答の開始を待っている間は、ESC 以外を通常の入力として返す。
            if (_reply.Length == 0 && character != '\u001b')
            {
                return false;
            }

            // 入力を蓄積し、前景色または背景色の応答の先頭と一致する間は続きを待つ。
            _reply.Append(character);
            string text = _reply.ToString();
            if (ForegroundReply.StartsWith(text, StringComparison.OrdinalIgnoreCase)
                || BackgroundReply.StartsWith(text, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            // 色応答の先頭と一致しなければ候補を破棄し、現在の文字を通常の入力として返す。
            if (!text.StartsWith(ForegroundReply, StringComparison.OrdinalIgnoreCase)
                && !text.StartsWith(BackgroundReply, StringComparison.OrdinalIgnoreCase))
            {
                _reply.Clear();
                return false;
            }

            // 終端記号が届くか、許容する最大長に達するまで応答の続きを待つ。
            const int maxReplyLength = 25;
            if (character != '\a' && character != '\u009C' && !text.EndsWith("\u001b\\", StringComparison.Ordinal)
                && text.Length < maxReplyLength)
            {
                return true;
            }

            // 次の応答を受け取れるよう、蓄積バッファーを空にする。
            _reply.Clear();

            // 応答全体が想定の書式に合う場合だけ、RGB の各成分を取り出す。
            Match match = ColorReply.Match(text);
            if (match.Success)
            {
                // 応答の色成分は 1～4 桁のため、各成分を 0～255 に換算する。
                int rgb = 0;
                for (int index = 2; index <= 4; index++)
                {
                    // 正規表現の第 2～4 グループから R、G、B を順に取り出す。
                    string channel = match.Groups[index].Value;

                    // 桁数に応じた最大値を求める。たとえば 1 桁なら 15、4 桁なら 65535。
                    int value = int.Parse(channel, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
                    int maximum = (1 << (4 * channel.Length)) - 1;

                    // 0～255 に換算して四捨五入し、RGB 値の下位 8 ビットに追加する。
                    rgb = (rgb << 8) | ((value * 255 + maximum / 2) / maximum);
                }

                // 応答番号 10 は前景色、11 は背景色の基準値に反映する。
                if (match.Groups[1].Value == "10")
                {
                    _foreground = rgb;
                }
                else
                {
                    _background = rgb;
                }

                // 更新した基準色から描画用の制御シーケンスを作り直す。
                UpdateStyle();
            }

            return true;
        }

        /// <summary>設定ファイルの #RRGGBB 形式を読み取る。未設定や不正な値は null として扱う。</summary>
        /// <param name="value">読み取る文字列値です。</param>
        private static int? ReadRgb(string value)
        {
            // 設定が未指定の場合は空文字列として扱い、前後の空白を除く。
            string text = (value ?? string.Empty).Trim();

            // 先頭の # に続く 6 桁を 16 進数として読み取る。
            int rgb;
            if (text.Length == 7 && text[0] == '#'
                && int.TryParse(text.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb))
            {
                return rgb;
            }

            return null;
        }

        /// <summary>
        /// RGB の各成分を指定割合で混ぜ、四捨五入して 8 ビット値に収めます。
        /// </summary>
        /// <param name="baseColor">基準となる RGB カラー値です。</param>
        /// <param name="otherColor">混ぜ合わせる RGB カラー値です。</param>
        /// <param name="percent">結果に占める otherColor の割合です。0 から 100 までの値を指定します。</param>
        /// <returns>混ぜ合わせた RGB カラー値です。</returns>
        private static int Blend(int baseColor, int otherColor, int percent)
        {
            int rgb = 0;
            for (int shift = 0; shift <= 16; shift += 8)
            {
                // 基準色と混ぜる色の各成分を取り出す
                int baseChannel = (baseColor >> shift) & 0xFF;
                int otherChannel = (otherColor >> shift) & 0xFF;

                // 指定割合で混ぜ、四捨五入して 8 ビットに収める
                rgb |= ((baseChannel * (100 - percent) + otherChannel * percent + 50) / 100) << shift;
            }

            return rgb;
        }

        /// <summary>24 ビット色の SGR パラメーターを作る。38 は前景色、48 は背景色を指定する。</summary>
        /// <param name="target">SGR パラメーターのターゲット。38 は前景色、48 は背景色を指定します。</param>
        /// <param name="rgb">RGB カラー値。</param>
        /// <returns>24 ビット色の SGR パラメーター文字列。</returns>
        private static string ToSgr(int target, int rgb)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0};2;{1};{2};{3}",
                target, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        }

        /// <summary>基準色と上書き指定を現在の描画用の制御シーケンスに反映する。</summary>
        private void UpdateStyle()
        {
            // 指定がなければ前景色は端末の既定色とし、背景色は基準の背景色に前景色を 25% 混ぜる。
            string foreground = _foregroundOverride.HasValue ? ToSgr(38, _foregroundOverride.Value) : "39";
            string background = ToSgr(48, _backgroundOverride ?? Blend(_background, _foreground, 25));
            Style = "\u001b[" + foreground + ";" + background + "m";

            // 通常行の説明は、基準の前景色に黒を 50% 混ぜて暗く表示する。
            SummaryStyle = "\u001b[" + ToSgr(38, Blend(_foreground, 0, 50)) + "m";

            // 選択行では色が反転しているため、背景色の指定が画面上の文字色に反映される。
            SelectedSummaryStyle = "\u001b[" + ToSgr(48, Blend(_background, 0, 50)) + "m";
        }
    }
}
