using HRE.Build;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>The bases the editor ships in its <c>bases/</c> folder.</summary>
public class ShippedBaseTests {
    private static string Bases => Path.Combine(Workspace.RepositoryRoot, "bases");

    [Fact]
    public void TheBasesFolderHoldsTextOnly() {
        var stray = Directory.EnumerateFiles(Bases, "*", SearchOption.AllDirectories)
            .Where(f => Path.GetExtension(f) is not (".asm" or ".inc" or ".toml") && Path.GetFileName(f) != "README.md")
            .ToList();
        Assert.Empty(stray);
    }

    [Fact]
    public void EveryShippedBaseOpens() {
        var (bases, errors) = RomBases.LoadDirectory(Bases);
        Assert.Empty(errors);
        var p28 = Assert.Single(bases, b => b.Id == "p28-230");
        Assert.Equal(1, p28.Manifest.Version);
        Assert.Equal([("p28", 0L), ("p07-lean", 1L), ("p30", 2L), ("p72", 3L)], p28.Manifest.Ecus.Select(e => (e.Id, e.Value)));
        Assert.Empty(p28.Manifest.Ecus[0].Open);
        Assert.All(p28.Manifest.Ecus.Skip(1), e => Assert.NotEmpty(e.Open));
    }

    /// <summary>
    /// The emulator has no P30 or P72 board of its own: its boxes for them are a P28 board, with a
    /// knock board added for the P30. What was seen on it is said of a P28 board, never of the board
    /// the build is for.
    /// </summary>
    [Fact]
    public void WhatTheEmulatorShowedIsSaidOfTheBoardItModels() {
        var (bases, _) = RomBases.LoadDirectory(Bases);
        var (ecus, _) = Ecus.LoadDirectory(Path.Combine(Workspace.RepositoryRoot, "ecus"));
        var said = bases.SelectMany(b => b.Manifest.Ecus.SelectMany(e => e.Open)).Concat(ecus.SelectMany(e => e.Notices.Concat(e.Differs).Append(e.Doc)));
        Assert.All(said.Where(line => line.Contains("emulator", StringComparison.OrdinalIgnoreCase)), line => Assert.Contains("emulator of a P28 board", line));
    }

    [Fact]
    public void EveryEcuAShippedBaseListsHasAFile() {
        var (bases, errors) = RomBases.LoadDirectory(Bases);
        Assert.Empty(errors);
        var (ecus, ecuErrors) = Ecus.LoadDirectory(Path.Combine(Workspace.RepositoryRoot, "ecus"));
        Assert.Empty(ecuErrors);
        var known = ecus.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        Assert.NotEmpty(bases);
        foreach (var shipped in bases) {
            Assert.All(shipped.Manifest.Ecus, e => Assert.True(known.Contains(e.Id), $"the base {shipped.Id} lists the ECU {e.Id}, which has no file in ecus/"));
        }
    }

    [Fact]
    public void TheP28BaseTakesTablesFromTheTwoFactoryPrograms() {
        var (bases, _) = RomBases.LoadDirectory(Bases);
        Assert.Equal(["obd1-p30", "obd1-p28"], bases.Single(b => b.Id == "p28-230").Manifest.Imports);
    }

    [Fact]
    public void EveryKindOfRomAShippedBaseTakesTablesFromIsAShippedPack() {
        var (bases, _) = RomBases.LoadDirectory(Bases);
        var packs = ShippedPackTests.Packs();
        foreach (var shipped in bases) {
            Assert.All(shipped.Manifest.Imports, id => {
                var pack = Assert.Single(packs, p => p.Id == id);
                Assert.Equal(shipped.Manifest.RomSize, pack.RomSize);
            });
        }
    }

