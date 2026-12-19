using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>
/// The folder that holds this repository next to the ROM source projects and ROM images, which
/// are not part of the repository. Set <c>HRE_WORKSPACE</c> to point somewhere else.
/// </summary>
internal static class Workspace {
    /// <summary>The folder holding <c>HondaRomEditor.slnx</c>.</summary>
    public static string RepositoryRoot { get; } = FindRepository() ?? AppContext.BaseDirectory;

    public static string Root { get; } = Environment.GetEnvironmentVariable("HRE_WORKSPACE") ?? FindParentOfRepository();

    /// <summary>The P28-230 base the editor ships. Tests that save into it work on a copy.</summary>
    public static string P28Base => Path.Combine(RepositoryRoot, "bases", "p28-230");

    /// <summary>The stock ROM the base assembles to. It is outside the repository, which holds no ROM image.</summary>
    public static string P28Stock => Path.Combine(Root, "hondaecu", "test-roms", "hondabase", "ecu-roms", "37820-P28-L50.bin");

    private static string FindParentOfRepository() => Directory.GetParent(RepositoryRoot)?.FullName ?? RepositoryRoot;

    private static string? FindRepository() {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent) {
            if (File.Exists(Path.Combine(dir.FullName, "HondaRomEditor.slnx"))) return dir.FullName;
        }
        return null;
    }
}

/// <summary>A test that needs files from the workspace; skipped when they are not there.</summary>
public sealed class WorkspaceFactAttribute : FactAttribute {
    public WorkspaceFactAttribute(params string[] required) {
        var missing = required.Select(r => Path.Combine(Workspace.Root, r)).FirstOrDefault(p => !File.Exists(p) && !Directory.Exists(p));
        if (missing is not null) Skip = $"not in the workspace: {missing}";
    }
}

[Trait("Category", "Corpus")]
public class WorkspaceTests {
    [WorkspaceFact("hondaecu/test-roms/hondabase/ecu-roms/37820-P28-L50.bin")]
    public void StockP28MatchesTheProjectBaseHashAndChecksum() {
        var p = Project.Open(Workspace.P28Base);
        var stock = new RomImage(File.ReadAllBytes(Workspace.P28Stock).AsSpan(0, p.Manifest.RomSize));
        Assert.Equal(p.Manifest.BaseSha256, stock.Sha256());
        Assert.True(Checksum.IsValid(stock));
        Assert.Same(stock, Checksum.Fix(stock));
    }
}
