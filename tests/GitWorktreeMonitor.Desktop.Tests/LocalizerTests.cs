using System.Globalization;
using System.Text.RegularExpressions;
using GitWorktreeMonitor.Contracts;
using GitWorktreeMonitor.Desktop.Services;

namespace GitWorktreeMonitor.Desktop.Tests;

public sealed partial class LocalizerTests
{
    [GeneratedRegex(@"\{(?:plural:)?(\w+)")]
    private static partial Regex Names();

    [Fact]
    public void AllLanguages_HaveTheSameKeys()
    {
        var l = new Localizer();
        var english = l.Keys(Languages.English).Order().ToList();
        Assert.Equal(english, l.Keys(Languages.Simplified).Order());
        Assert.Equal(english, l.Keys(Languages.Traditional).Order());
    }

    [Fact]
    public void EveryTextCode_IsTranslatedInEveryLanguage()
    {
        var codes = typeof(TextCodes).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!)
            .Where(c => c != TextCodes.Raw);
        foreach (var language in Languages.All)
        {
            var l = new Localizer { Language = language };
            foreach (var code in codes)
                Assert.True(l.Has(code), $"{language}: {code}");
        }
    }

    [Fact]
    public void Placeholders_MatchAcrossLanguages()
    {
        var l = new Localizer();
        foreach (var key in l.Keys(Languages.English))
        {
            var sets = Languages.All
                .Select(language => Names().Matches(l.Raw(language, key)).Select(m => m.Groups[1].Value).ToHashSet())
                .ToList();
            Assert.True(sets.All(set => set.SetEquals(sets[0])), key);
        }
    }

    [Fact]
    public void Format_FillsValuesPluralsAndFallbacks()
    {
        var l = new Localizer { Language = Languages.English };
        Assert.Equal("1 file, e.g. a.txt", l.T("activity.bulk", ("count", 1), ("items", "a.txt")));
        Assert.Equal("3 files, e.g. a.txt", l.T("activity.bulk", ("count", 3), ("items", "a.txt")));
        Assert.Equal("detached HEAD → main", l.T("activity.branchSwitched", ("to", "main")));
        Assert.Equal("Could not start git.", l.Format(UiText.Of(TextCodes.GitStartFailed)));
        Assert.Equal("Could not start git: boom", l.Format(new UiText(TextCodes.GitStartFailed, null, null, UiText.Raw("boom"))));
        Assert.Equal("raw text", l.Format(UiText.Raw("raw text")));
        Assert.Equal("ui.nonexistent", l.T("ui.nonexistent"));
    }

    [Fact]
    public void Items_AreJoinedWithTheSeparatorOfTheLanguage()
    {
        var text = new UiText(TextCodes.AlertOverlap, new Dictionary<string, string> { ["path"] = "a.cs" }, ["x", "y"]);
        Assert.Contains("x, y", new Localizer { Language = Languages.English }.Format(text));
        Assert.Contains("x、y", new Localizer { Language = Languages.Simplified }.Format(text));
    }

    [Theory]
    [InlineData("zh-CN", Languages.Simplified)]
    [InlineData("zh-SG", Languages.Simplified)]
    [InlineData("zh-TW", Languages.Traditional)]
    [InlineData("zh-HK", Languages.Traditional)]
    [InlineData("zh-Hant", Languages.Traditional)]
    [InlineData("en-US", Languages.English)]
    [InlineData("de-DE", Languages.English)]
    public void Languages_FollowTheCulture(string culture, string expected) =>
        Assert.Equal(expected, Languages.For(CultureInfo.GetCultureInfo(culture)));
}
