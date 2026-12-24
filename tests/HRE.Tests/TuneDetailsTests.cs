using System.Drawing;
using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using HRE.App;
using HRE.Build;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>
/// The pages of a tune: how it fits the ECU picked, its features, its notes, every refusal in
/// plain words, and the controls of <see cref="PageView"/> that switch features and pick options.
/// Sessions are made on a thread of their own without a synchronization context and built with the
/// fakes of <see cref="FakeTuneBuilds"/>; a test waits for <see cref="TuneSession.WhenIdle"/> before it looks.
/// </summary>
[Collection(ShownWindows.Name)]
public sealed partial class TuneDetailsTests : IDisposable {
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private const string Plain = "hre = 1\nbase = \"minibase\"\nbase_version = 2\n";

    /// <summary>Words that belong to the library and not to the window; the labels and docs a program gives itself are left out of the check.</summary>
    [GeneratedRegex(@"(?i)\b(overlay|manifest|define|symbol|base program|assembl)|\bbase\b")]
    private static partial Regex BannedWords();

    [GeneratedRegex(@"(?i)error|invalid|failed|exception")]
    private static partial Regex ProblemWords();

    private readonly List<string> made = [];
    private readonly List<TuneSession> sessions = [];

    private string NewFolder() {
        var root = Directory.CreateTempSubdirectory("hre_tunedetails_");
        made.Add(root.FullName);
        return root.FullName;
    }

    public void Dispose() {
        foreach (var session in sessions) {
            session.Dispose();
            session.WhenIdle().Wait(Patience);
        }
        foreach (var folder in made) TempFolders.Delete(folder);
    }

