using System.Globalization;
using System.Net.Sockets;
using HRE.Build;
using HRE.Comms;
using HRE.Core;
using HRE.Datalog;
using HRE.Definitions;
using Xunit.Abstractions;

namespace HRE.Tests;

/// <summary>
/// The feed on ROMs that run on the virtual ECU (issue 22): the place it gives is held against
/// the one the firmware itself had worked out for its table lookup, read from the ECU's RAM.
/// </summary>
[Trait("Category", "Tools")]
public class DatalogFeedEcuTests(ITestOutputHelper output) {
    private const string Corpus = "hondaecu/test-roms/";
    private const string Ectune = Corpus + "editors/ectune/eCt-273-v0.0.65.bin";
    private const string Common = Corpus + "hondabase/ecu-roms/P30USDMCivicD16Y8203.BIN";
    private const string P72 = Corpus + "hondabase/ecu-roms/p2p_p75-rom.bin";
    private const string LateP30 = Corpus + "hondabase/xenocron/crome/b/cheoh.bin";
    private const string GoldFramed = Corpus + "hondabase/ecu-roms/crome gold.bin";
    private const string GoldBase = Corpus + "editors/crome/CROME GOLD BASE v0.94.NEW";
    private const string LaterFactory = Corpus + "hondabase/ecu-roms/304stock.bin";
    private const string Uberdata = Corpus + "hondabase/_from-archives/uberdata/Uberdata1.66-blake/Blake1.bin";
    private const string Boost = Corpus + "hondabase/xenocron/crome/d/jeffsciv23.bin";
    private const string Boost1 = Corpus + "hondabase/xenocron/crome/d/11psi-FooK.bin";
    private const string BoostRev = Corpus + "hondabase/xenocron/crome/b/New turbo civic map.bin";
    private const string FlaggedP72 = Corpus + "hondabase/xenocron/crome/d/2.5tune9final.bin";

    /// <summary>
    /// Where a program keeps the place it looks the fuel table up at: the whole part and the
    /// share, two bytes, of the column and of the row on each cam's axis; and where it keeps the
    /// time between two ignition pulses and the pressure, which the frames have.
    /// </summary>
    private sealed record Kept(string Col, string LowRow, string HighRow, string Period, string Map) {
        public static Kept P30 { get; } = new("1d3,1d6,1d7", "1d8,1da,1db", "1d9,1dc,1dd", "0ac,0ad", "0a3");
        public static Kept P72 { get; } = new("1df,1e2,1e3", "1e7,1ea,1eb", "1e8,1ec,1ed", "0c4,0c5", "0bb");
        public static Kept P28 { get; } = new("1bc,1c0,1c1", "1c6,1c2,1c3", "1c7,1c4,1c5", "0c4,0c5", "0bb");
    }

    /// <summary>The place of three bytes: the whole part, and the share in 65536ths.</summary>
    private static double Place(ReadOnlySpan<byte> kept) => kept[0] + (kept[1] | kept[2] << 8) / 65536.0;

    /// <summary>The control channel of a virtual ECU: it sets the engine and reads the ECU's RAM.</summary>
    private sealed class Control(VirtualEcu ecu) : IDisposable {
        private readonly TcpClient client = new("127.0.0.1", ecu.ControlPort);
        private StreamReader? answers;

        public string Ask(string line) {
            client.GetStream().Write(System.Text.Encoding.ASCII.GetBytes(line + "\n"));
            var answer = (answers ??= new StreamReader(client.GetStream())).ReadLine()!;
            Assert.StartsWith("ok", answer, StringComparison.Ordinal);
            return answer;
        }

        public byte[] Ram(string addresses) =>
            [.. Ask("ram " + addresses).Split(' ', StringSplitOptions.RemoveEmptyEntries)[1..].Select(b => byte.Parse(b, NumberStyles.HexNumber, CultureInfo.InvariantCulture))];

        public void Dispose() {
            answers?.Dispose();
            client.Dispose();
        }
    }

    /// <summary>A made-up sensor that gives this lambda at every voltage of the input.</summary>
    private static readonly SensorCurve Bench098 = new("Bench", [new(-1, 0.98), new(6, 0.98)]);

    /// <summary>A feed on a ROM that runs on the virtual ECU, whose engine the test sets.</summary>
    private sealed class Bench : IDisposable {
        private readonly VirtualEcu ecu;
        private readonly TcpLink link;
        private readonly Control control;

