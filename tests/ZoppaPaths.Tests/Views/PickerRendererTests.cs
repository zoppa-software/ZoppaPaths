using System.Collections.Specialized;
using Xunit;
using ZoppaPaths.Models;
using ZoppaPaths.ViewModels;
using ZoppaPaths.Views;

namespace ZoppaPaths.Tests
{
    public sealed class PickerRendererTests
    {
        private readonly CommandColors _colors = new CommandColors(new NameValueCollection(), 0xFFFFFF, 0);

        [Fact]
        public void Render_DrawsMessageAboveStatus()
        {
            var renderer = new PickerRenderer(_colors);
            var entries = new[]
            {
                new PathEntry { Path = "https://example.com/hidden" },
                new PathEntry { Path = "https://example.com/current", Summary = "Example" }
            };

            string frame = renderer.Render(entries, 1, 1, 2, 60, "Saved", "Ready", null);

            Assert.StartsWith("\u001b[?25l\u001b[1;1H\u001b[7m> https://example.com/current", frame);
            Assert.Contains(_colors.SelectedSummaryStyle + "  Example", frame);
            Assert.DoesNotContain("hidden", frame);
            Assert.Contains("\u001b[3;1H" + _colors.Style + "Saved\u001b[K", frame);
            Assert.EndsWith("\u001b[4;1H" + _colors.Style + "Ready\u001b[K\u001b[0m", frame);
        }

        [Theory]
        [InlineData(40, ":summary Original")]
        [InlineData(5, ":summ")]
        public void Render_ShowsSummaryPromptBelowEditingMessage(int width, string expected)
        {
            var renderer = new PickerRenderer(_colors);
            var command = new CommandLineEditor("Original");

            string frame = renderer.Render(new PathEntry[0], 0, 0, 0, width, "Edit", string.Empty,
                command, ":summary ");

            Assert.Contains("\u001b[1;1H" + _colors.Style + "Edit\u001b[K", frame);
            Assert.EndsWith("\u001b[2;1H" + _colors.Style + expected + "\u001b[K\r" + expected
                + "\u001b[0m\u001b[?25h", frame);
        }

        [Fact]
        public void Render_RestoresTheCaretToTheCommandPosition()
        {
            var renderer = new PickerRenderer(_colors);
            var command = new CommandLineEditor("abc");
            command.MoveLeft();

            string frame = renderer.Render(new PathEntry[0], 0, 0, 1, 40, string.Empty, string.Empty, command);

            Assert.Contains("\u001b[2;1H" + _colors.Style + "\u001b[K", frame);
            Assert.EndsWith("\u001b[3;1H" + _colors.Style + ":abc\u001b[K\r:ab\u001b[0m\u001b[?25h", frame);
        }
    }
}
