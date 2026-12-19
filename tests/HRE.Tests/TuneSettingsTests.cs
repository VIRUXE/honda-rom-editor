using HRE.App;

namespace HRE.Tests;

public sealed class TuneSettingsTests : IDisposable {
    private readonly List<string> made = [];

    private string NewFolder() {
        var root = Directory.CreateTempSubdirectory("hre_tunesettings_");
        made.Add(root.FullName);
        return root.FullName;
    }

    public void Dispose() {
        foreach (var folder in made) TempFolders.Delete(folder);
    }

    [Fact]
    public void TheEcuOfEachTuneIsRemembered() {
        var path = Path.Combine(NewFolder(), "settings.json");
        var settings = new AppSettings();
        settings.RememberEcu(@"C:\Tunes\Civic-p28.hre", "p28");
        settings.RememberEcu(@"C:\Tunes\Other.hre", "p30");
        Assert.True(SettingsFile.Save(path, settings));
        var read = SettingsFile.Load(path);
        Assert.Equal("p30", read.LastEcu);
        Assert.Equal("p28", read.EcuFor(@"C:\Tunes\Civic-p28.hre"));
        Assert.Equal("p28", read.EcuFor(@"c:\tunes\CIVIC-P28.HRE"));
        Assert.Null(read.EcuFor(@"C:\Tunes\Unknown.hre"));
    }

    [Fact]
    public void RememberingAnEcuPutsTheTuneFirstAndKeepsTheListShort() {
        var settings = new AppSettings();
        for (var i = 0; i <= AppSettings.MostTuneEcus; i++) settings.RememberEcu($@"C:\Tunes\t{i}.hre", "p28");
        Assert.Equal(AppSettings.MostTuneEcus, settings.TuneEcus.Count);
        Assert.Equal($@"C:\Tunes\t{AppSettings.MostTuneEcus}.hre", settings.TuneEcus[0].Path);
        Assert.Null(settings.EcuFor(@"C:\Tunes\t0.hre"));
        settings.RememberEcu(@"C:\TUNES\T5.HRE", "p30");
        Assert.Equal(AppSettings.MostTuneEcus, settings.TuneEcus.Count);
        Assert.Equal(new TuneEcu(@"C:\TUNES\T5.HRE", "p30"), settings.TuneEcus[0]);
        Assert.Single(settings.TuneEcus, e => string.Equals(e.Path, @"C:\Tunes\t5.hre", StringComparison.OrdinalIgnoreCase));
        settings.RememberEcu(null, "p72");
        Assert.Equal("p72", settings.LastEcu);
        Assert.Equal(AppSettings.MostTuneEcus, settings.TuneEcus.Count);
    }

    [Fact]
    public void ADamagedListOfEcusIsMended() {
        var path = Path.Combine(NewFolder(), "settings.json");
        File.WriteAllText(path, """{ "TuneEcus": null, "LastEcu": "  " }""");
        var none = SettingsFile.Load(path);
        Assert.Empty(none.TuneEcus);
        Assert.Null(none.LastEcu);
        File.WriteAllText(path, """
            { "LastEcu": "p28", "TuneEcus": [
              { "Path": "a.hre", "Ecu": "p28" }, { "Path": "", "Ecu": "p28" }, { "Path": "b.hre", "Ecu": " " },
              { "Path": "A.HRE", "Ecu": "p30" }, { "Path": "c.hre", "Ecu": "p72" } ] }
            """);
        var mended = SettingsFile.Load(path);
        Assert.Equal([new TuneEcu("a.hre", "p28"), new TuneEcu("c.hre", "p72")], mended.TuneEcus);
        Assert.Equal("p28", mended.LastEcu);
    }

    [Fact]
    public void ANewBuildFolderIsInsideTheRootAndNotYetMade() {
        var root = NewFolder();
        var folder = BuildFolders.NewFolder(root);
        Assert.Equal(root, Path.GetDirectoryName(folder));
        Assert.False(Directory.Exists(folder));
        Assert.NotEqual(folder, BuildFolders.NewFolder(root));
        Assert.EndsWith(Path.Combine("HondaRomEditor", "builds"), BuildFolders.DefaultRoot);
    }

    [Fact]
    public void OldBuildFoldersAreCleanedUpAndNewOnesKept() {
        var root = NewFolder();
        var old = Directory.CreateDirectory(Path.Combine(root, "old")).FullName;
        var fresh = Directory.CreateDirectory(Path.Combine(root, "fresh")).FullName;
        File.WriteAllText(Path.Combine(old, "a.txt"), "x");
        Directory.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-3));
        Assert.Equal(1, BuildFolders.CleanUp(root, DateTime.UtcNow.AddDays(-1)));
        Assert.False(Directory.Exists(old));
        Assert.True(Directory.Exists(fresh));
        Assert.Equal(0, BuildFolders.CleanUp(Path.Combine(root, "missing"), DateTime.UtcNow));
        Assert.Equal(0, BuildFolders.CleanUp("", DateTime.UtcNow));
        Assert.Equal(0, BuildFolders.CleanUp("   ", DateTime.UtcNow));
        Assert.Equal(0, BuildFolders.CleanUp(null, DateTime.UtcNow));
    }

    [Fact]
    public void ATouchedFolderIsKeptByTheCleanUp() {
        var root = NewFolder();
        var folder = Directory.CreateDirectory(Path.Combine(root, "open")).FullName;
        Directory.SetLastWriteTimeUtc(folder, DateTime.UtcNow.AddDays(-3));
        BuildFolders.Touch(folder);
        Assert.Equal(0, BuildFolders.CleanUp(root, DateTime.UtcNow.AddDays(-1)));
        Assert.True(Directory.Exists(folder));
        BuildFolders.Touch(Path.Combine(root, "not made"));
        Assert.False(Directory.Exists(Path.Combine(root, "not made")));
    }

    [Fact]
    public void DeletingAFolderWithAFileInUseDoesNotThrow() {
        var folder = Directory.CreateDirectory(Path.Combine(NewFolder(), "build")).FullName;
        using (new FileStream(Path.Combine(folder, "held.bin"), FileMode.Create, FileAccess.ReadWrite, FileShare.None)) {
            BuildFolders.Delete(folder);
        }
        BuildFolders.Delete(folder);
        Assert.False(Directory.Exists(folder));
        BuildFolders.Delete(Path.Combine(folder, "never"));
    }

    [Fact]
    public void TheProgramFindsItsBasesAndEcus() {
        var context = AppStartup.LoadTunes(Workspace.RepositoryRoot);
        Assert.Contains(context.Bases, b => b.Id == "p28-230");
        foreach (var id in new[] { "p28", "p07-lean", "p30", "p72" }) Assert.Contains(context.Ecus, e => e.Id == id);
        Assert.Empty(context.Errors);
        Assert.NotEmpty(context.AssemblerPlaces);
        Assert.Equal(BuildFolders.DefaultRoot, context.BuildRoot);
    }
}
