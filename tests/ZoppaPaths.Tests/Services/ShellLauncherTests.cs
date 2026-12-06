using System.IO;
using Xunit;
using ZoppaPaths.Models;
using ZoppaPaths.Services;

namespace ZoppaPaths.Tests
{
    public sealed class ShellLauncherTests
    {
        [Theory]
        [InlineData("http://example.com/docs")]
        [InlineData("HTTPS://example.com/docs")]
        [InlineData("mailto:someone@example.com")]
        public void BuildOpenTarget_Uri_UsesDefaultHandler(string uri)
        {
            var target = ShellLauncher.BuildOpenTarget(uri);

            Assert.Equal(uri, target.FileName);
            Assert.Equal("open", target.Verb);
            Assert.True(target.UseShellExecute);
        }

        [Theory]
        [InlineData(@"\\server\share\My Folder")]
        [InlineData(@"\\?\UNC\server\share\My Folder")]
        [InlineData("file://server/share/My%20Folder")]
        public void BuildOpenTarget_SharedFolder_UsesExplorer(string path)
        {
            var target = ShellLauncher.BuildOpenTarget(PathStore.Normalize(path));

            Assert.Equal("explorer.exe", target.FileName);
            Assert.Equal("\"\\\\server\\share\\My Folder\"", target.Arguments);
            Assert.True(target.UseShellExecute);
        }

        [Theory]
        [InlineData(@"C:\Windows")]
        [InlineData("file:///C:/Windows")]
        public void BuildOpenTarget_LocalFolder_UsesParentShell(string path)
        {
            Assert.Null(ShellLauncher.BuildOpenTarget(PathStore.Normalize(path)));
        }

        [Fact]
        public void BuildOpenTarget_LocalFile_UsesDefaultHandler()
        {
            string path = Path.GetTempFileName();
            try
            {
                Assert.True(PathStore.TargetExists(path));

                var target = ShellLauncher.BuildOpenTarget(path);
                Assert.Equal(path, target.FileName);
                Assert.Equal("open", target.Verb);
                Assert.True(target.UseShellExecute);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void BuildExplorerTarget_OpensFoldersAndSelectsFiles()
        {
            string file = Path.GetTempFileName();
            try
            {
                string directory = Path.GetDirectoryName(file);
                var folderTarget = ShellLauncher.BuildExplorerTarget(directory);
                Assert.Equal("explorer.exe", folderTarget.FileName);
                Assert.Equal("\"" + directory + "\"", folderTarget.Arguments);

                var fileTarget = ShellLauncher.BuildExplorerTarget(file);
                Assert.Equal("explorer.exe", fileTarget.FileName);
                Assert.Equal("/select,\"" + file + "\"", fileTarget.Arguments);
                Assert.Null(ShellLauncher.BuildExplorerTarget(file + ".missing"));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Fact]
        public void BuildCdCommand_Cmd_QuotesPathWithSpaces()
        {
            string cmd = ShellLauncher.BuildCdCommand(@"C:\Program Files\App", ShellKind.Cmd);

            Assert.Equal(@"cd /d ""C:\Program Files\App""", cmd);
        }

        [Fact]
        public void BuildCdCommand_Cmd_KeepsAmpersandInsideQuotes()
        {
            string cmd = ShellLauncher.BuildCdCommand(@"C:\R&D", ShellKind.Cmd);

            Assert.Equal(@"cd /d ""C:\R&D""", cmd);
        }

        [Fact]
        public void BuildCdCommand_PowerShell_UsesLiteralPath()
        {
            string cmd = ShellLauncher.BuildCdCommand(@"C:\Program Files\App", ShellKind.PowerShell);

            Assert.Equal(@"Set-Location -LiteralPath 'C:\Program Files\App'", cmd);
        }

        [Fact]
        public void BuildCdCommand_PowerShell_EscapesSingleQuote()
        {
            string cmd = ShellLauncher.BuildCdCommand(@"C:\O'Brien", ShellKind.PowerShell);

            Assert.Equal(@"Set-Location -LiteralPath 'C:\O''Brien'", cmd);
        }

        [Fact]
        public void BuildCdCommand_Pwsh_UsesSamePowerShellSyntax()
        {
            string cmd = ShellLauncher.BuildCdCommand(@"C:\Windows", ShellKind.Pwsh);

            Assert.Equal(@"Set-Location -LiteralPath 'C:\Windows'", cmd);
        }
    }
}
