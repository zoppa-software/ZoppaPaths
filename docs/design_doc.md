# zpaths 設計書

## 概要

zpaths は、登録したファイル、フォルダー、URI を一覧から選んで開く Windows 向けコンソールアプリケーションです。ローカルフォルダーへの移動や、フォルダーを作業ディレクトリにした新規シェルの起動にも対応します。対話モードには、標準入出力が接続された Win32 コンソールと仮想ターミナル（VT）出力のサポートが必要です。

## モジュール構成

[ZoppaPaths.slnx](../ZoppaPaths.slnx) は C# / .NET Framework 4.8 の本体と xUnit テストプロジェクトで構成します。本体の出力名は zpaths.exe です。

本体のソースは `src/ZoppaPaths/` にあります。ピッカーは Views が端末の入力を受け取り、ViewModels の状態を更新して再描画します。テストは `tests/ZoppaPaths.Tests/` にあり、対象の役割に合わせてフォルダーを分けています。

| 場所 | 役割 |
| --- | --- |
| `Program.cs` | 起動時の準備、CLI とピッカーの振り分け、ピッカーの選択結果の実行 |
| `Cli/` | CLI コマンドの引数処理と出力 |
| `Views/` | ピッカーのキー・マウス入力、画面描画、端末の配色 |
| `ViewModels/` | 一覧の絞り込み・並び順・選択・スクロール位置、コマンド入力の編集状態 |
| `Models/` | 登録項目と `paths.txt` の読み書き・正規化 |
| `Services/` | CLI とピッカーが共用する登録処理、対象や新規シェルの起動 |
| `Infrastructure/` | Win32 のコンソール API |
| `Localization/` | 英語・日本語の表示リソース |
| `App.config` | 配色などのアプリケーション設定 |

## クラス図

本体の起動、対話操作、登録データの読み書きに関わる主要クラスを示します。実線は保持する参照、点線は呼び出しや生成による依存を表します。黒いひし形は、クラスが生成して管理する要素を示します。

```mermaid
classDiagram
    direction TB

    class Program {
        Main(args)
        RunPick(store, filter)
    }
    class CliCommands {
        Run(store, args)
    }
    class Picker {
        Run()
    }
    class PickerViewModel {
        Items
        SelectedPath
        SetFilter(filter)
        SetSort(sortByRecent)
    }
    class PickerRenderer {
        Render(...)
    }
    class CommandLineEditor {
        Text
        BuildView(prompt, width, caretOffset)
    }
    class CommandColors {
        Load(output)
        ReadReply(key)
    }
    class PathStore {
        Entries
        Add(path, summary)
        SetSummary(path, summary)
        Remove(path)
        MarkUsed(path)
    }
    class PathEntry {
        Path
        Summary
        LastUsedTicks
        Matches(filter)
    }
    class PathRegistration {
        TryRegister(store, path, summary, message)
    }
    class ShellLauncher {
        BuildOpenTarget(path)
        BuildExplorerTarget(path)
        InjectCommand(command)
    }
    class NativeConsole {
        ReadConsoleInput(...)
        WriteConsoleInput(...)
    }

    Program ..> CliCommands : CLI の実行
    CliCommands ..> Program : 絞り込み付きピッカーの起動
    Program ..> Picker : 生成と実行
    Program ..> PathStore : 起動時に生成
    Program ..> ShellLauncher : 選択結果を開く
    CliCommands ..> PathStore : 一覧・更新・削除
    CliCommands ..> PathRegistration : 登録
    Picker --> PathStore : 登録項目と使用時刻
    Picker *-- PickerViewModel : 表示状態
    Picker *-- "0..1" CommandLineEditor : 入力中の編集状態
    Picker ..> PickerRenderer : 画面描画
    Picker ..> PathRegistration : 登録
    Picker ..> ShellLauncher : シェルとエクスプローラー
    Picker ..> NativeConsole : 端末モードと入力
    PickerRenderer --> CommandColors : 描画色
    PickerRenderer ..> CommandLineEditor : 入力欄の表示
    CommandColors ..> NativeConsole : 画面バッファーの配色
    ShellLauncher ..> NativeConsole : 親シェルへのキー入力
    PathRegistration ..> PathStore : 検証済みの対象を登録
    PathStore *-- "0..*" PathEntry : 保存順の登録項目
    PickerViewModel --> "0..*" PathEntry : 絞り込みと並べ替え
```

## インストーラー

