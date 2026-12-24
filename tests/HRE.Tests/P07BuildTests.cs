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
    /// <summary>The checksum byte, the last of the image and the only byte every build is allowed to differ in.</summary>
    private static int ChecksumByte(RomImage image) => image.Length - 1;

    /// <summary>How long the disassembler may take on one image.</summary>
    private static readonly TimeSpan DisassemblerTimeout = TimeSpan.FromSeconds(60);

    /// <summary>The start of the free run that holds the P07 code, and its end (the first byte after it).</summary>
    private const int BlockStart = 0x789A;
    private const int BlockEnd = 0x7A3E;

    /// <summary>A range of addresses the P07 build is allowed to change.</summary>
    internal readonly record struct Place(int First, int Last, string Name);

    /// <summary>Every place where the P07 build differs from the P28 build. Each task adds its own.</summary>
    internal static readonly IReadOnlyList<Place> Places = [
        new(0x220E, 0x2212, "starter at restart"),
        new(0x22FF, 0x22FF, "P4IO"),
        new(0x386B, 0x386B, "P4IO self-test"),
        new(0x2581, 0x2584, "switch byte at start"),
        new(0x2940, 0x2943, "switch byte in the loop"),
        new(0x51F6, 0x51F9, "port A at start"),
        new(0x290A, 0x290D, "port A in the loop"),
        new(0x789A, 0x78E4, "P07 routines"),
        new(0x2297, 0x229A, "port B start"),
        new(0x229D, 0x22A0, "port C start"),
        new(0x22E5, 0x22E8, "P4 start"),
        new(0x0F54, 0x0F56, "crank phase read-back 1"),
        new(0x1809, 0x180B, "crank phase read-back 2"),
        new(0x39AF, 0x39B1, "crank phase at start"),
        new(0x03C9, 0x03CE, "crank phase in INT1"),
        new(0x06DB, 0x06DF, "crank phase in the tooth handler"),
        new(0x4DFC, 0x4E2D, "knock-board exchange"),
        new(0x0338, 0x033A, "P4.3"),
        new(0x2744, 0x2747, "port B bit 6 (toggle)"),
        new(0x274A, 0x274C, "port B bit 6 (set)"),
        new(0x2752, 0x2754, "port B bit 6 (clear)"),
        new(0x0B16, 0x0B17, "load input once a revolution"),
        new(0x52E6, 0x52EA, "load input in the scan"),
        new(0x209F, 0x20A0, "heater check (heater commanded off)"),
        new(0x20B9, 0x20BA, "heater check (heater commanded on)"),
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

    /// <summary>Builds <paramref name="tune"/> for <c>p28</c> and for <c>p07-lean</c>, and requires both builds to have no problems.</summary>
    private static async Task<(RomImage P28, RomImage P07)> BuildBothOf(RomBase romBase, Tune tune, string what) {
        var folder = Directory.CreateTempSubdirectory("hre_p07_");
        try {
            var p28 = await BuildFor(romBase, tune, "p28", Path.Combine(folder.FullName, "p28"));
            var p07 = await BuildFor(romBase, tune, "p07-lean", Path.Combine(folder.FullName, "p07"));
            Assert.True(p28.Problems.Count == 0, $"the p28 build {what} has problems: {string.Join("; ", p28.Problems)}");
            Assert.True(p07.Problems.Count == 0, $"the p07-lean build {what} has problems: {string.Join("; ", p07.Problems)}");
            return (p28.Image!, p07.Image!);
        } finally {
            TempFolders.Delete(folder.FullName);
        }
    }

    /// <summary>A disassembled image: the instruction at each address where one starts, and the ranges shown as data.</summary>
    private sealed record Listing(IReadOnlyDictionary<int, string> Code, IReadOnlyList<(int First, int Last)> Data);

    private static readonly ConcurrentDictionary<string, Lazy<Listing>> Listings = new();

    /// <summary>The listing of <paramref name="image"/>; each image is disassembled once per test run.</summary>
    private static Listing ListingOf(RomImage image) =>
        Listings.GetOrAdd(image.Sha256(), _ => new Lazy<Listing>(() => Disassemble(image))).Value;

    /// <summary>
    /// The instruction the disassembler puts at <paramref name="address"/> of <paramref name="image"/>
    /// (for example <c>MOVB    off(P4IO), #00dh</c>). Throws when the address is in a line the
    /// disassembler shows as data (<c>DB</c>, <c>DW</c>, <c>DS</c>), or when no instruction starts there.
    /// </summary>
    internal static string Instruction(RomImage image, int address) {
        var listing = ListingOf(image);
        if (listing.Data.Any(d => address >= d.First && address <= d.Last)) throw new InvalidOperationException($"0x{address:X4} is data in the disassembly, not code");
        return listing.Code.TryGetValue(address, out var text)
            ? text
            : throw new InvalidOperationException($"the disassembly has no instruction starting at 0x{address:X4}");
    }

    /// <summary>Every instruction the disassembler shows starting from <paramref name="first"/> to <paramref name="last"/>, by address.</summary>
    internal static IReadOnlyList<KeyValuePair<int, string>> Instructions(RomImage image, int first, int last) =>
        [.. ListingOf(image).Code.Where(c => c.Key >= first && c.Key <= last).OrderBy(c => c.Key)];

    private static Listing Disassemble(RomImage image) {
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
            if (!process.WaitForExit(DisassemblerTimeout)) {
                process.Kill(entireProcessTree: true);
                throw new TimeoutException($"the disassembler did not finish within {DisassemblerTimeout.TotalSeconds:0} seconds on {bin}");
            }
            if (process.ExitCode != 0) throw new InvalidOperationException($"the disassembler failed (exit code {process.ExitCode}): {error.Result.Trim()}{output.Result.Trim()}");

            var code = new Dictionary<int, string>();
            var data = new List<(int First, int Last)>();
            foreach (var line in File.ReadLines(asm)) {
                if (ListingLine().Match(line) is not { Success: true } match) continue;
                // A line that only carries a comment (a "from" note) holds no instruction.
                var text = line[..match.Groups["comment"].Index].TrimEnd(';', ' ', '\t');
                var colon = text.IndexOf(':');
                if (colon >= 0 && !text[..colon].Any(char.IsWhiteSpace)) text = text[(colon + 1)..];
                text = Regex.Replace(text.Trim(), @"\s+", " ");
                // An EQU line names an address; it holds neither code nor data.
                if (text.Length == 0 || EquLine().IsMatch(text)) continue;
                var address = int.Parse(match.Groups["address"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                if (DataLine().Match(text) is { Success: true } dataLine) {
                    data.Add((address, address + DataLength(dataLine.Groups["kind"].Value, dataLine.Groups["items"].Value) - 1));
                    continue;
                }
                code[address] = text;
            }
            return new Listing(code, data);
        } finally {
            TempFolders.Delete(folder.FullName);
        }
    }

    /// <summary>The number of bytes a data line of the listing covers.</summary>
    private static int DataLength(string kind, string items) {
        var parts = items.Split(',');
        return kind.ToUpperInvariant() switch {
            "DB" => parts.Length,
            "DW" => 2 * parts.Length,
            _ => Number(parts[0].Trim()),
        };
    }

    /// <summary>A number as the listing writes it: hexadecimal with a trailing <c>h</c>, otherwise decimal.</summary>
    private static int Number(string text) => text.EndsWith('h') || text.EndsWith('H')
        ? int.Parse(text[..^1], NumberStyles.HexNumber, CultureInfo.InvariantCulture)
        : int.Parse(text, CultureInfo.InvariantCulture);

    /// <summary>The comment the disassembler puts after each line: the address, then the rest.</summary>
    [GeneratedRegex(@"(?<comment>;\s*(?<address>[0-9A-Fa-f]{4})(?:\s.*)?)$")]
    private static partial Regex ListingLine();

    /// <summary>A data line of the listing, once its label is taken off.</summary>
    [GeneratedRegex(@"^(?<kind>DB|DW|DS)\s+(?<items>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex DataLine();

    [GeneratedRegex(@"^\S+\s+EQU\b", RegexOptions.IgnoreCase)]
    private static partial Regex EquLine();

    private static bool InAPlace(int address) => Places.Any(p => address >= p.First && address <= p.Last);

    [Fact]
    public void TheOpenPointsAreListed() {
        var p28 = RomBase.Open(Workspace.P28Base);
        var points = p28.Manifest.Ecus.Single(e => e.Id == "p07-lean").Open;
        Assert.True(points.Count == 11, $"the p07-lean entry lists {points.Count} open points, not 11");
        Assert.DoesNotContain(points, p => p.Contains("does not change anything for this board yet", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(points, p => Regex.IsMatch(p, @"\byet\b", RegexOptions.IgnoreCase));
        Assert.All(points, p => Assert.False(string.IsNullOrWhiteSpace(p)));
    }

    [AssemblerFact]
    public async Task ThePlacesAreSane() {
        var (p28, _, _) = await BuildBoth();
        var checksum = ChecksumByte(p28);
        foreach (var place in Places) {
            Assert.True(place.First <= place.Last, $"the place {place.Name} starts at 0x{place.First:X4}, after its end 0x{place.Last:X4}");
            Assert.True(place.First >= 0 && place.Last < p28.Length, $"the place {place.Name} (0x{place.First:X4}-0x{place.Last:X4}) is not inside the image");
            Assert.False(place.First <= checksum && checksum <= place.Last, $"the place {place.Name} (0x{place.First:X4}-0x{place.Last:X4}) contains the checksum byte");
        }
        var sorted = Places.OrderBy(p => p.First).ToList();
        for (var i = 1; i < sorted.Count; i++) {
            Assert.True(sorted[i - 1].Last < sorted[i].First, $"the places {sorted[i - 1].Name} and {sorted[i].Name} overlap");
        }
    }

    /// <summary>Requires the two images to differ only in the checksum byte and inside the listed places.</summary>
    private static void DiffersOnlyAtTheListedPlaces(RomImage p28, RomImage p07, string what) {
        Assert.Equal(p28.Length, p07.Length);
        for (var at = 0; at < p28.Length; at++) {
            if (at == ChecksumByte(p28) || InAPlace(at) || p28.Bytes[at] == p07.Bytes[at]) continue;
            Assert.Fail($"the P07 build {what} differs from the P28 build at 0x{at:X4} ({p28.Bytes[at]:X2} against {p07.Bytes[at]:X2}), which is in none of the listed places");
        }
    }

    [AssemblerFact]
    public async Task TheP07BuildDiffersFromTheP28BuildOnlyAtTheListedPlaces() {
        var (p28, p07, _) = await BuildBoth();
        DiffersOnlyAtTheListedPlaces(p28, p07, "of an unchanged tune");
    }

    /// <summary>
    /// The SHA-256 of the P07 build of an unchanged tune. The builds for other boards share the
    /// source with it: a change made for one of them must leave this image as it is.
    /// </summary>
    private const string UnchangedTuneSha256 = "143fa9c27b12e1859f6a6fa32fc48076908bd90ce95ef5db0204ec46be811348";

    [AssemblerFact]
    public async Task TheP07BuildOfAnUnchangedTuneIsTheImageItWas() {
        var (_, p07, _) = await BuildBoth();
        Assert.True(string.Equals(UnchangedTuneSha256, p07.Sha256(), StringComparison.OrdinalIgnoreCase), $"the P07 build of an unchanged tune hashes to {p07.Sha256()}, not to {UnchangedTuneSha256}");
    }

    [AssemblerFact]
    public async Task TheP07BuildStillAssemblesWithEveryOptionAndWithEveryFeatureOff() {
        var romBase = RomBase.Open(Workspace.P28Base);
        var untouched = new Tune { Base = romBase.Id, BaseVersion = romBase.Manifest.Version };
        Assert.NotEmpty(romBase.Manifest.Features);
        (string What, Tune Tune)[] tunes = [
            ("with the HRE stream", untouched with { Options = new Dictionary<string, string> { ["DATALOG_PROTOCOL"] = "hre-stream" } }),
            ("with every feature off", untouched with { Features = romBase.Manifest.Features.ToDictionary(f => f.Key, _ => false) }),
        ];
        foreach (var (what, tune) in tunes) {
            var (p28, p07) = await BuildBothOf(romBase, tune, what);
            DiffersOnlyAtTheListedPlaces(p28, p07, what);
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
    public async Task TheP07RoutinesEndInAReturnAndThePiecesInAJumpBack() {
        var (_, p07, map) = await BuildBoth();
        var switchByte = Address(map, "p07_switch_byte");
        var portA = Address(map, "p07_port_a");
        var inInt1 = Address(map, "p07_crank_phase_int1");
        var inTooth = Address(map, "p07_crank_phase_tooth");
        var inScan = Address(map, "p07_load_scan");
        var end = Address(map, "p07_code_end");
        Assert.Equal(BlockStart, switchByte);
        Assert.True(switchByte < portA && portA < inInt1 && inInt1 < inTooth && inTooth < inScan && inScan < end,
            "the P07 block is not in the order p07_switch_byte, p07_port_a, p07_crank_phase_int1, p07_crank_phase_tooth, p07_load_scan, p07_code_end");
        Assert.Equal("RT", Instruction(p07, portA - 1), ignoreCase: true);
        Assert.Equal("RT", Instruction(p07, inInt1 - 1), ignoreCase: true);
        Assert.StartsWith("J ", Instruction(p07, inTooth - 3), StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("J ", Instruction(p07, inScan - 3), StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("J ", Instruction(p07, end - 3), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Places.Single(p => p.Name == "P07 routines").Last, end - 1);
    }

    /// <summary>The instructions read back from <paramref name="first"/> to <paramref name="last"/>, as one line each.</summary>
    private static string Listed(RomImage image, int first, int last) =>
        string.Join("\n", Instructions(image, first, last).Select(i => $"{i.Key:X4} {i.Value}"));

    [AssemblerFact]
    public async Task TheP07RoutinesComputeWhatTheBoardNeeds() {
        var (_, p07, map) = await BuildBoth();
        Assert.Equal(BlockStart, Address(map, "p07_switch_byte"));
        Assert.Equal(0x78B0, Address(map, "p07_port_a"));
        // The switch byte: port A bits 6, 1, 3 and 4 and P4.0 become bits 5, 4, 2, 1 and 0; bit 3 is 0.
        // Port A with bit 3 replaced by bit 2.
        string[] expected = [
            "789A MOV DP, #00f00h",
            "789D CLRB A",
            "789E MB C, [DP].6",
            "78A0 ROLB A",
            "78A1 MB C, [DP].1",
            "78A3 ROLB A",
            "78A4 SLLB A",
            "78A5 MB C, [DP].3",
            "78A7 ROLB A",
            "78A8 MB C, [DP].4",
            "78AA ROLB A",
            "78AB MB C, P4.0",
            "78AE ROLB A",
            "78AF RT",
            "78B0 MOV DP, #00f00h",
            "78B3 LB A, [DP]",
            "78B4 ANDB A, #0f7h",
            "78B6 MB C, ACC.2",
            "78B9 JGE label_78bd",
            "78BB ORB A, #008h",
            "78BD RT",
        ];
        Assert.Equal(string.Join("\n", expected), Listed(p07, 0x789A, 0x78BD), ignoreCase: true);
    }

    [AssemblerFact]
    public async Task TheLoadInputComesFromChannelFive() {
        var (p28, p07, map) = await BuildBoth();
        // Once a revolution: ADC channel 5 into 3C6h, in place.
        Assert.Equal("MOV DP, #003c6h", Instruction(p07, 0x0B13), ignoreCase: true);
        Assert.Equal("LB A, ADCR5H", Instruction(p07, 0x0B16), ignoreCase: true);
        Assert.Equal("STB A, [DP]", Instruction(p07, 0x0B18), ignoreCase: true);
        Assert.Equal("LB A, ADCR1H", Instruction(p28, 0x0B16), ignoreCase: true);

        // The multiplexer scan: jumps to the piece, NOP padding, and the piece comes back to 52EBh.
        var piece = Address(map, "p07_load_scan");
        Assert.Equal("MOV X1, A", Instruction(p07, 0x52E5), ignoreCase: true);
        Assert.Equal($"J label_{piece:x4}", Instruction(p07, 0x52E6), ignoreCase: true);
        // The padding after the jump is never executed; the disassembler shows it as data, so its bytes are read.
        Assert.All(p07.Bytes[0x52E9..0x52EB].ToArray(), b => Assert.Equal(0x00, b));
        Assert.Equal("LB A, ADCR0H", Instruction(p07, 0x52EB), ignoreCase: true);
        Assert.Equal("LB A, ADCR1H", Instruction(p28, 0x52E6), ignoreCase: true);
        Assert.Equal("STB A, 003c6h[X1]", Instruction(p28, 0x52E8), ignoreCase: true);

        // The piece: index 0 (X1 = 0) stores ADC channel 5, every other index ADCR1H as on the P28.
        string[] expected = [
            $"{piece:X4} L A, X1",
            $"{piece + 1:X4} JNE label_{piece + 7:x4}",
            $"{piece + 3:X4} LB A, ADCR5H",
            $"{piece + 5:X4} SJ label_{piece + 9:x4}",
            $"{piece + 7:X4} LB A, ADCR1H",
            $"{piece + 9:X4} STB A, 003c6h[X1]",
            $"{piece + 12:X4} J label_52eb",
        ];
        Assert.Equal(string.Join("\n", expected), Listed(p07, piece, piece + 12), ignoreCase: true);
        Assert.Equal(Address(map, "p07_code_end"), piece + 15);
    }

    [AssemblerFact]
    public async Task TheHeaterCheckCannotSetItsFault() {
        const int SetsTheFault = 0x20CA;
        var (p28, p07, _) = await BuildBoth();
        // The two branches to the SC before MB 09bh.2, C are NOPs; the comparison's other instructions stay.
        foreach (var at in new[] { 0x209F, 0x20A0, 0x20B9, 0x20BA }) Assert.Equal("NOP", Instruction(p07, at), ignoreCase: true);
        Assert.Equal("JNE label_20ca", Instruction(p28, 0x209F), ignoreCase: true);
        Assert.Equal("JEQ label_20ca", Instruction(p28, 0x20B9), ignoreCase: true);
        Assert.Equal("MOV DP, #00f00h", Instruction(p07, 0x2094), ignoreCase: true);
        Assert.Equal("MB C, 0a0h.5", Instruction(p07, 0x209A), ignoreCase: true);
        Assert.Equal("JLT label_20b9", Instruction(p07, 0x209D), ignoreCase: true);
        Assert.Equal("RB P1.2", Instruction(p07, 0x20A1), ignoreCase: true);
        Assert.Equal("XORB PSWH, #080h", Instruction(p07, 0x20BB), ignoreCase: true);
        Assert.Equal("MOVB off(00194h), #019h", Instruction(p07, 0x20C3), ignoreCase: true);
        Assert.Equal("RC", Instruction(p07, 0x20C7), ignoreCase: true);
        Assert.Equal("SJ label_20cb", Instruction(p07, 0x20C8), ignoreCase: true);
        Assert.Equal("MB 09bh.2, C", Instruction(p07, 0x20CB), ignoreCase: true);

        // Nothing in the P07 build branches to the SC any more, and the SJ before it means no fall-through:
        // every pass through the routine writes 9Bh.2 from the RC.
        static bool BranchesToTheSc(string instruction) => Regex.IsMatch(instruction, @"\blabel_20ca\b", RegexOptions.IgnoreCase);
        Assert.Contains(Instructions(p28, 0, p28.Length - 1), i => BranchesToTheSc(i.Value));
        Assert.DoesNotContain(Instructions(p07, 0, p07.Length - 1), i => BranchesToTheSc(i.Value));
        Assert.Equal(0x85, p07.Bytes[SetsTheFault]);
    }

    [AssemblerFact]
    public async Task ThePortsStartAsOnTheP07() {
        var (p28, p07, _) = await BuildBoth();
        Assert.Equal("MOVB off(P0), #0fbh", Instruction(p07, 0x2297), ignoreCase: true);
        Assert.Equal("MOVB off(P1), #0c8h", Instruction(p07, 0x229D), ignoreCase: true);
        Assert.Equal("MOVB off(P4), #0feh", Instruction(p07, 0x22E5), ignoreCase: true);
        Assert.Equal("MOVB off(P0), #0ebh", Instruction(p28, 0x2297), ignoreCase: true);
        Assert.Equal("MOVB off(P1), #044h", Instruction(p28, 0x229D), ignoreCase: true);
        Assert.Equal("MOVB off(P4), #0f7h", Instruction(p28, 0x22E5), ignoreCase: true);
    }

    [AssemblerFact]
    public async Task TheCrankPhaseGoesOutOnPortCBit7() {
        var (p28, p07, _) = await BuildBoth();
        (int Site, string P07, string P28, string Next)[] sites = [
            (0x0F54, "MB C, P1.7", "MB C, P4.0", "JLT label_0f70"),
            (0x1809, "MB C, P1.7", "MB C, P4.0", "JLT label_1816"),
            (0x39AF, "SB P1.7", "SB P4.0", "SB (0011eh-00180h)[USP].0"),
        ];
        foreach (var (site, inP07, inP28, next) in sites) {
            Assert.Equal(inP07, Instruction(p07, site), ignoreCase: true);
            Assert.Equal(next, Instruction(p07, site + 3), ignoreCase: true);
            Assert.Equal(inP28, Instruction(p28, site), ignoreCase: true);
        }
    }

    /// <summary>
    /// Asserts that <paramref name="site"/> jumps to <paramref name="piece"/>, that the rest of the
    /// <paramref name="length"/> stock bytes is NOP (00h) padding, and that the piece sets port C bit 7
    /// with <paramref name="setBit"/>, writes the port C image to the 82C55 and jumps to <paramref name="back"/>.
    /// </summary>
    private static void JumpsToThePiece(RomImage p07, int site, int length, int piece, string setBit, int back) {
        Assert.Equal($"J label_{piece:x4}", Instruction(p07, site), ignoreCase: true);
        // The padding after the jump is never executed; the disassembler shows it as data, so its bytes are read.
        Assert.All(p07.Bytes[(site + 3)..(site + length)].ToArray(), b => Assert.Equal(0x00, b));
        Assert.Equal(setBit, Instruction(p07, piece), ignoreCase: true);
        Assert.Equal("LB A, P1", Instruction(p07, piece + 3), ignoreCase: true);
        Assert.Equal("MOV DP, #02f00h", Instruction(p07, piece + 5), ignoreCase: true);
        Assert.Equal("STB A, [DP]", Instruction(p07, piece + 8), ignoreCase: true);
        Assert.Equal($"J label_{back:x4}", Instruction(p07, piece + 9), ignoreCase: true);
    }

    [AssemblerFact]
    public async Task TheCrankPhaseIsWrittenToThePortAtOnceInTheInterrupts() {
        var (p28, p07, map) = await BuildBoth();
        JumpsToThePiece(p07, 0x03C9, 6, Address(map, "p07_crank_phase_int1"), "SB P1.7", 0x5F74);
        Assert.Equal("JBS off(00120h).2, label_03d9", Instruction(p07, 0x03CF), ignoreCase: true);
        Assert.Equal("SB P4.0", Instruction(p28, 0x03C9), ignoreCase: true);
        Assert.Equal("J label_5f74", Instruction(p28, 0x03CC), ignoreCase: true);

        JumpsToThePiece(p07, 0x06DB, 5, Address(map, "p07_crank_phase_tooth"), "MB P1.7, C", 0x067A);
        Assert.Equal("CMPB A, #004h", Instruction(p07, 0x06E0), ignoreCase: true);
        Assert.Equal("MB P4.0, C", Instruction(p28, 0x06DB), ignoreCase: true);
        Assert.Equal("SJ label_067a", Instruction(p28, 0x06DE), ignoreCase: true);
    }

    /// <summary>Whether an instruction writes the port C image P1 or addresses the 82C55 port C at 2F00h.</summary>
    private static bool TalksToPortC(string instruction) =>
        Regex.IsMatch(instruction, @"\bP1\b|02f00h", RegexOptions.IgnoreCase);

    [AssemblerFact]
    public async Task TheKnockBoardIsNotTalkedTo() {
        const int First = 0x4DFC, Last = 0x4E2D;
        var (p28, p07, _) = await BuildBoth();
        Assert.Contains(Instructions(p28, First, Last), i => TalksToPortC(i.Value));
        Assert.DoesNotContain(Instructions(p07, First, Last), i => TalksToPortC(i.Value));
        // The exchange is jumped over to the routine's RT, which stays where it is.
        Assert.Equal("SJ label_4e2e", Instruction(p07, First), ignoreCase: true);
        Assert.All(p07.Bytes[(First + 2)..(Last + 1)].ToArray(), b => Assert.Equal(0x00, b));
        Assert.Equal("ST A, 0e0h", Instruction(p07, 0x4DFA), ignoreCase: true);
        Assert.Equal("RT", Instruction(p07, 0x4E2E), ignoreCase: true);
    }

    [AssemblerFact]
    public async Task OutputsTheP07LeavesAloneAreLeftAlone() {
        var (p28, p07, _) = await BuildBoth();
        (int Site, int Length, string P28, string Next)[] removed = [
            (0x0338, 3, "MB P4.3, C", "CMPB A, #000h"),
            (0x2744, 4, "XORB P0, #040h", "SJ label_2758"),
            (0x274A, 3, "SB P0.6", "SB off(00223h).6"),
            (0x2752, 3, "RB P0.6", "RB off(00223h).6"),
        ];
        foreach (var (site, length, inP28, next) in removed) {
            for (var at = site; at < site + length; at++) Assert.Equal("NOP", Instruction(p07, at), ignoreCase: true);
            Assert.Equal(next, Instruction(p07, site + length), ignoreCase: true);
            Assert.Equal(inP28, Instruction(p28, site), ignoreCase: true);
        }
        // Port B bit 4 (automatic gearbox only) and port C bit 6 (1 with the stock calibration) are still written as on the P28.
        Assert.Equal("MB P0.4, C", Instruction(p07, 0x3387), ignoreCase: true);
        Assert.Equal("MB P1.6, C", Instruction(p07, 0x44F3), ignoreCase: true);
    }

    /// <summary>
    /// Whether <paramref name="instruction"/> writes bit <paramref name="bit"/> of the port image
    /// <paramref name="port"/>: a bit instruction (<c>SB P4.0</c>, <c>RB P4.0</c>, <c>MB P4.0, C</c>), or an
    /// instruction on the whole byte that can change that bit (<c>ANDB P1, #0fch</c> changes only bits 0
    /// and 1). The port may also be written as <c>off(P4)</c>.
    /// </summary>
    private static bool WritesTheBit(string instruction, string port, int bit) {
        var at = $@"(?:off\()?{port}\)?";
        if (Regex.IsMatch(instruction, $@"^(?:(?:SB|RB) {at}\.{bit}|MB {at}\.{bit}, C)$", RegexOptions.IgnoreCase)) return true;
        if (Regex.Match(instruction, $@"^(?<op>ANDB?|ORB?|XORB?) {at}, #(?<mask>[0-9a-f]+)h$", RegexOptions.IgnoreCase) is { Success: true } masked) {
            var set = (int.Parse(masked.Groups["mask"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) >> bit & 1) == 1;
            return masked.Groups["op"].Value.StartsWith("AND", StringComparison.OrdinalIgnoreCase) ? !set : set;
        }
        return Regex.IsMatch(instruction, $@"^(?:(?:MOVB?|ORB?|ANDB?|XORB?|CLRB?|INCB?|DECB?|SLLB?|SRLB?|SRAB?|ROLB?|RORB?) {at}(?:,|$)|STB? A, {at}$)", RegexOptions.IgnoreCase);
    }

    /// <summary>Requires the addresses of the instructions of <paramref name="listing"/> that match to be exactly <paramref name="allowed"/>.</summary>
    private static void OnlyAt(IReadOnlyList<KeyValuePair<int, string>> listing, Func<string, bool> matches, IReadOnlyCollection<int> allowed, string what) {
        var found = listing.Where(i => matches(i.Value)).ToList();
        foreach (var (at, text) in found) {
            Assert.True(allowed.Contains(at), $"the P07 image has a {what} at 0x{at:X4} ({text})");
        }
        foreach (var at in allowed) {
            Assert.True(found.Any(i => i.Key == at), $"the P07 image has no {what} at 0x{at:X4}");
        }
    }

    [AssemblerFact]
    public async Task TheP07ImageDoesNotTouchWhatTheBoardDoesNotHave() {
        var (p28, p07, map) = await BuildBoth();
        var listing = Instructions(p07, 0, p07.Length - 1);
        // The checks below run on the P07 image only; on the P28 image they find what they look for.
        var inP28 = Instructions(p28, 0, p28.Length - 1);
        Assert.Contains(inP28, i => WritesTheBit(i.Value, "P4", 0));
        Assert.Contains(inP28, i => i.Key == 0x2744 && WritesTheBit(i.Value, "P0", 6));
        Assert.DoesNotContain(inP28, i => i.Key == 0x5F92 && WritesTheBit(i.Value, "P1", 7));
        var inInt1 = Address(map, "p07_crank_phase_int1");
        var inTooth = Address(map, "p07_crank_phase_tooth");
        var inScan = Address(map, "p07_load_scan");
        var end = Address(map, "p07_code_end");

        // The start values at restart write every bit of P0, P1 and P4; ThePortsStartAsOnTheP07 pins them.
        int[] startValues = [0x2297, 0x229D, 0x22E5];
        listing = [.. listing.Where(i => !startValues.Contains(i.Key))];

        OnlyAt(listing, i => WritesTheBit(i, "P4", 0), [], "write of P4.0, an input on this board");
        OnlyAt(listing, i => WritesTheBit(i, "P4", 3), [], "write of P4.3");
        OnlyAt(listing, i => WritesTheBit(i, "P0", 6), [], "write of P0.6");
        OnlyAt(listing, i => WritesTheBit(i, "P1", 3), [], "write of P1.3, the knock board's data line on a P28");
        OnlyAt(listing, i => WritesTheBit(i, "P1", 7), [0x39AF, inInt1, inTooth], "write of P1.7");

        // ADCR1H goes into the multiplexer table only from the scan piece, which stores ADCR5H for index 0.
        foreach (var (at, text) in listing.Where(i => Regex.IsMatch(i.Value, @"^STB A, 003c6h\[X1\]$", RegexOptions.IgnoreCase))) {
            Assert.True(at >= inScan && at < end, $"the P07 image stores into 003c6h[X1] at 0x{at:X4} ({text}), outside the scan piece");
        }
        Assert.Contains(listing, i => i.Key >= inScan && i.Key < end && Regex.IsMatch(i.Value, @"^STB A, 003c6h\[X1\]$", RegexOptions.IgnoreCase));

        // The switch buffer is addressed only at the automatic gearbox's own read.
        OnlyAt(listing, i => i.Contains("04700h", StringComparison.OrdinalIgnoreCase), [0x3CBB], "use of the address 04700h");
    }

    [AssemblerFact]
    public async Task AnInstructionIsReadBackFromTheImage() {
        var (p28, _, _) = await BuildBoth();
        var text = Instruction(p28, 0x22FC);
        Assert.Contains("P4IO", text, StringComparison.Ordinal);
        Assert.Contains("0Dh", text, StringComparison.OrdinalIgnoreCase);
        Assert.Throws<InvalidOperationException>(() => Instruction(p28, 0x22FD));
    }

    [AssemblerFact]
    public async Task DataIsNotReadBackAsAnInstruction() {
        var (p28, _, _) = await BuildBoth();
        // 0000h is the first word of the vector table; 4C61h-4C65h is a DB line inside the code.
        Assert.Equal("0x0000 is data in the disassembly, not code", Assert.Throws<InvalidOperationException>(() => Instruction(p28, 0x0000)).Message);
        Assert.Equal("0x0001 is data in the disassembly, not code", Assert.Throws<InvalidOperationException>(() => Instruction(p28, 0x0001)).Message);
        Assert.Equal("0x4C61 is data in the disassembly, not code", Assert.Throws<InvalidOperationException>(() => Instruction(p28, 0x4C61)).Message);
        Assert.Equal("0x4C65 is data in the disassembly, not code", Assert.Throws<InvalidOperationException>(() => Instruction(p28, 0x4C65)).Message);
        Assert.Equal("J label_764a", Instruction(p28, 0x4C66), ignoreCase: true);
    }
}
