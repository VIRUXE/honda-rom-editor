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

    /// <summary>A driver, of eCtune's full frame unless another is said, that gives what the test puts in the queue; null is an ECU that does not answer.</summary>
    private sealed class QueueDriver(DatalogLayout? layout = null) : IDatalogDriver {
        public Queue<byte[]?> Frames { get; } = new();

        public DatalogLayout Layout { get; } = layout ?? EctuneDriver.FullFrame;

        public bool Connect() => true;

        /// <summary>What goes on while a frame is on its way.</summary>
        public Action? During { get; set; }

        public ReadOutcome Read(Span<byte> frame) {
            During?.Invoke();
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
        MinLambda = null,
        MaxLambda = null,
    };

    /// <summary>A wideband somebody wired to the input: a lambda of 1 at 100 counts, a line from a hundredth at 1 count to its end at 255.</summary>
    private static readonly SensorCurve Wideband = new("Bench", [new(5 / 255.0, 0.01), new(5, 2.55)]);

    /// <summary>1000 rpm, row 1 of the low cam's table and row 0 of the high cam's, at one of its columns.</summary>
    private static byte[] Ectune(int map, int o2, bool high = false, int injector = 700) => SmallRom.Frame(EctuneDriver.FullFrame,
        ("rpm_period", 1875), ("map", map), ("tps", 0x7F), ("ect", 0x21), ("o2", o2), ("injector", injector), ("ram_3B1", high ? 0x08 : 0));

    /// <summary>The pressure readings of columns 1 and 2, steps 40 and 80.</summary>
    private const int Column1 = 44, Column2 = 64;

    private static (DatalogFeed Feed, HandClock Clock, QueueDriver Driver) Feed(FuelTables? tables, SampleSettings? settings = null) {
        var (clock, driver) = (new HandClock(), new QueueDriver());
        var reader = new FrameReader(driver.Layout, SmallRom.Image, tables) { Sensor = Wideband };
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
    public void TheTimeIsWhenTheFrameHasComeAndNotWhenItWasAskedFor() {
        var (feed, clock, driver) = Feed(Tables);
        driver.During = () => clock.Pass(80);
        driver.Frames.Enqueue(Ectune(Column1, 100));
        driver.Frames.Enqueue(Ectune(Column1, 100));
        Assert.Equal(0.08, feed.Read().Time, 9);
        clock.Pass(20);
        Assert.Equal(0.18, feed.Read().Time, 9);
    }

    [Theory]
    [InlineData(20, SampleOutcome.NoReading)]        // 0.2 less 0.5: an offset that makes no lambda of it
    [InlineData(50, SampleOutcome.NoReading)]        // zero, or as good as
    [InlineData(1, SampleOutcome.NotMeasuring)]      // the first point of the curve
    [InlineData(0, SampleOutcome.NotMeasuring)]      // unplugged
    [InlineData(255, SampleOutcome.NotMeasuring)]    // the last point, the end stop
    public void WhatIsNoLambdaIsCountedOnceByItsReasonAndTheFrameSaysTheRest(int o2, SampleOutcome expected) {
        var (clock, driver) = (new HandClock(), new QueueDriver());
        var reader = new FrameReader(driver.Layout, SmallRom.Image, Tables) { Sensor = new SensorCurve("Bench", Wideband.Points) { Offset = -0.5001 } };
        var feed = new DatalogFeed(driver, reader, Plain, clock);
        var pairs = new List<PairedReading?>();
        foreach (var (count, map) in new[] { (150, Column1), (o2, Column2), (150, Column1) }) {
            driver.Frames.Enqueue(Ectune(map, count));
            var result = feed.Read();
            Assert.Equal(count == o2, result.Reading!.Value.Lambda is null);
            Assert.Equal(count == o2 && expected == SampleOutcome.NotMeasuring, result.Reading.Value.NotMeasuring);
            if (count == o2) Assert.Equal(new SampleResult(expected, null), result.Sample);
            pairs.Add(result.Sample!.Value.Pair);
            clock.Pass(100);
        }
        // The frame says where the engine was all the same: the last mixture was made halfway from its column to the next.
        Assert.Equal(1.5, Assert.NotNull(pairs[2]).Col, 4);
        Assert.Equal((1, 1, 1), (feed.Count(SampleOutcome.NoOperatingPoint), feed.Count(expected), feed.Count(SampleOutcome.Counted)));
        Assert.Equal((3, 1), (feed.Count(ReadOutcome.Good), feed.Cells(SmallRom.Low).Samples));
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

    /// <summary>The values that matter of the single-byte lists with the valve and no flag of the table.</summary>
    private static readonly DatalogLayout WithValve = new([("rpm_period", 2), ("map", 1), ("tps", 1), ("o2", 1), ("ram_022", 1), ("ram_114", 1)]);

    /// <summary>What became of frames that say this of the valve, one at each of these times in ms.</summary>
    private static (DatalogFeed Feed, List<FeedResult> Results) ByValve(IEnumerable<(int At, bool Open)> frames, bool asked = true, bool said = false, int? clearAt = null, FuelTables? tables = null) {
        var (clock, driver) = (new HandClock(), new QueueDriver(WithValve));
        var reader = new FrameReader(WithValve, SmallRom.Image, tables ?? Tables) { Sensor = Wideband, ValveTellsTable = asked, WhenNotTold = said ? SmallRom.Low : null };
        var feed = new DatalogFeed(driver, reader, Plain, clock);
        var (results, now) = (new List<FeedResult>(), 0);
        foreach (var (at, open) in frames) {
            clock.Pass(at - now);
            now = at;
            if (at == clearAt) feed.Clear();
            driver.Frames.Enqueue(SmallRom.Frame(WithValve, ("rpm_period", 1875), ("map", Column1), ("tps", 0x7F), ("o2", 100), ("ram_022", open ? 1 : 0)));
            results.Add(feed.Read());
        }
        return (feed, results);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]    // what the user says does not fill the time after a change
    public void WhereTheValveTellsTheTableNoneIsKnownForHalfASecondAfterItMoved(bool said) {
        // Ten frames a second; the valve opens at 1.0 s and shuts at 2.0.
        var (feed, results) = ByValve(Enumerable.Range(0, 30).Select(n => (n * 100, n is >= 10 and < 20)), said: said);
        for (var n = 0; n < 30; n++) {
            var reading = results[n].Reading!.Value;
            // The first frame can come just after a change, so it starts such a time too.
            var known = n % 10 >= 5;
            Assert.Equal(known ? FramePlace.InTable : FramePlace.TableNotKnown, reading.Place);
            Assert.Equal(!known ? null : n / 10 == 1 ? SmallRom.High : SmallRom.Low, reading.Table);
            Assert.Equal(known, reading.Row is not null && reading.Col is not null);
            // The first frame of each stretch has no place before it.
            Assert.Equal(n % 10 > 5 ? SampleOutcome.Counted : SampleOutcome.NoOperatingPoint, results[n].Sample!.Value.Outcome);
        }
        Assert.Equal((8, 4), (feed.Cells(SmallRom.Low).Samples, feed.Cells(SmallRom.High).Samples));
        Assert.Equal((15, 15), (feed.Count(FramePlace.InTable), feed.Count(FramePlace.TableNotKnown)));
    }

    [Fact]
    public void TheTimeAfterTheValveMovedStartsAgainWithEachMoveAndEachLongHole() {
        // Open for one frame at 1.0 s: it moved at 1.0 and at 1.1. No frames from 2.0 to 2.6: it may have moved meanwhile.
        var times = Enumerable.Range(0, 21).Concat(Enumerable.Range(26, 10));
        var (_, results) = ByValve(times.Select(n => (n * 100, n == 10)));
        var known = results.Where(r => r.Reading!.Value.Place == FramePlace.InTable).Select(r => (int)Math.Round(r.Time * 10));
        Assert.Equal([5, 6, 7, 8, 9, 16, 17, 18, 19, 20, 31, 32, 33, 34, 35], known);
        // A hole of half a second or less does not start it again.
        (_, results) = ByValve([(0, false), (500, false), (1000, false), (1501, false)]);
        Assert.Equal([false, true, true, false], results.Select(r => r.Reading!.Value.Place == FramePlace.InTable));
    }

    [Theory]
    [InlineData(800, new[] { 5, 6, 7, 8, 9, 15, 16, 17, 18, 19 })]     // still since 0 s: the table is known in the next frame
    [InlineData(1200, new[] { 5, 6, 7, 8, 9, 15, 16, 17, 18, 19 })]    // moved at 1.0 s: not before 1.5, and not later
    public void ClearingDoesNotForgetWhenTheValveMoved(int clearAt, int[] known) {
        var (feed, results) = ByValve(Enumerable.Range(0, 20).Select(n => (n * 100, n >= 10)), clearAt: clearAt);
        Assert.Equal(known, Enumerable.Range(0, 20).Where(n => results[n].Reading!.Value.Place == FramePlace.InTable));
        // The counts are those of the frames since.
        Assert.Equal((20 - clearAt / 100, known.Count(n => n * 100 >= clearAt)), (feed.Count(ReadOutcome.Good), feed.Count(FramePlace.InTable)));
    }

    [Fact]
    public void WhileTheTableIsNotKnownNothingIsSaidAgainstOne() {
        // The high cam's table is one no frame can be placed in, which is no matter as long as it may be the other's.
        var tables = new FuelTables(SmallRom.Low, SmallRom.High with { ColAxis = SmallRom.High.ColAxis with { FromMap = null } });
        var (_, results) = ByValve(Enumerable.Range(0, 6).Select(n => (n * 100, true)), tables: tables);
        Assert.All(results.Take(5), r => Assert.Equal((FramePlace.TableNotKnown, null, null), (r.Reading!.Value.Place, r.Reading.Value.Table, r.Reading.Value.Problem)));
        var settled = results[5].Reading!.Value;
        Assert.Equal((FramePlace.NotPossible, tables.High), (settled.Place, settled.Table));
        Assert.Contains("which column of Fuel Map (High Cam)", settled.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void FramesFurtherApartThanTheHoleThatIsBridgedAreNotCounted() {
        // 0.25 s is bridged and more is not, so at 0.4 s nothing has a place.
        var (feed, _) = ByValve(Enumerable.Range(0, 100).Select(n => (n * 400, false)));
        Assert.Equal((0, 100), (feed.Count(SampleOutcome.Counted), feed.Count(SampleOutcome.NoOperatingPoint)));
        (feed, _) = ByValve(Enumerable.Range(0, 100).Select(n => (n * 250, false)));
        Assert.Equal((97, 3), (feed.Count(SampleOutcome.Counted), feed.Count(SampleOutcome.NoOperatingPoint)));
    }

    [Fact]
    public void UnlessItIsAskedForTheValveChangesNothing() {
        (int, bool)[] frames = [(0, false), (100, true), (200, true), (300, false)];
        Assert.All(ByValve(frames, asked: false).Results, r => Assert.Equal(FramePlace.TableNotKnown, r.Reading!.Value.Place));
        Assert.All(ByValve(frames, asked: false, said: true).Results, r => Assert.Same(SmallRom.Low, r.Reading!.Value.Table));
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
    private static (DatalogFeed Feed, HandClock Clock, HreStreamDriver Driver) StreamFeed(ScriptedLink link, SampleSettings? settings = null) {
        var image = HreStreamTests.Image(HreStreamTests.About);
        var plan = HreLogging.Plan(image)!;
        var (clock, driver) = (new HandClock(), new HreStreamDriver(link, plan));
        // Its frames do not tell the cam, so the ROM is taken to have one table.
        var reader = new FrameReader(plan.Layout, SmallRom.Image, new FuelTables(SmallRom.Low)) { Sensor = Wideband };
        return (new DatalogFeed(driver, reader, settings ?? Plain, clock), clock, driver);
    }

    private static readonly byte[] Found = HreStreamTests.Frame(1, 1, 0, 1, 2, 12, 0xCA, 0x8E);

    /// <summary>A frame of values; the sequence number and the clock come round as the ECU's do.</summary>
    private static byte[] Values(int sequence, int tick, bool cut = false) {
        var values = HreStreamTests.First[7..^2];
        // The injector time is the second of the two-byte values.
        if (cut) values[2] = values[3] = 0;
        return HreStreamTests.Frame(2, (byte)sequence, (ushort)tick, values);
    }

    private static SampleOutcome Outcome(DatalogFeed feed) => feed.Read().Sample!.Value.Outcome;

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

    [Fact]
    public void AHoleBehindFramesThatWaitedIsFoundByTheSequenceNumbers() {
        // 50 frames a second, 6144 ticks or 19.7 ms apart. The caller stalls after the first; the next
        // seven wait in the adapter, whose buffer is then full, and the 249 after them are lost.
        const int Every = 3 * 2048;
        var numbers = Enumerable.Range(1, 8).Concat(Enumerable.Range(258, 4));
        using var link = new ScriptedLink().Expect([0xE0], Found).Expect([0xC3], [.. numbers.SelectMany(n => Values(1 + n, n * Every))]);
        var (feed, clock, driver) = StreamFeed(link);
        driver.Stream(3);
        const SampleOutcome None = SampleOutcome.NoOperatingPoint, Counted = SampleOutcome.Counted;
        Assert.Equal(None, Outcome(feed));
        clock.Pass(8000);
        // All that follow are read at once. The delay of 50 ms is 2.5 frames, so the fourth has a place.
        Assert.Equal([None, None, None, Counted, Counted, Counted, Counted], Enumerable.Range(0, 7).Select(_ => Outcome(feed)));
        Assert.Equal(0, driver.Missed);
        // 250 frames are 4.92 s, 23 rounds and 28672 ticks: the ECU's clock says 0.09 s, the PC's nothing.
        Assert.Equal([None, None, None, Counted], Enumerable.Range(0, 4).Select(_ => Outcome(feed)));
        Assert.Equal(249, driver.Missed);
    }

    [Theory]
    [InlineData(15, 15 * 2048, 1, true)]     // the slowest stream, one lost: 0.197 s, within a round of 0.21
    [InlineData(15, 15 * 2048, 2, false)]    // two lost: 0.295 s, which the clock says is 0.085
    [InlineData(3, 3 * 2048, 9, true)]       // ten times 19.7 ms: 0.197 s
    [InlineData(3, 3 * 2048, 10, false)]     // eleven: 0.216 s, which the clock says is 0.007
    [InlineData(0, 3125, 19, true)]          // back to back at 10 ms, the slowest seen: 0.2 s
    [InlineData(0, 3125, 21, false)]         // 0.22 s
    [InlineData(0, 2219, 28, true)]          // at 7.1 ms, the fastest: 0.206 s
    [InlineData(0, 2219, 29, false)]         // 0.213 s
    public void AHoleIsBridgedWhileTheClockOfTheEcuCanTellIt(int every, int apart, int lost, bool counted) {
        const int First = 31250, Second = 62500;
        using var link = new ScriptedLink().Expect([0xE0], Found)
            .Expect([(byte)(0xC0 | every)], [.. Values(2, First), .. Values(3, Second), .. Values(4 + lost, Second + (lost + 1) * apart)]);
        var (feed, _, driver) = StreamFeed(link);
        driver.Stream(every);
        feed.Read();
        Assert.Equal(SampleOutcome.Counted, Outcome(feed));
        Assert.Equal(counted ? SampleOutcome.Counted : SampleOutcome.NoOperatingPoint, Outcome(feed));
        Assert.Equal(lost, driver.Missed);
    }

    [Fact]
    public void AFuelCutBeforeTheEcuWasFoundAgainIsOfAnotherClock() {
        using var link = new ScriptedLink()
            .Expect([0xE0], Found).Expect([0xD0], Values(2, 31250, cut: true))
            .Expect([0xE0], Found).Expect([0xD0], Values(2, 62500)).Expect([0xD0], Values(3, 93750));
        var (feed, clock, driver) = StreamFeed(link, Plain with { AfterFuelCut = 0.5 });
        Assert.True(feed.Read().Reading!.Value.FuelCut);
        Assert.True(driver.Connect());
        clock.Pass(100);
        Assert.Equal(SampleOutcome.NoOperatingPoint, Outcome(feed));
        clock.Pass(100);
        // By the numbers, 0.1 s before the reconnect and 0.25 s after it, the cut would be 0.15 s ago.
        Assert.Equal(SampleOutcome.Counted, Outcome(feed));
    }

    [Theory]
    [InlineData(310, 3)]    // the PC's clock says that the hole was a round longer
    [InlineData(100, 53)]   // the sequence numbers do: 51 frames
    public void AFuelCutBeforeALongHoleIsHeldAgainstTheReadingsAfterIt(int passed, int sequence) {
        using var link = new ScriptedLink().Expect([0xE0], Found)
            .Expect([0xD0], Values(2, 31250, cut: true)).Expect([0xD0], Values(sequence, 62500)).Expect([0xD0], Values(sequence + 1, 93750));
        var (feed, clock, _) = StreamFeed(link, Plain with { AfterFuelCut = 0.5 });
        feed.Read();
        clock.Pass(passed);
        Assert.Equal(SampleOutcome.NoOperatingPoint, Outcome(feed));
        clock.Pass(100);
        Assert.Equal(SampleOutcome.FuelCut, Outcome(feed));
    }
}
