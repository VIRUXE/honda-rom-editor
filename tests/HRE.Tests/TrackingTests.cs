using HRE.App;
using HRE.Build;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>
/// How a change of a built image becomes edits of a tune, over the programs Honda ROM Editor ships:
/// whatever byte of a table or a setting is changed on screen, the edits the window takes from it
/// write that same byte, and only it, when the tune is built again.
/// </summary>
public sealed class TrackingTests : IDisposable {
    private readonly List<string> made = [];

    public void Dispose() {
        foreach (var folder in made) TempFolders.Delete(folder);
    }

    [AssemblerFact]
    public void EveryByteOfEveryShippedDefinitionComesBackFromItsEdits() {
        var folder = Directory.CreateTempSubdirectory("hre_tracking_").FullName;
        made.Add(folder);
        // The programs as the application loads them, from the repository's bases folder.
        var context = AppStartup.LoadTunes(Workspace.RepositoryRoot);
        Assert.Empty(context.Errors);
        Assert.NotEmpty(context.Bases);
        var failures = new List<string>();
        var checkedBytes = 0;
        foreach (var romBase in context.Bases) {
            foreach (var ecu in romBase.Manifest.Ecus) {
                var tune = new Tune { Base = romBase.Id, BaseVersion = romBase.Manifest.Version };
                var built = TuneBuilder.BuildAsync(romBase, tune, ecu.Id, Tools.Assembler!, Path.Combine(folder, romBase.Id, ecu.Id)).WaitAsync(TimeSpan.FromMinutes(1)).GetAwaiter().GetResult();
                Assert.True(built.Succeeded, $"{romBase.Id} for {ecu.Id} did not build");
                var (image, assembled, map) = (built.Image!, built.Assembled!, built.Map!);
                var checksumAt = romBase.Manifest.RomSize - 1;
                Assert.NotEmpty(built.Defs);
                foreach (var def in built.Defs) {
                    foreach (var span in def.Spans()) {
                        for (var at = span.Start; at < span.End; at++) {
                            // Changed as a cell or a field would change it, then followed into the tune as the window follows it.
                            var edited = image.With([(at, (byte)(image[at] ^ 0xA5))]);
                            var overlay = OverlayOps.TrackChange(tune.Overlay, image, edited, assembled, built.Defs, map, checksumAt);
                            var misfits = OverlayOps.Misfits(overlay, image, map);
                            var back = misfits.Count == 0 ? OverlayOps.Apply(overlay, image, map) : image;
                            checkedBytes++;
                            if (!back.Bytes.SequenceEqual(edited.Bytes)) {
                                failures.Add($"{romBase.Id} for {ecu.Id}: {def.Name}, byte 0x{at:X4} ({string.Join(", ", overlay.Edits.Select(e => $"{e.Symbol}+{e.Offset}={e.Value}"))})");
                            }
                        }
                    }
                }
            }
        }
        Assert.True(checkedBytes > 0);
        Assert.True(failures.Count == 0, $"{failures.Count} of {checkedBytes} bytes do not come back from their edits:\n{string.Join("\n", failures.Take(20))}");
    }
}
