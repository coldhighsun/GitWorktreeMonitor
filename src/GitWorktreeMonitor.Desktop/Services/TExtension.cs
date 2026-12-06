using System.ComponentModel;
using Avalonia.Data;
using Avalonia.Markup.Xaml;

namespace GitWorktreeMonitor.Desktop.Services;

/// <summary>A message that follows the current language.</summary>
public sealed class LocalizedText : INotifyPropertyChanged
{
    private static readonly Dictionary<string, LocalizedText> Cache = [];
    private readonly string _key;

    private LocalizedText(string key)
    {
        _key = key;
        // Controls may only change on the UI thread, wherever the language was switched
        Localizer.Instance.LanguageChanged += () =>
        {
            void Raise() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
                Raise();
            else
                Avalonia.Threading.Dispatcher.UIThread.Post(Raise);
        };
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The translated text.</summary>
    public string Value => Localizer.Instance.T(_key);

    /// <summary>The shared text of a key.</summary>
    public static LocalizedText For(string key)
    {
        if (!Cache.TryGetValue(key, out var text))
            Cache[key] = text = new LocalizedText(key);
        return text;
    }
}

/// <summary>XAML: <c>{svc:T ui.add}</c> binds a property to a translated message.</summary>
public sealed class TExtension(string key) : MarkupExtension
{
    /// <inheritdoc />
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding(nameof(LocalizedText.Value)) { Source = LocalizedText.For(key), Mode = BindingMode.OneWay };
}
