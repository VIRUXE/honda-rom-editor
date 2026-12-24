using HRE.Comms;
using HRE.Core;
using HRE.Datalog;

namespace HRE.Tests;

/// <summary>The loop that reads a driver and feeds the sample pipeline: which clock, which table, and what is counted of it (issue 22).</summary>
public class DatalogFeedTests {
    /// <summary>A PC clock that stands still until the test moves it on.</summary>
    private sealed class HandClock : TimeProvider {
        private long milliseconds = 5000;

        public override long TimestampFrequency => 1000;

        public override long GetTimestamp() => milliseconds;

        public void Pass(int more) => milliseconds += more;
    }

    /// <summary>A driver of eCtune's full frame that gives what the test puts in the queue; null is an ECU that does not answer.</summary>
    private sealed class QueueDriver : IDatalogDriver {
        public Queue<byte[]?> Frames { get; } = new();

        public DatalogLayout Layout => EctuneDriver.FullFrame;

        public bool Connect() => true;

        public ReadOutcome Read(Span<byte> frame) {
            if (!Frames.TryDequeue(out var next)) throw new LinkException("the adapter was unplugged");
            if (next is null) return ReadOutcome.NoReply;
            next.CopyTo(frame);
            return ReadOutcome.Good;
        }
    }

    private static readonly FuelTables Tables = new(SmallRom.Low, SmallRom.High);

    /// <summary>A constant delay of 50 ms and no filter; each test switches on what it is about.</summary>
    private static readonly SampleSettings Plain = new() {
        Delay = new TransportDelay(0.05, 0),
        MaxThrottleRate = null,
        MinCoolant = null,
        AfterFuelCut = null,
    };

    /// <summary>A lambda of 1 at 100 counts, for a wideband somebody wired to the input.</summary>
    private static double? Wideband(int count) => count == 0 ? null : count / 100.0;

    /// <summary>1000 rpm, row 1 of the low cam's table and row 0 of the high cam's, at one of its columns.</summary>
    private static byte[] Ectune(int map, int o2, bool high = false, int injector = 700) => SmallRom.Frame(EctuneDriver.FullFrame,
        ("rpm_period", 1875), ("map", map), ("tps", 0x7F), ("ect", 0x21), ("o2", o2), ("injector", injector), ("ram_3B1", high ? 0x08 : 0));

    /// <summary>The pressure readings of columns 1 and 2, steps 40 and 80.</summary>
    private const int Column1 = 44, Column2 = 64;

    private static (DatalogFeed Feed, HandClock Clock, QueueDriver Driver) Feed(FuelTables? tables, SampleSettings? settings = null) {
        var (clock, driver) = (new HandClock(), new QueueDriver());
        var reader = new FrameReader(driver.Layout, SmallRom.Image, tables) { Lambda = Wideband };
        return (new DatalogFeed(driver, reader, settings ?? Plain, clock), clock, driver);
    }

    [Fact]
    public void AFrameIsReadPlacedAndCountedAtTheTimeOfThePcClock() {
        var (feed, clock, driver) = Feed(Tables);
        driver.Frames.Enqueue(Ectune(Column1, 100));
        driver.Frames.Enqueue(Ectune(Column2, 90));
        var first = feed.Read();
        Assert.Equal((ReadOutcome.Good, 0.0), (first.Read, first.Time));
        Assert.Equal(SampleOutcome.NoOperatingPoint, first.Sample!.Value.Outcome);
        clock.Pass(100);
        var second = feed.Read();
        Assert.Equal(0.1, second.Time, 9);
        Assert.Same(SmallRom.Low, second.Reading!.Value.Table);
        // Made 50 ms before, halfway from column 1 to column 2.
        var pair = Assert.NotNull(second.Sample!.Value.Pair);
        Assert.Equal(1, pair.Row, 4);
        Assert.Equal(1.5, pair.Col, 4);
        Assert.Equal(0.9, pair.Lambda, 9);
        var cell = Assert.NotNull(feed.Cells(SmallRom.Low).Cell(1, 1));
        Assert.Equal(0.5, cell.Weight, 4);
        Assert.Equal(0.9, cell.Lambda, 9);
        Assert.Equal(0, feed.Cells(SmallRom.High).Samples);
        Assert.Equal((2, 0, 2, 1), (feed.Count(ReadOutcome.Good), feed.Count(ReadOutcome.NoReply), feed.Count(FramePlace.InTable), feed.Count(SampleOutcome.Counted)));
        Assert.Equal(Ectune(Column2, 90), feed.Frame.ToArray());
    }

