using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using HRE.Build;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>The P28-230 base built for the P07 / P1G board against the same base built for the P28.</summary>
[Trait("Category", "Tools")]
public sealed partial class P07BuildTests {
    /// <summary>The checksum byte, the only byte every build is allowed to differ in.</summary>
    private const int ChecksumByte = 0x7FFF;

    /// <summary>The start of the free run that holds the P07 code, and its end (the first byte after it).</summary>
    private const int BlockStart = 0x789A;
    private const int BlockEnd = 0x7A3E;

    /// <summary>A range of addresses the P07 build is allowed to change.</summary>
    internal readonly record struct Place(int First, int Last, string Name);

    /// <summary>Every place where the P07 build differs from the P28 build. Each task adds its own.</summary>
    internal static readonly IReadOnlyList<Place> Places = [
        new(0x220E, 0x2212, "starter at restart"),
        new(0x22FC, 0x22FF, "P4IO"),
        new(0x3868, 0x386B, "P4IO self-test"),
        new(0x2581, 0x2584, "switch byte at start"),
        new(0x2940, 0x2943, "switch byte in the loop"),
        new(0x51F6, 0x51F9, "port A at start"),
        new(0x290A, 0x290D, "port A in the loop"),
        new(0x789A, 0x78BD, "P07 routines"),
    ];

    /// <summary>Both images of an unchanged tune, and the symbol map of the P07 build.</summary>
    internal sealed record Built(RomImage P28, RomImage P07, SymbolMap P07Map);

    private static readonly Lazy<Task<Built>> Both = new(BuildBothOnce);

    /// <summary>Builds an unchanged tune for <c>p28</c> and for <c>p07-lean</c>, once per test run.</summary>
    internal static Task<Built> BuildBoth() => Both.Value;

    private static async Task<Built> BuildBothOnce() {
        var romBase = RomBase.Open(Workspace.P28Base);
        var tune = new Tune { Base = romBase.Id, BaseVersion = romBase.Manifest.Version };
        var folder = Directory.CreateTempSubdirectory("hre_p07_");
        try {
            var p28 = await BuildFor(romBase, tune, "p28", Path.Combine(folder.FullName, "p28"));
            var p07 = await BuildFor(romBase, tune, "p07-lean", Path.Combine(folder.FullName, "p07"));
            return new Built(p28.Image!, p07.Image!, p07.Map!);
        } finally {
            TempFolders.Delete(folder.FullName);
        }
    }

