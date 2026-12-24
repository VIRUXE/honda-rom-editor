using System.Text.RegularExpressions;
using HRE.App;
using HRE.Build;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>
/// The pages of making a tune from a ROM, built without a window: the offer on the first page of a
/// ROM, the report, and every reason something is not carried over, in the words of the window.
/// </summary>
public sealed partial class ImportDetailsTests : IDisposable {
    private static readonly DefinitionPack[] Packs = [FakeTuneBuilds.MiniRomPack, FakeTuneBuilds.OtherRomPack, DefinitionPackTests.Mini()];

    /// <summary>Words that belong to the library and not to the window.</summary>
    [GeneratedRegex(@"(?i)\b(overlay|manifest|define|symbol|base program|assembl|pack|axis|axes|breakpoint|import)|\bbase\b|0x")]
    private static partial Regex BannedWords();

    [GeneratedRegex(@"(?i)error|invalid|failed|exception")]
    private static partial Regex ProblemWords();

    private readonly List<string> made = [];

    private string NewFolder() {
        var root = Directory.CreateTempSubdirectory("hre_importdetails_");
        made.Add(root.FullName);
        return root.FullName;
    }

    public void Dispose() {
        foreach (var folder in made) TempFolders.Delete(folder);
    }

    private static RomSession Session(RomImage image, string notes = "", IEnumerable<DefinitionPack>? packs = null) =>
        RomSession.Recognise(@"C:\roms\mine.bin", image, packs ?? Packs, notes)!;

    private (TuneContext Context, ImportTarget Target) Program() {
        var context = FakeTuneBuilds.ImportContext(NewFolder());
        return (context, RomImports.BuildProgramAsync(context.Bases[0], context, CancellationToken.None).GetAwaiter().GetResult());
    }

    private DetailPage Page(RomImage image, string notes = "") {
        var (context, target) = Program();
        return Details.Import(RomImports.Report(Session(image, notes), target, Packs), context.Ecus);
    }

    private static List<PageBlock.Notice> Notices(DetailPage page) => [.. page.Blocks.OfType<PageBlock.Notice>()];

    private static PageBlock.Section Section(DetailPage page, string heading) => Assert.Single(page.Blocks.OfType<PageBlock.Section>(), s => s.Heading == heading);

    private static List<string> Headings(DetailPage page) => [.. page.Blocks.OfType<PageBlock.Section>().Select(s => s.Heading)];

    private static List<PageAction> Buttons(IEnumerable<PageBlock> blocks) => [.. blocks.OfType<PageBlock.Actions>().SelectMany(a => a.Items)];

    /// <summary>Every sentence of the blocks that is not in a technical section.</summary>
    private static IEnumerable<string> Words(IEnumerable<PageBlock> blocks) => blocks.SelectMany(block => block switch {
        PageBlock.Notice n => [n.Heading, n.Body],
        PageBlock.Paragraph p => [p.Value],
        PageBlock.Section { Technical: false } s => [s.Heading, .. s.Rows.SelectMany(r => new[] { r.Label, r.Value })],
        PageBlock.Actions a => a.Items.Select(i => i.Label),
        _ => Array.Empty<string>(),
    });

    /// <summary>Each block as a line of text, technical sections included: two pages hold the same when these are equal.</summary>
    private static List<string> Flat(IEnumerable<PageBlock> blocks) => [.. blocks.Select(block => block switch {
        PageBlock.Notice n => $"notice|{n.Severity}|{n.Heading}|{n.Body}",
        PageBlock.Paragraph p => $"paragraph|{p.Value}",
        PageBlock.Section s => $"section|{s.Technical}|{s.Heading}|{string.Join("|", s.Rows.Select(r => $"{r.Label}={r.Value}"))}",
        PageBlock.Actions a => $"actions|{a.Heading}|{string.Join("|", a.Items.Select(i => $"{i.Label},{i.Command},{i.Argument},{i.Primary}"))}",
        _ => block.ToString()!,
    })];

