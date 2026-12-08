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
    /// <summary>終了コード列挙型。</summary>
    internal enum ExitCode
    {
        /// <summary>正常終了。</summary>
        Success = 0,

        /// <summary>操作がキャンセルされた。</summary>
        Cancelled = 1,

        /// <summary>エラーが発生した。</summary>
        Error = 2
    }

    /// <summary>アプリケーションのエントリポイントを提供し、パス選択とコマンド実行を統括します。</summary>
    /// <remarks>
    /// コマンドライン引数を使用して CLI 実行を選択します。
    /// そうでない場合はパスピッカーを開きます。パスデータはローカルアプリケーションデータディレクトリに保存されます。
    /// </remarks>
    internal static class Program
    {
        /// <summary>
        /// エントリポイント。
        /// </summary>
        /// <param name="args">コマンドライン引数。</param>
        /// <returns>終了コード。</returns>
        private static int Main(string[] args)
        {
            PathStore store;
            try
            {
                // ローカルアプリケーションデータディレクトリに保存されているパスファイルを読み込む
                string pathsFile = GetPathsFile(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    AppDomain.CurrentDomain.BaseDirectory);
                store = new PathStore(pathsFile);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // パスファイルの読み込みに失敗した場合はエラーを表示して終了する
                Console.Error.WriteLine(string.Format(Resources.ErrorDetails, ex.Message));
                return (int)ExitCode.Error;
            }

            // コマンドライン引数が指定されていなければパスピッカーを開き、そうでなければ CLI 実行を行います。
            var result = (
                args.Length == 0 ?
                RunPick(store) :
                CliCommands.Run(store, args)
            );
            return (int)result;
        }

        /// <summary>
        /// 必要に応じて格納先ディレクトリを作成し、パスファイルの場所を取得します。
        /// </summary>
        /// <param name="localApplicationData">ローカルアプリケーションデータディレクトリ。</param>
        /// <param name="executableDirectory">実行ファイルのディレクトリ。このパラメーターは使用しません。</param>
        /// <returns>paths.txt ファイルのパス。</returns>
        internal static string GetPathsFile(string localApplicationData, string executableDirectory)
        {
            // フォルダがなければ作成する
            string directory = Path.Combine(localApplicationData, "zoppa_software", "ZoppaPaths");
            Directory.CreateDirectory(directory);

            // パスファイルを取得する
            return Path.Combine(directory, "paths.txt");
        }

        /// <summary>
        /// 一覧で選ばれた URI や共有フォルダーを開き、ローカルフォルダーは親シェルで移動する。
        /// 子プロセスは親のカレントディレクトリを変えられないため、入力バッファ経由で親に実行させる。
        /// </summary>
        internal static ExitCode RunPick(PathStore store, PathFilter filter = null)
        {
            string selected;
            try
            {
                // パスピッカーを開き、選択されたパスを取得する
                selected = new Picker(store, filter).Run();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(string.Format(Resources.ErrorDetails, ex.Message));
                return ExitCode.Error;
            }

            // 選択がキャンセルされた場合は終了コードを返す
            if (selected == null)
            {
                return ExitCode.Cancelled;
            }

            try
            {
                // 選択されたパスが HTTPやエクスプローラーで開く場合は別プロセスで開く
                ProcessStartInfo openTarget = ShellLauncher.BuildOpenTarget(selected);
                if (openTarget != null)
                {
                    Process.Start(openTarget);
                    return ExitCode.Success;
                }

                // 選択されたパスがローカルフォルダーの場合は、親シェルで移動する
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
