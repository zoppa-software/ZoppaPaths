using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using ZoppaPaths.Infrastructure;
using ZoppaPaths.Localization;
using ZoppaPaths.Models;

namespace ZoppaPaths.Services
{
    /// <summary>
    /// 呼び出し元のシェルを判定し、シェルやエクスプローラーの起動と親シェルへの入力を扱う。
    /// </summary>
    internal static class ShellLauncher
    {
        /// <summary>親プロセスをたどってシェルを探す際の探索上限。</summary>
        private const int MaxAncestorDepth = 10;

        /// <summary>Enter キーを表す Win32 の仮想キーコード。</summary>
        private const ushort VK_RETURN = 0x0D;

        /// <summary>
        /// WT_SESSION に値があれば Windows Terminal を選ぶ。
        /// 値がなければ親プロセスからシェルの種類を判定する。
        /// </summary>
        public static ShellKind DetectShell()
        {
            // Windows Terminal 内では、新しいシェルの起動に wt.exe を使う。
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WT_SESSION")))
            {
                return ShellKind.WindowsTerminal;
            }

            // 上記以外は、親プロセスの名前からシェルの種類を判定する
            return DetectParentShell();
        }

        /// <summary>
        /// 親プロセスを近い順に最大 10 階層たどり、最初に見つかった cmd、powershell、pwsh の種類を返す。
        /// 対応するシェルを特定できなければ cmd を返す。
        /// </summary>
        public static ShellKind DetectParentShell()
        {
            // ランチャー自身から探索を始め、直近の親を最初に調べる。
            int pid = Process.GetCurrentProcess().Id;
            for (int depth = 0; depth < MaxAncestorDepth; depth++)
            {
                // 親プロセスの ID を取得する。取得できなければ探索を打ち切る
                pid = GetParentPid(pid);
                if (pid <= 0)
                {
                    break;
                }

                // 親プロセスの名前を取得する。取得できなければ探索を打ち切る
                string name;
                try
                {
                    name = Process.GetProcessById(pid).ProcessName.ToLowerInvariant();
                }
                catch (ArgumentException)
                {
                    break; // 既に終了している
                }

                // 親プロセスの名前からシェルの種類を判定する
                switch (name)
                {
                    case "pwsh":
                        return ShellKind.Pwsh;
                    case "powershell":
                        return ShellKind.PowerShell;
                    case "cmd":
                        return ShellKind.Cmd;
                }
            }

            // 対応するシェルを特定できなければ、cmd を返す
            return ShellKind.Cmd;
        }

        /// <summary>
        /// 指定フォルダーを作業フォルダーにした新しいウィンドウで、シェルを起動する。
        /// </summary>
        public static void OpenNewWindow(string path, ShellKind kind)
        {
            // wt.exe には作業フォルダーを渡し、PowerShell と cmd には起動後もシェルを維持する引数を渡す。
            ProcessStartInfo psi;
            switch (kind)
            {
                case ShellKind.WindowsTerminal:
                    psi = new ProcessStartInfo("wt.exe", "-d " + Quote(path));
                    break;
                case ShellKind.PowerShell:
                    psi = new ProcessStartInfo("powershell.exe", "-NoExit");
                    break;
                case ShellKind.Pwsh:
                    psi = new ProcessStartInfo("pwsh.exe", "-NoExit");
                    break;
                default:
                    psi = new ProcessStartInfo("cmd.exe", "/k");
                    break;
            }

            // 作業フォルダーを指定してシェルを起動する。UseShellExecute を true にしないと、作業フォルダーが反映されない。
            psi.UseShellExecute = true;
            psi.WorkingDirectory = path;
            Process.Start(psi);
        }

        /// <summary>
        /// 指定シェルの書式で、フォルダーへ移動するコマンド文字列を作る。
        /// </summary>
        public static string BuildCdCommand(string path, ShellKind kind)
        {
            // PowerShell 系ではリテラルパスを指定し、cmd ではドライブも切り替える。
            switch (kind)
            {
                case ShellKind.PowerShell:
                case ShellKind.Pwsh:
                    return "Set-Location -LiteralPath '" + path.Replace("'", "''") + "'";
                default:
                    return "cd /d \"" + path + "\"";
            }
        }

        /// <summary>
        /// 現在のコンソールの入力バッファに文字列をキー入力として書き込み、末尾で Enter を押したことにする。
        /// 親シェルがランチャー終了後に入力を読み取れるようにする。コマンドの実行結果は取得しない。
        /// </summary>
        public static void InjectCommand(string command)
        {
            // 親シェルと共有するコンソールの入力バッファーに書き込む。
            IntPtr hIn = NativeConsole.GetStdHandle(NativeConsole.STD_INPUT_HANDLE);

            // 各文字を、押下と解放の対にして入力バッファーへ渡す。
            var records = new List<NativeConsole.INPUT_RECORD>();
            foreach (char c in command)
            {
                records.Add(MakeKey(c, 0, true));
                records.Add(MakeKey(c, 0, false));
            }

            // 文字列の入力後に Enter の押下と解放を追加して、コマンドを確定する。
            records.Add(MakeKey('\r', VK_RETURN, true));
            records.Add(MakeKey('\r', VK_RETURN, false));

            // 入力バッファーに書き込む。書き込みに失敗した場合は例外を投げる。
            uint written;
            if (!NativeConsole.WriteConsoleInput(hIn, records.ToArray(), (uint)records.Count, out written))
            {
                throw new InvalidOperationException(string.Format(Resources.ConsoleWriteFailed, Marshal.GetLastWin32Error()));
            }
        }

