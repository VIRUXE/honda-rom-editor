using System.Globalization;
using HRE.Datalog;

namespace HRE.Tests;

/// <summary>The sensors of a wideband.ini a CROME user has (issue 22). The sensors here are made up.</summary>
public class SensorIniTests {
    private static SensorEntry One(string text) => Assert.Single(SensorIni.Read(text));

    [Fact]
    public void EachSectionIsASensorWithAsManyPointsAsItHas() {
        var sensors = SensorIni.Read("""
            ; a comment
            [Bench A]
            volt0=1
            lambda0=0.7
            volt1=4.0
            lambda1=1.3

            [ Bench B ]
            Volt0 = 0.5
            LAMBDA0 = 0.60
            volt1=1
            lambda1=0.8
            volt2=2.25
            lambda2=1.425
            """);
        Assert.Equal(["Bench A", "Bench B"], sensors.Select(s => s.Name));
        Assert.All(sensors, s => Assert.Null(s.Problem));
        Assert.Equal([new(1, 0.7), new(4, 1.3)], sensors[0].Curve!.Points);
        Assert.Equal([new(0.5, 0.6), new(1, 0.8), new(2.25, 1.425)], sensors[1].Curve!.Points);
        Assert.Equal("Bench B", sensors[1].Curve!.Name);
        // Half of the way from 1 to 4 V.
        Assert.Equal(1, sensors[0].Curve!.At(2.5), 12);
    }

    [Fact]
    public void ThePointsAreInTheOrderOfTheirNumbersAndMayBeMany() {
        // Written backwards, 30 of them; as text, 10 would come before 2.
        var lines = Enumerable.Range(0, 30).Reverse().Select(n => string.Create(CultureInfo.InvariantCulture, $"lambda{n}={0.5 + n / 32.0}\r\nvolt{n}={n / 8.0}"));
        var curve = One("[Bench]\r\n" + string.Join("\r\n", lines)).Curve!;
        Assert.Equal(30, curve.Points.Count);
        Assert.Equal(new CurvePoint(10 / 8.0, 0.8125), curve.Points[10]);
        // The numbers need not follow each other.
        Assert.Equal([new(1, 0.7), new(2, 1.1)], One("[Bench]\nvolt9=2\nlambda9=1.1\nvolt3=1\nlambda3=0.7").Curve!.Points);
    }

    [Fact]
    public void NumbersAreReadAlikeInEveryLanguage() {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("pt-PT");
        try {
            Assert.Equal([new(0.5, 0.7), new(1.25, 1.1)], One("[Bench]\nvolt0=0.5\nlambda0=0.7\nvolt1=1.25\nlambda1=1.1").Curve!.Points);
            Assert.Contains("0.5 V", One("[Bench]\nvolt0=0.5\nlambda0=0.7\nvolt1=0.5\nlambda1=1.1").Problem, StringComparison.Ordinal);
        } finally {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void ALambdaWithoutANumberIsTheFirstWhereThatIsMissing() {
        Assert.Equal([new(0, 0.7), new(4, 1.3)], One("[Bench]\nvolt0=0\nlambda=0.7\nvolt1=4\nlambda1=1.3").Curve!.Points);
        Assert.Equal([new(0, 0.7), new(4, 1.3)], One("[Bench]\nlambda=0.9\nvolt0=0\nlambda0=0.7\nvolt1=4\nlambda1=1.3").Curve!.Points);
        // It is no other one.
        Assert.Contains("volt1 has no lambda1", One("[Bench]\nvolt0=0\nlambda0=0.7\nvolt1=4\nlambda=1.3").Problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("volt0=1\nlambda0=0.7\nvolt1=2", "volt1 has no lambda1")]
    [InlineData("volt0=1\nlambda0=0.7\nlambda1=2", "lambda1 has no volt1")]
    [InlineData("volt0=1\nlambda0=0,7\nvolt1=2\nlambda1=1", "lambda0 is \"0,7\"")]
    [InlineData("volt0=\nlambda0=0.7\nvolt1=2\nlambda1=1", "volt0 is \"\"")]
    [InlineData("volt0=1\nlambda0=0.7\nvolt0=2\nlambda1=1", "volt0 is there twice")]
    [InlineData("volt0=1\nlambda0=0.7\nvolt00=2\nlambda1=1", "volt00 is there twice")]
    [InlineData("volt0=1\nlambda=0.7\nlambda=0.8\nvolt1=2\nlambda1=1", "lambda is there twice")]
    [InlineData("volt0=2\nlambda0=0.7\nvolt1=1\nlambda1=1", "1 V comes after 2 V")]
    [InlineData("volt0=1\nlambda0=0.7", "at least two points")]
    [InlineData("volt0=1\nlambda0=0\nvolt1=2\nlambda1=1", "above zero")]
    [InlineData("", "at least two points")]
    public void ASectionThatIsNoCurveSaysWhyAndLeavesTheOthersAlone(string body, string reason) {
        var sensors = SensorIni.Read($"[Bad]\n{body}\n[Good]\nvolt0=1\nlambda0=0.7\nvolt1=2\nlambda1=1\n");
        Assert.Equal(2, sensors.Count);
        Assert.Null(sensors[0].Curve);
        Assert.Contains(reason, sensors[0].Problem, StringComparison.Ordinal);
        Assert.NotNull(sensors[1].Curve);
    }

    [Fact]
    public void WhatIsNoPointIsPassedOver() {
        var curve = One("volt0=9\nnonsense\n[Bench]\nname=mine\nvolts=3\nvolt=3\nvolt-1=3\n# volt0=7\nvolt0=1\nlambda0=0.7\nvolt1=2\nlambda1=1").Curve!;
        Assert.Equal([new(1, 0.7), new(2, 1)], curve.Points);
        Assert.Empty(SensorIni.Read(""));
        Assert.Empty(SensorIni.Read("volt0=1\nlambda0=0.7"));
    }

    [Fact]
    public void ANarrowbandIsReadWithItsWarning() {
        var narrow = One("[Bench]\nvolt0=0\nlambda0=1.25\nvolt1=0.35\nlambda1=1\nvolt2=0.65\nlambda2=1\nvolt3=1\nlambda3=0.75");
        Assert.Null(narrow.Problem);
        Assert.NotNull(narrow.Curve!.Warning);
    }
}
