using HRE.Core;

namespace HRE.Datalog;

/// <summary>
/// The fuel tables of a ROM: one for each cam, or only the first where there is one for all, and
/// a second set of them in the ROMs that have two.
/// </summary>
public sealed record FuelTables(ParamDef Low, ParamDef? High = null, ParamDef? SecondLow = null, ParamDef? SecondHigh = null) {
    /// <summary>The names every definition pack and the shipped base give them.</summary>
    public const string LowName = "Fuel Map (Low Cam)";

    public const string HighName = "Fuel Map (High Cam)";
    public const string SecondLowName = "Fuel Map 2 (Low Cam)";
    public const string SecondHighName = "Fuel Map 2 (High Cam)";

    /// <summary>The fuel tables among the parameters of a ROM; null when there is no low-cam one.</summary>
    public static FuelTables? Of(IEnumerable<ParamDef> defs) {
        var all = defs.Where(d => d.Kind is ParamKind.Table).ToList();
        ParamDef? Named(string name) => all.FirstOrDefault(d => d.Name == name);
        return Named(LowName) is { } low ? new FuelTables(low, Named(HighName), Named(SecondLowName), Named(SecondHighName)) : null;
    }

    /// <summary>The tables there are, the low-cam one first.</summary>
    public IReadOnlyList<ParamDef> All => [.. new[] { Low, High, SecondLow, SecondHigh }.OfType<ParamDef>()];
}
