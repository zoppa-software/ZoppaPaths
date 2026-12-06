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
    internal enum ShellKind
    {
        Cmd,
        PowerShell,
        Pwsh,
        WindowsTerminal
    }

    /// <summary>
    /// 呼び出し元のシェルを判定し、指定フォルダーを開いた新しいウィンドウを起動する。
    /// </summary>
    internal static class ShellLauncher
    {
        private const int MaxAncestorDepth = 10;

        /// <summary>
        /// Windows Terminal なら WindowsTerminal。そうでなければ親プロセスをたどり、
        /// 最も上位にあるシェル (cmd / powershell / pwsh) を返す。
        /// l.bat 経由の場合は一時的な cmd が挟まるため、最上位を採用して呼び出し元を優先する。
        /// </summary>
        public static ShellKind DetectShell()
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WT_SESSION")))
            {
                return ShellKind.WindowsTerminal;
            }

            return DetectParentShell();
        }

        /// <summary>
        /// 親プロセスを近い順にたどり、最初に見つかったシェル (cmd / powershell / pwsh) を返す。見つからなければ cmd。
        /// バッチ (.bat) は呼び出し元のシェル内で動くため、直接の親が呼び出し元のシェルになる。
        /// </summary>
        public static ShellKind DetectParentShell()
        {
            int pid = Process.GetCurrentProcess().Id;
            for (int depth = 0; depth < MaxAncestorDepth; depth++)
            {
                pid = GetParentPid(pid);
                if (pid <= 0)
                {
                    break;
                }

                string name;
                try
                {
                    name = Process.GetProcessById(pid).ProcessName.ToLowerInvariant();
                }
                catch (ArgumentException)
                {
                    break; // 既に終了している
                }

                if (name == "pwsh")
                {
                    return ShellKind.Pwsh;
                }
                if (name == "powershell")
                {
                    return ShellKind.PowerShell;
                }
                if (name == "cmd")
                {
                    return ShellKind.Cmd;
                }
            }

            return ShellKind.Cmd;
        }

        /// <summary>
        /// 指定フォルダーを作業フォルダーにした新しいウィンドウで、シェルを起動する。
        /// </summary>
        public static void OpenNewWindow(string path, ShellKind kind)
        {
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

            psi.UseShellExecute = true;
            psi.WorkingDirectory = path;
            Process.Start(psi);
        }

        /// <summary>
        /// 共有フォルダーは Explorer、ファイルと URI は Windows の既定のハンドラーで開く。
        /// ローカルフォルダーの移動は親シェルが行う。
        /// </summary>
        internal static ProcessStartInfo BuildOpenTarget(string path)
        {
            const string extendedUncPrefix = @"\\?\UNC\";
            if (path.StartsWith(extendedUncPrefix, StringComparison.OrdinalIgnoreCase))
            {
                path = @"\\" + path.Substring(extendedUncPrefix.Length);
            }

            if (PathStore.IsUri(path) || File.Exists(path))
            {
                return new ProcessStartInfo(path)
                {
                    UseShellExecute = true,
                    Verb = "open"
                };
            }

            Uri uri;
            if (Uri.TryCreate(path, UriKind.Absolute, out uri) && uri.IsFile && uri.IsUnc)
            {
                return CreateExplorerStartInfo(path, selectFile: false);
            }

            return null;
        }

        internal static ProcessStartInfo BuildExplorerTarget(string path)
        {
            if (Directory.Exists(path))
            {
                return CreateExplorerStartInfo(path, selectFile: false);
            }

            return File.Exists(path) ? CreateExplorerStartInfo(path, selectFile: true) : null;
        }

        private static ProcessStartInfo CreateExplorerStartInfo(string path, bool selectFile)
        {
            const string extendedUncPrefix = @"\\?\UNC\";
            if (path.StartsWith(extendedUncPrefix, StringComparison.OrdinalIgnoreCase))
            {
                path = @"\\" + path.Substring(extendedUncPrefix.Length);
            }
            else if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
            {
                path = path.Substring(4);
            }

            return new ProcessStartInfo("explorer.exe", (selectFile ? "/select," : string.Empty) + Quote(path))
            {
                UseShellExecute = true
            };
        }

        /// <summary>
        /// 指定シェルの書式で、フォルダーへ移動するコマンド文字列を作る。
        /// </summary>
        public static string BuildCdCommand(string path, ShellKind kind)
        {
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
        /// 親シェルと同じコンソールで動いているため、ランチャー終了後にシェルがこの入力を読んで実行する。
        /// </summary>
        public static void InjectCommand(string command)
        {
            IntPtr hIn = NativeConsole.GetStdHandle(NativeConsole.STD_INPUT_HANDLE);

            var records = new List<NativeConsole.INPUT_RECORD>();
            foreach (char c in command)
            {
                records.Add(MakeKey(c, 0, true));
                records.Add(MakeKey(c, 0, false));
            }

            records.Add(MakeKey('\r', VK_RETURN, true));
            records.Add(MakeKey('\r', VK_RETURN, false));

            uint written;
            if (!NativeConsole.WriteConsoleInput(hIn, records.ToArray(), (uint)records.Count, out written))
            {
                throw new InvalidOperationException(string.Format(Resources.ConsoleWriteFailed, Marshal.GetLastWin32Error()));
            }
        }

        private const ushort VK_RETURN = 0x0D;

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

        private static int GetParentPid(int pid)
        {
            try
            {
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
