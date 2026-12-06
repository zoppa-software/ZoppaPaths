using System;
using System.Collections.Specialized;
using System.Configuration;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ZoppaPaths.Infrastructure;

namespace ZoppaPaths.Views
{
    internal sealed class CommandColors
    {
        internal const string Query = "\u001b]10;?\a\u001b]11;?\a";
        private const string ForegroundReply = "\u001b]10;rgb:";
        private const string BackgroundReply = "\u001b]11;rgb:";
        private static readonly Regex ColorReply = new Regex(
            @"\A\x1B\](10|11);rgb:([0-9a-f]{1,4})/([0-9a-f]{1,4})/([0-9a-f]{1,4})(?:\x07|\x9C|\x1B\\)\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private readonly int? _foregroundOverride;
        private readonly int? _backgroundOverride;
        private readonly StringBuilder _reply = new StringBuilder();
        private int _foreground;
        private int _background;

        internal CommandColors(NameValueCollection settings, int foreground, int background)
        {
            _foregroundOverride = ReadRgb(settings["CommandForegroundColor"]);
            _backgroundOverride = ReadRgb(settings["CommandBackgroundColor"]);
            _foreground = foreground;
            _background = background;
            UpdateStyle();
        }

        internal string Style { get; private set; }
        internal string SummaryStyle { get; private set; }
        internal string SelectedSummaryStyle { get; private set; }

        internal static CommandColors Load(IntPtr output)
        {
            int foreground;
            int background;
            if (!NativeConsole.TryReadColors(output, out foreground, out background))
            {
                foreground = 0xFFFFFF;
                background = 0;
            }

            NameValueCollection settings;
            try
            {
                settings = ConfigurationManager.AppSettings;
            }
            catch (ConfigurationErrorsException)
            {
                settings = new NameValueCollection();
            }

            return new CommandColors(settings, foreground, background);
        }

        internal bool ReadReply(NativeConsole.KEY_EVENT_RECORD key)
        {
            // OSC replies arrive as character events without a physical key.
            if (key.wVirtualKeyCode != 0 && key.wVirtualKeyCode != 0xE7)
            {
                _reply.Clear();
                return false;
            }

            char character = (char)key.UnicodeChar;
            if (_reply.Length == 0 && character == '\u009D')
            {
                _reply.Append("\u001b]");
                return true;
            }

            if (_reply.Length == 0 && character != '\u001b')
            {
                return false;
            }

            _reply.Append(character);
            string text = _reply.ToString();
            if (ForegroundReply.StartsWith(text, StringComparison.OrdinalIgnoreCase)
                || BackgroundReply.StartsWith(text, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!text.StartsWith(ForegroundReply, StringComparison.OrdinalIgnoreCase)
                && !text.StartsWith(BackgroundReply, StringComparison.OrdinalIgnoreCase))
            {
                _reply.Clear();
                return false;
            }

            const int maxReplyLength = 25;
            if (character != '\a' && character != '\u009C' && !text.EndsWith("\u001b\\", StringComparison.Ordinal)
                && text.Length < maxReplyLength)
            {
                return true;
            }

            _reply.Clear();
            Match match = ColorReply.Match(text);
            if (match.Success)
            {
                int rgb = 0;
                for (int index = 2; index <= 4; index++)
                {
                    string channel = match.Groups[index].Value;
                    int value = int.Parse(channel, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
                    int maximum = (1 << (4 * channel.Length)) - 1;
                    rgb = (rgb << 8) | ((value * 255 + maximum / 2) / maximum);
                }

                if (match.Groups[1].Value == "10")
                {
                    _foreground = rgb;
                }
                else
                {
                    _background = rgb;
                }

                UpdateStyle();
            }

            return true;
        }

        private void UpdateStyle()
        {
            string foreground = _foregroundOverride.HasValue ? ToSgr(38, _foregroundOverride.Value) : "39";
            string background = ToSgr(48, _backgroundOverride ?? Blend(_background, _foreground, 25));
            Style = "\u001b[" + foreground + ";" + background + "m";
            SummaryStyle = "\u001b[" + ToSgr(38, Blend(_foreground, 0, 50)) + "m";
            // Reverse video displays the terminal background as the selected row's text color.
            SelectedSummaryStyle = "\u001b[" + ToSgr(48, Blend(_background, 0, 50)) + "m";
        }

        private static int Blend(int baseColor, int otherColor, int percent)
        {
            int rgb = 0;
            for (int shift = 0; shift <= 16; shift += 8)
            {
                int baseChannel = (baseColor >> shift) & 0xFF;
                int otherChannel = (otherColor >> shift) & 0xFF;
                rgb |= ((baseChannel * (100 - percent) + otherChannel * percent + 50) / 100) << shift;
            }

            return rgb;
        }

        private static int? ReadRgb(string value)
        {
            string text = (value ?? string.Empty).Trim();
            int rgb;
            if (text.Length == 7 && text[0] == '#'
                && int.TryParse(text.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb))
            {
                return rgb;
            }

            return null;
        }

        private static string ToSgr(int target, int rgb)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0};2;{1};{2};{3}",
                target, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        }
    }
}
