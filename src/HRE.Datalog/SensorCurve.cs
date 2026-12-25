using System.Globalization;

namespace HRE.Datalog;

/// <summary>One row of the table a maker gives for a wideband controller's output.</summary>
public readonly record struct CurvePoint(double Volts, double Lambda);

/// <summary>Voltages, both ends included, at which a controller does not say a mixture, and what it says instead, in words for the user.</summary>
public sealed record UnmeasuredSpan(double From, double To, string Why);

/// <summary>
/// What the voltage of an oxygen sensor's output means in lambda: a straight line from each point
/// to the next. At the first and the last point and beyond them the sensor is at its end stop,
/// unplugged or on a fault, and what it gives is no reading; nor is it in the spans of
/// <see cref="NotMeasuring"/>. This is what <see cref="FrameReader.Sensor"/> takes.
/// </summary>
public sealed class SensorCurve {
    /// <summary>
    /// Volts for one count of the byte every protocol sends: full scale is taken as 5 V. The
    /// counts seen at 0.1, 0.45 and 0.9 V fit it.
    /// </summary>
    private const double VoltsPerCount = 5.0 / 255;

    /// <summary>
    /// A curve that stays this near to lambda 1 over more than this share of its voltages is that
    /// of a narrowband sensor. A wideband whose output is a straight line from 0.7 to 1.3 is as
    /// near over a fifteenth of them.
    /// </summary>
    private const double StepNear = 0.02, StepShare = 0.2;

    private readonly CurvePoint[] points;
    private readonly UnmeasuredSpan[] notMeasuring = [];

    /// <summary>The curve through <paramref name="points"/>, which <see cref="ProblemOf"/> has nothing against.</summary>
    public SensorCurve(string name, IReadOnlyList<CurvePoint> points) {
        if (ProblemOf(points) is { } problem) throw new ArgumentException(problem, nameof(points));
        Name = name;
        this.points = [.. points];
    }

    public string Name { get; }

    public IReadOnlyList<CurvePoint> Points => points;

    /// <summary>What is added to every reading, in lambda, for a controller that is known to be off by so much.</summary>
    public double Offset {
        get;
        init => field = double.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "the offset is a number");
    }

    /// <summary>Where the output says something else than a mixture, as while the sensor warms up. The ends of the curve need not be named here.</summary>
    public IReadOnlyList<UnmeasuredSpan> NotMeasuring {
        get => notMeasuring;
        init => notMeasuring = value.All(s => s.From <= s.To) ? [.. value] : throw new ArgumentException("a span goes from a voltage to one that is not lower", nameof(value));
    }

    /// <summary>
    /// What the user should know of this curve, or null. One that is flat around lambda 1 is that
    /// of a narrowband sensor: most of its voltages are one side of 1 or the other and no more.
    /// </summary>
    public string? Warning => IsStep() ? "lambda hardly changes with the voltage around 1: such a sensor says rich or lean, and not how rich or lean" : null;

    /// <summary>Why these points make no curve, in words for the user; null when they do.</summary>
    public static string? ProblemOf(IReadOnlyList<CurvePoint> points) {
        if (points.Count < 2) return "a curve needs at least two points";
        for (var n = 0; n < points.Count; n++) {
            var (volts, lambda) = points[n];
            if (!double.IsFinite(volts) || !double.IsFinite(lambda)) return $"point {n + 1} has a value that is not a number";
            if (lambda <= 0) return string.Create(CultureInfo.InvariantCulture, $"lambda at {volts} V is {lambda}, and has to be above zero");
            if (n > 0 && volts <= points[n - 1].Volts) return string.Create(CultureInfo.InvariantCulture, $"the voltages have to rise from point to point, and {volts} V comes after {points[n - 1].Volts} V");
        }
        return null;
    }

    /// <summary>Lambda at this voltage, the offset added and nothing rounded; null where the sensor does not measure, and for a voltage that is not a number.</summary>
    public double? At(double volts) {
        // Not a number is neither above the one nor below the other.
        if (!(volts > points[0].Volts && volts < points[^1].Volts)) return null;
        if (notMeasuring.Any(s => volts >= s.From && volts <= s.To)) return null;
        var n = 1;
        while (volts > points[n].Volts) n++;
        var (from, to) = (points[n - 1], points[n]);
        return from.Lambda + (to.Lambda - from.Lambda) * (volts - from.Volts) / (to.Volts - from.Volts) + Offset;
    }

    /// <summary>
    /// Lambda of the value "o2" of a frame, one byte; null where the sensor does not measure. What
    /// an offset makes zero or less of is for the reader to refuse.
    /// </summary>
    public double? OfCount(int count) {
        // The byte is cut off and not rounded: the voltage is from this one to just below that of
        // the next count, and a sensor that stands still at its last point may be anywhere in there.
        var (low, next) = (count * VoltsPerCount, (count + 1) * VoltsPerCount);
        return points[^1].Volts < next || notMeasuring.Any(s => s.From >= low && s.From < next) ? null : At(low);
    }

    private bool IsStep() {
        var near = 0.0;
        for (var n = 1; n < points.Length; n++) near += (points[n].Volts - points[n - 1].Volts) * ShareNearOne(points[n - 1].Lambda, points[n].Lambda);
        return near > StepShare * (points[^1].Volts - points[0].Volts);
    }

    /// <summary>How much of the way from one lambda to another is near 1.</summary>
    private static double ShareNearOne(double from, double to) {
        var (low, high) = (Math.Min(from, to), Math.Max(from, to));
        if (low == high) return Math.Abs(low - 1) <= StepNear ? 1 : 0;
        return Math.Max(0, Math.Min(high, 1 + StepNear) - Math.Max(low, 1 - StepNear)) / (high - low);
    }
}
