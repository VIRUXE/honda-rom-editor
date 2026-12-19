namespace HRE.Definitions;

/// <summary>Whether a base can be built for an ECU.</summary>
public enum FitState { Fits, FitsWithOpenPoints, CannotBuild }

/// <summary>
/// The answer for one base and one ECU. <see cref="Points"/> are the open points when the base builds
/// with some, or what differs on the ECU when the base cannot be built for it.
/// </summary>
public sealed record EcuFit(FitState State, IReadOnlyList<string> Points);

/// <summary>Whether a tune was made on an older or a newer version of its base.</summary>
public enum BaseAge { Same, Older, Newer }

public static class EcuFits {
    /// <summary>How the base fits the ECU, from the ECUs the base lists.</summary>
    public static EcuFit Of(RomBase romBase, EcuDef ecu) {
        var listed = romBase.Manifest.Ecus.FirstOrDefault(e => e.Id == ecu.Id);
        if (listed is null) return new EcuFit(FitState.CannotBuild, ecu.Differs.Count > 0 ? ecu.Differs : ["Not studied yet."]);
        return listed.Open.Count == 0 ? new EcuFit(FitState.Fits, []) : new EcuFit(FitState.FitsWithOpenPoints, listed.Open);
    }
}
