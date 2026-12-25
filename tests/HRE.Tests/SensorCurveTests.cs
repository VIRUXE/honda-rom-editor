using HRE.Comms;
using HRE.Core;
using HRE.Datalog;

namespace HRE.Tests;

/// <summary>What a wideband's output voltage means in lambda, by the points of its maker's table (issue 22).</summary>
public class SensorCurveTests {
    /// <summary>A sensor nobody makes: 0.3 of lambda a volt from 1 to 2 V, 0.2 from there to 4 V.</summary>
    private static readonly CurvePoint[] Points = [new(1, 0.7), new(2, 1), new(4, 1.4)];

    [Theory]
    [InlineData(1, 0.7)]
    [InlineData(1.5, 0.85)]
    [InlineData(2, 1)]
    [InlineData(2.5, 1.1)]
    [InlineData(4, 1.4)]
    [InlineData(0, 0.7)]      // held at the first point's, not 0.4
    [InlineData(0.99, 0.7)]
    [InlineData(5, 1.4)]      // held at the last point's, not 1.6
    public void BetweenTwoPointsItIsAStraightLineAndBeyondThemItIsHeld(double volts, double lambda) =>
        Assert.Equal(lambda, new SensorCurve("Bench", Points).At(volts), 12);

    [Fact]
    public void AStoredByteIsAShareOfFiveVolts() {
        var curve = new SensorCurve("Bench", Points);
        // 255 / 5 is 51 to the volt.
        Assert.Equal(0.7, curve.OfCount(0)!.Value, 12);
        Assert.Equal(0.7, curve.OfCount(51)!.Value, 12);
        Assert.Equal(1, curve.OfCount(102)!.Value, 12);
        Assert.Equal(1.2, curve.OfCount(153)!.Value, 12);
        Assert.Equal(1.4, curve.OfCount(255)!.Value, 12);
        // One count above 2 V is a 51st of a volt, 0.2 / 51 of lambda, and is not rounded away.
        Assert.Equal(1.0039215686, curve.OfCount(103)!.Value, 9);
    }

    [Fact]
    public void AnOffsetIsAddedToEveryReading() {
        var curve = new SensorCurve("Bench", Points) { Offset = -0.02 };
        Assert.Equal(0.83, curve.At(1.5), 12);
        Assert.Equal(1.38, curve.At(5), 12);
        Assert.Equal(0, new SensorCurve("Bench", Points).Offset);
        Assert.Throws<ArgumentOutOfRangeException>(() => new SensorCurve("Bench", Points) { Offset = double.NaN });
    }

    [Fact]
    public void AReaderTakesItAsItsScale() {
        var layout = EctuneDriver.FullFrame;
        double? Lambda(SensorCurve curve, int o2) => new FrameReader(layout, SmallRom.Image, null) { Lambda = curve.OfCount }.Read(SmallRom.Frame(layout, ("o2", o2))).Lambda;
        Assert.Equal(1.2, Lambda(new SensorCurve("Bench", Points), 153)!.Value, 12);
        // An offset that takes a reading below zero makes none of it.
        var wrong = new SensorCurve("Bench", Points) { Offset = -1 };
        Assert.Null(Lambda(wrong, 51));
        Assert.Equal(0.4, Lambda(wrong, 255)!.Value, 12);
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
        Assert.Equal(0.7, curve.At(1));
        Assert.Equal(Points, curve.Points);
    }

    [Theory]
    [InlineData(new[] { 0, 0.4, 0.6, 1 }, new[] { 1.2, 1, 1, 0.8 }, true)]                 // the factory sensor: a step around 0.5 V
    [InlineData(new[] { 0, 0.4, 0.5, 0.6, 1 }, new[] { 1.2, 1.004, 1, 0.996, 0.8 }, true)] // the same, not quite flat
    [InlineData(new[] { 1.0, 2, 4 }, new[] { 0.7, 1, 1.4 }, false)]
    [InlineData(new[] { 0.0, 1, 2, 5 }, new[] { 0.7, 0.7, 1.2, 1.2 }, false)]              // flat at its ends, as a wideband can be
    [InlineData(new[] { 0, 2.4, 2.45, 5 }, new[] { 0.6, 1, 1, 1.5 }, false)]               // two rows of a finely stepped table, rounded to the same lambda
    public void ACurveThatIsFlatAroundOneIsNoWidebands(double[] volts, double[] lambdas, bool warned) {
        var curve = new SensorCurve("Bench", [.. volts.Zip(lambdas, (v, l) => new CurvePoint(v, l))]);
        Assert.Equal(warned, curve.Warning is not null);
        if (warned) Assert.Contains("how rich or lean", curve.Warning, StringComparison.Ordinal);
    }
}
