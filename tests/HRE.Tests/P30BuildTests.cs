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
    ];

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
}