    private static void AssertWindowWords(IEnumerable<string> words) => Assert.All(words, text => {
        Assert.DoesNotMatch(BannedWords(), text);
        Assert.DoesNotMatch(ProblemWords(), text);
    });

    [Fact]
    public void TheOfferIsAButtonOnTheFirstPageOfTheRom() {
        var context = FakeTuneBuilds.ImportContext(NewFolder());
        var session = Session(FakeTuneBuilds.ProgramRom());
        var page = Details.RomWithOffer(session, context);
        var plain = Details.Rom(session);
        Assert.Equal((plain.Title, plain.Subtitle), (page.Title, page.Subtitle));

        var offer = Details.ImportOffer(session, context);
        var section = Assert.IsType<PageBlock.Section>(offer[0]);
        Assert.Equal("A tune from this ROM", section.Heading);
        Assert.Contains("this file is not changed", Assert.Single(section.Rows).Value);
        Assert.Equal([new PageAction("Make a tune from this ROM", PageCommand.MakeTune)], Buttons(offer));
        AssertWindowWords(Words(offer));

        // The offer stands after what the page says of the file and before its technical details; nothing else moved.
        var at = page.Blocks.ToList().FindIndex(b => b is PageBlock.Section { Heading: "A tune from this ROM" });
        Assert.Equal(plain.Blocks.ToList().FindIndex(b => b is PageBlock.Section { Technical: true }), at);
        Assert.Equal(Flat(offer), Flat(page.Blocks.Skip(at).Take(offer.Count)));
        Assert.Equal(Flat(plain.Blocks), Flat([.. page.Blocks.Take(at), .. page.Blocks.Skip(at + offer.Count)]));
    }

    [Fact]
    public void TheOfferSaysWhyNotInsteadOfOfferingTheButton() {
        var context = FakeTuneBuilds.ImportContext(NewFolder());
        var rom = FakeTuneBuilds.ProgramRom();
        var twin = FakeTuneBuilds.MiniRomPack with { Id = "twin", Name = "Twin" };
        (RomSession Session, TuneContext Context, string Says)[] cases = [
            (Session(DefinitionPackTests.MiniRom()), context, "Not available yet for this kind of ROM: Honda ROM Editor does not know yet how the tables of Mini test ROM carry over to the program that tunes are made on."),
            (Session(rom, packs: [FakeTuneBuilds.MiniRomPack, twin]), context, "Not available: this file fits more than one kind of ROM equally well, and which one it is would be a guess."),
            (Session(rom), context with { Build = null }, "Not available: Honda ROM Editor did not find the program rasm66k, which it needs to build the ROM of a tune."),
        ];
        foreach (var (session, tunes, says) in cases) {
            var offer = Details.ImportOffer(session, tunes);
            var section = Assert.IsType<PageBlock.Section>(Assert.Single(offer));
            Assert.Equal("A tune from this ROM", section.Heading);
            Assert.Equal([new DetailRow("", says)], section.Rows);
            AssertWindowWords(Words(offer));
            // The File menu says the same, without the full stop.
            Assert.Equal(says.TrimEnd('.'), Details.ImportBarWords(RomImports.Bar(session, tunes)!.Value, session.Pack));
        }
    }

    [Fact]
    public void ARomWithoutTuneProgramsShowsItsFirstPageAsBefore() {
        var session = Session(FakeTuneBuilds.ProgramRom());
        Assert.Empty(Details.ImportOffer(session, TuneContext.None));
        var (page, plain) = (Details.RomWithOffer(session, TuneContext.None), Details.Rom(session));
        Assert.Equal(Flat(plain.Blocks), Flat(page.Blocks));
        Assert.Equal((plain.Title, plain.Subtitle), (page.Title, page.Subtitle));
    }

