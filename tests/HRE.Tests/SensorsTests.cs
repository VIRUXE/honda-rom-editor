using System.Globalization;
using HRE.Datalog;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>Sensor files (<c>*.sensor.toml</c>), and those in <c>sensors/</c> against what their makers print, or the program they are from uses (issue 22).</summary>
public class SensorsTests {
    private const string Full = """
        id = "bench"
        name = "Bench sensor"
        doc = "A sensor for the test."
        output = "The red wire."
        source_kind = "maker"
        source = "A manual"
        url = "https://example.com/manual.pdf"
        unit = "afr"
        stoich = 14.5
        points = [[0.5, 8.7], [2.5, 14.5], [4, 20.3]]
        offset = -0.02
        not_measuring = [{ from = 1, to = 1.25, why = "warming up" }]
        notices = ["First notice.", "Second notice."]
        """;

    private static readonly Lazy<IReadOnlyList<SensorDef>> Shipped = new(() => {
        var (sensors, errors) = Sensors.LoadDirectory(Path.Combine(AppContext.BaseDirectory, "sensors"));
        Assert.Empty(errors);
        return sensors;
    });

    [Fact]
    public void ReadsEveryKey() {
        var sensor = Sensors.Parse(Full);
        Assert.Equal(("bench", "Bench sensor", "A sensor for the test.", "The red wire."), (sensor.Id, sensor.Name, sensor.Doc, sensor.Output));
        Assert.Equal((CurveSource.Maker, "A manual", "https://example.com/manual.pdf"), (sensor.SourceKind, sensor.Source, sensor.Url));
        Assert.Equal(["First notice.", "Second notice."], sensor.Notices);
        Assert.Equal(("Bench sensor", -0.02), (sensor.Curve.Name, sensor.Curve.Offset));
        Assert.Equal([0.5, 2.5, 4], sensor.Curve.Points.Select(p => p.Volts));
        // AFR over the stoichiometric ratio.
        Assert.Equal([0.6, 1, 1.4], sensor.Curve.Points.Select(p => p.Lambda), Near);
        Assert.Equal([new UnmeasuredSpan(1, 1.25, "warming up")], sensor.Curve.NotMeasuring);
        Assert.Null(sensor.Curve.At(1.2));
        Assert.Equal(0.98, sensor.Curve.At(2.5)!.Value, 12);
    }

    [Fact]
    public void AUsersFileNeedsNoMoreThanANameWhoseCurveItIsAUnitAndPoints() {
        var sensor = Sensors.Parse("id = \"a\"\nname = \"A\"\ndoc = \"Mine.\"\nsource_kind = \"own\"\nunit = \"lambda\"\npoints = [[0, 0.5], [5, 1.5]]\n");
        Assert.Equal((null, CurveSource.Own, null, null), (sensor.Output, sensor.SourceKind, sensor.Source, sensor.Url));
        Assert.Empty(sensor.Notices);
        Assert.Equal(1, sensor.Curve.At(2.5)!.Value, 12);
    }

