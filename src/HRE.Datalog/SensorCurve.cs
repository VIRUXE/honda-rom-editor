using System.Globalization;

namespace HRE.Datalog;

/// <summary>One row of the table a maker gives for a wideband controller's output.</summary>
public readonly record struct CurvePoint(double Volts, double Lambda);

/// <summary>
/// What the voltage of an oxygen sensor's output means in lambda: a straight line from each point
/// to the next, and beyond the first and the last the lambda of that point. <see cref="OfCount"/>
/// is what <see cref="FrameReader.Lambda"/> takes. No sensor's curve is in the program: it comes
/// from the user, who knows what is wired to the ECU's oxygen sensor input.
/// </summary>
public sealed class SensorCurve {
    /// <summary>
    /// Volts for one count of the byte every protocol sends: full scale is taken as 5 V. The
    /// counts seen at 0.1, 0.45 and 0.9 V fit it.
    /// </summary>
    private const double VoltsPerCount = 5.0 / 255;

    /// <summary>
    /// A stretch of this many volts, on which lambda stays this near to 1 and changes by less than
    /// this much for a volt, is the step of a narrowband sensor. A wideband that spread so little
    /// lambda over its 5 V would show a quarter of one in all.
    /// </summary>
    private const double StepVolts = 0.1, StepNear = 0.02, StepSlope = 0.05;

    private readonly CurvePoint[] points;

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

    /// <summary>Lambda at this voltage, the offset added. Nothing is rounded.</summary>
    public double At(double volts) {
        if (volts <= points[0].Volts) return points[0].Lambda + Offset;
        for (var n = 1; n < points.Length; n++) {
            var (from, to) = (points[n - 1], points[n]);
            if (volts <= to.Volts) return from.Lambda + (to.Lambda - from.Lambda) * (volts - from.Volts) / (to.Volts - from.Volts) + Offset;
        }
        return points[^1].Lambda + Offset;
    }

    /// <summary>Lambda of the value "o2" of a frame, one byte. What an offset makes zero or less of is for the reader to refuse.</summary>
    public double? OfCount(int count) => At(count * VoltsPerCount);

    private bool IsStep() {
        for (var from = 0; from < points.Length; from++) {
            for (var to = from + 1; to < points.Length && NearOne(points[from]) && NearOne(points[to]); to++) {
                var volts = points[to].Volts - points[from].Volts;
                if (volts >= StepVolts && Math.Abs(points[to].Lambda - points[from].Lambda) <= StepSlope * volts) return true;
            }
        }
        return false;
    }

    private static bool NearOne(CurvePoint point) => Math.Abs(point.Lambda - 1) <= StepNear;
}
