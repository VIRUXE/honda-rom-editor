using System.Globalization;

namespace HRE.Datalog;

/// <summary>A sensor of such a file: its curve, or why it has none, in words for the user.</summary>
public sealed record SensorEntry(string Name, SensorCurve? Curve, string? Problem);

/// <summary>
/// Reads the sensors of a <c>wideband.ini</c>, the file CROME keeps its wideband sensors in: a
/// section for each, with <c>voltN</c> and <c>lambdaN</c> for each point. The user points at
/// theirs; none comes with this program.
/// </summary>
public static class SensorIni {
    private const string Volt = "volt", Lambda = "lambda";

    /// <summary>
    /// The sensors in the order of the file. One that makes no curve is there with the reason.
    /// What is no point of a sensor is passed over, and so is all that comes before the first section.
    /// </summary>
    public static IReadOnlyList<SensorEntry> Read(string text) {
        var sensors = new List<SensorEntry>();
        string? name = null;
        var lines = new List<(string Key, string Value)>();
        foreach (var raw in text.Split('\n')) {
            var line = raw.Trim();
            if (line.StartsWith('[') && line.EndsWith(']')) {
                if (name is not null) sensors.Add(Sensor(name, lines));
                name = line[1..^1].Trim();
                lines.Clear();
            } else if (!line.StartsWith(';') && !line.StartsWith('#') && line.IndexOf('=') is > 0 and var at) {
                lines.Add((line[..at].TrimEnd().ToLowerInvariant(), line[(at + 1)..].TrimStart()));
            }
        }
        if (name is not null) sensors.Add(Sensor(name, lines));
        return sensors;
    }

    private static SensorEntry Sensor(string name, List<(string Key, string Value)> lines) {
        var points = new SortedDictionary<int, (double? Volts, double? Lambda)>();
        // The file CROME brings has a point whose lambda lacks the 0.
        var first = lines.Any(l => l.Key == Lambda + "0") ? null : Lambda;
        var seen = new HashSet<(bool, int)>();
        foreach (var (key, value) in lines) {
            var isVolt = Number(key, Volt) is not null;
            if ((Number(key, Volt) ?? Number(key, Lambda) ?? (key == first ? 0 : null)) is not { } n) continue;
            if (!seen.Add((isVolt, n))) return No($"{key} is there twice");
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) return No($"{key} is \"{value}\", which is not a number with a point for its decimals");
            var point = points.GetValueOrDefault(n);
            points[n] = isVolt ? point with { Volts = number } : point with { Lambda = number };
        }
        var curve = new List<CurvePoint>();
        foreach (var (n, (volts, lambda)) in points) {
            if (volts is null) return No($"{Lambda}{n} has no {Volt}{n}");
            if (lambda is null) return No($"{Volt}{n} has no {Lambda}{n}");
            curve.Add(new CurvePoint(volts.Value, lambda.Value));
        }
        return SensorCurve.ProblemOf(curve) is { } problem ? No(problem) : new SensorEntry(name, new SensorCurve(name, curve), null);

        SensorEntry No(string problem) => new(name, null, problem);
    }

    /// <summary>The number of a key that is this word and a number; null for any other key.</summary>
    private static int? Number(string key, string word) =>
        key.StartsWith(word, StringComparison.Ordinal) && int.TryParse(key.AsSpan(word.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
}
