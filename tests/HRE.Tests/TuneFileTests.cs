using HRE.Definitions;

namespace HRE.Tests;

public class TuneFileTests {
    private const string Example = """"
        hre = 1
        base = "p28-230"
        base_version = 1
        notes = """
        Stage 1, 240 cc injectors.
        """

        [features]
        FEATURE_EVAP_PURGE = false

        [options]
        DATALOG_PROTOCOL = "hre-stream"

        [[edit]]
        symbol = "tbl_fuel_low"
        offset = 12
        value = 141
        """";

    private static Tune Small(string notes = "") => new() { Base = "p28-230", BaseVersion = 2, Notes = notes };

    [Fact]
    public void ReadsTheExampleOfTheDesign() {
        var tune = TuneFile.Parse(Example.Replace("\r\n", "\n"));
        Assert.Equal("p28-230", tune.Base);
        Assert.Equal(1, tune.BaseVersion);
        Assert.Equal("Stage 1, 240 cc injectors.\n", tune.Notes);
        Assert.False(tune.Features["FEATURE_EVAP_PURGE"]);
        Assert.Equal("hre-stream", tune.Options["DATALOG_PROTOCOL"]);
        Assert.Equal([new OverlayEdit("tbl_fuel_low", 12, 141)], tune.Overlay.Edits);
    }

    [Fact]
    public void WritesWhatItRead() {
        var tune = TuneFile.Parse(Example.Replace("\r\n", "\n"));
        var text = TuneFile.Render(tune);
        Assert.Equal(tune, TuneFile.Parse(text));
        Assert.Equal(text, TuneFile.Render(TuneFile.Parse(text)));
    }

    [Theory]
    [InlineData("a \"\"\" b \\ ç 日本")]
    [InlineData("\nstarts with a line break")]
    [InlineData("ends with a line break\n")]
    [InlineData("\n\nboth\n\n")]
    [InlineData("tab\there, carriage\rreturn, bell\a")]
    public void NotesKeepQuotesBackslashesAndOtherAlphabets(string notes) {
        var tune = Small(notes);
        var text = TuneFile.Render(tune);
        Assert.Equal(notes, TuneFile.Parse(text).Notes);
        Assert.Equal(tune, TuneFile.Parse(text));
    }

