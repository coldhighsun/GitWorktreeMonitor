using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace GitWorktreeMonitor.Desktop.Services;

/// <summary>Draws the icons of the program, so no binary file has to ship with it.</summary>
public static class AppIcon
{
    private static readonly IBrush Accent = new SolidColorBrush(Color.Parse("#4F46E5"));
    private static readonly IBrush Alert = new SolidColorBrush(Color.Parse("#EF4444"));

    private static WindowIcon? _shared;

    /// <summary>
    /// The shared normal icon of the program, drawn once and used by every window.
    /// </summary>
    public static WindowIcon Shared => _shared ??= Create(false);

    /// <summary>The icon of the program; with a red dot when <paramref name="alert"/> is set.</summary>
    public static WindowIcon Create(bool alert, int size = 64)
    {
        var bitmap = new RenderTargetBitmap(new PixelSize(size, size));
        using (var context = bitmap.CreateDrawingContext(clear: true))
        {
            var unit = size / 24.0;
            context.DrawRectangle(Accent, null, new RoundedRect(new Rect(0, 0, size, size), size * 0.22));
            var pen = new Pen(Brushes.White, 2 * unit, lineCap: PenLineCap.Round);

            // A branch: a trunk with a side line that leaves it and ends in a ring
            context.DrawLine(pen, new Point(8 * unit, 5 * unit), new Point(8 * unit, 19 * unit));
            context.DrawEllipse(null, pen, new Point(16 * unit, 8 * unit), 2.4 * unit, 2.4 * unit);
            context.DrawGeometry(null, pen, Geometry.Parse($"M {16 * unit} {10.4 * unit} C {16 * unit} {15 * unit} {8 * unit} {13 * unit} {8 * unit} {17 * unit}"));
            if (alert)
            {
                var ring = new Pen(Brushes.White, 1.5 * unit);
                context.DrawEllipse(Alert, ring, new Point(size * 0.78, size * 0.22), size * 0.18, size * 0.18);
            }
        }

        return new WindowIcon(bitmap);
    }
}
