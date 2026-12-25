using HRE.Definitions;

namespace HRE.Datalog;

/// <summary>
/// A sensor or its controller, as somebody wires it to the ECU's oxygen sensor input.
/// <see cref="Doc"/> says which one it is and <see cref="Output"/> which of its outputs, at which
/// setting, <see cref="Curve"/> is for. <see cref="SourceKind"/> says whose curve it is,
/// <see cref="Source"/> the document or the file it is from, <see cref="Url"/> where that was read,
/// and <see cref="Notices"/> are things to tell the user.
/// </summary>
public sealed record SensorDef(string Id, string Name, string Doc, string? Output, CurveSource SourceKind, string? Source, string? Url, IReadOnlyList<string> Notices, SensorCurve Curve);

/// <summary>Whose word there is for a sensor's curve.</summary>
public enum CurveSource {
    /// <summary>The sensor's maker gives it.</summary>
    Maker,

    /// <summary>Another tuning program uses it, and nothing of the maker's was found.</summary>
    Program,

    /// <summary>Whoever wrote the file measured it, or set the output so.</summary>
    Own,
}

/// <summary>Sensor files (<c>*.sensor.toml</c>).</summary>
public static class Sensors {
    public const string FileSuffix = ".sensor.toml";

    /// <summary>
    /// A curve wholly above the first or below the second was given in the other unit than it
    /// says: petrol burns at an AFR of 14.7, and no engine at a lambda of 5 or 0.3.
    /// </summary>
    private const double NoLambdaAbove = 5, NoLambdaBelow = 0.3;

    private static readonly string[] Keys = ["id", "name", "doc", "output", "source_kind", "source", "url", "unit", "stoich", "points", "offset", "not_measuring", "notices"];

    /// <exception cref="HreFormatException">The text is no sensor file, or its points make no curve; the message says why.</exception>
    public static SensorDef Parse(string text) {
        var root = TomlReader.ParseRoot(text);
        if (root.Keys.FirstOrDefault(k => !Keys.Contains(k)) is { } unknown) throw new HreFormatException($"unknown key `{unknown}`; a sensor has {string.Join(", ", Keys)}");
        var id = TomlReader.String(root, "id");
        Ecus.CheckId(id);
        var name = TomlReader.String(root, "name");
        if (string.IsNullOrWhiteSpace(name)) throw new HreFormatException("`name` must not be empty");
        var doc = TomlReader.String(root, "doc");
        if (string.IsNullOrWhiteSpace(doc)) throw new HreFormatException("`doc` must not be empty");

        var kind = TomlReader.String(root, "source_kind") switch {
            "maker" => CurveSource.Maker,
            "program" => CurveSource.Program,
            "own" => CurveSource.Own,
            var other => throw new HreFormatException($"unknown source_kind `{other}`; expected maker, program or own"),
        };
        var source = TomlReader.OptionalString(root, "source");
        if (kind != CurveSource.Own && string.IsNullOrWhiteSpace(source)) throw new HreFormatException("`source` must say which document or which program the points are from; points of your own have `source_kind` = \"own\"");

        // What a value is divided by to be lambda.
        var unit = TomlReader.String(root, "unit");
        var stoich = TomlReader.OptionalDouble(root, "stoich");
        var perLambda = (unit, stoich) switch {
            ("lambda", null) => 1,
            ("lambda", _) => throw new HreFormatException("`stoich` goes with `unit` = \"afr\"; lambda needs none"),
            ("afr", null) => throw new HreFormatException("`unit` is \"afr\", so `stoich` must say which AFR the maker takes for lambda 1; 14.7 is usual for petrol"),
            ("afr", > 0) => stoich.Value,
            ("afr", _) => throw new HreFormatException("`stoich` must be above zero"),
            _ => throw new HreFormatException($"unknown unit `{unit}`; expected lambda or afr"),
        };
        CurvePoint[] points = [.. TomlReader.Pairs(root, "points").Select(p => new CurvePoint(p.First, p.Second / perLambda))];
        if (SensorCurve.ProblemOf(points) is { } problem) throw new HreFormatException($"`points`: {problem}");
        if (points.All(p => p.Lambda > NoLambdaAbove)) throw new HreFormatException("`points`: no engine runs at such a lambda; if these are AFR, `unit` must be \"afr\"");
        if (points.All(p => p.Lambda < NoLambdaBelow)) throw new HreFormatException("`points`: no engine runs at such an AFR; if these are lambda, `unit` must be \"lambda\"");

        return new SensorDef(id, name, doc, TomlReader.OptionalString(root, "output"), kind, source, TomlReader.OptionalString(root, "url"),
            TomlReader.Strings(root, "notices"),
            new SensorCurve(name, points) {
                Offset = TomlReader.OptionalDouble(root, "offset") ?? 0,
                NotMeasuring = [.. TomlReader.Tables(root, "not_measuring").Select(t => {
                    if (t.Keys.FirstOrDefault(k => k is not ("from" or "to" or "why")) is { } other) throw new HreFormatException($"`not_measuring` has no key `{other}`; it takes from, to and why");
                    var span = new UnmeasuredSpan(TomlReader.Double(t, "from"), TomlReader.Double(t, "to"), TomlReader.String(t, "why"));
                    return span.From <= span.To ? span : throw new HreFormatException("`not_measuring`: `from` must not be above `to`");
                })],
            });
    }

    /// <summary>Reads one sensor file. Errors name the file.</summary>
    public static SensorDef Load(string path) {
        string text;
        try {
            text = File.ReadAllText(path);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            throw new ProjectException(ProjectErrorKind.Io, path, e.Message, e);
        }
        try {
            return Parse(text);
        } catch (HreFormatException e) {
            throw new ProjectException(ProjectErrorKind.Format, path, e.Message, e);
        }
    }

    /// <summary>
    /// Every <c>*.sensor.toml</c> under a directory, in path order. Files that cannot be read or
    /// understood are reported, not fatal, and so is a sensor whose id repeats an earlier one.
    /// </summary>
    public static (IReadOnlyList<SensorDef> Sensors, IReadOnlyList<ProjectException> Errors) LoadDirectory(string directory) {
        var sensors = new List<SensorDef>();
        var errors = new List<ProjectException>();
        if (!Directory.Exists(directory)) return (sensors, errors);
        foreach (var path in Directory.EnumerateFiles(directory, "*" + FileSuffix, SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase)) {
            try {
                var sensor = Load(path);
                if (sensors.Any(s => s.Id == sensor.Id)) errors.Add(new ProjectException(ProjectErrorKind.Format, path, $"another sensor already has id `{sensor.Id}`"));
                else sensors.Add(sensor);
            } catch (ProjectException e) {
                errors.Add(e);
            }
        }
        return (sensors, errors);
    }
}
