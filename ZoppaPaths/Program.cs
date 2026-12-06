using System;
using System.Diagnostics;
using System.IO;
using ZoppaPaths.Cli;
using ZoppaPaths.Localization;
using ZoppaPaths.Models;
using ZoppaPaths.Services;
using ZoppaPaths.Views;

namespace ZoppaPaths
{
    internal enum ExitCode
    {
        Success = 0,
        Cancelled = 1,
        Error = 2
    }

    internal static class Program
    {
        private static int Main(string[] args)
        {
            string pathsFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "paths.txt");
            var store = new PathStore(pathsFile);
            return (int)(args.Length == 0 ? RunPick(store) : CliCommands.Run(store, args));
        }

        /// <summary>
        /// 一覧で選ばれた URI や共有フォルダーを開き、ローカルフォルダーは親シェルで移動する。
        /// 子プロセスは親のカレントディレクトリを変えられないため、入力バッファ経由で親に実行させる。
        /// </summary>
        private static ExitCode RunPick(PathStore store)
        {
            string selected;
            try
            {
                selected = new Picker(store).Run();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(string.Format(Resources.ErrorDetails, ex.Message));
                return ExitCode.Error;
            }

            if (selected == null)
            {
                return ExitCode.Cancelled;
            }

            try
            {
                ProcessStartInfo openTarget = ShellLauncher.BuildOpenTarget(selected);
                if (openTarget != null)
                {
                    Process.Start(openTarget);
                    return ExitCode.Success;
                }

                ShellKind shell = ShellLauncher.DetectParentShell();
                ShellLauncher.InjectCommand(ShellLauncher.BuildCdCommand(selected, shell));
                return ExitCode.Success;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(string.Format(Resources.ErrorDetails, ex.Message));
                return ExitCode.Error;
            }
        }
    }
}
