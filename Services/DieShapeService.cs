using System;
using System.Windows;
using System.Windows.Media;
using DiceWidget.Models;

namespace DiceWidget.Services;

/// Produces a flat 2D outline silhouette for each die type, loosely matching
/// common tabletop-dice icon conventions (triangle for d4, diamond for d8,
/// pentagon for d12, etc.) rather than literal 3D polyhedron geometry - this
/// is still the "2D die, not a true 3D model" approach, just with a distinct
/// shape per type instead of one shared square. Placeholder shapes, meant to
/// be revisited once we start designing an actual visual style.
public static class DieShapeService
{
    public static PointCollection GetOutline(DieType type, double size)
    {
        double c = size / 2.0;
        double r = size / 2.0 - 3; // leave a little room for the stroke

        return type switch
        {
            DieType.D4 => RegularPolygon(3, c, c, r),                        // triangle, point up
            DieType.D6 => RegularPolygon(4, c, c, r, startAngleDeg: -45),    // axis-aligned square
            DieType.D8 => RegularPolygon(4, c, c, r, startAngleDeg: -90),    // diamond (rotated square)
            DieType.D10 => Kite(size),
            DieType.D12 => RegularPolygon(5, c, c, r),                       // pentagon
            DieType.D20 => RegularPolygon(6, c, c, r),                       // hexagon
            DieType.D100 => Kite(size),                                     // shares d10's silhouette (percentile pair)
            _ => RegularPolygon(4, c, c, r, startAngleDeg: -45)
        };
    }

    /// Each die type gets its own accent color (used for the outline stroke),
    /// so at a glance you can tell which die is active without reading the
    /// context menu - not a full re-themeable system like the clock widget's
    /// (yet), just a fixed per-type palette.
    public static Brush GetAccentBrush(DieType type) => new SolidColorBrush(GetAccentColor(type));

    private static Color GetAccentColor(DieType type) => type switch
    {
        DieType.D4 => Color.FromRgb(0xC0, 0x39, 0x2B),   // deep red
        DieType.D6 => Color.FromRgb(0x2C, 0x3E, 0x50),   // charcoal navy (default)
        DieType.D8 => Color.FromRgb(0x29, 0x80, 0xB9),   // blue
        DieType.D10 => Color.FromRgb(0x8E, 0x44, 0xAD),  // purple
        DieType.D12 => Color.FromRgb(0x27, 0xAE, 0x60),  // green
        DieType.D20 => Color.FromRgb(0xB8, 0x86, 0x0B),  // amber/goldenrod
        DieType.D100 => Color.FromRgb(0x8E, 0x44, 0xAD), // matches d10 - same percentile pair
        _ => Color.FromRgb(0x2C, 0x3E, 0x50)
    };

    private static PointCollection RegularPolygon(int sides, double centerX, double centerY, double radius, double startAngleDeg = -90)
    {
        var points = new PointCollection();
        double step = 360.0 / sides;
        for (int i = 0; i < sides; i++)
        {
            double angle = (startAngleDeg + step * i) * Math.PI / 180.0;
            points.Add(new Point(
                centerX + radius * Math.Cos(angle),
                centerY + radius * Math.Sin(angle)));
        }
        return points;
    }

    private static PointCollection Kite(double size)
    {
        const double pad = 3;
        return new PointCollection
        {
            new Point(size / 2.0, pad),           // top point
            new Point(size - pad, size * 0.38),   // right
            new Point(size / 2.0, size - pad),    // bottom point
            new Point(pad, size * 0.38)            // left
        };
    }
}
