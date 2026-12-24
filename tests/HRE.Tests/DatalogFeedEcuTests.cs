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
    private const string GoldFramed = Corpus + "hondabase/ecu-roms/crome gold.bin";
    private const string GoldBase = Corpus + "editors/crome/CROME GOLD BASE v0.94.NEW";
    private const string FlaggedP72 = Corpus + "hondabase/xenocron/crome/d/2.5tune9final.bin";

    /// <summary>
    /// Where a program keeps the place it looks the fuel table up at: the whole part and the
    /// share, two bytes, of the column and of the row on each cam's axis.
    /// </summary>
    private sealed record Kept(string Col, string LowRow, string HighRow) {
        public static Kept P30 { get; } = new("1d3,1d6,1d7", "1d8,1da,1db", "1d9,1dc,1dd");
        public static Kept P72 { get; } = new("1df,1e2,1e3", "1e7,1ea,1eb", "1e8,1ec,1ed");
    }

    /// <summary>A feed on a ROM that runs on the virtual ECU, whose engine the test sets.</summary>
    private sealed class Bench : IDisposable {
        private readonly VirtualEcu ecu;
        private readonly TcpLink link;
        private readonly TcpClient control;
        private readonly StreamReader answers;

        public Bench(string path, IReadOnlyList<ParamDef> defs, bool told = true, string? declared = null) {
            Image = RomImage.Load(path);
            ecu = new VirtualEcu(path, oneWire: false, seconds: 90, control: true);
            link = TcpLink.Connect("127.0.0.1", ecu.LinePort, TimeSpan.FromSeconds(5));
            control = new TcpClient("127.0.0.1", ecu.ControlPort);
            answers = new StreamReader(control.GetStream());
            var clock = System.Diagnostics.Stopwatch.StartNew();
            DatalogOpening opening;
            do {
                opening = DatalogProtocols.Open(link, Image.Bytes, declared);
                Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), $"the ECU was not found in 20 s: {opening.Problem}");
            } while (opening.Driver is null);
            Driver = opening.Driver;
            Tables = FuelTables.Of(defs)!;
            Reader = new FrameReader(Driver.Layout, Image, Tables) { Lambda = _ => 0.98, WhenNotTold = told ? null : Tables.Low };
            Feed = new DatalogFeed(Driver, Reader, new SampleSettings());
        }

        public RomImage Image { get; }
        public IDatalogDriver Driver { get; }
        public FuelTables Tables { get; }
        public FrameReader Reader { get; }
        public DatalogFeed Feed { get; }

        public string Ask(string line) {
            control.GetStream().Write(System.Text.Encoding.ASCII.GetBytes(line + "\n"));
            var answer = answers.ReadLine()!;
            Assert.StartsWith("ok", answer, StringComparison.Ordinal);
            return answer;
        }

        /// <summary>Sets the engine and reads on while the ECU settles on it.</summary>
        public void Engine(string settings) {
            Ask(settings);
            ReadFor(1.5);
        }

        public void ReadFor(double seconds) {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < seconds) Feed.Read();
        }

        /// <summary>A place the ECU has worked out: the whole part, and the share in 65536ths.</summary>
        public double Kept(string addresses) {
            var bytes = Ask("ram " + addresses).Split(' ', StringSplitOptions.RemoveEmptyEntries)[1..].Select(b => int.Parse(b, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();
            return bytes[0] + (bytes[1] | bytes[2] << 8) / 65536.0;
        }

        /// <summary>The next good frame.</summary>
        public FeedResult Next() {
            for (var n = 0; n < 20; n++) {
                if (Feed.Read() is { Read: ReadOutcome.Good } good) return good;
            }
            throw new InvalidOperationException("no good frame in twenty");
        }

        public void Dispose() {
            answers.Dispose();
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
