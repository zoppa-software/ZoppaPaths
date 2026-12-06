using System.Collections.Specialized;
using Xunit;
using ZoppaPaths.Infrastructure;
using ZoppaPaths.Views;

namespace ZoppaPaths.Tests
{
    public sealed class CommandColorsTests
    {
        [Theory]
        [InlineData(0xFFFFFF, 0x000000, "64;64;64")]
        [InlineData(0x000000, 0xFFFFFF, "191;191;191")]
        [InlineData(0xE0E0E0, 0x204080, "80;104;152")]
        public void Style_BlendsTerminalColors(int foreground, int background, string channels)
        {
            var colors = new CommandColors(new NameValueCollection(), foreground, background);

            Assert.Equal("\u001b[39;48;2;" + channels + "m", colors.Style);
        }

        [Fact]
        public void ReadReply_PreservesConfigOverrideAndUsesTerminalColors()
        {
            var settings = new NameValueCollection
            {
                { "CommandForegroundColor", " #12ABEF " },
                { "CommandBackgroundColor", "invalid" }
            };
            var colors = new CommandColors(settings, 0xFFFFFF, 0);
            const string reply = "\u001b]10;rgb:0000/0000/0000\u001b\\\u009D11;rgb:ff/ff/ff\a";

            foreach (char character in reply)
            {
                Assert.True(colors.ReadReply(new NativeConsole.KEY_EVENT_RECORD { UnicodeChar = character }));
            }

            Assert.Equal("\u001b[38;2;18;171;239;48;2;191;191;191m", colors.Style);
            Assert.False(colors.ReadReply(new NativeConsole.KEY_EVENT_RECORD { wVirtualKeyCode = 'A', UnicodeChar = 'a' }));
        }

        [Fact]
        public void SummaryStyle_DarkensTerminalTextColors()
        {
            var settings = new NameValueCollection { { "CommandForegroundColor", "#FF0000" } };
            var colors = new CommandColors(settings, 0xE0C080, 0x204080);

            Assert.Equal("\u001b[38;2;112;96;64m", colors.SummaryStyle);
            Assert.Equal("\u001b[48;2;16;32;64m", colors.SelectedSummaryStyle);
        }

        [Fact]
        public void Style_UsesConfiguredBackground()
        {
            var settings = new NameValueCollection { { "CommandBackgroundColor", "#202020" } };
            var colors = new CommandColors(settings, 0, 0xFFFFFF);

            Assert.Equal("\u001b[39;48;2;32;32;32m", colors.Style);
        }
    }
}
