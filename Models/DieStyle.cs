namespace DiceWidget.Models;

/// A cosmetic reskin applied to a single die, independent of its DieType
/// (shape) and independent of every other die on the desktop - each
/// DieWindow tracks its own style and can be changed via its right-click menu.
/// Galaxy is the first real theme (cloudy/nebula amethyst look, light-gold
/// numerals, glow on landing) - more can be added later following the same
/// pattern in DieStyleService.
public enum DieStyle
{
    Galaxy
}
