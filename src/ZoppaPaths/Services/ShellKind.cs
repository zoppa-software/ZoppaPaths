namespace ZoppaPaths.Services
{
    /// <summary>起動先やコマンド書式の選択に使うシェルまたは端末の種類。</summary>
    internal enum ShellKind
    {
        /// <summary>コマンド プロンプト（cmd.exe）。</summary>
        Cmd,

        /// <summary>Windows PowerShell（powershell.exe）。</summary>
        PowerShell,

        /// <summary>PowerShell 7 など、pwsh.exe で起動する PowerShell。</summary>
        Pwsh,

        /// <summary>新しいシェルの起動先として使う Windows Terminal（wt.exe）。</summary>
        WindowsTerminal
    }
}
