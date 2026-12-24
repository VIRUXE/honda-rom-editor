using Tomlyn.Model;

namespace HRE.Definitions;

/// <summary>A build-time feature toggle declared in <c>project.toml</c>.</summary>
public sealed record FeatureDef(string Key, string Label, bool Default, string Doc);

/// <summary>One of the things an option can be set to. The source tests the option's symbol against <see cref="Value"/>.</summary>
public sealed record ChoiceDef(string Name, long Value, string Label, string Doc);

/// <summary>
/// A build-time setting with more than two answers, declared in <c>project.toml</c>: which of
/// several routines is assembled into the ROM. <see cref="Default"/> is the name of a choice.
/// </summary>
public sealed record OptionDef(string Key, string Label, string Default, string Doc, IReadOnlyList<ChoiceDef> Choices) {
    /// <summary>The choice with this name; null when the option has none.</summary>
    public ChoiceDef? Choice(string name) => Choices.FirstOrDefault(c => c.Name == name);
}

/// <summary>
/// An ECU a base can be built for: the name the editor shows, the number the source tests as
/// <see cref="ProjectManifest.EcuKey"/>, and what the base does not carry over to it yet.
/// </summary>
public sealed record BaseEcu(string Id, long Value, IReadOnlyList<string> Open);

/// <summary>The contents of <c>project.toml</c>.</summary>
public sealed record ProjectManifest {
    public required string Name { get; init; }
    public required string Entry { get; init; }
    public required string Definitions { get; init; }
    public string Config { get; init; } = "config.inc";
    public string Overlay { get; init; } = "overlay.toml";
    public required string Output { get; init; }
    public int RomSize { get; init; } = 0x8000;
    public string? BaseSha256 { get; init; }

    /// <summary>The version of the base's source, 1 to 65535.</summary>
    public int Version { get; init; } = 1;

    /// <summary>The ECUs the base builds for. The first is the one it was written for.</summary>
    public IReadOnlyList<BaseEcu> Ecus { get; init; } = [];
    public IReadOnlyList<FeatureDef> Features { get; init; } = [];
    public IReadOnlyList<OptionDef> Options { get; init; } = [];

    /// <summary>
    /// The kinds of ROM whose tables mean the same as this base's, by the id of their definition
    /// pack (<c>[[imports]]</c>, one <c>pack</c> each). An entry is a statement by whoever maintains
    /// the base, made after checking it: in a ROM of that kind, a table or setting of the same name
    /// as one of the base's holds numbers that mean the same to the engine. Only a ROM of a kind
    /// named here can be made into a tune on this base.
    /// </summary>
    public IReadOnlyList<string> Imports { get; init; } = [];

    /// <summary>
    /// The key of the option that chooses the datalog routine. Its choices are named like the
    /// protocols in a definition pack ("ectune", "crome-qd2"), so one driver serves both.
    /// </summary>
    public const string DatalogProtocolKey = "DATALOG_PROTOCOL";

    /// <summary>The define the source tests for the ECU it is built for. No feature or option may use it.</summary>
    public const string EcuKey = "ECU";