    [Fact]
    public void TheReportCountsWhatCarriesOverAndOffersToStart() {
        var page = Page(Checksum.Fix(FakeTuneBuilds.ProgramRom().With([(FakeTuneBuilds.TblFuel + 1, 0x99), (FakeTuneBuilds.TblFuel + 2, 0x9A), (FakeTuneBuilds.TblFuelRpm, 0x0F)])), "Dyno day.");
        Assert.Equal(("A tune from mine.bin", "What carries over to the minibase program"), (page.Title, page.Subtitle));

        var count = Notices(page)[0];
        Assert.Equal((Severity.Info, "2 of 3 tables and settings carry over"), (count.Severity, count.Heading));
        Assert.Equal("The other one stays as the program has it, and is listed below with the reason. Nothing is made until you press Start the tune, and mine.bin is not changed.", count.Body);

        // The buttons come before the lists, the main one first.
        Assert.Equal([new PageAction("Start the tune", PageCommand.StartTune, Primary: true), new PageAction("Back to the ROM", PageCommand.BackToRom)], Buttons(page.Blocks));
        var actions = page.Blocks.ToList().FindIndex(b => b is PageBlock.Actions);
        Assert.All(page.Blocks.Take(actions), b => Assert.IsType<PageBlock.Notice>(b));

        Assert.Equal(["Carried over", "Not in the program yet", "Also", "Technical details"], Headings(page));
        Assert.Equal([
            new DetailRow("Fuel Map (Low Cam)", "2 of 6 values differ from the program's, and so does 1 of its steps"),
            new DetailRow("Rev Limiter", "The same as in the program"),
        ], Section(page, "Carried over").Rows);
        Assert.Equal([new DetailRow("", "1 table or setting of this ROM that the minibase program has no name for yet is the same in this ROM as in the program.")], Section(page, "Not in the program yet").Rows);
        Assert.Equal([
            new DetailRow("Notes", "Carried over"),
            new DetailRow("Features", "As the minibase program comes. You can switch them once the tune is open."),
            new DetailRow("ECU", "Picked once the tune is open: a tune belongs to no ECU."),
        ], Section(page, "Also").Rows);
        var technical = Section(page, "Technical details");
        Assert.True(technical.Technical);
        Assert.Equal([new DetailRow("Description", "mini-rom"), new DetailRow("Program", "minibase, version 2"), new DetailRow("Changed bytes carried over", "3")], technical.Rows);
        AssertWindowWords(Words(page.Blocks));
    }

    [Fact]
    public void TheSameRomIsSaidSo() {
        var same = Notices(Page(FakeTuneBuilds.ProgramRom()))[1];
        Assert.Equal((Severity.Good, "The tune builds this very ROM", "Built for the Board A, the tune gives mine.bin back byte for byte."), (same.Severity, same.Heading, same.Body));

        var checksum = Notices(Page(FakeTuneBuilds.ProgramRom().With(FakeTuneBuilds.TblFuel, 0x77)))[1];
        Assert.Equal((Severity.Good, "The tune builds this very ROM"), (checksum.Severity, checksum.Heading));
        Assert.Equal("Built for the Board A, the tune gives mine.bin back with one difference: the checksum, which is not correct in the ROM as it is here, is corrected.", checksum.Body);
    }

    [Fact]
    public void AFileLongerThanTheRomIsNotSaidToComeBackByteForByte() {
        var rom = FakeTuneBuilds.ProgramRom();
        // The ROM written twice, as to fill a chip twice its size.
        var twice = Notices(Page(new RomImage([.. rom.Bytes, .. rom.Bytes])))[1];
        Assert.Equal((Severity.Good, "The tune builds this very ROM"), (twice.Severity, twice.Heading));
        Assert.Equal("Built for the Board A, the tune gives back the ROM that mine.bin starts with: its 32,768 bytes are the same in both. The rest of the file, 32,768 bytes, is that ROM again; the tune builds it once.", twice.Body);

        // Bytes after the ROM that are not the ROM again.
        var more = Notices(Page(new RomImage([.. rom.Bytes, 1, 2, 3, 4])))[1];
        Assert.Equal("Built for the Board A, the tune gives back the ROM that mine.bin starts with: its 32,768 bytes are the same in both. The file has 4 bytes more after it, which the tune does not hold.", more.Body);

        // The ROM twice, with the checksum of the first not correct.
        var wrong = rom.With(FakeTuneBuilds.TblFuel, 0x77);
        var checksum = Notices(Page(new RomImage([.. wrong.Bytes, .. wrong.Bytes])))[1];
        Assert.Equal("Built for the Board A, the tune gives back the ROM that mine.bin starts with, with one difference: the checksum, which is not correct in the ROM as it is here, is corrected. The rest of the file, 32,768 bytes, is that ROM again; the tune builds it once.", checksum.Body);
        Assert.DoesNotContain("byte for byte", twice.Body + more.Body + checksum.Body);
    }

