using HRE.Build;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>A test that runs the assembler; skipped when it cannot be found.</summary>
public sealed class AssemblerFactAttribute : FactAttribute {
    public AssemblerFactAttribute(params string[] requiredInWorkspace) {
        if (Tools.Assembler is null) {
            Skip = "the rasm66k assembler was not found (set HRE_RASM66K)";
            return;
        }
        var missing = requiredInWorkspace.Select(r => Path.Combine(Workspace.Root, r)).FirstOrDefault(p => !File.Exists(p) && !Directory.Exists(p));
        if (missing is not null) Skip = $"not in the workspace: {missing}";
    }
}

internal static class Tools {
    /// <summary>The assembler: wherever <see cref="Rasm66kTool.Locate"/> finds it, or its build output in the workspace.</summary>
    public static Rasm66kTool? Assembler { get; } = Rasm66kTool.Locate() ?? InWorkspace();

    private static Rasm66kTool? InWorkspace() {
        var path = Path.Combine(Workspace.Root, "rasm66k", "target", "release", OperatingSystem.IsWindows() ? "rasm66k.exe" : "rasm66k");
        return File.Exists(path) ? new Rasm66kTool(path) : null;
    }
}

public class DiagnosticsTests {
    [Fact]
    public void ReadsJsonDiagnostics() {
        var diagnostics = Rasm66kTool.ParseDiagnostics("""
            [ { "col": 9, "file": "main.asm", "line": 2, "message": "unexpected identifier `FOO` (missing `:`?)", "severity": "error" } ]
            """);
        Assert.Equal([new Diagnostic("main.asm", 2, 9, DiagnosticSeverity.Error, "unexpected identifier `FOO` (missing `:`?)")], diagnostics);
    }

    [Fact]
    public void ReadsTextDiagnostics() {
        var diagnostics = Rasm66kTool.ParseDiagnostics("src/a.asm:12:3: warning: label is never used\r\nsomething unexpected\n");
        Assert.Equal([
            new Diagnostic("src/a.asm", 12, 3, DiagnosticSeverity.Warning, "label is never used"),
            new Diagnostic("", 0, 0, DiagnosticSeverity.Error, "something unexpected"),
        ], diagnostics);
        Assert.Empty(Rasm66kTool.ParseDiagnostics("  \n"));
        Assert.Equal("src/a.asm:12:3: warning: label is never used", diagnostics[0].ToString());
    }

    [Fact]
    public void TheAssemblerIsLookedForInThreePlaces() {
        var name = OperatingSystem.IsWindows() ? "rasm66k.exe" : "rasm66k";
        var folder = Directory.CreateTempSubdirectory("hre_locate_").FullName;
        var before = Environment.GetEnvironmentVariable("HRE_RASM66K");
        try {
            var chosen = Path.Combine(folder, name);
            Environment.SetEnvironmentVariable("HRE_RASM66K", chosen);
            var candidates = Rasm66kTool.Candidates();
            Assert.Equal(chosen, candidates[0]);
            Assert.Equal(Path.Combine(AppContext.BaseDirectory, name), candidates[1]);
            var onPath = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(onPath.Select(dir => Path.Combine(dir, name)), candidates.Skip(2));

            Environment.SetEnvironmentVariable("HRE_RASM66K", "  ");
            Assert.Equal(Path.Combine(AppContext.BaseDirectory, name), Rasm66kTool.Candidates()[0]);
        } finally {
            Environment.SetEnvironmentVariable("HRE_RASM66K", before);
            Directory.Delete(folder, true);
        }
    }