    public static ProjectManifest Parse(string text) {
        var root = TomlReader.ParseRoot(text);
        var manifest = new ProjectManifest {
            Name = TomlReader.String(root, "name"),
            Entry = TomlReader.String(root, "entry"),
            Config = TomlReader.String(root, "config", "config.inc"),
            Definitions = TomlReader.String(root, "definitions"),
            Overlay = TomlReader.String(root, "overlay", "overlay.toml"),
            Output = TomlReader.String(root, "output"),
            RomSize = (int)TomlReader.Integer(root, "rom_size", 0, int.MaxValue, 0x8000),
            BaseSha256 = TomlReader.OptionalString(root, "base_sha256"),
            Version = (int)TomlReader.Integer(root, "version", 1, 65535, 1),
            Ecus = [.. TomlReader.Tables(root, "ecus").Select(e =>
                new BaseEcu(TomlReader.String(e, "id"), TomlReader.Integer(e, "value", 0, 0xFFFF), TomlReader.Strings(e, "open")))],
            Features = [.. TomlReader.Tables(root, "features").Select(f =>
                new FeatureDef(TomlReader.String(f, "key"), TomlReader.String(f, "label"), TomlReader.Bool(f, "default"), TomlReader.String(f, "doc", "")))],
            Options = [.. TomlReader.Tables(root, "options").Select(ParseOption)],
            Imports = [.. TomlReader.Tables(root, "imports").Select(ParseImport)],
        };
        if (manifest.Imports.GroupBy(i => i).FirstOrDefault(g => g.Count() > 1) is { } twice) {
            throw new HreFormatException($"the kind of ROM {twice.Key} is named twice under [[imports]]");
        }
        manifest.CheckPaths();
        manifest.CheckKeys();
        manifest.CheckEcus();
        return manifest;
    }

    /// <summary>One <c>[[imports]]</c> entry: <c>pack</c>, the id of a definition pack, and nothing else.</summary>
    private static string ParseImport(TomlTable import) {
        if (import.Keys.FirstOrDefault(k => k != "pack") is { } unknown) throw new HreFormatException($"[[imports]] has no key `{unknown}`; it takes pack");
        var pack = TomlReader.String(import, "pack");
        if (pack.Length == 0) throw new HreFormatException("[[imports]]: `pack` must name a kind of ROM");
        return pack;
    }

    private static OptionDef ParseOption(TomlTable o) {
        var key = TomlReader.String(o, "key");
        var option = new OptionDef(key, TomlReader.String(o, "label"), TomlReader.String(o, "default"), TomlReader.String(o, "doc", ""),
            [.. TomlReader.Tables(o, "choices").Select(c =>
                new ChoiceDef(TomlReader.String(c, "name"), TomlReader.Integer(c, "value", 0, 0xFFFF), TomlReader.String(c, "label"), TomlReader.String(c, "doc", "")))]);
        if (option.Choices.Count < 2) throw new HreFormatException($"option {key} needs at least two choices");
        if (option.Choices.Any(c => c.Name.Length == 0)) throw new HreFormatException($"option {key} has a choice with an empty name");
        if (option.Choices.GroupBy(c => c.Name).FirstOrDefault(g => g.Count() > 1) is { } name) throw new HreFormatException($"option {key} has two choices named \"{name.Key}\"");
        if (option.Choices.GroupBy(c => c.Value).FirstOrDefault(g => g.Count() > 1) is { } value) throw new HreFormatException($"option {key} has two choices with the value {value.Key}");
        if (option.Choice(option.Default) is null) throw new HreFormatException($"option {key}: default = \"{option.Default}\" is not one of its choices");
        return option;
    }

    /// <summary>A key is one symbol in the source, so no two features or options share one.</summary>
    private void CheckKeys() {
        var keys = Features.Select(f => f.Key).Concat(Options.Select(o => o.Key));
        if (keys.GroupBy(k => k).FirstOrDefault(g => g.Count() > 1) is { } twice) {
            throw new HreFormatException($"{twice.Key} is declared twice among the features and options");
        }
    }

    /// <summary>Every ECU has its own name and its own number, and the key the source tests for it is not a feature or an option.</summary>
    private void CheckEcus() {
        foreach (var ecu in Ecus) global::HRE.Definitions.Ecus.CheckId(ecu.Id);
        if (Ecus.GroupBy(e => e.Id).FirstOrDefault(g => g.Count() > 1) is { } id) throw new HreFormatException($"the ECU {id.Key} is listed twice");
        if (Ecus.GroupBy(e => e.Value).FirstOrDefault(g => g.Count() > 1) is { } value) throw new HreFormatException($"two ECUs have the value {value.Key}");
        if (Features.Select(f => f.Key).Concat(Options.Select(o => o.Key)).Contains(EcuKey)) {
            throw new HreFormatException($"{EcuKey} is the key the source tests for the ECU, so no feature or option may use it");
        }
    }