    [Fact]
    public void OtherDifferencesAreCountedInWordsAndPlacedInTheTechnicalDetails() {
        var page = Page(Checksum.Fix(FakeTuneBuilds.ProgramRom().With([(0x400, 1), (0x401, 2), (0x500, 3), (FakeTuneBuilds.IdleTrim, 0x12), (FakeTuneBuilds.AddOnByte, 0x01)])));
        var notices = Notices(page);
        Assert.Equal(["2 of 3 tables and settings carry over", "1 table or setting more differs from the program", "4 bytes of this ROM differ from the program outside its tables"], notices.Select(n => n.Heading));
        Assert.Equal([Severity.Info, Severity.Warning, Severity.Warning], notices.Select(n => n.Severity));
        Assert.Equal("The minibase program has no table or setting of that name yet, so in the tune it is as the program has it, not as this ROM has it. See \"Different in this ROM\" below.", notices[1].Body);
        Assert.Equal("They are not tables or settings Honda ROM Editor knows, so they are not carried over. They may be tables it does not know yet, or the program of this ROM differs: another version, or one that was changed.", notices[2].Body);

        Assert.Equal([
            new DetailRow("", "The minibase program has no table or setting of these names yet. In a tune they stay as the program has them."),
            new DetailRow("Idle", "Idle Trim"),
        ], Section(page, "Different in this ROM, and not in the program yet").Rows);
        Assert.Contains(new DetailRow("Add-ons", "Quick start: on in this ROM, and not carried over. An add-on changes the program of a ROM, not its tables."), Section(page, "Also").Rows);
        Assert.Contains(new DetailRow("Notes", "None in this ROM"), Section(page, "Also").Rows);
        Assert.Contains(new DetailRow("Other bytes that differ", "0x0300, 0x0400-0x0401, 0x0500"), Section(page, "Technical details").Rows);
        AssertWindowWords(Words(page.Blocks));
    }

    [Fact]
    public void ManyOtherPlacesAreCutShortInTheTechnicalDetails() {
        var rom = FakeTuneBuilds.ProgramRom().With(Enumerable.Range(0, 25).Select(i => (0x1000 + i * 2, (byte)1)));
        var places = Section(Page(rom), "Technical details").Rows.Single(r => r.Label == "Other bytes that differ").Value;
        Assert.StartsWith("0x1000, 0x1002, ", places);
        Assert.EndsWith("0x1026, and 5 more places", places);
    }

    [Fact]
    public void AnotherProgramIsSaidSo() {
        var page = Page(Checksum.Fix(FakeTuneBuilds.ProgramRom().With([(FakeTuneBuilds.EcuByte, 0x33), (0x400, 9)])));
        var notice = Notices(page)[1];
        Assert.Equal((Severity.Warning, "This ROM runs another program"), (notice.Severity, notice.Heading));
        Assert.Equal("It is Other program; tunes are made on the minibase program. The tables listed as carried over mean the same in both. Everything else in the tune is as the minibase program has it, not as this ROM has it.", notice.Body);
        Assert.Equal(2, Notices(page).Count);
        Assert.Equal([
            new DetailRow("", "The minibase program has no table or setting of these names yet. In a tune they stay as the program has them."),
            new DetailRow("Idle", "Idle Trim"),
        ], Section(page, "Not in the program yet").Rows);
        Assert.DoesNotContain(Section(page, "Technical details").Rows, r => r.Label == "Other bytes that differ");
    }