    /// <summary>
    /// A table of a ROM and a table of the program are paired by name, so in a kind of ROM a program
    /// takes tables from, a name both have is the same thing kept the same way: the same kind and
    /// size, the same unit, scale and cam, the same form of its steps and multipliers.
    /// </summary>
    [Fact]
    public void ANameAProgramSharesWithAKindOfRomItTakesTablesFromIsTheSameThing() {
        var (bases, _) = RomBases.LoadDirectory(Bases);
        var packs = ShippedPackTests.Packs();
        foreach (var shipped in bases) {
            var mine = shipped.Definitions.Params;
            foreach (var pack in shipped.Manifest.Imports.Select(id => packs.Single(p => p.Id == id))) {
                var shared = mine.Where(m => pack.Params.Any(t => t.Name == m.Name)).ToList();
                Assert.NotEmpty(shared);
                Assert.All(shared, m => {
                    var t = Assert.Single(pack.Params, t => t.Name == m.Name);
                    Assert.Equal((t.Kind, t.Rows, t.Cols, t.Unit, t.Scale, t.Bias, t.Vtec, t.Cell, t.Conversion), (m.Kind, m.Rows, m.Cols, m.Unit, m.Scale, m.Bias, m.Vtec, m.Cell, m.Conversion));
                    Assert.Equal(t.Multiplier?.Kind, m.Multiplier?.Kind);
                    Assert.Equal(Form(t.RowAxis), Form(m.RowAxis));
                    Assert.Equal(Form(t.ColAxis), Form(m.ColAxis));
                });
            }
        }

        static (string Label, AxisEncoding? Encoding, float Scale, float Bias) Form(AxisSpec? axis) => axis switch {
            AxisSpec.AtSymbol s => (s.Label, s.Encoding, s.Scale, s.Bias),
            AxisSpec.AtAddress a => (a.Label, a.Encoding, a.Scale, a.Bias),
            AxisSpec.Fixed f => (f.Label, null, 1f, 0f),
            _ => ("", null, 1f, 0f),
        };
    }

    [Fact]
    public void ABaseIsFoundByItsIdAndByNothingElse() {
        var (bases, _) = RomBases.LoadDirectory(Bases);
        Assert.Equal("p28-230", RomBases.Find(bases, "p28-230")?.Id);
        Assert.Null(RomBases.Find(bases, "P28-230"));
        Assert.Null(RomBases.Find(bases, "p28"));
        Assert.Null(RomBases.Find([], "p28-230"));
    }

    [Fact]
    public void OpensTheP28Project() {
        var p = Project.Open(Workspace.P28Base);
        Assert.Equal("P28-230", p.Manifest.Name);
        Assert.Equal(0x8000, p.Manifest.RomSize);
        Assert.Equal(64, p.Manifest.BaseSha256!.Length);
        Assert.Equal(["FEATURE_DTC_FREEZE_FRAME", "FEATURE_EVAP_PURGE"], p.Manifest.Features.Select(f => f.Key));
        Assert.All(p.Manifest.Features, f => Assert.True(p.Flags[f.Key]));
        // The datalog protocol: the factory routine, which stays the default, or the HRE stream.
        var protocol = Assert.Single(p.Manifest.Options);
        Assert.Equal(ProjectManifest.DatalogProtocolKey, protocol.Key);
        Assert.Equal(["stock", "hre-stream"], protocol.Choices.Select(c => c.Name));
        Assert.Equal("stock", protocol.Default);
        Assert.Equal("stock", p.DatalogProtocol);
        Assert.Equal(7, p.Definitions.Params.Count);
        Assert.Equal(4, p.Definitions.Params.Count(d => d.Kind == "table"));
        Assert.All(p.Definitions.Params.Where(d => d.Kind == "table"), d => {
            Assert.Equal<(RomValue, RomValue)>((20, 10), (d.Rows, d.Cols));
            // The steps are the ROM's own bytes, at their symbols, so they can be compared with another ROM's and changed.
            Assert.IsType<AxisSpec.AtSymbol>(d.RowAxis);
            Assert.Equal("load_steps", Assert.IsType<AxisSpec.AtSymbol>(d.ColAxis).Symbol);
        });
        Assert.Equal(["fuel_low_cam_multipliers", "fuel_high_cam_multipliers", null, null], p.Definitions.Params.Where(d => d.Kind == "table").Select(d => d.Multiplier?.Symbol));
    }