    [Fact]
    public void EachCamHasItsCellsAndNothingIsPairedAcrossTheChange() {
        var (feed, clock, driver) = Feed(Tables);
        var outcomes = new List<SampleOutcome>();
        foreach (var high in new[] { false, false, true, true, false, false }) {
            driver.Frames.Enqueue(Ectune(Column1, 100, high));
            outcomes.Add(feed.Read().Sample!.Value.Outcome);
            clock.Pass(100);
        }
        // The first frame after each change has no place before it in its own table.
        const SampleOutcome Alone = SampleOutcome.NoOperatingPoint, Counted = SampleOutcome.Counted;
        Assert.Equal([Alone, Counted, Alone, Counted, Alone, Counted], outcomes);
        Assert.Equal((2, 1), (feed.Cells(SmallRom.Low).Samples, feed.Cells(SmallRom.High).Samples));
        // 1000 rpm is row 1 for the one and row 0 for the other.
        Assert.NotNull(feed.Cells(SmallRom.Low).Cell(1, 1));
        Assert.NotNull(feed.Cells(SmallRom.High).Cell(0, 1));
        Assert.Throws<ArgumentException>(() => feed.Cells(SmallRom.SecondLow));
    }

    [Fact]
    public void AFuelCutBeforeTheCamsChangedIsHeldAgainstTheReadingsAfter() {
        var (feed, clock, driver) = Feed(Tables, Plain with { AfterFuelCut = 0.1 });
        driver.Frames.Enqueue(Ectune(Column1, 100));
        driver.Frames.Enqueue(Ectune(Column1, 100, injector: 0));
        foreach (var _ in Enumerable.Range(0, 3)) driver.Frames.Enqueue(Ectune(Column1, 100, high: true));
        var outcomes = new List<SampleOutcome>();
        while (driver.Frames.Count > 0) {
            outcomes.Add(feed.Read().Sample!.Value.Outcome);
            clock.Pass(60);
        }
        // At 0, 60, 120, 180 and 240 ms: made at 130 ms is 70 ms after the cut of 60 ms, and at 190 ms 130.
        Assert.Equal([SampleOutcome.NoOperatingPoint, SampleOutcome.FuelCut, SampleOutcome.NoOperatingPoint, SampleOutcome.FuelCut, SampleOutcome.Counted], outcomes);
    }

    [Fact]
    public void ARequestThatFailsGivesNoSampleAndIsCounted() {
        var (feed, clock, driver) = Feed(Tables);
        foreach (var frame in new[] { Ectune(Column1, 100), null, Ectune(Column1, 100), null, null, Ectune(Column1, 100) }) driver.Frames.Enqueue(frame);
        var results = new List<FeedResult>();
        while (driver.Frames.Count > 0) {
            results.Add(feed.Read());
            clock.Pass(100);
        }
        Assert.Equal((ReadOutcome.NoReply, null, null), (results[1].Read, results[1].Reading, results[1].Sample));
        // One lost, a hole of 0.2 s, is bridged; two, 0.3 s, are not.
        Assert.Equal(SampleOutcome.Counted, results[2].Sample!.Value.Outcome);
        Assert.Equal(SampleOutcome.NoOperatingPoint, results[5].Sample!.Value.Outcome);
        Assert.Equal((3, 3), (feed.Count(ReadOutcome.Good), feed.Count(ReadOutcome.NoReply)));
        // A lost adapter is the caller's to deal with.
        Assert.Throws<LinkException>(() => feed.Read());
    }

    [Fact]
    public void AFrameThatCannotBePlacedStillTellsOfTheEngine() {
        var (feed, clock, driver) = Feed(null);
        driver.Frames.Enqueue(Ectune(Column1, 100));
        var result = feed.Read();
        Assert.Equal((FramePlace.NotPossible, 1000.0, null), (result.Reading!.Value.Place, result.Reading.Value.Rpm, result.Sample));

        // The pressure sensor gives what the ECU does not take: nothing is paired across it.
        (feed, clock, driver) = Feed(Tables);
        foreach (var map in new[] { Column1, 0xFF, Column1, Column1 }) driver.Frames.Enqueue(Ectune(map, 100));
        var outcomes = new List<SampleOutcome>();
        while (driver.Frames.Count > 0) {
            outcomes.Add(feed.Read().Sample!.Value.Outcome);
            clock.Pass(100);
        }
        Assert.Equal([SampleOutcome.NoOperatingPoint, SampleOutcome.NoOperatingPoint, SampleOutcome.NoOperatingPoint, SampleOutcome.Counted], outcomes);
        Assert.Equal((3, 1), (feed.Count(FramePlace.InTable), feed.Count(FramePlace.PressureNotTaken)));
    }

    [Fact]
    public void ClearingForgetsTheReadingsAndTheCounts() {
        var (feed, clock, driver) = Feed(Tables);
        for (var n = 0; n < 3; n++) driver.Frames.Enqueue(Ectune(Column1, 100));
        feed.Read();
        clock.Pass(100);
        Assert.Equal(SampleOutcome.Counted, feed.Read().Sample!.Value.Outcome);
        feed.Clear();
        Assert.Equal((0, 0, 0, 0), (feed.Cells(SmallRom.Low).Samples, feed.Count(ReadOutcome.Good), feed.Count(FramePlace.InTable), feed.Count(SampleOutcome.Counted)));
        clock.Pass(100);
        Assert.Equal(SampleOutcome.NoOperatingPoint, feed.Read().Sample!.Value.Outcome);
    }

