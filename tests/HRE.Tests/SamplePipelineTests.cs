using HRE.Datalog;
using Xunit.Abstractions;

namespace HRE.Tests;

/// <summary>
/// The sample pipeline (issue 21): each lambda reading paired with where the engine was one
/// transport delay earlier, and the filters that keep out the readings that say nothing about
/// the cell they would be counted on, each with its reason.
/// </summary>
public class SamplePipelineTests(ITestOutputHelper output) {
    /// <summary>A constant delay of 0.2 s and no filter; each test switches on what it is about.</summary>
    private static readonly SampleSettings Plain = new() {
        Delay = new TransportDelay(0.2, 0),
        MaxThrottleRate = null,
        MinCoolant = null,
        AfterFuelCut = null,
        MinLambda = null,
        MaxLambda = null,
    };

    /// <summary>A steady warm engine, on cell (1, 1), at <paramref name="time"/> seconds.</summary>
    private static Sample At(double time) => new() {
        Time = time,
        Row = 1,
        Col = 1,
        Rpm = 3000,
        Lambda = 1,
        Throttle = 20,
        Coolant = 88,
        FuelCut = false,
        ClosedLoop = false,
    };

    private static SamplePipeline Pipeline(SampleSettings settings) => new(new CellAccumulator(4, 6), settings);

    /// <summary>Feeds a sample every 20 ms from <paramref name="from"/> to <paramref name="to"/> and gives what became of each, by its time in ms.</summary>
    private static Dictionary<int, SampleResult> Run(SamplePipeline pipeline, int from, int to, Func<double, Sample> engine) {
        var results = new Dictionary<int, SampleResult>();
        for (var ms = from; ms <= to; ms += 20) results[ms] = pipeline.Add(engine(ms / 1000.0));
        return results;
    }

    [Fact]
    public void AReadingIsCountedWhereTheEngineWasOneDelayEarlier() {
        var cells = new CellAccumulator(4, 6);
        var pipeline = new SamplePipeline(cells, Plain);
        // The engine moves on by one column every 0.1 s; the readings say nothing of it but when they came.
        SampleResult last = default;
        for (var n = 0; n <= 5; n++) last = pipeline.Add(At(n * 0.1) with { Col = n, Lambda = 0.9 + n * 0.01 });
        Assert.Equal(SampleOutcome.Counted, last.Outcome);
        var pair = Assert.NotNull(last.Pair);
        Assert.Equal(1, pair.Row, 9);
        Assert.Equal(3, pair.Col, 9);
        Assert.Equal(0.95, pair.Lambda, 12);
        // The readings at 0.2 to 0.5 s went to columns 0 to 3.
        Assert.Equal(4, cells.Samples);
        Assert.Equal(0.92, Assert.NotNull(cells.Cell(1, 0)).Lambda, 6);
    }

    [Fact]
    public void BetweenTwoSamplesThePlaceIsInterpolated() {
        var pipeline = Pipeline(Plain with { Delay = new TransportDelay(0.15, 0) });
        pipeline.Add(At(0) with { Row = 0, Col = 2 });
        pipeline.Add(At(0.2) with { Row = 2, Col = 3 });
        // 0.15 s before 0.3 is 0.15: three quarters of the way.
        var pair = Assert.NotNull(pipeline.Add(At(0.3)).Pair);
        Assert.Equal(1.5, pair.Row, 9);
        Assert.Equal(2.75, pair.Col, 9);
    }

    [Fact]
    public void TheDelayIsAFixedPartAndAPartInTurnsOfTheEngine() {
        var delay = new TransportDelay(0.1, 4);
        Assert.Equal(0.4, delay.At(800), 12);
        Assert.Equal(0.14, delay.At(6000), 12);
        Assert.Equal(0.25, new TransportDelay(0.25, 0).At(800), 12);
        // An engine that stands still moves no exhaust, however the delay is set.
        Assert.Equal(double.PositiveInfinity, delay.At(0));
        Assert.Equal(double.PositiveInfinity, new TransportDelay(0.25, 0).At(0));
    }

    [Fact]
    public void AnEngineAtIdleIsLookedUpFurtherBackThanOneAtSpeed() {
        static double ColumnAt(double rpm) {
            var pipeline = new SamplePipeline(new CellAccumulator(2, 101), Plain with { Delay = new TransportDelay(0.1, 4) });
            SampleResult last = default;
            for (var n = 0; n <= 100; n++) last = pipeline.Add(At(n * 0.01) with { Col = n, Rpm = rpm });
            return Assert.NotNull(last.Pair).Col;
        }
        Assert.Equal(60, ColumnAt(800), 6);
        Assert.Equal(86, ColumnAt(6000), 6);
    }

    [Fact]
    public void WithoutEnoughHistoryThereIsNoPairing() {
        var pipeline = Pipeline(Plain);
        var results = Run(pipeline, 0, 400, At);
        Assert.All(results, r => Assert.Equal(r.Key < 200 ? SampleOutcome.NoOperatingPoint : SampleOutcome.Counted, r.Value.Outcome));
        Assert.Null(results[0].Pair);
        Assert.Equal(10, pipeline.Count(SampleOutcome.NoOperatingPoint));
        Assert.Equal(11, pipeline.Count(SampleOutcome.Counted));
    }

    [Fact]
    public void NothingIsPairedAcrossLostFrames() {
        var pipeline = Pipeline(Plain);
        Run(pipeline, 0, 400, At);
        // 0.3 s of frames are lost. The place 0.2 s before 0.7 lies in the hole, and the one 0.2 s
        // before 0.88 too; at 0.9 the history since the hole is long enough.
        var after = Run(pipeline, 700, 1000, At);
        Assert.All(after, r => Assert.Equal(r.Key < 900 ? SampleOutcome.NoOperatingPoint : SampleOutcome.Counted, r.Value.Outcome));
    }

