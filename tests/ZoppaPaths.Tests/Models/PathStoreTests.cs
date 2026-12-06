using System;
using System.IO;
using System.Text;
using Xunit;
using ZoppaPaths.Cli;
using ZoppaPaths.Models;

namespace ZoppaPaths.Tests
{
    public sealed class PathStoreTests : IDisposable
    {
        private readonly string _dir;
        private readonly string _file;

        public PathStoreTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "LauncherTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _file = Path.Combine(_dir, "paths.txt");
        }

        public void Dispose()
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, true);
            }
        }

        private void WriteFile(params string[] lines)
        {
            File.WriteAllLines(_file, lines, new UTF8Encoding(false));
        }

        [Fact]
        public void Normalize_RemovesTrailingBackslash()
        {
            Assert.Equal(@"C:\Windows", PathStore.Normalize(@"C:\Windows\"));
        }

        [Fact]
        public void Normalize_KeepsDriveRoot()
        {
            Assert.Equal(@"C:\", PathStore.Normalize(@"C:\"));
        }

        [Fact]
        public void Add_IgnoresDuplicatesCaseInsensitively()
        {
            var store = new PathStore(_file);

            Assert.True(store.Add(@"C:\Windows"));
            Assert.False(store.Add(@"c:\windows\"));

            Assert.Single(store.Entries);
        }

        [Fact]
        public void Load_PropagatesSharingViolations()
        {
            WriteFile(@"C:\Windows");
            using (File.Open(_file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.Throws<IOException>(() => new PathStore(_file));
            }
        }

        [Fact]
        public void Load_PropagatesAccessErrors()
        {
            Directory.CreateDirectory(_file);

            Assert.Throws<UnauthorizedAccessException>(() => new PathStore(_file));
        }

        [Fact]
        public void Load_SkipsLegacyRowsCommentsAndBlanks()
        {
            WriteFile(@"C:\Windows", @"C:\Windows" + "\t3000", "# comment", "", "\t" + @"C:\Users");

            var store = new PathStore(_file);

            PathEntry entry = Assert.Single(store.Entries);
            Assert.Equal(@"C:\Users", entry.Path);
            Assert.Equal(string.Empty, entry.Summary);
            Assert.Equal(0, entry.LastUsedTicks);
        }

        [Fact]
        public void Load_ReadsTabSeparatedTicks()
        {
            WriteFile("System folder\t" + @"C:\Windows" + "\t3000");

            var store = new PathStore(_file);

            Assert.Equal(3000, store.Entries[0].LastUsedTicks);
        }

        [Fact]
        public void Load_TreatsInvalidTicksAsUnused()
        {
            WriteFile("\t" + @"C:\Windows" + "\tabc");

            var store = new PathStore(_file);

            Assert.Equal(0, store.Entries[0].LastUsedTicks);
        }

        [Fact]
        public void Load_SkipsDuplicateEntries()
        {
            WriteFile("\t" + @"C:\Windows", "\t" + @"c:\windows");

            var store = new PathStore(_file);

            Assert.Single(store.Entries);
        }

        [Fact]
        public void MarkUsed_SetsTicksAndPersists()
        {
            var store = new PathStore(_file);
            store.Add(@"C:\Windows");

            store.MarkUsed(@"C:\Windows");

            Assert.True(store.Entries[0].LastUsedTicks > 0);

            var reloaded = new PathStore(_file);
            Assert.Equal(store.Entries[0].LastUsedTicks, reloaded.Entries[0].LastUsedTicks);
        }

        [Fact]
        public void Add_PersistsTimestampAheadOfExistingEntries()
        {
            WriteFile("\t" + @"C:\Windows" + "\t3000");
            var store = new PathStore(_file);
            store.Add(@"C:\Users");
            store.Add(@"C:\Program Files");

            var reloaded = new PathStore(_file);
            Assert.True(reloaded.Entries[1].LastUsedTicks > reloaded.Entries[0].LastUsedTicks);
            Assert.True(reloaded.Entries[2].LastUsedTicks > reloaded.Entries[1].LastUsedTicks);
        }

        [Fact]
        public void SummaryCommand_UpdatesRegisteredEntryWithoutChangingTimestamp()
        {
            var store = new PathStore(_file);
            store.Add(@"C:\Program Files");
            long ticks = store.Entries[0].LastUsedTicks;

            Assert.Equal(ExitCode.Error, CliCommands.Run(store, new[] { "summary", "Unknown", @"C:\Missing" }));
            Assert.Equal(ExitCode.Success, CliCommands.Run(store, new[] { "summary", "Work tools", @"c:\program files\" }));

            PathEntry entry = Assert.Single(new PathStore(_file).Entries);
            Assert.Equal("Work tools", entry.Summary);
            Assert.Equal(ticks, entry.LastUsedTicks);
        }

        [Fact]
        public void Save_RoundTripsUriSummaryAndTimestamp()
        {
            const string address = "https://example.com/docs/";
            var store = new PathStore(_file);
            store.Add(address, "# Reference");
            store.MarkUsed(address);

            var reloaded = new PathStore(_file);
            PathEntry entry = Assert.Single(reloaded.Entries);
            Assert.Equal(address, entry.Path);
            Assert.Equal("# Reference", entry.Summary);
            Assert.Equal(store.Entries[0].LastUsedTicks, entry.LastUsedTicks);
            Assert.True(entry.Matches("REFERENCE"));
            Assert.True(entry.Matches("example.com"));
            Assert.False(entry.Matches("missing"));
        }

        [Fact]
        public void Remove_DeletesEntryAndReturnsResult()
        {
            var store = new PathStore(_file);
            store.Add(@"C:\Windows");

            Assert.True(store.Remove(@"C:\Windows\"));
            Assert.False(store.Remove(@"C:\Windows"));
            Assert.Empty(store.Entries);
        }
    }
}