    [Fact]
    public void TheReaderIsOfTheDriversFrames() =>
        Assert.Throws<ArgumentException>(() => new DatalogFeed(new QueueDriver(), new FrameReader(EctuneDriver.ShortFrame, SmallRom.Image, Tables), Plain));

    /// <summary>The HRE stream driver, whose ID frame came at tick 0, one tick being 3.2 microseconds and 31250 of them 0.1 s.</summary>
    private static (DatalogFeed Feed, HandClock Clock, HreStreamDriver Driver) StreamFeed(ScriptedLink link) {
        var image = HreStreamTests.Image(HreStreamTests.About);
        var plan = HreLogging.Plan(image)!;
        var (clock, driver) = (new HandClock(), new HreStreamDriver(link, plan));
        // Its frames do not tell the cam, so the ROM is taken to have one table.
        var reader = new FrameReader(plan.Layout, SmallRom.Image, new FuelTables(SmallRom.Low)) { Lambda = Wideband };
        return (new DatalogFeed(driver, reader, Plain, clock), clock, driver);
    }

    private static readonly byte[] Found = HreStreamTests.Frame(1, 1, 0, 1, 2, 12, 0xCA, 0x8E);

    private static byte[] Values(byte sequence, int tick) => HreStreamTests.Frame(2, sequence, (ushort)tick, HreStreamTests.First[7..^2]);

    [Fact]
    public void TheStreamIsTimedByTheClockOfTheEcu() {
        using var link = new ScriptedLink().Expect([0xE0], Found).Expect([0xD0], Values(2, 31250)).Expect([0xD0], Values(3, 62500));
        var (feed, clock, _) = StreamFeed(link);
        Assert.Equal(0.1, feed.Read().Time, 6);
        // The adapter held the frame back for 60 ms; the ECU copied its values 0.1 s after the last.
        clock.Pass(160);
        var second = feed.Read();
        Assert.Equal(0.2, second.Time, 6);
        Assert.Equal(SampleOutcome.Counted, second.Sample!.Value.Outcome);
    }

    [Theory]
    [InlineData(150, true)]
    [InlineData(195, true)]
    [InlineData(205, false)]
    [InlineData(310, false)]    // the ECU's clock came round once: 0.1 + 0.21 s
    public void WhereThePcClockSaysTheHoleWasLongerNothingIsPairedAcrossIt(int passed, bool counted) {
        using var link = new ScriptedLink().Expect([0xE0], Found).Expect([0xD0], Values(2, 31250)).Expect([0xD0], Values(3, 62500));
        var (feed, clock, _) = StreamFeed(link);
        feed.Read();
        clock.Pass(passed);
        Assert.Equal(counted ? SampleOutcome.Counted : SampleOutcome.NoOperatingPoint, feed.Read().Sample!.Value.Outcome);
    }

    [Fact]
    public void WhenTheEcuIsFoundAgainItsClockHasStartedAgain() {
        // After the silence the driver finds the ECU again by itself; the new time, 0.2 s, is later than the last, 0.1 s.
        using var link = new ScriptedLink()
            .Expect([0xE0], Found).Expect([0xD0], Values(2, 31250)).Expect([0xD0], [])
            .Expect([0xE0], Found).Expect([0xD0], Values(2, 62500)).Expect([0xD0], Values(3, 93750 - 65536))
            .Expect([0xE0], Found).Expect([0xD0], Values(2, 62500)).Expect([0xD0], Values(3, 93750 - 65536));
        var (feed, clock, driver) = StreamFeed(link);
        feed.Read();
        Assert.Equal(ReadOutcome.NoReply, feed.Read().Read);
        clock.Pass(100);
        var again = feed.Read();
        Assert.Equal((0.2, SampleOutcome.NoOperatingPoint), (Math.Round(again.Time, 6), again.Sample!.Value.Outcome));
        clock.Pass(100);
        Assert.Equal(SampleOutcome.Counted, feed.Read().Sample!.Value.Outcome);
        // The same when the caller finds it.
        Assert.True(driver.Connect());
        Assert.Equal(3, driver.TimesFound);
        clock.Pass(100);
        Assert.Equal(SampleOutcome.NoOperatingPoint, feed.Read().Sample!.Value.Outcome);
        clock.Pass(100);
        Assert.Equal(SampleOutcome.Counted, feed.Read().Sample!.Value.Outcome);
        Assert.True(link.Finished);
    }

    [Fact]
    public void OneFrameLostFromTheSlowestStreamIsBridged() {
        // 15 x 6.55 ms between frames: 0.1966 s with one lost, and both clocks say so.
        const int Every = 15 * 2048;
        using var link = new ScriptedLink().Expect([0xE0], Found).Expect([0xD0], Values(2, Every)).Expect([0xD0], Values(4, 3 * Every - 65536));
        var (feed, clock, _) = StreamFeed(link);
        feed.Read();
        clock.Pass(200);
        var after = feed.Read();
        Assert.Equal(3 * Every * 3.2e-6, after.Time, 6);
        Assert.Equal(SampleOutcome.Counted, after.Sample!.Value.Outcome);
    }
}
