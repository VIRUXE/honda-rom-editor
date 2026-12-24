using HRE.Definitions;

namespace HRE.Tests;

/// <summary>The P28-230 base built for the P72 against the same base built for the P28.</summary>
[Trait("Category", "Tools")]
public sealed class P72BuildTests {
    private const string Ecu = "p72";

    /// <summary>Every place where the P72 build differs from the P28 build.</summary>
    internal static readonly IReadOnlyList<P07BuildTests.Place> Places = [
        new(0x2303, 0x2303, "P4SF"),
        new(0x2316, 0x2353, "power-on PWM check"),
        new(0x3871, 0x3871, "P4SF self-test"),
        new(0x0338, 0x033A, "P4.3"),
        new(0x4468, 0x446A, "intake runner valve"),
        new(0x789A, 0x78AB, "P72 routines"),
    ];

    [Fact]
    public void TheOpenPointsAreListed() => EcuBuilds.OpenPointsAreListed(Ecu, 5);

    [AssemblerFact]
    public async Task ThePlacesAreSane() {
        var (p28, _, _) = await EcuBuilds.Both(Ecu);
        EcuBuilds.PlacesAreSane(Places, p28);
    }

    [AssemblerFact]
    public async Task TheP72BuildDiffersFromTheP28BuildOnlyAtTheListedPlaces() {
        var (p28, p72, _) = await EcuBuilds.Both(Ecu);
        EcuBuilds.DiffersOnlyAt(Places, p28, p72, Ecu, "of an unchanged tune");
    }

    [AssemblerFact]
    public async Task EveryListedPlaceReallyDiffers() {
        var (p28, p72, _) = await EcuBuilds.Both(Ecu);
        EcuBuilds.EveryPlaceDiffers(Places, p28, p72);
    }

    [AssemblerFact]
    public Task TheP72BuildStillAssemblesWithEveryOptionAndWithEveryFeatureOff() =>
        EcuBuilds.StillDiffersOnlyAtThePlacesWithTheOtherOptions(Places, Ecu);

    private static string Instruction(HRE.Core.RomImage image, int address) => P07BuildTests.Instruction(image, address);

    [AssemblerFact]
    public async Task P4TwoAndP4ThreeArePlainPortPins() {
        var (p28, p72, _) = await EcuBuilds.Both(Ecu);
        Assert.Equal("MOVB off(P4SF), #0f0h", Instruction(p72, 0x2300), ignoreCase: true);
        Assert.Equal("CMPB P4SF, #0f0h", Instruction(p72, 0x386E), ignoreCase: true);
        Assert.Equal("MOVB off(P4SF), #0fch", Instruction(p28, 0x2300), ignoreCase: true);
        Assert.Equal("CMPB P4SF, #0f4h", Instruction(p28, 0x386E), ignoreCase: true);
        // The start values and directions of the port are those of the P28: Honda's P72 program has the same.
        Assert.Equal("MOVB off(P4), #0f7h", Instruction(p72, 0x22E5), ignoreCase: true);
        Assert.Equal("MOVB off(P4IO), #00dh", Instruction(p72, 0x22FC), ignoreCase: true);
    }

