using HRE.Definitions;

namespace HRE.Tests;

/// <summary>The P28-230 base built for the P30 against the same base built for the P28.</summary>
[Trait("Category", "Tools")]
public sealed class P30BuildTests {
    private const string Ecu = "p30";

    /// <summary>Every place where the P30 build differs from the P28 build.</summary>
    internal static readonly IReadOnlyList<P07BuildTests.Place> Places = [
        new(0x6004, 0x6004, "barometric sensor"),
        new(0x6006, 0x6006, "injector check"),
        new(0x5EE6, 0x5EE6, "load detector marking (flag)"),
        new(0x5615, 0x5615, "load detector marking (branch)"),
    ];

    [Fact]
    public void TheOpenPointsAreListed() => EcuBuilds.OpenPointsAreListed(Ecu, 5);

    [AssemblerFact]
    public async Task ThePlacesAreSane() {
        var (p28, _, _) = await EcuBuilds.Both(Ecu);
        EcuBuilds.PlacesAreSane(Places, p28);
    }

    [AssemblerFact]
    public async Task TheP30BuildDiffersFromTheP28BuildOnlyAtTheListedPlaces() {
        var (p28, p30, _) = await EcuBuilds.Both(Ecu);
        EcuBuilds.DiffersOnlyAt(Places, p28, p30, Ecu, "of an unchanged tune");
    }

    [AssemblerFact]
    public async Task EveryListedPlaceReallyDiffers() {
        var (p28, p30, _) = await EcuBuilds.Both(Ecu);
        EcuBuilds.EveryPlaceDiffers(Places, p28, p30);
    }

    [AssemblerFact]
    public Task TheP30BuildStillAssemblesWithEveryOptionAndWithEveryFeatureOff() =>
        EcuBuilds.StillDiffersOnlyAtThePlacesWithTheOtherOptions(Places, Ecu);

    private static string Instruction(HRE.Core.RomImage image, int address) => P07BuildTests.Instruction(image, address);

    [AssemblerFact]
    public async Task TheBarometricSensorIsNotRead() {
        var (p28, p30, _) = await EcuBuilds.Both(Ecu);
        Assert.Equal(0x00, p30.Bytes[0x6004]);
        Assert.Equal(0xFF, p28.Bytes[0x6004]);
        // The switch becomes 227h.4 at start-up; with it clear the pressure is the fixed value F9h.
        Assert.Equal("LCB A, tbl_6004", Instruction(p30, 0x5579), ignoreCase: true);
        Assert.Equal("MB off(00227h).4, C", Instruction(p30, 0x557E), ignoreCase: true);
        Assert.Equal("JBR off(00227h).4, label_3c30", Instruction(p30, 0x3C2A), ignoreCase: true);
        Assert.Equal("MOVB 0a4h, #0f9h", Instruction(p30, 0x3C30), ignoreCase: true);
    }

    [AssemblerFact]
    public async Task TheInjectorCheckInputIsNotUsed() {
        var (p28, p30, _) = await EcuBuilds.Both(Ecu);
        Assert.Equal(0xFF, p30.Bytes[0x6006]);
        Assert.Equal(0x00, p28.Bytes[0x6006]);
        // The switch becomes 217h.3 at start-up; with it set both checks of the transition input are jumped over.
        Assert.Equal("LCB A, tbl_6006", Instruction(p30, 0x5589), ignoreCase: true);
        Assert.Equal("MB off(00217h).3, C", Instruction(p30, 0x558E), ignoreCase: true);
        Assert.Equal("JBS off(00117h).3, label_063f", Instruction(p30, 0x062C), ignoreCase: true);
        Assert.Equal("RB TRNSIT.2", Instruction(p30, 0x0637), ignoreCase: true);
        Assert.Equal("SB 09ch.6", Instruction(p30, 0x063C), ignoreCase: true);
        Assert.Equal("JBS off(00117h).3, label_148e", Instruction(p30, 0x147B), ignoreCase: true);
        Assert.Equal("SB 09ch.6", Instruction(p30, 0x148B), ignoreCase: true);
    }

    [AssemblerFact]
    public async Task WhetherALoadDetectorIsFittedComesFromTheMarkingHondasP30ProgramReads() {
        var (p28, p30, _) = await EcuBuilds.Both(Ecu);
        // 216h.0 is bit 6 of multiplexer 1 input 1, inverted, in both builds.
        string[] flag = [
            "55FB LB A, r2",
            "55FC SLLB A",
            "55FD SLLB A",
            "55FE XORB PSWH, #080h",
            "5601 MB off(00216h).0, C",
        ];
        Assert.Equal(string.Join("\n", flag), EcuBuilds.Listed(p30, 0x55FB, 0x5601), ignoreCase: true);
        Assert.Equal("MOV DP, #003c7h", Instruction(p30, 0x76E0), ignoreCase: true);

        // The P30 build copies it to 217h.6 whatever 600Bh holds; the P28 build takes bit 7 of multiplexer 0 input 1.
        string[] inP30 = [
            "5EE4 MB C, off(00216h).0",
            "5EE7 LCB A, tbl_600b",
            "5EEB J label_5615",
        ];
        Assert.Equal(string.Join("\n", inP30), EcuBuilds.Listed(p30, 0x5EE4, 0x5EEB), ignoreCase: true);
        Assert.Equal("SJ label_561c", Instruction(p30, 0x5615), ignoreCase: true);
        Assert.Equal("MB off(00217h).6, C", Instruction(p30, 0x561C), ignoreCase: true);
        Assert.Equal("MB C, off(00216h).2", Instruction(p28, 0x5EE4), ignoreCase: true);
        Assert.Equal("JEQ label_561c", Instruction(p28, 0x5615), ignoreCase: true);

        // The option byte that would switch the whole decoding stays as the P28 has it, so 216h.2 and 216h.5 stay clear.
        Assert.Equal(0xFF, p30.Bytes[0x600B]);
        Assert.Equal("JNE label_55ec", Instruction(p30, 0x55E4), ignoreCase: true);
        Assert.Equal("JNE label_5634", Instruction(p30, 0x5630), ignoreCase: true);
    }
}