    [Fact]
    public void ReadsWindowsLineEndings() {
        var tune = TuneFile.Parse(Example.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        Assert.Equal("Stage 1, 240 cc injectors.\n", tune.Notes);
        Assert.Equal(TuneFile.Parse(Example.Replace("\r\n", "\n")), tune);
    }

    [Fact]
    public void AnEmptyTuneIsThreeLines() {
        var text = TuneFile.Render(new Tune { Base = "p28-230", BaseVersion = 1 });
        Assert.Equal("hre = 1\nbase = \"p28-230\"\nbase_version = 1\n", text);
    }

    [Fact]
    public void RefusesANewerFormat() {
        var e = Assert.Throws<HreFormatException>(() => TuneFile.Parse("hre = 2\nbase = \"x\"\nbase_version = 1\n"));
        Assert.Contains("newer version of the editor", e.Message);
        Assert.Throws<HreFormatException>(() => TuneFile.Parse("base = \"x\"\nbase_version = 1\n"));
        var withNewKey = Assert.Throws<HreFormatException>(() => TuneFile.Parse("hre = 2\nbase = \"x\"\nbase_version = 1\nsomething_new = 1\n"));
        Assert.Contains("newer version of the editor", withNewKey.Message);
    }

    [Fact]
    public void RefusesAnEcuKey() {
        var e = Assert.Throws<HreFormatException>(() => TuneFile.Parse("hre = 1\nbase = \"x\"\nbase_version = 1\necu = \"p28\"\n"));
        Assert.Contains("does not name an ECU", e.Message);
        var unknown = Assert.Throws<HreFormatException>(() => TuneFile.Parse("hre = 1\nbase = \"x\"\nbase_version = 1\ncolour = 3\n"));
        Assert.Contains("colour", unknown.Message);
    }

    [Fact]
    public void RefusesTwoEditsOfOneByte() {
        var text = "hre = 1\nbase = \"x\"\nbase_version = 1\n\n[[edit]]\nsymbol = \"tbl\"\noffset = 7\nvalue = 1\n\n[[edit]]\nsymbol = \"tbl\"\noffset = 7\nvalue = 2\n";
        var e = Assert.Throws<HreFormatException>(() => TuneFile.Parse(text));
        Assert.Contains("tbl", e.Message);
        Assert.Contains("7", e.Message);
    }

    [Fact]
    public void RefusesAFeatureThatIsNotTrueOrFalseAndAnOptionThatIsNotText() {
        var head = "hre = 1\nbase = \"x\"\nbase_version = 1\n";
        Assert.Contains("FEATURE_A", Assert.Throws<HreFormatException>(() => TuneFile.Parse(head + "[features]\nFEATURE_A = 1\n")).Message);
        Assert.Contains("OPT_A", Assert.Throws<HreFormatException>(() => TuneFile.Parse(head + "[options]\nOPT_A = 3\n")).Message);
    }

    [Fact]
    public void KeepsSettingsItDoesNotKnow() {
        var tune = Small() with {
            Features = new Dictionary<string, bool> { ["FEATURE_FROM_THE_FUTURE"] = true, ["A"] = false },
            Options = new Dictionary<string, string> { ["OPTION_FROM_THE_FUTURE"] = "yes" },
        };
        var again = TuneFile.Parse(TuneFile.Render(tune));
        Assert.True(again.Features["FEATURE_FROM_THE_FUTURE"]);
        Assert.Equal("yes", again.Options["OPTION_FROM_THE_FUTURE"]);
        Assert.Equal(tune, again);
    }

    [Fact]
    public void SavingLeavesNoTemporaryFile() {
        var dir = Directory.CreateTempSubdirectory("hre-tune-").FullName;
        try {
            var path = Path.Combine(dir, "mine" + TuneFile.FileSuffix);
            TuneFile.Save(path, Small("first"));
            TuneFile.Save(path, Small("second"));
            Assert.Equal([path], Directory.GetFileSystemEntries(dir));
            Assert.Equal("second", TuneFile.Load(path).Notes);
        } finally {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void LoadNamesTheFileThatCannotBeRead() {
        var dir = Directory.CreateTempSubdirectory("hre-tune-").FullName;
        try {
            var path = Path.Combine(dir, "bad.hre");
            File.WriteAllText(path, "hre = 9\n");
            var e = Assert.Throws<ProjectException>(() => TuneFile.Load(path));
            Assert.Equal(ProjectErrorKind.Format, e.Kind);
            var missing = Assert.Throws<ProjectException>(() => TuneFile.Load(Path.Combine(dir, "none.hre")));
            Assert.Equal(ProjectErrorKind.Io, missing.Kind);
        } finally {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void ATuneWithTwoEditsOnTheSameByteCannotBeWritten() {
        var tune = new Tune {
            Base = "p28-230",
            BaseVersion = 1,
            Overlay = new Overlay([new OverlayEdit("tbl_fuel_low", 12, 141), new OverlayEdit("tbl_fuel_low", 12, 142)]),
        };
        var error = Assert.Throws<ArgumentException>(() => TuneFile.Render(tune));
        Assert.Contains("tbl_fuel_low", error.Message);
        Assert.Contains("12", error.Message);
    }

    [Fact]
    public void TheFormatVersionIsReadWithoutReadingTheRest() {
        Assert.Equal(2, TuneFile.FormatVersionOf("hre = 2\nfuture_key = 1"));
        Assert.Throws<HreFormatException>(() => TuneFile.Parse("hre = 2\nfuture_key = 1"));
        Assert.Equal(1, TuneFile.FormatVersionOf("hre = 1\r\nbase = \"x\""));
        Assert.Null(TuneFile.FormatVersionOf("base = \"x\""));
        Assert.Null(TuneFile.FormatVersionOf("hre = \"1\""));
        Assert.Null(TuneFile.FormatVersionOf("not toml {"));
    }
}
