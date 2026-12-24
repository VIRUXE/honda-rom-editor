using System.Windows.Forms;
using HRE.App;
using HRE.Build;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>
/// Making a tune from a ROM in the window: the command in the File menu and on the ROM's first
/// page, the report as an entry of the list, and starting the tune. Each test runs on a thread
/// that may own windows, in a temporary folder, with the fake builds of <see cref="FakeTuneBuilds"/>;
/// what a build gave comes back through the window's messages, which a test pumps until what it
/// waits for has happened, never longer than thirty seconds.
/// </summary>
[Collection(ShownWindows.Name)]
public sealed class ImportWindowTests : IDisposable {
    private const string Command = "Make a &tune from this ROM";

    private static readonly DefinitionPack[] Packs = [FakeTuneBuilds.MiniRomPack, FakeTuneBuilds.OtherRomPack, DefinitionPackTests.Mini()];

    private readonly List<string> made = [];

    private string NewFolder() {
        var root = Directory.CreateTempSubdirectory("hre_importwindow_");
        made.Add(root.FullName);
        return root.FullName;
    }

    public void Dispose() {
        foreach (var folder in made) TempFolders.Delete(folder);
    }

    private (string Folder, BuildGate Gate, TuneContext Context) Setup() {
        var folder = NewFolder();
        var gate = new BuildGate();
        return (folder, gate, FakeTuneBuilds.ImportContext(folder, gate));
    }

    private static void PumpUntil(Func<bool> done) {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (!done()) {
            Assert.True(DateTime.UtcNow < until, "waited thirty seconds for the window");
            DoEvents();
            Thread.Sleep(10);
        }
    }

    /// <summary>Lets the window handle its messages, and puts its context back (see <see cref="TuneWindowTests"/>).</summary>
    private static void DoEvents() {
        Application.DoEvents();
        if (SynchronizationContext.Current is not WindowsFormsSynchronizationContext) SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
    }

    private static MainForm Window(TuneContext? context, AppSettings? settings = null) {
        var form = new MainForm(Packs, [], settings ?? new AppSettings { LastEcu = "a" }, context) { AskAboutChanges = _ => ChangesAnswer.Discard };
        _ = form.Tree.Handle;
        return form;
    }

    /// <summary>A ROM of the kind the program names, with one cell changed, as a file in the folder.</summary>
    private static string RomIn(string folder, string name = "mine.bin") {
        var path = Path.Combine(folder, name);
        Checksum.Fix(FakeTuneBuilds.ProgramRom().With(FakeTuneBuilds.TblFuel + 1, 0x99)).Save(path);
        return path;
    }

    private static ToolStripMenuItem Item(MainForm form, string text) =>
        form.MainMenuStrip!.Items.Cast<ToolStripMenuItem>().SelectMany(t => t.DropDownItems.OfType<ToolStripMenuItem>()).Single(i => i.Text == text);

    private static List<string> Entries(MainForm form) => [.. form.Tree.Nodes.Cast<TreeNode>().Select(n => n.Text)];

    private static TreeNode Entry(MainForm form, string text) => form.Tree.Nodes.Cast<TreeNode>().Single(n => n.Text == text);

    private static List<PageAction> Buttons(MainForm form) => [.. form.Page.Page!.Blocks.OfType<PageBlock.Actions>().SelectMany(a => a.Items)];

    private static PageAction Button(MainForm form, string label) => Buttons(form).Single(b => b.Label == label);

    private static PageBlock.Notice FirstNotice(MainForm form) => form.Page.Page!.Blocks.OfType<PageBlock.Notice>().First();

    private static PageBlock.Section Section(MainForm form, string heading) => form.Page.Page!.Blocks.OfType<PageBlock.Section>().Single(s => s.Heading == heading);

    /// <summary>Runs the command and waits until the report is on the page.</summary>
    private static void Reported(MainForm form) {
        form.MakeTuneFromRom();
        PumpUntil(() => Buttons(form).Any(b => b.Command == PageCommand.StartTune));
    }

    private static void Built(MainForm form) => PumpUntil(() => !form.IsBuilding && form.CurrentTune?.Shown is not null);

