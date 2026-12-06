using Xunit;
using ZoppaPaths.ViewModels;

namespace ZoppaPaths.Tests
{
    public sealed class CommandLineEditorTests
    {
        [Fact]
        public void Edit_InsertsAndDeletesAtTheCaret()
        {
            var editor = new CommandLineEditor("abd");

            editor.MoveLeft();
            editor.Insert('c');
            editor.MoveLeft();
            editor.Backspace();
            editor.MoveRight();
            editor.Delete();

            Assert.Equal("ac", editor.Text);
        }

        [Fact]
        public void Backspace_RemovesTheWholeSurrogatePair()
        {
            var editor = new CommandLineEditor("A\U0001F600B");

            editor.MoveLeft();
            editor.Backspace();

            Assert.Equal("AB", editor.Text);
        }

        [Fact]
        public void BuildView_ScrollsToKeepTheCaretVisible()
        {
            var editor = new CommandLineEditor("123456789");

            Assert.Equal(":6789", editor.BuildView(":", 5, out int offset));
            Assert.Equal(5, offset);

            editor.MoveLeft();

            Assert.Equal(":6789", editor.BuildView(":", 5, out offset));
            Assert.Equal(4, offset);
        }
    }
}