[ZoppaPathsInstaller.vdproj](../installer/ZoppaPathsInstaller.vdproj) は Visual Studio Installer Projects 用のセットアッププロジェクトです。Visual Studio Installer Projects を有効にした Visual Studio で `ZoppaPaths.slnx` を開き、Release 構成をビルドすると、`installer/Release/` に `setup.exe` と `zpaths_installer.msi` を出力します。

同梱の [BuildMsi.ps1](../installer/BuildMsi.ps1) でも、Windows 上で次を実行すると同じ出力を生成できます。

```powershell
.\installer\BuildMsi.ps1
```

このスクリプトは `dotnet build` で本体をビルドした後、`makecab.exe` と Windows Installer の COM API で MSI を作り、Visual Studio の `vswhere.exe` で見つけた MSBuild により .NET Framework 4.8 のブートストラッパーを生成します。そのため、.NET SDK、`makecab.exe`、Windows Installer、Visual Studio の MSBuild と ClickOnce Bootstrapper（.NET Framework 4.8 のパッケージ）が必要です。生成物は `installer/Release/` の `setup.exe` と `zpaths_installer.msi` です。

両ファイルを同じフォルダーに置いて `setup.exe` を実行します。セットアップは .NET Framework 4.8 を確認し、`%LOCALAPPDATA%\zoppa_software\ZoppaPaths` に本体と設定ファイルを配置します。インストール時にユーザーの PATH にインストール先を追加し、アンインストール時にその項目を削除します。インストール後は新しい端末から `zpaths` を実行できます。

## コマンドライン

登録データは `%LOCALAPPDATA%\zoppa_software\ZoppaPaths\paths.txt` に保存します。起動時はこのファイルを読み込みます。保存ファイルがまだなければ空の一覧で起動します。

コマンド名は大文字小文字を区別しません。

| 呼び出し | 動作 |
| --- | --- |
| `zpaths` | ピッカーを開きます。 |
| `zpaths add [--summary "説明"] [対象]` | 既存のファイル・フォルダー、または絶対 URI を登録します。対象を省略すると現在の作業ディレクトリを登録します。新規登録時は使用時刻を記録し、ピッカーの最近使用順で先頭に表示します。登録済みの場合はメッセージを表示して正常終了します。 |
| `zpaths summary "説明" <対象>` | 登録済みの対象の説明を設定または更新します。空文字を指定すると説明を消去します。対象が未登録の場合はエラーです。説明の更新で使用時刻は変わりません。 |
| `zpaths remove <対象>`、`zpaths rm <対象>` | 登録を削除します。対象が省略された場合や未登録の場合はエラーです。 |
| `zpaths list [検索文字列]` | 保存順に番号付きで標準出力へ表示し、説明がある場合は丸括弧で囲みます。検索文字列を指定した場合は一致項目だけを表示します。 |
| `zpaths filter [--any] <検索語> [検索語 ...]` | パスまたは説明を検索語で絞り込んでピッカーを開きます。既定ではすべての検索語に一致する項目を表示し、`--any` を先頭に付けるといずれかの検索語に一致する項目を表示します。検索語の省略はエラーです。 |
| `zpaths filterlist [--any] <検索語> [検索語 ...]` | `filter` と同じ検索条件で一致する項目を保存順に標準出力へ表示します。 |
| `zpaths help`、`zpaths -h`、`zpaths --help`、`zpaths /?` | ヘルプを表示します。 |

実行例

```powershell
zpaths add --summary "作業フォルダー" "C:\Work"
zpaths add --summary "社内資料" "https://example.com/docs"
zpaths summary "プロジェクト資料" "C:\Work"
zpaths list
zpaths filter "作業 資料"
zpaths filterlist "作業 資料"
zpaths remove "C:\Work"
zpaths help
```

検索はパスまたは説明に対する大文字小文字を区別しない部分一致です。CLI で複数の検索引数を渡すと、空白でつないで一つの検索文字列として扱います。CLI の一覧では一致した項目に 1 から連番を振ります。ローカルのファイルやフォルダーが見つからない項目には「[存在しません]」を表示します。URI への疎通確認は行いません。

終了コードは `0` が成功、`1` がピッカーで確定せずに終了、`2` が処理済みエラーです。

ヘルプ、ステータス、エラーメッセージには .NET の UI カルチャを使います。日本語のカルチャでは `ja/zpaths.resources.dll` を読み込み、それ以外は本体に埋め込んだ英語を表示します。

## ピッカー

