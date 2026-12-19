using HRE.Core;
using HRE.Definitions;

namespace HRE.Build;

/// <summary>Turns a tune, the base it is made on and the ECU that was picked into a ROM image.</summary>
public static class TuneBuilder {
    /// <summary>
    /// Assembles the base with the tune's features and options (the base's defaults where the tune
    /// says nothing) and the number of the ECU, applies the tune's edits, fixes the checksum and
    /// resolves the definitions against the symbol map. The image and the symbol map are written to
    /// <paramref name="buildDirectory"/> as <c>&lt;base id&gt;.bin</c> and <c>&lt;base id&gt;.map.json</c>;
    /// nothing is written into the base's own folder. A feature or option of the tune that the base
    /// does not declare is left out and listed in <see cref="BuildResult.Problems"/>.
    /// </summary>
    /// <exception cref="ArgumentException">The tune is for another base, or the base does not list the ECU.</exception>
    /// <exception cref="HreFormatException">The tune was made on a newer version of the base than the editor has, or it sets an option to a choice the base does not offer.</exception>
    public static async Task<BuildResult> BuildAsync(RomBase romBase, Tune tune, string ecuId, Rasm66kTool assembler, string buildDirectory, CancellationToken cancel = default) {
        if (tune.Base != romBase.Id) throw new ArgumentException($"the tune is for the base {tune.Base}, not {romBase.Id}", nameof(tune));
        if (romBase.AgeOf(tune) == BaseAge.Newer) {
            throw new HreFormatException($"This tune was made on version {tune.BaseVersion} of {romBase.Id}, and this editor has version {romBase.Manifest.Version}. Update the editor to open it.");
        }
        var manifest = romBase.Manifest;
        var ecu = manifest.Ecus.FirstOrDefault(e => e.Id == ecuId) ?? throw new ArgumentException($"the base {romBase.Id} has no ECU {ecuId}", nameof(ecuId));

        buildDirectory = Path.GetFullPath(buildDirectory);
        var defines = new Dictionary<string, long>(StringComparer.Ordinal) { [ProjectManifest.EcuKey] = ecu.Value };
        foreach (var feature in manifest.Features) {
            defines[feature.Key] = tune.Features.GetValueOrDefault(feature.Key, feature.Default) ? 1 : 0;
        }
        foreach (var option in manifest.Options) {
            var name = tune.Options.GetValueOrDefault(option.Key, option.Default);
            var choice = option.Choice(name) ?? throw new HreFormatException($"{option.Key} is set to \"{name}\", which this program does not offer.");
            defines[option.Key] = choice.Value;
        }
        var lacking = LackingSettings(manifest, tune);

        Directory.CreateDirectory(buildDirectory);
        var imagePath = Path.Combine(buildDirectory, romBase.Id + ".bin");
        var assembledPath = imagePath + ".asm";
        var mapPath = Path.Combine(buildDirectory, romBase.Id + ".map.json");
        // Whatever an earlier build left here is not this build's: after a failure the folder holds no image.
        File.Delete(imagePath);
        File.Delete(mapPath);

        AssembleResult assembly;
        try {
            assembly = await assembler.AssembleAsync(romBase.EntryPath, assembledPath, mapPath, defines, manifest.RomSize, cancel);
        } catch {
            TryDelete(assembledPath);
            throw;
        }
        if (!assembly.Succeeded) {
            TryDelete(assembledPath);
            return new BuildResult { Diagnostics = assembly.Diagnostics, Problems = lacking };
        }

        RomImage assembled;
        try {
            assembled = RomImage.Load(assembledPath);
        } finally {
            TryDelete(assembledPath);
        }
        var map = SymbolMap.FromJson(await File.ReadAllTextAsync(mapPath, cancel));
        var (defs, resolveProblems) = ParamDefinitions.Resolve(romBase.Definitions, map);
        var problems = new List<string>(lacking);
        problems.AddRange(resolveProblems);
        var result = new BuildResult { Assembled = assembled, Map = map, Defs = defs, Problems = problems, Diagnostics = assembly.Diagnostics };

        // Every edit that cannot be written is listed, not only the first.
        if (OverlayOps.Misfits(tune.Overlay, assembled, map) is { Count: > 0 } misfits) {
            return result with { Problems = [.. problems, .. misfits.Select(m => m.Message)], Misfits = misfits };
        }
        var image = Checksum.Fix(OverlayOps.Apply(tune.Overlay, assembled, map));
        image.Save(imagePath);
        return result with { Image = image };
    }

    /// <summary>Deletes the intermediate file; a failure to do so must not hide the error that made it unneeded.</summary>
    private static void TryDelete(string path) {
        try {
            File.Delete(path);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            // The leftover is only a temporary file.
        }
    }

    /// <summary>What the tune sets that the base has no feature or option for: features first, then options, each in key order.</summary>
    public static IReadOnlyList<string> LackingSettings(ProjectManifest manifest, Tune tune) {
        var problems = new List<string>();
        foreach (var (key, on) in tune.Features.OrderBy(p => p.Key, StringComparer.Ordinal)) {
            if (manifest.Features.All(f => f.Key != key)) problems.Add($"This tune switches {(on ? "on" : "off")} {key}, which this program does not have.");
        }
        foreach (var key in tune.Options.Keys.Order(StringComparer.Ordinal)) {
            if (manifest.Options.All(o => o.Key != key)) problems.Add($"This tune sets {key}, which this program does not have.");
        }
        return problems;
    }
}