    /// <summary>
    /// The manifest's file paths stay inside the project: <c>entry</c>, <c>config</c>,
    /// <c>definitions</c> and <c>overlay</c> are relative paths made only of plain names (no root,
    /// drive, <c>..</c> or <c>.</c>), and <c>output</c>, which is written to <c>build/</c>, is a
    /// bare file name.
    /// </summary>
    private void CheckPaths() {
        foreach (var (key, value) in new[] { ("entry", Entry), ("config", Config), ("definitions", Definitions), ("overlay", Overlay) }) {
            if (!IsPlain(value)) throw new HreFormatException($"{key} = \"{value}\" must be a relative path inside the project");
        }
        if (!IsPlain(Output) || Output.Contains('/') || Output.Contains('\\')) {
            throw new HreFormatException($"output = \"{Output}\" must be a bare file name; it is written to build/ inside the project");
        }
    }

    private static bool IsPlain(string path) =>
        path.Length > 0 && !path.Contains(':') && path.Split('/', '\\').All(part => part is not ("" or "." or ".."));
}

public enum ProjectErrorKind { Io, Format }

/// <summary>A project file that could not be read, or whose contents could not be understood.</summary>
public sealed class ProjectException(ProjectErrorKind kind, string path, string message, Exception? inner = null)
    : Exception($"{path}: {message}", inner) {
    public ProjectErrorKind Kind { get; } = kind;
    public string Path { get; } = path;
}

/// <summary>A ROM project on disk: manifest, feature flags, options, definitions and the calibration overlay.</summary>
public sealed class Project {
    private Project(string root, ProjectManifest manifest, SortedDictionary<string, bool> flags, SortedDictionary<string, string> choices, DefinitionsFile definitions, Overlay overlay) {
        Root = root;
        Manifest = manifest;
        this.flags = flags;
        this.choices = choices;
        Definitions = definitions;
        Overlay = overlay;
    }

    private readonly SortedDictionary<string, bool> flags;
    private readonly SortedDictionary<string, string> choices;

    public string Root { get; }
    public ProjectManifest Manifest { get; }
    public IReadOnlyDictionary<string, bool> Flags => flags;

    /// <summary>The name of the choice each option is set to, by the option's key.</summary>
    public IReadOnlyDictionary<string, string> Choices => choices;
    public DefinitionsFile Definitions { get; }
    public Overlay Overlay { get; set; }

    /// <summary>A flag or an option was changed since the project was opened or saved.</summary>
    public bool ConfigDirty { get; private set; }

    /// <summary>
    /// The datalog protocol the built ROM speaks, named as in a definition pack; null when the
    /// project does not offer the choice.
    /// </summary>
    public string? DatalogProtocol => choices.GetValueOrDefault(ProjectManifest.DatalogProtocolKey);

    /// <summary>What the assembler is told: every flag as 1 or 0, every option as the value of its choice.</summary>
    public IReadOnlyDictionary<string, long> Defines {
        get {
            var defines = new SortedDictionary<string, long>(StringComparer.Ordinal);
            foreach (var (key, on) in flags) defines[key] = on ? 1 : 0;
            foreach (var option in Manifest.Options) defines[option.Key] = option.Choice(choices[option.Key])!.Value;
            if (Manifest.Ecus.Count > 0) defines[ProjectManifest.EcuKey] = Manifest.Ecus[0].Value;
            return defines;
        }
    }

    public string EntryPath => System.IO.Path.Combine(Root, Manifest.Entry);
    public string OutputPath => System.IO.Path.Combine(Root, "build", Manifest.Output);

