using HRE.Build;
using HRE.Definitions;

namespace HRE.App;

/// <summary>Builds a tune into a ROM for an ECU, in a folder of its own.</summary>
public delegate Task<BuildResult> BuildTune(RomBase romBase, Tune tune, string ecuId, string buildFolder, CancellationToken cancel);

/// <summary>What the window needs to open tunes: the bases, the ECUs, where builds go and how to build.</summary>
public sealed record TuneContext(IReadOnlyList<RomBase> Bases, IReadOnlyList<EcuDef> Ecus, string BuildRoot) {
    /// <summary>Null when the assembler was not found.</summary>
    public BuildTune? Build { get; init; }

    /// <summary>Where the assembler was looked for.</summary>
    public IReadOnlyList<string> AssemblerPlaces { get; init; } = [];

    /// <summary>Bases and ECU files that could not be read.</summary>
    public IReadOnlyList<ProjectException> Errors { get; init; } = [];

    public static TuneContext None { get; } = new([], [], BuildFolders.DefaultRoot);

    public static BuildTune With(Rasm66kTool assembler) => (b, t, e, f, c) => TuneBuilder.BuildAsync(b, t, e, assembler, f, c);
}
