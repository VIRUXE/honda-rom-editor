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
            Assert.IsType<AxisSpec.Fixed>(d.RowAxis);
            Assert.IsType<AxisSpec.Fixed>(d.ColAxis);
        });
    }

    [Fact]
    public void ABasesFolderThatIsMissingHoldsNoBases() {
        var (bases, errors) = RomBases.LoadDirectory(Path.Combine(Path.GetTempPath(), "hre_no_such_bases"));
        Assert.Empty(bases);
        Assert.Empty(errors);
    }
}
