using System;

namespace ZoppaPaths.ViewModels
{
    /// <summary>
    /// ピッカーの入力文字列、カーソル位置、横スクロール位置を管理する。
    /// </summary>
    internal sealed class CommandLineEditor
    {
        /// <summary>空の入力欄にコロンを挿入できるかを指定する。説明編集ではコロンも入力できる。</summary>
        private readonly bool _allowLeadingColon;

        /// <summary>入力文字列内のカーソル位置。UTF-16 のコード単位で保持する。</summary>
        private int _caret;

        /// <summary>横スクロール後に表示する最初の文字の位置。</summary>
        private int _viewStart;

        /// <summary>初期文字列を設定し、カーソルをその末尾に置く。</summary>
        /// <param name="text">入力欄の初期文字列。</param>
        /// <param name="allowLeadingColon">空の入力欄でコロンを受け付ける場合は <see langword="true"/>。</param>
        public CommandLineEditor(string text, bool allowLeadingColon = false)
        {
            Text = text;
            _allowLeadingColon = allowLeadingColon;
            _caret = text.Length;
        }

        /// <summary>プロンプトを含まない入力文字列。</summary>
        public string Text { get; private set; }

        /// <summary>カーソルを左隣の文字の先頭へ移動する。</summary>
        public void MoveLeft()
        {
            _caret = PreviousCharacter(_caret);
        }

        /// <summary>カーソルを右隣の文字の後ろへ移動する。</summary>
        public void MoveRight()
        {
            _caret = NextCharacter(_caret);
        }

        /// <summary>制御文字と、モードによっては空欄へのコロン入力を除き、カーソル位置に文字を挿入する。</summary>
        /// <param name="character">挿入する文字。</param>
        public void Insert(char character)
        {
            // コマンド入力では先頭のコロンをプロンプトが表示するため、空欄へのコロン入力は抑制する。
            if (!char.IsControl(character) && (_allowLeadingColon || character != ':' || Text.Length > 0))
            {
                Text = Text.Insert(_caret, character.ToString());
                _caret++;
            }
        }

        /// <summary>カーソルの直前の文字を削除し、カーソルを削除位置へ移動する。</summary>
        public void Backspace()
        {
            // 直前の文字境界まで削除し、サロゲートペアが途中で分かれないようにする。
            int start = PreviousCharacter(_caret);
            Text = Text.Remove(start, _caret - start);
            _caret = start;
        }

        /// <summary>カーソル直後の文字を削除する。</summary>
        public void Delete()
        {
            // 次の文字境界までを削除する。カーソルが末尾にある場合は削除範囲が空になる。
            Text = Text.Remove(_caret, NextCharacter(_caret) - _caret);
        }

        /// <summary>カーソルが見えるよう横スクロールを調整し、表示幅に収まる入力欄を作る。</summary>
        /// <param name="prompt">入力文字列の前に固定表示するプロンプト。</param>
        /// <param name="width">入力欄全体に使える表示列数。</param>
        /// <param name="caretOffset">返す文字列の先頭からカーソルまでの UTF-16 オフセット。</param>
        public string BuildView(string prompt, int width, out int caretOffset)
        {
            // 固定表示するプロンプトの分を引き、入力文字列に使える列数を求める。
            int available = Math.Max(0, width - prompt.Length);

            // 表示開始位置がカーソルを越えたり、サロゲートペアの途中に入ったりしないようにする。
            _viewStart = Math.Min(_viewStart, _caret);
            if (_viewStart > 0 && _viewStart < Text.Length && char.IsSurrogatePair(Text, _viewStart - 1))
            {
                _viewStart--;
            }

            // 表示開始位置からカーソルまでに必要な列数を数える。
            int columns = 0;
            for (int index = _viewStart; index < _caret; index = NextCharacter(index))
            {
                columns += CharacterWidth(index);
            }

            // カーソルまでの文字が収まるまで、表示開始位置を右にずらす。
            while (columns > available && _viewStart < _caret)
            {
                columns -= CharacterWidth(_viewStart);
                _viewStart = NextCharacter(_viewStart);
            }

            // 残りの表示幅に収まる範囲で、カーソル右側の文字も表示する。
            int viewEnd = _caret;
            while (viewEnd < Text.Length)
            {
                // 次の文字全体が残りの幅に収まるか確認する。
                int widthAtEnd = CharacterWidth(viewEnd);
                if (columns + widthAtEnd > available)
                {
                    break;
                }

                columns += widthAtEnd;
                viewEnd = NextCharacter(viewEnd);
            }

            // 描画側が返却文字列を切り出せるよう、カーソル位置を UTF-16 オフセットで返す。
            caretOffset = prompt.Length + _caret - _viewStart;

            // 固定のプロンプトと、横スクロール後に見える範囲を連結する。
            return prompt + Text.Substring(_viewStart, viewEnd - _viewStart);
        }

        /// <summary>サロゲートペアを一つとして扱い、直前の文字の先頭位置を返す。</summary>
        private int PreviousCharacter(int index)
        {
            if (index == 0)
            {
                return 0;
            }

            return index - (index >= 2 && char.IsSurrogatePair(Text, index - 2) ? 2 : 1);
        }

        /// <summary>サロゲートペアを一つとして扱い、次の文字の先頭位置を返す。</summary>
        private int NextCharacter(int index)
        {
            if (index == Text.Length)
            {
                return index;
            }

            return index + (char.IsSurrogatePair(Text, index) ? 2 : 1);
        }

        /// <summary>横スクロールに使う表示幅の概算。ASCII は 1 列、それ以外は UTF-16 のコード単位あたり 2 列とする。</summary>
        private int CharacterWidth(int index)
        {
            return Text[index] < 0x80 ? 1 : 2 * (NextCharacter(index) - index);
        }
    }
}
