using HRE.Build;
using HRE.Core;
using HRE.Definitions;

namespace HRE.App;

/// <summary>Why a tune cannot be made from the ROM that is open.</summary>
public enum ImportBar {
    /// <summary>The editor has no program to make a tune on.</summary>
    NoProgram,

    /// <summary>The ROM fits more than one kind equally well, so which one it is would be a guess.</summary>
    FitsTwoKinds,

    /// <summary>No program names this kind of ROM as one whose tables mean the same as its own.</summary>
    KindNotTaken,

    /// <summary>The assembler was not found, so the program cannot be built to compare with.</summary>
    NoAssembler,
}

/// <summary>A program as built with nothing changed, for the ECU it was written for: what a ROM is compared with.</summary>
public sealed record ImportTarget(RomBase Base, RomImage Assembled, SymbolMap Map, IReadOnlyList<ParamDef> Defs);

/// <summary>The program could not be built to compare a ROM with. <see cref="Result"/> is what the build gave, when it gave something.</summary>
public sealed class ImportBuildException(string message, BuildResult? result = null, Exception? inner = null) : Exception(message, inner) {
    public BuildResult? Result { get; } = result;
}

/// <summary>What comparing the whole ROM with the tune's build found.</summary>
public enum WholeCheck {
    /// <summary>The ROM runs another program than the tune is made on, so its bytes are not compared.</summary>
    AnotherKind,

    /// <summary>The tune, built for the ECU the program was written for, is the ROM byte for byte.</summary>
    Same,

    /// <summary>As <see cref="Same"/> but for the checksum byte, which the build sets right.</summary>
    SameButChecksum,

    /// <summary>Bytes differ outside what is carried over.</summary>
    Differs,
}

/// <summary>What of an open ROM carries over into a tune, and what was found when the ROM was compared with the program.</summary>
public sealed record ImportReport {
    public required string FileName { get; init; }

    /// <summary>The kind of ROM.</summary>
    public required DefinitionPack Pack { get; init; }

    /// <summary>The program the tune is made on.</summary>
    public required RomBase Base { get; init; }

    public required TuneImport Plan { get; init; }

    /// <summary>The tune to start: the program, its version, the changed values of the plan and the notes of the ROM.</summary>
    public required Tune Tune { get; init; }

    public required WholeCheck Whole { get; init; }

    /// <summary>The same kind of ROM only: the ROM's tables and settings the program lacks that hold other bytes than the program's ROM.</summary>
    public IReadOnlyList<ParamDef> DifferentHere { get; init; } = [];

    /// <summary>The same kind of ROM only: how many of the tables and settings the program lacks hold the same bytes as the program's ROM.</summary>
    public int SameHere { get; init; }

    /// <summary>The same kind of ROM only: bytes that differ and belong to no table or setting of the ROM, the checksum aside.</summary>
    public int OtherBytes { get; init; }

    /// <summary>Where those bytes are, in order.</summary>
    public IReadOnlyList<ByteRange> OtherRanges { get; init; } = [];

    /// <summary>How many bytes the file holds after the ROM, notes aside: none for a file of the ROM's size.</summary>
    public int Beyond { get; init; }

    /// <summary>Whether the bytes after the ROM are the ROM again, once or more, and nothing else: a ROM written twice to fill a larger chip.</summary>
    public bool BeyondRepeats { get; init; }

    /// <summary>The names of the add-ons that are in place in the ROM.</summary>
    public IReadOnlyList<string> AddOnsOn { get; init; } = [];

    public bool HasNotes => Tune.Notes.Length > 0;

    /// <summary>How many tables and settings are carried over.</summary>
    public int Carried => Plan.Items.Count(i => i.Carried);

    /// <summary>How many tables and settings the ROM has that the editor knows.</summary>
    public int Known => Plan.Items.Count + Plan.NotInProgram.Count;
}

/// <summary>Making a tune from a ROM that is open: whether it can be done, the program to compare with, and the report.</summary>
public static class RomImports {
    /// <summary>Why no tune can be made from the ROM; null when one can.</summary>
    public static ImportBar? Bar(RomSession session, TuneContext context) {
        if (context.Bases.Count == 0) return ImportBar.NoProgram;
        if (session.OtherMatches.Count > 0) return ImportBar.FitsTwoKinds;
        if (ProgramFor(session.Pack, context) is null) return ImportBar.KindNotTaken;
        if (context.Build is null) return ImportBar.NoAssembler;
        return null;
    }

    /// <summary>The program that takes tables from this kind of ROM: the first that names it and builds a ROM of its size.</summary>
    public static RomBase? ProgramFor(DefinitionPack pack, TuneContext context) =>
        context.Bases.FirstOrDefault(b => b.Manifest.RomSize == pack.RomSize && b.Manifest.Ecus.Count > 0 && b.Manifest.Imports.Contains(pack.Id, StringComparer.Ordinal));

