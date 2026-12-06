using System.Collections;
using System.Globalization;
using System.Linq;
using System.Resources;
using Xunit;
using ZoppaPaths.Localization;

namespace ZoppaPaths.Tests
{
    public sealed class ResourcesTests
    {
        private static readonly ResourceManager Manager =
            new ResourceManager("ZoppaPaths.Localization.Resources", typeof(Resources).Assembly);

        [Theory]
        [InlineData("en-US", "Usage:")]
        [InlineData("ja-JP", "使い方:")]
        [InlineData("fr-FR", "Usage:")]
        public void HelpUsage_UsesTheUiCultureOrEnglishFallback(string culture, string expected)
        {
            Assert.StartsWith(expected, Manager.GetString(nameof(Resources.HelpUsage), CultureInfo.GetCultureInfo(culture)));
        }

        [Fact]
        public void JapaneseResources_ContainAllEnglishKeys()
        {
            var english = Manager.GetResourceSet(CultureInfo.InvariantCulture, true, false);
            var japanese = Manager.GetResourceSet(CultureInfo.GetCultureInfo("ja"), true, false);

            Assert.NotNull(japanese);
            Assert.Equal(Keys(english), Keys(japanese));
        }

        private static string[] Keys(ResourceSet set)
        {
            return set.Cast<DictionaryEntry>().Select(entry => (string)entry.Key).OrderBy(key => key).ToArray();
        }
    }
}