    [Theory]
    [InlineData(0.205, true)]
    [InlineData(0.240, true)]
    [InlineData(0.260, false)]
    public void AHoleOfAQuarterOfASecondIsBridgedAndALongerOneIsNot(double hole, bool bridged) {
        var pipeline = Pipeline(Plain);
        Run(pipeline, 0, 400, At);
        // 0.205 s is the most between two frames of the slowest HRE stream with a lost one between them.
        var result = pipeline.Add(At(0.4 + hole) with { Col = 3 });
        Assert.Equal(bridged ? SampleOutcome.Counted : SampleOutcome.NoOperatingPoint, result.Outcome);
        // The place 0.2 s earlier lies in the hole, on the straight line across it.
        if (bridged) Assert.Equal(1 + 2 * (hole - 0.2) / hole, Assert.NotNull(result.Pair).Col, 9);
    }

    [Theory]
    [InlineData(1.95, SampleOutcome.Counted)]
    [InlineData(2.05, SampleOutcome.NoOperatingPoint)]
    public void TheHistoryReachesTwoSecondsBack(double delay, SampleOutcome expected) {
        var pipeline = Pipeline(Plain with { Delay = new TransportDelay(0.1, 4) });
        // An engine so slow that its four turns take the rest of the delay, on another column each second.
        var last = Run(pipeline, 0, 5000, t => At(t) with { Col = t, Rpm = 4 * 60 / (delay - 0.1) })[5000];
        Assert.Equal(expected, last.Outcome);
        if (last.Pair is { } pair) Assert.Equal(5 - delay, pair.Col, 9);
    }

    [Fact]
    public void AClockThatStartsAgainStartsTheHistoryAgain() {
        var pipeline = Pipeline(Plain);
        Run(pipeline, 5000, 5400, At);
        var after = Run(pipeline, 0, 400, At);
        Assert.All(after, r => Assert.Equal(r.Key < 200 ? SampleOutcome.NoOperatingPoint : SampleOutcome.Counted, r.Value.Outcome));
    }

    [Fact]
    public void NothingIsPairedAcrossAChangeOfTables() {
        var pipeline = Pipeline(Plain with { Delay = new TransportDelay(0.21, 0) });
        Run(pipeline, 0, 400, At);
        Assert.Equal(10, pipeline.Count(SampleOutcome.Counted));
        // The engine goes over to the high-cam table between 0.40 and 0.42 s, to another place in it.
        pipeline.ForgetPlaces();
        var after = Run(pipeline, 420, 700, t => At(t) with { Col = 5 });
        // The mixture read at 0.62 was made at 0.41, between the two tables.
        Assert.All(after, r => Assert.Equal(r.Key <= 620 ? SampleOutcome.NoOperatingPoint : SampleOutcome.Counted, r.Value.Outcome));
        Assert.Equal(5, Assert.NotNull(after[640].Pair).Col);
        Assert.Equal(10 + 4, pipeline.Count(SampleOutcome.Counted));
    }

    /// <summary>What can come between two frames without the engine having stopped or the clock started again.</summary>
    public enum Between { Nothing, ChangeOfTables, TheSameTimeAgain }

    /// <summary>
    /// The last frame of a fuel cut is that of 1.00 s, and the throttle goes from 0 to 40 percent
    /// at 1.06. Gives what became of the readings, with something else happening at 1.08.
    /// </summary>
    private static Dictionary<int, SampleResult> CutThenThrottle(SampleSettings settings, Between what) {
        static Sample Engine(double t) => At(t) with { FuelCut = t is > 0.599 and < 1.001, Throttle = t < 1.059 ? 0 : 40 };
        var pipeline = Pipeline(settings);
        Run(pipeline, 0, 1060, Engine);
        if (what == Between.ChangeOfTables) pipeline.ForgetPlaces();
        if (what == Between.TheSameTimeAgain) pipeline.Add(Engine(1.08));
        return Run(pipeline, 1080, 2000, Engine);
    }

    [Theory]
    [InlineData(Between.Nothing)]
    [InlineData(Between.ChangeOfTables)]
    [InlineData(Between.TheSameTimeAgain)]
    public void AFuelCutIsStillKnownWhateverComesBetweenTheFrames(Between what) {
        var results = CutThenThrottle(new SampleSettings { Delay = new TransportDelay(0.2, 0) }, what);
        // One delay after the cut comes the air of its last stroke, and half a second on top of that is not trusted.
        Assert.Equal(1720, results.First(r => r.Value.Outcome == SampleOutcome.Counted).Key);
    }

    [Theory]
    [InlineData(Between.Nothing)]
    [InlineData(Between.ChangeOfTables)]
    [InlineData(Between.TheSameTimeAgain)]
    public void AThrottleThatMovedIsStillKnownWhateverComesBetweenTheFrames(Between what) {
        var results = CutThenThrottle(Plain with { MaxThrottleRate = 20 }, what);
        // The frames up to 1.14 are within a tenth of a second of the throttle at 0, and the
        // mixture read at 1.34 was made at that moment.
        for (var ms = 1280; ms <= 1340; ms += 20) Assert.Equal(SampleOutcome.ThrottleMoving, results[ms].Outcome);
        Assert.Equal(SampleOutcome.Counted, results[1400].Outcome);
    }

