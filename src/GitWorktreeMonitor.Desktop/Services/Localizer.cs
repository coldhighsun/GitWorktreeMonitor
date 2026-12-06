using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using GitWorktreeMonitor.Contracts;

namespace GitWorktreeMonitor.Desktop.Services;

/// <summary>The three UI languages.</summary>
public static class Languages
{
    /// <summary>Simplified Chinese.</summary>
    public const string Simplified = "zh";

    /// <summary>Traditional Chinese.</summary>
    public const string Traditional = "zhHant";

    /// <summary>English.</summary>
    public const string English = "en";

    /// <summary>All language codes.</summary>
    public static IReadOnlyList<string> All { get; } = [Simplified, Traditional, English];

    /// <summary>The language that matches a culture; English unless it is Chinese.</summary>
    public static string For(CultureInfo culture)
    {
        var name = culture.Name;
        if (!culture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase))
            return English;

        var traditional = name.Contains("Hant", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("-TW", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("-HK", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("-MO", StringComparison.OrdinalIgnoreCase);
        return traditional ? Traditional : Simplified;
    }
}

/// <summary>Turns message keys and <see cref="UiText"/> into sentences of the current language.</summary>
public sealed partial class Localizer : INotifyPropertyChanged
{
    private static readonly Dictionary<string, string> Locales = new()
    {
        [Languages.Simplified] = "zh-CN",
        [Languages.Traditional] = "zh-TW",
        [Languages.English] = "en-US",
    };

    private readonly Dictionary<string, IReadOnlyDictionary<string, string>> _messages = [];
    private string _language = Languages.English;

    /// <summary>The shared instance used by markup and view models.</summary>
    public static Localizer Instance { get; } = new();

    /// <summary>Creates a localizer that loads the embedded dictionaries.</summary>
    public Localizer()
    {
        foreach (var language in Languages.All)
            _messages[language] = Load(language);
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised after the language changed.</summary>
    public event Action? LanguageChanged;

    /// <summary>The current language code.</summary>
    public string Language
    {
        get => _language;
        set
        {
            if (!Locales.ContainsKey(value) || value == _language)
                return;

            _language = value;
            Culture = CultureInfo.GetCultureInfo(Locales[value]);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
            LanguageChanged?.Invoke();
        }
    }

    /// <summary>The culture used to format dates and times.</summary>
    public CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en-US");

    /// <summary>All keys of a language; used by tests.</summary>
    public IReadOnlyCollection<string> Keys(string language) => _messages[language].Keys.ToArray();

    /// <summary>The unformatted message of a key in a language; used by tests.</summary>
    internal string Raw(string language, string key) => _messages[language][key];

    /// <summary>Whether the language has a message for the key.</summary>
    public bool Has(string key) => _messages[_language].ContainsKey(key);

    /// <summary>The message of a key; an unknown key is shown as is, so a missing translation stays visible.</summary>
    public string T(string key, IReadOnlyDictionary<string, string>? args = null)
    {
        if (!_messages[_language].TryGetValue(key, out var message))
            return key;

        if (args is not null && args.GetValueOrDefault("cause") is not { Length: > 0 } && _messages[_language].TryGetValue(key + ".noCause", out var plain))
            return plain;

        return Substitute(message, args);
    }

    /// <summary>The message of a key with named values.</summary>
    public string T(string key, params (string Name, object? Value)[] args) =>
        T(key, args.Length == 0
            ? null
            : args.ToDictionary(a => a.Name, a => Convert.ToString(a.Value, CultureInfo.InvariantCulture) ?? ""));

    /// <summary>The sentence of a message that came from the monitor.</summary>
    public string Format(UiText? text)
    {
        if (text is null)
            return "";

        if (text.Code == TextCodes.Raw)
            return text.Args?.GetValueOrDefault("text") ?? "";

        var args = text.Args is null ? new Dictionary<string, string>() : new Dictionary<string, string>(text.Args);
        if (text.Items is not null)
            args["items"] = string.Join(T("list.separator"), text.Items);

        if (text.Cause is not null)
            args["cause"] = Format(text.Cause);

        return T(text.Code, args);
    }

    private static string Substitute(string message, IReadOnlyDictionary<string, string>? args) =>
        Placeholder().Replace(message, match =>
        {
            string Value(string name) => args?.GetValueOrDefault(name) ?? "";

            if (match.Groups["plural"].Success)
            {
                var count = Value(match.Groups["pluralName"].Value);
                var word = match.Groups["word"].Value;
                return $"{count} {(count == "1" ? word : word + "s")}";
            }

            if (match.Groups["fallbackName"].Success)
            {
                var value = Value(match.Groups["fallbackName"].Value);
                return value.Length > 0 ? value : match.Groups["fallback"].Value;
            }

            return Value(match.Groups["name"].Value);
        });

    [GeneratedRegex(@"\{(?:(?<plural>plural):(?<pluralName>\w+):(?<word>[^}]+)|(?<fallbackName>\w+)\|(?<fallback>[^}]*)|(?<name>\w+))\}")]
    private static partial Regex Placeholder();

    private static Dictionary<string, string> Load(string language)
    {
        using var stream = typeof(Localizer).Assembly.GetManifestResourceStream($"i18n.{language}.json")
            ?? throw new InvalidOperationException($"Missing dictionary {language}");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
    }
}
