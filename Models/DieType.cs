namespace DiceWidget.Models;

/// The numeric value doubles as the face count, so casting a DieType to int
/// gives you the number of sides directly (e.g. (int)DieType.D20 == 20).
public enum DieType
{
    D4 = 4,
    D6 = 6,
    D8 = 8,
    D10 = 10,
    D12 = 12,
    D20 = 20,

    // v1 simplification: shown as a single numeral 1-100 rather than a real
    // two-die percentile readout (tens die + ones die). Fine for "what did
    // I roll" purposes, just not a faithful physical d100 rendering.
    D100 = 100
}
