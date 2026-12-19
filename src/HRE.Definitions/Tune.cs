using System.Globalization;
using System.Text;
using Tomlyn.Model;

namespace HRE.Definitions;

/// <summary>
/// A tune: what a tuner decided on top of a base program. It names no ECU. Feature and option
/// names are kept as written, whatever they are: the build decides what they mean. Two tunes are
/// equal when every member is equal; the dictionaries compare by content, not by reference.
/// </summary>
public sealed record Tune {
    private static readonly IReadOnlyDictionary<string, bool> NoFeatures = new SortedDictionary<string, bool>(StringComparer.Ordinal);
    private static readonly IReadOnlyDictionary<string, string> NoOptions = new SortedDictionary<string, string>(StringComparer.Ordinal);

    public required string Base { get; init; }
    public required int BaseVersion { get; init; }
    public string Notes { get; init; } = "";
    public IReadOnlyDictionary<string, bool> Features { get; init; } = NoFeatures;
    public IReadOnlyDictionary<string, string> Options { get; init; } = NoOptions;
    public Overlay Overlay { get; init; } = Overlay.Empty;

    public bool Equals(Tune? other) =>
        other is not null
        && Base == other.Base
        && BaseVersion == other.BaseVersion
        && Notes == other.Notes
        && SameEntries(Features, other.Features)
        && SameEntries(Options, other.Options)
        && Overlay.Edits.SequenceEqual(other.Overlay.Edits);

    public override int GetHashCode() {
        var hash = new HashCode();
        hash.Add(Base);
        hash.Add(BaseVersion);
        hash.Add(Notes);
        // Order of the entries must not matter, as it does not for Equals.
        hash.Add(Features.Aggregate(0, (sum, p) => sum + HashCode.Combine(p.Key, p.Value)));
        hash.Add(Options.Aggregate(0, (sum, p) => sum + HashCode.Combine(p.Key, p.Value)));
        foreach (var e in Overlay.Edits) hash.Add(e);
        return hash.ToHashCode();
    }

    private static bool SameEntries<T>(IReadOnlyDictionary<string, T> a, IReadOnlyDictionary<string, T> b) =>
        a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var v) && EqualityComparer<T>.Default.Equals(p.Value, v));
}

/// <summary>The <c>.hre</c> file: one text file that holds a tune.</summary>
public static class TuneFile {
    public const string FileSuffix = ".hre";
    public const int FormatVersion = 1;

    private static readonly string[] KnownKeys = ["hre", "base", "base_version", "notes", "features", "options", "edit"];

    public static Tune Parse(string text) {
        // A file saved with Windows line endings reads the same as one with \n, notes included:
        // a \r\n inside the notes becomes \n. A \r written as an escape (\r) is kept.
        text = text.Replace("\r\n", "\n");
        var root = TomlReader.ParseRoot(text);
        // The format version comes first: a newer format may add keys this one does not know.
        if (!root.ContainsKey("hre")) throw new HreFormatException("missing `hre`: this does not look like a tune file");
        var version = TomlReader.Integer(root, "hre", 0, int.MaxValue);
        if (version > FormatVersion) throw new HreFormatException($"this tune was made by a newer version of the editor (`hre` = {version}, this one reads up to {FormatVersion})");
        if (version < 1) throw new HreFormatException($"`hre` = {version} is not a format version this editor knows");
        foreach (var key in root.Keys) {
            if (key == "ecu") throw new HreFormatException("`ecu` is not allowed: a tune does not name an ECU, the ECU is picked when the ROM is built");
            if (!KnownKeys.Contains(key)) throw new HreFormatException($"unknown key `{key}`");
        }

        var features = new SortedDictionary<string, bool>(StringComparer.Ordinal);
        foreach (var (key, value) in TomlReader.OptionalTable(root, "features") ?? []) {
            features[key] = value is bool b ? b : throw new HreFormatException($"feature `{key}` must be true or false");
        }
        var options = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in TomlReader.OptionalTable(root, "options") ?? []) {
            options[key] = value as string ?? throw new HreFormatException($"option `{key}` must be a text in quotes");
        }

        var overlay = OverlayOps.Parse(text);
        var seen = new HashSet<(string, uint)>();
        foreach (var e in overlay.Edits) {
            if (!seen.Add((e.Symbol, e.Offset))) throw new HreFormatException($"two edits change the same byte: `{e.Symbol}` at offset {e.Offset}");
        }

