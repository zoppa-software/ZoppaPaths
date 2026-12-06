using System;
using System.IO;
using ZoppaPaths.Localization;
using ZoppaPaths.Models;
using ZoppaPaths.Services;

namespace ZoppaPaths.Cli
{
    /// <summary>
    /// コマンドライン引数に応じて、登録項目の操作、一覧表示、ピッカーの起動を行う。
    /// </summary>
    internal static class CliCommands
    {
        /// <summary>
        /// 先頭の引数をコマンド名として、大文字と小文字を区別せずに振り分ける。
        /// </summary>
        /// <param name="store">登録データの読み書きに使うストア。</param>
        /// <param name="args">コマンド名から始まる、1 要素以上の引数配列。</param>
        /// <returns>コマンドの実行結果を表す終了コード。</returns>
        internal static ExitCode Run(PathStore store, string[] args)
        {
            switch (args[0].ToLowerInvariant())
            {
                case "add":
                    return RunAdd(store, args);

                case "summary":
                    return RunSummary(store, args);

                case "remove":
                case "rm":
                    return RunRemove(store, args);

                case "list":
                    return RunList(store, string.Join(" ", args, 1, args.Length - 1), parenthesizeSummary: true);

                case "filter":
                case "filterlist":
                    if (args.Length < 2)
                    {
                        // 検索語が指定されていない場合はエラーを表示して終了する
                        Console.Error.WriteLine(Resources.FilterRequired);
                        return ExitCode.Error;
                    }

                    // 後続の引数は空白でつなぎ、複数語でも一つの検索文字列として渡す。
                    string filter = string.Join(" ", args, 1, args.Length - 1);
                    // filter は絞り込んだピッカーを開き、filterlist は一致項目を標準出力に書く。
                    return string.Equals(args[0], "filter", StringComparison.OrdinalIgnoreCase)
                        ? Program.RunPick(store, filter)
                        : RunList(store, filter);

                case "help":
                case "-h":
                case "--help":
                case "/?":
                    PrintUsage();
                    return ExitCode.Success;

                default:
                    // 未知のコマンド名が指定された場合はエラーを表示して終了する
                    Console.Error.WriteLine(string.Format(Resources.UnknownCliCommand, args[0]));
                    PrintUsage();
                    return ExitCode.Error;
            }
        }

        /// <summary>
        /// 対象を登録する。対象が省略された場合は現在の作業ディレクトリを使う。
        /// 先頭の --summary オプションで説明を指定できる。
        /// </summary>
        private static ExitCode RunAdd(PathStore store, string[] args)
        {
            // 説明を指定すると、対象の引数は --summary と説明の後ろから始まる。
            int pathIndex = 1;
            string summary = string.Empty;
            if (args.Length > 1 && string.Equals(args[1], "--summary", StringComparison.OrdinalIgnoreCase))
            {
                // タブや改行を含む説明は、保存データの列や行を分割するため拒否する。
                if (args.Length < 3 || args[2].IndexOfAny(new[] { '\t', '\r', '\n' }) >= 0)
                {
                    Console.Error.WriteLine(Resources.InvalidSummary);
                    return ExitCode.Error;
                }

                summary = args[2].Trim();
                pathIndex = 3;
            }

            // 対象が省略された場合は現在の作業ディレクトリを使う。
            string path = args.Length > pathIndex
                ? string.Join(" ", args, pathIndex, args.Length - pathIndex)
                : Directory.GetCurrentDirectory();

            string message;
            if (!PathRegistration.TryRegister(store, path, summary, out message))
            {
                // 登録に失敗した場合はエラーを表示して終了する
                Console.Error.WriteLine(message);
                return ExitCode.Error;
            }

            // 登録に成功した場合は確認メッセージを表示して終了する
            Console.WriteLine(message);
            return ExitCode.Success;
        }

