using System;
using System.Diagnostics;
using System.IO;
using ZoppaPaths.Infrastructure;
using ZoppaPaths.Localization;
using ZoppaPaths.Models;
using ZoppaPaths.Services;
using ZoppaPaths.ViewModels;

namespace ZoppaPaths.Views
{
    /// <summary>
    /// パスと説明を表示し、キーボードまたはマウスで選択する。
    /// </summary>
    internal sealed class Picker
    {
        /// <summary>Page Up キーの仮想キーコード。一覧を 1 ページ上へ移動する。</summary>
        private const int VK_PRIOR = 0x21;   // PageUp
        /// <summary>Page Down キーの仮想キーコード。一覧を 1 ページ下へ移動する。</summary>
        private const int VK_NEXT = 0x22;    // PageDown
        /// <summary>End キーの仮想キーコード。一覧の末尾を選択する。</summary>
        private const int VK_END = 0x23;
        /// <summary>Home キーの仮想キーコード。一覧の先頭を選択する。</summary>
        private const int VK_HOME = 0x24;
        /// <summary>左矢印キーの仮想キーコード。入力欄のカーソルを左へ移動する。</summary>
        private const int VK_LEFT = 0x25;
        /// <summary>上矢印キーの仮想キーコード。一覧で 1 項目上へ移動する。</summary>
        private const int VK_UP = 0x26;
        /// <summary>右矢印キーの仮想キーコード。入力欄のカーソルを右へ移動する。</summary>
        private const int VK_RIGHT = 0x27;
        /// <summary>下矢印キーの仮想キーコード。一覧で 1 項目下へ移動する。</summary>
        private const int VK_DOWN = 0x28;
        /// <summary>Enter キーの仮想キーコード。選択の確定や入力欄の実行に使う。</summary>
        private const int VK_RETURN = 0x0D;
        /// <summary>Esc キーの仮想キーコード。コマンド入力の開始や操作の取り消しに使う。</summary>
        private const int VK_ESCAPE = 0x1B;
        /// <summary>Delete キーの仮想キーコード。一覧では削除確認を開き、入力欄ではカーソル右側の文字を削除する。</summary>
        private const int VK_DELETE = 0x2E;
        /// <summary>Backspace キーの仮想キーコード。入力欄でカーソル左側の文字を削除する。</summary>
        private const int VK_BACK = 0x08;
        /// <summary>左右いずれかの Ctrl キーが押されているかを判定するビットマスク。</summary>
        private const uint ControlPressed = 0x000C;

        /// <summary>マウスの左ボタンを示すビット。一覧の選択確定に使う。</summary>
        private const uint MOUSE_LEFT_BUTTON = 0x0001;
        /// <summary>マウスの右ボタンを示すビット。選択したフォルダーを新しいシェルで開く。</summary>
        private const uint MOUSE_RIGHT_BUTTON = 0x0002;
        /// <summary>操作メッセージとステータスのために画面下部に確保する行数。</summary>
        private const int FooterRows = 2;

        /// <summary>
        /// 登録項目の追加・変更・削除と使用時刻の保存を担当するストア。
        /// </summary>
        private readonly PathStore _store;
        /// <summary>表示項目、選択位置、絞り込み、並び順を管理する。</summary>
        private readonly PickerViewModel _viewModel;

        /// <summary>ステータス上段に表示する操作結果や案内。</summary>
        private string _message = string.Empty;
        /// <summary>コマンド入力や説明編集に使うエディター。一覧操作中は null。</summary>
        private CommandLineEditor _command;
        /// <summary>説明編集中の項目のパス。通常のコマンド入力中や一覧操作中は null。</summary>
        private string _summaryTarget;
        /// <summary>削除の確認待ちになっている項目のパス。確認待ちの項目がなければ null。</summary>
        private string _pendingRemoval;
        /// <summary>直前に記録したマウスボタンの状態。押された瞬間の検出に使う。</summary>
        private uint _prevButtons;
        /// <summary>選択確定時に呼び出し元へ返すパスまたは URI。未確定の場合は null。</summary>
        private string _result;
        /// <summary>項目の確定や終了操作で入力ループを抜けることを示す。</summary>
        private bool _done;
        /// <summary>入力レコードの読み込みと入力モードの切り替えに使うコンソール入力ハンドル。</summary>
        private IntPtr _hIn;
        /// <summary>ピッカーの終了時に復元する、起動前のコンソール入力モード。</summary>
        private uint _oldInMode;
        /// <summary>新規ウィンドウを初めて開くときに判定し、以降の起動で再利用するシェルの種類。</summary>
        private ShellKind? _shell;