    /// <summary>
    /// A stand-in for the assembler that never ends and holds a file open while it runs (a command
    /// script that loops inside the command interpreter itself, so no other program holds it). Once
    /// a cancelled run has returned, the file can be deleted at once: the program was waited for.
    /// </summary>
    [Fact]
    public async Task ACancelledRunReturnsOnlyOnceTheAssemblerHasLetGoOfItsFiles() {
        if (!OperatingSystem.IsWindows()) return;
        var folder = Directory.CreateTempSubdirectory("hre_cancel_").FullName;
        try {
            var held = Path.Combine(folder, "held.txt");
            var script = Path.Combine(folder, "never-ends.cmd");
            File.WriteAllText(script, "@(for /l %%i in (0,0,1) do @cd .) >\"%~dp0held.txt\"\r\n");
            using var cancel = new CancellationTokenSource();
            var run = new Rasm66kTool(script).AssembleAsync(Path.Combine(folder, "main.asm"), Path.Combine(folder, "out.bin"), Path.Combine(folder, "out.map.json"), new Dictionary<string, long>(), 0x8000, cancel.Token);
            Assert.True(SpinWait.SpinUntil(() => File.Exists(held), TimeSpan.FromSeconds(10)), "the stand-in did not start");
            await cancel.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(TimeSpan.FromSeconds(10)));
            File.Delete(held);
            Assert.False(File.Exists(held));
        } finally {
            TempFolders.Delete(folder);
        }
    }
}

