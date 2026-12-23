using HRE.Definitions;

namespace HRE.Tests;

/// <summary>Whether a base builds for an ECU, and whether a tune is from an older base.</summary>
public sealed class EcuFitTests : IDisposable {
    private const string OneEcu = "[[ecus]]\nid = \"p28\"\nvalue = 0\n";

    private readonly List<string> made = [];

    public void Dispose() {
        foreach (var folder in made) TempFolders.Delete(folder);
    }

    private RomBase BaseWith(string ecusToml, int version = 1) {
        var temporary = Directory.CreateTempSubdirectory("hre_ecufit_");
        made.Add(temporary.FullName);
        var root = Path.Combine(temporary.FullName, "mybase");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "project.toml"),
            $"name = \"X\"\nentry = \"main.asm\"\nconfig = \"config.inc\"\ndefinitions = \"definitions.toml\"\noverlay = \"overlay.toml\"\noutput = \"x.bin\"\nrom_size = 32768\nversion = {version}\n{ecusToml}");
        File.WriteAllText(Path.Combine(root, "definitions.toml"), "");
        return RomBase.Open(root);
    }

    private static EcuDef Ecu(string id, params string[] differs) => new(id, id, "", false, null, [], differs);

    [Fact]
    public void AnEcuTheBaseBuildsForFits() {
        var fit = EcuFits.Of(BaseWith("[[ecus]]\nid = \"p28\"\nvalue = 0\n"), Ecu("p28"));
        Assert.Equal(FitState.Fits, fit.State);
        Assert.Empty(fit.Points);
    }

    [Fact]
    public void OpenPointsAreListed() {
        var fit = EcuFits.Of(BaseWith("[[ecus]]\nid = \"p30\"\nvalue = 1\nopen = [\"a\", \"b\"]\n"), Ecu("p30"));
        Assert.Equal(FitState.FitsWithOpenPoints, fit.State);
        Assert.Equal(["a", "b"], fit.Points);
    }

    [Fact]
    public void AnEcuTheBaseDoesNotListCannotBeBuiltAndSaysWhatDiffers() {
        var fit = EcuFits.Of(BaseWith("[[ecus]]\nid = \"p28\"\nvalue = 0\n"), Ecu("p72", "other driver"));
        Assert.Equal(FitState.CannotBuild, fit.State);
        Assert.Equal(["other driver"], fit.Points);
    }

    [Fact]
    public void AnEcuNobodyStudiedSaysSo() {
        var fit = EcuFits.Of(BaseWith("[[ecus]]\nid = \"p28\"\nvalue = 0\n"), Ecu("zz"));
        Assert.Equal(FitState.CannotBuild, fit.State);
        Assert.Equal(["Not studied yet."], fit.Points);
    }

    [Fact]
    public void ATuneFromAnOlderBaseIsOlder() {
        var b = BaseWith(OneEcu, 3);
        Assert.Equal(BaseAge.Older, b.AgeOf(new Tune { Base = "mybase", BaseVersion = 2 }));
        Assert.Equal(BaseAge.Same, b.AgeOf(new Tune { Base = "mybase", BaseVersion = 3 }));
        Assert.Equal(BaseAge.Newer, b.AgeOf(new Tune { Base = "mybase", BaseVersion = 4 }));
        Assert.Throws<ArgumentException>(() => b.AgeOf(new Tune { Base = "other", BaseVersion = 3 }));
    }

    [Fact]
    public void ABaseWithoutEcusCannotBeOpened() {
        var error = Assert.Throws<ProjectException>(() => BaseWith(""));
        Assert.Equal(ProjectErrorKind.Format, error.Kind);
        Assert.Contains("a base must list at least one ECU in [[ecus]]", error.Message);
    }

    [Fact]
    public void ABaseIsWrittenForItsFirstEcu() {
        var b = BaseWith("[[ecus]]\nid = \"p30\"\nvalue = 1\n[[ecus]]\nid = \"p28\"\nvalue = 0\n");
        Assert.Equal("p30", b.WrittenFor.Id);
        Assert.Equal(1, b.WrittenFor.Value);
    }

    [Fact]
    public void ARelativePathGivesABaseWithARootedFolder() {
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, Workspace.P28Base);
        Assert.False(Path.IsPathRooted(relative), "the test needs a relative path");
        var b = RomBase.Open(relative);
        Assert.True(Path.IsPathRooted(b.Root));
        Assert.True(Path.IsPathRooted(b.EntryPath));
        Assert.Equal(Path.GetFullPath(Workspace.P28Base), b.Root);
        Assert.Equal("p28-230", b.Id);
    }

    [Fact]
    public void TheP28BaseFitsTheP28AndBuildsForTheOtherBoardsWithOpenPoints() {
        var p28 = RomBase.Open(Workspace.P28Base);
        var (ecus, errors) = Ecus.LoadDirectory(Path.Combine(Workspace.RepositoryRoot, "ecus"));
        Assert.Empty(errors);
        Assert.Equal(FitState.Fits, EcuFits.Of(p28, ecus.Single(e => e.Id == "p28")).State);
        foreach (var id in new[] { "p07-lean", "p30", "p72" }) {
            var fit = EcuFits.Of(p28, ecus.Single(e => e.Id == id));
            Assert.Equal(FitState.FitsWithOpenPoints, fit.State);
            Assert.NotEmpty(fit.Points);
        }
        Assert.All(ecus, e => Assert.False(e.Tested, $"the ECU {e.Id} is marked as run on a real engine computer"));
    }
}