    [Fact]
    public void NothingCarriedOverOffersNoStart() {
        var (context, target) = Program();
        // Every table of this ROM is another size than the program's, and its one setting is out of range.
        var defs = new[] {
            target.Defs[0] with { Symbol = null, Kind = new ParamKind.Table(1, 6) },
            target.Defs[1] with { Symbol = null },
        };
        var rom = FakeTuneBuilds.ProgramRom().With([(FakeTuneBuilds.RevLimit, 0x00), (FakeTuneBuilds.RevLimit + 1, 0x10)]);
        var report = new ImportReport {
            FileName = "odd.bin",
            Pack = FakeTuneBuilds.MiniRomPack,
            Base = target.Base,
            Plan = TuneImports.Plan(rom, defs, target.Assembled, target.Defs),
            Tune = new Tune { Base = target.Base.Id, BaseVersion = 2 },
            Whole = WholeCheck.AnotherKind,
        };
        var page = Details.Import(report, context.Ecus);
        var notice = Notices(page)[0];
        Assert.Equal((Severity.Warning, "Nothing in this ROM carries over"), (notice.Severity, notice.Heading));
        Assert.Equal("Each table and setting is listed below with the reason. To start from the program as it comes, start a new tune.", notice.Body);
        Assert.Equal([new PageAction("Start a new tune", PageCommand.NewTune), new PageAction("Back to the ROM", PageCommand.BackToRom)], Buttons(page.Blocks));
        Assert.DoesNotContain("Carried over", Headings(page));
        Assert.Equal([
            new DetailRow("Fuel Map (Low Cam)", "It has 1 row by 6 columns in this ROM and 2 by 3 in the program. A table is not stretched to another size: its numbers would no longer be the ones in the ROM."),
            new DetailRow("Rev Limiter", "This ROM has 16 rpm; the program allows 3000 to 11000 rpm."),
        ], Section(page, "Not carried over").Rows);
        Assert.Equal("Nothing in odd.bin carries over to a tune. The reasons are on the page.", Details.ImportTold(report));
        AssertWindowWords(Words(page.Blocks));
    }

    [Fact]
    public void ARefusedTableMakesTheCountAWarningAndWhatTheRomLacksIsListed() {
        var (context, target) = Program();
        var session = Session(FakeTuneBuilds.ProgramRom());
        var defs = session.Defs.Where(d => d.Name != "Rev Limiter").Select(d => d.Name == "Fuel Map (Low Cam)" ? d with { Scale = 0.5f } : d).ToList();
        var report = RomImports.Report(session, target, Packs) with { Plan = TuneImports.Plan(session.Image, defs, target.Assembled, target.Defs) };
        var page = Details.Import(report, context.Ecus);
        Assert.Equal(Severity.Warning, Notices(page)[0].Severity);
        Assert.Equal([
            new DetailRow("", "This kind of ROM has no table or setting of these names, so nothing was read for them."),
            new DetailRow("Limits", "Rev Limiter"),
        ], Section(page, "Left as the program has them").Rows);
    }

    [Fact]
    public void EveryTableOfTheRomIsInOneOfTheLists() {
        var (context, target) = Program();
        var session = Session(Checksum.Fix(FakeTuneBuilds.ProgramRom().With([(FakeTuneBuilds.IdleTrim, 0x12), (FakeTuneBuilds.RevLimit, 0x00)])));
        var page = Details.Import(RomImports.Report(session, target, Packs), context.Ecus);
        var listed = page.Blocks.OfType<PageBlock.Section>().Where(s => !s.Technical && s.Heading != "Also").SelectMany(s => s.Rows).SelectMany(r => new[] { r.Label, r.Value }).ToList();
        Assert.All(session.Defs, def => Assert.Contains(listed, text => text.Contains(def.Name, StringComparison.Ordinal)));
        Assert.Equal(["Carried over", "Not carried over", "Different in this ROM, and not in the program yet", "Also", "Technical details"], Headings(page));
    }