        /// <summary>
        /// 登録データと起動時の絞り込み条件からピッカーを初期化する。
        /// </summary>
        /// <param name="store">一覧に表示する登録項目の取得元。</param>
        /// <param name="filter">起動時の検索条件。省略すると全項目を表示する。</param>
        public Picker(PathStore store, PathFilter filter = null)
        {
            _store = store;
            _viewModel = filter == null
                ? new PickerViewModel(store.Entries)
                : new PickerViewModel(store.Entries, filter);
        }

        /// <summary>
        /// 入力モードと代替画面を設定してピッカーを実行し、終了時に元のコンソール設定へ戻す。
        /// </summary>
        /// <returns>確定した対象。選択せずに終了した場合は <see langword="null"/>。</returns>
        public string Run()
        {
            // 入力と出力のハンドルを取得し、現在のモードを保存する。
            _hIn = NativeConsole.GetStdHandle(NativeConsole.STD_INPUT_HANDLE);
            IntPtr hOut = NativeConsole.GetStdHandle(NativeConsole.STD_OUTPUT_HANDLE);

            // 一覧の操作に必要な入力モードを取得する。
            if (!NativeConsole.GetConsoleMode(_hIn, out _oldInMode))
            {
                throw new InvalidOperationException(Resources.ConsoleInputUnavailable);
            }

            // 描画モードを変更する前に、終了時に復元する値を保持する。
            uint oldOutMode;
            if (!NativeConsole.GetConsoleMode(hOut, out oldOutMode))
            {
                throw new InvalidOperationException(Resources.ConsoleOutputUnavailable);
            }

            bool outChanged = false;
            try
            {
                // 一覧の描画に使う仮想ターミナル制御シーケンスを有効にする。
                if (!NativeConsole.SetConsoleMode(hOut, oldOutMode | NativeConsole.ENABLE_VIRTUAL_TERMINAL_PROCESSING))
                {
                    throw new InvalidOperationException(Resources.VirtualTerminalUnavailable);
                }
                outChanged = true;

                // QuickEdit を無効にして、マウス操作を INPUT_RECORD として受け取る
                if (!NativeConsole.SetConsoleMode(_hIn,
                        NativeConsole.ENABLE_WINDOW_INPUT
                        | NativeConsole.ENABLE_MOUSE_INPUT
                        | NativeConsole.ENABLE_PROCESSED_INPUT
                        | NativeConsole.ENABLE_EXTENDED_FLAGS))
                {
                    throw new InvalidOperationException(Resources.ConsoleInputModeFailed);
                }

                // 代替画面でカーソルを隠し、端末に前景色と背景色を問い合わせる。
                CommandColors colors = CommandColors.Load(hOut);
                Console.Write("\u001b[?1049h\u001b[?25l" + CommandColors.Query);

                // 入力ループを開始する
                return Loop(colors);
            }
            finally
            {
                // 代替スクリーンバッファを閉じ、カーソルを表示する
                Console.Write("\u001b[0m\u001b[?25h\u001b[?1049l");
                NativeConsole.SetConsoleMode(_hIn, _oldInMode);
                if (outChanged)
                {
                    NativeConsole.SetConsoleMode(hOut, oldOutMode);
                }
            }
        }

        /// <summary>
        /// コンソールの高さからステータス領域を引いて、一覧に使える行数を求める。
        /// </summary>
        private static int ListRows()
        {
            return Math.Max(0, Console.WindowHeight - FooterRows);
        }