    /// <summary>
    /// A table of a tune looks as the same table of a ROM file does: the program, built with nothing
    /// changed, and its factory ROM read as the kind of ROM it is give the same four maps, in the
    /// same bytes, with the same numbers and the same steps.
    /// </summary>
    [AssemblerFact("hondaecu/test-roms/hondabase/ecu-roms/37820-P28-L50.bin")]
    [Trait("Category", "Corpus")]
    public async Task TheP28BaseShowsItsMapsAsTheKindOfRomItIsDoes() {
        var romBase = RomBase.Open(Workspace.P28Base);
        var folder = Directory.CreateTempSubdirectory("hre_shipped_").FullName;
        try {
            var built = await TuneBuilder.BuildAsync(romBase, new Tune { Base = romBase.Id, BaseVersion = romBase.Manifest.Version }, romBase.WrittenFor.Id, Tools.Assembler!, folder);
            Assert.True(built.Succeeded, string.Join("\n", built.Diagnostics.Concat<object>(built.Problems)));
            Assert.Empty(built.Problems);

            var stock = new RomImage(File.ReadAllBytes(Workspace.P28Stock).AsSpan(0, romBase.Manifest.RomSize));
            var pack = Assert.Single(DefinitionPacks.Identify(ShippedPackTests.Packs(), stock)).Pack;
            Assert.Equal("obd1-p30", pack.Id);
            var (packDefs, problems) = pack.Resolve(stock);
            Assert.Empty(problems);

            var maps = built.Defs.Where(d => d.Kind is ParamKind.Table).ToList();
            Assert.Equal(4, maps.Count);
            foreach (var mine in maps) {
                var theirs = Assert.Single(packDefs, d => d.Name == mine.Name);
                var table = (ParamKind.Table)mine.Kind;
                Assert.Equal(theirs.Kind, mine.Kind);
                Assert.Equal((theirs.Category, theirs.Doc, theirs.Unit, theirs.Vtec), (mine.Category, mine.Doc, mine.Unit, mine.Vtec));
                Assert.Equal(theirs.Spans().OrderBy(s => s.Start), mine.Spans().OrderBy(s => s.Start));
                for (var r = 0; r < table.Rows; r++) {
                    for (var c = 0; c < table.Cols; c++) Assert.Equal(ParamAccess.CellDisplay(stock, theirs, r, c), ParamAccess.CellDisplay(built.Image!, mine, r, c));
                }
                Assert.Equal(ParamAccess.AxisValues(stock, theirs.RowAxis, table.Rows), ParamAccess.AxisValues(built.Image!, mine.RowAxis, table.Rows));
                Assert.Equal(ParamAccess.AxisValues(stock, theirs.ColAxis, table.Cols), ParamAccess.AxisValues(built.Image!, mine.ColAxis, table.Cols));
                Assert.Equal((theirs.RowAxis.Label, theirs.ColAxis.Label), (mine.RowAxis.Label, mine.ColAxis.Label));
                // Every part of a map has a name of the program's, so a changed value can be kept under it.
                Assert.NotNull(mine.Symbol);
                Assert.NotNull(mine.RowAxis.Symbol);
                Assert.NotNull(mine.ColAxis.Symbol);
                if (mine.Multiplier is { } multiplier) Assert.NotNull(multiplier.Symbol);
            }
        } finally {
            TempFolders.Delete(folder);
        }
    }

    [Fact]
    public void ABasesFolderThatIsMissingHoldsNoBases() {
        var (bases, errors) = RomBases.LoadDirectory(Path.Combine(Path.GetTempPath(), "hre_no_such_bases"));
        Assert.Empty(bases);
        Assert.Empty(errors);
    }
}
