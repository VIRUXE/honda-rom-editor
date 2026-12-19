using HRE.Build;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

[Trait("Category", "Tools")]
public sealed class TuneBuildTests : IDisposable {
    private readonly List<string> made = [];

    private const int EcuByte = 0x120;
    private const int ChecksumByte = 0x7FFF;

    private static string MiniBasePath => Path.Combine(AppContext.BaseDirectory, "fixtures", "minibase");

    /// <summary>A path inside a new temporary folder; the folder is deleted when the test is over, the path itself is not created.</summary>
    private string NewFolder(string name) {
        var root = Directory.CreateTempSubdirectory("hre_tune_");
        made.Add(root.FullName);
        return Path.Combine(root.FullName, name);
    }

    public void Dispose() {
        foreach (var folder in made) TempFolders.Delete(folder);
    }

    private static Tune Untouched(RomBase romBase) => new() { Base = romBase.Id, BaseVersion = romBase.Manifest.Version };

    private static async Task<BuildResult> Build(RomBase romBase, Tune tune, string ecu, string folder) {
        var result = await TuneBuilder.BuildAsync(romBase, tune, ecu, Tools.Assembler!, folder);
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Concat<object>(result.Problems)));
        return result;
    }

    [AssemblerFact]
    public async Task ATuneWithNothingChangedBuildsTheBase() {
        var romBase = RomBase.Open(MiniBasePath);
        var folder = NewFolder("plain");
        var built = await Build(romBase, Untouched(romBase), "a", folder);
        Assert.Empty(built.Problems);
        Assert.True(Checksum.IsValid(built.Image!));

        // The same source assembled directly, with the defaults of the manifest and the first ECU.
        var defines = new Dictionary<string, long> { ["ECU"] = 0, ["FEATURE_X"] = 1, ["DATALOG_PROTOCOL"] = 0 };
        var direct = Path.Combine(folder, "direct.bin");
        var assembled = await Tools.Assembler!.AssembleAsync(romBase.EntryPath, direct, Path.Combine(folder, "direct.map.json"), defines, romBase.Manifest.RomSize);
        Assert.True(assembled.Succeeded);
        var expected = Checksum.Fix(RomImage.Load(direct));
        Assert.Equal(expected.Bytes.ToArray(), built.Image!.Bytes.ToArray());
        Assert.Equal(built.Image.Bytes.ToArray(), File.ReadAllBytes(Path.Combine(folder, "minibase.bin")));
        Assert.True(File.Exists(Path.Combine(folder, "minibase.map.json")));
        Assert.Equal(2, built.Defs.Count);
    }

    [AssemblerFact]
    public async Task TheEcuChoosesTheCode() {
        var romBase = RomBase.Open(MiniBasePath);
        var a = await Build(romBase, Untouched(romBase), "a", NewFolder("ecu_a"));
        var b = await Build(romBase, Untouched(romBase), "b", NewFolder("ecu_b"));
        Assert.Equal(0x11, a.Image!.Bytes[EcuByte]);
        Assert.Equal(0x22, b.Image!.Bytes[EcuByte]);
        var differing = Enumerable.Range(0, a.Image.Length).Where(at => a.Image.Bytes[at] != b.Image.Bytes[at]);
        Assert.Equal([EcuByte, ChecksumByte], differing);
        Assert.True(Checksum.IsValid(b.Image));
    }

    [AssemblerFact]
    public async Task PickingAnotherEcuAndBackGivesTheFirstImage() {
        var romBase = RomBase.Open(MiniBasePath);
        var tune = Untouched(romBase) with { Overlay = new Overlay([new OverlayEdit("tbl_fuel", 4, 99)]) };
        var first = await Build(romBase, tune, "a", NewFolder("back_1"));
        var other = await Build(romBase, tune, "b", NewFolder("back_2"));
        var again = await Build(romBase, tune, "a", NewFolder("back_3"));
        Assert.Equal(first.Image!.Bytes.ToArray(), again.Image!.Bytes.ToArray());
        Assert.NotEqual(first.Image.Bytes.ToArray(), other.Image!.Bytes.ToArray());
        foreach (var built in new[] { first, other, again }) {
            Assert.Equal(99, built.Image!.Bytes[0x104]);
            Assert.Equal(50, built.Assembled!.Bytes[0x104]);
        }
    }

    [AssemblerFact]
    public async Task AFeatureOfTheTuneOverridesTheDefault() {
        var romBase = RomBase.Open(MiniBasePath);
        var on = await Build(romBase, Untouched(romBase), "a", NewFolder("feature_on"));
        var feature = (int)on.Map!.Get("feat_x")!.Value;
        Assert.Equal(new byte[] { 0x11, 0x22, 0x33, 0x44 }, on.Image!.Bytes.Slice(feature, 4).ToArray());

        var tune = Untouched(romBase) with { Features = new Dictionary<string, bool> { ["FEATURE_X"] = false } };
        var off = await Build(romBase, tune, "a", NewFolder("feature_off"));
        Assert.Equal(new byte[] { 0xFF, 0xFF, 0xFF }, off.Image!.Bytes.Slice(feature + 1, 3).ToArray());
        Assert.True(Checksum.IsValid(off.Image));
        var differing = Enumerable.Range(0, on.Image.Length).Where(at => on.Image.Bytes[at] != off.Image.Bytes[at]);
        Assert.All(differing, at => Assert.True(at >= feature && at < feature + 4 || at == ChecksumByte, $"unexpected difference at 0x{at:X4}"));
    }

    [AssemblerFact]
    public async Task AnOptionOfTheTuneChoosesTheRoutine() {
        var romBase = RomBase.Open(MiniBasePath);
        var tune = Untouched(romBase) with { Options = new Dictionary<string, string> { ["DATALOG_PROTOCOL"] = "second" } };
        var built = await Build(romBase, tune, "a", NewFolder("option"));
        Assert.Equal(new byte[] { 0xE1, 0xC7, 0xE1, 0xC7 }, built.Image!.Bytes.Slice(0x80, 4).ToArray());
    }

    [AssemblerFact]
    public async Task ASettingTheBaseLacksIsReportedAndTheRomIsStillBuilt() {
        var romBase = RomBase.Open(MiniBasePath);
        var tune = Untouched(romBase) with {
            Features = new Dictionary<string, bool> { ["FEATURE_Z"] = false, ["FEATURE_Y"] = true },
            Options = new Dictionary<string, string> { ["SOME_OPTION"] = "fast" },
        };
        var built = await Build(romBase, tune, "a", NewFolder("lacks"));
        Assert.Equal([
            "This tune switches on FEATURE_Y, which this program does not have.",
            "This tune switches off FEATURE_Z, which this program does not have.",
            "This tune sets SOME_OPTION, which this program does not have.",
        ], built.Problems);
        Assert.True(Checksum.IsValid(built.Image!));
    }

    /// <summary>Everything a tune holds, as the text of its file: a copy by value, to compare after a build.</summary>
    private static string Contents(Tune tune) => TuneFile.Render(tune);

    [AssemblerFact]
    public async Task AnEditOnAMissingSymbolFailsWithTheReason() {
        var romBase = RomBase.Open(MiniBasePath);
        var tune = Untouched(romBase) with { Overlay = new Overlay([new OverlayEdit("no_such_symbol", 0, 1)]) };
        var before = Contents(tune);
        var result = await TuneBuilder.BuildAsync(romBase, tune, "a", Tools.Assembler!, NewFolder("missing_symbol"));
        Assert.False(result.Succeeded);
        Assert.Null(result.Image);
        Assert.Contains(result.Problems, p => p.Contains("no_such_symbol"));
        Assert.NotNull(result.Assembled);
        Assert.Equal(before, Contents(tune));
    }

    [AssemblerFact]
    public async Task AnEditPastTheEndOfTheRomFailsWithTheReason() {
        var romBase = RomBase.Open(MiniBasePath);
        var tune = Untouched(romBase) with { Overlay = new Overlay([new OverlayEdit("rev_limit", 0x8000, 1)]) };
        var before = Contents(tune);
        var result = await TuneBuilder.BuildAsync(romBase, tune, "a", Tools.Assembler!, NewFolder("past_the_end"));
        Assert.False(result.Succeeded);
        Assert.Null(result.Image);
        Assert.Contains(result.Problems, p => p.Contains("rev_limit"));
        Assert.NotNull(result.Assembled);
        Assert.Equal(before, Contents(tune));
    }

    [AssemblerFact]
    public async Task AFailedBuildLeavesNoOlderRomBehind() {
        var romBase = RomBase.Open(MiniBasePath);
        var folder = NewFolder("no_older_rom");
        var image = Path.Combine(folder, romBase.Id + ".bin");
        await Build(romBase, Untouched(romBase), "a", folder);
        Assert.True(File.Exists(image));

        var badEdit = Untouched(romBase) with { Overlay = new Overlay([new OverlayEdit("no_such_symbol", 0, 1)]) };
        var failedOverlay = await TuneBuilder.BuildAsync(romBase, badEdit, "b", Tools.Assembler!, folder);
        Assert.Null(failedOverlay.Image);
        Assert.False(File.Exists(image));

        await Build(romBase, Untouched(romBase), "a", folder);
        Assert.True(File.Exists(image));

        // A source that stops assembling: the same copy of the base with a broken line added.
        var source = NewFolder("no_older_rom_source");
        BuildTests.CopyDirectory(MiniBasePath, source);
        var copy = RomBase.Open(source);
        var out2 = Path.Combine(source, "out");
        await Build(copy, Untouched(copy), "a", out2);
        Assert.True(File.Exists(Path.Combine(out2, copy.Id + ".bin")));
        File.AppendAllText(Path.Combine(source, "main.asm"), "\n                FOO BAR\n");
        var failedSource = await TuneBuilder.BuildAsync(RomBase.Open(source), Untouched(copy), "a", Tools.Assembler!, out2);
        Assert.Null(failedSource.Image);
        Assert.False(File.Exists(Path.Combine(out2, copy.Id + ".bin")));
        Assert.False(File.Exists(Path.Combine(out2, copy.Id + ".map.json")));
    }

    [Fact]
    public void WhatTheBaseLacksIsListedInPlainWords() {
        var romBase = RomBase.Open(MiniBasePath);
        var tune = Untouched(romBase) with {
            Features = new Dictionary<string, bool> { ["FEATURE_FROM_THE_FUTURE"] = true },
            Options = new Dictionary<string, string> { ["NEW_OPTION"] = "x" },
        };
        Assert.Equal([
            "This tune switches on FEATURE_FROM_THE_FUTURE, which this program does not have.",
            "This tune sets NEW_OPTION, which this program does not have.",
        ], TuneBuilder.LackingSettings(romBase.Manifest, tune));
    }

    [AssemblerFact]
    public async Task ATuneFromANewerBaseIsRefused() {
        var romBase = RomBase.Open(MiniBasePath);
        Assert.Equal(2, romBase.Manifest.Version);
        var tune = Untouched(romBase) with { BaseVersion = 3 };
        var folder = NewFolder("newer_base");
        var error = await Assert.ThrowsAsync<HreFormatException>(() => TuneBuilder.BuildAsync(romBase, tune, "a", Tools.Assembler!, folder));
        Assert.Equal("This tune was made on version 3 of minibase, and this editor has version 2. Update the editor to open it.", error.Message);
        Assert.False(Directory.Exists(folder));
    }

    [AssemblerFact]
    public async Task ATuneFromAnOlderBaseStillBuilds() {
        var romBase = RomBase.Open(MiniBasePath);
        var tune = Untouched(romBase) with { BaseVersion = 1 };
        var built = await Build(romBase, tune, "a", NewFolder("older_base"));
        Assert.True(Checksum.IsValid(built.Image!));
    }

    [AssemblerFact]
    public async Task AnEcuTheBaseDoesNotListIsRefused() {
        var romBase = RomBase.Open(MiniBasePath);
        var folder = NewFolder("no_ecu");
        await Assert.ThrowsAsync<ArgumentException>(() => TuneBuilder.BuildAsync(romBase, Untouched(romBase), "p30", Tools.Assembler!, folder));
        Assert.False(Directory.Exists(folder));
    }

    [AssemblerFact]
    public async Task ATuneForAnotherBaseIsRefused() {
        var romBase = RomBase.Open(MiniBasePath);
        var tune = Untouched(romBase) with { Base = "somewhere-else" };
        await Assert.ThrowsAsync<ArgumentException>(() => TuneBuilder.BuildAsync(romBase, tune, "a", Tools.Assembler!, NewFolder("other_base")));
    }

    [AssemblerFact]
    public async Task AChoiceTheBaseDoesNotOfferIsRefused() {
        var romBase = RomBase.Open(MiniBasePath);
        var tune = Untouched(romBase) with { Options = new Dictionary<string, string> { ["DATALOG_PROTOCOL"] = "warp" } };
        var error = await Assert.ThrowsAsync<HreFormatException>(() => TuneBuilder.BuildAsync(romBase, tune, "a", Tools.Assembler!, NewFolder("bad_choice")));
        Assert.Equal("DATALOG_PROTOCOL is set to \"warp\", which this program does not offer.", error.Message);
    }

    [AssemblerFact]
    public async Task NothingIsWrittenIntoTheBase() {
        var copy = NewFolder("readonly_base");
        BuildTests.CopyDirectory(MiniBasePath, copy);
        try {
            foreach (var file in Directory.GetFiles(copy, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.ReadOnly);
            List<(string Path, DateTime Written)> Snapshot() => [.. Directory.EnumerateFileSystemEntries(copy, "*", SearchOption.AllDirectories)
                .Order(StringComparer.Ordinal).Select(p => (p, File.GetLastWriteTimeUtc(p)))];
            var before = Snapshot();

            var romBase = RomBase.Open(copy);
            var folder = Path.Combine(NewFolder("readonly_out"), "build ç folder");
            var built = await Build(romBase, Untouched(romBase), "b", folder);
            Assert.Equal(0x22, built.Image!.Bytes[EcuByte]);
            Assert.True(File.Exists(Path.Combine(folder, romBase.Id + ".bin")));
            Assert.True(File.Exists(Path.Combine(folder, romBase.Id + ".map.json")));
            Assert.Equal(before, Snapshot());
        } finally {
            foreach (var file in Directory.GetFiles(copy, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(copy, recursive: true);
        }
    }

    [AssemblerFact("hondaecu/test-roms/hondabase/ecu-roms/37820-P28-L50.bin")]
    public async Task TheP28TuneWithNothingChangedIsTheFactoryRom() {
        var p28 = RomBase.Open(Workspace.P28Base);
        var built = await Build(p28, Untouched(p28), "p28", NewFolder("p28"));
        Assert.Empty(built.Problems);
        Assert.Equal(p28.Manifest.BaseSha256, built.Image!.Sha256());
        var stock = File.ReadAllBytes(Workspace.P28Stock).AsSpan(0, p28.Manifest.RomSize);
        Assert.Equal(built.Image.Bytes.ToArray(), stock.ToArray());
    }
}