[Trait("Category", "Tools")]
public class BuildTests {
    [AssemblerFact]
    public async Task BuildsTheMiniProject() {
        var project = Project.Open(Fixtures.CopyMiniProject("build"));
        var result = await ProjectBuilder.BuildAsync(project, Tools.Assembler!);
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics));
        Assert.Empty(result.Problems);
        var image = result.Image!;
        Assert.Equal(0x8000, image.Length);
        Assert.True(Checksum.IsValid(image));
        Assert.Equal(new byte[] { 10, 20, 30, 40, 50, 60 }, image.Bytes.Slice(0x100, 6).ToArray());
        Assert.Equal(image.Bytes.ToArray(), File.ReadAllBytes(project.OutputPath));

        Assert.Equal(2, result.Defs.Count);
        var fuel = result.Defs[0];
        Assert.Equal(0x100, fuel.Offset);
        Assert.Equal([1000f, 2000f], ParamAccess.AxisValues(image, fuel.RowAxis, 2));
        Assert.Equal([30f, 60f, 90f], ParamAccess.AxisValues(image, fuel.ColAxis, 3));
        Assert.Equal(8200, image.Word(result.Defs[1].Offset));
        Assert.Equal(45f, TableMath.Lookup(image, fuel, 2000, 45));
    }

    [AssemblerFact]
    public async Task FeatureFlagsChangeTheAssembledCode() {
        var project = Project.Open(Fixtures.CopyMiniProject("flags"));
        var on = await ProjectBuilder.BuildAsync(project, Tools.Assembler!);
        var feature = (int)on.Map!.Get("feat_x")!.Value;
        Assert.Equal(new byte[] { 0x11, 0x22, 0x33, 0x44 }, on.Image!.Bytes.Slice(feature, 4).ToArray());

        project.SetFlag("FEATURE_X", false);
        var off = await ProjectBuilder.BuildAsync(project, Tools.Assembler!);
        Assert.True(off.Succeeded, string.Join("\n", off.Diagnostics));
        Assert.Equal(new byte[] { 0xFF, 0xFF, 0xFF }, off.Image!.Bytes.Slice(feature + 1, 3).ToArray());
        Assert.True(Checksum.IsValid(off.Image));

        // Only the feature's four bytes and the checksum byte differ.
        var differing = Enumerable.Range(0, 0x8000).Where(at => on.Image.Bytes[at] != off.Image.Bytes[at]).ToList();
        Assert.All(differing, at => Assert.True(at >= feature && at < feature + 4 || at == 0x7FFF, $"unexpected difference at 0x{at:X4}"));
        Assert.Contains("FEATURE_X EQU 1", File.ReadAllLines(Path.Combine(project.Root, "config.inc")));
    }

    /// <summary>Each datalog protocol assembles its own routine at the same place, and nothing else moves.</summary>
    [AssemblerFact]
    public async Task TheDatalogProtocolChoosesTheAssembledRoutine() {
        var project = Project.Open(Fixtures.CopyMiniProject("protocol"));
        var images = new Dictionary<string, RomImage>();
        foreach (var choice in project.Manifest.Options[0].Choices) {
            project.SetChoice(ProjectManifest.DatalogProtocolKey, choice.Name);
            var result = await ProjectBuilder.BuildAsync(project, Tools.Assembler!);
            Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics));
            Assert.Equal(0x80, (int)result.Map!.Get("serial_rx")!.Value);
            Assert.True(Checksum.IsValid(result.Image!));
            images[choice.Name] = result.Image!;
        }
        Assert.Equal(new byte[] { 0x51, 0x70, 0x51, 0x70 }, images["stock"].Bytes.Slice(0x80, 4).ToArray());
        Assert.Equal(new byte[] { 0xE1, 0xC7, 0xE1, 0xC7 }, images["ectune"].Bytes.Slice(0x80, 4).ToArray());
        Assert.Equal(new byte[] { 0xC2, 0xD2, 0xC2, 0xD2 }, images["crome-qd2"].Bytes.Slice(0x80, 4).ToArray());

        // Only the routine's four bytes and the checksum byte differ from the stock build.
        foreach (var name in new[] { "ectune", "crome-qd2" }) {
            var differing = Enumerable.Range(0, 0x8000).Where(at => images["stock"].Bytes[at] != images[name].Bytes[at]).ToList();
            Assert.All(differing, at => Assert.True(at >= 0x80 && at < 0x84 || at == 0x7FFF, $"unexpected difference at 0x{at:X4}"));
        }
        // Building reads the choice from the project in memory: the file is written on save.
        Assert.Contains("DATALOG_PROTOCOL EQU 0 ; stock", File.ReadAllLines(Path.Combine(project.Root, "config.inc")));
    }

    [AssemblerFact]
    public async Task OverlayEditsAreAppliedAndRecoveredByDiff() {
        var project = Project.Open(Fixtures.CopyMiniProject("overlay"));
        project.Overlay = new Overlay([new OverlayEdit("tbl_fuel", 4, 99), new OverlayEdit("rev_limit", 1, 0x10)]);
        var result = await ProjectBuilder.BuildAsync(project, Tools.Assembler!);
        Assert.True(result.Succeeded);
        Assert.Equal(99, result.Image!.Bytes[0x104]);
        Assert.Equal(50, result.Assembled!.Bytes[0x104]);
        Assert.True(Checksum.IsValid(result.Image));
        Assert.Equal(project.Overlay.Edits, OverlayOps.FromDiff(result.Assembled, result.Image, result.Defs, 0x7FFF).Edits);
    }

    [AssemblerFact]
    public async Task SourceErrorsAndBadOverlaysAreReported() {
        var dir = Fixtures.CopyMiniProject("errors");
        var project = Project.Open(dir);
        project.Overlay = new Overlay([new OverlayEdit("no_such_symbol", 0, 1)]);
        var badOverlay = await ProjectBuilder.BuildAsync(project, Tools.Assembler!);
        Assert.False(badOverlay.Succeeded);
        Assert.Contains("overlay refers to unknown symbol `no_such_symbol`", badOverlay.Problems);
        Assert.NotNull(badOverlay.Assembled);

        File.AppendAllText(Path.Combine(dir, "main.asm"), "\n                FOO BAR\n");
        var badSource = await ProjectBuilder.BuildAsync(Project.Open(dir), Tools.Assembler!);
        Assert.False(badSource.Succeeded);
        var error = Assert.Single(badSource.Diagnostics);
        Assert.Equal(("main.asm", DiagnosticSeverity.Error), (error.File, error.Severity));
        Assert.True(error.Line > 1);
    }

    [AssemblerFact]
    public async Task MissingAssemblerIsABuildToolError() {
        var project = Project.Open(Fixtures.CopyMiniProject("notool"));
        await Assert.ThrowsAsync<BuildToolException>(() => ProjectBuilder.BuildAsync(project, new Rasm66kTool(Path.Combine(project.Root, "no-such-assembler.exe"))));
    }

    /// <summary>The P28-230 source project rebuilds the stock ROM byte for byte.</summary>
    [AssemblerFact]
    public async Task P28ProjectBuildsToItsBaseHash() {
        // Build a copy so the workspace project's build folder is left alone.
        var copy = Path.Combine(Path.GetTempPath(), "hre_project_tests", $"p28_{Environment.ProcessId}");
        if (Directory.Exists(copy)) Directory.Delete(copy, recursive: true);
        CopyDirectory(Workspace.P28Base, copy);
        var project = Project.Open(copy);
        var result = await ProjectBuilder.BuildAsync(project, Tools.Assembler!);
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Concat<object>(result.Problems)));
        Assert.Empty(result.Problems);
        Assert.Equal(project.Manifest.BaseSha256, result.Image!.Sha256());
        Assert.Equal(7, result.Defs.Count);
    }

    /// <summary>
    /// The P28-230 project built with the HRE stream routine differs from the stock ROM only where
    /// the routine and its hooks are: the transmit vector, the two blocks of the factory serial
    /// routine, the baud rate and its check, the interrupt masks, and the checksum byte.
    /// </summary>
    [AssemblerFact]
    public async Task P28ProjectBuildsTheStreamRoutineInItsOwnPlaces() {
        var copy = Path.Combine(Path.GetTempPath(), "hre_project_tests", $"p28_places_{Environment.ProcessId}");
        if (Directory.Exists(copy)) Directory.Delete(copy, recursive: true);
        CopyDirectory(Workspace.P28Base, copy);
        var project = Project.Open(copy);
        Assert.Equal("stock", project.DatalogProtocol);
        var stock = await ProjectBuilder.BuildAsync(project, Tools.Assembler!);
        Assert.True(stock.Succeeded, string.Join("\n", stock.Diagnostics.Concat<object>(stock.Problems)));

        project.SetChoice(ProjectManifest.DatalogProtocolKey, "hre-stream");
        var stream = await ProjectBuilder.BuildAsync(project, Tools.Assembler!);
        Assert.True(stream.Succeeded, string.Join("\n", stream.Diagnostics.Concat<object>(stream.Problems)));
        Assert.Empty(stream.Problems);
        Assert.True(Checksum.IsValid(stream.Image!));

        (int From, int To)[] places = [
            (0x000C, 0x000D), (0x01FD, 0x02DC), (0x2565, 0x2565), (0x256B, 0x256B), (0x25A1, 0x2685), (0x3751, 0x3751), (0x375A, 0x375A),
            (0x37DB, 0x37DB), (0x380A, 0x380A), (0x38BA, 0x38BB), (0x38D5, 0x38D5), (0x4B20, 0x4B20), (0x7FFF, 0x7FFF),
        ];
        var differing = Enumerable.Range(0, project.Manifest.RomSize).Where(a => stock.Image!.Bytes[a] != stream.Image!.Bytes[a]).ToList();
        Assert.All(differing, a => Assert.Contains(places, p => a >= p.From && a <= p.To));
        Assert.All(places, p => Assert.Contains(differing, a => a >= p.From && a <= p.To));
        Assert.Equal(stock.Defs.Count, stream.Defs.Count);
    }

    internal static void CopyDirectory(string from, string to) {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var dir in Directory.GetDirectories(from)) {
            if (Path.GetFileName(dir) is not ("build" or ".git")) CopyDirectory(dir, Path.Combine(to, Path.GetFileName(dir)));
        }
    }
}
