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
        var ecu = Assert.Single(p28.Manifest.Ecus);
        Assert.Equal(("p28", 0L), (ecu.Id, ecu.Value));
        Assert.Empty(ecu.Open);
    }

    [Fact]
    public void ABasesFolderThatIsMissingHoldsNoBases() {
        var (bases, errors) = RomBases.LoadDirectory(Path.Combine(Path.GetTempPath(), "hre_no_such_bases"));
        Assert.Empty(bases);
        Assert.Empty(errors);
    }
}
