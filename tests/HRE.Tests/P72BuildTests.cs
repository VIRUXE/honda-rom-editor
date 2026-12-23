using HRE.Definitions;

namespace HRE.Tests;

/// <summary>The P28-230 base built for the P72 against the same base built for the P28.</summary>
[Trait("Category", "Tools")]
public sealed class P72BuildTests {
    private const string Ecu = "p72";

    /// <summary>Every place where the P72 build differs from the P28 build.</summary>
    internal static readonly IReadOnlyList<P07BuildTests.Place> Places = [];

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
}