        /// <summary>
        /// 共有フォルダーにはエクスプローラー、既存のファイルやファイル以外の URI には既定のハンドラーの起動情報を作る。
        /// ローカルフォルダーへの移動は親シェルが行うため、起動情報を作らない。
        /// </summary>
        /// <returns>起動情報。該当する起動方法がなければ <see langword="null"/>。</returns>
        internal static ProcessStartInfo BuildOpenTarget(string path)
        {
            const string extendedUncPrefix = @"\\?\UNC\";

            // 拡張 UNC パスを、起動先に渡す通常の UNC 形式に変換する。
            if (path.StartsWith(extendedUncPrefix, StringComparison.OrdinalIgnoreCase))
            {
                path = @"\\" + path.Substring(extendedUncPrefix.Length);
            }

            // 既存のファイルや URI は、既定のハンドラーで開く。
            if (PathStore.IsUri(path) || File.Exists(path))
            {
                return new ProcessStartInfo(path)
                {
                    UseShellExecute = true,
                    Verb = "open"
                };
            }

            // 共有フォルダーを開くためのエクスプローラー起動情報を作る。
            Uri uri;
            if (Uri.TryCreate(path, UriKind.Absolute, out uri) && uri.IsFile && uri.IsUnc)
            {
                return CreateExplorerStartInfo(path, selectFile: false);
            }

            return null;
        }

        /// <summary>既存のフォルダーを開くか、既存のファイルを親フォルダーで選択表示するための起動情報を作る。</summary>
        /// <returns>エクスプローラーの起動情報。対象をファイルやフォルダーとして確認できなければ <see langword="null"/>。</returns>
        internal static ProcessStartInfo BuildExplorerTarget(string path)
        {
            if (Directory.Exists(path))
            {
                return CreateExplorerStartInfo(path, selectFile: false);
            }

            return File.Exists(path) ? CreateExplorerStartInfo(path, selectFile: true) : null;
        }

        /// <summary>拡張パスの接頭辞を取り除き、エクスプローラーに渡す引数を組み立てる。</summary>
        /// <param name="path">エクスプローラーに渡す対象のパス。</param>
        /// <param name="selectFile">ファイルを選択表示する場合は <see langword="true"/>。</param>
        private static ProcessStartInfo CreateExplorerStartInfo(string path, bool selectFile)
        {
            const string extendedUncPrefix = @"\\?\UNC\";

            // 拡張 UNC パスを、起動先に渡す通常の UNC 形式に変換する。
            if (path.StartsWith(extendedUncPrefix, StringComparison.OrdinalIgnoreCase))
            {
                path = @"\\" + path.Substring(extendedUncPrefix.Length);
            }
            else if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
            {
                path = path.Substring(4);
            }

            // ファイルの場合は /select で親フォルダーを開き、そのファイルを選択する。
            return new ProcessStartInfo("explorer.exe", (selectFile ? "/select," : string.Empty) + Quote(path))
            {
                UseShellExecute = true
            };
        }

        /// <summary>1 文字または仮想キーの押下・解放を表すコンソール入力レコードを作る。</summary>
        private static NativeConsole.INPUT_RECORD MakeKey(char c, ushort virtualKey, bool keyDown)
        {
            var record = new NativeConsole.INPUT_RECORD();
            record.EventType = NativeConsole.KEY_EVENT;
            record.KeyEvent.bKeyDown = keyDown ? 1 : 0;
            record.KeyEvent.wRepeatCount = 1;
            record.KeyEvent.wVirtualKeyCode = virtualKey;
            record.KeyEvent.wVirtualScanCode = 0;
            record.KeyEvent.UnicodeChar = c;
            record.KeyEvent.dwControlKeyState = 0;
            return record;
        }

        /// <summary>WMI から指定したプロセスの親プロセス ID を取得する。</summary>
        /// <returns>親プロセス ID。WMI の照会結果から取得できなければ -1。</returns>
        private static int GetParentPid(int pid)
        {
            try
            {
                // WMI で Win32_Process クラスを検索し、指定したプロセスの親プロセス ID を取得する。
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT ParentProcessId FROM Win32_Process WHERE ProcessId = " + pid))
                {
                    foreach (ManagementObject mo in searcher.Get())
                    {
                        return Convert.ToInt32(mo["ParentProcessId"]);
                    }
                }
            }
            catch (ManagementException)
            {
                // WMI に問い合わせできない場合は親を取得できない扱いにする
            }

            return -1;
        }

        /// <summary>
        /// コマンドライン引数用に二重引用符で囲む。末尾が '\' のパス (ドライブルート) は
        /// 閉じ引用符がエスケープされないよう '\' を重ねる。
        /// </summary>
        private static string Quote(string path)
        {
            string tail = path.EndsWith("\\", StringComparison.Ordinal) ? "\\" : string.Empty;
            return "\"" + path + tail + "\"";
        }
    }
}
