using HRE.Comms;
using HRE.Core;
using HRE.Datalog;

namespace HRE.Tests;

/// <summary>What a wideband's output voltage means in lambda, by the points of its maker's table (issue 22).</summary>
public class SensorCurveTests {
    /// <summary>A sensor nobody makes: 0.3 of lambda a volt from 1 to 2 V, 0.2 from there to 4 V.</summary>
    private static readonly CurvePoint[] Points = [new(1, 0.7), new(2, 1), new(4, 1.4)];

    [Theory]
    [InlineData(1.01, 0.703)]
    [InlineData(1.5, 0.85)]
    [InlineData(2, 1)]
    [InlineData(2.5, 1.1)]
    [InlineData(3.99, 1.398)]
    public void BetweenTwoPointsItIsAStraightLine(double volts, double lambda) =>
        Assert.Equal(lambda, new SensorCurve("Bench", Points).At(volts)!.Value, 12);

    [Theory]
    [InlineData(1)]       // at its end stop
    [InlineData(4)]
    [InlineData(0)]       // unplugged
    [InlineData(0.99)]
    [InlineData(4.01)]
    [InlineData(5)]
    [InlineData(-0.1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void AtItsEndsAndBeyondThemItGivesNoReading(double volts) {
        Assert.Null(new SensorCurve("Bench", Points).At(volts));
        // Also where the lambda of the end is one that could be true, as on a narrowband.
        Assert.Null(new SensorCurve("Bench", [new(1, 1.05), new(4, 0.95)]).At(volts));
    }

    [Fact]
    public void WhereAControllerSaysThatItIsNotMeasuringThereIsNoReading() {
        // 2 V while it warms up, and 3 to 3.2 on a fault.
        var curve = new SensorCurve("Bench", Points) { NotMeasuring = [new(2, 2, "warming up"), new(3, 3.2, "a fault")] };
        foreach (var (volts, measures) in new[] { (1.99, true), (2, false), (2.01, true), (2.99, true), (3, false), (3.1, false), (3.2, false), (3.21, true) }) {
            Assert.Equal(measures, curve.At(volts) is not null);
        }
        // 2 V is count 102. 3 is 153, and 3.2 is 163.2, which the byte has as 163.
        Assert.Equal([102, .. Enumerable.Range(153, 11)], Enumerable.Range(52, 151).Where(count => curve.OfCount(count) is null));
        Assert.Throws<ArgumentException>(() => new SensorCurve("Bench", Points) { NotMeasuring = [new(3, 2, "back to front")] });
        Assert.Throws<ArgumentException>(() => new SensorCurve("Bench", Points) { NotMeasuring = [new(double.NaN, 2, "no number")] });
        // 2.03 V is 103.5 counts: the byte has 103, which is 2.02.
        Assert.Null(new SensorCurve("Bench", Points) { NotMeasuring = [new(2.03, 2.03, "warming up")] }.OfCount(103));
    }

    [Fact]
    public void AStoredByteIsAShareOfFiveVolts() {
        var curve = new SensorCurve("Bench", Points);
        // 255 / 5 is 51 to the volt.
        Assert.Equal(1, curve.OfCount(102)!.Value, 12);
        Assert.Equal(1.2, curve.OfCount(153)!.Value, 12);
        // One count above 2 V is a 51st of a volt, 0.2 / 51 of lambda, and is not rounded away.
        Assert.Equal(1.0039215686, curve.OfCount(103)!.Value, 9);
    }

    [Theory]
    [InlineData(4, 203)]         // 204 is the end itself
    [InlineData(4.5, 228)]       // 229.5: a sensor that stands at its end reads 229, which is 4.49 V
    [InlineData(5, 254)]
    public void ASensorAtItsLastPointIsKnownThoughTheByteIsCutOff(double end, int last) {
        var curve = new SensorCurve("Bench", [new(0.5, 0.7), new(end, 1.2)]);
        // 0.5 V is 25.5 counts.
        Assert.Equal(Enumerable.Range(26, last - 25), Enumerable.Range(0, 256).Where(count => curve.OfCount(count) is not null));
    }

    [Fact]
    public void AnOffsetIsAddedToEveryReading() {
        var curve = new SensorCurve("Bench", Points) { Offset = -0.02 };
        Assert.Equal(0.83, curve.At(1.5)!.Value, 12);
        Assert.Equal(1.18, curve.At(3)!.Value, 12);
        Assert.Null(curve.At(5));
        Assert.Equal(0, new SensorCurve("Bench", Points).Offset);
        Assert.Throws<ArgumentOutOfRangeException>(() => new SensorCurve("Bench", Points) { Offset = double.NaN });
    }

    [Fact]
    public void AReaderTakesItAsItsScale() {
        var layout = EctuneDriver.FullFrame;
        double? Lambda(SensorCurve curve, int o2) => new FrameReader(layout, SmallRom.Image, null) { Sensor = curve }.Read(SmallRom.Frame(layout, ("o2", o2))).Lambda;
        Assert.Equal(1.2, Lambda(new SensorCurve("Bench", Points), 153)!.Value, 12);
        // An offset that takes a reading below zero makes none of it.
        var wrong = new SensorCurve("Bench", Points) { Offset = -1 };
        Assert.Null(Lambda(wrong, 77));
        Assert.Equal(0.2, Lambda(wrong, 153)!.Value, 12);
    }

    public static TheoryData<double[], double[], string> NoCurves { get; } = new() {
        { [], [], "at least two" },
        { [1], [1], "at least two" },
        { [1, 2, 2], [0.7, 1, 1.4], "2 V" },
        { [1, 3, 2.5], [0.7, 1, 1.4], "2.5 V" },
        { [1, double.NaN], [0.7, 1], "not a number" },
        { [1, 2], [0.7, double.PositiveInfinity], "not a number" },
        { [1, 2], [0, 1], "above zero" },
        { [1, 2], [0.7, -1], "above zero" },
    };

    [Theory]
    [MemberData(nameof(NoCurves))]
    public void WhatIsNoCurveIsRefusedWithTheReason(double[] volts, double[] lambdas, string reason) {
        CurvePoint[] points = [.. volts.Zip(lambdas, (v, l) => new CurvePoint(v, l))];
        Assert.Contains(reason, SensorCurve.ProblemOf(points), StringComparison.Ordinal);
        Assert.Contains(reason, Assert.Throws<ArgumentException>(() => new SensorCurve("Bench", points)).Message, StringComparison.Ordinal);
        Assert.Null(SensorCurve.ProblemOf(Points));
    }

    [Fact]
    public void ItKeepsItsPointsWhateverBecomesOfTheListItWasMadeFrom() {
        var points = Points.ToArray();
        var curve = new SensorCurve("Bench", points);
        points[0] = new CurvePoint(1, 5);
        Assert.Equal(0.85, curve.At(1.5)!.Value, 12);
        Assert.Equal(Points, curve.Points);
    }

    [Theory]
    [InlineData(new[] { 0, 0.4, 0.6, 1 }, new[] { 1.2, 1, 1, 0.8 }, true)]                 // the factory sensor: a step around 0.5 V
    [InlineData(new[] { 0, 0.4, 0.5, 0.6, 1 }, new[] { 1.2, 1.004, 1, 0.996, 0.8 }, true)] // the same, not quite flat
    [InlineData(new[] { 0.07, 0.24, 0.41, 0.6, 0.7, 0.9 }, new[] { 1.264, 1.025, 1.008, 0.99, 0.973, 0.7 }, true)] // no stretch of it is flat
    [InlineData(new[] { 0.0, 1 }, new[] { 0.91, 1.09 }, true)]                             // 0.04 of 0.18: near 1 over 22 % of the voltages
    [InlineData(new[] { 0.0, 1 }, new[] { 0.89, 1.11 }, false)]                            // over 18 %
    [InlineData(new[] { 1.0, 2, 4 }, new[] { 0.7, 1, 1.4 }, false)]
    [InlineData(new[] { 0.0, 1, 2, 5 }, new[] { 0.7, 0.7, 1.2, 1.2 }, false)]              // flat at its ends, as a wideband can be
    [InlineData(new[] { 0, 2.4, 2.45, 5 }, new[] { 0.6, 1, 1, 1.5 }, false)]               // two rows of a finely stepped table, rounded to the same lambda
    public void ACurveThatIsFlatAroundOneIsNoWidebands(double[] volts, double[] lambdas, bool warned) {
        var curve = new SensorCurve("Bench", [.. volts.Zip(lambdas, (v, l) => new CurvePoint(v, l))]);
        Assert.Equal(warned, curve.Warning is not null);
        if (warned) Assert.Contains("how rich or lean", curve.Warning, StringComparison.Ordinal);
    }
}