1 行目からパスと説明を表示し、選択行を反転表示します。画面下部のステータスは二段です。上段には操作メッセージを表示します。下段には並び順、検索文字列、絞り込み後の一覧での選択位置、登録全体の件数を表示し、コマンド入力や削除確認の際は下段を入力・確認欄として使います。該当項目がなければ選択位置は `0` です。表示領域が 1 行しかない場合は下段だけを表示します。

初期状態は最近使用順です。`zpaths filter` に検索語を渡して起動すると、初回描画からその検索語で絞り込みます。登録時または最後に使った際に記録した使用時刻の降順に並べ、同時刻の項目は現在のカルチャに基づく大文字小文字を区別しないパス名順にします。絞り込みや並び替えの後も、表示対象に残っている項目は選択を維持します。

| 操作 | 動作 |
| --- | --- |
| ↑ / ↓、Page Up / Down、Home / End | 1 行、1 ページ、一覧の先頭・末尾へ移動します。 |
| マウス移動、ホイール | ポインター下の行を選択します。ホイールは選択位置を 3 行ずつ動かします。 |
| Enter、左クリック | 選択を確定して対象を開きます。 |
| N、右クリック | 選択中のフォルダーを作業ディレクトリとする新規シェルを起動します。ピッカーは開いたままです。 |
| `E` | 選択中のフォルダーをエクスプローラーで開きます。ファイルの場合はそのファイルを選択表示し、ピッカーは開いたままにします。 |
| Delete | ステータスの下段に、選択項目の削除確認を表示します。 |
| Ctrl+Q | 選択を確定せずにピッカーを閉じます。 |
| Ctrl+D | 上段に操作案内を表示し、コマンド欄の `:summary` に続けて選択中の説明を表示します。Enter で保存、Esc で取り消し、空欄で保存すると説明を消去します。 |
| Ctrl+S | 最近使用順と名前順を切り替えます。 |
| Ctrl+F | `:filter ` を入力欄にセットします。検索語を入力して Enter で絞り込み、検索語を空欄のまま実行すると解除します。 |
| Esc | コマンド入力を開始します。入力中に押すと取り消します。 |

### コマンド入力

入力欄は `:` から始まります。左右矢印でカーソルを移動でき、入力した文字はカーソル位置に挿入されます。Backspace は左側、Delete は右側の文字を削除します。長い入力はカーソルが見えるように横にスクロールします。移動や削除は UTF-16 のサロゲートペアを一つとして扱います。Enter はコマンドを実行してステータス表示に戻ります。

| コマンド | 動作 |
| --- | --- |
| `:sort name` / `:sort use` | 名前順または最近使用順に並べ替えます。 |
| `:filter [--any] [検索語 ...]` | CLI と同じ検索条件を適用します。スペースを含む語句は二重引用符で囲みます。引数なしで実行すると絞り込みを解除します。 |
| `:summary [説明]` | 選択中の項目の説明を更新します。引数を省略すると編集欄が開き、`""` を渡すと説明を消去します。更新後は絞り込みを適用し直します。使用時刻は更新しません。 |
| `:explorer` | 選択中のフォルダーを開くか、ファイルを親フォルダーで選択表示します。引数は不要です。 |
| `:add [--summary "説明"] [対象]` | CLI の add と同じ条件で登録し、現在の絞り込みと並び順で一覧を更新します。複数語の説明は二重引用符で囲みます。 |
| `:rm` | Delete と同じ確認を表示します。 |
| `:q` | 選択を確定せずにピッカーを閉じます。終了コードは `1` です。 |

説明付きで登録するには、Esc を押し、表示済みの `:` に続けて `add --summary "社内資料" https://example.com/docs` と入力して Enter を押します。

削除の確認中は `Y` で削除し、`N` または Esc で取り消します。

### 端末制御と配色

ピッカーは VT 出力とマウス入力を有効にし、QuickEdit を無効にして代替画面バッファに切り替えます。入力イベントのまとまりごとに表示を更新し、終了時にカーソル表示、画面バッファ、コンソールモードを復元します。描画時は自動改行を避けるため右端の 1 列を空けます。コマンド入力中は、下段の行頭からカーソル直前までの文字を再出力し、端末の文字幅に合わせてカーソル位置を復元します。

配色には Win32 コンソールの前景色と背景色を使用し、端末から OSC 10 / 11 の応答があればその色で更新します。どちらの色も取得できない場合の初期値は白い文字と黒い背景です。コマンド欄とステータス欄の背景色は、端末の背景色に前景色を 25% 混ぜた色です。説明文は基準となる文字色の RGB 各成分を 50% 下げます。選択行では反転後の文字色を基準にします。