        return new Tune {
            Base = TomlReader.String(root, "base"),
            BaseVersion = (int)TomlReader.Integer(root, "base_version", 1, int.MaxValue),
            Notes = TomlReader.String(root, "notes", ""),
            Features = features,
            Options = options,
            Overlay = overlay,
        };
    }

    /// <summary>
    /// The integer <c>hre</c> at the top of a TOML text, read without reading the rest; null when
    /// the text is not TOML, has no <c>hre</c>, or its <c>hre</c> is not an integer. Never throws.
    /// </summary>
    public static long? FormatVersionOf(string text) {
        try {
            var root = TomlReader.ParseRoot(text.Replace("\r\n", "\n"));
            return root.TryGetValue("hre", out var value) ? value switch { long l => l, int i => i, _ => null } : null;
        } catch (HreFormatException) {
            return null;
        }
    }

    /// <summary>The text of the tune's file.</summary>
    /// <exception cref="ArgumentException">Two edits change the same byte: the file would not be read back.</exception>
    public static string Render(Tune tune) {
        var seen = new HashSet<(string, uint)>();
        foreach (var e in tune.Overlay.Edits) {
            if (!seen.Add((e.Symbol, e.Offset))) throw new ArgumentException($"two edits change the same byte: `{e.Symbol}` at offset {e.Offset}", nameof(tune));
        }
        var sb = new StringBuilder();
        sb.Append("hre = ").Append(FormatVersion).Append('\n');
        sb.Append("base = ").Append(TomlReader.Quote(tune.Base)).Append('\n');
        sb.Append("base_version = ").Append(tune.BaseVersion.ToString(CultureInfo.InvariantCulture)).Append('\n');
        if (tune.Notes.Length > 0) sb.Append("notes = ").Append(MultiLine(tune.Notes)).Append('\n');
        if (tune.Features.Count > 0) {
            sb.Append("\n[features]\n");
            foreach (var (key, value) in tune.Features.OrderBy(p => p.Key, StringComparer.Ordinal)) {
                sb.Append(Key(key)).Append(" = ").Append(value ? "true" : "false").Append('\n');
            }
        }
        if (tune.Options.Count > 0) {
            sb.Append("\n[options]\n");
            foreach (var (key, value) in tune.Options.OrderBy(p => p.Key, StringComparer.Ordinal)) {
                sb.Append(Key(key)).Append(" = ").Append(TomlReader.Quote(value)).Append('\n');
            }
        }
        if (tune.Overlay.Edits.Count > 0) sb.Append('\n').Append(OverlayOps.ToToml(tune.Overlay));
        return sb.ToString();
    }

    /// <summary>Reads a tune. Errors name the file.</summary>
    public static Tune Load(string path) {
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

    /// <summary>Writes a temporary file beside the target and moves it over, so a failure never leaves half a tune.</summary>
    public static void Save(string path, Tune tune) {
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try {
            File.WriteAllText(temporary, Render(tune), new UTF8Encoding(false));
            File.Move(temporary, path, overwrite: true);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            try {
                File.Delete(temporary);
            } catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) {
                // The original error is the one worth reporting.
            }
            throw new ProjectException(ProjectErrorKind.Io, path, e.Message, e);
        }
    }

    private static string Key(string key) =>
        key.Length > 0 && key.All(c => c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' or '-') ? key : TomlReader.Quote(key);

    /// <summary>
    /// A multi-line basic string. The line break right after the opening quotes is dropped by the
    /// reader, so one is always written there: the notes may then start with a line break of their
    /// own, and may end with one, as the closing quotes follow the text directly.
    /// </summary>
    private static string MultiLine(string text) {
        var sb = new StringBuilder("\"\"\"\n");
        foreach (var ch in text) {
            switch (ch) {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\r': sb.Append("\\r"); break;
                case '\n' or '\t': sb.Append(ch); break;
                default:
                    if (ch < 0x20 || ch == 0x7F) sb.Append("\\u").Append(((int)ch).ToString("X4", CultureInfo.InvariantCulture));
                    else sb.Append(ch);
                    break;
            }
        }
        return sb.Append("\"\"\"").ToString();
    }
}
