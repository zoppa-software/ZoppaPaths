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
        private const int VK_PRIOR = 0x21;   // PageUp
        private const int VK_NEXT = 0x22;    // PageDown
        private const int VK_END = 0x23;
        private const int VK_HOME = 0x24;
        private const int VK_LEFT = 0x25;
        private const int VK_UP = 0x26;
        private const int VK_RIGHT = 0x27;
        private const int VK_DOWN = 0x28;
        private const int VK_RETURN = 0x0D;
        private const int VK_ESCAPE = 0x1B;
        private const int VK_DELETE = 0x2E;
        private const int VK_BACK = 0x08;
        private const uint ControlPressed = 0x000C;

        private const uint MOUSE_LEFT_BUTTON = 0x0001;
        private const uint MOUSE_RIGHT_BUTTON = 0x0002;
        private const int FooterRows = 2;

        private readonly PathStore _store;
        private readonly PickerViewModel _viewModel;
        private string _message = string.Empty;
        private CommandLineEditor _command;
        private string _summaryTarget;
        private string _pendingRemoval;
        private uint _prevButtons;
        private string _result;
        private bool _done;
        private IntPtr _hIn;
        private uint _oldInMode;
        private ShellKind? _shell; // 初回の新規ウィンドウ起動時に判定して保持する

        public Picker(PathStore store)
        {
            _store = store;
            _viewModel = new PickerViewModel(store.Entries);
        }

        public string Run()
        {
            _hIn = NativeConsole.GetStdHandle(NativeConsole.STD_INPUT_HANDLE);
            IntPtr hOut = NativeConsole.GetStdHandle(NativeConsole.STD_OUTPUT_HANDLE);

            if (!NativeConsole.GetConsoleMode(_hIn, out _oldInMode))
            {
                throw new InvalidOperationException(Resources.ConsoleInputUnavailable);
            }

            uint oldOutMode;
            if (!NativeConsole.GetConsoleMode(hOut, out oldOutMode))
            {
                throw new InvalidOperationException(Resources.ConsoleOutputUnavailable);
            }

            bool outChanged = false;
            try
            {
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

                // 代替スクリーンバッファへ切り替え、カーソルを隠す
                CommandColors colors = CommandColors.Load(hOut);
                Console.Write("\u001b[?1049h\u001b[?25l" + CommandColors.Query);
                return Loop(colors);
            }
            finally
            {
                Console.Write("\u001b[0m\u001b[?25h\u001b[?1049l");
                NativeConsole.SetConsoleMode(_hIn, _oldInMode);
                if (outChanged)
                {
                    NativeConsole.SetConsoleMode(hOut, oldOutMode);
                }
            }
        }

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
                    _viewModel.SetFilter(argument);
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

        private void Move(int delta)
        {
            SelectIndex(_viewModel.SelectedIndex + delta);
        }

        private void SelectIndex(int index)
        {
            _viewModel.Select(index);
            if (_viewModel.Items.Count > 0)
            {
                _message = string.Empty;
            }
        }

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
        /// 選択中のパスを、呼び出し元と同じ種類のシェルで新しいウィンドウに開く。一覧は閉じない。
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

        private void RequestRemoval()
        {
            _pendingRemoval = _viewModel.SelectedPath;
        }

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

        private static int ListRows()
        {
            return Math.Max(0, Console.WindowHeight - FooterRows);
        }

        private void Draw(PickerRenderer renderer)
        {
            int width = Math.Max(1, Console.WindowWidth - 1);
            int rows = ListRows();
            _viewModel.EnsureVisible(Math.Max(1, rows));

            string status = _command == null ? BuildStatus() : string.Empty;
            string message = Console.WindowHeight > 1 ? _message : null;
            Console.Write(renderer.Render(_viewModel.Items, _viewModel.Top, _viewModel.SelectedIndex, rows, width,
                message, status, _command, _summaryTarget == null ? null : ":summary "));
        }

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
