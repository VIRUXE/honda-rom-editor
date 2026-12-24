using HRE.App;
using HRE.Build;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>
/// A ROM that is open, the program it can become a tune on, and what is found when the two are
/// compared: without a window, on the fake builds of <see cref="FakeTuneBuilds"/>, and on the
/// corpus with the assembler where both are there.
/// </summary>
public sealed class RomImportTests : IDisposable {
    private static readonly DefinitionPack[] Packs = [FakeTuneBuilds.MiniRomPack, FakeTuneBuilds.OtherRomPack, DefinitionPackTests.Mini()];

    private readonly List<string> made = [];

    private string NewFolder() {
        var root = Directory.CreateTempSubdirectory("hre_romimport_");
        made.Add(root.FullName);
        return root.FullName;
    }

    public void Dispose() {
        foreach (var folder in made) TempFolders.Delete(folder);
    }

    private static RomSession Session(RomImage image, string notes = "", IEnumerable<DefinitionPack>? packs = null) =>
        RomSession.Recognise(@"C:\roms\mine.bin", image, packs ?? Packs, notes)!;

    private static ImportTarget Target(TuneContext context) =>
        RomImports.BuildProgramAsync(context.Bases[0], context, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();

    private ImportReport Report(RomImage image, string notes = "") {
        var context = FakeTuneBuilds.ImportContext(NewFolder());
        return RomImports.Report(Session(image, notes), Target(context), Packs);
    }

    [Fact]
    public void ARomOfAKindTheProgramNamesCanBecomeATune() {
        var context = FakeTuneBuilds.ImportContext(NewFolder());
        var session = Session(FakeTuneBuilds.ProgramRom());
        Assert.Equal("mini-rom", session.Pack.Id);
        Assert.Null(RomImports.Bar(session, context));
        Assert.Same(context.Bases[0], RomImports.ProgramFor(session.Pack, context));
    }

    [Fact]
    public void EachReasonATuneCannotBeMadeIsToldApart() {
        var context = FakeTuneBuilds.ImportContext(NewFolder());
        var rom = FakeTuneBuilds.ProgramRom();
        var twin = FakeTuneBuilds.MiniRomPack with { Id = "twin", Name = "Twin" };
        var notNamed = Session(DefinitionPackTests.MiniRom());
        var twoKinds = Session(rom, packs: [FakeTuneBuilds.MiniRomPack, twin]);
        Assert.Single(twoKinds.OtherMatches);

        // No programs at all: nothing to make a tune on, whatever else holds.
        Assert.Equal(ImportBar.NoProgram, RomImports.Bar(twoKinds, TuneContext.None));
        // Which kind it is would be a guess, before anything is asked of the kind.
        Assert.Equal(ImportBar.FitsTwoKinds, RomImports.Bar(twoKinds, context with { Build = null }));
        Assert.Equal(ImportBar.KindNotTaken, RomImports.Bar(notNamed, context with { Build = null }));
        Assert.Null(RomImports.ProgramFor(notNamed.Pack, context));
        Assert.Equal(ImportBar.NoAssembler, RomImports.Bar(Session(rom), context with { Build = null }));

        // A kind of ROM of another size than the program's ROM is not one the program takes tables from.
        var otherSize = RomSession.Recognise("big.bin", new RomImage([.. rom.Bytes, .. new byte[0x8000]]), [FakeTuneBuilds.MiniRomPack with { RomSize = 0x10000 }])!;
        Assert.Equal(ImportBar.KindNotTaken, RomImports.Bar(otherSize, context));
    }

    [Fact]
    public void TheProgramIsBuiltWithNothingChangedAndItsFolderIsGone() {
        var folder = NewFolder();
        var context = FakeTuneBuilds.ImportContext(folder);
        var target = Target(context);
        Assert.Same(context.Bases[0], target.Base);
        Assert.Equal(0x40, target.Assembled[FakeTuneBuilds.TblFuel]);
        // Built for the ECU the program was written for.
        Assert.Equal(0x11, target.Assembled[FakeTuneBuilds.EcuByte]);
        Assert.Equal(["Fuel Map (Low Cam)", "Rev Limiter"], target.Defs.Select(d => d.Name));
        Assert.Equal(FakeTuneBuilds.TblFuel, target.Map.Get("tbl_fuel")!.Value);
        Assert.Empty(Directory.Exists(context.BuildRoot) ? Directory.GetFileSystemEntries(context.BuildRoot) : []);
    }

    [Fact]
    public void ABuildThatGivesNoImageIsToldAndItsFolderIsGone() {
        var context = FakeTuneBuilds.ImportContext(NewFolder());
        var result = new BuildResult { Problems = ["main.asm(3): unknown instruction"] };
        var noImage = context with {
            Build = (_, _, _, folder, _) => {
                Directory.CreateDirectory(folder);
                return Task.FromResult(result);
            },
        };
        var told = Assert.Throws<ImportBuildException>(() => Target(noImage));
        Assert.Same(result, told.Result);
        Assert.Empty(Directory.GetFileSystemEntries(context.BuildRoot));

        var thrown = new HreFormatException("the program's settings do not fit");
        var throws = context with { Build = (_, _, _, _, _) => throw thrown };
        var wrapped = Assert.Throws<ImportBuildException>(() => Target(throws));
        Assert.Same(thrown, wrapped.InnerException);
        Assert.Null(wrapped.Result);

        // Stopping is not a build that went wrong.
        var stopped = context with { Build = (_, _, _, _, cancel) => Task.FromCanceled<BuildResult>(new CancellationToken(true)) };
        Assert.ThrowsAny<OperationCanceledException>(() => Target(stopped));
        Assert.Throws<InvalidOperationException>(() => Target(context with { Build = null }));
    }

    [Fact]
    public void ARomThatIsTheProgramsOwnBecomesATuneWithNothingChanged() {
        var report = Report(FakeTuneBuilds.ProgramRom());
        Assert.Equal("mine.bin", report.FileName);
        Assert.Equal(("mini-rom", "minibase"), (report.Pack.Id, report.Base.Id));
        Assert.Equal(new Tune { Base = "minibase", BaseVersion = 2 }, report.Tune);
        Assert.Equal((2, 3), (report.Carried, report.Known));
        Assert.Equal(WholeCheck.Same, report.Whole);
        Assert.Empty(report.DifferentHere);
        Assert.Equal(1, report.SameHere);
        Assert.Equal(0, report.OtherBytes);
        Assert.False(report.HasNotes);
        Assert.Empty(report.AddOnsOn);
    }

    [Fact]
    public void ARomWithOneCellChangedGivesOneChangedValueAndIsTheSameRom() {
        var report = Report(Checksum.Fix(FakeTuneBuilds.ProgramRom().With(FakeTuneBuilds.TblFuel + 1, 0x99)));
        Assert.Equal([new OverlayEdit("tbl_fuel", 1, 0x99)], report.Tune.Overlay.Edits);
        Assert.Equal(WholeCheck.Same, report.Whole);
        Assert.Equal(2, report.Carried);
    }

    [Fact]
    public void ARomWithAWrongChecksumIsTheSameRomButForItsChecksum() {
        var report = Report(FakeTuneBuilds.ProgramRom().With(FakeTuneBuilds.TblFuel + 1, 0x99));
        Assert.Equal([new OverlayEdit("tbl_fuel", 1, 0x99)], report.Tune.Overlay.Edits);
        Assert.Equal(WholeCheck.SameButChecksum, report.Whole);
        Assert.Equal(0, report.OtherBytes);
    }

    [Fact]
    public void ADifferenceInATableTheProgramLacksIsNamed() {
        var report = Report(Checksum.Fix(FakeTuneBuilds.ProgramRom().With(FakeTuneBuilds.IdleTrim, 0x12)));
        Assert.Empty(report.Tune.Overlay.Edits);
        Assert.Equal(WholeCheck.Differs, report.Whole);
        Assert.Equal(["Idle Trim"], report.DifferentHere.Select(d => d.Name));
        Assert.Equal(0, report.SameHere);
        Assert.Equal(0, report.OtherBytes);
        Assert.Empty(report.OtherRanges);
    }

    [Fact]
    public void ADifferenceOutsideEveryTableIsCountedAndItsPlaceKept() {
        var report = Report(Checksum.Fix(FakeTuneBuilds.ProgramRom().With([(0x400, 1), (0x401, 2), (0x500, 3), (FakeTuneBuilds.TblFuel, 0x77)])));
        Assert.Equal([new OverlayEdit("tbl_fuel", 0, 0x77)], report.Tune.Overlay.Edits);
        Assert.Equal(WholeCheck.Differs, report.Whole);
        Assert.Equal(3, report.OtherBytes);
        Assert.Equal([new ByteRange(0x400, 0x402), new ByteRange(0x500, 0x501)], report.OtherRanges);
        Assert.Empty(report.DifferentHere);
        Assert.Equal(1, report.SameHere);
    }

    [Fact]
    public void ARomOfAnotherKindIsNotComparedAsAWhole() {
        var rom = Checksum.Fix(FakeTuneBuilds.ProgramRom().With([(FakeTuneBuilds.EcuByte, 0x33), (FakeTuneBuilds.TblFuel + 2, 0x55), (0x400, 9)]));
        var report = Report(rom);
        Assert.Equal("other-rom", report.Pack.Id);
        Assert.Equal(WholeCheck.AnotherKind, report.Whole);
        Assert.Equal([new OverlayEdit("tbl_fuel", 2, 0x55)], report.Tune.Overlay.Edits);
        // Byte for byte nothing is said of a ROM that runs another program.
        Assert.Equal(0, report.OtherBytes);
        Assert.Empty(report.OtherRanges);
        Assert.Empty(report.DifferentHere);
        Assert.Equal(0, report.SameHere);
        Assert.Equal(["Idle Trim"], report.Plan.NotInProgram.Select(d => d.Name));
    }

    [Fact]
    public void TheNotesOfTheRomGoIntoTheTune() {
        var report = Report(FakeTuneBuilds.ProgramRom(), "Dyno day.\r\nLean at the top.");
        Assert.True(report.HasNotes);
        Assert.Equal("Dyno day.\nLean at the top.", report.Tune.Notes);
    }

    [Fact]
    public void AddOnsThatAreOnAreListed() {
        var report = Report(Checksum.Fix(FakeTuneBuilds.ProgramRom().With(FakeTuneBuilds.AddOnByte, 0x01)));
        Assert.Equal(["Quick start"], report.AddOnsOn);
        // An add-on is a change to the program of the ROM: it is among the other differences, not in the tune.
        Assert.Empty(report.Tune.Overlay.Edits);
        Assert.Equal(1, report.OtherBytes);
    }

    [Fact]
    public void OnlyTheRomItselfIsRead() {
        var rom = FakeTuneBuilds.ProgramRom().With(FakeTuneBuilds.TblFuel, 0x77);
        var longer = new RomImage([.. Checksum.Fix(rom).Bytes, 1, 2, 3, 4]);
        var report = Report(longer);
        Assert.Equal(WholeCheck.Same, report.Whole);
        Assert.Equal([new OverlayEdit("tbl_fuel", 0, 0x77)], report.Tune.Overlay.Edits);
    }

    [Fact]
    public void WhatAFileHoldsAfterTheRomIsToldApart() {
        var rom = Checksum.Fix(FakeTuneBuilds.ProgramRom());
        Assert.Equal((0, false), (Report(rom).Beyond, Report(rom).BeyondRepeats));
        var twice = Report(new RomImage([.. rom.Bytes, .. rom.Bytes]));
        Assert.Equal((WholeCheck.Same, 0x8000, true), (twice.Whole, twice.Beyond, twice.BeyondRepeats));
        var more = Report(new RomImage([.. rom.Bytes, 1, 2, 3, 4]));
        Assert.Equal((WholeCheck.Same, 4, false), (more.Whole, more.Beyond, more.BeyondRepeats));
        // The ROM again but for one byte is not a copy of it.
        var almost = Report(new RomImage([.. rom.Bytes, .. rom.With(0x400, 0x42).Bytes]));
        Assert.Equal((0x8000, false), (almost.Beyond, almost.BeyondRepeats));
    }

    [Fact]
    public void TheReportIsOfTheRomAsItIsOnScreen() {
        var context = FakeTuneBuilds.ImportContext(NewFolder());
        var target = Target(context);
        var session = Session(FakeTuneBuilds.ProgramRom());
        Assert.Empty(RomImports.Report(session, target, Packs).Tune.Overlay.Edits);
        session.Document.Apply("Change a cell", [(FakeTuneBuilds.TblFuel + 3, 0x66)]);
        session.Document.SetNotes("Richer at idle.");
        var after = RomImports.Report(session, target, Packs);
        Assert.Equal([new OverlayEdit("tbl_fuel", 3, 0x66)], after.Tune.Overlay.Edits);
        Assert.Equal("Richer at idle.", after.Tune.Notes);
        // The checksum of a ROM that was changed on screen is not corrected until it is saved.
        Assert.Equal(WholeCheck.SameButChecksum, after.Whole);
    }

    // The corpus, with the assembler.

    private const string Corpus = "hondaecu/test-roms";
    private const string Stock = Corpus + "/hondabase/ecu-roms/37820-P28-L50.bin";
    private static readonly string[] Maps = ["Fuel Map (Low Cam)", "Fuel Map (High Cam)", "Ignition Map (Low Cam)", "Ignition Map (High Cam)"];

    private (TuneContext Context, ImportTarget Target, IReadOnlyList<DefinitionPack> Packs) Shipped() {
        var context = new TuneContext([RomBase.Open(Workspace.P28Base)], [], Path.Combine(NewFolder(), "builds")) { Build = TuneContext.With(Tools.Assembler!) };
        return (context, Target(context), ShippedPackTests.Packs());
    }

    private static RomSession Opened(string path, IReadOnlyList<DefinitionPack> packs) => Assert.IsType<OpenResult.Opened>(RomSession.Open(path, packs)).Session;

    [AssemblerFact(Stock)]
    [Trait("Category", "Corpus")]
    public void TheFactoryRomOfTheProgramBecomesATuneWithNothingChanged() {
        var (context, target, packs) = Shipped();
        var session = Opened(Workspace.P28Stock, packs);
        Assert.Null(RomImports.Bar(session, context));
        var report = RomImports.Report(session, target, packs);
        Assert.Equal(WholeCheck.Same, report.Whole);
        Assert.Empty(report.Tune.Overlay.Edits);
        Assert.Equal(Maps, report.Plan.Items.Where(i => i.Carried).Select(i => i.Name));
        Assert.All(report.Plan.Items.Where(i => i.Carried), i => Assert.Equal((200, 0, 0), (i.Values, i.Changed, i.ChangedSteps)));
        Assert.Empty(report.DifferentHere);
        Assert.Equal(0, report.OtherBytes);
    }

    [AssemblerFact(Stock)]
    [Trait("Category", "Corpus")]
    public async Task ATuneOfTheProgramsOwnRomWithChangedCellsAndStepsIsThatRomAgain() {
        var (context, target, packs) = Shipped();
        var stock = RomImage.Load(Workspace.P28Stock);
        // A fuel cell, an ignition cell, a column multiplier, a load step and an engine speed step of the low cam.
        var changed = Checksum.Fix(stock.With([(0x7032 + 57, 0x9A), (0x724E + 3, 0x40), (0x70FA + 4, 0x51), (0x7000 + 3, 0x72), (0x700A + 5, 0x55)]));
        var path = Path.Combine(NewFolder(), "changed.bin");
        changed.Save(path);

        var report = RomImports.Report(Opened(path, packs), target, packs);
        Assert.Equal(WholeCheck.Same, report.Whole);
        Assert.Equal(5, report.Tune.Overlay.Edits.Count);
        Assert.Equal(4, report.Carried);

        var built = await TuneBuilder.BuildAsync(context.Bases[0], report.Tune, "p28", Tools.Assembler!, Path.Combine(NewFolder(), "build"));
        Assert.True(built.Succeeded, string.Join("\n", built.Problems));
        Assert.Equal(changed.Bytes.ToArray(), built.Image!.Bytes.ToArray());
        // The file was only read.
        Assert.Equal(changed.Bytes.ToArray(), File.ReadAllBytes(path));
    }

    /// <summary>
    /// Every image of the two factory programs in the corpus, tunes made on them included: each of
    /// the four maps is carried over, or is not because it shares steps with one that differs, and
    /// what is carried over shows in the program the cells and the steps the image shows.
    /// </summary>
    [AssemblerFact(Stock, Corpus + "/hondabase/MANIFEST.tsv")]
    [Trait("Category", "Corpus")]
    public void EveryImageOfAKindTheProgramNamesCarriesItsMapsOverAsTheyAre() {
        var (context, target, packs) = Shipped();
        var named = context.Bases[0].Manifest.Imports;
        var images = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "fixtures", "corpus", "expected-packs.tsv"))
            .Select(line => line.Split('\t'))
            .Where(fields => fields.Length == 2 && named.Contains(fields[0]))
            .Select(fields => Path.Combine(Workspace.Root, Corpus, fields[1]))
            .ToList();
        Assert.True(images.Count >= 60, $"{images.Count} images of the kinds the program names");