        /// <summary>
        /// 先頭の単語、または二重引用符で囲んだ文字列を説明として読み取る。
        /// </summary>
        /// <param name="argument">処理前は説明から始まる引数。成功後は対象を指定する残りの文字列。</param>
        /// <param name="summary">読み取った説明。</param>
        /// <returns>説明を読み取れた場合は <see langword="true"/>。</returns>
        private static bool TryReadSummary(ref string argument, out string summary)
        {
            summary = string.Empty;
            if (argument.Length == 0)
            {
                return false;
            }

            if (argument[0] == '"')
            {
                int closingQuote = argument.IndexOf('"', 1);
                if (closingQuote < 0 || (closingQuote + 1 < argument.Length && argument[closingQuote + 1] != ' '))
                {
                    return false;
                }

                summary = argument.Substring(1, closingQuote - 1).Trim();
                argument = argument.Substring(closingQuote + 1).TrimStart();
                return true;
            }

            int separator = argument.IndexOf(' ');
            summary = separator < 0 ? argument : argument.Substring(0, separator);
            argument = separator < 0 ? string.Empty : argument.Substring(separator + 1).TrimStart();
            return true;
        }

        /// <summary>
        /// 入力イベントをまとめて処理し、その結果を画面に反映する。端末からの色の応答は通常のキー入力と区別する。
        /// </summary>
        private string Loop(CommandColors colors)
        {
            var renderer = new PickerRenderer(colors);
            var records = new NativeConsole.INPUT_RECORD[32];
            Draw(renderer);

            while (!_done)
            {
                uint count;
                if (!NativeConsole.ReadConsoleInput(_hIn, records, (uint)records.Length, out count))
                {
                    break;
                }

                for (int i = 0; i < (int)count && !_done; i++)
                {
                    NativeConsole.INPUT_RECORD record = records[i];
                    if (record.EventType == NativeConsole.KEY_EVENT && record.KeyEvent.bKeyDown != 0
                        && !colors.ReadReply(record.KeyEvent))
                    {
                        HandleKey(record.KeyEvent);
                    }
                    else if (record.EventType == NativeConsole.MOUSE_EVENT)
                    {
                        HandleMouse(record.MouseEvent);
                    }
                }

                if (!_done)
                {
                    Draw(renderer);
                }
            }

            return _result;
        }

        /// <summary>
        /// 削除確認、入力欄の編集、一覧のキー操作の順に入力先を選ぶ。
        /// </summary>
        private void HandleKey(NativeConsole.KEY_EVENT_RECORD key)
        {
            if (_pendingRemoval != null)
            {
                HandleRemovalConfirmation(key);
                return;
            }

            if (_command != null)
            {
                HandleCommandKey(key);
                return;
            }

            if ((key.dwControlKeyState & ControlPressed) != 0)
            {
                switch (key.wVirtualKeyCode)
                {
                    case 'Q':
                        _done = true;
                        return;
                    case 'S':
                        RunCommand(_viewModel.SortByRecent ? ":sort name" : ":sort use");
                        return;
                    case 'D':
                        BeginSummaryEdit();
                        return;
                    case 'F':
                        _command = new CommandLineEditor("filter ");
                        return;
                    case VK_DELETE:
                        return;
                }
            }

            switch ((int)key.wVirtualKeyCode)
            {
                case VK_UP:
                    Move(-1);
                    return;
                case VK_DOWN:
                    Move(1);
                    return;
                case VK_PRIOR:
                    Move(-ListRows());
                    return;
                case VK_NEXT:
                    Move(ListRows());
                    return;
                case VK_HOME:
                    SelectIndex(0);
                    return;
                case VK_END:
                    SelectIndex(_viewModel.Items.Count - 1);
                    return;
                case VK_RETURN:
                    Choose();
                    return;
                case VK_ESCAPE:
                    _command = new CommandLineEditor(string.Empty);
                    return;
                case VK_DELETE:
                    RequestRemoval();
                    return;
            }

            if (key.UnicodeChar == 'n' || key.UnicodeChar == 'N')
            {
                OpenNewWindow();
            }
            else if (key.UnicodeChar == 'e' || key.UnicodeChar == 'E')
            {
                OpenInExplorer();
            }
        }