    public static Project Open(string root) {
        var manifestPath = System.IO.Path.Combine(root, "project.toml");
        var manifest = Parsed(manifestPath, Read(manifestPath), ProjectManifest.Parse);
        var configPath = System.IO.Path.Combine(root, manifest.Config);
        var config = ConfigInc.Parse(ReadOptional(configPath));
        var choices = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var option in manifest.Options) {
            choices[option.Key] = Parsed(configPath, "", _ => Chosen(option, config));
            config.Remove(option.Key);
        }
        // The ECU number comes from the manifest, so a line for it in the config file is not a flag.
        config.Remove(ProjectManifest.EcuKey);
        var flags = new SortedDictionary<string, bool>(StringComparer.Ordinal);
        foreach (var (key, value) in config) flags[key] = value != 0;
        foreach (var f in manifest.Features) flags.TryAdd(f.Key, f.Default);
        var definitionsPath = System.IO.Path.Combine(root, manifest.Definitions);
        var definitions = Parsed(definitionsPath, Read(definitionsPath), ParamDefinitions.Parse);
        var overlayPath = System.IO.Path.Combine(root, manifest.Overlay);
        var overlay = Parsed(overlayPath, ReadOptional(overlayPath), OverlayOps.Parse);
        return new Project(root, manifest, flags, choices, definitions, overlay);
    }

    /// <summary>
    /// The choice the config file sets an option to, or its default when the file does not name
    /// the option. A number that is none of the choices is an error: no routine stands for it,
    /// and falling back to the default would build another ROM than the file asks for.
    /// </summary>
    private static string Chosen(OptionDef option, SortedDictionary<string, long> config) {
        if (!config.TryGetValue(option.Key, out var value)) return option.Default;
        if (option.Choices.FirstOrDefault(c => c.Value == value) is { } choice) return choice.Name;
        var known = string.Join(", ", option.Choices.Select(c => $"{c.Value} ({c.Name})"));
        throw new HreFormatException($"{option.Key} EQU {value} is not one of the project's choices: {known}");
    }

    /// <summary>Writes the feature flags and options (when changed) and the overlay. Nothing else in the project is touched.</summary>
    public void Save() {
        if (ConfigDirty) {
            Write(System.IO.Path.Combine(Root, Manifest.Config), ConfigInc.Render(Defines, choices));
            ConfigDirty = false;
        }
        Write(System.IO.Path.Combine(Root, Manifest.Overlay), OverlayOps.ToToml(Overlay));
    }

    public void SetFlag(string key, bool on) {
        if (flags.TryGetValue(key, out var current) && current == on) return;
        flags[key] = on;
        ConfigDirty = true;
    }

    /// <summary>Sets an option to the choice with this name. Both must be ones the manifest declares.</summary>
    public void SetChoice(string key, string name) {
        var option = Manifest.Options.FirstOrDefault(o => o.Key == key) ?? throw new ArgumentException($"the project has no option {key}", nameof(key));
        if (option.Choice(name) is null) throw new ArgumentException($"option {key} has no choice \"{name}\"", nameof(name));
        if (choices[key] == name) return;
        choices[key] = name;
        ConfigDirty = true;
    }

    internal static T Parsed<T>(string path, string text, Func<string, T> parse) {
        try {
            return parse(text);
        } catch (HreFormatException e) {
            throw new ProjectException(ProjectErrorKind.Format, path, e.Message, e);
        }
    }

    internal static string Read(string path) {
        try {
            return File.ReadAllText(path);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            throw new ProjectException(ProjectErrorKind.Io, path, e.Message, e);
        }
    }

    /// <summary>
    /// Like <see cref="Read"/>, but a file that does not exist reads as empty. Any other failure is
    /// an error: reading it as empty would lose its contents on the next save.
    /// </summary>
    private static string ReadOptional(string path) {
        try {
            return File.ReadAllText(path);
        } catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) {
            return "";
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            throw new ProjectException(ProjectErrorKind.Io, path, e.Message, e);
        }
    }

    private static void Write(string path, string text) {
        try {
            File.WriteAllText(path, text);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            throw new ProjectException(ProjectErrorKind.Io, path, e.Message, e);
        }
    }
}
