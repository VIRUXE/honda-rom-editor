namespace HRE.Definitions;

/// <summary>
/// A base: a program in assembly source that ships with the editor, in a folder of its own with a
/// <c>project.toml</c>. Unlike a <see cref="Project"/> it is only read, never saved into.
/// </summary>
public sealed class RomBase {
    private RomBase(string id, string root, ProjectManifest manifest, DefinitionsFile definitions) {
        Id = id;
        Root = root;
        Manifest = manifest;
        Definitions = definitions;
    }

    /// <summary>The folder's name.</summary>
    public string Id { get; }
    public string Root { get; }
    public ProjectManifest Manifest { get; }
    public DefinitionsFile Definitions { get; }

    /// <summary>The ECU the base was written for: the first one it lists.</summary>
    public BaseEcu WrittenFor => Manifest.Ecus[0];

    public string EntryPath => Path.Combine(Root, Manifest.Entry);

    /// <summary>The tune's base version against this base's: <see cref="BaseAge.Older"/> means the tune was made on an older base.</summary>
    public BaseAge AgeOf(Tune tune) {
        if (tune.Base != Id) throw new ArgumentException($"the tune is for the base {tune.Base}, not {Id}", nameof(tune));
        return tune.BaseVersion.CompareTo(Manifest.Version) switch { < 0 => BaseAge.Older, > 0 => BaseAge.Newer, _ => BaseAge.Same };
    }

    /// <summary>Reads the base in a folder. The folder is kept as a full path, so a relative one means the same wherever a tool is run from.</summary>
    /// <exception cref="ProjectException">The base cannot be read, or it lists no ECU.</exception>
    public static RomBase Open(string root) {
        root = Path.GetFullPath(root);
        var manifestPath = Path.Combine(root, "project.toml");
        var manifest = Project.Parsed(manifestPath, Project.Read(manifestPath), ProjectManifest.Parse);
        if (manifest.Ecus.Count == 0) throw new ProjectException(ProjectErrorKind.Format, manifestPath, "a base must list at least one ECU in [[ecus]]");
        var definitionsPath = Path.Combine(root, manifest.Definitions);
        var definitions = Project.Parsed(definitionsPath, Project.Read(definitionsPath), ParamDefinitions.Parse);
        return new RomBase(new DirectoryInfo(root).Name, root, manifest, definitions);
    }
}

/// <summary>The bases in a folder.</summary>
public static class RomBases {
    /// <summary>The base with this id (compared exactly, capitals included); null when the list has none.</summary>
    public static RomBase? Find(IReadOnlyList<RomBase> bases, string id) => bases.FirstOrDefault(b => string.Equals(b.Id, id, StringComparison.Ordinal));

    /// <summary>
    /// Every sub-folder that holds a <c>project.toml</c>, in name order. A base that cannot be read
    /// is reported in the second list and left out of the first; a folder that is missing holds none.
    /// </summary>
    public static (IReadOnlyList<RomBase> Bases, IReadOnlyList<ProjectException> Errors) LoadDirectory(string directory) {
        var bases = new List<RomBase>();
        var errors = new List<ProjectException>();
        if (!Directory.Exists(directory)) return (bases, errors);
        var folders = Directory.GetDirectories(directory).Where(d => File.Exists(Path.Combine(d, "project.toml"))).OrderBy(d => Path.GetFileName(d), StringComparer.Ordinal);
        foreach (var folder in folders) {
            try {
                bases.Add(RomBase.Open(folder));
            } catch (ProjectException e) {
                errors.Add(e);
            }
        }
        return (bases, errors);
    }
}
