using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>ECU files (<c>*.ecu.toml</c>): what the editor knows about a board.</summary>
public class EcuTests {
    private const string Full = """
        id = "p28-test"
        name = "Test board"
        doc = "A board for the test."
        tested = true
        tested_by = "someone"
        notices = ["First notice.", "Second notice."]
        differs = ["It differs."]
        """;

    [Fact]
    public void ReadsEveryKey() {
        var ecu = Ecus.Parse(Full);
        Assert.Equal("p28-test", ecu.Id);
        Assert.Equal("Test board", ecu.Name);
        Assert.Equal("A board for the test.", ecu.Doc);
        Assert.True(ecu.Tested);
        Assert.Equal("someone", ecu.TestedBy);
        Assert.Equal(["First notice.", "Second notice."], ecu.Notices);
        Assert.Equal(["It differs."], ecu.Differs);
    }

    [Fact]
    public void ATestedEcuNamesWhoTestedIt() {
        var e = Assert.Throws<HreFormatException>(() => Ecus.Parse("id = \"a\"\nname = \"A\"\ndoc = \"d\"\ntested = true\n"));
        Assert.Contains("tested_by", e.Message);
    }

    [Theory]
    [InlineData("P28")]
    [InlineData("p 28")]
    [InlineData("")]
    public void AnIdHasNoCapitalsOrSpaces(string id) {
        Assert.Throws<HreFormatException>(() => Ecus.Parse($"id = \"{id}\"\nname = \"A\"\ndoc = \"d\"\ntested = false\n"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("doc = \"  \"\n")]
    public void AnEcuSaysWhatItIs(string docLine) {
        var e = Assert.Throws<HreFormatException>(() => Ecus.Parse("id = \"a\"\nname = \"A\"\ntested = false\n" + docLine));
        Assert.Contains("doc", e.Message);
    }

    [Fact]
    public void ARepeatedIdIsReportedNotFatal() {
        var dir = Directory.CreateTempSubdirectory("hre-ecu-").FullName;
        try {
            File.WriteAllText(Path.Combine(dir, "a.ecu.toml"), Full);
            File.WriteAllText(Path.Combine(dir, "b.ecu.toml"), Full);
            var (ecus, errors) = Ecus.LoadDirectory(dir);
            Assert.Single(ecus);
            Assert.Single(errors);
            Assert.Contains("p28-test", errors[0].Message);
        } finally {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void EveryShippedEcuReads() {
        var (ecus, errors) = Ecus.LoadDirectory(Path.Combine(Workspace.RepositoryRoot, "ecus"));
        Assert.Empty(errors);
        Assert.Equal(["p07-lean", "p28", "p30", "p72"], ecus.Select(e => e.Id).Order(StringComparer.Ordinal));
        Assert.All(ecus, e => Assert.False(e.Tested));
    }
}
