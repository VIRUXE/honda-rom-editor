using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using HRE.Build;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>
/// The P28-230 base built for one ECU against the same base built for the P28: what the tests of
/// each ECU's build share. Instructions are read back through <see cref="P07BuildTests.Instruction"/>.
/// </summary>
internal static class EcuBuilds {
    /// <summary>Both images of an unchanged tune, and the symbol map of the other ECU's build.</summary>
    internal sealed record Built(RomImage P28, RomImage Other, SymbolMap Map);

    private static readonly ConcurrentDictionary<string, Lazy<Task<Built>>> Pairs = new();

    /// <summary>Builds an unchanged tune for <c>p28</c> and for <paramref name="ecu"/>, once per ECU and test run.</summary>
    internal static Task<Built> Both(string ecu) =>
        Pairs.GetOrAdd(ecu, id => new Lazy<Task<Built>>(() => BuildBothOnce(id))).Value;

    private static async Task<Built> BuildBothOnce(string ecu) {
        var romBase = RomBase.Open(Workspace.P28Base);
        var tune = new Tune { Base = romBase.Id, BaseVersion = romBase.Manifest.Version };
        var (p28, other) = await BuildBothOf(romBase, tune, ecu, "of an unchanged tune");
        return new Built(p28.Image!, other.Image!, other.Map!);
    }

    private static async Task<BuildResult> BuildFor(RomBase romBase, Tune tune, string ecu, string folder) {
        var result = await TuneBuilder.BuildAsync(romBase, tune, ecu, Tools.Assembler!, folder);
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Concat<object>(result.Problems)));
        return result;
    }

    /// <summary>Builds <paramref name="tune"/> for <c>p28</c> and for <paramref name="ecu"/>, and requires both builds to have no problems.</summary>
    private static async Task<(BuildResult P28, BuildResult Other)> BuildBothOf(RomBase romBase, Tune tune, string ecu, string what) {
        var folder = Directory.CreateTempSubdirectory("hre_ecu_");
        try {
            var p28 = await BuildFor(romBase, tune, "p28", Path.Combine(folder.FullName, "p28"));
            var other = await BuildFor(romBase, tune, ecu, Path.Combine(folder.FullName, "other"));
            Assert.True(p28.Problems.Count == 0, $"the p28 build {what} has problems: {string.Join("; ", p28.Problems)}");
            Assert.True(other.Problems.Count == 0, $"the {ecu} build {what} has problems: {string.Join("; ", other.Problems)}");
            return (p28, other);
        } finally {
            TempFolders.Delete(folder.FullName);
        }
    }

    /// <summary>The checksum byte, the last of the image and the only byte every build is allowed to differ in.</summary>
    private static int ChecksumByte(RomImage image) => image.Length - 1;

    /// <summary>Requires the places to lie inside the image, apart from each other and off the checksum byte.</summary>
    internal static void PlacesAreSane(IReadOnlyList<P07BuildTests.Place> places, RomImage image) {
        var checksum = ChecksumByte(image);
        foreach (var place in places) {
            Assert.True(place.First <= place.Last, $"the place {place.Name} starts at 0x{place.First:X4}, after its end 0x{place.Last:X4}");
            Assert.True(place.First >= 0 && place.Last < image.Length, $"the place {place.Name} (0x{place.First:X4}-0x{place.Last:X4}) is not inside the image");
            Assert.False(place.First <= checksum && checksum <= place.Last, $"the place {place.Name} (0x{place.First:X4}-0x{place.Last:X4}) contains the checksum byte");
        }
        var sorted = places.OrderBy(p => p.First).ToList();
        for (var i = 1; i < sorted.Count; i++) {
            Assert.True(sorted[i - 1].Last < sorted[i].First, $"the places {sorted[i - 1].Name} and {sorted[i].Name} overlap");
        }
    }

    /// <summary>Requires the two images to differ only in the checksum byte and inside the listed places.</summary>
    internal static void DiffersOnlyAt(IReadOnlyList<P07BuildTests.Place> places, RomImage p28, RomImage other, string ecu, string what) {
        Assert.Equal(p28.Length, other.Length);
        for (var at = 0; at < p28.Length; at++) {
            if (at == ChecksumByte(p28) || p28.Bytes[at] == other.Bytes[at] || places.Any(p => at >= p.First && at <= p.Last)) continue;
            Assert.Fail($"the {ecu} build {what} differs from the P28 build at 0x{at:X4} ({p28.Bytes[at]:X2} against {other.Bytes[at]:X2}), which is in none of the listed places");
        }
    }

    /// <summary>Requires every listed place to hold a difference between the two images.</summary>
    internal static void EveryPlaceDiffers(IReadOnlyList<P07BuildTests.Place> places, RomImage p28, RomImage other) {
        foreach (var place in places) {
            var differs = Enumerable.Range(place.First, place.Last - place.First + 1).Any(at => p28.Bytes[at] != other.Bytes[at]);
            Assert.True(differs, $"the place {place.Name} (0x{place.First:X4}-0x{place.Last:X4}) holds no difference between the builds");
        }
    }

    /// <summary>
    /// Builds the tune with the HRE stream and with every feature off for both ECUs, and requires
    /// each pair to differ only inside the listed places.
    /// </summary>
    internal static async Task StillDiffersOnlyAtThePlacesWithTheOtherOptions(IReadOnlyList<P07BuildTests.Place> places, string ecu) {
        var romBase = RomBase.Open(Workspace.P28Base);
        var untouched = new Tune { Base = romBase.Id, BaseVersion = romBase.Manifest.Version };
        Assert.NotEmpty(romBase.Manifest.Features);
        (string What, Tune Tune)[] tunes = [
            ("with the HRE stream", untouched with { Options = new Dictionary<string, string> { ["DATALOG_PROTOCOL"] = "hre-stream" } }),
            ("with every feature off", untouched with { Features = romBase.Manifest.Features.ToDictionary(f => f.Key, _ => false) }),
        ];
        foreach (var (what, tune) in tunes) {
            var (p28, other) = await BuildBothOf(romBase, tune, ecu, what);
            DiffersOnlyAt(places, p28.Image!, other.Image!, ecu, what);
        }
    }

    /// <summary>Requires the base's entry for <paramref name="ecu"/> to list <paramref name="count"/> open points, none of them a placeholder.</summary>
    internal static void OpenPointsAreListed(string ecu, int count) {
        var points = RomBase.Open(Workspace.P28Base).Manifest.Ecus.Single(e => e.Id == ecu).Open;
        Assert.True(points.Count == count, $"the {ecu} entry lists {points.Count} open points, not {count}");
        Assert.DoesNotContain(points, p => Regex.IsMatch(p, @"\byet\b", RegexOptions.IgnoreCase));
        Assert.All(points, p => Assert.False(string.IsNullOrWhiteSpace(p)));
    }

    /// <summary>The address of a label of a build, from its symbol map.</summary>
    internal static int Address(SymbolMap map, string label) {
        var symbol = map.Get(label);
        Assert.True(symbol is not null, $"the build has no label {label}");
        return (int)symbol.Value;
    }

    /// <summary>The instructions read back from <paramref name="first"/> to <paramref name="last"/>, as one line each.</summary>
    internal static string Listed(RomImage image, int first, int last) =>
        string.Join("\n", P07BuildTests.Instructions(image, first, last).Select(i => $"{i.Key:X4} {i.Value}"));
}
