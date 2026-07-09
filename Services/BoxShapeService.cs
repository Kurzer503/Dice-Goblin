using System;
using System.Collections.Generic;
using System.Windows;

namespace DiceWidget.Services;

/// Geometry for the Dice Box's hexagonal wood-tray face and its carved
/// vine-and-leaf inlay border. This math is ported directly from an
/// HTML/SVG mockup that was rendered in an actual browser and visually
/// checked before this WPF version was written, rather than hand-guessed
/// blind - same hexagon formula, same leaf-fan formula, same coordinates.
public static class BoxShapeService
{
    /// Six points of an elongated ("pointy-top") hexagon: top point, upper-
    /// right, lower-right, bottom point, lower-left, upper-left.
    public static Point[] HexPoints(double cx, double cy, double rx, double ry)
    {
        return new[]
        {
            new Point(cx, cy - ry),
            new Point(cx + rx, cy - ry * 0.5),
            new Point(cx + rx, cy + ry * 0.5),
            new Point(cx, cy + ry),
            new Point(cx - rx, cy + ry * 0.5),
            new Point(cx - rx, cy - ry * 0.5),
        };
    }

    /// The carved border ring - also used as the anchor points for the leaf
    /// clusters below, so the border outline and the leaves always agree on
    /// the same ring. Pushed out close to the inner hex's own edge (95, 104)
    /// rather than sitting well inside it - both to match the reference
    /// photos more closely (the tray border runs close to the rim) and to
    /// leave enough clear width in the center for the "DICE GOBLIN" name
    /// text without it overlapping the border itself.
    public static Point[] VineBorderPoints(double cx, double cy) => HexPoints(cx, cy, 92, 100);

    /// Three small leaves fanned out at each of the six border vertices (18
    /// leaves total). Each leaf is returned as its center point plus a
    /// rotation angle, ready to size/rotate an Ellipse around in code-behind.
    public static List<(Point Center, double AngleDegrees)> LeafClusters(double cx, double cy)
    {
        var leaves = new List<(Point, double)>();

        foreach (var v in VineBorderPoints(cx, cy))
        {
            double dx = v.X - cx, dy = v.Y - cy;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            double nx = dx / dist, ny = dy / dist;

            for (int k = -1; k <= 1; k++)
            {
                double off = k * 0.4;
                double ca = Math.Cos(off), sa = Math.Sin(off);
                double rx = nx * ca - ny * sa;
                double ry = nx * sa + ny * ca;

                double lx = v.X - rx * 20, ly = v.Y - ry * 20;
                double mx = (v.X + lx) / 2.0, my = (v.Y + ly) / 2.0;
                double angleDeg = Math.Atan2(ry, rx) * 180.0 / Math.PI;

                leaves.Add((new Point(mx, my), angleDeg));
            }
        }

        return leaves;
    }

    /// Total outline length of a closed polygon (sum of every edge,
    /// including the implicit closing edge back to the first point) - used
    /// to size the StrokeDashArray/Offset for the "trace the border in"
    /// startup animation.
    public static double PolygonPerimeter(IReadOnlyList<Point> points)
    {
        double total = 0;
        for (int i = 0; i < points.Count; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Count];
            double dx = b.X - a.X, dy = b.Y - a.Y;
            total += Math.Sqrt(dx * dx + dy * dy);
        }
        return total;
    }
}
