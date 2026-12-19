using HRE.Build;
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

    [AssemblerFact("hondaecu/test-roms/hondabase/ecu-roms/37820-P28-L50.bin")]
    public async Task TheP28BaseAssemblesToTheFactoryRom() {
        var p28 = RomBase.Open(Workspace.P28Base);
        var temp = Path.Combine(Path.GetTempPath(), "hre_project_tests", $"base_{Environment.ProcessId}");
        Directory.CreateDirectory(temp);
        var defines = new Dictionary<string, long>(StringComparer.Ordinal) { [ProjectManifest.EcuKey] = 0 };
        foreach (var f in p28.Manifest.Features) defines[f.Key] = f.Default ? 1 : 0;
        foreach (var o in p28.Manifest.Options) defines[o.Key] = o.Choice(o.Default)!.Value;
        var output = Path.Combine(temp, "base.bin");
        var result = await Tools.Assembler!.AssembleAsync(p28.EntryPath, output, Path.Combine(temp, "base.map"), defines, p28.Manifest.RomSize);
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics));
        var image = File.ReadAllBytes(output).AsSpan(0, p28.Manifest.RomSize).ToArray();
        var sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(image));
        Assert.Equal(p28.Manifest.BaseSha256, sha);
        var stock = File.ReadAllBytes(Workspace.P28Stock).AsSpan(0, p28.Manifest.RomSize);
        Assert.Equal(sha, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(stock)));
    }
}
