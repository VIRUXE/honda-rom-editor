using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>How a definitions file says what step of a column axis the ECU makes of the MAP sensor's reading (issue 22).</summary>
public class MapStepTests {
    private static string Table(string fromMap, string rowMore = "") => DefinitionPackTests.Minimal() + $$"""

        [[param]]
        category = "Fuel"
        name = "n"
        address = 0x100
        kind = "table"
        rows = 2
        cols = 2
        row_axis = { label = 'r', address = 0x10, encoding = 'bytes'{{rowMore}} }
        col_axis = { label = 'c', address = 0x20, encoding = 'bytes', from_map = {{fromMap}} }
        """;

    private static ParamDef Def(string fromMap, RomImage? image = null) =>
        Assert.Single(DefinitionPacks.Parse(Table(fromMap)).Resolve(image ?? DefinitionPackTests.Blank).Defs);

    [Fact]
    public void AReadingBecomesAStepOnAStraightLine() {
        var factory = new MapStep(2, -48, 0x0B, 0xA1);
        Assert.Equal(88f, factory.Of(0x44));    // 2 x 68 - 48
        // The step is one byte: it stops at both ends.
        Assert.Equal(0f, factory.Of(0x0B));     // 2 x 11 - 48 is below zero
        Assert.Equal(255f, factory.Of(0xA1));   // 2 x 161 - 48 is 274
        // The ECU does not take a reading beyond the limits; it goes on with the step it had.
        Assert.Null(factory.Of(0x0A));
        Assert.Null(factory.Of(0xA2));
        Assert.Equal(187f, new MapStep(1, 0).Of(0xBB));
    }

    [Fact]
    public void APackGivesTheLineAndTheLimits() {
        Assert.Equal(new MapStep(2, -48, 11, 161), Def("{ scale = 2, bias = -48, min = 11, max = 161 }").ColAxis.FromMap);
        // Without them the step is the reading.
        Assert.Equal(new MapStep(1, 0, 0, 255), Def("{ }").ColAxis.FromMap);
        // An axis that says nothing is not known to follow the sensor.
        Assert.Null(Assert.Single(DefinitionPacks.Parse(Table("{ }")).Resolve(DefinitionPackTests.Blank).Defs).RowAxis.FromMap);
    }

    [Fact]
    public void TheLimitsCanBeReadFromTheRom() {
        var image = DefinitionPackTests.Blank.With([(0x200, 0x0C), (0x201, 0xF0)]);
        Assert.Equal(new MapStep(1, 0, 12, 240), Def("{ min = { at = 0x200 }, max = { at = 0x201 } }", image).ColAxis.FromMap);
    }

    [Fact]
    public void ALineThatHoldsForSomeRomsOnlyIsLeftOutForTheOthers() {
        const string Line = "{ when = [{ address = 0x200, value = [0x00], mask = [0x03] }] }";
        Assert.NotNull(Def(Line, DefinitionPackTests.Blank.With(0x200, 0x04)).ColAxis.FromMap);
        // The table is shown all the same: only the way from the sensor to its columns is not known.
        Assert.Null(Def(Line, DefinitionPackTests.Blank.With(0x200, 0x02)).ColAxis.FromMap);
    }

    [Theory]
    [InlineData("{ scale = 0 }", "`col_axis.from_map.scale` must not be 0")]
    [InlineData("{ of = 'tps' }", "`col_axis.from_map` has no key `of`")]
    [InlineData("3", "`col_axis.from_map` must be a table")]
    public void RejectsWhatItCannotRead(string fromMap, string reason) =>
        Assert.Contains(reason, Assert.Throws<HreFormatException>(() => DefinitionPacks.Parse(Table(fromMap))).Message, StringComparison.Ordinal);

    [Fact]
    public void OnlyColumnsAreMadeFromThePressure() {
        var e = Assert.Throws<HreFormatException>(() => DefinitionPacks.Parse(Table("{ }", ", from_map = { }")));
        Assert.Contains("only `col_axis` has `from_map`", e.Message, StringComparison.Ordinal);
    }

    /// <summary>The fuel tables of every pack and of the shipped base say how the reading becomes a column.</summary>
    [Theory]
    [InlineData("obd1-p30", 2, -48)]
    [InlineData("obd1-p72", 2, -48)]
    [InlineData("obd1-p28", 2, -48)]
    [InlineData("uberdata-p72", 1, -24)]
    [InlineData("crome-gold", 1, 0)]
    [InlineData("ectune-273", 1, 0)]
    [InlineData("crome-p30-boost", 1, 0)]
    [InlineData("crome-p30-boost1", 1, 0)]
    [InlineData("crome-p30-boost-rev", 1, 0)]
    [InlineData("crome-p72-boost", 1, 0)]
    public void TheFuelTablesOfThePacksSayIt(string id, float scale, float bias) {
        var pack = DefinitionPacks.Load(Path.Combine(Workspace.RepositoryRoot, "packs", id + DefinitionPacks.FileSuffix));
        var fuel = pack.Params.Where(p => p.Name.StartsWith("Fuel Map", StringComparison.Ordinal)).ToList();
        Assert.True(fuel.Count >= 2);
        Assert.All(fuel, p => Assert.Equal((scale, bias), (p.ColAxis!.FromMap!.Scale, p.ColAxis.FromMap.Bias)));
    }

    [Fact]
    public void SoDoTheFuelTablesOfTheBase() {
        var file = ParamDefinitions.Parse(File.ReadAllText(Path.Combine(Workspace.P28Base, "definitions.toml")));
        var fuel = file.Params.Where(p => p.Name.StartsWith("Fuel Map", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, fuel.Count);
        Assert.All(fuel, p => Assert.Equal((2f, -48f), (p.ColAxis!.FromMap!.Scale, p.ColAxis.FromMap.Bias)));
    }
}
