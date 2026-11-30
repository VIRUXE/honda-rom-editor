namespace HRE.Core;

/// <summary>
/// How the cells of a fuel table become the time the injectors are open. The firmware turns a
/// cell, times its column multiplier, into an injector time of <see cref="MsPerUnit"/>
/// milliseconds per unit while every correction stands at 1 (a warm engine), and adds the dead
/// time of the injectors, a curve by battery voltage.
/// </summary>
public sealed record InjectorTime(float MsPerUnit, ParamDef DeadTime);

/// <summary>How the cells of a fuel table are shown.</summary>
public enum FuelView {
    /// <summary>What the ROM keeps.</summary>
    Stored,

    /// <summary>How long the injectors are open each time, in milliseconds.</summary>
    Time,

    /// <summary>How much of each engine cycle the injectors are open, in percent.</summary>
    Duty,
}

/// <summary>
/// The other ways of showing a fuel table: as injector time and as duty cycle. Each is the same
/// cells with another conversion, so reading, changing and drawing them work as for any table.
/// Both are worked out for a warm engine with every correction at 1 and the battery at
/// <see cref="BatteryVolts"/>.
/// </summary>
public static class FuelViews {
    /// <summary>The battery voltage the dead time is read at: a running engine charges at about this.</summary>
    public const float BatteryVolts = 14f;

    /// <summary>The duty cycle from which a cell is marked: above it the injectors are near the end of what they can deliver.</summary>
    public const float DutyLimit = 85f;

    /// <summary>
    /// Milliseconds in one engine cycle at 1 rpm, over 100: an injector opens once every two
    /// turns of the crank, so at <c>rpm</c> a cycle lasts 120000 / rpm milliseconds, and the duty
    /// cycle in percent is the injector time x rpm / 1200.
    /// </summary>
    private const float CycleOver100 = 1200f;

    /// <summary>The dead time of the injectors at <see cref="BatteryVolts"/>, in milliseconds, read from the curve between its two nearest points.</summary>
    public static float DeadTimeMs(RomImage image, ParamDef curve) {
        var count = ((ParamKind.Table)curve.Kind).Cols;
        var points = Enumerable.Range(0, count)
            .Select(i => (Volts: curve.ColAxis.Display(ParamAccess.AxisValue(image, curve.ColAxis, i)), Ms: ParamAccess.CellDisplay(image, curve, 0, i)))
            .OrderBy(p => p.Volts)
            .ToArray();
        if (BatteryVolts <= points[0].Volts) return points[0].Ms;
        for (var i = 1; i < points.Length; i++) {
            var (low, high) = (points[i - 1], points[i]);
            if (BatteryVolts > high.Volts) continue;
            return high.Volts == low.Volts ? high.Ms : low.Ms + (high.Ms - low.Ms) * (BatteryVolts - low.Volts) / (high.Volts - low.Volts);
        }
        return points[^1].Ms;
    }

    /// <summary>
    /// The table as <paramref name="view"/> shows it: the same cells, with the conversion of that
    /// view. A table without injector time has only the stored view.
    /// </summary>
    public static ParamDef Shown(RomImage image, ParamDef def, FuelView view) {
        if (view == FuelView.Stored || def.InjectorTime is not { } injector) return def;
        var time = def with {
            Unit = "ms",
            Scale = injector.MsPerUnit,
            Bias = DeadTimeMs(image, injector.DeadTime),
            Conversion = Conversion.Linear,
            Decimals = null,
        };
        if (view == FuelView.Time) return time;
        var rows = ((ParamKind.Table)def.Kind).Rows;
        var rpm = ParamAccess.AxisValues(image, def.RowAxis, rows);
        return time with { Unit = "%", Decimals = 1, RowFactors = [.. rpm.Select(r => r / CycleOver100)] };
    }

    /// <summary>Whether a cell shown in the duty-cycle view is over <see cref="DutyLimit"/>.</summary>
    public static bool OverLimit(float duty) => duty > DutyLimit;
}