コマンド欄とステータス欄の色を上書きするには、zpaths.exe.config の `appSettings` を編集し、再起動します。ビルド時の設定元は [App.config](../src/ZoppaPaths/App.config) です。

| キー | 設定値 |
| --- | --- |
| `CommandBackgroundColor` | 背景色を `#RRGGBB` で指定します。空欄や無効な値では自動計算します。 |
| `CommandForegroundColor` | 文字色を `#RRGGBB` で指定します。空欄や無効な値では端末の既定色を使います。 |

## 選択した対象の開き方

Enter または左クリックで確定すると、ピッカーは対象を検証して最終使用時刻を保存します。コンソールを復元してから、Program が以下の方法で対象を開きます。

| 対象 | 動作 |
| --- | --- |
| `http:` / `https:` URI | Windows の既定のブラウザーで開きます。 |
| その他の `file:` 以外の絶対 URI | 対応する Windows の既定のハンドラーに渡します。 |
| ファイル（ローカルまたは共有先） | Windows のファイル関連付けで開きます。 |
| 共有フォルダー（UNC） | `explorer.exe` で開きます。拡張 UNC パスは通常の UNC 形式に変換します。 |
| ローカルフォルダー | 呼び出し元のシェルに作業ディレクトリの移動コマンドを渡します。 |

`E` または `:explorer` で開くときは、選択したファイルやフォルダーが存在するか確認します。フォルダーはエクスプローラーで開き、ファイルは `/select,` を使って親フォルダー内で選択表示します。起動後は選択項目の使用時刻を更新し、選択を維持したまま現在の並び順を適用します。未選択、対象が存在しない場合、起動エラーのメッセージはステータス上段に表示します。`file:` 以外の URI を選んだ場合は、Enter で開くよう案内します。

`file:` URI は正規化時にファイルシステムのパスへ変換します。相対パスは現在の作業ディレクトリを基準に解決します。

親シェルの判定では、WMI の `Win32_Process.ParentProcessId` を最大 10 階層たどり、最も近い `cmd`、`powershell`、`pwsh` を選びます。見つからない場合は cmd の書式を使います。cmd には `cd /d "<パス>"`、PowerShell 系には `Set-Location -LiteralPath '<パス>'` を渡します。PowerShell のパスに含まれる単一引用符は二重化します。移動コマンドと末尾の Enter は `WriteConsoleInput` で入力バッファに書き込みます。終了コード `0` は書き込みの成功を示します。シェルでの実行結果は取得しません。

新規シェルの起動では、`WT_SESSION` が設定されている場合は `wt.exe -d "<パス>"` を使い、それ以外は親シェルの種類に応じて `cmd.exe /k`、`powershell.exe -NoExit`、`pwsh.exe -NoExit` を使います。ピッカーは初回のシェル判定を保持し、起動成功後に最終使用時刻を更新します。

## 保存形式と制約

- `paths.txt` は BOM なし UTF-8 です。1 行に `説明<TAB>パス` を保存し、使用時刻があれば `<TAB>UTC の Ticks` を追加します。説明が空の場合も先頭のタブを保存します。説明が `#` で始まる場合はコメントと区別するため先頭に空白を付けます。
- 空行と `#` で始まるコメントは読み飛ばし、保存時に書き戻しません。説明と対象の2列、または使用時刻を加えた3列を読み込みます。説明は空欄にできます。対象の列には絶対パスまたは絶対 URI が必要です。不正または負の時刻は未使用として扱います。
- `file:` 以外の絶対 URI は前後の空白を除いて保持します。ファイルシステムのパスは `Path.GetFullPath` で正規化し、ドライブルートを保って末尾のバックスラッシュを除去します。重複は `OrdinalIgnoreCase` で判定し、読み込みでは最初の項目を採用します。
- 登録・説明の更新・削除・使用時刻の更新ではファイル全体を書き直します。ピッカーの並び替えは保存順に影響しません。並行書き込みの調停や原子的なファイル置換はありません。
- 起動時に保存先の準備や読み込みで `IOException` または `UnauthorizedAccessException` が発生した場合は、理由を標準エラー出力に表示し、終了コード `2` を返します。CLI の登録・説明の更新・削除で保存に失敗した場合は、ファイルアクセス例外が伝播することがあります。選択確定後の起動や移動に失敗した場合、保存済みの最終使用時刻は残ります。
- 表示幅は ASCII を 1 列、それ以外の UTF-16 コード単位を 2 列とする近似です。結合文字や絵文字の表示位置は端末によってずれる場合があります。
