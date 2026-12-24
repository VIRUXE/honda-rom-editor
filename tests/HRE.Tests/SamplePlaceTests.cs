using HRE.Datalog;

namespace HRE.Tests;

/// <summary>The sample pipeline where the table changes under it, or a frame does not say where in it the engine is (issue 22).</summary>
public class SamplePlaceTests {
    /// <summary>A constant delay of two eighths of a second and no filter; each test switches on what it is about.</summary>
    private static readonly SampleSettings Plain = new() {
        Delay = new TransportDelay(0.25, 0),
        MaxThrottleRate = null,
        MinCoolant = null,
        AfterFuelCut = null,
    };

    /// <summary>A steady warm engine on cell (1, 1), at a number of eighths of a second.</summary>
    private static Sample At(int eighth) => new() {
        Time = eighth / 8.0,
        Row = 1,
        Col = 1,
        Rpm = 3000,
        Lambda = 1,
        Throttle = 20,
        Coolant = 88,
        FuelCut = false,
        ClosedLoop = null,
    };

    /// <summary>Feeds a sample every eighth of a second, from the <paramref name="from"/>th to the <paramref name="to"/>th, and gives the outcome of each.</summary>
    private static List<SampleOutcome> Run(SamplePipeline pipeline, int from, int to, Func<Sample, Sample>? change = null) =>
        [.. Enumerable.Range(from, to - from + 1).Select(n => pipeline.Add(change is null ? At(n) : change(At(n))).Outcome)];

    [Fact]
    public void AfterATableIsChangedForAnotherTheReadingsGoToItsCells() {
        CellAccumulator low = new(4, 6), high = new(2, 3);
        var pipeline = new SamplePipeline(low, Plain);
        Assert.Equal([SampleOutcome.NoOperatingPoint, SampleOutcome.NoOperatingPoint, SampleOutcome.Counted, SampleOutcome.Counted], Run(pipeline, 0, 3));

        // The first sample of the other table is the 4th, so the 6th is the first reading of a mixture made in it.
        pipeline.SwitchTo(high);
        Assert.Equal([SampleOutcome.NoOperatingPoint, SampleOutcome.NoOperatingPoint, SampleOutcome.Counted], Run(pipeline, 4, 6));
        Assert.Equal((2, 1), (low.Samples, high.Samples));
        // The counts are of both, and a place is held against the table it is in.
        Assert.Equal(3, pipeline.Count(SampleOutcome.Counted));
        Assert.Throws<ArgumentOutOfRangeException>(() => pipeline.Add(At(7) with { Row = 2 }));
    }

    [Fact]
    public void AFuelCutInOneTableIsHeldAgainstTheReadingsOfTheOther() {
        var pipeline = new SamplePipeline(new CellAccumulator(4, 6), Plain with { AfterFuelCut = 0.375 });
        Run(pipeline, 0, 3, s => s with { FuelCut = s.Time == 0.375 });
        pipeline.SwitchTo(new CellAccumulator(4, 6));
        // Places from the 4th on. The cut at the 3rd is held against what was made up to three after it, the 6th, read at the 8th.
        Assert.Equal(
            [SampleOutcome.NoOperatingPoint, SampleOutcome.NoOperatingPoint, SampleOutcome.FuelCut, SampleOutcome.FuelCut, SampleOutcome.FuelCut, SampleOutcome.Counted],
            Run(pipeline, 4, 9));
    }

    [Fact]
    public void ASampleWithoutAPlaceIsPairedWithNothingAndNothingIsPairedAcrossIt() {
        var cells = new CellAccumulator(4, 6);
        var pipeline = new SamplePipeline(cells, Plain);
        Run(pipeline, 0, 4);
        Assert.Equal(3, cells.Samples);
        Assert.Equal(SampleOutcome.NoOperatingPoint, pipeline.Add(At(5) with { Row = null, Col = null }).Outcome);
        Assert.Equal([SampleOutcome.NoOperatingPoint, SampleOutcome.NoOperatingPoint, SampleOutcome.Counted], Run(pipeline, 6, 8));
        // One of the two is no place either.
        Assert.Equal(SampleOutcome.NoOperatingPoint, pipeline.Add(At(9) with { Col = null }).Outcome);
    }

    [Fact]
    public void TheFuelCutOfASampleWithoutAPlaceIsKnownAllTheSame() {
        var pipeline = new SamplePipeline(new CellAccumulator(4, 6), Plain with { AfterFuelCut = 0 });
        Run(pipeline, 0, 4);
        pipeline.Add(At(5) with { Row = null, Col = null, FuelCut = true });
        // The 8th is read of a mixture made at the 6th, one after the cut. Held for one more, the cut
        // still refuses it, and the 9th is the first counted.
        Assert.Equal(SampleOutcome.Counted, Run(pipeline, 6, 8)[^1]);

        var longer = new SamplePipeline(new CellAccumulator(4, 6), Plain with { AfterFuelCut = 0.125 });
        Run(longer, 0, 4);
        longer.Add(At(5) with { Row = null, Col = null, FuelCut = true });
        Assert.Equal([SampleOutcome.FuelCut, SampleOutcome.Counted], Run(longer, 6, 9)[^2..]);
    }

    [Fact]
    public void TheThrottleOfASampleWithoutAPlaceIsKnownAllTheSame() {
        var pipeline = new SamplePipeline(new CellAccumulator(4, 6), Plain with { MaxThrottleRate = 20 });
        Run(pipeline, 0, 4);
        // Open to 60 % for one sample and back at 20 % in the next: 40 % in an eighth of a second, 320 a second.
        pipeline.Add(At(5) with { Row = null, Col = null, Throttle = 60 });
        // The 8th is read of a mixture made at the 6th, where the throttle had just come back; the 9th of one made at the 7th.
        Assert.Equal([SampleOutcome.NoOperatingPoint, SampleOutcome.NoOperatingPoint, SampleOutcome.ThrottleMoving, SampleOutcome.Counted], Run(pipeline, 6, 9));
    }

    [Fact]
    public void TwoSamplesOfOneTimeOfWhichOnlyTheLaterHasAPlace() {
        var pipeline = new SamplePipeline(new CellAccumulator(4, 6), Plain);
        pipeline.Add(At(0) with { Row = null, Col = null });
        pipeline.Add(At(0) with { Row = 2, Col = 3 });
        pipeline.Add(At(1) with { Row = 2, Col = 3 });
        var pair = Assert.NotNull(pipeline.Add(At(2) with { Row = 2, Col = 3 }).Pair);
        Assert.Equal((2, 3), (pair.Row, pair.Col));
    }
}