        /// <summary>
        /// 入力欄のカーソル操作を処理し、Enter でコマンド実行または説明の保存、Esc で取り消しを行う。
        /// </summary>
        private void HandleCommandKey(NativeConsole.KEY_EVENT_RECORD key)
        {
            switch (key.wVirtualKeyCode)
            {
                case VK_ESCAPE:
                    _command = null;
                    if (_summaryTarget != null)
                    {
                        _summaryTarget = null;
                        _message = string.Empty;
                    }
                    return;
                case VK_RETURN:
                    string command = _command.Text.Trim();
                    _command = null;
                    string summaryTarget = _summaryTarget;
                    _summaryTarget = null;
                    if (summaryTarget != null)
                    {
                        UpdateSummary(summaryTarget, command);
                    }
                    else
                    {
                        RunCommand(command.Length == 0 ? string.Empty : ":" + command);
                    }
                    return;
                case VK_LEFT:
                    _command.MoveLeft();
                    return;
                case VK_RIGHT:
                    _command.MoveRight();
                    return;
                case VK_BACK:
                    _command.Backspace();
                    return;
                case VK_DELETE:
                    _command.Delete();
                    return;
            }

            _command.Insert((char)key.UnicodeChar);
        }

        /// <summary>
        /// 先頭のコマンド名と残りの引数を分けて、ピッカーの操作を実行する。
        /// </summary>
        private void RunCommand(string command)
        {
            string[] parts = command.Trim().Split(new[] { ' ' }, 2);
            string argument = parts.Length > 1 ? parts[1].Trim() : string.Empty;
            switch (parts[0].ToLowerInvariant())
            {
                case ":sort":
                    if (!string.Equals(argument, "name", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(argument, "use", StringComparison.OrdinalIgnoreCase))
                    {
                        _message = Resources.SortUsage;
                        return;
                    }

                    _viewModel.SetSort(string.Equals(argument, "use", StringComparison.OrdinalIgnoreCase));
                    break;
                case ":filter":
                    PathFilter filter = PathFilter.FromCommandText(argument);
                    if (filter == null)
                    {
                        _message = Resources.PickerFilterUsage;
                        return;
                    }

                    _viewModel.SetFilter(filter);
                    break;
                case ":add":
                    RegisterEntry(argument);
                    return;
                case ":summary":
                    if (argument.Length == 0)
                    {
                        BeginSummaryEdit();
                    }
                    else
                    {
                        string summary = argument;
                        if (argument.Length >= 2 && argument[0] == '"' && argument[argument.Length - 1] == '"')
                        {
                            summary = argument.Substring(1, argument.Length - 2).Trim();
                        }

                        UpdateSummary(_viewModel.SelectedPath, summary);
                    }
                    return;
                case ":explorer":
                    if (argument.Length == 0)
                    {
                        OpenInExplorer();
                        return;
                    }

                    _message = Resources.ExplorerUsage;
                    return;
                case ":q" when argument.Length == 0:
                    _done = true;
                    return;
                case ":rm":
                    if (argument.Length == 0)
                    {
                        RequestRemoval();
                        return;
                    }

                    _message = Resources.RemoveUsage;
                    return;
                default:
                    _message = parts[0].Length == 0 ? string.Empty : Resources.UnknownPickerCommand;
                    return;
            }

            _message = string.Empty;
        }

        /// <summary>
        /// 選択中の項目を編集対象として保持し、現在の説明を入力欄に表示する。
        /// </summary>
        private void BeginSummaryEdit()
        {
            _summaryTarget = _viewModel.SelectedPath;
            if (_summaryTarget == null)
            {
                _message = Resources.NothingToSelect;
                return;
            }

            _command = new CommandLineEditor(_viewModel.Items[_viewModel.SelectedIndex].Summary, allowLeadingColon: true);
            _message = Resources.PickerSummaryEditing;
        }

        /// <summary>
        /// 説明を保存し、変更した説明が現在のフィルターに一致するか一覧を更新する。
        /// </summary>
        private void UpdateSummary(string path, string summary)
        {
            if (path == null)
            {
                _message = Resources.NothingToSelect;
                return;
            }

            try
            {
                if (!_store.SetSummary(path, summary))
                {
                    _message = string.Format(Resources.TargetNotRegistered, path);
                    return;
                }

                _viewModel.Refresh();
                _message = string.Format(Resources.SummaryUpdated, path);
            }
            catch (Exception ex)
            {
                _message = string.Format(Resources.ErrorDetails, ex.Message);
            }
        }

        /// <summary>
        /// 登録コマンドの引数を読み取り、対象を保存する。対象を省略した場合は現在の作業ディレクトリを登録する。
        /// </summary>
        private void RegisterEntry(string argument)
        {
            const string summaryOption = "--summary";
            string summary = string.Empty;
            if (argument.Equals(summaryOption, StringComparison.OrdinalIgnoreCase)
                || argument.StartsWith(summaryOption + " ", StringComparison.OrdinalIgnoreCase))
            {
                argument = argument.Substring(summaryOption.Length).TrimStart();
                if (!TryReadSummary(ref argument, out summary))
                {
                    _message = Resources.AddUsage;
                    return;
                }
            }

            if (argument.StartsWith("\"", StringComparison.Ordinal))
            {
                if (argument.Length < 2 || argument.IndexOf('"', 1) != argument.Length - 1)
                {
                    _message = Resources.AddUsage;
                    return;
                }

                argument = argument.Substring(1, argument.Length - 2);
                if (string.IsNullOrWhiteSpace(argument))
                {
                    _message = Resources.AddUsage;
                    return;
                }
            }

            try
            {
                string path = argument.Length == 0 ? Directory.GetCurrentDirectory() : argument;
                if (PathRegistration.TryRegister(_store, path, summary, out _message))
                {
                    _viewModel.Refresh();
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                _message = string.Format(Resources.ErrorDetails, ex.Message);
            }
        }

        /// <summary>
        /// ポインター位置を一覧の行に対応させ、ボタンを押した瞬間やホイールの回転に応じて操作する。
        /// </summary>
        private void HandleMouse(NativeConsole.MOUSE_EVENT_RECORD mouse)
        {
            if (_command != null || _pendingRemoval != null)
            {
                _prevButtons = mouse.dwButtonState & 0xFFFF;
                return;
            }

            if ((mouse.dwEventFlags & NativeConsole.MOUSE_WHEELED) != 0)
            {
                short delta = unchecked((short)((mouse.dwButtonState >> 16) & 0xFFFF));
                Move(delta > 0 ? -3 : 3);
                return;
            }

            int line = mouse.dwMousePosition.Y - Console.WindowTop;
            int index = _viewModel.IndexAtLine(line, ListRows());
            uint buttons = mouse.dwButtonState & 0xFFFF;
            // 前回の状態との差分を取ることで、ボタンを押した瞬間だけを検出する。
            uint pressed = buttons & ~_prevButtons;
            _prevButtons = buttons;

            if (index < 0)
            {
                return;
            }

            _viewModel.Select(index);
            if ((pressed & MOUSE_LEFT_BUTTON) != 0)
            {
                Choose();
            }
            else if ((pressed & MOUSE_RIGHT_BUTTON) != 0)
            {
                OpenNewWindow();
            }
        }

        /// <summary>
        /// 現在の選択位置を指定行数だけ移動する。
        /// </summary>
        private void Move(int delta)
        {
            SelectIndex(_viewModel.SelectedIndex + delta);
        }

        /// <summary>
        /// 一覧内の選択位置を更新し、項目が表示されていれば操作メッセージを消す。
        /// </summary>
        private void SelectIndex(int index)
        {
            _viewModel.Select(index);
            if (_viewModel.Items.Count > 0)
            {
                _message = string.Empty;
            }
        }

        /// <summary>
        /// 対象を検証して使用時刻を保存し、呼び出し元に渡す対象として確定する。
        /// </summary>
        private void Choose()
        {
            if (_viewModel.Items.Count == 0)
            {
                _message = Resources.NothingToSelect;
                return;
            }

            string path = _viewModel.SelectedPath;
            if (!PathStore.TargetExists(path))
            {
                _message = string.Format(Resources.TargetMissing, path);
                return;
            }

            _store.MarkUsed(path);
            _result = path;
            _done = true;
        }

        /// <summary>
        /// 選択したフォルダーを作業ディレクトリとして、判定したシェルを新しいウィンドウで起動する。ピッカーは表示したままにする。
        /// </summary>
        private void OpenNewWindow()
        {
            if (_viewModel.Items.Count == 0)
            {
                _message = Resources.NoRegistrations;
                return;
            }

            string path = _viewModel.SelectedPath;
            if (!Directory.Exists(path))
            {
                _message = PathStore.TargetExists(path)
                    ? Resources.OpenFileOrUriWithEnter
                    : string.Format(Resources.FolderMissing, path);
                return;
            }

            try
            {
                if (_shell == null)
                {
                    _shell = ShellLauncher.DetectShell();
                }

                ShellLauncher.OpenNewWindow(path, _shell.Value);
                _store.MarkUsed(path);
                _viewModel.Resort(); // 最近使用順のとき、使ったパスを反映して選択を維持する
                _message = string.Format(Resources.NewWindowOpened, path);
            }
            catch (Exception ex)
            {
                _message = string.Format(Resources.NewWindowFailed, ex.Message);
            }
        }

        /// <summary>
        /// 選択したフォルダーを開くか、選択したファイルを親フォルダーで選択表示する。ピッカーは表示したままにする。
        /// </summary>
        private void OpenInExplorer()
        {
            if (_viewModel.Items.Count == 0)
            {
                _message = Resources.NoRegistrations;
                return;
            }

            string path = _viewModel.SelectedPath;
            if (PathStore.IsUri(path))
            {
                _message = Resources.ExplorerUriUnsupported;
                return;
            }

            try
            {
                ProcessStartInfo target = ShellLauncher.BuildExplorerTarget(path);
                if (target == null)
                {
                    _message = string.Format(Resources.TargetMissing, path);
                    return;
                }

                Process.Start(target);
                _store.MarkUsed(path);
                _viewModel.Resort();
                _message = string.Format(Resources.ExplorerOpened, path);
            }
            catch (Exception ex)
            {
                _message = string.Format(Resources.ErrorDetails, ex.Message);
            }
        }

        /// <summary>
        /// 選択中の対象を削除確認の対象として保持する。
        /// </summary>
        private void RequestRemoval()
        {
            _pendingRemoval = _viewModel.SelectedPath;
        }

        /// <summary>
        /// Y で登録を削除し、N または Esc で取り消す。削除できた場合は表示一覧からも対象を除く。
        /// </summary>
        private void HandleRemovalConfirmation(NativeConsole.KEY_EVENT_RECORD key)
        {
            char answer = char.ToUpperInvariant((char)key.UnicodeChar);
            if (answer == 'N' || key.wVirtualKeyCode == VK_ESCAPE)
            {
                _pendingRemoval = null;
                _message = string.Empty;
                return;
            }

            if (answer != 'Y')
            {
                return;
            }

            string path = _pendingRemoval;
            _pendingRemoval = null;

            try
            {
                if (!_store.Remove(path))
                {
                    _message = string.Format(Resources.TargetNotRegistered, path);
                    return;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _message = string.Format(Resources.ErrorDetails, ex.Message);
                return;
            }

            _viewModel.RemoveSelectedFromView();
            _message = Resources.EntryRemoved;
        }

        /// <summary>
        /// 選択行が見えるようにスクロール位置を調整し、一覧と画面下部を描画する。
        /// </summary>
        private void Draw(PickerRenderer renderer)
        {
            // 行末で端末が自動改行するのを避けるため、右端の 1 列を空ける。
            int width = Math.Max(1, Console.WindowWidth - 1);
            int rows = ListRows();
            _viewModel.EnsureVisible(Math.Max(1, rows));

            string status = _command == null ? BuildStatus() : string.Empty;
            // 表示領域が 1 行だけの場合は、下段のステータスや入力欄を優先する。
            string message = Console.WindowHeight > 1 ? _message : null;
            Console.Write(renderer.Render(_viewModel.Items, _viewModel.Top, _viewModel.SelectedIndex, rows, width,
                message, status, _command, _summaryTarget == null ? null : ":summary "));
        }

        /// <summary>
        /// 下段に表示する削除確認、または並び順・絞り込み・選択位置・登録件数を組み立てる。
        /// </summary>
        private string BuildStatus()
        {
            if (_pendingRemoval != null)
            {
                return string.Format(Resources.ConfirmRemoval, _pendingRemoval);
            }

            return string.Format(Resources.PickerFilterStatus, _viewModel.SortByRecent ? Resources.SortRecent : Resources.SortName, _viewModel.Filter,
                _viewModel.Items.Count == 0 ? 0 : _viewModel.SelectedIndex + 1, _viewModel.TotalCount);
        }
    }
}
