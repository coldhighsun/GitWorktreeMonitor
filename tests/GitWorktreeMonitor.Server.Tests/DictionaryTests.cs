using System.Reflection;
using System.Text.RegularExpressions;
using GitWorktreeMonitor.Contracts;
using Microsoft.Extensions.FileProviders;

namespace GitWorktreeMonitor.Server.Tests;

/// <summary>Guards the dictionaries of the web page, which has no test runner of its own.</summary>
public class DictionaryTests
{
    private static List<string> Keys(string language)
    {
        var file = new ManifestEmbeddedFileProvider(typeof(Program).Assembly, "wwwroot").GetFileInfo("i18n.js");
        Assert.True(file.Exists, "wwwroot/i18n.js is not embedded");
        using var reader = new StreamReader(file.CreateReadStream());
        var block = Regex.Match(reader.ReadToEnd(), $"// <{language}>(.*?)// </{language}>", RegexOptions.Singleline);
        Assert.True(block.Success, $"No {language} block");
        return Regex.Matches(block.Groups[1].Value, @"^\s*'([^']+)':", RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    [Fact]
    public void AllLanguagesHaveTheSameKeys()
    {
        var zh = Keys("zh");

        Assert.NotEmpty(zh);
        Assert.Equal(zh.Distinct(), zh);
        Assert.Equal(zh, Keys("zhHant"));
        Assert.Equal(zh, Keys("en"));
    }

    [Fact]
    public void EveryTextCodeIsTranslated()
    {
        var codes = typeof(TextCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(f => (string)f.GetRawConstantValue()!)
            .Where(code => code != TextCodes.Raw)
            .ToList();

        foreach (var language in new[] { "zh", "zhHant", "en" })
            Assert.Empty(codes.Except(Keys(language)));
    }
}
