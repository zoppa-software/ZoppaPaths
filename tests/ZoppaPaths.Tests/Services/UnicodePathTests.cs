using Xunit;
using ZoppaPaths.Services;

namespace ZoppaPaths.Tests
{
    public sealed class UnicodePathTests
    {
        [Theory]
        [InlineData(@"C:\日本語")]
        [InlineData(@"C:\作業 フォルダ")]
        [InlineData(@"C:\作業　資料")]
        [InlineData(@"C:\開発\Project01")]
        [InlineData(@"C:\ﾃｽﾄ")]
        [InlineData(@"C:\日本語[資料]&開発")]
        [InlineData(@"C:\日本語'OBrien")]
        [InlineData(@"C:\𠮷野家")]
        [InlineData(@"C:\Program Files\App")]
        public void BuildCdCommand_PreservesUnicode(string path)
        {
            Assert.Equal("cd /d \"" + path + "\"", ShellLauncher.BuildCdCommand(path, ShellKind.Cmd));
            var expected = "Set-Location -LiteralPath '" + path.Replace("'", "''") + "'";
            Assert.Equal(expected, ShellLauncher.BuildCdCommand(path, ShellKind.PowerShell));
            Assert.Equal(expected, ShellLauncher.BuildCdCommand(path, ShellKind.Pwsh));
        }
    }
}