    [Fact]
    public void AThrottleThatMovedWhileFramesWereLostIsSeen() {
        var pipeline = Pipeline(Plain with { MaxThrottleRate = 20 });
        Run(pipeline, 0, 1000, At);
        // The frames from 1.02 to 1.28 are lost, and the throttle is at 60 percent after them.
        var after = Run(pipeline, 1300, 1800, t => At(t) with { Throttle = 60 });
        Assert.Equal(SampleOutcome.NoOperatingPoint, after[1480].Outcome);
        Assert.Equal(SampleOutcome.ThrottleMoving, after[1500].Outcome);
        Assert.Equal(SampleOutcome.Counted, after[1640].Outcome);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClockThatStartsAgainForgetsTheFuelCutAndTheThrottle(bool seenByTheTime) {
        var pipeline = Pipeline(Plain with { AfterFuelCut = 0.5, MaxThrottleRate = 20 });
        Run(pipeline, 0, 400, t => At(t) with { FuelCut = true });
        // The times before mean nothing now: 0.4 s may have been an hour ago. A new time can by
        // chance be later than the last one, and then only the caller knows.
        var start = seenByTheTime ? 200 : 420;
        if (!seenByTheTime) pipeline.RestartClock();
        var after = Run(pipeline, start, start + 400, t => At(t) with { Throttle = 60 });
        Assert.All(after, r => Assert.Equal(r.Key < start + 200 ? SampleOutcome.NoOperatingPoint : SampleOutcome.Counted, r.Value.Outcome));
        // The counts are kept: the 21 readings of the cut were refused.
        Assert.Equal(21 + 10, pipeline.Count(SampleOutcome.NoOperatingPoint) + pipeline.Count(SampleOutcome.FuelCut));
    }

    [Fact]
    public void OfTwoFramesWithTheSameTimeTheLaterGivesThePlace() {
        var pipeline = Pipeline(Plain with { Delay = new TransportDelay(0.21, 0) });
        Run(pipeline, 0, 400, At);
        pipeline.Add(At(0.4) with { Col = 3 });
        var after = Run(pipeline, 420, 620, t => At(t) with { Col = 3 });
        // Made at 0.39, halfway from column 1 at 0.38 to column 3 at 0.40.
        Assert.Equal(2, Assert.NotNull(after[600].Pair).Col, 9);
        Assert.Equal(3, Assert.NotNull(after[620].Pair).Col, 9);
    }

    [Fact]
    public void OfTwoFramesWithTheSameTimeBothFuelCutAndThrottleCount() {
        var cut = Pipeline(Plain with { AfterFuelCut = 0 });
        Run(cut, 0, 380, At);
        cut.Add(At(0.4) with { FuelCut = true });
        Assert.Equal(SampleOutcome.FuelCut, Run(cut, 400, 500, At)[500].Outcome);

        var throttle = Pipeline(Plain with { MaxThrottleRate = 20 });
        Run(throttle, 0, 380, At);
        throttle.Add(At(0.4) with { Throttle = 30 });
        Assert.Equal(SampleOutcome.ThrottleMoving, Run(throttle, 400, 500, At)[500].Outcome);
    }

    [Fact]
    public void ACoarseClockPutsAReadingOffByOneOfItsStepsAtMost() {
        // 83 frames a second, stamped by a clock that moves on 64 times a second: one frame in
        // four has the time of the one before. The engine moves on by a column a second.
        const double step = 1 / 64.0, delay = 0.2;
        var pipeline = new SamplePipeline(new CellAccumulator(2, 14), new SampleSettings { Delay = new TransportDelay(delay, 0) });
        for (var n = 0; n < 1000; n++) {
            var taken = n / 83.0;
            var result = pipeline.Add(At(Math.Floor(taken / step) * step) with { Col = taken });
            // The clock first shows 0.2 s or more at its step 13, 0.2031 s, and frame 17 is the
            // first one after that: 17 / 83 = 0.2048.
            Assert.Equal(n < 17 ? SampleOutcome.NoOperatingPoint : SampleOutcome.Counted, result.Outcome);
            if (result.Pair is { } pair) Assert.InRange(pair.Col, taken - delay - step, taken - delay + step);
        }
        Assert.Equal(983, pipeline.Count(SampleOutcome.Counted));
    }

    [Fact]
    public void AnEngineThatStandsStillIsNotPaired() {
        var pipeline = Pipeline(Plain);
        Run(pipeline, 0, 400, At);
        Assert.Equal(SampleOutcome.NoOperatingPoint, pipeline.Add(At(0.42) with { Rpm = 0 }).Outcome);
    }

    [Fact]
    public void AColdEngineIsLeftOut() {
        var pipeline = Pipeline(Plain with { MinCoolant = 70 });
        Run(pipeline, 0, 400, At);
        Assert.Equal(SampleOutcome.ColdEngine, pipeline.Add(At(0.42) with { Coolant = 69.9 }).Outcome);
        Assert.Equal(SampleOutcome.Counted, pipeline.Add(At(0.44) with { Coolant = 70 }).Outcome);
        // A ROM that does not say how warm the engine is can still be logged.
        Assert.Equal(SampleOutcome.Counted, pipeline.Add(At(0.46) with { Coolant = null }).Outcome);
    }

    [Fact]
    public void AReadingBeyondTheLimitsIsLeftOut() {
        var cells = new CellAccumulator(4, 6);
        var pipeline = new SamplePipeline(cells, Plain with { MinLambda = 0.8, MaxLambda = 1.2 });
        for (var n = 0; n < 11; n++) pipeline.Add(At(n * 0.02) with { Lambda = null });
        // 0.2 s after the engine was at column 1; it then goes to column 4 in a frame whose reading is refused.
        SampleOutcome Next(double time, double lambda, double col = 1) => pipeline.Add(At(time) with { Lambda = lambda, Col = col }).Outcome;
        Assert.Equal(SampleOutcome.LambdaOutOfRange, Next(0.22, 0.799));
        Assert.Equal(SampleOutcome.Counted, Next(0.24, 0.8));
        Assert.Equal(SampleOutcome.Counted, Next(0.26, 1.2));
        Assert.Equal(SampleOutcome.LambdaOutOfRange, Next(0.28, 1.201, col: 4));
        Assert.Equal((2, 2), (pipeline.Count(SampleOutcome.LambdaOutOfRange), pipeline.Count(SampleOutcome.Counted)));
        // (0.8 + 1.2) / 2
        Assert.Equal(1, Assert.NotNull(cells.Cell(1, 1)).Lambda, 9);
        // Where the engine was in that frame is known all the same.
        Assert.Equal(4, pipeline.Add(At(0.48)).Pair!.Value.Col, 6);

        // Each limit by itself.
        var rich = Pipeline(Plain with { MaxLambda = 1.2 });
        Run(rich, 0, 400, At);
        Assert.Equal(SampleOutcome.Counted, rich.Add(At(0.42) with { Lambda = 0.1 }).Outcome);
        Assert.Equal(SampleOutcome.LambdaOutOfRange, rich.Add(At(0.44) with { Lambda = 5 }).Outcome);
        // What the program starts with.
        Assert.Equal((0.7, 1.3), (new SampleSettings().MinLambda, new SampleSettings().MaxLambda));
    }

    [Fact]
    public void TwoLimitsThatAreTheSameLetThroughWhatIsAtThem() {
        var pipeline = Pipeline(Plain with { MinLambda = 1, MaxLambda = 1, MinCoolant = 88, MaxCoolant = 88 });
        Run(pipeline, 0, 400, At);
        Assert.Equal(SampleOutcome.Counted, pipeline.Add(At(0.42)).Outcome);
        Assert.Equal(SampleOutcome.LambdaOutOfRange, pipeline.Add(At(0.44) with { Lambda = 0.999 }).Outcome);
        Assert.Equal(SampleOutcome.LambdaOutOfRange, pipeline.Add(At(0.46) with { Lambda = 1.001 }).Outcome);
        Assert.Equal(SampleOutcome.ColdEngine, pipeline.Add(At(0.48) with { Coolant = 87.9 }).Outcome);
        Assert.Equal(SampleOutcome.HotEngine, pipeline.Add(At(0.5) with { Coolant = 88.1 }).Outcome);
    }

    [Fact]
    public void AnEngineThatIsTooHotIsLeftOutWhereItIsAskedFor() {
        var pipeline = Pipeline(Plain with { MinCoolant = 70, MaxCoolant = 100 });
        Run(pipeline, 0, 400, At);
        Assert.Equal(SampleOutcome.HotEngine, pipeline.Add(At(0.42) with { Coolant = 100.1 }).Outcome);
        Assert.Equal(SampleOutcome.Counted, pipeline.Add(At(0.44) with { Coolant = 100 }).Outcome);
        Assert.Equal(SampleOutcome.ColdEngine, pipeline.Add(At(0.46) with { Coolant = 60 }).Outcome);
        Assert.Equal(SampleOutcome.Counted, pipeline.Add(At(0.48) with { Coolant = null }).Outcome);
        Assert.Null(new SampleSettings().MaxCoolant);
    }

    [Fact]
    public void AThrottleThatWasTooFarShutWhereTheMixtureWasMadeLeavesTheReadingOut() {
        var pipeline = Pipeline(Plain with { MinThrottle = 15 });
        // 20 percent, 10 from 1.0 to 1.18 s, and 15, the limit itself, from there on.
        var results = Run(pipeline, 0, 2000, t => At(t) with { Throttle = t < 0.999 ? 20 : t < 1.199 ? 10 : 15 });
        // The mixture read at 1.1 was made at 0.9: the throttle of the reading does not count.
        Assert.Equal(SampleOutcome.Counted, results[1100].Outcome);
        // Those made at 1.0 to 1.18 are of the shut throttle. The mixture of 1.2 s was made with 15.
        for (var ms = 1200; ms <= 1380; ms += 20) Assert.Equal(SampleOutcome.ThrottleLow, results[ms].Outcome);
        Assert.Equal(SampleOutcome.Counted, results[1420].Outcome);
        // One made between a frame of 20 and one of 10 is left out as well: 0.21 before 1.2 is 0.99.
        var between = Pipeline(Plain with { MinThrottle = 15, Delay = new TransportDelay(0.21, 0) });
        Assert.Equal(SampleOutcome.ThrottleLow, Run(between, 0, 1200, t => At(t) with { Throttle = t < 0.999 ? 20 : 10 })[1200].Outcome);
        Assert.Null(new SampleSettings().MinThrottle);
    }

    [Fact]
    public void ATipInInsideTheDelaySpoilsThePairing() {
        var pipeline = Pipeline(Plain with { MaxThrottleRate = 20 });
        // The throttle goes from 20 to 30 percent at 1.0 s and stays there.
        var results = Run(pipeline, 0, 2000, t => At(t) with { Throttle = t < 0.999 ? 20 : 30 });
        Assert.Equal(SampleOutcome.Counted, results[980].Outcome);
        // At 1.1 the throttle is steady again, but the exhaust of 0.9 was read across the tip-in.
        for (var ms = 1000; ms <= 1200; ms += 20) Assert.Equal(SampleOutcome.ThrottleMoving, results[ms].Outcome);
        // And the engine at 1.06 was still within a tenth of a second of it.
        Assert.Equal(SampleOutcome.ThrottleMoving, results[1260].Outcome);
        Assert.Equal(SampleOutcome.Counted, results[1320].Outcome);
    }

    [Fact]
    public void AShortStabAtTheThrottleIsSeenThoughItEndsWhereItBegan() {
        var pipeline = Pipeline(Plain with { MaxThrottleRate = 20 });
        var results = Run(pipeline, 0, 2000, t => At(t) with { Throttle = Math.Abs(t - 1) < 0.001 ? 30 : 20 });
        Assert.Equal(SampleOutcome.ThrottleMoving, results[1100].Outcome);
        Assert.Equal(SampleOutcome.Counted, results[1400].Outcome);
    }

    [Theory]
    [InlineData(19, SampleOutcome.Counted)]
    [InlineData(21, SampleOutcome.ThrottleMoving)]
    public void ASteadyPushIsMeasuredInPercentASecond(double rate, SampleOutcome expected) {
        var pipeline = Pipeline(Plain with { MaxThrottleRate = 20 });
        Assert.Equal(expected, Run(pipeline, 0, 1000, t => At(t) with { Throttle = 10 + rate * t })[1000].Outcome);
    }

    /// <summary>
    /// The spacings are those of the HRE streams C3, C6, C8, C9, CC and CF, none of which goes into
    /// a tenth of a second a whole number of times; the last is of frames farther apart than that.
    /// </summary>
    [Theory]
    [InlineData(0.0197)]
    [InlineData(0.0393)]
    [InlineData(0.0524)]
    [InlineData(0.0590)]
    [InlineData(0.0786)]
    [InlineData(0.0983)]
    [InlineData(0.1500)]
    public void ASteadyPushIsMeasuredAlikeAtAnySpacingOfTheFrames(double spacing) {
        SampleOutcome Pushed(double rate) {
            var pipeline = Pipeline(Plain with { MaxThrottleRate = 20 });
            SampleResult last = default;
            for (var n = 0; n * spacing < 2; n++) last = pipeline.Add(At(n * spacing) with { Throttle = 10 + rate * n * spacing });
            return last.Outcome;
        }
        Assert.Equal(SampleOutcome.Counted, Pushed(19.9));
        Assert.Equal(SampleOutcome.ThrottleMoving, Pushed(20.1));
    }

    [Fact]
    public void AThrottleReadingThatFlickersByOneCountIsNotAThrottleThatMoves() {
        var pipeline = Pipeline(Plain with { MaxThrottleRate = 20 });
        // One count of the stored throttle is half a percent; 7 ms apart that alone would be 70 percent a second.
        SampleResult last = default;
        for (var n = 0; n <= 100; n++) last = pipeline.Add(At(n * 0.007) with { Throttle = 20 + n % 2 * 0.5 });
        Assert.Equal(SampleOutcome.Counted, last.Outcome);
        Assert.Equal(0, pipeline.Count(SampleOutcome.ThrottleMoving));
    }

    [Fact]
    public void AFuelCutIsLeftOutAndSomeTimeAfterIt() {
        var pipeline = Pipeline(Plain with { AfterFuelCut = 0.3 });
        // Fuel is cut from 1.0 to 1.5 s: the last cut sample is that of 1.48.
        var results = Run(pipeline, 0, 3000, t => At(t) with { FuelCut = t is > 0.999 and < 1.499 });
        Assert.Equal(SampleOutcome.Counted, results[980].Outcome);
        Assert.Equal(SampleOutcome.FuelCut, results[1000].Outcome);
        Assert.Equal(SampleOutcome.FuelCut, results[1480].Outcome);
        // The exhaust of the cut passes the sensor for one delay more, and the time after comes on top.
        Assert.Equal(SampleOutcome.FuelCut, results[1660].Outcome);
        Assert.Equal(SampleOutcome.FuelCut, results[1960].Outcome);
        Assert.Equal(SampleOutcome.Counted, results[2000].Outcome);
    }

    [Fact]
    public void WithNoTimeAfterItAFuelCutIsLeftOutFromItsStartToOneDelayAfterIt() {
        var pipeline = Pipeline(Plain with { AfterFuelCut = 0 });
        var results = Run(pipeline, 0, 2000, t => At(t) with { FuelCut = t is > 0.999 and < 1.499 });
        Assert.Equal(SampleOutcome.Counted, results[980].Outcome);
        // What is read at 1.10 was made at 0.90 with the fuel on, if the delay is right; if the
        // real one is shorter, it is air.
        for (var ms = 1000; ms <= 1680; ms += 20) Assert.Equal(SampleOutcome.FuelCut, results[ms].Outcome);
        Assert.Equal(SampleOutcome.Counted, results[1720].Outcome);
    }

    [Fact]
    public void AMixtureMadeBetweenACutFrameAndTheNextIsLeftOut() {
        var pipeline = Pipeline(Plain with { Delay = new TransportDelay(0.21, 0), AfterFuelCut = 0 });
        // The fuel came back somewhere between 1.00 and 1.02 s. What is read at 1.22 was made at
        // 1.01, which is after the last frame of the cut and still may be of it.
        var results = Run(pipeline, 0, 1400, t => At(t) with { FuelCut = t < 1.001 });
        Assert.Equal(SampleOutcome.FuelCut, results[1220].Outcome);
        Assert.Equal(SampleOutcome.Counted, results[1240].Outcome);
    }

    [Fact]
    public void AFuelCutIsStillKnownAfterLostFrames() {
        var pipeline = Pipeline(Plain with { AfterFuelCut = 1 });
        Run(pipeline, 0, 400, t => At(t) with { FuelCut = true });
        var after = Run(pipeline, 700, 2000, At);
        Assert.Equal(SampleOutcome.FuelCut, after[1000].Outcome);
        Assert.Equal(SampleOutcome.Counted, after[1700].Outcome);
    }

    [Fact]
    public void AFuelCutIsKnownThoughTheSensorGaveNoReadingInIt() {
        var cells = new CellAccumulator(4, 6);
        var pipeline = new SamplePipeline(cells, Plain with { AfterFuelCut = 0.5 });
        // Fuel is cut from 0.6 to 1.0 s; the sensor is out of its range in air, from 0.8 to 1.2 s.
        var results = Run(pipeline, 0, 2000, t => At(t) with {
            FuelCut = t is > 0.599 and < 1.001,
            Lambda = t is > 0.799 and < 1.201 ? double.PositiveInfinity : 1,
        });
        for (var ms = 600; ms <= 1680; ms += 20) Assert.Equal(ms is >= 800 and <= 1200 ? SampleOutcome.NoReading : SampleOutcome.FuelCut, results[ms].Outcome);
        Assert.Null(results[1000].Pair);
        Assert.Equal(SampleOutcome.Counted, results[1720].Outcome);
        Assert.Equal(21, pipeline.Count(SampleOutcome.NoReading));
        Assert.Equal(1, Assert.NotNull(cells.Cell(1, 1)).Lambda, 12);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(double.NaN, false)]
    [InlineData(double.PositiveInfinity, false)]
    [InlineData(double.NegativeInfinity, false)]
    [InlineData(null, true)]    // the sensor was at its end stop
    public void AFrameWithoutAReadingStillSaysWhereTheEngineWas(double? lambda, bool notMeasuring) {
        var pipeline = Pipeline(Plain with { MaxThrottleRate = 20 });
        Run(pipeline, 0, 380, At);
        var expected = notMeasuring ? SampleOutcome.NotMeasuring : SampleOutcome.NoReading;
        Assert.Equal(new SampleResult(expected, null), pipeline.Add(At(0.4) with { Col = 3, Lambda = lambda, NotMeasuring = notMeasuring }));
        Assert.Equal((1, 1), (pipeline.Count(expected), pipeline.Count(SampleOutcome.NoReading) + pipeline.Count(SampleOutcome.NotMeasuring)));
        var after = Run(pipeline, 420, 620, At);
        Assert.InRange(Assert.NotNull(after[600].Pair).Col, 2.999, 3);

        // And how the throttle stood.
        Run(pipeline, 640, 980, At);
        pipeline.Add(At(1) with { Throttle = 30, Lambda = lambda, NotMeasuring = notMeasuring });
        Assert.Equal(SampleOutcome.ThrottleMoving, Run(pipeline, 1020, 1200, At)[1200].Outcome);

        // And that fuel was cut.
        var cut = Pipeline(Plain with { AfterFuelCut = 0 });
        Run(cut, 0, 380, At);
        cut.Add(At(0.4) with { FuelCut = true, Lambda = lambda, NotMeasuring = notMeasuring });
        Assert.Equal(SampleOutcome.FuelCut, Run(cut, 420, 600, At)[600].Outcome);
    }

    [Fact]
    public void AFuelCutNobodyKnowsOfDoesNotStopTheReadings() {
        var pipeline = Pipeline(Plain with { AfterFuelCut = 0.3 });
        Assert.Equal(SampleOutcome.Counted, Run(pipeline, 0, 400, t => At(t) with { FuelCut = null })[400].Outcome);
    }

    [Theory]
    [InlineData(LoopFilter.Off, true, SampleOutcome.Counted)]
    [InlineData(LoopFilter.Off, false, SampleOutcome.Counted)]
    [InlineData(LoopFilter.Off, null, SampleOutcome.Counted)]
    [InlineData(LoopFilter.ClosedOnly, true, SampleOutcome.Counted)]
    [InlineData(LoopFilter.ClosedOnly, false, SampleOutcome.WrongLoop)]
    [InlineData(LoopFilter.ClosedOnly, null, SampleOutcome.LoopNotKnown)]
    [InlineData(LoopFilter.OpenOnly, true, SampleOutcome.WrongLoop)]
    [InlineData(LoopFilter.OpenOnly, false, SampleOutcome.Counted)]
    [InlineData(LoopFilter.OpenOnly, null, SampleOutcome.LoopNotKnown)]
    public void TheLoopFilterTakesOnlyWhatIsKnownToFit(LoopFilter filter, bool? closed, SampleOutcome expected) {
        var pipeline = Pipeline(Plain with { Loop = filter });
        Assert.Equal(expected, Run(pipeline, 0, 400, t => At(t) with { ClosedLoop = closed })[400].Outcome);
    }

    [Fact]
    public void TheLoopIsJudgedWhereTheFuelWasMetered() {
        var pipeline = Pipeline(Plain with { Loop = LoopFilter.OpenOnly });
        // The ECU leaves closed loop at 1.0 s; the fuel of that moment is read at 1.2.
        var results = Run(pipeline, 0, 2000, t => At(t) with { ClosedLoop = t < 0.999 });
        Assert.Equal(SampleOutcome.WrongLoop, results[1100].Outcome);
        Assert.Equal(SampleOutcome.Counted, results[1240].Outcome);
    }

    [Theory]
    [InlineData(true, false, SampleOutcome.WrongLoop)]
    [InlineData(false, true, SampleOutcome.WrongLoop)]
    [InlineData(null, true, SampleOutcome.WrongLoop)]
    [InlineData(true, null, SampleOutcome.WrongLoop)]
    [InlineData(null, false, SampleOutcome.LoopNotKnown)]
    [InlineData(false, null, SampleOutcome.LoopNotKnown)]
    [InlineData(false, false, SampleOutcome.Counted)]
    public void BothSamplesAroundTheMixtureHaveToBeOfTheLoopAskedFor(bool? before, bool? after, SampleOutcome expected) {
        var pipeline = Pipeline(Plain with { Delay = new TransportDelay(0.21, 0), Loop = LoopFilter.OpenOnly });
        // What is read at 1.22 was made at 1.01, between the samples of 1.00 and 1.02.
        var results = Run(pipeline, 0, 1220, t => At(t) with { ClosedLoop = t < 1.01 ? before : after });
        Assert.Equal(expected, results[1220].Outcome);
    }

    [Fact]
    public void AFilterThatIsOffLetsEverythingPass() {
        var pipeline = Pipeline(Plain);
        var results = Run(pipeline, 0, 400, t => At(t) with { Throttle = t * 200, Coolant = 10, FuelCut = true, ClosedLoop = null });
        Assert.Equal(SampleOutcome.Counted, results[400].Outcome);
    }

    [Fact]
    public void WhatIsRefusedIsCountedByItsReasonAndKeptOutOfTheCells() {
        var cells = new CellAccumulator(4, 6);
        var pipeline = new SamplePipeline(cells, Plain with { MinCoolant = 70, MaxThrottleRate = 20, AfterFuelCut = 0, Loop = LoopFilter.OpenOnly });
        // A frame every 30 ms, so that the mixture read in frame n was made between the frames
        // n - 7 and n - 6, and the throttle of a frame is compared with those from n - 4 on.
        for (var n = 0; n < 170; n++) {
            if (n is >= 40 and <= 48) continue;
            pipeline.Add(At(n * 0.03) with {
                Lambda = n is 5 or (>= 120 and <= 123) ? null : 1,
                Coolant = n < 20 ? 60 : 88,
                Throttle = n is >= 70 and < 102 ? 40 : 20,
                FuelCut = n is >= 100 and <= 103,
                ClosedLoop = n < 140 ? false : n < 150 ? true : null,
            });
        }
        // Worked out by hand, in frames:
        // no reading       5 (cold too) and 120 to 123
        // cold             0 to 19 but for 5; the log has no history yet in the first 7, and cold goes first
        // no place         49 to 55: 40 to 48 are lost, and 55 was made between 48 and 49
        // fuel cut         100 to 110: from the cut to where 103 is the frame before the mixture
        // throttle         it moved in the frames 70 to 73 and 102 to 105, which are on the way of
        //                  70 to 80 and 102 to 112, of which the fuel cut has all but 111 and 112
        // closed loop      146 to 156: 140 to 149 are on one side of their mixture
        // loop not known   157 to 169
        // counted          20 to 39, 56 to 69, 81 to 99, 113 to 119, 124 to 145
        Assert.Equal(5, pipeline.Count(SampleOutcome.NoReading));
        Assert.Equal(19, pipeline.Count(SampleOutcome.ColdEngine));
        Assert.Equal(7, pipeline.Count(SampleOutcome.NoOperatingPoint));
        Assert.Equal(11, pipeline.Count(SampleOutcome.FuelCut));
        Assert.Equal(11 + 2, pipeline.Count(SampleOutcome.ThrottleMoving));
        Assert.Equal(11, pipeline.Count(SampleOutcome.WrongLoop));
        Assert.Equal(13, pipeline.Count(SampleOutcome.LoopNotKnown));
        Assert.Equal(20 + 14 + 19 + 7 + 22, pipeline.Count(SampleOutcome.Counted));
        Assert.Equal(82, cells.Samples);

        pipeline.Clear();
        Assert.All(Enum.GetValues<SampleOutcome>(), outcome => Assert.Equal(0, pipeline.Count(outcome)));
        Assert.Equal(SampleOutcome.NoOperatingPoint, pipeline.Add(At(5.1)).Outcome);
    }

    [Theory]
    [InlineData(SampleOutcome.NotMeasuring)]
    [InlineData(SampleOutcome.NoReading)]
    [InlineData(SampleOutcome.ColdEngine)]
    [InlineData(SampleOutcome.HotEngine)]
    [InlineData(SampleOutcome.NoOperatingPoint)]
    [InlineData(SampleOutcome.FuelCut)]
    [InlineData(SampleOutcome.ThrottleMoving)]
    [InlineData(SampleOutcome.ThrottleLow)]
    [InlineData(SampleOutcome.WrongLoop)]
    [InlineData(SampleOutcome.LoopNotKnown)]
    [InlineData(SampleOutcome.LambdaOutOfRange)]
    public void OfSeveralReasonsTheFirstInTheOrderIsGiven(SampleOutcome first) {
        var pipeline = Pipeline(new SampleSettings { Delay = new TransportDelay(0.2, 0), Loop = LoopFilter.OpenOnly, MaxCoolant = 100, MinThrottle = 30 });
        // The last reading is refused for this reason and for every one after it in the order, but
        // that no engine is cold and hot at once.
        SampleResult last = default;
        for (var n = 0; n <= 40; n++) {
            if (n == 38 && first <= SampleOutcome.NoOperatingPoint) pipeline.ForgetPlaces();
            last = pipeline.Add(At(n * 0.03) with {
                Lambda = n == 40 && first <= SampleOutcome.NoReading ? null : 2,
                NotMeasuring = n == 40 && first == SampleOutcome.NotMeasuring,
                Coolant = n < 40 || first > SampleOutcome.HotEngine ? 88 : first == SampleOutcome.HotEngine ? 110 : 60,
                FuelCut = n == 38 && first <= SampleOutcome.FuelCut,
                Throttle = (n >= 38 && first <= SampleOutcome.ThrottleMoving ? 20 : 0) + (first <= SampleOutcome.ThrottleLow ? 20 : 40),
                // The mixture of frame 40 was made between 33 and 34.
                ClosedLoop = n <= 33 && first <= SampleOutcome.LoopNotKnown ? null : first <= SampleOutcome.WrongLoop,
            });
        }
        Assert.Equal(first, last.Outcome);
    }

    [Fact]
    public void WhatIsNotAReadingIsRefusedAtOnce() {
        var pipeline = Pipeline(Plain);
        Assert.Throws<ArgumentOutOfRangeException>(() => pipeline.Add(At(double.NaN)));
        Assert.Throws<ArgumentOutOfRangeException>(() => pipeline.Add(At(0) with { Row = 3.1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => pipeline.Add(At(0) with { Col = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => pipeline.Add(At(0) with { Rpm = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => pipeline.Add(At(0) with { Lambda = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => pipeline.Add(At(0) with { Throttle = double.NaN }));
        Assert.Throws<ArgumentOutOfRangeException>(() => pipeline.Add(At(0) with { Coolant = double.NaN }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Pipeline(Plain with { Delay = new TransportDelay(-0.1, 0) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Pipeline(Plain with { Delay = new TransportDelay(2.5, 0) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Pipeline(Plain with { AfterFuelCut = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Pipeline(Plain with { MaxThrottleRate = double.NaN }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Pipeline(Plain with { MaxCoolant = double.NaN }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Pipeline(Plain with { MinCoolant = 90, MaxCoolant = 80 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Pipeline(Plain with { MinThrottle = double.NaN }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Pipeline(Plain with { MinLambda = double.NaN }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Pipeline(Plain with { MaxLambda = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Pipeline(Plain with { MinLambda = 1.2, MaxLambda = 0.8 }));
        Assert.All(Enum.GetValues<SampleOutcome>(), outcome => Assert.Equal(0, pipeline.Count(outcome)));
    }

    /// <summary>
    /// An engine whose true delay is 0.1 s and four turns walks over a table of 6 by 6 cells, one
    /// second on each and 0.25 s between, five times. Every cell is off by its own amount, up to
    /// 10 percent. What the cells then read is compared with what they are off by, for a log read
    /// with a share of the true delay, with and without the throttle filter. Even with the right
    /// delay and the filter a few readings are left of the first moments of each move, before the
    /// throttle has moved by enough to be seen.
    /// </summary>
    [Theory]
    [InlineData(1.0, true, 0, 0.0005)]
    [InlineData(1.0, false, 0, 0.02)]
    [InlineData(0.75, true, 0.0005, 0.003)]
    [InlineData(0.0, true, 0.02, 0.08)]
    [InlineData(0.0, false, 0.02, 0.08)]
    public void ASweepWithAKnownDelayIsReadBackAsWhatEachCellIsOffBy(double share, bool filtered, double least, double most) {
        const int size = 6;
        var random = new Random(21);
        var truth = new double[size, size];
        for (var row = 0; row < size; row++) {
            for (var col = 0; col < size; col++) truth[row, col] = 0.9 + 0.2 * random.NextDouble();
        }

        // Along a row, down to the next, and back along that one.
        static (double Row, double Col) Cell(int n) {
            var row = n / size % size;
            return (row, row % 2 == 0 ? n % size : size - 1 - n % size);
        }
        static (double Row, double Col) Place(double time) {
            if (time < 0) return (0, 0);
            var n = (int)(time / 1.25);
            var moved = Math.Max(0, time - n * 1.25 - 1) / 0.25;
            var (from, to) = (Cell(n), Cell(n + 1));
            return (from.Row + (to.Row - from.Row) * moved, from.Col + (to.Col - from.Col) * moved);
        }
        double Mixture((double Row, double Col) at) {
            int r = Math.Min((int)at.Row, size - 2), c = Math.Min((int)at.Col, size - 2);
            double fr = at.Row - r, fc = at.Col - c;
            return (truth[r, c] * (1 - fc) + truth[r, c + 1] * fc) * (1 - fr) + (truth[r + 1, c] * (1 - fc) + truth[r + 1, c + 1] * fc) * fr;
        }

        var cells = new CellAccumulator(size, size);
        var pipeline = new SamplePipeline(cells, new SampleSettings { Delay = new TransportDelay(0.1 * share, 4 * share), MaxThrottleRate = filtered ? 20 : null });
        // About 50 frames a second, unevenly apart as they are from the ECU.
        for (var time = 0.0; time < 5 * size * size * 1.25; time += 0.018 + 0.004 * random.NextDouble()) {
            var (row, col) = Place(time);
            var rpm = 1000 + 1000 * row;
            pipeline.Add(new Sample {
                Time = time,
                Row = row,
                Col = col,
                Rpm = rpm,
                Throttle = 10 + 6 * row + 8 * col,
                Coolant = 88,
                FuelCut = false,
                ClosedLoop = null,
                Lambda = Mixture(Place(time - 0.1 - 4 * 60 / rpm)),
            });
        }

        double worst = 0, sum = 0;
        for (var row = 0; row < size; row++) {
            for (var col = 0; col < size; col++) {
                var off = Math.Abs(Assert.NotNull(cells.Cell(row, col)).Lambda - truth[row, col]);
                worst = Math.Max(worst, off);
                sum += off;
            }
        }
        output.WriteLine($"{share:0%} of the delay, throttle filter {(filtered ? "on" : "off")}: a cell is read off by {sum / (size * size):0.00000} on average, {worst:0.00000} at worst; "
            + $"{pipeline.Count(SampleOutcome.Counted)} readings counted, {pipeline.Count(SampleOutcome.ThrottleMoving)} refused for the throttle");
        Assert.InRange(worst, least, most);
    }
}
