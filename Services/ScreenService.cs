using System;
using System.Windows;

namespace DiceWidget.Services;

/// Helper for translating between WPF's device-independent coordinate space
/// (the units Window.Left/Top/Width/Height are expressed in) and the raw
/// pixel monitor geometry that System.Windows.Forms.Screen reports.
public static class ScreenService
{
    /// Working area (in WPF device-independent units) of whichever monitor
    /// contains the given point (also in device-independent units). Used at
    /// the moment a die is released/flicked, so the bounce physics that
    /// follows is bounded to that specific monitor.
    public static Rect GetWorkAreaForPoint(Point pointInDips, double dpiScaleX, double dpiScaleY)
    {
        var pixelPoint = new System.Drawing.Point(
            (int)Math.Round(pointInDips.X * dpiScaleX),
            (int)Math.Round(pointInDips.Y * dpiScaleY));

        var screen = System.Windows.Forms.Screen.FromPoint(pixelPoint);
        return ToDipRect(screen.WorkingArea, dpiScaleX, dpiScaleY);
    }

    /// Working area of the primary monitor. Used only once, at first launch,
    /// before there's any mouse position to check against.
    public static Rect GetPrimaryWorkArea(double dpiScaleX, double dpiScaleY)
    {
        var screen = System.Windows.Forms.Screen.PrimaryScreen
                     ?? throw new InvalidOperationException("No primary screen detected.");
        return ToDipRect(screen.WorkingArea, dpiScaleX, dpiScaleY);
    }

    private static Rect ToDipRect(System.Drawing.Rectangle workAreaPixels, double dpiScaleX, double dpiScaleY)
    {
        return new Rect(
            workAreaPixels.Left / dpiScaleX,
            workAreaPixels.Top / dpiScaleY,
            workAreaPixels.Width / dpiScaleX,
            workAreaPixels.Height / dpiScaleY);
    }
}