    public static TheoryData<ImportRefusal, string> Refusals() => new() {
        { new ImportRefusal.TwoOfOneName(InRom: true), "This ROM has more than one table or setting of this name, and which one is meant would be a guess." },
        { new ImportRefusal.TwoOfOneName(InRom: false), "The program has more than one table or setting of this name, and which one is meant would be a guess." },
        { new ImportRefusal.AnotherKind(), "It is a table on one side and a single value on the other." },
        { new ImportRefusal.AnotherSize(20, 16, 20, 10), "It has 20 rows by 16 columns in this ROM and 20 by 10 in the program. A table is not stretched to another size: its numbers would no longer be the ones in the ROM." },
        { new ImportRefusal.AnotherForm(), "Its numbers are kept in another form in this ROM than in the program, and numbers are not converted." },
        { new ImportRefusal.Curve(), "Curves are not carried over yet." },
        { new ImportRefusal.AnotherSteps("MAP kPa"), "Its steps (MAP kPa) are counted in another way in this ROM than in the program, and are not converted." },
        { new ImportRefusal.StepsNotKept("RPM"), "Its steps (RPM) are not kept where they can be compared with the program's." },
        { new ImportRefusal.MultipliersNotKept(), "The multipliers of its columns differ from the program's, and a tune on this program cannot change them." },
        { new ImportRefusal.SharedWith("Ignition Map (Low Cam)"), "In the program it shares its steps with Ignition Map (Low Cam), and the two do not carry over together with the same steps." },
        { new ImportRefusal.OutOfRange(12000f, 3000f, 11000f, "rpm"), "This ROM has 12000 rpm; the program allows 3000 to 11000 rpm." },
        { new ImportRefusal.OutOfRange(1.5f, 2f, 9.25f, ""), "This ROM has 1.5; the program allows 2 to 9.3." },
        { new ImportRefusal.Fixed(), "The program does not let this value be changed, and this ROM has another." },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void EveryRefusalIsASentenceInTheWindowsWords(ImportRefusal refusal, string says) {
        Assert.Equal(says, Details.RefusalWords(refusal));
        Assert.EndsWith(".", says);
        AssertWindowWords([says]);
    }

    [Fact]
    public void EveryKindOfRefusalHasItsSentence() {
        var kinds = typeof(ImportRefusal).GetNestedTypes().Where(t => t.IsSubclassOf(typeof(ImportRefusal))).Select(t => t.Name).Order();
        Assert.Equal(kinds, ((IEnumerable<object[]>)Refusals()).Select(row => row[0].GetType().Name).Distinct().Order());
    }

    [Theory]
    [InlineData(6, 0, 0, "The same as in the program")]
    [InlineData(6, 1, 0, "1 of 6 values differs from the program's")]
    [InlineData(200, 37, 0, "37 of 200 values differ from the program's")]
    [InlineData(200, 37, 4, "37 of 200 values differ from the program's, and so do 4 of its steps")]
    [InlineData(200, 0, 1, "Its values are the same as the program's; 1 of its steps differs")]
    [InlineData(200, 0, 3, "Its values are the same as the program's; 3 of its steps differ")]
    [InlineData(1, 1, 0, "Differs from the program's")]
    [InlineData(1, 0, 0, "The same as in the program")]
    public void WhatIsSaidOfATableThatIsCarriedOver(int values, int changed, int steps, string says) {
        Assert.Equal(says, Details.CarriedWords(new ImportItem("Fuel", "Fuel", null, values, changed, steps)));
    }

    [Fact]
    public void TheWorkingAndTheFailedPagesSayWhatHappensAndWhatToDo() {
        var context = FakeTuneBuilds.ImportContext(NewFolder());
        var session = Session(FakeTuneBuilds.ProgramRom());
        var romBase = context.Bases[0];

        var working = Details.ImportWorking(session, romBase);
        Assert.Equal(("A tune from mine.bin", "What carries over to the minibase program"), (working.Title, working.Subtitle));
        var wait = Assert.Single(Notices(working));
        Assert.Equal((Severity.Info, "Looking at what carries over"), (wait.Severity, wait.Heading));
        Assert.Equal("Honda ROM Editor is building the minibase program to compare its tables with this ROM. This takes a moment, once.", wait.Body);
        Assert.Equal([new PageAction("Back to the ROM", PageCommand.BackToRom)], Buttons(working.Blocks));

        var result = new BuildResult { Problems = ["tbl_fuel: not found"], Diagnostics = [new Diagnostic("main.asm", 3, 1, DiagnosticSeverity.Error, "unknown instruction")] };
        var failed = Details.ImportFailed(session, romBase, new ImportBuildException("the program minibase did not build", result));
        var notice = Assert.Single(Notices(failed));
        Assert.Equal((Severity.Problem, "The minibase program could not be built"), (notice.Severity, notice.Heading));
        Assert.Equal("So this ROM could not be compared with it, and no tune was made. The ROM was not changed. Try again to build it once more; if it happens again, please report it with the technical details.", notice.Body);
        Assert.Equal(["Try again", "Report a problem", "Back to the ROM"], Buttons(failed.Blocks).Select(b => b.Label));
        Assert.Equal(PageCommand.MakeTune, Buttons(failed.Blocks)[0].Command);
        var went = Section(failed, "What went wrong");
        Assert.True(went.Technical);
        Assert.Equal(2, went.Rows.Count);
        Assert.Contains("unknown instruction", went.Rows[0].Value);
        Assert.Equal("tbl_fuel: not found", went.Rows[1].Value);
        Assert.Equal("The minibase program could not be built", Details.ImportFailedTold(romBase));

        // What a build threw is what went wrong.
        var thrown = Details.ImportFailed(session, romBase, new ImportBuildException("wrapped", null, new HreFormatException("the settings do not fit")));
        Assert.Equal([new DetailRow("", "the settings do not fit")], Section(thrown, "What went wrong").Rows);
        AssertWindowWords(Words([.. working.Blocks, .. failed.Blocks]));
    }

    [Fact]
    public void WhatIsSaidWhenTheReportIsShownAndWhenTheTuneIsStarted() {
        var (_, target) = Program();
        var report = RomImports.Report(Session(Checksum.Fix(FakeTuneBuilds.ProgramRom().With(FakeTuneBuilds.TblFuel, 0x77)), "Dyno day."), target, Packs);
        Assert.Equal("2 of 3 tables and settings carry over. Nothing is made until you press Start the tune.", Details.ImportTold(report));

        var started = Details.ImportStarted(report);
        var notice = Assert.IsType<PageBlock.Notice>(started[0]);
        Assert.Equal((Severity.Good, "Tune made from mine.bin"), (notice.Severity, notice.Heading));
        Assert.Equal("It holds 1 changed value, and the notes of the ROM. It is not saved yet: save it to keep it. mine.bin was not changed.", notice.Body);
        Assert.Equal([new PageAction("Dismiss", PageCommand.Dismiss)], Buttons(started));

        var same = RomImports.Report(Session(FakeTuneBuilds.ProgramRom()), target, Packs);
        Assert.Equal("It holds no changed values, because the tables that carried over are the same as the program's. It is not saved yet: save it to keep it. mine.bin was not changed.",
            Assert.IsType<PageBlock.Notice>(Details.ImportStarted(same)[0]).Body);
        var many = same with { Tune = same.Tune with { Overlay = new Overlay([.. Enumerable.Range(0, 1200).Select(i => new OverlayEdit("tbl_fuel", (uint)i, 1))]) } };
        Assert.StartsWith("It holds 1,200 changed values. ", Assert.IsType<PageBlock.Notice>(Details.ImportStarted(many)[0]).Body);
        AssertWindowWords(Words([.. started, .. Details.ImportStarted(same)]));
    }
}
