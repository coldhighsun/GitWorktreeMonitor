using Avalonia;
using Avalonia.Styling;

namespace GitWorktreeMonitor.Desktop.Services;

/// <summary>Applies the colour theme choice to the application.</summary>
public static class ThemeService
{
    /// <summary>The Avalonia variant of a choice; the default variant follows the operating system.</summary>
    public static ThemeVariant VariantOf(ThemeChoice choice) => choice switch
    {
        ThemeChoice.Light => ThemeVariant.Light,
        ThemeChoice.Dark => ThemeVariant.Dark,
        _ => ThemeVariant.Default,
    };

    /// <summary>Switches the running application.</summary>
    public static void Apply(ThemeChoice choice)
    {
        if (Application.Current is not { } app)
            return;

        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            app.RequestedThemeVariant = VariantOf(choice);
        else
            Avalonia.Threading.Dispatcher.UIThread.Post(() => app.RequestedThemeVariant = VariantOf(choice));
    }
}