        /// <summary>
        /// 登録済みの対象の説明を更新する。空の説明を指定すると消去する。
        /// 対象の省略、未登録の対象、タブや改行を含む説明はエラーとして扱う。
        /// </summary>
        private static ExitCode RunSummary(PathStore store, string[] args)
        {
            // 空の説明は消去に使えるため、必須の対象引数だけを確認する。
            if (args.Length < 3 || string.IsNullOrWhiteSpace(args[2]))
            {
                Console.Error.WriteLine(Resources.SummaryUsage);
                return ExitCode.Error;
            }

            // タブや改行を含む説明は、保存データの列や行を分割するため拒否する。
            if (args[1].IndexOfAny(new[] { '\t', '\r', '\n' }) >= 0)
            {
                Console.Error.WriteLine(Resources.InvalidSummary);
                return ExitCode.Error;
            }

            // パスを正規化して、登録済みの対象の説明を更新する。未登録の場合はエラーとして扱う。
            string path = PathStore.Normalize(string.Join(" ", args, 2, args.Length - 2));
            if (!store.SetSummary(path, args[1].Trim()))
            {
                Console.Error.WriteLine(string.Format(Resources.TargetNotRegistered, path));
                return ExitCode.Error;
            }

            // 更新に成功した場合は確認メッセージを表示して終了する
            Console.WriteLine(string.Format(Resources.SummaryUpdated, path));
            return ExitCode.Success;
        }

        /// <summary>
        /// 指定した対象の登録を削除する。対象の省略や未登録の場合はエラーとして扱う。
        /// </summary>
        private static ExitCode RunRemove(PathStore store, string[] args)
        {
            // 引数が 2 つ未満の場合は、削除対象のパスが指定されていないためエラーとして扱う。
            if (args.Length < 2)
            {
                Console.Error.WriteLine(Resources.RemovalPathRequired);
                return ExitCode.Error;
            }

            // パスを作成して、登録済みの対象の削除を試みる。未登録の場合はエラーとして扱う。
            string path = string.Join(" ", args, 1, args.Length - 1);
            if (store.Remove(path))
            {
                Console.WriteLine(string.Format(Resources.TargetRemoved, PathStore.Normalize(path)));
                return ExitCode.Success;
            }

            // 削除に失敗した場合はエラーを表示して終了する
            Console.Error.WriteLine(string.Format(Resources.TargetNotRegistered, PathStore.Normalize(path)));
            return ExitCode.Error;
        }

        /// <summary>
        /// パスまたは説明に検索語を含む登録項目を、保存順に連番付きで標準出力に表示する。
        /// </summary>
        /// <param name="store">一覧の取得元。</param>
        /// <param name="filter">検索語。空文字列の場合は全項目を表示する。</param>
        /// <param name="parenthesizeSummary">説明を丸括弧で囲む場合は <see langword="true"/>。</param>
        /// <returns>該当する項目がない場合も <see cref="ExitCode.Success"/> を返す。</returns>
        private static ExitCode RunList(PathStore store, string filter, bool parenthesizeSummary = false)
        {
            int count = 0;
            foreach (PathEntry entry in store.Entries)
            {
                // 検索語が指定されている場合は、パスまたは説明に含まれる項目だけを表示する。
                if (!entry.Matches(filter))
                {
                    continue;
                }

                // 説明がある場合は、丸括弧で囲むか、先頭に空白を付けるかを選べる。
                string summary = string.Empty;
                if (entry.Summary.Length > 0)
                {
                    summary = parenthesizeSummary
                        ? string.Format(Resources.ListSummary, entry.Summary)
                        : "  " + entry.Summary;
                }

                // 登録済みのパスが存在しない場合は、末尾に欠落マーカーを付ける。
                string mark = PathStore.TargetExists(entry.Path)
                    ? string.Empty : Resources.MissingMarker;
                Console.WriteLine((++count).ToString().PadLeft(3) + ". " + entry.Path + summary + mark);
            }

            // 一致する項目がない場合は、該当なしのメッセージを表示する。
            if (count == 0)
            {
                Console.WriteLine(Resources.NoMatchingRegistrations);
            }
            return ExitCode.Success;
        }

        /// <summary>
        /// 現在の UI カルチャに応じたヘルプを標準出力へ表示する。
        /// </summary>
        private static void PrintUsage()
        {
            Console.WriteLine(Resources.HelpUsage);
        }
    }
}