    [Theory]
    [InlineData("points = [[0.5, 8.7], [2.5, 14.5], [4, 20.3]]", "points = [[0.5, 8.7]]", "`points`: a curve needs at least two points")]
    [InlineData("points = [[0.5, 8.7], [2.5, 14.5], [4, 20.3]]", "points = [[2.5, 8.7], [0.5, 14.5]]", "the voltages have to rise from point to point, and 0.5 V comes after 2.5 V")]
    [InlineData("points = [[0.5, 8.7], [2.5, 14.5], [4, 20.3]]", "points = [[0.5, 0], [2.5, 14.5]]", "lambda at 0.5 V is 0, and has to be above zero")]
    [InlineData("points = [[0.5, 8.7], [2.5, 14.5], [4, 20.3]]", "points = [[0.5, 8.7, 1], [2.5, 14.5]]", "`points` must be an array of pairs of numbers")]
    [InlineData("points = [[0.5, 8.7], [2.5, 14.5], [4, 20.3]]", "points = [0.5, 8.7]", "`points` must be an array of pairs of numbers")]
    [InlineData("points = [[0.5, 8.7], [2.5, 14.5], [4, 20.3]]", "points = [[0.5, \"8.7\"], [2.5, 14.5]]", "`points` must be a number")]
    [InlineData("points = [[0.5, 8.7], [2.5, 14.5], [4, 20.3]]", "points = [[0.5, nan], [2.5, 14.5]]", "`points` must be a number")]
    [InlineData("points = [[0.5, 8.7], [2.5, 14.5], [4, 20.3]]", "", "missing `points`")]
    [InlineData("unit = \"afr\"", "", "missing `unit`")]
    [InlineData("unit = \"afr\"", "unit = \"phi\"", "unknown unit `phi`; expected lambda or afr")]
    [InlineData("unit = \"afr\"", "unit = \"lambda\"", "`stoich` goes with `unit` = \"afr\"")]
    [InlineData("stoich = 14.5", "", "`stoich` must say which AFR the maker takes for lambda 1")]
    [InlineData("stoich = 14.5", "stoich = 0", "`stoich` must be above zero")]
    [InlineData("unit = \"afr\"\nstoich = 14.5", "unit = \"lambda\"", "if these are AFR, `unit` must be \"afr\"")]
    [InlineData("[[0.5, 8.7], [2.5, 14.5], [4, 20.3]]", "[[0.5, 0.7], [4, 1.3]]", "if these are lambda, `unit` must be \"lambda\"")]
    [InlineData("offset = -0.02", "offset = \"none\"", "`offset` must be a number")]
    [InlineData("from = 1,", "from = 2,", "`not_measuring`: `from` must not be above `to`")]
    [InlineData("why = \"warming up\"", "reason = \"warming up\"", "`not_measuring` has no key `reason`")]
    [InlineData(", why = \"warming up\"", "", "missing `why`")]
    [InlineData("source_kind = \"maker\"", "", "missing `source_kind`")]
    [InlineData("source_kind = \"maker\"", "source_kind = \"crome\"", "unknown source_kind `crome`; expected maker, program or own")]
    [InlineData("source = \"A manual\"", "", "`source` must say which document or which program the points are from")]
    [InlineData("source_kind = \"maker\"\nsource = \"A manual\"", "source_kind = \"program\"\nsource = \" \"", "`source` must say which document or which program the points are from")]
    [InlineData("offset =", "ofset =", "unknown key `ofset`")]
    [InlineData("\"bench\"", "\"My Bench\"", "`id` = `My Bench`")]
    [InlineData("\"Bench sensor\"", "\" \"", "`name` must not be empty")]
    [InlineData("\"A sensor for the test.\"", "\"\"", "`doc` must not be empty")]
    public void AFileThatMakesNoSensorSaysWhy(string old, string with, string why) {
        var text = Full.ReplaceLineEndings("\n");
        Assert.Contains(old, text, StringComparison.Ordinal);
        Assert.Contains(why, Assert.Throws<HreFormatException>(() => Sensors.Parse(text.Replace(old, with, StringComparison.Ordinal))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFaultyFileAndARepeatedIdAreReportedByNameAndTheOthersRead() {
        var dir = Directory.CreateTempSubdirectory("hre-sensor-").FullName;
        try {
            File.WriteAllText(Path.Combine(dir, "a.sensor.toml"), Full);
            File.WriteAllText(Path.Combine(dir, "b.sensor.toml"), Full);
            File.WriteAllText(Path.Combine(dir, "c.sensor.toml"), "id = ");
            File.WriteAllText(Path.Combine(dir, "d.toml"), "id = ");
            var (sensors, errors) = Sensors.LoadDirectory(dir);
            Assert.Single(sensors);
            Assert.Equal(["b.sensor.toml", "c.sensor.toml"], errors.Select(e => Path.GetFileName(e.Path)));
            Assert.Contains("another sensor already has id `bench`", errors[0].Message, StringComparison.Ordinal);
            Assert.Equal(ProjectErrorKind.Io, Assert.Throws<ProjectException>(() => Sensors.Load(Path.Combine(dir, "none.sensor.toml"))).Kind);
            Assert.Empty(Sensors.LoadDirectory(Path.Combine(dir, "none")).Sensors);
        } finally {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void ADecimalCommaOfTheUsersChangesNothing() {
        var before = CultureInfo.CurrentCulture;
        try {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-PT");
            Assert.Equal("0,5", 0.5.ToString(CultureInfo.CurrentCulture));
            Assert.Equal(0.5, Sensors.Parse(Full).Curve.Points[0].Volts);
            var e = Assert.Throws<HreFormatException>(() => Sensors.Parse(Full.Replace("[2.5, 14.5]", "[0.25, 14.5]", StringComparison.Ordinal)));
            Assert.Contains("0.25 V comes after 0.5 V", e.Message, StringComparison.Ordinal);
        } finally {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void EveryShippedSensorReadsAndSaysWhereItsCurveIsFrom() {
        Assert.Equal(
            ["14point7-jaw", "14point7-spartan-3", "14point7-spartan-3-lite", "aem-30-2300", "aem-30-4110", "aem-30-4110-narrowband", "aem-x-series", "fjo-cwc0002", "horiba-ld-01", "innovate-lc-1", "innovate-lc-2",
                "motec-plm", "narrowband-stock", "plx-m-300", "plx-sm-afr", "tech-edge-2j", "tech-edge-3a1", "tech-edge-diy-wb", "zeitronix-zt-2", "zeitronix-zt-2-before-2010", "zeitronix-zt-3"],
            Shipped.Value.Select(s => s.Id).Order(StringComparer.Ordinal));
        Assert.All(Shipped.Value, sensor => {
            Assert.False(string.IsNullOrWhiteSpace(sensor.Output));
            Assert.False(string.IsNullOrWhiteSpace(sensor.Source));
            // No correction of ours on what the source says.
            Assert.Equal(0, sensor.Curve.Offset);
            // Every one of them says something around lambda 1, and nothing when it is unplugged from the ECU.
            Assert.Contains(Enumerable.Range(0, 256), count => sensor.Curve.OfCount(count) is > 0.98 and < 1.02);
            Assert.Equal((null, null), (sensor.Curve.OfCount(0), sensor.Curve.OfCount(255)));
        });
        // The files are found by their id.
        Assert.All(Shipped.Value, sensor => Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "sensors", sensor.Id + Sensors.FileSuffix))));
    }

    [Fact]
    public void AShippedCurveIsItsMakersOrSaysWhichProgramItIsFrom() {
        Assert.Equal(["14point7-jaw", "horiba-ld-01", "narrowband-stock", "zeitronix-zt-2-before-2010"],
            Shipped.Value.Where(s => s.SourceKind == CurveSource.Program).Select(s => s.Id).Order(StringComparer.Ordinal));
        Assert.All(Shipped.Value, sensor => {
            if (sensor.SourceKind == CurveSource.Program) {
                var program = sensor.Source!.Split(' ')[0];
                Assert.Contains(program, (string[])["CROME", "eCtune", "Uberdata"]);
                Assert.Contains(sensor.Notices, n => n.Contains($"This is the curve the tuning program {program} uses", StringComparison.Ordinal));
            } else {
                Assert.Equal(CurveSource.Maker, sensor.SourceKind);
                Assert.StartsWith("https://", sensor.Url, StringComparison.Ordinal);
            }
        });
    }

    [Fact]
    public void OnlyTheNarrowbandsAmongThemWarn() =>
        Assert.Equal(["aem-30-4110-narrowband", "narrowband-stock"], Shipped.Value.Where(s => s.Curve.Warning is not null).Select(s => s.Id).Order(StringComparer.Ordinal));

    /// <summary>0 to 1 V is 0 to 51 counts. Where the factory sensor says only lean or only rich there is no number.</summary>
    [Fact]
    public void TheFactorySensorHasNoNumberAtItsTwoEnds() {
        var stock = Shipped.Value.Single(s => s.Id == "narrowband-stock").Curve;
        Assert.Equal((null, null, null, null), (stock.At(0.1), stock.At(0.2), stock.At(0.8), stock.At(0.9)));
        // Count 10 is 0.196 to 0.216 V and count 40 is 0.784 to 0.804 V: each reaches into an end.
        Assert.Equal(Enumerable.Range(11, 29), Enumerable.Range(0, 256).Where(count => stock.OfCount(count) is not null));
        Assert.All(Enumerable.Range(11, 29), count => Assert.InRange(stock.OfCount(count)!.Value, 0.9, 1.1));
    }

    /// <summary>
    /// What the maker's document prints for a voltage, typed in from it and not from the file.
    /// Where it gives AFR and lambda both, lambda is what is written here.
    /// </summary>
    [Theory]
    [InlineData("innovate-lc-1", 2.5, 14.87 / 14.7)]       // halfway from 7.35 to 22.39 AFR
    [InlineData("innovate-lc-1", 4.999, 1.523)]            // "5.0V = 1.523 Lambda"
    [InlineData("innovate-lc-1", 0.001, 0.5)]              // "0V = .5 Lambda"
    [InlineData("innovate-lc-2", 2.5, 14.87 / 14.7)]
    [InlineData("aem-30-4110", 2.5, 1.025)]                // table 2: 15.00 AFR
    [InlineData("aem-30-4110", 4.98, 1.364)]               // next to its last row, 4.99 V = 1.365
    [InlineData("aem-30-4110-narrowband", 0.905 - 1e-6, 0.683)]
    [InlineData("aem-30-4110-narrowband", 0.6, 0.990)]
    [InlineData("aem-30-4110-narrowband", 0.41, 1.008)]
    [InlineData("aem-30-4110-narrowband", 0.1, 1.093)]
    [InlineData("aem-30-2300", 4.06, 1)]                   // 14.64 AFR
    [InlineData("aem-30-2300", 2.5, 11.15 / 14.64)]        // a straight line from its ends would give 0.95
    [InlineData("aem-30-2300", 4.84, 18.19 / 14.64)]
    [InlineData("aem-30-2300", 0.31, 8.64 / 14.64)]
    [InlineData("aem-x-series", 3, 0.985)]                 // 0.1621 x volts + 0.4990
    [InlineData("aem-x-series", 0.51, 0.582)]
    [InlineData("aem-x-series", 4.49, 1.227)]
    [InlineData("plx-m-300", 0.001, 0.68)]
    [InlineData("plx-m-300", 4.999, 1.36)]
    [InlineData("plx-sm-afr", 2.35, 1)]
    [InlineData("plx-sm-afr", 0.001, 0.68)]
    [InlineData("plx-sm-afr", 4.999, 1.36)]
    [InlineData("zeitronix-zt-2", 2.55, 1)]                // 14.7 = 2 x 2.55 + 9.6
    [InlineData("zeitronix-zt-3", 4, 17.6 / 14.7)]
    [InlineData("fjo-cwc0002", 2.42, 14.4 / 14.7)]         // between 14.25 and 14.50 of the table
    [InlineData("fjo-cwc0002", 1.61, 12.0 / 14.7)]
    [InlineData("fjo-cwc0002", 1.01, 10.5 / 14.7)]
    [InlineData("fjo-cwc0002", 2.8, 17.0 / 14.7)]          // off the graph
    [InlineData("tech-edge-diy-wb", 1.45, 0.696)]
    [InlineData("tech-edge-diy-wb", 2, 0.828)]
    [InlineData("tech-edge-diy-wb", 2.5, 1)]
    [InlineData("tech-edge-diy-wb", 2.85, 1.337)]
    [InlineData("tech-edge-3a1", 2.85, 1)]                 // 14.7 = 2 x 2.85 + 9
    [InlineData("tech-edge-2j", 4, 17 / 14.7)]
    [InlineData("14point7-spartan-3", 2.5, 1.02)]          // halfway from 0.68 to 1.36
    [InlineData("14point7-spartan-3-lite", 1.25, 0.85)]
    [InlineData("motec-plm", 2, 1)]                        // 0.500 + 0.250 for each volt
    [InlineData("motec-plm", 4, 1.5)]
    public void AShippedSensorGivesWhatItsMakerPrints(string id, double volts, double lambda) =>
        Assert.Equal(lambda, Shipped.Value.Single(s => s.Id == id).Curve.At(volts)!.Value, 0.0011);

    [Fact]
    public void WhatAMakerGivesForNotMeasuringIsNoReading() {
        var xSeries = Shipped.Value.Single(s => s.Id == "aem-x-series").Curve;
        Assert.Equal(["the sensor is not ready", "the controller reports a sensor error"], xSeries.NotMeasuring.Select(s => s.Why));
        // From 0.51 to 4.47 V. Its lean end is a lambda of 1.23, which no limit would find.
        Assert.Equal(Enumerable.Range(26, 203), Enumerable.Range(0, 256).Where(count => xSeries.OfCount(count) is not null));
    }

    /// <summary>What the program a curve is from makes of a voltage, typed in or worked out by hand from its table.</summary>
    [Theory]
    [InlineData("narrowband-stock", 0.25, 1.05)]           // 0 V = 1.30, 0.30 V = 1.00
    [InlineData("narrowband-stock", 0.5, 1)]
    [InlineData("narrowband-stock", 0.75, 0.95)]           // 0.70 V = 1.00, 1.00 V = 0.70
    [InlineData("horiba-ld-01", 0.5, 0.7)]
    [InlineData("horiba-ld-01", 2, 1)]
    [InlineData("horiba-ld-01", 4.5, 1.5)]
    [InlineData("14point7-jaw", 1.28, 0.87)]
    [InlineData("14point7-jaw", 1.47, 1)]
    [InlineData("14point7-jaw", 2.02, 1.37)]
    [InlineData("zeitronix-zt-2-before-2010", 0.706, 10.40 / 14.7)]   // the table for counts 36, 64, 102, 127 and 140
    [InlineData("zeitronix-zt-2-before-2010", 1.255, 11.44 / 14.7)]
    [InlineData("zeitronix-zt-2-before-2010", 2, 13.15 / 14.7)]
    [InlineData("zeitronix-zt-2-before-2010", 2.49, 1)]
    [InlineData("zeitronix-zt-2-before-2010", 2.745, 16.41 / 14.7)]
    public void AShippedSensorGivesWhatTheProgramItIsFromMakesOfIt(string id, double volts, double lambda) =>
        Assert.Equal(lambda, Shipped.Value.Single(s => s.Id == id).Curve.At(volts)!.Value, 0.0011);

    private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-12;
}