    [AssemblerFact]
    public async Task ThePowerOnCheckDoesNotWaitForThePwmPins() {
        var (p28, p72, _) = await EcuBuilds.Both(Ecu);
        // The P28 waits for P4.2 and then P4.3 to move, and stops with a BRK when they do not.
        Assert.Equal("LB A, #002h", Instruction(p28, 0x2316), ignoreCase: true);
        Assert.Equal("MBR C, off(P4)", Instruction(p28, 0x231E), ignoreCase: true);
        Assert.Equal("BRK", Instruction(p28, 0x2349), ignoreCase: true);
        Assert.Equal("RB off(P4SF).3", Instruction(p28, 0x2351), ignoreCase: true);

        // The P72 build waits a fixed time: byte for byte what Honda's P72 program holds at 24B2h to 24EFh.
        string[] expected = [
            "2316 MOV DP, #002e8h",
            "2319 DEC DP",
            "231A JNE label_2319",
        ];
        Assert.Equal(string.Join("\n", expected), EcuBuilds.Listed(p72, 0x2316, 0x231B), ignoreCase: true);
        Assert.All(p72.Bytes[0x231C..0x2340].ToArray(), b => Assert.Equal(0x00, b));
        Assert.Equal("RB off(IRQH).5", Instruction(p72, 0x2340), ignoreCase: true);
        Assert.All(p72.Bytes[0x2343..0x234A].ToArray(), b => Assert.Equal(0x00, b));
        Assert.Equal("L A, #0ffffh", Instruction(p72, 0x234A), ignoreCase: true);
        Assert.Equal("ST A, off(PWMR0)", Instruction(p72, 0x234D), ignoreCase: true);
        Assert.Equal("ST A, off(PWMR1)", Instruction(p72, 0x234F), ignoreCase: true);
        Assert.All(p72.Bytes[0x2351..0x2354].ToArray(), b => Assert.Equal(0x00, b));
        Assert.Equal("L A, #tbl_5555", Instruction(p72, 0x2354), ignoreCase: true);

        // Nothing in the image reads the port with a computed bit number any more, and nothing stops at 2349h.
        var left = P07BuildTests.Instructions(p72, 0, p72.Length - 1).Where(i => i.Value.StartsWith("MBR C, off(P4)", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(left);
    }

    [AssemblerFact]
    public async Task ThePwmInterruptLeavesP4ThreeAlone() {
        var (p28, p72, _) = await EcuBuilds.Both(Ecu);
        foreach (var at in new[] { 0x0338, 0x0339, 0x033A }) Assert.Equal("NOP", Instruction(p72, at), ignoreCase: true);
        Assert.Equal("CMPB A, r1", Instruction(p72, 0x0337), ignoreCase: true);
        Assert.Equal("CMPB A, #000h", Instruction(p72, 0x033B), ignoreCase: true);
        Assert.Equal("MB P4.3, C", Instruction(p28, 0x0338), ignoreCase: true);
        // Nothing in the P72 image writes P4.3 or P4.2 after the start values.
        var writes = P07BuildTests.Instructions(p72, 0, p72.Length - 1)
            .Where(i => i.Key != 0x22E5 && System.Text.RegularExpressions.Regex.IsMatch(i.Value, @"^(?:(?:SB|RB) (?:off\()?P4\)?\.[23]|MB (?:off\()?P4\)?\.[23], C)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            .ToList();
        Assert.True(writes.Count == 0, $"the P72 image writes P4.2 or P4.3 at 0x{writes.FirstOrDefault().Key:X4}");
    }

    [AssemblerFact]
    public async Task TheIntakeRunnerValveFollowsTheEngineSpeed() {
        const int BlockStart = 0x789A, BlockEnd = 0x7A3E;
        var (p28, p72, map) = await EcuBuilds.Both(Ecu);
        var piece = EcuBuilds.Address(map, "p72_intake_runner");
        Assert.Equal(BlockStart, piece);

        // The site: the automatic gearbox's own use of port B bit 5 is jumped away from; the write stays.
        Assert.Equal($"J label_{piece:x4}", Instruction(p72, 0x4468), ignoreCase: true);
        Assert.Equal("MB P0.5, C", Instruction(p72, 0x448E), ignoreCase: true);
        Assert.Equal("JBR off(00216h).3, label_448d", Instruction(p28, 0x4468), ignoreCase: true);
        Assert.Equal("J label_4468", Instruction(p72, 0x5FCE), ignoreCase: true);

        // The piece: DCh while the valve is closed, D7h while it is open; the output is 1 at or above the threshold.
        string[] expected = [
            "789A LB A, #0dch",
            "789C MB C, P0.5",
            "789F JGE label_78a3",
            "78A1 LB A, #0d7h",
            "78A3 CMPB off(00236h), A",
            "78A6 XORB PSWH, #080h",
            "78A9 J label_448e",
        ];
        Assert.Equal(string.Join("\n", expected), EcuBuilds.Listed(p72, BlockStart, 0x78AB), ignoreCase: true);

        // The rest of the free run is fill, and the P28 build leaves all of it fill.
        var end = EcuBuilds.Address(map, "p72_code_end");
        Assert.Equal(Places.Single(p => p.Name == "P72 routines").Last, end - 1);
        Assert.All(p72.Bytes[end..BlockEnd].ToArray(), b => Assert.Equal(0xFF, b));
        Assert.All(p28.Bytes[BlockStart..BlockEnd].ToArray(), b => Assert.Equal(0xFF, b));

        // Port B bit 5 is written at 448Eh and, behind a flag that is never set with this calibration, at 47E8h.
        var writes = P07BuildTests.Instructions(p72, 0, p72.Length - 1)
            .Where(i => System.Text.RegularExpressions.Regex.IsMatch(i.Value, @"^(?:(?:SB|RB) P0\.5|MB P0\.5, C)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            .Select(i => i.Key);
        Assert.Equal([0x448E, 0x47E8], writes);
        Assert.Equal(0x00, p72.Bytes[0x600C]);
    }
}
