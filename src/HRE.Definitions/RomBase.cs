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

    public string EntryPath => Path.Combine(Root, Manifest.Entry);

    /// <summary>The tune's base version against this base's: <see cref="BaseAge.Older"/> means the tune was made on an older base.</summary>
    public BaseAge AgeOf(Tune tune) {
        if (tune.Base != Id) throw new ArgumentException($"the tune is for the base {tune.Base}, not {Id}", nameof(tune));
        return tune.BaseVersion.CompareTo(Manifest.Version) switch { < 0 => BaseAge.Older, > 0 => BaseAge.Newer, _ => BaseAge.Same };
    }

    public static RomBase Open(string root) {
        var manifestPath = Path.Combine(root, "project.toml");
        var manifest = Project.Parsed(manifestPath, Project.Read(manifestPath), ProjectManifest.Parse);
        var definitionsPath = Path.Combine(root, manifest.Definitions);
        var definitions = Project.Parsed(definitionsPath, Project.Read(definitionsPath), ParamDefinitions.Parse);
        return new RomBase(new DirectoryInfo(root).Name, root, manifest, definitions);
    }
}

/// <summary>The bases in a folder.</summary>
public static class RomBases {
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
