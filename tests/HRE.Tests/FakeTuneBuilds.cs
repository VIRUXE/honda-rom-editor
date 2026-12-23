using HRE.App;
using HRE.Build;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>
/// Holds builds back until the test lets them go. Open at first; <see cref="Hold"/> closes it for
/// every build that reaches it from then on, <see cref="Release"/> lets them all through.
/// </summary>
internal sealed class BuildGate {
    private readonly Lock gate = new();
    private TaskCompletionSource open = Opened();
    private int started;
    private int cancelled;

    private static TaskCompletionSource Opened() {
        var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.SetResult();
        return source;
    }

    /// <summary>Builds that reached the gate, held or not.</summary>
    public int Started => Volatile.Read(ref started);

    /// <summary>Builds whose token was cancelled while they waited at the gate.</summary>
    public int Cancelled => Volatile.Read(ref cancelled);

    public void Hold() {
        lock (gate) {
            if (open.Task.IsCompleted) open = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    public void Release() {
        lock (gate) open.TrySetResult();
    }

    /// <summary>Waits until the gate is open; throws <see cref="OperationCanceledException"/> when the token is cancelled first.</summary>
    internal async Task Pass(CancellationToken cancel) {
        Interlocked.Increment(ref started);
        Task wait;
        lock (gate) wait = open.Task;
        try {
            await wait.WaitAsync(cancel).ConfigureAwait(false);
        } catch (OperationCanceledException) {
            Interlocked.Increment(ref cancelled);
            throw;
        }
    }
}

/// <summary>
/// Builds of the minibase without the assembler, for the tune session and the window: the contract
/// of <see cref="TuneBuilder.BuildAsync"/> on a made-up image whose bytes say what was asked for.
/// </summary>
internal static class FakeTuneBuilds {
    public const int RomSize = 0x8000;
    public const int TblFuel = 0x200;
    public const int TblFuelRpm = 0x210;
    public const int TblFuelMap = 0x218;
    public const int RevLimit = 0x220;
    public const int EcuByte = 0x120;
    public const int FeatureByte = 0x130;
    public const int OptionByte = 0x131;

    private static string MiniBasePath => Path.Combine(AppContext.BaseDirectory, "fixtures", "minibase");

    /// <summary>The minibase of the tests: id <c>minibase</c>, version 2, ECUs <c>a</c> and <c>b</c>.</summary>
    public static RomBase MiniBase { get; } = RomBase.Open(MiniBasePath);

    public static EcuDef EcuA { get; } = new("a", "Board A", "The board of the tests.", false, null, [], []);
    public static EcuDef EcuB { get; } = new("b", "Board B", "Another board.", true, "a bench in the tests", ["Pin 9 is not used."], []);
    public static EcuDef EcuC { get; } = new("c", "Board C", "A board the program has no build for.", false, null, [], ["Its starter is read elsewhere."]);

    public static IReadOnlyList<EcuDef> Ecus { get; } = [EcuA, EcuB, EcuC];

    /// <summary>
    /// A copy of the minibase, made in <paramref name="folder"/>, with a second option whose choices
    /// have the same texts as two of the first's ("Factory" and "Second routine"). The minibase
    /// itself is left as it is.
    /// </summary>
    public static RomBase MiniBaseWithTwinOptions(string folder) {
        var root = Path.Combine(folder, "minibase");
        Directory.CreateDirectory(root);
        foreach (var file in Directory.GetFiles(MiniBasePath)) File.Copy(file, Path.Combine(root, Path.GetFileName(file)));
        File.AppendAllText(Path.Combine(root, "project.toml"), """

            [[options]]
            key = "IDLE_ROUTINE"
            label = "Idle routine"
            default = "stock"
            doc = "Which routine holds the idle."

            [[options.choices]]
            name = "stock"
            value = 0
            label = "Factory"

            [[options.choices]]
            name = "second"
            value = 1
            label = "Second routine"

            """);
        return RomBase.Open(root);
    }

    public const int IdleTrim = 0x230;
    public const int AddOnByte = 0x300;

    /// <summary>
    /// A kind of ROM made of the images these builds give: the fuel map with its steps and the rev
    /// limiter as the minibase has them, a byte the minibase has no setting for, and an add-on. Its
    /// fingerprint is the byte the build writes for an ECU.
    /// </summary>
    private static DefinitionPack RomPack(string id, string name, byte ecuByte) => DefinitionPacks.Parse($$"""
        id = "{{id}}"
        name = "{{name}}"
        rom_size = 0x8000

        [[fingerprint]]
        bytes = [{ address = 0x120, value = [{{ecuByte}}] }]

        [[param]]
        category = "Fuel"
        name = "Fuel Map (Low Cam)"
        address = 0x200
        kind = "table"
        rows = 2
        cols = 3
        unit = "raw"
        vtec = false
        row_axis = { label = "RPM", address = 0x210 }
        col_axis = { label = "MAP kPa", address = 0x218 }

        [[param]]
        category = "Limits"
        name = "Rev Limiter"
        address = 0x220
        kind = "word"
        min = 0
        max = 65535
        unit = "rpm"

        [[param]]
        category = "Idle"
        name = "Idle Trim"
        address = 0x230
        kind = "byte"

        [[patch]]
        id = "quick-start"
        name = "Quick start"
        steps = [{ address = 0x300, old = [0xFF], new = [0x01] }]
        """);

    /// <summary>The kind of ROM a build for the first ECU of the minibase is.</summary>
    public static DefinitionPack MiniRomPack { get; } = RomPack("mini-rom", "Mini program", 0x11);

    /// <summary>Another kind of ROM with tables of the same names: an image whose ECU byte is 0x33.</summary>
    public static DefinitionPack OtherRomPack { get; } = RomPack("other-rom", "Other program", 0x33);

    /// <summary>
    /// A copy of the minibase, made in <paramref name="folder"/>, that takes tables from
    /// <see cref="MiniRomPack"/> and <see cref="OtherRomPack"/>. The minibase itself is left as it is.
    /// </summary>
    public static RomBase MiniBaseTakingRoms(string folder) {
        var root = Path.Combine(folder, "minibase");
        Directory.CreateDirectory(root);
        foreach (var file in Directory.GetFiles(MiniBasePath)) File.Copy(file, Path.Combine(root, Path.GetFileName(file)));
        File.AppendAllText(Path.Combine(root, "project.toml"), "\n[[imports]]\npack = \"mini-rom\"\n\n[[imports]]\npack = \"other-rom\"\n");
        return RomBase.Open(root);
    }

    /// <summary>The context of the fake builds with a minibase that takes tables from ROMs; builds go into <c>builds</c> inside the folder.</summary>
    public static TuneContext ImportContext(string folder, BuildGate? gate = null) =>
        new([MiniBaseTakingRoms(folder)], Ecus, Path.Combine(folder, "builds")) { Build = Build(gate), AssemblerPlaces = ["C:\\nowhere\\rasm66k.exe"] };

    /// <summary>The ROM the fake builds give for the first ECU with nothing changed: the program's own ROM.</summary>
    public static RomImage ProgramRom() {
        var folder = Directory.CreateTempSubdirectory("hre_programrom_").FullName;
        try {
            var built = Build(null)(MiniBase, new Tune { Base = MiniBase.Id, BaseVersion = MiniBase.Manifest.Version }, "a", folder, CancellationToken.None).GetAwaiter().GetResult();
            return built.Image!;
        } finally {
            TempFolders.Delete(folder);
        }
    }

    public static TuneContext Context(string buildRoot, BuildGate? gate = null) =>
        new([MiniBase], Ecus, buildRoot) { Build = Build(gate), AssemblerPlaces = ["C:\\nowhere\\rasm66k.exe"] };

    /// <summary>
    /// A build that keeps the contract of <see cref="TuneBuilder.BuildAsync"/>: an ECU the base does
    /// not list is an <see cref="ArgumentException"/>, an option set to a choice the base does not
    /// offer an <see cref="HreFormatException"/>; the image goes into the build folder as
    /// <c>minibase.bin</c>; an edit that cannot be applied gives a result without an image.
    /// </summary>
    public static BuildTune Build(BuildGate? gate) => async (romBase, tune, ecuId, buildFolder, cancel) => {
        if (tune.Base != romBase.Id) throw new ArgumentException($"the tune is for the base {tune.Base}, not {romBase.Id}", nameof(tune));
        var manifest = romBase.Manifest;
        var ecu = manifest.Ecus.FirstOrDefault(e => e.Id == ecuId) ?? throw new ArgumentException($"the base {romBase.Id} has no ECU {ecuId}", nameof(ecuId));
        var protocol = manifest.Options.Single(o => o.Key == ProjectManifest.DatalogProtocolKey);
        var name = tune.Options.GetValueOrDefault(protocol.Key, protocol.Default);
        var choice = protocol.Choice(name) ?? throw new HreFormatException($"{protocol.Key} is set to \"{name}\", which this program does not offer.");
        var featureX = manifest.Features.Single(f => f.Key == "FEATURE_X");
        var on = tune.Features.GetValueOrDefault(featureX.Key, featureX.Default);

        if (gate is not null) await gate.Pass(cancel).ConfigureAwait(false);
        cancel.ThrowIfCancellationRequested();

        var bytes = new byte[RomSize];
        Array.Fill(bytes, (byte)0xFF);
        void Put(int at, params byte[] values) => values.CopyTo(bytes, at);
        Put(TblFuel, 0x40, 0x41, 0x42, 0x43, 0x44, 0x45);
        Put(TblFuelRpm, 0x10, 0x20);
        Put(TblFuelMap, 0x30, 0x40, 0x50);
        Put(RevLimit, 0x1F, 0x40);
        Put(EcuByte, ecu.Value == 0 ? (byte)0x11 : (byte)0x22);
        Put(FeatureByte, on ? (byte)1 : (byte)0);
        Put(OptionByte, (byte)choice.Value);
        var assembled = new RomImage(bytes);
        var map = new SymbolMap(RomSize, "main.asm", [
            Symbol("tbl_fuel", TblFuel),
            Symbol("tbl_fuel_rpm", TblFuelRpm),
            Symbol("tbl_fuel_map", TblFuelMap),
            Symbol("rev_limit", RevLimit),
            Symbol("ecu_byte", EcuByte),
            Symbol("feature_byte", FeatureByte),
            Symbol("option_byte", OptionByte),
        ]);
        var defs = ParamDefinitions.Resolve(romBase.Definitions, map).Defs;
        var problems = TuneBuilder.LackingSettings(manifest, tune);
        var result = new BuildResult { Assembled = assembled, Map = map, Defs = defs, Problems = problems };

        Directory.CreateDirectory(buildFolder);
        var imagePath = Path.Combine(buildFolder, romBase.Id + ".bin");
        File.Delete(imagePath);
        if (OverlayOps.Misfits(tune.Overlay, assembled, map) is { Count: > 0 } misfits) {
            return result with { Problems = [.. problems, .. misfits.Select(m => m.Message)], Misfits = misfits };
        }
        var image = Checksum.Fix(OverlayOps.Apply(tune.Overlay, assembled, map));
        image.Save(imagePath);
        return result with { Image = image };
    };

    private static SymbolEntry Symbol(string name, int value) => new(name, value, SymbolKind.Label, "main.asm", 1);

    /// <summary>Writes a tune file into the folder and returns its path.</summary>
    public static string WriteTune(string folder, string name, string text) {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        return path;
    }
}