    [Fact]
    public void TheFileMenuOffersToMakeATuneFromTheOpenRom() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context);
        var item = Item(form, Command);
        Assert.Equal(Keys.Control | Keys.Shift | Keys.T, item.ShortcutKeys);
        var file = (ToolStripMenuItem)form.MainMenuStrip!.Items[0];
        Assert.Equal(1, file.DropDownItems.IndexOf(item));

        // Nothing open: nothing to make a tune from.
        Assert.False(item.Enabled);
        Assert.Equal("Not available: open a ROM file first", item.AccessibleDescription);

        form.OpenFile(RomIn(folder));
        Assert.NotNull(form.Session);
        Assert.True(item.Enabled);
        Assert.Equal("Start a tune that holds the tables of the ROM that is open. A page shows what carries over first", item.AccessibleDescription);

        // A tune is not a ROM.
        form.NewTune();
        Assert.NotNull(form.CurrentTune);
        Assert.False(item.Enabled);
        Assert.Equal("Not available: open a ROM file first", item.AccessibleDescription);
        form.MakeTuneFromRom();
        Assert.DoesNotContain("Tune from this ROM", Entries(form));
    });

    [Fact]
    public void TheCommandIsOffWithItsReasonWhenNoTuneCanBeMade() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        using var form = Window(context);
        var mini = Path.Combine(folder, "mini.bin");
        DefinitionPackTests.MiniRom().Save(mini);
        form.OpenFile(mini);
        var item = Item(form, Command);
        Assert.False(item.Enabled);
        Assert.Equal("Not available yet for this kind of ROM: Honda ROM Editor does not know yet how the tables of Mini test ROM carry over to the program that tunes are made on", item.AccessibleDescription);
        // The first page says the same, and offers no button.
        Assert.Equal([new DetailRow("", item.AccessibleDescription + ".")], Section(form, "A tune from this ROM").Rows);
        Assert.DoesNotContain(Buttons(form), b => b.Command == PageCommand.MakeTune);
        var entries = Entries(form);
        form.MakeTuneFromRom();
        Assert.Equal(entries, Entries(form));
        Assert.Equal(0, gate.Started);

        // Without the program that builds ROMs there is nothing to compare a ROM with.
        using var unbuilt = Window(context with { Build = null });
        unbuilt.OpenFile(RomIn(folder));
        Assert.False(Item(unbuilt, Command).Enabled);
        Assert.Equal(Details.NewTuneUnavailable, Item(unbuilt, Command).AccessibleDescription);
        unbuilt.MakeTuneFromRom();
        Assert.DoesNotContain("Tune from this ROM", Entries(unbuilt));
    });

    [Fact]
    public void ARomInAWindowWithoutTuneProgramsIsShownAsBefore() => AppShellTests.OnUiThread(() => {
        var folder = NewFolder();
        using var form = Window(null);
        form.OpenFile(RomIn(folder));
        Assert.Equal(["Overview", "Notes", "Fuel", "Limits", "Idle"], Entries(form));
        var plain = Details.Rom(form.Session!);
        Assert.Equal(plain.Blocks.Select(b => b.GetType()), form.Page.Page!.Blocks.Select(b => b.GetType()));
        Assert.DoesNotContain(form.Page.Page.Blocks.OfType<PageBlock.Section>(), s => s.Heading == "A tune from this ROM");
        Assert.False(Item(form, Command).Enabled);
        Assert.Equal("Not available: Honda ROM Editor has no program to make a tune on", Item(form, Command).AccessibleDescription);
    });

    [Fact]
    public void TheFirstPageOfTheRomOffersTheCommand() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context);
        form.OpenFile(RomIn(folder));
        Assert.Single(form.Page.Page!.Blocks.OfType<PageBlock.Section>(), s => s.Heading == "A tune from this ROM");
        var offer = Button(form, "Make a tune from this ROM");
        Assert.Equal(PageCommand.MakeTune, offer.Command);

        form.RunPageAction(offer);
        Assert.Equal("Tune from this ROM", form.Tree.SelectedNode?.Text);
        PumpUntil(() => Buttons(form).Any(b => b.Command == PageCommand.StartTune));
    });

    [Fact]
    public void TheCommandShowsTheReportAsAnEntryOfTheListAndChangesNothing() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        using var form = Window(context);
        var path = RomIn(folder);
        var before = File.ReadAllBytes(path);
        form.OpenFile(path);
        Assert.Equal(["Overview", "Notes", "Fuel", "Limits", "Idle"], Entries(form));

        // While the program is being built the page says so.
        gate.Hold();
        Item(form, Command).PerformClick();
        Assert.Equal(["Overview", "Notes", "Tune from this ROM", "Fuel", "Limits", "Idle"], Entries(form));
        Assert.Equal("Tune from this ROM", form.Tree.SelectedNode?.Text);
        Assert.Equal("What of this ROM carries over to a tune", form.Tree.SelectedNode?.ToolTipText);
        Assert.Equal(("A tune from mine.bin", "What carries over to the minibase program"), (form.Page.Page?.Title, form.Page.Page?.Subtitle));
        Assert.Equal("Looking at what carries over", FirstNotice(form).Heading);
        Assert.False(form.StartImportedTune());
        Assert.NotNull(form.ImportReady);

        gate.Release();
        PumpUntil(() => Buttons(form).Any(b => b.Command == PageCommand.StartTune));
        Assert.Equal("2 of 3 tables and settings carry over", FirstNotice(form).Heading);
        Assert.Equal(["Start the tune", "Back to the ROM"], Buttons(form).Select(b => b.Label));
        Assert.Equal([
            new DetailRow("Fuel Map (Low Cam)", "1 of 6 values differs from the program's"),
            new DetailRow("Rev Limiter", "The same as in the program"),
        ], Section(form, "Carried over").Rows);

        // Nothing was made: the ROM is still the open file, as it was, and no folder of a build is left.
        Assert.NotNull(form.Session);
        Assert.Null(form.CurrentTune);
        Assert.False(form.Session!.Document.IsDirty);
        Assert.Equal("mine.bin - Honda ROM Editor", form.Text);
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Empty(Directory.GetFileSystemEntries(context.BuildRoot));
        Assert.Equal([path], Directory.GetFiles(folder));

        // The command again goes to the same entry, and the program is not built a second time.
        form.Tree.SelectedNode = Entry(form, "Overview");
        Assert.Equal("mine.bin", form.Page.Page?.Title);
        form.MakeTuneFromRom();
        Assert.Equal(["Overview", "Notes", "Tune from this ROM", "Fuel", "Limits", "Idle"], Entries(form));
        Assert.Equal("Tune from this ROM", form.Tree.SelectedNode?.Text);
        Assert.Contains(Buttons(form), b => b.Command == PageCommand.StartTune);
        Assert.Equal(1, gate.Started);
    });

    [Fact]
    public void TheReportFollowsAChangeMadeInATable() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context);
        form.OpenFile(RomIn(folder));
        Reported(form);
        Assert.Equal("1 of 6 values differs from the program's", Section(form, "Carried over").Rows[0].Value);

        form.Tree.SelectedNode = Entry(form, "Overview");
        form.Session!.Document.Apply("Change Fuel Map (Low Cam)", [(FakeTuneBuilds.TblFuel + 2, 0x55), (FakeTuneBuilds.TblFuelRpm, 0x0F)]);
        form.Tree.SelectedNode = Entry(form, "Tune from this ROM");
        Assert.Equal("2 of 6 values differ from the program's, and so does 1 of its steps", Section(form, "Carried over").Rows[0].Value);
    });

    [Fact]
    public void BackToTheRomSelectsItsFirstPage() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context);
        form.OpenFile(RomIn(folder));
        Reported(form);
        form.RunPageAction(Button(form, "Back to the ROM"));
        Assert.Equal("Overview", form.Tree.SelectedNode?.Text);
        Assert.Equal(("mine.bin", "Recognised as Mini program"), (form.Page.Page?.Title, form.Page.Page?.Subtitle));
        // The report stays in the list while the ROM is open, and goes with it.
        Assert.Contains("Tune from this ROM", Entries(form));
        Assert.True(form.CloseRom());
        form.OpenFile(Path.Combine(folder, "mine.bin"));
        Assert.DoesNotContain("Tune from this ROM", Entries(form));
    });

    [Fact]
    public void StartingTheTuneOpensAnUnsavedTuneWithTheRomsValuesAndNotes() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var settings = new AppSettings { LastEcu = "a" };
        using var form = Window(context, settings);
        var path = RomIn(folder);
        var before = File.ReadAllBytes(path);
        form.OpenFile(path);
        form.Session!.Document.SetNotes("Dyno day.\r\nLean at the top.");
        Reported(form);

        form.RunPageAction(Button(form, "Start the tune"));
        var tune = form.CurrentTune;
        Assert.NotNull(tune);
        Assert.Null(form.Session);
        Assert.Null(tune.Path);
        Assert.Equal("mine.hre", tune.SuggestedName);
        Assert.Equal("New tune (changes not saved) - Honda ROM Editor", form.Text);
        Assert.Equal([new OverlayEdit("tbl_fuel", 1, 0x99)], tune.Current.Overlay.Edits);
        Assert.Equal("Dyno day.\nLean at the top.", tune.Current.Notes);
        Assert.True(tune.IsDirty);
        Assert.Equal(new Tune { Base = "minibase", BaseVersion = 2 }, tune.Saved);

        // What happened is said above the first page of the tune, with a button to put it away.
        var notice = Assert.IsType<PageBlock.Notice>(form.Page.Page!.Blocks[0]);
        Assert.Equal((Severity.Good, "Tune made from mine.bin"), (notice.Severity, notice.Heading));
        Assert.Equal("It holds 1 changed value, and the notes of the ROM. It is not saved yet: save it to keep it. mine.bin was not changed.", notice.Body);
        Assert.Equal("Overview", form.Tree.SelectedNode?.Text);

        Built(form);
        // The notice is still there once the ROM is built, and the table shows the ROM's cell.
        Assert.Equal("Tune made from mine.bin", Assert.IsType<PageBlock.Notice>(form.Page.Page!.Blocks[0]).Heading);
        Assert.Equal(0x99, tune.Shown!.Document!.Image[FakeTuneBuilds.TblFuel + 1]);
        Assert.Equal(["Overview", "Notes", "Features", "Fuel", "Limits"], Entries(form));
        form.RunPageAction(Button(form, "Dismiss"));
        Assert.DoesNotContain(form.Page.Page!.Blocks.OfType<PageBlock.Notice>(), n => n.Heading == "Tune made from mine.bin");

        // The ROM file was only read; the tune is in no file until it is saved.
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal([path], Directory.GetFiles(folder));
        var saved = Path.Combine(folder, "mine.hre");
        Assert.True(form.SaveTo(saved));
        Assert.Equal("mine.hre - Honda ROM Editor", form.Text);
        var written = TuneFile.Load(saved);
        Assert.Equal([new OverlayEdit("tbl_fuel", 1, 0x99)], written.Overlay.Edits);
        Assert.Equal("Dyno day.\nLean at the top.", written.Notes);
        Assert.False(form.CurrentTune!.IsDirty);
    });

    [Fact]
    public void StartingTheTuneAsksAboutUnsavedChangesOfTheRomFirst() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context);
        var path = RomIn(folder);
        var before = File.ReadAllBytes(path);
        form.OpenFile(path);
        form.Session!.Document.Apply("Change Fuel Map (Low Cam)", [(FakeTuneBuilds.TblFuel + 2, 0x55)]);
        Reported(form);

        var asked = new List<string>();
        var answer = ChangesAnswer.Cancel;
        form.AskAboutChanges = name => {
            asked.Add(name);
            return answer;
        };
        Assert.False(form.StartImportedTune());
        Assert.Equal(["mine.bin"], asked);
        Assert.NotNull(form.Session);
        Assert.Null(form.CurrentTune);
        Assert.Equal("Tune from this ROM", form.Tree.SelectedNode?.Text);
        Assert.True(form.Session!.Document.IsDirty);

        // Giving the changes of the ROM file up does not take them out of the tune: it was made from the ROM on screen.
        answer = ChangesAnswer.Discard;
        Assert.True(form.StartImportedTune());
        Assert.Equal([new OverlayEdit("tbl_fuel", 1, 0x99), new OverlayEdit("tbl_fuel", 2, 0x55)], form.CurrentTune!.Current.Overlay.Edits);
        Assert.Equal(before, File.ReadAllBytes(path));
    });

    [Fact]
    public void ABuildOfTheProgramThatGivesNothingIsToldOnThePageAndTriedAgain() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var works = false;
        var real = context.Build!;
        var flaky = context with {
            Build = (romBase, tune, ecu, buildFolder, cancel) => works
                ? real(romBase, tune, ecu, buildFolder, cancel)
                : Task.FromResult(new BuildResult { Problems = ["main.asm(3): unknown instruction"] }),
        };
        using var form = Window(flaky);
        form.OpenFile(RomIn(folder));

        form.MakeTuneFromRom();
        PumpUntil(() => FirstNotice(form).Severity == Severity.Problem);
        Assert.Equal("The minibase program could not be built", FirstNotice(form).Heading);
        Assert.Equal(["Try again", "Report a problem", "Back to the ROM"], Buttons(form).Select(b => b.Label));
        Assert.Equal([new DetailRow("", "main.asm(3): unknown instruction")], Section(form, "What went wrong").Rows);
        Assert.False(form.StartImportedTune());
        Assert.NotNull(form.Session);

        // Try again builds the program again.
        works = true;
        form.RunPageAction(Buttons(form)[0]);
        PumpUntil(() => Buttons(form).Any(b => b.Command == PageCommand.StartTune));
        Assert.Equal("2 of 3 tables and settings carry over", FirstNotice(form).Heading);
    });

    [Fact]
    public void TheCommandUsedTwiceWhileTheProgramIsBuiltTellsWhatItFoundOnce() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        using var form = Window(context);
        var told = new List<string>();
        form.Announced += told.Add;
        form.OpenFile(RomIn(folder));

        gate.Hold();
        form.MakeTuneFromRom();
        form.MakeTuneFromRom();
        told.Clear();
        gate.Release();
        PumpUntil(() => Buttons(form).Any(b => b.Command == PageCommand.StartTune));
        for (var i = 0; i < 20; i++) {
            DoEvents();
            Thread.Sleep(10);
        }
        Assert.Equal(["2 of 3 tables and settings carry over. Nothing is made until you press Start the tune."], told);
    });

    [Fact]
    public void AfterTheWindowClosesTheBuildOfTheProgramEndsAndItsFolderGoes() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        using var form = Window(context);
        _ = form.Handle;
        form.OpenFile(RomIn(folder));

        gate.Hold();
        form.MakeTuneFromRom();
        PumpUntil(() => gate.Started == 1);
        form.Close();
        // As the program does once its window has closed: no message is handled while it waits.
        Assert.True(form.WhenTunesClosed().Wait(TimeSpan.FromSeconds(5)), "the build of the program did not end");
        Assert.Equal(1, gate.Cancelled);
        Assert.True(!Directory.Exists(context.BuildRoot) || Directory.GetDirectories(context.BuildRoot).Length == 0, "a build folder was left");
        gate.Release();
    });

    [Fact]
    public void ARomOfAnotherKindTheProgramNamesIsReportedAsAnotherProgram() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context);
        var path = Path.Combine(folder, "other.bin");
        Checksum.Fix(FakeTuneBuilds.ProgramRom().With([(FakeTuneBuilds.EcuByte, 0x33), (FakeTuneBuilds.TblFuel, 0x77)])).Save(path);
        form.OpenFile(path);
        Assert.Equal("other-rom", form.Session!.Pack.Id);
        Reported(form);
        Assert.Contains(form.Page.Page!.Blocks.OfType<PageBlock.Notice>(), n => n.Heading == "This ROM runs another program");
        Assert.True(form.StartImportedTune());
        Assert.Equal([new OverlayEdit("tbl_fuel", 0, 0x77)], form.CurrentTune!.Current.Overlay.Edits);
        Assert.Equal("other.hre", form.CurrentTune.SuggestedName);
    });
}
