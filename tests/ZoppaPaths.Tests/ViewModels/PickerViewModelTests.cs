using System.Collections.Generic;
using Xunit;
using ZoppaPaths.Models;
using ZoppaPaths.ViewModels;

namespace ZoppaPaths.Tests
{
    public sealed class PickerViewModelTests
    {
        private static PathEntry Entry(string path, long ticks = 0)
        {
            return new PathEntry(path, string.Empty, ticks);
        }

        private static List<string> Sorted(List<PathEntry> entries, System.Comparison<PathEntry> comparison)
        {
            entries.Sort(comparison);
            var result = new List<string>();
            foreach (PathEntry e in entries)
            {
                result.Add(e.Path);
            }

            return result;
        }

        [Fact]
        public void Constructor_AppliesInitialFilterToPathsAndDescriptions()
        {
            var entries = new[]
            {
                Entry(@"C:\Work\Reports", 100),
                new PathEntry(@"C:\Notes", "Work notes", 200),
                Entry(@"C:\Other", 300)
            };

            var model = new PickerViewModel(entries, "WORK");

            Assert.Equal("WORK", model.Filter);
            Assert.Equal(3, model.TotalCount);
            Assert.Equal(new[] { entries[1], entries[0] }, model.Items);
            Assert.Equal(entries[1].Path, model.SelectedPath);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Constructor_AppliesMultipleTermsAndPreservesPhrases(bool matchAny)
        {
            var both = new PathEntry(@"C:\Work", "project notes", 300);
            var workOnly = new PathEntry(@"C:\Work\Archive", "project old notes", 200);
            var phraseOnly = new PathEntry(@"C:\Other", "project notes", 100);
            var neither = Entry(@"C:\Project");
            var model = new PickerViewModel(new[] { both, workOnly, phraseOnly, neither },
                new PathFilter(new[] { "WORK", "project notes" }, matchAny));

            Assert.Equal(matchAny ? new[] { both, workOnly, phraseOnly } : new[] { both }, model.Items);

            model.SetFilter(string.Empty);
            Assert.Equal(4, model.Items.Count);
        }

        [Fact]
        public void SetFilter_PreservesSelectionWhileTheEntryMatches()
        {
            var first = Entry(@"C:\A");
            first = new PathEntry(first.Path, "work", first.LastUsedTicks);
            var selected = Entry(@"C:\B");
            selected = new PathEntry(selected.Path, "work docs", selected.LastUsedTicks);
            var model = new PickerViewModel(new[] { first, selected, Entry(@"C:\C") });
            model.Select(1);

            model.SetFilter("WORK");
            Assert.Equal(selected.Path, model.SelectedPath);
            Assert.Equal(3, model.TotalCount);

            model.SetFilter("docs");
            Assert.Single(model.Items);
            Assert.Equal(0, model.SelectedIndex);
            Assert.Equal(selected.Path, model.SelectedPath);
        }

        [Theory]
        [InlineData("work   \"project notes\"", 1)]
        [InlineData("--ANY work \"project notes\"", 3)]
        [InlineData("\"project notes\"", 2)]
        [InlineData("   ", 4)]
        public void CommandFilter_AppliesTermsToAnOpenPicker(string commandText, int expectedCount)
        {
            var model = new PickerViewModel(new[]
            {
                new PathEntry(@"C:\Work\Current", "project notes", 0),
                Entry(@"C:\Work\Archive"),
                new PathEntry(@"C:\Other", "project notes", 0),
                new PathEntry(@"C:\Unrelated", "project draft notes", 0)
            }, "unrelated");
            PathFilter filter = PathFilter.FromCommandText(commandText);

            Assert.NotNull(filter);
            model.SetFilter(filter);
            Assert.Equal(expectedCount, model.Items.Count);
        }

        [Theory]
        [InlineData("--any")]
        [InlineData("work \"project notes")]
        [InlineData("\"project notes\"work")]
        public void CommandFilter_RejectsInvalidArguments(string commandText)
        {
            Assert.Null(PathFilter.FromCommandText(commandText));
        }

        [Fact]
        public void RemoveSelectedFromView_ClampsSelectionAndScrollOffset()
        {
            var model = new PickerViewModel(new[] { Entry(@"C:\A"), Entry(@"C:\B"), Entry(@"C:\C") });
            model.Select(2);
            model.EnsureVisible(2);
            Assert.Equal(1, model.Top);
            Assert.Equal(2, model.IndexAtLine(1, 2));

            model.RemoveSelectedFromView();
            model.EnsureVisible(2);

            Assert.Equal(@"C:\B", model.SelectedPath);
            Assert.Equal(0, model.Top);
            Assert.Equal(-1, model.IndexAtLine(2, 2));
        }

        [Fact]
        public void CompareName_IsCaseInsensitive()
        {
            var entries = new List<PathEntry> { Entry(@"C:\b"), Entry(@"C:\A") };

            Assert.Equal(new[] { @"C:\A", @"C:\b" }, Sorted(entries, PickerViewModel.CompareName));
        }

        [Fact]
        public void CompareRecent_PutsNewestFirst()
        {
            var entries = new List<PathEntry> { Entry(@"C:\Users", 1000), Entry(@"C:\Windows", 3000), Entry(@"C:\Program Files", 2000) };

            Assert.Equal(
                new[] { @"C:\Windows", @"C:\Program Files", @"C:\Users" },
                Sorted(entries, PickerViewModel.CompareRecent));
        }

        [Fact]
        public void CompareRecent_PutsUnusedAfterUsed()
        {
            var entries = new List<PathEntry> { Entry(@"C:\Aaa", 0), Entry(@"C:\Zzz", 1) };

            Assert.Equal(new[] { @"C:\Zzz", @"C:\Aaa" }, Sorted(entries, PickerViewModel.CompareRecent));
        }

        [Fact]
        public void CompareRecent_BreaksTiesByName()
        {
            var entries = new List<PathEntry> { Entry(@"C:\Windows"), Entry(@"C:\Users") };

            Assert.Equal(new[] { @"C:\Users", @"C:\Windows" }, Sorted(entries, PickerViewModel.CompareRecent));
        }
    }
}