        public Bench(string path, IReadOnlyList<ParamDef> defs, bool told = true, string? declared = null, bool valve = false) {
            Image = RomImage.Load(path);
            ecu = new VirtualEcu(path, oneWire: false, seconds: 90, control: true);
            link = TcpLink.Connect("127.0.0.1", ecu.LinePort, TimeSpan.FromSeconds(5));
            control = new Control(ecu);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            DatalogOpening opening;
            do {
                opening = DatalogProtocols.Open(link, Image.Bytes, declared);
                Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), $"the ECU was not found in 20 s: {opening.Problem}");
            } while (opening.Driver is null);
            Driver = opening.Driver;
            Tables = FuelTables.Of(defs)!;
            Reader = new FrameReader(Driver.Layout, Image, Tables) { Sensor = Bench098, WhenNotTold = told ? null : Tables.Low, ValveTellsTable = valve };
            Feed = new DatalogFeed(Driver, Reader, new SampleSettings());
        }

        public RomImage Image { get; }
        public IDatalogDriver Driver { get; }
        public FuelTables Tables { get; }
        public FrameReader Reader { get; }
        public DatalogFeed Feed { get; }

        public string Ask(string line) => control.Ask(line);

        /// <summary>Sets the engine and reads on while the ECU settles on it.</summary>
        public void Engine(string settings) {
            Ask(settings);
            ReadFor(1.5);
        }

        public void ReadFor(double seconds) {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < seconds) Feed.Read();
        }

        /// <summary>A place the ECU has worked out.</summary>
        public double Kept(string addresses) => Place(control.Ram(addresses));

        public byte[] Ram(string addresses) => control.Ram(addresses);

        /// <summary>The next good frame.</summary>
        public FeedResult Next() {
            for (var n = 0; n < 20; n++) {
                if (Feed.Read() is { Read: ReadOutcome.Good } good) return good;
            }
            throw new InvalidOperationException("no good frame in twenty");
        }

        public void Dispose() {
            control.Dispose();
            link.Dispose();
            ecu.Dispose();
        }
    }

    /// <summary>What the pack of a ROM says of it.</summary>
    private static (IReadOnlyList<ParamDef> Defs, string? Protocol) Described(string path) {
        var image = RomImage.Load(path);
        var packs = DefinitionPacks.LoadDirectory(Path.Combine(Workspace.RepositoryRoot, "packs")).Packs;
        var pack = DefinitionPacks.Identify(packs, image)[0].Pack;
        return (pack.Resolve(image).Defs, pack.Datalog?.Protocol);
    }

    private static string InWorkspace(string relative) => Path.Combine(Workspace.Root, relative);

    /// <summary>
    /// At three steady points of the low cam and one of the high cam the place is the ECU's to a
    /// tenth of a cell, in the table the frame says; and readings are counted there.
    /// </summary>
    private void Follows(Bench bench, Kept kept, bool tellsCam = true) {
        Assert.Null(bench.Reader.Problem);
        Assert.Equal(tellsCam, bench.Reader.TellsTable);

        void Holds(string settings, ParamDef table, string row) {
            bench.Engine(settings);
            bench.Feed.Clear();
            var result = bench.Next();
            var reading = result.Reading!.Value;
            var (ecuRow, ecuCol) = (bench.Kept(row), bench.Kept(kept.Col));
            output.WriteLine($"{settings}: {table.Name} row {reading.Row:F2} (ECU {ecuRow:F2}), column {reading.Col:F2} (ECU {ecuCol:F2}), {reading.Rpm:F0} rpm, throttle {reading.Throttle:F1} %, coolant {reading.Coolant:F1}, cut {reading.FuelCut}");
            Assert.Equal((FramePlace.InTable, table), (reading.Place, reading.Table));
            Assert.InRange(reading.Row!.Value - ecuRow, -0.1, 0.1);
            Assert.InRange(reading.Col!.Value - ecuCol, -0.1, 0.1);
            if (reading.Coolant is { } coolant) Assert.InRange(coolant, 85, 91);
            Assert.NotEqual(true, reading.FuelCut);
            // A second of frames on one spot is counted on the table in use and on no other.
            bench.ReadFor(1.2);
            Assert.True(bench.Feed.Cells(table).Samples > 5, $"{bench.Feed.Cells(table).Samples} counted");
            Assert.All(bench.Tables.All.Where(t => t != table), t => Assert.Equal(0, bench.Feed.Cells(t).Samples));
        }

        Holds("rpm=3000 map=60 tps=20 ect=88 speed=60 in_gear", bench.Tables.Low, kept.LowRow);
        Holds("rpm=2200 map=43 tps=30 ect=88 speed=60 in_gear", bench.Tables.Low, kept.LowRow);
        Holds("rpm=4100 map=95 tps=70 ect=88 speed=60 in_gear", bench.Tables.Low, kept.LowRow);
        if (tellsCam) Holds("rpm=6200 map=100 tps=90 ect=88 speed=120 in_gear vtec_pressure", bench.Tables.High!, kept.HighRow);

        // The throttle shut at 3500 rpm: the ECU cuts the fuel, and every ROM here tells of it.
        bench.Engine("rpm=3500 map=20 tps=0 ect=88 speed=60 in_gear");
        bench.Feed.Clear();
        var cut = bench.Next().Reading!.Value;
        output.WriteLine($"shut throttle: cut {cut.FuelCut}, throttle {cut.Throttle:F1} %");
        Assert.InRange(cut.Throttle!.Value, -1, 2);
        Assert.True(cut.FuelCut);
        bench.ReadFor(0.5);
        Assert.Equal(0, bench.Feed.Count(SampleOutcome.Counted));
    }

    [VirtualEcuFact(Ectune)]
    public void EctuneTellsTheCam() {
        var (defs, protocol) = Described(InWorkspace(Ectune));
        using var bench = new Bench(InWorkspace(Ectune), defs, declared: protocol);
        Follows(bench, Kept.P72);
    }

    [VirtualEcuFact(Common)]
    public void TheCommonSingleByteListTellsTheCam() {
        using var bench = new Bench(InWorkspace(Common), Described(InWorkspace(Common)).Defs);
        Assert.IsType<CromeQd2Driver>(bench.Driver);
        Follows(bench, Kept.P30);
    }

    [VirtualEcuFact(FlaggedP72)]
    public void ASingleByteListOfTheP72TypeTellsTheCam() {
        using var bench = new Bench(InWorkspace(FlaggedP72), Described(InWorkspace(FlaggedP72)).Defs);
        Follows(bench, Kept.P72);
    }

    [VirtualEcuFact(GoldFramed)]
    public void TheFramedGoldRomTellsTheCamByTheValve() {
        using var bench = new Bench(InWorkspace(GoldFramed), Described(InWorkspace(GoldFramed)).Defs);
        Assert.IsType<CromeQd3Driver>(bench.Driver);
        Follows(bench, Kept.P30);
    }

    /// <summary>
    /// The Gold ROM comes with the correction by the oxygen sensor switched off, and its frames say
    /// none. In a copy with the switch on, outside the repository, the correction in the frame goes
    /// up while the sensor says lean and down while it says rich, and the fuel follows it.
    /// </summary>
    [VirtualEcuFact(GoldFramed)]
    public void TheFramedGoldRomTellsTheCorrectionByTheOxygenSensor() {
        const string cruise = "rpm=3000 map=45 tps=15 ect=88 speed=60 in_gear ";
        using (var off = new Bench(InWorkspace(GoldFramed), Described(InWorkspace(GoldFramed)).Defs)) {
            // As long as the copy below takes to have a correction, and longer.
            off.Ask(cruise + "o2=0.45");
            off.ReadFor(6);
            foreach (var sensor in new[] { "o2=0.1", "o2=0.9" }) {
                off.Engine(cruise + sensor);
                Assert.Equal(0, off.Next().Reading!.Value.FuelTrim);
            }
        }
        var path = Path.Combine(Path.GetTempPath(), $"hre_oxygen_{Environment.ProcessId}.bin");
        RomImage.Load(InWorkspace(GoldFramed)).With(0x6005, 0xFF).Save(path);
        try {
            using var bench = new Bench(path, Described(path).Defs);
            // The program waits some seconds after the start before it corrects.
            bench.Ask(cruise + "o2=0.45");
            bench.ReadFor(6);
            // The correction, and the product of which it is the last factor.
            (double Trim, double Fuel) At(string settings, double seconds) {
                bench.Ask(settings);
                bench.ReadFor(seconds);
                var trim = bench.Next().Reading!.Value.FuelTrim!.Value;
                var ram = bench.Ram("146,147,148,149");
                var (fuel, kept) = (ram[0] | ram[1] << 8, ram[2] | ram[3] << 8);
                output.WriteLine($"{settings}, {seconds} s: {trim:F1} % (ECU {kept / 327.68 - 100:F1} %), fuel {fuel}");
                // It moves by a few percent a second, and the RAM is read a moment after the frame.
                Assert.InRange(trim - (kept / 327.68 - 100), -2, 2);
                return (trim, fuel);
            }
            // Full throttle ends the correction.
            var lean = At(cruise + "o2=0.1", 5);
            var rich = At(cruise + "o2=0.9", 5);
            var open = At("rpm=4000 map=98 tps=90 ect=88 speed=80 in_gear o2=0.9", 2);
            Assert.Equal(0, open.Trim);
            Assert.InRange(lean.Trim, 10, 50);
            Assert.True(rich.Trim < lean.Trim - 10, $"{rich.Trim} after {lean.Trim}");
            Assert.InRange(lean.Fuel / rich.Fuel / ((100 + lean.Trim) / (100 + rich.Trim)), 0.97, 1.03);
        } finally {
            File.Delete(path);
        }
    }

    [VirtualEcuFact(GoldBase)]
    public void SoDoesTheGoldBase() {
        using var bench = new Bench(InWorkspace(GoldBase), Described(InWorkspace(GoldBase)).Defs);
        Follows(bench, Kept.P30);
    }

    [VirtualEcuFact(P72)]
    public void AListWithoutAFlagIsPlacedInTheTableTheUserSays() {
        var defs = Described(InWorkspace(P72)).Defs;
        using (var bench = new Bench(InWorkspace(P72), defs)) {
            bench.Engine("rpm=3000 map=60 tps=20 ect=88 speed=60 in_gear");
            for (var n = 0; n < 20; n++) Assert.Equal(FramePlace.TableNotKnown, bench.Next().Reading!.Value.Place);
            Assert.Equal((0, 0), (bench.Feed.Cells(bench.Tables.Low).Samples, bench.Feed.Count(SampleOutcome.Counted)));
        }
        using var said = new Bench(InWorkspace(P72), defs, told: false);
        Follows(said, Kept.P72, tellsCam: false);
    }

    /// <summary>
    /// Two lists with the valve and no flag of the table. With the valve taken for it, no frame
    /// says another table than the one the program's own flag has before and after the frame.
    /// </summary>
    [VirtualEcuFact(P72)]
    public void TheValveTellsTheTableOfAP72TypeListOnceItHasSettled() => FollowsTheValve(P72, Kept.P72, "127");

    [VirtualEcuFact(LateP30)]
    public void SoItDoesInAListOfTheP30Type() => FollowsTheValve(LateP30, Kept.P30, "11f");

    private void FollowsTheValve(string rom, Kept kept, string flag) {
        using var bench = new Bench(InWorkspace(rom), Described(InWorkspace(rom)).Defs, valve: true);
        Follows(bench, kept);
        bool High() => (Convert.ToByte(bench.Ask("ram " + flag)[3..], 16) & 0x02) != 0;

        foreach (var (settings, high) in new[] {
            ("rpm=3000 map=60 tps=20 ect=88 speed=60 in_gear", false),
            ("rpm=6200 map=100 tps=90 ect=88 speed=120 in_gear vtec_pressure", true),
            ("rpm=3000 map=60 tps=20 ect=88 speed=60 in_gear", false),
        }) {
            bench.Ask(settings);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var (told, untold, early) = (0, 0, 0);
            FrameReading reading = default;
            while (clock.Elapsed.TotalSeconds < 2) {
                var before = High();
                reading = bench.Next().Reading!.Value;
                if (before != High()) continue;
                if (reading.Table is null) {
                    untold++;
                    // What the valve by itself would have said wrongly.
                    if (reading.Valve != before) early++;
                    continue;
                }
                told++;
                Assert.Equal(before, reading.Table == bench.Tables.High);
            }
            output.WriteLine($"{settings}: {told} frames with a table, {untold} without, {early} of them with the valve ahead of the table");
            Assert.Equal(high, reading.Table == bench.Tables.High);
            Assert.True(told > 10, $"{told} frames with a table");
        }
    }

    /// <summary>The setting that has eCtune's firmware use its second set of maps, written into a copy of the ROM outside the repository.</summary>
    [VirtualEcuFact(Ectune)]
    public void EctuneTellsWhichSetOfMapsIsInUse() {
        var path = Path.Combine(Path.GetTempPath(), $"hre_second_set_{Environment.ProcessId}.bin");
        RomImage.Load(InWorkspace(Ectune)).With(0x61A8, 1).Save(path);
        try {
            var (defs, protocol) = Described(path);
            using var bench = new Bench(path, defs, declared: protocol);
            bench.Engine("rpm=3000 map=60 tps=20 ect=88 speed=60 in_gear");
            Seen(FuelTables.SecondLowName, FuelTables.HighName);
            bench.Engine("rpm=6200 map=100 tps=90 ect=88 speed=120 in_gear vtec_pressure");
            // The firmware takes the high cam some seconds after the start; its own flag says when.
            for (var n = 0; n < 10 && bench.Ask("ram 127") == "ok 00"; n++) bench.ReadFor(0.5);
            bench.ReadFor(0.2);
            Seen(FuelTables.SecondHighName, FuelTables.LowName);

            // The firmware clears the flag of the set and sets it again each time round, and now and
            // then a frame has it cleared: one or two in three hundred.
            void Seen(string table, string never) {
                var seen = Enumerable.Range(0, 300).Select(_ => bench.Next().Reading!.Value.Table!.Name).CountBy(name => name).ToDictionary();
                output.WriteLine(string.Join(", ", seen));
                Assert.InRange(seen[table], 285, 300);
                Assert.DoesNotContain(never, seen.Keys);
            }
        } finally {
            File.Delete(path);
        }
    }

    /// <summary>
    /// Of the byte at 5FAE bits 0 and 1 are about the columns of the first set of maps and bits 2
    /// and 3 about those of the second, which is in use here.
    /// </summary>
    [VirtualEcuFact(Ectune)]
    public void TheSecondSetOfEctuneHasAConditionOfItsOwn() {
        foreach (var (options, bySensor) in new[] { ((byte)0x01, true), ((byte)0x04, false) }) {
            var path = Path.Combine(Path.GetTempPath(), $"hre_second_set_{options}_{Environment.ProcessId}.bin");
            RomImage.Load(InWorkspace(Ectune)).With([(0x61A8, (byte)1), (0x5FAE, options)]).Save(path);
            try {
                var (defs, protocol) = Described(path);
                using var bench = new Bench(path, defs, declared: protocol);
                Assert.Null(bench.Reader.Problem);
                bench.Engine("rpm=4100 map=95 tps=70 ect=88 speed=60 in_gear");
                var reading = bench.Next().Reading!.Value;
                // A frame in the blink of the flag is of the first set.
                while (reading.Table == bench.Tables.Low) reading = bench.Next().Reading!.Value;
                var ecu = bench.Kept(Kept.P72.Col);
                output.WriteLine($"5FAE = {options:X2}: {reading.Place}, column {reading.Col:F2} (ECU {ecu:F2}) {reading.Problem}");
                Assert.Same(bench.Tables.SecondLow, reading.Table);
                if (bySensor) {
                    Assert.InRange(reading.Col!.Value - ecu, -0.1, 0.1);
                    Assert.Contains("which column", bench.Reader.ProblemOf(bench.Tables.Low), StringComparison.Ordinal);
                } else {
                    Assert.Equal(FramePlace.NotPossible, reading.Place);
                    Assert.Contains("which column of Fuel Map 2 (Low Cam)", reading.Problem, StringComparison.Ordinal);
                    // The reading of the sensor belongs to column 4.4 of these: the ECU is elsewhere.
                    Assert.False(ecu is > 3.9 and < 4.9, $"the ECU is at {ecu:F2}");
                }
            } finally {
                File.Delete(path);
            }
        }
    }

    /// <summary>
    /// The place against the ECU's own on programs of which no other test here runs one. Not all of
    /// them have a datalog routine, so the two values it is worked out from come from the RAM.
    /// </summary>
    private void PlacesAreTheEcus(string rom, Kept kept, string pack, bool highRows = true) {
        var path = InWorkspace(rom);
        var image = RomImage.Load(path);
        var found = DefinitionPacks.Identify(DefinitionPacks.LoadDirectory(Path.Combine(Workspace.RepositoryRoot, "packs")).Packs, image)[0].Pack;
        Assert.Equal(pack, found.Id);
        var tables = FuelTables.Of(found.Resolve(image).Defs)!;
        var layout = new DatalogLayout([("rpm_period", 2), ("map", 1), ("tps", 1)]);
        var reader = new FrameReader(layout, image, tables);
        using var ecu = new VirtualEcu(path, oneWire: false, seconds: 30, control: true);
        using var control = new Control(ecu);
        control.Ask("rpm=3000 map=60 tps=20 ect=88 speed=60 in_gear");
        Thread.Sleep(2500);
        foreach (var settings in new[] { "rpm=3000 map=60 tps=20 ect=88 speed=60 in_gear", "rpm=4100 map=95 tps=70 ect=88 speed=60 in_gear" }) {
            control.Ask(settings);
            Thread.Sleep(1000);
            var ram = control.Ram(string.Join(',', kept.Period, kept.Map, kept.Col, kept.LowRow, kept.HighRow));
            byte[] frame = [.. ram[..3], 0];
            var (col, low, high) = (Place(ram.AsSpan(3)), Place(ram.AsSpan(6)), Place(ram.AsSpan(9)));
            var (onLow, onHigh) = (reader.PlaceIn(tables.Low, frame)!.Value, reader.PlaceIn(tables.High!, frame)!.Value);
            output.WriteLine($"{settings}: column {onLow.Col:F2} (ECU {col:F2}), low-cam row {onLow.Row:F2} (ECU {low:F2}), high-cam row {onHigh.Row:F2} (ECU {high:F2})");
            Assert.InRange(col, 1, 8);
            Assert.InRange(onLow.Col - col, -0.1, 0.1);
            Assert.InRange(onHigh.Col - col, -0.1, 0.1);
            Assert.InRange(onLow.Row - low, -0.1, 0.1);
            if (highRows) Assert.InRange(onHigh.Row - high, -0.1, 0.1);
        }
    }

    [VirtualEcuFact(LaterFactory)]
    public void ThePlacesOfTheLaterFactoryProgramAreTheEcus() => PlacesAreTheEcus(LaterFactory, Kept.P28, "obd1-p28");

    /// <summary>The seven images of Uberdata are of engines without VTEC: the engine speeds of the high-cam rows are all zero in them.</summary>
    [VirtualEcuFact(Uberdata)]
    public void ThePlacesOfUberdataAreTheEcus() => PlacesAreTheEcus(Uberdata, Kept.P72, "uberdata-p72", highRows: false);

    [VirtualEcuFact(Boost)]
    public void ThePlacesOfTheBoostToolsAreTheEcus() => PlacesAreTheEcus(Boost, Kept.P30, "crome-p30-boost");

    [VirtualEcuFact(Boost1)]
    public void ThePlacesOfTheOlderBoostToolsAreTheEcus() => PlacesAreTheEcus(Boost1, Kept.P30, "crome-p30-boost1");

    [VirtualEcuFact(BoostRev)]
    public void ThePlacesOfTheBoostToolsWithRevToolsAreTheEcus() => PlacesAreTheEcus(BoostRev, Kept.P30, "crome-p30-boost-rev");

    /// <summary>The P28-230 project built with the stream routine, its frames timed by the ECU's clock.</summary>
    [StreamRomFact]
    public async Task TheStreamIsPlacedInTheTableTheUserSays() {
        var copy = Path.Combine(Path.GetTempPath(), "hre_project_tests", $"p28_feed_{Environment.ProcessId}");
        if (Directory.Exists(copy)) Directory.Delete(copy, recursive: true);
        BuildTests.CopyDirectory(Workspace.P28Base, copy);
        try {
            var project = Project.Open(copy);
            project.SetChoice(ProjectManifest.DatalogProtocolKey, "hre-stream");
            var built = await ProjectBuilder.BuildAsync(project, Tools.Assembler!);
            Assert.True(built.Succeeded, string.Join("\n", built.Diagnostics.Concat<object>(built.Problems)));
            using var bench = new Bench(project.OutputPath, built.Defs, told: false);
            var stream = Assert.IsType<HreStreamDriver>(bench.Driver);
            // The frames of this list do not tell the cam.
            Assert.False(bench.Reader.TellsTable);
            stream.Stream(3);
            Follows(bench, Kept.P30, tellsCam: false);

            // Fifty frames are a second by the ECU's clock.
            var from = bench.Next().Time;
            for (var n = 0; n < 50; n++) Assert.Equal(ReadOutcome.Good, bench.Feed.Read().Read);
            Assert.InRange(bench.Next().Time - from, 0.95, 1.1);
        } finally {
            Directory.Delete(copy, recursive: true);
        }
    }
}