    private static async Task<BuildResult> BuildFor(RomBase romBase, Tune tune, string ecu, string folder) {
        var result = await TuneBuilder.BuildAsync(romBase, tune, ecu, Tools.Assembler!, folder);
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Concat<object>(result.Problems)));
        return result;
    }

    private static readonly ConcurrentDictionary<string, Lazy<IReadOnlyDictionary<int, string>>> Listings = new();

    /// <summary>
    /// The instruction the disassembler puts at <paramref name="address"/> of <paramref name="image"/>
    /// (for example <c>MOVB    off(P4IO), #00dh</c>). Each image is disassembled once per test run.
    /// Throws when no line of the listing starts at that address.
    /// </summary>
    internal static string Instruction(RomImage image, int address) {
        var listing = Listings.GetOrAdd(image.Sha256(), _ => new Lazy<IReadOnlyDictionary<int, string>>(() => Disassemble(image))).Value;
        return listing.TryGetValue(address, out var text)
            ? text
            : throw new InvalidOperationException($"the disassembly has no instruction starting at 0x{address:X4}");
    }

    private static Dictionary<int, string> Disassemble(RomImage image) {
        var folder = Directory.CreateTempSubdirectory("hre_dasm_");
        try {
            var bin = Path.Combine(folder.FullName, "image.bin");
            var asm = Path.Combine(folder.FullName, "image.asm");
            image.Save(bin);
            var start = new ProcessStartInfo(Tools.Assembler!.ExecutablePath) {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (var arg in new[] { "dasm", bin, asm }) start.ArgumentList.Add(arg);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("could not start the disassembler");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            process.WaitForExit();
            if (process.ExitCode != 0) throw new InvalidOperationException($"the disassembler failed (exit code {process.ExitCode}): {error.Result.Trim()}{output.Result.Trim()}");

            var lines = new Dictionary<int, string>();
            foreach (var line in File.ReadLines(asm)) {
                if (ListingLine().Match(line) is not { Success: true } match) continue;
                // A line that only carries a comment (a "from" note) holds no instruction.
                var text = line[..match.Groups["comment"].Index].TrimEnd(';', ' ', '\t');
                var colon = text.IndexOf(':');
                if (colon >= 0 && !text[..colon].Any(char.IsWhiteSpace)) text = text[(colon + 1)..];
                text = text.Trim();
                if (text.Length == 0) continue;
                lines[int.Parse(match.Groups["address"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)] = Regex.Replace(text, @"\s+", " ");
            }
            return lines;
        } finally {
            TempFolders.Delete(folder.FullName);
        }
    }

    /// <summary>The comment the disassembler puts after each line: the address, then the rest.</summary>
    [GeneratedRegex(@"(?<comment>;\s*(?<address>[0-9A-Fa-f]{4})(?:\s.*)?)$")]
    private static partial Regex ListingLine();

    private static bool InAPlace(int address) => Places.Any(p => address >= p.First && address <= p.Last);

    [AssemblerFact]
    public async Task TheP07BuildDiffersFromTheP28BuildOnlyAtTheListedPlaces() {
        var (p28, p07, _) = await BuildBoth();
        Assert.Equal(p28.Length, p07.Length);
        for (var at = 0; at < p28.Length; at++) {
            if (at == ChecksumByte || InAPlace(at) || p28.Bytes[at] == p07.Bytes[at]) continue;
            Assert.Fail($"the P07 build differs from the P28 build at 0x{at:X4} ({p28.Bytes[at]:X2} against {p07.Bytes[at]:X2}), which is in none of the listed places");
        }
    }

    [AssemblerFact]
    public async Task EveryListedPlaceReallyDiffers() {
        var (p28, p07, _) = await BuildBoth();
        foreach (var place in Places) {
            var differs = Enumerable.Range(place.First, place.Last - place.First + 1).Any(at => p28.Bytes[at] != p07.Bytes[at]);
            Assert.True(differs, $"the place {place.Name} (0x{place.First:X4}-0x{place.Last:X4}) holds no difference between the builds");
        }
    }

    /// <summary>The address of a label of the P07 build, from its symbol map.</summary>
    private static int Address(SymbolMap map, string label) {
        var symbol = map.Get(label);
        Assert.True(symbol is not null, $"the P07 build has no label {label}");
        return (int)symbol.Value;
    }

    [AssemblerFact]
    public async Task TheP07BlockIsFillAfterTheRoutines() {
        var (p28, p07, map) = await BuildBoth();
        Assert.Equal(BlockStart, Address(map, "p07_block"));
        Assert.All(p28.Bytes[BlockStart..BlockEnd].ToArray(), b => Assert.Equal(0xFF, b));
        var end = Address(map, "p07_code_end");
        Assert.InRange(end, BlockStart, BlockEnd);
        Assert.All(p07.Bytes[end..BlockEnd].ToArray(), b => Assert.Equal(0xFF, b));
    }

    [AssemblerFact]
    public async Task TheStarterIsReadFromItsPinAtRestart() {
        var (p28, p07, _) = await BuildBoth();
        Assert.Equal("MB C, P4.0", Instruction(p07, 0x220E), ignoreCase: true);
        Assert.Equal("NOP", Instruction(p07, 0x2211), ignoreCase: true);
        Assert.Equal("NOP", Instruction(p07, 0x2212), ignoreCase: true);
        Assert.Equal("MB off(0009fh).0, C", Instruction(p07, 0x2213), ignoreCase: true);
        Assert.Equal("MOV DP, #04700h", Instruction(p28, 0x220E), ignoreCase: true);
    }

    [AssemblerFact]
    public async Task P4ZeroIsAnInputOnTheP07() {
        var (p28, p07, _) = await BuildBoth();
        Assert.Equal("MOVB off(P4IO), #00ch", Instruction(p07, 0x22FC), ignoreCase: true);
        Assert.Equal("CMPB P4IO, #00ch", Instruction(p07, 0x3868), ignoreCase: true);
        Assert.Equal("MOVB off(P4IO), #00dh", Instruction(p28, 0x22FC), ignoreCase: true);
        Assert.Equal("CMPB P4IO, #00dh", Instruction(p28, 0x3868), ignoreCase: true);
    }

    /// <summary>Asserts that <paramref name="site"/> calls <paramref name="routine"/>, pads with a NOP, and goes on with <paramref name="next"/>.</summary>
    private static void CallsTheRoutine(RomImage p07, int site, int routine, string next) {
        Assert.Equal($"CAL label_{routine:x4}", Instruction(p07, site), ignoreCase: true);
        Assert.Equal("NOP", Instruction(p07, site + 3), ignoreCase: true);
        Assert.Equal(next, Instruction(p07, site + 4), ignoreCase: true);
    }

    [AssemblerFact]
    public async Task TheSwitchByteIsPutTogetherByARoutine() {
        var (p28, p07, map) = await BuildBoth();
        var routine = Address(map, "p07_switch_byte");
        foreach (var site in new[] { 0x2581, 0x2940 }) {
            CallsTheRoutine(p07, site, routine, "XORB A, #01ah");
            Assert.Equal("MOV DP, #04700h", Instruction(p28, site), ignoreCase: true);
        }
    }

    [AssemblerFact]
    public async Task ThePortAImageIsPutTogetherByARoutine() {
        var (p28, p07, map) = await BuildBoth();
        var routine = Address(map, "p07_port_a");
        foreach (var site in new[] { 0x51F6, 0x290A }) {
            CallsTheRoutine(p07, site, routine, "XORB A, #038h");
            Assert.Equal("MOV DP, #00f00h", Instruction(p28, site), ignoreCase: true);
        }
    }

    [AssemblerFact]
    public async Task TheP07RoutinesEndInAReturn() {
        var (_, p07, map) = await BuildBoth();
        var switchByte = Address(map, "p07_switch_byte");
        var portA = Address(map, "p07_port_a");
        var end = Address(map, "p07_code_end");
        Assert.Equal(BlockStart, switchByte);
        Assert.True(switchByte < portA && portA < end, "the routines are not in the order p07_switch_byte, p07_port_a, p07_code_end");
        Assert.Equal("RT", Instruction(p07, portA - 1), ignoreCase: true);
        Assert.Equal("RT", Instruction(p07, end - 1), ignoreCase: true);
        Assert.Equal(Places.Single(p => p.Name == "P07 routines").Last, end - 1);
    }

    [AssemblerFact]
    public async Task AnInstructionIsReadBackFromTheImage() {
        var (p28, _, _) = await BuildBoth();
        var text = Instruction(p28, 0x22FC);
        Assert.Contains("P4IO", text, StringComparison.Ordinal);
        Assert.Contains("0Dh", text, StringComparison.OrdinalIgnoreCase);
        Assert.Throws<InvalidOperationException>(() => Instruction(p28, 0x22FD));
    }
}
