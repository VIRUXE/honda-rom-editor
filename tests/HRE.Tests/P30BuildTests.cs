using HRE.Definitions;

namespace HRE.Tests;

/// <summary>The P28-230 base built for the P30 against the same base built for the P28.</summary>
[Trait("Category", "Tools")]
public sealed class P30BuildTests {
    private const string Ecu = "p30";

    /// <summary>Every place where the P30 build differs from the P28 build.</summary>
    internal static readonly IReadOnlyList<P07BuildTests.Place> Places = [];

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
}