    /// <summary>
    /// Builds the program with nothing changed, for the ECU it was written for, in a folder of its
    /// own that is gone when this returns. A build that gives no ROM, or throws, is an
    /// <see cref="ImportBuildException"/>; a build that was stopped is an
    /// <see cref="OperationCanceledException"/>.
    /// </summary>
    public static async Task<ImportTarget> BuildProgramAsync(RomBase romBase, TuneContext context, CancellationToken cancel) {
        var build = context.Build ?? throw new InvalidOperationException("the assembler was not found, so the program cannot be built");
        var folder = BuildFolders.NewFolder(context.BuildRoot);
        try {
            BuildResult result;
            try {
                result = await build(romBase, new Tune { Base = romBase.Id, BaseVersion = romBase.Manifest.Version }, romBase.WrittenFor.Id, folder, cancel).ConfigureAwait(false);
            } catch (Exception e) when (e is not OperationCanceledException) {
                throw new ImportBuildException(e.Message, null, e);
            }
            if (result is not { Image: not null, Assembled: { } assembled, Map: { } map }) {
                throw new ImportBuildException($"the program {romBase.Id} did not build", result);
            }
            return new ImportTarget(romBase, assembled, map, result.Defs);
        } finally {
            BuildFolders.Delete(folder);
        }
    }

    /// <summary>
    /// What of the ROM on screen carries over to a tune on the program, and what else differs. The
    /// ROM is read as it is on screen, changes not yet saved included, and only the ROM itself:
    /// what a file holds after it is left out.
    /// </summary>
    public static ImportReport Report(RomSession session, ImportTarget target, IReadOnlyList<DefinitionPack> packs) {
        var pack = session.Pack;
        var rom = session.Image.Length > pack.RomSize ? new RomImage(session.Image.Bytes[..pack.RomSize]) : session.Image;
        var plan = TuneImports.Plan(rom, session.Defs, target.Assembled, target.Defs);
        var report = new ImportReport {
            FileName = session.FileName,
            Pack = pack,
            Base = target.Base,
            Plan = plan,
            Tune = new Tune {
                Base = target.Base.Id,
                BaseVersion = target.Base.Manifest.Version,
                Notes = session.Document.Notes.ReplaceLineEndings("\n"),
                Overlay = plan.Overlay,
            },
            Whole = WholeCheck.AnotherKind,
            Beyond = session.Image.Length - rom.Length,
            BeyondRepeats = Repeats(session.Image, rom.Length),
            AddOnsOn = [.. pack.Patches.Where(p => PatchEngine.Probe(p, rom) == PatchState.Applied).Select(p => p.Name)],
        };

        // The same kind of ROM as the program's own: only then do the same addresses hold the same things.
        var kinds = DefinitionPacks.Identify(packs, target.Assembled);
        var sameKind = kinds.Count > 0 && kinds[0].Pack.Id == pack.Id && (kinds.Count == 1 || kinds[1].Match.CompareTo(kinds[0].Match) != 0);
        if (!sameKind || rom.Length != target.Assembled.Length) return report;

        // What the tune builds for the ECU the program was written for: the changed values written in, the checksum set right.
        var built = Checksum.Fix(OverlayOps.Apply(plan.Overlay, target.Assembled, target.Map));
        var checksumAt = built.Length - 1;
        var differing = Enumerable.Range(0, built.Length).Where(at => at != checksumAt && built[at] != rom[at]).ToList();
        if (differing.Count == 0) return report with { Whole = built[checksumAt] == rom[checksumAt] ? WholeCheck.Same : WholeCheck.SameButChecksum, SameHere = plan.NotInProgram.Count };

        var known = session.Defs.SelectMany(d => d.Spans()).ToList();
        var other = differing.Where(at => !known.Any(s => s.Contains(at))).ToList();
        var different = plan.NotInProgram.Where(d => d.Spans().Any(s => differing.Any(s.Contains))).ToList();
        return report with {
            Whole = WholeCheck.Differs,
            DifferentHere = different,
            SameHere = plan.NotInProgram.Count - different.Count,
            OtherBytes = other.Count,
            OtherRanges = Ranges(other),
        };
    }

    /// <summary>Whether the image after its first <paramref name="size"/> bytes is those bytes again, whole, once or more.</summary>
    private static bool Repeats(RomImage image, int size) {
        if (image.Length <= size || image.Length % size != 0) return false;
        var bytes = image.Bytes;
        for (var at = size; at < bytes.Length; at++) {
            if (bytes[at] != bytes[at % size]) return false;
        }
        return true;
    }

    /// <summary>Addresses in rising order as the ranges they make up.</summary>
    private static List<ByteRange> Ranges(List<int> addresses) {
        var ranges = new List<ByteRange>();
        foreach (var at in addresses) {
            if (ranges.Count > 0 && ranges[^1].End == at) ranges[^1] = ranges[^1] with { End = at + 1 };
            else ranges.Add(new ByteRange(at, at + 1));
        }
        return ranges;
    }
}