        var whole = 0;
        foreach (var path in images) {
            var session = Opened(path, packs);
            Assert.Null(RomImports.Bar(session, context));
            var report = RomImports.Report(session, target, packs);
            var maps = report.Plan.Items.Where(i => Maps.Contains(i.Name)).ToList();
            Assert.Equal(4, maps.Count);
            Assert.All(maps, map => Assert.True(map.Refusal is null or ImportRefusal.SharedWith, $"{path}: {map.Name}: {map.Refusal}"));
            if (maps.All(m => m.Carried)) whole++;

            var tuned = OverlayOps.Apply(report.Tune.Overlay, target.Assembled, target.Map);
            foreach (var map in maps.Where(m => m.Carried)) {
                var theirs = session.Defs.Single(d => d.Name == map.Name);
                var mine = target.Defs.Single(d => d.Name == map.Name);
                var table = (ParamKind.Table)mine.Kind;
                for (var r = 0; r < table.Rows; r++) {
                    for (var c = 0; c < table.Cols; c++) Assert.Equal(ParamAccess.CellDisplay(session.Image, theirs, r, c), ParamAccess.CellDisplay(tuned, mine, r, c));
                }
                Assert.Equal(ParamAccess.AxisValues(session.Image, theirs.RowAxis, table.Rows), ParamAccess.AxisValues(tuned, mine.RowAxis, table.Rows));
                Assert.Equal(ParamAccess.AxisValues(session.Image, theirs.ColAxis, table.Cols), ParamAccess.AxisValues(tuned, mine.ColAxis, table.Cols));
            }
            // Everything else of the program is as it was.
            var covered = target.Defs.Where(d => Maps.Contains(d.Name)).SelectMany(d => d.Spans()).ToList();
            for (var at = 0; at < tuned.Length; at++) {
                if (!covered.Any(s => s.Contains(at))) Assert.Equal(target.Assembled[at], tuned[at]);
            }
        }
        Assert.Equal(images.Count, whole);
    }

    [AssemblerFact(Stock, Corpus + "/hondabase/ecu-roms/273stock.bin")]
    [Trait("Category", "Corpus")]
    public void AnImageOfAKindTheProgramDoesNotNameIsBarred() {
        var (context, _, packs) = Shipped();
        var session = Opened(Path.Combine(Workspace.Root, Corpus, "hondabase/ecu-roms/273stock.bin"), packs);
        Assert.Equal("obd1-p72", session.Pack.Id);
        Assert.Equal(ImportBar.KindNotTaken, RomImports.Bar(session, context));
    }
}
