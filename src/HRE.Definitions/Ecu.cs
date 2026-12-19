using HRE.Core;

namespace HRE.Definitions;

/// <summary>
/// An engine computer (ECU) the editor knows about. <see cref="Doc"/> says how to recognise the
/// board, <see cref="Notices"/> are things to tell the user when a tune is built for it and
/// <see cref="Differs"/> lists what differs from the P28 board.
/// </summary>
public sealed record EcuDef(string Id, string Name, string Doc, bool Tested, string? TestedBy, IReadOnlyList<string> Notices, IReadOnlyList<string> Differs);

/// <summary>ECU files (<c>*.ecu.toml</c>).</summary>
public static class Ecus {
    public const string FileSuffix = ".ecu.toml";

    /// <summary>The one rule for an ECU's id, in an ECU file and in a base's list of ECUs.</summary>
    /// <exception cref="HreFormatException">The id is empty or has anything but lower-case letters, digits and <c>-</c>.</exception>
    internal static void CheckId(string id) {
        if (id.Length == 0 || !id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-')) {
            throw new HreFormatException($"`id` = `{id}` must be lower-case letters, digits and `-`");
        }
    }

    public static EcuDef Parse(string text) {
        var root = TomlReader.ParseRoot(text);
        var id = TomlReader.String(root, "id");
        CheckId(id);
        var name = TomlReader.String(root, "name");
        if (string.IsNullOrWhiteSpace(name)) throw new HreFormatException("`name` must not be empty");
        var doc = TomlReader.String(root, "doc");
        if (string.IsNullOrWhiteSpace(doc)) throw new HreFormatException("`doc` must not be empty");
        var tested = TomlReader.Bool(root, "tested");
        var testedBy = TomlReader.OptionalString(root, "tested_by");
        if (tested && string.IsNullOrWhiteSpace(testedBy)) throw new HreFormatException("`tested` is true, so `tested_by` must say who tested it");
        return new EcuDef(id, name, doc, tested, testedBy, TomlReader.Strings(root, "notices"), TomlReader.Strings(root, "differs"));
    }

    /// <summary>Reads one ECU file. Errors name the file.</summary>
    public static EcuDef Load(string path) {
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
    /// Every <c>*.ecu.toml</c> under a directory, in path order. Files that cannot be read or
    /// understood are reported, not fatal, and so is an ECU whose id repeats an earlier one.
    /// </summary>
    public static (IReadOnlyList<EcuDef> Ecus, IReadOnlyList<ProjectException> Errors) LoadDirectory(string directory) {
        var ecus = new List<EcuDef>();
        var errors = new List<ProjectException>();
        if (!Directory.Exists(directory)) return (ecus, errors);
        foreach (var path in Directory.EnumerateFiles(directory, "*" + FileSuffix, SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase)) {
            try {
                var ecu = Load(path);
                if (ecus.Any(e => e.Id == ecu.Id)) errors.Add(new ProjectException(ProjectErrorKind.Format, path, $"another ECU already has id `{ecu.Id}`"));
                else ecus.Add(ecu);
            } catch (ProjectException e) {
                errors.Add(e);
            }
        }
        return (ecus, errors);
    }
}