    private static void Isolated(Action body) {
        Exception? failure = null;
        var thread = new Thread(() => {
            try {
                body();
            } catch (Exception e) {
                failure = e;
            }
        }) { IsBackground = true };
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromMinutes(1)), "the test did not end: something is stuck");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private (string Folder, BuildGate Gate, TuneContext Context) Setup() {
        var folder = NewFolder();
        var gate = new BuildGate();
        return (folder, gate, FakeTuneBuilds.Context(Path.Combine(folder, "builds"), gate));
    }

    private TuneSession Started(TuneContext context, string? ecu = "a") {
        var settings = ecu is null ? new AppSettings() : new AppSettings { LastEcu = ecu };
        var session = TuneSession.New(FakeTuneBuilds.MiniBase, context, settings);
        sessions.Add(session);
        return session;
    }

    private TuneSession Opened(string path, TuneContext context, string? ecu = "a") {
        var settings = ecu is null ? new AppSettings() : new AppSettings { LastEcu = ecu };
        var opened = Assert.IsType<TuneOpenResult.Opened>(TuneSession.Open(path, context, settings));
        sessions.Add(opened.Session);
        return opened.Session;
    }

    private static void Idle(TuneSession session) => Assert.True(session.WhenIdle().Wait(Patience), "waited ten seconds for the build");

    private static IEnumerable<PageBlock.Section> Sections(IEnumerable<PageBlock> blocks) => blocks.OfType<PageBlock.Section>();

    private static IEnumerable<PageBlock.Notice> Notices(IEnumerable<PageBlock> blocks) => blocks.OfType<PageBlock.Notice>();

    private static PageBlock.Section Section(DetailPage page, string heading) => Assert.Single(Sections(page.Blocks), s => s.Heading == heading);

    private static string Row(DetailPage page, string section, string label) => Assert.Single(Section(page, section).Rows, r => r.Label == label).Value;

    private static string[] Lines(DetailPage page, string section) => [.. Section(page, section).Rows.Select(r => r.Value)];

    /// <summary>Everything a page says outside its technical sections, and outside the labels and docs a program gives its own features.</summary>
    private static string PlainText(IEnumerable<PageBlock> blocks) => string.Join("\n", blocks.SelectMany<PageBlock, string>(b => b switch {
        PageBlock.Paragraph p => [p.Value],
        PageBlock.Notice n => [n.Heading, n.Body],
        PageBlock.Section { Technical: false } s => [s.Heading, .. s.Rows.SelectMany(r => new[] { r.Label, r.Value })],
        PageBlock.Actions a => [a.Heading ?? "", .. a.Items.Select(i => i.Label)],
        _ => [],
    }));

    private static string PlainText(DetailPage page) => $"{page.Title}\n{page.Subtitle}\n{PlainText(page.Blocks)}";

    private static void AssertPlain(string text, string what) {
        Assert.DoesNotMatch(BannedWords(), text);
        Assert.True(!text.Contains("0x", StringComparison.Ordinal), $"{what} shows a hexadecimal number");
    }

    private static BuildTune Failing(Exception failure) => (_, _, _, _, _) => Task.FromException<BuildResult>(failure);

    [Fact]
    public void EachFitStateIsSaidOnTheFirstPage() => Isolated(() => {
        var (_, _, context) = Setup();

        var fitting = Started(context, "a");
        Idle(fitting);
        var fits = Details.Tune(fitting);
        Assert.Equal("New tune", fits.Title);
        Assert.Equal("Tune made on the minibase program", fits.Subtitle);
        Assert.Equal(new PageBlock.Notice(Severity.Good, "Fits the Board A", "The program builds for this ECU and nothing is left open."), Assert.Single(Notices(fits.Blocks)));
        Assert.Equal("Fits", Row(fits, "This tune on this ECU", "State"));
        Assert.Equal("Board A", Row(fits, "This tune on this ECU", "ECU"));
        Assert.DoesNotContain(Sections(fits.Blocks), s => s.Heading is "Open points" or "What is known to differ on this board");

        var opening = Started(context, "b");
        Idle(opening);
        var open = Details.Tune(opening);
        Assert.Equal(new PageBlock.Notice(Severity.Warning, "Fits the Board B, with open points", "The program builds for this ECU, but some things are not handled yet. Each is listed under Open points."), Assert.Single(Notices(open.Blocks)));
        Assert.Equal("Fits, with open points", Row(open, "This tune on this ECU", "State"));
        Assert.Equal(["One input is not read yet."], Lines(open, "Open points"));

        var cannot = Started(context, "c");
        Idle(cannot);
        var page = Details.Tune(cannot);
        var notice = Assert.Single(Notices(page.Blocks));
        Assert.Equal((Severity.Problem, "Cannot be built for the Board C yet"), (notice.Severity, notice.Heading));
        Assert.Equal("The program has no build for this ECU yet, so no ROM is exported for it. The tune is shown as built for the Board A, and cannot be changed while this ECU is picked.", notice.Body);
        Assert.Equal("Cannot be built yet", Row(page, "This tune on this ECU", "State"));
        Assert.Equal("A board the program has no build for.", Row(page, "This tune on this ECU", "How to recognise it"));
        Assert.Equal(["Its starter is read elsewhere."], Lines(page, "What is known to differ on this board"));
        Assert.Equal("Board A", Row(page, "About this tune", "Built for"));
        Assert.Equal(Severity.Good, Details.FitSeverity(FitState.Fits));
        Assert.Equal(Severity.Warning, Details.FitSeverity(FitState.FitsWithOpenPoints));
        Assert.Equal(Severity.Problem, Details.FitSeverity(FitState.CannotBuild));
        Assert.Equal(["Fits", "Fits, with open points", "Cannot be built yet"], Enum.GetValues<FitState>().Select(Details.FitWords));
    });

    [Fact]
    public void WithNoRomBuiltThePageDoesNotSayItIsShownBuiltOrBuilds() => Isolated(() => {
        var (folder, _, context) = Setup();
        const string Pick = "Pick the ECU at the top of the window; you can change it at any time.";
        var noImage = context with { Build = (_, _, _, _, _) => Task.FromResult(new BuildResult()) };
        var thrown = context with { Build = Failing(new BuildToolException("rasm66k.exe ended with code 3")) };
        var assembler = context with { Build = null };

        // Whatever the reason there is no ROM: the assembler is missing, the build failed, or it gave no image.
        foreach (var (why, made) in new[] { ("the assembler is missing", assembler), ("the build failed", thrown), ("the build gave no image", noImage) }) {
            var fits = Started(made, "a");
            Idle(fits);
            Assert.Null(fits.Shown?.Document);
            var page = Details.Tune(fits);
            var fit = Assert.Single(Notices(page.Blocks), n => n.Heading == "Fits the Board A");
            Assert.True(Severity.Info == fit.Severity, why);
            Assert.Equal("The program is made for this ECU and nothing is left open.", fit.Body);
            Assert.Equal("Fits", Row(page, "This tune on this ECU", "State"));

            var open = Started(made, "b");
            Idle(open);
            var openFit = Assert.Single(Notices(Details.Tune(open).Blocks), n => n.Heading == "Fits the Board B, with open points");
            Assert.Equal(new PageBlock.Notice(Severity.Warning, "Fits the Board B, with open points", "The program is made for this ECU, with open points. Each is listed under Open points."), openFit);

            var cannot = Started(made, "c");
            Idle(cannot);
            var cannotFit = Assert.Single(Notices(Details.Tune(cannot).Blocks), n => n.Heading == "Cannot be built for the Board C yet");
            Assert.Equal(new PageBlock.Notice(Severity.Problem, "Cannot be built for the Board C yet", "The program has no build for this ECU yet, so no ROM is exported for it."), cannotFit);

            var first = Started(made, null);
            Idle(first);
            var ask = Assert.Single(Notices(Details.Tune(first).Blocks), n => n.Heading == "Which ECU will this tune go into?");
            Assert.Equal(new PageBlock.Notice(Severity.Info, "Which ECU will this tune go into?", Pick), ask);
        }

        // The words of the page never claim a ROM that is not there.
        var odd = Opened(FakeTuneBuilds.WriteTune(folder, "odd.hre", Plain + "\n[[edit]]\nsymbol = \"nosuch\"\noffset = 0\nvalue = 1\n"), context);
        Idle(odd);
        Assert.Null(odd.Shown!.Document);
        Assert.Equal(Severity.Info, Assert.Single(Notices(Details.Tune(odd).Blocks), n => n.Heading == "Fits the Board A").Severity);

        // While the first build is still going there is no ROM either.
        var (_, gate, held) = Setup();
        gate.Hold();
        var building = Started(held, "a");
        Assert.True(building.IsBuilding);
        Assert.Equal(Severity.Info, Assert.Single(Notices(Details.Tune(building).Blocks), n => n.Heading == "Fits the Board A").Severity);
        gate.Release();
        Idle(building);
        Assert.Equal(Severity.Good, Assert.Single(Notices(Details.Tune(building).Blocks), n => n.Heading == "Fits the Board A").Severity);
    });

    [Fact]
    public void AnEcuNotRunOnRealHardwareSaysSoWhereverItIsNamed() => Isolated(() => {
        var (_, _, context) = Setup();
        const string Suffix = "Not run on a real engine computer yet.";
        Assert.Equal("Not run on a real engine computer yet", Details.Untested);
        Assert.Equal($"Board A - Fits. {Suffix}", Details.EcuItem(FakeTuneBuilds.EcuA, FitState.Fits));
        Assert.Equal("Board B - Fits, with open points", Details.EcuItem(FakeTuneBuilds.EcuB, FitState.FitsWithOpenPoints));
        Assert.Equal($"Fits. {Suffix}", Details.FitLine(new EcuFit(FitState.Fits, []), FakeTuneBuilds.EcuA));
        Assert.Equal("Fits, with open points", Details.FitLine(new EcuFit(FitState.FitsWithOpenPoints, ["x"]), FakeTuneBuilds.EcuB));

        // What the selector lists, and a screen reader reads, is the same words.
        var session = Started(context, "a");
        Assert.Equal(["Board A - Fits. " + Suffix, "Board B - Fits, with open points", $"Board C - Cannot be built yet. {Suffix}"], session.Choices.Select(c => c.ToString()));

        Assert.Equal("Not run on a real engine computer yet", Row(Details.Tune(session), "This tune on this ECU", "Tested"));
        var tested = Details.Tune(Started(context, "b"));
        Assert.Equal("Run on a real engine computer by a bench in the tests", Row(tested, "This tune on this ECU", "Tested"));
    });

    [Fact]
    public void TheNoticesOfTheEcuAreOnTheFirstPage() => Isolated(() => {
        var (_, _, context) = Setup();
        var page = Details.Tune(Started(context, "b"));
        Assert.Equal(["Pin 9 is not used."], Lines(page, "Good to know about the Board B"));
        Assert.DoesNotContain(Sections(Details.Tune(Started(context, "a")).Blocks), s => s.Heading.StartsWith("Good to know", StringComparison.Ordinal));
    });

    [Fact]
    public void SettingsTheProgramDoesNotHaveAreListedNotHidden() => Isolated(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "old.hre", Plain + "\n[features]\nOLD_THING = true\n\n[options]\nOLD_CHOICE = \"x\"\n");
        var session = Opened(path, context);
        Idle(session);
        string[] expected = [
            "This tune switches on OLD_THING, which this program does not have.",
            "This tune sets OLD_CHOICE, which this program does not have.",
            "They stay in the tune, unused, and are kept when it is saved.",
        ];
        Assert.Equal(expected, Lines(Details.Tune(session), "Settings this program does not have"));
        Assert.Equal(expected, Lines(Details.Features(session), "Settings this program does not have"));
        // The build reported them too; they are not said twice.
        Assert.DoesNotContain(Sections(Details.Tune(session).Blocks), s => s.Heading == "Other things the build reported");
        Assert.DoesNotContain(Sections(Details.Tune(Opened(FakeTuneBuilds.WriteTune(folder, "plain.hre", Plain), context)).Blocks), s => s.Heading == "Settings this program does not have");
    });

    [Fact]
    public void TheFirstPageAsksForTheEcuTheVeryFirstTime() => Isolated(() => {
        var (_, _, context) = Setup();
        var session = Started(context, ecu: null);
        Idle(session);
        var ask = Notices(Details.Tune(session).Blocks).Single(n => n.Severity == Severity.Info);
        Assert.Equal("Which ECU will this tune go into?", ask.Heading);
        Assert.Equal("It is built for the Board A for now. Pick the ECU at the top of the window; you can change it at any time.", ask.Body);

        session.PickEcu("b");
        Idle(session);
        Assert.DoesNotContain(Notices(Details.Tune(session).Blocks), n => n.Heading == "Which ECU will this tune go into?");
    });

    [Fact]
    public void ATuneFromAnOlderProgramSaysSo() => Isolated(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "older.hre", "hre = 1\nbase = \"minibase\"\nbase_version = 1\n");
        var session = Opened(path, context);
        Idle(session);
        var older = Notices(Details.Tune(session).Blocks).Single(n => n.Severity == Severity.Info);
        Assert.Equal("Made on an older version of the minibase program", older.Heading);
        Assert.Equal("It is built on version 2, the one this version of Honda ROM Editor has. The tune takes that version when you save it.", older.Body);

        Assert.IsType<SaveResult.Saved>(session.Save(path));
        Assert.DoesNotContain(Notices(Details.Tune(session).Blocks), n => n.Heading.StartsWith("Made on an older", StringComparison.Ordinal));
    });

    [Fact]
    public void WhileBuildingThePageSaysSo() => Isolated(() => {
        var (_, gate, context) = Setup();
        gate.Hold();
        var session = Started(context, "b");
        Assert.True(session.IsBuilding);
        var first = Assert.Single(Notices(Details.Tune(session).Blocks), n => n.Severity == Severity.Info);
        Assert.Equal(new PageBlock.Notice(Severity.Info, "Building the ROM for the Board B", "The tables appear in the list when it is ready."), first);
        Assert.Equal("Not built yet", Row(Details.Tune(session), "About this tune", "Built for"));

        gate.Release();
        Idle(session);
        Assert.DoesNotContain(Notices(Details.Tune(session).Blocks), n => n.Heading.StartsWith("Building", StringComparison.Ordinal));
        Assert.Equal("Board B", Row(Details.Tune(session), "About this tune", "Built for"));

        // With a ROM on screen, a new build leaves it where it is until it is ready.
        gate.Hold();
        session.SetFeature("FEATURE_X", false);
        var again = Assert.Single(Notices(Details.Tune(session).Blocks), n => n.Severity == Severity.Info);
        Assert.Equal(new PageBlock.Notice(Severity.Info, "Building the ROM for the Board B", "The tables stay as they were until it is ready."), again);
        gate.Release();
        Idle(session);
    });

    [Fact]
    public void WithoutTheAssemblerThePageSaysWhereItWasLookedFor() => Isolated(() => {
        var (_, _, context) = Setup();
        var session = Started(context with { Build = null }, "a");
        Assert.False(session.CanBuild);
        var page = Details.Tune(session);
        var blocks = page.Blocks;
        Assert.Equal(new PageBlock.Notice(Severity.Problem, "The ROM of this tune cannot be built on this computer",
            "Honda ROM Editor needs the program rasm66k to build it, and did not find it. Put rasm66k.exe in the folder of Honda ROM Editor, then start Honda ROM Editor again."), blocks[0]);
        Assert.Equal(new PageBlock.Paragraph("Until then the tune is shown as it is written, and cannot be changed."), blocks[1]);
        var places = Assert.IsType<PageBlock.Section>(blocks[2]);
        Assert.Equal(("Where rasm66k was looked for", true), (places.Heading, places.Technical));
        Assert.Equal([new DetailRow("", "C:\\nowhere\\rasm66k.exe")], places.Rows);
        // The places are for those who look for the program, not for the page itself.
        Assert.DoesNotContain("nowhere", PlainText(blocks));
        Assert.Equal("Not built yet", Row(page, "About this tune", "Built for"));
        Assert.Equal("None", Row(page, "About this tune", "Notes"));
    });

    [Fact]
    public void ABuildThatThrowsIsToldInPlainWordsWithAWayOn() => Isolated(() => {
        var (folder, _, context) = Setup();
        const string Stopped = "The rasm66k program stopped without building it. The reason is under the technical details; your tune was not changed.";
        const string Folder = "Windows did not let Honda ROM Editor write in its folder for builds. The reason is under the technical details; your tune was not changed.";
        const string Other = "Something went wrong while it was built. The reason is under the technical details; your tune was not changed.";
        (Exception Failure, string Body)[] cases = [
            (new BuildToolException("rasm66k.exe ended with code 3"), Stopped),
            (new IOException("The disk is full."), Folder),
            (new UnauthorizedAccessException("Access to C:\\builds is denied."), Folder),
            (new InvalidOperationException("Sequence contains no elements"), Other),
            // A tune that sets an option to something the program does not offer, without the option being found, is told as the tool stopping.
            (new HreFormatException("something else"), Stopped),
        ];
        foreach (var (failure, body) in cases) {
            var session = Started(context with { Build = Failing(failure) }, "b");
            Idle(session);
            Assert.Same(failure, session.BuildFailure);
            var page = Details.Tune(session);
            Assert.Equal(new PageBlock.Notice(Severity.Problem, "The ROM for the Board B could not be built", body), Notices(page.Blocks).First(n => n.Severity == Severity.Problem));
            var report = Assert.Single(page.Blocks.OfType<PageBlock.Actions>());
            Assert.Equal([new PageAction("Report a problem", PageCommand.OpenLink, Details.ReportUrl)], report.Items);
            Assert.Equal("https://github.com/VIRUXE/honda-rom-editor/issues", Details.ReportUrl);
            var technical = Section(page, "What went wrong");
            Assert.True(technical.Technical);
            Assert.Equal([new DetailRow("", failure.Message)], technical.Rows);
            var plain = PlainText(page);
            Assert.DoesNotContain(failure.Message, plain);
            Assert.DoesNotMatch(ProblemWords(), plain);
            AssertPlain(plain, failure.GetType().Name);
        }

        // A choice the program does not offer is named, with where to pick another.
        var wrong = Opened(FakeTuneBuilds.WriteTune(folder, "wrong.hre", Plain + "\n[options]\nDATALOG_PROTOCOL = \"bogus\"\n"), context);
        Idle(wrong);
        Assert.IsType<HreFormatException>(wrong.BuildFailure);
        var told = Notices(Details.Tune(wrong).Blocks).First(n => n.Severity == Severity.Problem);
        Assert.Equal("The tune sets Datalog protocol to \"bogus\", which this program does not offer. Pick one of its choices under Features.", told.Body);
    });

    [Fact]
    public void ABuildWithoutARomIsToldWithWhatTheAssemblerSaid() => Isolated(() => {
        var (folder, _, context) = Setup();
        var diagnostic = new Diagnostic("main.asm", 3, 1, DiagnosticSeverity.Error, "unknown instruction");
        var broken = Started(context with { Build = (_, _, _, _, _) => Task.FromResult(new BuildResult { Diagnostics = [diagnostic] }) }, "a");
        Idle(broken);
        var page = Details.Tune(broken);
        Assert.Equal(new PageBlock.Notice(Severity.Problem, "The program of this tune could not be built",
            "The program that comes with Honda ROM Editor did not build. This is a fault in Honda ROM Editor; please report it with the technical details."), Notices(page.Blocks).First(n => n.Severity == Severity.Problem));
        Assert.Contains(page.Blocks.OfType<PageBlock.Actions>(), a => a.Items.Single() == new PageAction("Report a problem", PageCommand.OpenLink, Details.ReportUrl));
        var said = Section(page, "What the assembler said");
        Assert.True(said.Technical);
        Assert.Equal([new DetailRow("", diagnostic.ToString())], said.Rows);
        Assert.DoesNotContain("unknown instruction", PlainText(page));

        // Values of the tune that point at places the program lacks: it builds, but no ROM comes of it.
        var odd = Opened(FakeTuneBuilds.WriteTune(folder, "odd.hre", Plain + "\nnotes = \"Kept anyway.\"\n\n[[edit]]\nsymbol = \"nosuch\"\noffset = 0\nvalue = 1\n"), context);
        Idle(odd);
        Assert.Null(odd.Shown!.Document);
        var oddPage = Details.Tune(odd);
        Assert.Equal(new PageBlock.Notice(Severity.Problem, "Some changed values of this tune do not fit this program",
            "They point at places the program does not have, so the ROM was not built. Your tune was not changed. You can still save it: these values are kept in the file. A newer version of Honda ROM Editor may know them."), Notices(oddPage.Blocks).First(n => n.Severity == Severity.Problem));
        var reported = Section(oddPage, "Other things the build reported");
        Assert.True(reported.Technical);
        Assert.Contains("nosuch", Assert.Single(reported.Rows).Value);
        // With no ROM on screen there is no Notes page: the notes are said here.
        Assert.Equal(["Kept anyway."], Lines(oddPage, "Notes"));
        Assert.Equal("Kept anyway.", Row(oddPage, "About this tune", "Notes"));
        Assert.Equal("Not built yet", Row(oddPage, "About this tune", "Built for"));
        Assert.DoesNotContain(Sections(oddPage.Blocks), s => s.Heading == "What is in this tune");
    });

    [Fact]
    public void TheAboutSectionAndTheTechnicalDetailsSayWhatTheTuneHolds() => Isolated(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain);
        var session = Opened(path, context, "a");
        Idle(session);
        var page = Details.Tune(session);
        Assert.Equal("mytune.hre", page.Title);
        Assert.Equal("minibase, version 2", Row(page, "About this tune", "Made on"));
        Assert.Equal("Board A", Row(page, "About this tune", "Built for"));
        Assert.Equal("1 of 1 switched on", Row(page, "About this tune", "Features"));
        Assert.Equal("None yet", Row(page, "About this tune", "Changed values"));
        Assert.Equal("None yet. Write some under Notes in the list.", Row(page, "About this tune", "Notes"));
        Assert.NotEmpty(Section(page, "What is in this tune").Rows);

        var technical = Section(page, "Technical details");
        Assert.True(technical.Technical);
        Assert.Equal([
            ("File", path),
            ("Program folder", FakeTuneBuilds.MiniBase.Root),
            ("Program version", "2"),
            ("ECU id", "a"),
            ("ECU number in the program", "0"),
            ("Build folder", session.BuildFolder),
            ("SHA-256", session.Shown!.Document!.Image.Sha256()),
        ], technical.Rows.Select(r => (r.Label, r.Value)));

        session.SetFeature("FEATURE_X", false);
        Idle(session);
        Assert.True(session.Shown!.Document!.Apply("Change", [(FakeTuneBuilds.TblFuel, 0x77)]));
        var changed = Details.Tune(session);
        Assert.Equal("0 of 1 switched on", Row(changed, "About this tune", "Features"));
        Assert.Equal("1 value", Row(changed, "About this tune", "Changed values"));
        Assert.True(session.Shown.Document.Apply("Change", [(FakeTuneBuilds.TblFuel + 1, 0x77)]));
        Assert.Equal("2 values", Row(Details.Tune(session), "About this tune", "Changed values"));

        var unsaved = Details.Tune(Started(context, "c"));
        Assert.Equal("Not saved yet", Row(unsaved, "Technical details", "File"));
        Assert.Equal("None: the program has no build for it", Row(unsaved, "Technical details", "ECU number in the program"));
        Assert.Equal("c", Row(unsaved, "Technical details", "ECU id"));
    });

    [Fact]
    public void TheNotesPageHoldsTheNotesOfTheRomOnScreen() => Isolated(() => {
        var (_, _, context) = Setup();
        var session = Started(context, "a");
        Idle(session);
        var page = Details.TuneNotes(session);
        Assert.Equal(("Notes", "Kept in New tune"), (page.Title, page.Subtitle));
        var notes = Assert.IsType<PageBlock.Notes>(Assert.Single(page.Blocks));
        Assert.Same(session.Shown!.Document, notes.Document);
        Assert.Null(notes.SideFile);
    });

    [Fact]
    public void TheFeaturesPageListsEveryFeatureAndOption() => Isolated(() => {
        var (folder, _, context) = Setup();
        var manifest = FakeTuneBuilds.MiniBase.Manifest;
        var session = Opened(FakeTuneBuilds.WriteTune(folder, "features.hre", Plain), context, "a");
        Idle(session);
        var page = Details.Features(session);
        Assert.Equal(("Features", "What the minibase program does in this tune"), (page.Title, page.Subtitle));
        Assert.Equal(new PageBlock.Paragraph("Each one changes the program that is built into the ROM. Switching one builds the ROM again, and is a change to the tune that you save."), page.Blocks[0]);
        Assert.Equal(new PageBlock.Feature("FEATURE_X", "Feature X", manifest.Features[0].Doc, true, true), Assert.Single(page.Blocks.OfType<PageBlock.Feature>()));
        var option = Assert.Single(page.Blocks.OfType<PageBlock.Choice>());
        Assert.Equal(("DATALOG_PROTOCOL", "Datalog protocol", "stock", true), (option.Key, option.Label, option.Chosen, option.Enabled));
        Assert.Equal(["stock", "second", "third"], option.Choices.Select(c => c.Name));
        Assert.DoesNotContain(page.Blocks, b => b is PageBlock.Paragraph { Value: "They cannot be switched while the ROM cannot be built on this computer." });

        // What the tune sets is what the page shows.
        session.SetFeature("FEATURE_X", false);
        session.SetOption("DATALOG_PROTOCOL", "third");
        var set = Details.Features(session);
        Assert.False(Assert.Single(set.Blocks.OfType<PageBlock.Feature>()).On);
        Assert.Equal("third", Assert.Single(set.Blocks.OfType<PageBlock.Choice>()).Chosen);

        // Without the assembler nothing can be switched, and the page says why.
        var without = Details.Features(Started(context with { Build = null }));
        Assert.Contains(new PageBlock.Paragraph("They cannot be switched while the ROM cannot be built on this computer."), without.Blocks);
        Assert.False(Assert.Single(without.Blocks.OfType<PageBlock.Feature>()).Enabled);
        Assert.False(Assert.Single(without.Blocks.OfType<PageBlock.Choice>()).Enabled);
    });

    [Fact]
    public void AProgramWithNothingToSwitchSaysSo() => Isolated(() => {
        var root = NewFolder();
        var bare = Path.Combine(root, "bare");
        Directory.CreateDirectory(bare);
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "fixtures", "minibase"))) File.Copy(file, Path.Combine(bare, Path.GetFileName(file)));
        var manifest = Path.Combine(bare, "project.toml");
        var text = File.ReadAllText(manifest);
        File.WriteAllText(manifest, text[..text.IndexOf("[[features]]", StringComparison.Ordinal)]);
        var romBase = RomBase.Open(bare);
        var context = new TuneContext([romBase], FakeTuneBuilds.Ecus, Path.Combine(root, "builds"));
        var session = TuneSession.New(romBase, context, new AppSettings { LastEcu = "a" });
        sessions.Add(session);
        var page = Details.Features(session);
        Assert.Contains(new PageBlock.Paragraph("This program has nothing to switch."), page.Blocks);
        Assert.DoesNotContain(page.Blocks, b => b is PageBlock.Feature or PageBlock.Choice);
    });

    [Fact]
    public void AnEcuThatCannotBeBuiltIsToldReadOnly() => Isolated(() => {
        var (_, _, context) = Setup();
        var notice = Details.ReadOnlyNotice(Started(context, "c"));
        Assert.Equal(new PageBlock.Notice(Severity.Info, "Read only while the Board C is picked",
            "This tune cannot be built for the Board C yet, so its tables are shown as built for the Board A and cannot be changed. Pick an ECU it fits to change them."), notice);
    });

    [Fact]
    public void EveryRefusalToOpenATuneIsToldInPlainWordsWithAWayOn() {
        (TuneOpenProblem Problem, string Heading, string Body)[] words = [
            (TuneOpenProblem.NotFound, "odd.hre is no longer there", "It may have been moved, renamed or deleted."),
            (TuneOpenProblem.IsFolder, "odd.hre is a folder, not a file", "Choose the tune file inside it."),
            (TuneOpenProblem.InUse, "Another program is using odd.hre", "Close it there, then try again."),
            (TuneOpenProblem.Denied, "Windows did not let this program read odd.hre", "Check that you are allowed to open it."),
            (TuneOpenProblem.BadName, "That is not a file name Windows accepts", "Choose the file with File > Open."),
            (TuneOpenProblem.Unreadable, "odd.hre could not be read", "Windows gave the reason shown under the technical details."),
            (TuneOpenProblem.NotATune, "odd.hre is not a tune", "A tune is a text file made by Honda ROM Editor, and this one could not be read as one. The file was not changed."),
            (TuneOpenProblem.NewerFormat, "odd.hre was made by a newer version of Honda ROM Editor", "Update the program to open it. The file was not changed."),
            (TuneOpenProblem.Damaged, "odd.hre holds something this version does not understand", "Part of it is not written the way a tune is; the reason is under the technical details. The file was not changed."),
            (TuneOpenProblem.UnknownBase, "This version does not have the program odd.hre is made on", "The tune is made on p99, which this version does not include. Update Honda ROM Editor to open it. The file was not changed."),
            (TuneOpenProblem.NewerBase, "odd.hre was made on a newer version of the P99 program", "This version of Honda ROM Editor has an older one. Update the program to open it. The file was not changed."),
        ];
        Assert.Equal(Enum.GetValues<TuneOpenProblem>(), words.Select(w => w.Problem));
        foreach (var (problem, heading, body) in words) {
            var refused = new TuneOpenResult.Refused(problem, @"C:\tunes\odd.hre", "line 3: expected a table", "Access to the path is denied.", "p99", "P99");
            var blocks = Details.Problem(refused);
            Assert.Equal(new PageBlock.Notice(Severity.Problem, heading, body), blocks[0]);
            var plain = PlainText(blocks);
            Assert.DoesNotContain("0x", plain);
            Assert.DoesNotContain("line 3", plain);
            Assert.DoesNotContain("denied.", plain);
            Assert.DoesNotMatch(ProblemWords(), plain);

            var actions = Assert.Single(blocks.OfType<PageBlock.Actions>()).Items;
            Assert.Equal(new PageAction("Choose another file...", PageCommand.OpenFile, Primary: true), actions[0]);
            Assert.Equal(new PageAction("Dismiss", PageCommand.Dismiss), actions[^1]);
            var technical = Assert.Single(blocks.OfType<PageBlock.Section>());
            Assert.Equal(("About the file that was not opened", true), (technical.Heading, technical.Technical));
            Assert.Equal([("File", @"C:\tunes\odd.hre"), ("Reason", "line 3: expected a table"), ("Windows said", "Access to the path is denied."), ("Program it is made on", "p99")], technical.Rows.Select(r => (r.Label, r.Value)));

            // Where the window already shows a page to open from, no second way to open is offered.
            Assert.Equal([new PageAction("Dismiss", PageCommand.Dismiss)], Assert.Single(Details.Problem(refused, offerOpen: false).OfType<PageBlock.Actions>()).Items);
        }
        var bare = Details.Problem(new TuneOpenResult.Refused(TuneOpenProblem.NotFound, @"C:\tunes\gone.hre"));
        Assert.Equal([new DetailRow("File", @"C:\tunes\gone.hre")], Assert.Single(bare.OfType<PageBlock.Section>()).Rows);
    }

    [Fact]
    public void EveryRefusalToExportIsToldInPlainWordsWithAWayOn() => Isolated(() => {
        var (_, _, context) = Setup();
        var session = Started(context, "c");
        Idle(session);
        var firstPage = Notices(Details.Tune(session).Blocks).Single();
        const string Path = @"C:\roms\out.bin";
        foreach (var problem in Enum.GetValues<ExportProblem>()) {
            var blocks = Details.Problem(new ExportResult.Refused(problem, Path, "The process cannot access the file."), session);
            var notice = Assert.IsType<PageBlock.Notice>(blocks[0]);
            Assert.True(notice.Heading.Length > 0 && notice.Body.Length > 0, problem.ToString());
            var plain = PlainText(blocks);
            Assert.DoesNotContain("0x", plain);
            Assert.DoesNotContain("cannot access", plain);
            Assert.DoesNotMatch(ProblemWords(), plain);
            var actions = Assert.Single(blocks.OfType<PageBlock.Actions>()).Items;
            switch (problem) {
                case ExportProblem.CannotBuild:
                    Assert.Equal(new PageBlock.Notice(Severity.Problem, "Cannot be built for the Board C yet",
                        "The program has no build for this ECU yet, so no ROM is exported for it. What is known to differ on that board is on the first page of the tune."), notice);
                    // The same words as the first page of the tune.
                    Assert.Equal(firstPage.Heading, notice.Heading);
                    Assert.Equal([new PageAction("Dismiss", PageCommand.Dismiss)], actions);
                    Assert.Empty(blocks.OfType<PageBlock.Section>());
                    break;
                case ExportProblem.NotReady:
                    Assert.Equal(new PageBlock.Notice(Severity.Warning, "The ROM of this tune is not ready", "It is still being built, or it could not be built. The first page of the tune says which."), notice);
                    Assert.Equal([new PageAction("Dismiss", PageCommand.Dismiss)], actions);
                    break;
                default:
                    Assert.Equal(Severity.Problem, notice.Severity);
                    Assert.Equal(new PageAction("Export again...", PageCommand.ExportRom, Primary: true), actions[0]);
                    Assert.Equal(new PageAction("Dismiss", PageCommand.Dismiss), actions[^1]);
                    var technical = Assert.Single(blocks.OfType<PageBlock.Section>());
                    Assert.Equal(("About the file that was not written", true), (technical.Heading, technical.Technical));
                    Assert.Equal([("File", Path), ("Windows said", "The process cannot access the file.")], technical.Rows.Select(r => (r.Label, r.Value)));
                    break;
            }
        }
        Assert.Equal("Another program is using out.bin", ((PageBlock.Notice)Details.Problem(new ExportResult.Refused(ExportProblem.InUse, Path), session)[0]).Heading);
        Assert.Equal("Close it there and export again, or choose another name.", ((PageBlock.Notice)Details.Problem(new ExportResult.Refused(ExportProblem.InUse, Path), session)[0]).Body);
        Assert.Equal("Windows did not let this program write out.bin", ((PageBlock.Notice)Details.Problem(new ExportResult.Refused(ExportProblem.Denied, Path), session)[0]).Heading);
        Assert.Equal("That is not a file name Windows accepts", ((PageBlock.Notice)Details.Problem(new ExportResult.Refused(ExportProblem.BadName, Path), session)[0]).Heading);
        Assert.Equal("out.bin could not be written", ((PageBlock.Notice)Details.Problem(new ExportResult.Refused(ExportProblem.Unwritable, Path), session)[0]).Heading);
        Assert.Equal("The file may be read-only, or in a folder you cannot change. Export under another name or in another folder.", ((PageBlock.Notice)Details.Problem(new ExportResult.Refused(ExportProblem.Denied, Path), session)[0]).Body);
        Assert.Equal("Choose another name.", ((PageBlock.Notice)Details.Problem(new ExportResult.Refused(ExportProblem.BadName, Path), session)[0]).Body);
        Assert.Equal("Windows gave the reason shown under the technical details. Try another name or another folder.", ((PageBlock.Notice)Details.Problem(new ExportResult.Refused(ExportProblem.Unwritable, Path), session)[0]).Body);
    });

    [Fact]
    public void TheWindowsWordsAreKeptOnTunePages() => Isolated(() => {
        var (folder, _, context) = Setup();
        var pages = new List<(string What, string Text)>();
        void Add(string what, DetailPage page) => pages.Add((what, PlainText(page)));

        string[] ecus = ["a", "b", "c"];
        foreach (var ecu in ecus) {
            var session = Started(context, ecu);
            Idle(session);
            Add($"the first page on {ecu}", Details.Tune(session));
            Add($"the features on {ecu}", Details.Features(session));
            Add($"the notes on {ecu}", Details.TuneNotes(session));
            pages.Add(($"the read only notice on {ecu}", PlainText([Details.ReadOnlyNotice(session)])));
            foreach (var problem in Enum.GetValues<ExportProblem>()) pages.Add(($"{problem} on {ecu}", PlainText(Details.Problem(new ExportResult.Refused(problem, @"C:\roms\out.bin", "x"), session))));
        }
        var first = Started(context, null);
        Idle(first);
        Add("the first page the very first time", Details.Tune(first));
        var older = Opened(FakeTuneBuilds.WriteTune(folder, "older.hre", "hre = 1\nbase = \"minibase\"\nbase_version = 1\n"), context);
        Idle(older);
        Add("a tune of an older program", Details.Tune(older));
        var lacking = Opened(FakeTuneBuilds.WriteTune(folder, "lacking.hre", Plain + "\n[features]\nOLD = true\n"), context);
        Idle(lacking);
        Add("a tune with settings the program lacks", Details.Tune(lacking));
        Add("the features with settings the program lacks", Details.Features(lacking));
        var odd = Opened(FakeTuneBuilds.WriteTune(folder, "odd.hre", Plain + "\n[[edit]]\nsymbol = \"nosuch\"\noffset = 0\nvalue = 1\n"), context);
        Idle(odd);
        Add("a tune whose values do not fit", Details.Tune(odd));
        var none = Started(context with { Build = null });
        Idle(none);
        Add("the first page without the assembler", Details.Tune(none));
        Add("the features without the assembler", Details.Features(none));
        foreach (var failure in new Exception[] { new BuildToolException("x"), new IOException("x"), new InvalidOperationException("x") }) {
            var failing = Started(context with { Build = Failing(failure) });
            Idle(failing);
            Add($"a build that threw {failure.GetType().Name}", Details.Tune(failing));
        }
        var noProgram = Started(context with { Build = (_, _, _, _, _) => Task.FromResult(new BuildResult()) });
        Idle(noProgram);
        Add("a build with no program", Details.Tune(noProgram));
        foreach (var problem in Enum.GetValues<TuneOpenProblem>()) {
            pages.Add(($"{problem} on opening", PlainText(Details.Problem(new TuneOpenResult.Refused(problem, @"C:\tunes\odd.hre", "x", "x", "p99", "P99")))));
        }
        pages.Add(("the start page", PlainText(Details.Start([DefinitionPackTests.Mini()], [], [], context with { Errors = [new ProjectException(ProjectErrorKind.Format, "bad.toml", "missing")] }))));

        foreach (var (what, text) in pages) {
            AssertPlain(text, what);
            Assert.True(!ProblemWords().IsMatch(text), $"{what} says error, invalid, failed or exception");
        }
        Assert.Contains(pages, p => p.What.StartsWith("a build that threw", StringComparison.Ordinal) && p.Text.Length > 0);
    });

    [Fact]
    public void TheStartPageOffersANewTuneOnlyWhenThereIsAProgram() => Isolated(() => {
        var (_, _, context) = Setup();
        DefinitionPack[] packs = [DefinitionPackTests.Mini()];
        var open = new PageAction("Open a file...", PageCommand.OpenFile, Primary: true);

        Assert.Equal([open], Assert.IsType<PageBlock.Actions>(Details.Start(packs, [], []).Blocks[0]).Items);
        Assert.Equal([open], Assert.IsType<PageBlock.Actions>(Details.Start(packs, [], [], TuneContext.None).Blocks[0]).Items);
        var offered = Details.Start(packs, [], [], context);
        Assert.Equal([open, new PageAction("Start a new tune", PageCommand.NewTune)], Assert.IsType<PageBlock.Actions>(offered.Blocks[0]).Items);

        var hint = "A tune is a .hre file that keeps your changes apart from the ECU. Honda ROM Editor builds its ROM for the ECU you pick.";
        Assert.Contains(new DetailRow("", hint), Section(offered, "New here?").Rows);
        Assert.Contains(new DetailRow("", hint), Section(Details.Start(packs, [], []), "New here?").Rows);
        Assert.Equal("It opens ROM files and tunes, lets you change their tables and settings, saves ROM files with the checksum corrected, and builds the ROM of a tune for the ECU you pick. It cannot log the engine or work with an emulator yet.", Details.EarlyVersion);

        // Nothing that could not be loaded: nothing said about it.
        Assert.DoesNotContain(Notices(offered.Blocks), n => n.Severity == Severity.Warning);
        var one = new ProjectException(ProjectErrorKind.Format, "bad.toml", "missing `id`");
        var two = new ProjectException(ProjectErrorKind.Format, "worse.toml", "missing `name`");
        var failing = Details.Start(packs, [], [], context with { Errors = [one] });
        Assert.Equal(new PageBlock.Notice(Severity.Warning, "1 tune program or ECU file could not be loaded", "Tunes made on it, or that ECU, cannot be used. Everything else works as usual."), Assert.Single(Notices(failing.Blocks), n => n.Severity == Severity.Warning));
        Assert.Equal([new DetailRow("", one.Message)], Section(failing, "Files that could not be loaded").Rows);
        Assert.True(Section(failing, "Files that could not be loaded").Technical);
        var many = Details.Start(packs, [], [], context with { Errors = [one, two] });
        Assert.Equal("2 tune programs or ECU files could not be loaded", Assert.Single(Notices(many.Blocks), n => n.Severity == Severity.Warning).Heading);
    });

    private static DetailPage PageOf(params PageBlock[] blocks) => new("Features", "What the program does in this tune", blocks);

    private static PageBlock.Feature FeatureX(bool on = true, bool enabled = true) => new("FEATURE_X", "Feature X", "A routine that does a thing.", on, enabled);

    private static PageBlock.Choice Protocol(string chosen = "stock", bool enabled = true) =>
        new("DATALOG_PROTOCOL", "Datalog protocol", "Which serial routine is used.", FakeTuneBuilds.MiniBase.Manifest.Options[0].Choices, chosen, enabled);

    /// <summary>A window that is shown, so that the controls of the page can take the focus and be clicked.</summary>
    private static (Form Form, PageView View) Shown() {
        var form = new Form { ClientSize = new Size(800, 700), ShowInTaskbar = false };
        var view = new PageView { Dock = DockStyle.Fill };
        form.Controls.Add(view);
        form.Show();
        return (form, view);
    }

    private static ThemedRadioButton[] Radios(PageView view) =>
        [.. view.Controls.OfType<Panel>().Single(p => p.AccessibleRole == AccessibleRole.Grouping).Controls.OfType<ThemedRadioButton>()];

    /// <summary>Lets the window handle what was posted to it, such as the events a page raises once a control is done.</summary>
    private static void Pump() {
        for (var i = 0; i < 3; i++) Application.DoEvents();
    }

    [Fact]
    public void AFeatureIsACheckBoxThatSaysWhatItDoes() => AppShellTests.OnUiThread(() => {
        var (form, view) = Shown();
        using var _ = form;
        var raised = new List<(string, bool)>();
        view.FeatureSwitched += (key, on) => raised.Add((key, on));
        view.Page = PageOf(FeatureX());

        var box = Assert.Single(view.Controls.OfType<ThemedCheckBox>());
        Assert.Equal(("Feature X", "Feature X", "A routine that does a thing.", true, true), (box.Text, box.AccessibleName, box.AccessibleDescription, box.Checked, box.Enabled));
        // What it does stands under it, dimmed.
        var doc = Assert.Single(view.Controls.OfType<Label>(), l => l.Text == "A routine that does a thing.");
        Assert.Equal(DarkTheme.TextDim, doc.ForeColor);
        Assert.True(doc.Top >= box.Bottom);
        Assert.True(box.Left >= 0 && box.Right <= view.ClientSize.Width);
        // Nothing was switched by building the page, nor by showing it again.
        view.Revise(PageOf(FeatureX(on: false)));
        Assert.Empty(raised);

        var again = Assert.Single(view.Controls.OfType<ThemedCheckBox>());
        Assert.False(again.Checked);
        // What a screen reader does to a check box; a click and the space bar come to the same.
        again.AccessibilityObject.DoDefaultAction();
        Pump();
        Assert.Equal([("FEATURE_X", true)], raised);
        again.AccessibilityObject.DoDefaultAction();
        Pump();
        Assert.Equal([("FEATURE_X", true), ("FEATURE_X", false)], raised);

        // The space bar does what a click does: it is a standard check box, in the tab order.
        Assert.True(again.TabStop);
    });

    [Fact]
    public void AnOptionIsAGroupOfChoices() => AppShellTests.OnUiThread(() => {
        var (form, view) = Shown();
        using var _ = form;
        var raised = new List<(string, string)>();
        view.OptionChosen += (key, choice) => raised.Add((key, choice));
        view.Page = PageOf(Protocol());

        var group = Assert.Single(view.Controls.OfType<Panel>(), p => p.AccessibleRole == AccessibleRole.Grouping);
        Assert.Equal("Datalog protocol", group.AccessibleName);
        var choices = group.Controls.OfType<ThemedRadioButton>().ToArray();
        Assert.Equal(["Factory", "Second routine", "Third routine"], choices.Select(c => c.Text));
        Assert.Equal(["The routine the ROM came with.", "", ""], choices.Select(c => c.AccessibleDescription ?? ""));
        // A screen reader reads what the option does when it reaches the group.
        Assert.Equal("Which serial routine is used.", group.AccessibleDescription);
        Assert.Equal([true, false, false], choices.Select(c => c.Checked));
        Assert.All(choices, c => Assert.True(c.Enabled));
        // The name of the option is a heading above the group, and what it does stands under it.
        var heading = Assert.Single(view.Controls.OfType<Label>(), l => l.Text == "Datalog protocol");
        var doc = Assert.Single(view.Controls.OfType<Label>(), l => l.Text == "Which serial routine is used.");
        Assert.True(heading.Bottom <= group.Top && group.Bottom <= doc.Top);
        Assert.Equal(DarkTheme.TextDim, doc.ForeColor);
        Assert.Empty(raised);

        choices[1].PerformClick();
        Pump();
        Assert.Equal([("DATALOG_PROTOCOL", "second")], raised);
        Assert.Equal([false, true, false], choices.Select(c => c.Checked));
        // Taking the one that is already chosen is not a choice.
        choices[1].PerformClick();
        Pump();
        Assert.Single(raised);
        choices[2].PerformClick();
        Pump();
        Assert.Equal(("DATALOG_PROTOCOL", "third"), raised[^1]);

        // Shown again with the choice made, nothing is raised and the page says which is chosen.
        view.Revise(PageOf(Protocol("third")));
        Assert.Equal(2, raised.Count);
        Assert.Equal(["Third routine"], view.Controls.OfType<Panel>().Single(p => p.AccessibleRole == AccessibleRole.Grouping).Controls.OfType<ThemedRadioButton>().Where(c => c.Checked).Select(c => c.Text));
    });

    [Fact]
    public void SwitchesThatCannotBeUsedAreShownDisabled() => AppShellTests.OnUiThread(() => {
        var (form, view) = Shown();
        using var _ = form;
        var raised = 0;
        view.FeatureSwitched += (_, _) => raised++;
        view.OptionChosen += (_, _) => raised++;
        view.Page = PageOf(FeatureX(enabled: false), Protocol(enabled: false));

        Assert.False(Assert.Single(view.Controls.OfType<ThemedCheckBox>()).Enabled);
        var radios = view.Controls.OfType<Panel>().Single(p => p.AccessibleRole == AccessibleRole.Grouping).Controls.OfType<ThemedRadioButton>().ToArray();
        Assert.Equal(3, radios.Length);
        Assert.All(radios, r => Assert.False(r.Enabled));
        Assert.False(view.FocusNamed("Feature X"));
        Assert.False(view.FocusNamed("Datalog protocol"));
        Assert.Equal(0, raised);
    });

    [Fact]
    public void NotesKeptInATuneOfferNoSeparateFile() => AppShellTests.OnUiThread(() => {
        var (form, view) = Shown();
        using var _ = form;
        var document = new RomDocument(new RomImage(new byte[0x8000]), "Kept in the tune.");
        view.Page = new DetailPage("Notes", "Kept in mytune.hre", [new PageBlock.Notes(document, null, false)]);
        Assert.NotNull(view.Notes);
        Assert.Null(view.NotesPlace);
        Assert.Empty(view.Controls.OfType<CheckBox>());
        Assert.DoesNotContain(view.Controls.OfType<Label>(), l => l.Text.Contains("separate file", StringComparison.OrdinalIgnoreCase) || l.Text.Contains("beside the ROM", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(view.Controls.OfType<Label>(), l => l.Text == Details.NotesHelp);

        // A ROM's notes keep the choice, as before.
        view.Page = new DetailPage("Notes", "Kept with mini.bin", [new PageBlock.Notes(new RomDocument(new RomImage(new byte[0x8000]), ""), @"C:\roms\mini.bin.notes.txt", false)]);
        Assert.NotNull(view.NotesPlace);
        Assert.Contains(view.Controls.OfType<Label>(), l => l.Text.Contains("mini.bin.notes.txt", StringComparison.Ordinal));
    });

    [Fact]
    public void TheFocusCanBePutBackOnAControlByItsName() => AppShellTests.OnUiThread(() => {
        var (form, view) = Shown();
        using var _ = form;
        view.Page = PageOf(FeatureX(), Protocol("second"));

        Assert.True(view.FocusNamed("Feature X"));
        Assert.Same(view.Controls.OfType<ThemedCheckBox>().Single(), form.ActiveControl);

        // The name of a group of choices puts the focus on the choice that is made.
        Assert.True(view.FocusNamed("Datalog protocol"));
        Assert.Equal("Second routine", Assert.IsType<ThemedRadioButton>(form.ActiveControl).Text);
        // So does the name of the choice itself.
        Assert.True(view.FocusNamed("Third routine"));
        Assert.Equal("Third routine", Assert.IsType<ThemedRadioButton>(form.ActiveControl).Text);

        // After the page is made anew, as it is when a switch builds the ROM again, the focus is put back.
        view.Revise(PageOf(FeatureX(on: false), Protocol("second")));
        Assert.True(view.FocusNamed("Feature X"));
        Assert.Same(view.Controls.OfType<ThemedCheckBox>().Single(), form.ActiveControl);
        Assert.False(view.FocusNamed("Nothing of that name"));
    });

    [Fact]
    public void PuttingTheFocusOnAChoiceThatIsNotChosenChangesNothing() => AppShellTests.OnUiThread(() => {
        var (form, view) = Shown();
        using var _ = form;
        var raised = new List<string>();
        view.FeatureSwitched += (key, on) => raised.Add($"{key} {on}");
        view.OptionChosen += (key, choice) => raised.Add($"{key} {choice}");
        view.Page = PageOf(FeatureX(), Protocol("second"));
        var radios = view.Controls.OfType<Panel>().Single(p => p.AccessibleRole == AccessibleRole.Grouping).Controls.OfType<ThemedRadioButton>().ToArray();

        // The choice itself, by its name: the focus is on it, and it is not taken.
        Assert.True(view.FocusNamed("Third routine"));
        Pump();
        Assert.Same(radios[2], form.ActiveControl);
        Assert.Equal([false, true, false], radios.Select(r => r.Checked));
        Assert.Empty(raised);

        // The feature, by its name, and the group again: nothing is switched or picked.
        Assert.True(view.FocusNamed("Feature X"));
        Assert.True(view.FocusNamed("Datalog protocol"));
        Pump();
        Assert.Equal([false, true, false], radios.Select(r => r.Checked));
        Assert.True(view.Controls.OfType<ThemedCheckBox>().Single().Checked);
        Assert.Empty(raised);
    });

    [Fact]
    public void PuttingTheFocusOnAGroupWithNothingChosenChecksNothing() => AppShellTests.OnUiThread(() => {
        var (form, view) = Shown();
        using var _ = form;
        var raised = new List<string>();
        view.OptionChosen += (key, choice) => raised.Add($"{key} {choice}");
        // A tune can set an option to something the program does not offer: no choice is then the chosen one.
        view.Page = PageOf(Protocol("bogus"));
        var radios = view.Controls.OfType<Panel>().Single(p => p.AccessibleRole == AccessibleRole.Grouping).Controls.OfType<ThemedRadioButton>().ToArray();
        Assert.All(radios, r => Assert.False(r.Checked));

        Assert.True(view.FocusNamed("Datalog protocol"));
        Pump();
        Assert.Same(radios[0], form.ActiveControl);
        Assert.All(radios, r => Assert.False(r.Checked));
        Assert.Empty(raised);
    });

    [Fact]
    public void AControlThatWasFocusedByNameStillChangesWhenTheUserPressesIt() => AppShellTests.OnUiThread(() => {
        var (form, view) = Shown();
        using var _ = form;
        var raised = new List<string>();
        view.FeatureSwitched += (key, on) => raised.Add($"{key} {on}");
        view.OptionChosen += (key, choice) => raised.Add($"{key} {choice}");
        view.Page = PageOf(FeatureX(), Protocol("second"));
        var radios = view.Controls.OfType<Panel>().Single(p => p.AccessibleRole == AccessibleRole.Grouping).Controls.OfType<ThemedRadioButton>().ToArray();

        Assert.True(view.FocusNamed("Third routine"));
        Pump();
        Assert.Empty(raised);
        radios[2].PerformClick();
        Pump();
        Assert.Equal(["DATALOG_PROTOCOL third"], raised);
        Assert.Equal([false, false, true], radios.Select(r => r.Checked));

        Assert.True(view.FocusNamed("Feature X"));
        view.Controls.OfType<ThemedCheckBox>().Single().AccessibilityObject.DoDefaultAction();
        Pump();
        Assert.Equal(["DATALOG_PROTOCOL third", "FEATURE_X False"], raised);
    });

    [Fact]
    public void ASwitchIsRaisedOnceTheControlIsDoneSoThatRevisingThePageCannotDisposeIt() => AppShellTests.OnUiThread(() => {
        var (form, view) = Shown();
        using var _ = form;
        var seen = new List<(string What, bool Disposed)>();
        view.FeatureSwitched += (key, _) => {
            seen.Add((key, view.Controls.OfType<ThemedCheckBox>().Single().IsDisposed));
            // What a window does with it: the page is made anew, and the box that raised this goes.
            view.Revise(PageOf(FeatureX(on: false)));
        };
        view.OptionChosen += (key, choice) => {
            seen.Add((choice, false));
            view.Revise(PageOf(FeatureX(), Protocol(choice)));
        };
        view.Page = PageOf(FeatureX(), Protocol());
        var box = view.Controls.OfType<ThemedCheckBox>().Single();
        var radio = Radios(view).Single(r => r.Text == "Second routine");

        box.AccessibilityObject.DoDefaultAction();
        // Nothing is raised while the control is still handling its own change.
        Assert.Empty(seen);
        Assert.False(box.IsDisposed);
        Pump();
        Assert.Equal([("FEATURE_X", false)], seen);
        Assert.True(box.IsDisposed);

        radio.PerformClick();
        Assert.Single(seen);
        Pump();
        Assert.Equal(("second", false), seen[^1]);
    });

    [Fact]
    public void APageThatIsNotOnScreenRaisesAtOnce() => AppShellTests.OnUiThread(() => {
        using var view = new PageView();
        var raised = new List<string>();
        view.FeatureSwitched += (key, on) => raised.Add($"{key} {on}");
        view.OptionChosen += (key, choice) => raised.Add($"{key} {choice}");
        view.Page = PageOf(FeatureX(), Protocol());
        Assert.False(view.IsHandleCreated);

        view.Controls.OfType<ThemedCheckBox>().Single().Checked = false;
        Radios(view).Single(r => r.Text == "Third routine").Checked = true;
        Assert.Equal(["FEATURE_X False", "DATALOG_PROTOCOL third"], raised);
    });

    [Fact]
    public void EveryChangedValueThatDoesNotFitIsListedWithWhatCanBeDone() => Isolated(() => {
        var (folder, _, context) = Setup();
        var odd = Opened(FakeTuneBuilds.WriteTune(folder, "odd.hre", Plain
            + "\n[[edit]]\nsymbol = \"nosuch\"\noffset = 0\nvalue = 1\n"
            + "\n[[edit]]\nsymbol = \"tbl_fuel\"\noffset = 2\nvalue = 9\n"
            + "\n[[edit]]\nsymbol = \"rev_limit\"\noffset = 40000\nvalue = 7\n"
            + "\n[[edit]]\nsymbol = \"tbl_fuel_rpm\"\noffset = 50000\nvalue = 3\n"
            + "\n[[edit]]\nsymbol = \"nosuch\"\noffset = 1\nvalue = 2\n"), context);
        Idle(odd);
        Assert.Null(odd.Shown!.Document);
        var page = Details.Tune(odd);
        var notice = Notices(page.Blocks).First(n => n.Severity == Severity.Problem);
        Assert.Equal("Some changed values of this tune do not fit this program", notice.Heading);
        // A way on: the tune can still be saved, the values stay in it, and a newer version may know them.
        Assert.Contains("You can still save it", notice.Body);
        Assert.Contains("kept in the file", notice.Body);
        Assert.Contains("A newer version of Honda ROM Editor may know them", notice.Body);
        // Those that do not fit, and only those, in plain words: by the table or setting the user knows, without the names the program's source gives them.
        Assert.Equal([
            "2 changed values are for a table or setting this program does not have.",
            "Rev Limiter: a changed value lies past the end of the ROM.",
            "Fuel Map (Low Cam), the steps of its rows: a changed value lies past the end of the ROM.",
        ], Lines(page, "Changed values that do not fit"));
        foreach (var symbol in (string[])["nosuch", "rev_limit", "tbl_fuel"]) Assert.DoesNotContain(symbol, PlainText(page));
        Assert.False(Section(page, "Changed values that do not fit").Technical);
        // What the library said of each stays in the technical section.
        var reported = Section(page, "Other things the build reported");
        Assert.True(reported.Technical);
        Assert.Equal(4, reported.Rows.Count);
        Assert.Contains("nosuch", reported.Rows[0].Value);
        Assert.Contains("rev_limit", reported.Rows[2].Value);
        Assert.Contains("tbl_fuel_rpm", reported.Rows[3].Value);
        AssertPlain(PlainText(page), "a tune with two values that do not fit");
        Assert.True(!ProblemWords().IsMatch(PlainText(page)), "the page says error, invalid, failed or exception");
        // The same notice opens the Features page.
        Assert.Equal(notice, Assert.IsType<PageBlock.Notice>(Details.Features(odd).Blocks[0]));
    });

    [Fact]
    public void ChangedStepsSharedByTablesNameEveryTableThatSharesThem() {
        var definitions = RomBase.Open(Workspace.P28Base).Definitions;
        static OverlayMisfit PastTheEnd(string symbol) => new(new OverlayEdit(symbol, 60000, 1), OverlayErrorKind.OutOfRom);
        Assert.Equal([
            "The steps of the columns of Fuel Map (Low Cam), Fuel Map (High Cam), Ignition Map (Low Cam) and Ignition Map (High Cam), which share them: a changed value lies past the end of the ROM.",
            "The steps of the rows of Fuel Map (Low Cam) and Ignition Map (Low Cam), which share them: a changed value lies past the end of the ROM.",
            "Fuel Map (Low Cam), the multipliers of its columns: a changed value lies past the end of the ROM.",
        ], Details.MisfitLines(definitions, [PastTheEnd("load_steps"), PastTheEnd("rpm_steps_low_cam"), PastTheEnd("fuel_low_cam_multipliers")]));

        // Many tables sharing one set of steps: a few are named, and the others counted.
        var many = definitions with {
            Params = [.. Enumerable.Range(1, 6).Select(i => definitions.Params[0] with { Name = $"Map {i}" })],
        };
        Assert.Equal(
            ["The steps of the columns of Map 1, Map 2, Map 3 and 3 more tables, which share them: a changed value lies past the end of the ROM."],
            Details.MisfitLines(many, [PastTheEnd("load_steps")]));
    }

    [Fact]
    public void ABuildThatFailsIsToldAboveTheFeaturesPageToo()=> Isolated(() => {
        var (_, _, context) = Setup();
        var failing = Started(context with { Build = Failing(new BuildToolException("rasm66k.exe ended with code 3")) }, "b");
        Idle(failing);
        var features = Details.Features(failing);
        Assert.Contains(Sections(features.Blocks), s => s is { Heading: "What went wrong", Technical: true });
        Assert.Equal("The ROM for the Board B could not be built", Assert.IsType<PageBlock.Notice>(features.Blocks[0]).Heading);
        Assert.Equal(Notices(Details.Tune(failing).Blocks).First(n => n.Severity == Severity.Problem), features.Blocks[0]);
        Assert.Contains(new PageAction("Report a problem", PageCommand.OpenLink, Details.ReportUrl), features.Blocks.OfType<PageBlock.Actions>().SelectMany(a => a.Items));
        AssertPlain(PlainText(features), "the features after a build that failed");

        // A build that gave a ROM has nothing to tell there.
        var fine = Started(context, "b");
        Idle(fine);
        Assert.Empty(Details.BuildProblem(fine));
        Assert.IsType<PageBlock.Paragraph>(Details.Features(fine).Blocks[0]);
    });

    [Fact]
    public void AnUntestedEcuIsSaidSoOnExportAndInWhatIsAnnounced() => Isolated(() => {
        var (folder, _, context) = Setup();
        const string Suffix = "Not run on a real engine computer yet.";
        var onA = Started(context, "a");
        Idle(onA);
        var written = new ExportResult.Written(Path.Combine(folder, "tune-a.bin"), "a");
        Assert.Equal(new PageBlock.Notice(Severity.Good, "ROM exported", $"Written to {written.Path}. It is built for the Board A. {Suffix}"), Details.Exported(written, onA)[0]);
        Assert.Equal($"Exported tune-a.bin for the Board A. {Suffix}", Details.ExportedTold(written, onA));
        Assert.Equal("Export the ROM for the Board A (not run on a real engine computer yet)", Details.ExportTitle(FakeTuneBuilds.EcuA));
        Assert.Equal($"Built for the Board A. Fits. {Suffix}", Details.ShownTold(onA));
        Assert.Equal($"Building the ROM for the Board A. {Suffix}", Details.BuildingTold(onA));
        Assert.Equal($"Board A picked. {Suffix} The ROM cannot be built on this computer.", Details.PickedUnbuiltTold(Started(context with { Build = null }, "a")));

        // Board C cannot be built and is shown as built for Board A: neither has been run on a real engine computer.
        var onC = Started(context, "c");
        Idle(onC);
        Assert.Equal($"Cannot be built for the Board C yet. {Suffix} Shown as built for the Board A. {Suffix}", Details.ShownTold(onC));

        // Board B was: nothing more is said.
        var onB = Started(context, "b");
        Idle(onB);
        var tested = new ExportResult.Written(Path.Combine(folder, "tune-b.bin"), "b");
        Assert.Equal($"Written to {tested.Path}. It is built for the Board B.", ((PageBlock.Notice)Details.Exported(tested, onB)[0]).Body);
        Assert.Equal("Exported tune-b.bin for the Board B.", Details.ExportedTold(tested, onB));
        Assert.Equal("Export the ROM for the Board B", Details.ExportTitle(FakeTuneBuilds.EcuB));
        Assert.Equal("Built for the Board B. Fits, with open points.", Details.ShownTold(onB));
        Assert.Equal("Building the ROM for the Board B.", Details.BuildingTold(onB));
        Assert.Equal($"Board A picked. {Suffix}", Details.WithUntested("Board A picked", FakeTuneBuilds.EcuA));
        Assert.Equal("Board B picked.", Details.WithUntested("Board B picked", FakeTuneBuilds.EcuB));
    });
}
