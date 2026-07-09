using System.Windows;
using System.Windows.Media;
using DiceWidget.Models;

namespace DiceWidget.Services;

/// Everything about how a die's body is painted, layered on top of the
/// per-DieType outline shape from DieShapeService. Shape says "this is a
/// d20"; style says "this d20 looks like a galaxy". Just the one theme for
/// now (Galaxy) - more can be added later by extending the switches below,
/// same pattern the box's HexPoints/leaf math followed.
public static class DieStyleService
{
    public static string DisplayName(DieStyle style) => style switch
    {
        DieStyle.Galaxy => "Galaxy",
        _ => style.ToString()
    };

    public static Brush GetFill(DieStyle style) => style switch
    {
        DieStyle.Galaxy => GalaxyFill(),
        _ => GalaxyFill()
    };

    public static Brush GetOutlineStroke(DieStyle style, DieType dieType) => style switch
    {
        DieStyle.Galaxy => new SolidColorBrush(Color.FromRgb(0xC9, 0xA2, 0x27)),
        _ => new SolidColorBrush(Color.FromRgb(0xC9, 0xA2, 0x27))
    };

    public static Brush GetTextForeground(DieStyle style) => style switch
    {
        DieStyle.Galaxy => new SolidColorBrush(Color.FromRgb(0xF5, 0xD0, 0x61)),
        _ => new SolidColorBrush(Color.FromRgb(0xF5, 0xD0, 0x61))
    };

    /// Whether this style plays the "number glows after it lands" flourish
    /// (DieWindow.PlayLandingGlow, fired from EnterSettling). Galaxy does;
    /// a future plain/matte theme might not want it, so this stays a
    /// per-style switch instead of being unconditional for every die.
    public static bool HasLandingGlow(DieStyle style) => style switch
    {
        DieStyle.Galaxy => true,
        _ => false
    };

    public static Color GetGlowColor(DieStyle style) => style switch
    {
        DieStyle.Galaxy => Color.FromRgb(0xF5, 0xD0, 0x61),
        _ => Colors.White
    };

    /// Cloudy/nebula amethyst look: an off-center pale-lavender highlight
    /// (like light catching a crystal facet) fading through mid-purple to a
    /// deep shadowed edge - approximates the reference photos' translucent,
    /// internally-lit look using a single radial gradient (no real
    /// translucency/refraction, this sandbox can only ship flat vector fills).
    private static RadialGradientBrush GalaxyFill()
    {
        var brush = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.35, 0.32),
            RadiusX = 0.9,
            RadiusY = 0.9
        };
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0xED, 0xE3, 0xF5), 0.0));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0xB9, 0x8C, 0xDB), 0.18));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x6B, 0x3F, 0xA0), 0.48));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x3B, 0x1F, 0x5C), 0.8));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x1D, 0x0F, 0x30), 1.0));
        return brush;
    }
}
