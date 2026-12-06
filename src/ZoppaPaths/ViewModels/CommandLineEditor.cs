using System;

namespace ZoppaPaths.ViewModels
{
    internal sealed class CommandLineEditor
    {
        private int _caret;
        private int _viewStart;
        private readonly bool _allowLeadingColon;

        public CommandLineEditor(string text, bool allowLeadingColon = false)
        {
            Text = text;
            _allowLeadingColon = allowLeadingColon;
            _caret = text.Length;
        }

        public string Text { get; private set; }

        public void MoveLeft()
        {
            _caret = PreviousCharacter(_caret);
        }

        public void MoveRight()
        {
            _caret = NextCharacter(_caret);
        }

        public void Backspace()
        {
            int start = PreviousCharacter(_caret);
            Text = Text.Remove(start, _caret - start);
            _caret = start;
        }

        public void Delete()
        {
            Text = Text.Remove(_caret, NextCharacter(_caret) - _caret);
        }

        public void Insert(char character)
        {
            if (!char.IsControl(character) && (_allowLeadingColon || character != ':' || Text.Length > 0))
            {
                Text = Text.Insert(_caret, character.ToString());
                _caret++;
            }
        }

        public string BuildView(string prompt, int width, out int caretOffset)
        {
            int available = Math.Max(0, width - prompt.Length);
            _viewStart = Math.Min(_viewStart, _caret);
            if (_viewStart > 0 && _viewStart < Text.Length && char.IsSurrogatePair(Text, _viewStart - 1))
            {
                _viewStart--;
            }

            int columns = 0;
            for (int index = _viewStart; index < _caret; index = NextCharacter(index))
            {
                columns += CharacterWidth(index);
            }

            while (columns > available && _viewStart < _caret)
            {
                columns -= CharacterWidth(_viewStart);
                _viewStart = NextCharacter(_viewStart);
            }

            int viewEnd = _caret;
            while (viewEnd < Text.Length)
            {
                int widthAtEnd = CharacterWidth(viewEnd);
                if (columns + widthAtEnd > available)
                {
                    break;
                }

                columns += widthAtEnd;
                viewEnd = NextCharacter(viewEnd);
            }

            caretOffset = prompt.Length + _caret - _viewStart;
            return prompt + Text.Substring(_viewStart, viewEnd - _viewStart);
        }

        private int PreviousCharacter(int index)
        {
            if (index == 0)
            {
                return 0;
            }

            return index - (index >= 2 && char.IsSurrogatePair(Text, index - 2) ? 2 : 1);
        }

        private int NextCharacter(int index)
        {
            if (index == Text.Length)
            {
                return index;
            }

            return index + (char.IsSurrogatePair(Text, index) ? 2 : 1);
        }

        private int CharacterWidth(int index)
        {
            return Text[index] < 0x80 ? 1 : 2 * (NextCharacter(index) - index);
        }
    }
}
