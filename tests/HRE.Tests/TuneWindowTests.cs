using System.Reflection;
using System.Windows.Forms;
using HRE.App;
using HRE.Build;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>
/// Tunes in the window: opening, starting, saving and exporting one, the list and the pages of a
/// tune, and a ROM file that still opens as before. Each test runs on a thread that may own
/// windows, in a temporary folder, with the fake builds of <see cref="FakeTuneBuilds"/>; build
/// results come back through the window's messages, which a test pumps until what it waits for has
/// happened, never longer than thirty seconds.
/// </summary>
public sealed class TuneWindowTests : IDisposable {
    private const string Plain = "hre = 1\nbase = \"minibase\"\nbase_version = 2\n";

    private static readonly DefinitionPack[] Packs = [DefinitionPackTests.Mini()];

    private readonly List<string> made = [];

    private string NewFolder() {
        var root = Directory.CreateTempSubdirectory("hre_tunewindow_");
        made.Add(root.FullName);
        return root.FullName;
    }

    public void Dispose() {
        foreach (var folder in made) TempFolders.Delete(folder);
    }

    /// <summary>A folder for the test's files, a build root inside it, a gate and the context of the fake builds.</summary>
    private (string Folder, BuildGate Gate, TuneContext Context) Setup() {
        var folder = NewFolder();
        var gate = new BuildGate();
        return (folder, gate, FakeTuneBuilds.Context(Path.Combine(folder, "builds"), gate));
    }

    /// <summary>Lets the window handle its messages until <paramref name="done"/>; fails after thirty seconds.</summary>
    private static void PumpUntil(Func<bool> done) {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (!done()) {
            Assert.True(DateTime.UtcNow < until, "waited thirty seconds for the window");
            Application.DoEvents();
            Thread.Sleep(10);
        }
    }

    /// <summary>The window, with a list that tells what is chosen in it; a question about changes is answered "Don't save" unless the test answers it.</summary>
    private static MainForm Window(TuneContext? context, AppSettings settings) {
        var form = new MainForm(Packs, [], settings, context) { AskAboutChanges = _ => ChangesAnswer.Discard };
        _ = form.Tree.Handle;
        return form;
    }

    /// <summary>Waits until the ROM of the open tune is built and on screen.</summary>
    private static void Built(MainForm form) => PumpUntil(() => !form.IsBuilding && form.CurrentTune?.Shown is not null);

    private static ToolStripMenuItem Item(MainForm form, string text) =>
        form.MainMenuStrip!.Items.Cast<ToolStripMenuItem>().SelectMany(t => t.DropDownItems.OfType<ToolStripMenuItem>()).Single(i => i.Text == text);

    private static List<string> Entries(MainForm form) => [.. form.Tree.Nodes.Cast<TreeNode>().Select(n => n.Text)];

    private static TreeNode Entry(MainForm form, string text) => form.Tree.Nodes.Cast<TreeNode>().Single(n => n.Text == text);

    private static PageBlock.Notice FirstNotice(MainForm form) => Assert.IsType<PageBlock.Notice>(form.Page.Page!.Blocks[0]);

    private static string MiniRomIn(string folder) {
        var path = Path.Combine(folder, "mini.bin");
        DefinitionPackTests.MiniRom().Save(path);
        return path;
    }

    [Fact]
    public void TheWindowOpensATuneAndShowsItsTables() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain);
        var settings = new AppSettings { LastEcu = "a" };
        using var form = Window(context, settings);
        var split = Assert.IsType<ThemedSplitContainer>(form.Tree.Parent!.Parent);

        form.OpenFile(path);
        Assert.NotNull(form.CurrentTune);
        Assert.Null(form.Session);
        Assert.False(split.Panel1Collapsed);
        // Until the ROM is built there are no tables to list, nor a ROM to keep notes in.
        Assert.Equal(["Overview", "Features"], Entries(form));
        Built(form);

        Assert.Equal("mytune.hre - Honda ROM Editor", form.Text);
        Assert.Equal(["Overview", "Notes", "Features", "Fuel", "Limits"], Entries(form));
        Assert.Equal(["Fuel Map (Low Cam)"], Entry(form, "Fuel").Nodes.Cast<TreeNode>().Select(n => n.Text));
        Assert.All(form.Tree.Nodes.Cast<TreeNode>().SelectMany(n => n.Nodes.Cast<TreeNode>().Prepend(n)), n => Assert.False(string.IsNullOrEmpty(n.ToolTipText), n.Text));
        Assert.Equal(["mytune.hre", "minibase program"], form.StatusTexts);
        Assert.Equal(("mytune.hre", "Tune made on the minibase program"), (form.Page.Page?.Title, form.Page.Page?.Subtitle));
        Assert.Equal([path], settings.RecentFiles);
        Assert.Null(form.Session);

        form.Tree.SelectedNode = Entry(form, "Features");
        Assert.Equal("Features", form.Page.Page?.Title);
        Assert.True(form.ShowNotes());
        Assert.Equal(("Notes", "Kept in mytune.hre"), (form.Page.Page?.Title, form.Page.Page?.Subtitle));
        Assert.True(form.SelectParam("Rev Limiter"));
        Assert.Equal("Rev Limiter", form.Page.Page?.Title);

        // The kind of file is told by its name, capitals aside.
        var shouted = FakeTuneBuilds.WriteTune(folder, "SHOUT.HRE", Plain);
        form.OpenFile(shouted);
        Assert.Equal(shouted, form.CurrentTune?.Path);
    });

    [Fact]
    public void ABinStillOpensAsBeforeAfterATune() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var tunePath = FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain);
        var bin = MiniRomIn(folder);
        var settings = new AppSettings { LastEcu = "a" };
        using var form = Window(context, settings);
        form.OpenFile(tunePath);
        Built(form);
        var buildFolder = form.CurrentTune!.BuildFolder;
        Assert.True(Directory.Exists(buildFolder));

        form.OpenFile(bin);
        Assert.Null(form.CurrentTune);
        Assert.Equal(bin, form.Session?.Path);
        Assert.Equal("mini.bin - Honda ROM Editor", form.Text);
        Assert.Equal(["Overview", "Notes", "Fuel", "Ignition", "Limits"], Entries(form));
        Assert.Equal(["Fuel Map"], form.Tree.Nodes[2].Nodes.Cast<TreeNode>().Select(n => n.Text));
        Assert.Equal(["mini.bin", "Mini test ROM", "Checksum wrong"], form.StatusTexts);
        Assert.Equal("Recognised as Mini test ROM", form.Page.Page?.Subtitle);
        Assert.Equal([bin, tunePath], settings.RecentFiles);
        Assert.False(Item(form, "&Export ROM...").Enabled);
        Assert.True(Item(form, "&Save").Enabled);
        PumpUntil(() => !Directory.Exists(buildFolder));

        // And a tune opens over the ROM file, which goes.
        form.OpenFile(tunePath);
        Assert.Null(form.Session);
        Assert.Equal("mytune.hre - Honda ROM Editor", form.Text);
    });

    [Fact]
    public void ANewTuneIsMadeOnTheProgramWithNothingChanged() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var settings = new AppSettings { LastEcu = "a" };
        using var form = Window(context, settings);
        Assert.Contains(form.Page.Page!.Blocks.OfType<PageBlock.Actions>().SelectMany(a => a.Items), a => a.Command == PageCommand.NewTune);

        Item(form, "&New tune").PerformClick();
        Assert.NotNull(form.CurrentTune);
        Assert.Null(form.CurrentTune.Path);
        Assert.Equal("New tune - Honda ROM Editor", form.Text);
        Built(form);
        Assert.False(form.CurrentTune.IsDirty);
        Assert.Equal("New tune - Honda ROM Editor", form.Text);
        Assert.Equal(["New tune", "minibase program"], form.StatusTexts);
        Assert.Empty(settings.RecentFiles);

        var path = Path.Combine(folder, "fresh.hre");
        Assert.True(form.SaveTo(path));
        Assert.Equal("fresh.hre - Honda ROM Editor", form.Text);
        Assert.Equal(path, form.CurrentTune.Path);
        Assert.Equal(Plain, File.ReadAllText(path));
        Assert.Equal([path], settings.RecentFiles);
        Assert.Equal(["fresh.hre", "minibase program"], form.StatusTexts);
    });

    [Fact]
    public void AnEditInTheWindowLandsInTheTuneFileAndInTheExportedRom() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain);
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.OpenFile(path);
        Built(form);

        Assert.True(form.SelectParam("Fuel Map (Low Cam)"));
        var grid = form.Page.Grid!;
        Assert.False(grid.ReadOnly);
        grid.ClearSelection();
        grid[0, 0].Selected = true;
        grid.NudgeMore(1);
        var value = form.CurrentTune!.Shown!.Document!.Image[FakeTuneBuilds.TblFuel];
        Assert.NotEqual(0x40, value);
        Assert.Equal("mytune.hre (changes not saved) - Honda ROM Editor", form.Text);
        Assert.Equal(["mytune.hre", "Changes not saved", "minibase program"], form.StatusTexts);
        Assert.True(Item(form, "&Undo Raise Fuel Map (Low Cam) by " + grid.LargeStepText).Enabled);
        // The table stays on the page, with its selection.
        Assert.Same(grid, form.Page.Grid);

        Assert.True(form.SaveTo(path));
        var text = File.ReadAllText(path);
        Assert.Contains("[[edit]]", text);
        Assert.Contains("symbol = \"tbl_fuel\"", text);
        Assert.Equal("mytune.hre - Honda ROM Editor", form.Text);
        Assert.Equal("Saved mytune.hre", FirstNotice(form).Heading);

        var rom = Path.Combine(folder, "mytune-a.bin");
        Assert.True(form.ExportTo(rom));
        var bytes = File.ReadAllBytes(rom);
        Assert.Equal(value, bytes[FakeTuneBuilds.TblFuel]);
        Assert.Equal(0x200, FakeTuneBuilds.TblFuel);
        Assert.True(Checksum.IsValid(new RomImage(bytes)));
    });

    [Fact]
    public void SwitchingAFeatureMarksTheTuneUnsavedAndKeepsThePage() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        form.Tree.SelectedNode = Entry(form, "Features");
        var box = form.Page.Controls.OfType<ThemedCheckBox>().Single(b => b.Text == "Feature X");
        Assert.True(box.Checked);

        // A click, as the mouse or the space bar gives it: the box changes inside it, and the page must not be made anew under it.
        typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(box, [EventArgs.Empty]);
        Assert.False(box.IsDisposed);
        PumpUntil(() => form.CurrentTune!.IsDirty);
        Assert.Equal("mytune.hre (changes not saved) - Honda ROM Editor", form.Text);
        Assert.False(form.CurrentTune!.Current.Features["FEATURE_X"]);

        PumpUntil(() => !form.IsBuilding && form.CurrentTune.Shown!.Job.Tune.Equals(form.CurrentTune.Current));
        Assert.Equal(ListPage.Features, form.Tree.SelectedNode?.Tag);
        Assert.Equal("Features", form.Page.Page?.Title);
        Assert.False(form.Page.Controls.OfType<ThemedCheckBox>().Single(b => b.Text == "Feature X").Checked);
        Assert.Equal(0, form.CurrentTune.Shown!.Document!.Image[FakeTuneBuilds.FeatureByte]);
        Assert.Equal("mytune.hre (changes not saved) - Honda ROM Editor", form.Text);

        // An option is chosen the same way.
        var third = form.Page.Controls.OfType<Panel>().Single(p => p.AccessibleName == "Datalog protocol").Controls.OfType<ThemedRadioButton>().Single(r => r.Text == "Third routine");
        third.Checked = true;
        PumpUntil(() => form.CurrentTune.Current.Options.ContainsKey("DATALOG_PROTOCOL"));
        PumpUntil(() => !form.IsBuilding && form.CurrentTune.Shown!.Job.Tune.Equals(form.CurrentTune.Current));
        Assert.Equal(2, form.CurrentTune.Shown!.Document!.Image[FakeTuneBuilds.OptionByte]);
        Assert.Equal(ListPage.Features, form.Tree.SelectedNode?.Tag);
    });

    /// <summary>Lets the window handle what is waiting for it, a few times over, so that what a change posts to it has been done.</summary>
    private static void Settle() {
        for (var i = 0; i < 10; i++) Application.DoEvents();
    }

    private static ThemedRadioButton Radio(MainForm form, string text) =>
        form.Page.Controls.OfType<Panel>().Single(p => p.AccessibleName == "Datalog protocol").Controls.OfType<ThemedRadioButton>().Single(r => r.Text == text);

    [Fact]
    public void ChangingAnOptionOrAFeatureReachesTheTuneOnceAndPuttingTheFocusBackBuildsNothingMore() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        form.Tree.SelectedNode = Entry(form, "Features");
        var tune = form.CurrentTune!;
        var changes = 0;
        tune.TuneChanged += () => changes++;
        var builds = gate.Started;

        // An option is picked with the mouse or the keyboard: the page is made anew and the focus put back on the choice.
        Radio(form, "Second routine").PerformClick();
        PumpUntil(() => tune.Current.Options.ContainsKey("DATALOG_PROTOCOL") && !form.IsBuilding && tune.Shown!.Job.Tune.Equals(tune.Current));
        Settle();
        Assert.Equal("second", tune.Current.Options["DATALOG_PROTOCOL"]);
        Assert.Equal(1, changes);
        Assert.Equal(builds + 1, gate.Started);
        Assert.Equal(["Second routine"], form.Page.Controls.OfType<Panel>().Single(p => p.AccessibleName == "Datalog protocol").Controls.OfType<ThemedRadioButton>().Where(r => r.Checked).Select(r => r.Text));

        // A feature the same way: one change, one build, and the focus back on the box without anything else changing.
        var box = form.Page.Controls.OfType<ThemedCheckBox>().Single(b => b.Text == "Feature X");
        box.AccessibilityObject.DoDefaultAction();
        PumpUntil(() => !tune.Current.Features.GetValueOrDefault("FEATURE_X", true) && !form.IsBuilding && tune.Shown!.Job.Tune.Equals(tune.Current));
        Settle();
        Assert.Equal(2, changes);
        Assert.Equal(builds + 2, gate.Started);
        Assert.Equal("second", tune.Current.Options["DATALOG_PROTOCOL"]);
        var kept = form.Page.Controls.OfType<ThemedCheckBox>().Single(b => b.Text == "Feature X");
        Assert.False(kept.Checked);
        Assert.True(kept.Focused);
    });

    [Fact]
    public void ARestoredFocusOnAChoiceThatIsNotChosenChangesNothingWhenABuildEnds() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        form.Tree.SelectedNode = Entry(form, "Features");
        var tune = form.CurrentTune!;
        var changes = 0;
        tune.TuneChanged += () => changes++;

        // The keyboard is on a choice that is not the chosen one, as it can be while the page is read with a screen reader.
        Assert.True(form.Page.FocusNamed("Third routine"));
        Settle();
        Assert.Empty(tune.Current.Options);
        var builds = gate.Started;

        // Another ECU is picked: the ROM is built again, and when it ends the page is made anew and the focus put back where it was.
        tune.PickEcu("b");
        PumpUntil(() => !form.IsBuilding && tune.Shown!.EcuId == "b");
        Settle();
        Assert.Equal(builds + 1, gate.Started);
        Assert.Equal(0, changes);
        Assert.Empty(tune.Current.Options);
        Assert.False(tune.IsDirty);
        Assert.False(Radio(form, "Third routine").Checked);
        Assert.True(Radio(form, "Factory").Checked);
    });

    [Fact]
    public void LeavingAnUnsavedTuneAsksFirst() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain);
        var bin = MiniRomIn(folder);
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        var asked = new List<string>();
        var answer = ChangesAnswer.Cancel;
        form.AskAboutChanges = name => {
            asked.Add(name);
            return answer;
        };
        form.OpenFile(path);
        Built(form);
        var tune = form.CurrentTune!;
        Assert.True(tune.Shown!.Document!.Apply("Change", [(FakeTuneBuilds.TblFuel, 0x77)]));
        Assert.True(tune.IsDirty);

        // Going back to the changes leaves everything as it was.
        Assert.False(form.CloseRom());
        form.OpenFile(bin);
        form.NewTune();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "other.hre", Plain));
        Assert.Same(tune, form.CurrentTune);
        Assert.Null(form.Session);
        Assert.Equal(["mytune.hre", "mytune.hre", "mytune.hre", "mytune.hre"], asked);
        Assert.Equal("mytune.hre (changes not saved) - Honda ROM Editor", form.Text);
        Assert.Equal(Plain, File.ReadAllText(path));

        // Saving them first lands them in the file.
        answer = ChangesAnswer.Save;
        form.OpenFile(bin);
        Assert.Null(form.CurrentTune);
        Assert.Equal(bin, form.Session?.Path);
        Assert.Contains("symbol = \"tbl_fuel\"", File.ReadAllText(path));
        PumpUntil(() => !Directory.Exists(tune.BuildFolder));

        // Giving them up leaves the file alone.
        form.OpenFile(path);
        Built(form);
        var again = form.CurrentTune!;
        var saved = File.ReadAllText(path);
        Assert.True(again.Shown!.Document!.Apply("Change", [(FakeTuneBuilds.TblFuel + 1, 0x78)]));
        answer = ChangesAnswer.Discard;
        Assert.True(form.CloseRom());
        Assert.Null(form.CurrentTune);
        Assert.Equal("Honda ROM Editor", form.Text);
        Assert.Equal(saved, File.ReadAllText(path));
        PumpUntil(() => !Directory.Exists(again.BuildFolder));
    });

    [Fact]
    public void ATuneThatCannotBeOpenedIsExplainedAndWhatWasOpenStays() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain);
        var gone = Path.Combine(folder, "gone.hre");
        var settings = new AppSettings { LastEcu = "a" };
        settings.Remember(gone);
        using var form = Window(context, settings);

        // With nothing open the start page has its own button to open a file.
        form.OpenFile(gone);
        Assert.Equal("gone.hre is no longer there", FirstNotice(form).Heading);
        Assert.DoesNotContain(form.Page.Page!.Blocks.OfType<PageBlock.Actions>().SelectMany(a => a.Items), a => a.Command == PageCommand.OpenFile && a.Label == "Choose another file...");
        Assert.DoesNotContain(gone, settings.RecentFiles);

        form.OpenFile(path);
        Built(form);
        var tune = form.CurrentTune;
        form.OpenFile(gone);
        Assert.Same(tune, form.CurrentTune);
        Assert.Equal("gone.hre is no longer there", FirstNotice(form).Heading);
        Assert.Contains("Choose another file...", form.Page.Controls.OfType<Button>().Select(b => b.Text));
        Assert.Equal("mytune.hre - Honda ROM Editor", form.Text);

        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "text.hre", "this is not a tune {\n"));
        Assert.Same(tune, form.CurrentTune);
        Assert.Equal("text.hre is not a tune", FirstNotice(form).Heading);

        // Over a ROM file, too.
        form.OpenFile(MiniRomIn(folder));
        var session = form.Session;
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "unknown.hre", "hre = 1\nbase = \"nope\"\nbase_version = 1\n"));
        Assert.Same(session, form.Session);
        Assert.Null(form.CurrentTune);
        Assert.Equal("This version does not have the program unknown.hre is made on", FirstNotice(form).Heading);
        Assert.Equal("mini.bin - Honda ROM Editor", form.Text);
    });

    [Fact]
    public void ExportForAnEcuThatCannotBeBuiltIsRefusedInWords() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain);
        var settings = new AppSettings();
        settings.RememberEcu(path, "c");
        using var form = Window(context, settings);
        form.OpenFile(path);
        Built(form);
        Assert.Equal("c", form.CurrentTune!.EcuId);

        var rom = Path.Combine(folder, "mytune-c.bin");
        Assert.False(form.ExportTo(rom));
        Assert.Equal("Cannot be built for the Board C yet", FirstNotice(form).Heading);
        Assert.False(File.Exists(rom));

        // The command asks for no file name: it says why at once.
        form.RunPageAction(new PageAction("Dismiss", PageCommand.Dismiss));
        Assert.Equal("mytune.hre", form.Page.Page?.Title);
        Assert.False(form.ExportRom());
        Assert.Equal("Cannot be built for the Board C yet", FirstNotice(form).Heading);
        Assert.Empty(Directory.GetFiles(folder, "*.bin"));
    });

    [Fact]
    public void ATablePageOfAReadOnlyTuneSaysWhy() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain);
        var settings = new AppSettings();
        settings.RememberEcu(path, "c");
        using var form = Window(context, settings);
        form.OpenFile(path);
        Built(form);

        Assert.True(form.SelectParam("Fuel Map (Low Cam)"));
        Assert.Equal("Read only while the Board C is picked", FirstNotice(form).Heading);
        Assert.True(form.Page.Grid!.ReadOnly);
        Assert.False(Item(form, "&Change selected cells...").Enabled);
        // The notes can still be written.
        Assert.True(form.ShowNotes());
        Assert.False(form.Page.Notes!.ReadOnly);
    });

    [Fact]
    public void TheFileMenuHasNewTuneAndExport() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        var file = (ToolStripMenuItem)form.MainMenuStrip!.Items[0];
        Assert.Equal(["&New tune", "&Open...", "&Recent files", "&Close", "-", "&Save", "Save &as...", "&Export ROM...", "-", "E&xit"],
            file.DropDownItems.Cast<ToolStripItem>().Select(i => i is ToolStripSeparator ? "-" : i.Text));
        var (newTune, open, export) = (Item(form, "&New tune"), Item(form, "&Open..."), Item(form, "&Export ROM..."));
        Assert.Equal(Keys.Control | Keys.N, newTune.ShortcutKeys);
        Assert.Equal(Keys.Control | Keys.Shift | Keys.E, export.ShortcutKeys);
        Assert.Equal("Start a tune on the program that comes with Honda ROM Editor, with nothing changed", newTune.AccessibleDescription);
        Assert.Equal("Write the ROM of this tune for the ECU that is picked, to put on a chip", export.AccessibleDescription);
        Assert.Equal("Choose a tune or a ROM file to open", open.AccessibleDescription);
        Assert.Equal("Save the changes to the file that is open", Item(form, "&Save").AccessibleDescription);
        Assert.Equal("Save as another file, and go on working in that one", Item(form, "Save &as...").AccessibleDescription);

        Assert.True(newTune.Enabled);
        Assert.False(export.Enabled);
        form.OpenFile(MiniRomIn(folder));
        Assert.False(export.Enabled);

        gate.Hold();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Assert.True(form.IsBuilding);
        Assert.False(export.Enabled);
        Assert.True(Item(form, "&Close").Enabled);
        gate.Release();
        Built(form);
        Assert.True(export.Enabled);

        // Without a program to start on, there is no new tune.
        using var bare = Window(null, new AppSettings());
        Assert.False(Item(bare, "&New tune").Enabled);
        Assert.DoesNotContain(bare.Page.Page!.Blocks.OfType<PageBlock.Actions>().SelectMany(a => a.Items), a => a.Command == PageCommand.NewTune);
        bare.NewTune();
        Assert.Null(bare.CurrentTune);
    });

    [Fact]
    public void ATuneWithoutARomOnScreenOffersNoNotes() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var lost = FakeTuneBuilds.WriteTune(folder, "lost.hre", Plain + "\n[[edit]]\nsymbol = \"no_such_symbol\"\noffset = 0\nvalue = 1\n");
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.OpenFile(lost);
        Built(form);
        Assert.Null(form.CurrentTune!.Shown!.Document);
        Assert.Equal(["Overview", "Features"], Entries(form));
        Assert.False(Item(form, "N&otes").Enabled);
        Assert.False(form.ShowNotes());
        Assert.Equal("Some changed values of this tune do not fit this program", Assert.Single(form.Page.Page!.Blocks.OfType<PageBlock.Notice>(), n => n.Severity == Severity.Problem).Heading);
        // It can still be saved.
        Assert.True(Item(form, "&Save").Enabled);

        // Without the assembler nothing is built: the tune is shown as it is written, and cannot be saved or exported.
        using var unbuilt = Window(context with { Build = null }, new AppSettings { LastEcu = "a" });
        unbuilt.OpenFile(FakeTuneBuilds.WriteTune(folder, "nothing.hre", Plain));
        Assert.False(unbuilt.IsBuilding);
        Assert.Equal(["Overview", "Features"], Entries(unbuilt));
        Assert.Equal("The ROM of this tune cannot be built on this computer", FirstNotice(unbuilt).Heading);
        Assert.False(Item(unbuilt, "&Save").Enabled);
        Assert.False(Item(unbuilt, "&Export ROM...").Enabled);
        Assert.False(Item(unbuilt, "N&otes").Enabled);
    });

    [Fact]
    public void ClosingTheWindowStopsTheBuild() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        var settings = new AppSettings { LastEcu = "a" };
        using var form = Window(context, settings);
        _ = form.Handle;
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        var tune = form.CurrentTune!;
        Assert.True(Directory.Exists(tune.BuildFolder));

        gate.Hold();
        tune.PickEcu("b");
        PumpUntil(() => gate.Started == 2);
        Assert.True(form.IsBuilding);
        form.Close();
        Assert.Null(form.CurrentTune);
        Assert.NotNull(settings.Window);
        PumpUntil(() => gate.Cancelled == 1);
        gate.Release();
        PumpUntil(() => !Directory.Exists(tune.BuildFolder));
        Assert.False(tune.IsBuilding);
    });

    private static ToolStripMenuItem UndoItem(MainForm form) =>
        form.MainMenuStrip!.Items.Cast<ToolStripMenuItem>().SelectMany(t => t.DropDownItems.OfType<ToolStripMenuItem>()).Single(i => i.Text!.StartsWith("&Undo", StringComparison.Ordinal));

    private static Panel Group(MainForm form, string name) => form.Page.Controls.OfType<Panel>().Single(p => p.AccessibleName == name);

    [Fact]
    public void OpeningTheOpenTuneAgainSavesItsChangesBeforeTheFileIsRead() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain);
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        var asked = new List<string>();
        var answer = ChangesAnswer.Save;
        form.AskAboutChanges = name => {
            asked.Add(name);
            return answer;
        };
        form.OpenFile(path);
        Built(form);
        Assert.True(form.CurrentTune!.Shown!.Document!.Apply("Change", [(FakeTuneBuilds.TblFuel, 0x77)]));

        // Picked from the recent files and saved: the tune read again is the one with the change.
        Item(form, "&Recent files").DropDownItems.OfType<ToolStripMenuItem>().Single().PerformClick();
        Built(form);
        Assert.Equal(["mytune.hre"], asked);
        Assert.Contains("symbol = \"tbl_fuel\"", File.ReadAllText(path));
        Assert.Equal(0x77, form.CurrentTune!.Shown!.Document!.Image[FakeTuneBuilds.TblFuel]);
        Assert.False(form.CurrentTune.IsDirty);
        Assert.Equal("mytune.hre - Honda ROM Editor", form.Text);

        // Going back to the changes, the path written in other capitals: the tune stays as it was, with its change.
        var tune = form.CurrentTune;
        var saved = File.ReadAllText(path);
        Assert.True(tune.Shown!.Document!.Apply("Change", [(FakeTuneBuilds.TblFuel + 1, 0x78)]));
        answer = ChangesAnswer.Cancel;
        form.OpenFile(path.ToUpperInvariant());
        Assert.Equal(["mytune.hre", "mytune.hre"], asked);
        Assert.Same(tune, form.CurrentTune);
        Assert.True(tune.IsDirty);
        Assert.Equal(0x78, tune.Shown!.Document!.Image[FakeTuneBuilds.TblFuel + 1]);
        Assert.Equal(saved, File.ReadAllText(path));
        Assert.Equal("mytune.hre (changes not saved) - Honda ROM Editor", form.Text);
    });

    [Fact]
    public void TheKeyboardOnAChoiceStaysInItsOwnOptionWhenABuildEnds() => AppShellTests.OnUiThread(() => {
        var folder = NewFolder();
        var twin = FakeTuneBuilds.MiniBaseWithTwinOptions(folder);
        var context = new TuneContext([twin], FakeTuneBuilds.Ecus, Path.Combine(folder, "builds")) { Build = FakeTuneBuilds.Build(null) };
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        form.Tree.SelectedNode = Entry(form, "Features");
        var tune = form.CurrentTune!;
        var changes = 0;
        tune.TuneChanged += () => changes++;

        // The second option offers a choice of the same text as the first: the keyboard is on that one.
        var factory = Group(form, "Idle routine").Controls.OfType<ThemedRadioButton>().Single(r => r.Text == "Factory");
        Assert.True(factory.Checked);
        factory.Select();
        Settle();
        Assert.True(factory.Focused);

        tune.PickEcu("b");
        PumpUntil(() => !form.IsBuilding && tune.Shown!.EcuId == "b");
        Settle();
        Assert.True(Group(form, "Idle routine").ContainsFocus);
        Assert.False(Group(form, "Datalog protocol").ContainsFocus);
        Assert.Equal(0, changes);
        Assert.Empty(tune.Current.Options);
        Assert.False(tune.IsDirty);
        foreach (var name in (string[])["Datalog protocol", "Idle routine"]) {
            Assert.Equal(["Factory"], Group(form, name).Controls.OfType<ThemedRadioButton>().Where(r => r.Checked).Select(r => r.Text));
        }
    });

    [Fact]
    public void ATableKeepsItsEntryAndTheKeyboardWhenABuildEndsAndUndoStartsAgain() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        Assert.True(form.SelectParam("Fuel Map (Low Cam)"));
        var grid = form.Page.Grid!;
        grid.ClearSelection();
        grid[0, 0].Selected = true;
        grid.NudgeMore(1);
        var value = form.CurrentTune!.Shown!.Document!.Image[FakeTuneBuilds.TblFuel];
        Assert.True(UndoItem(form).Enabled);
        grid.Focus();
        Settle();
        Assert.True(grid.Focused);

        var tune = form.CurrentTune;
        tune.SetFeature("FEATURE_X", false);
        PumpUntil(() => !form.IsBuilding && tune.Shown!.Job.Tune.Equals(tune.Current));
        Settle();
        Assert.Equal("Fuel Map (Low Cam)", Assert.IsType<ParamDef>(form.Tree.SelectedNode?.Tag).Name);
        // The table is that of the new build, with the change in it; what came before the build cannot be taken back.
        Assert.NotSame(grid, form.Page.Grid);
        Assert.True(form.Page.Grid!.Focused);
        Assert.Equal(value, tune.Shown!.Document!.Image[FakeTuneBuilds.TblFuel]);
        Assert.False(UndoItem(form).Enabled);
        Assert.Equal("&Undo", UndoItem(form).Text);
    });

    [Fact]
    public void SavingKeepsTheKeyboardOnTheControlOfThePageItWasOn() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        form.Tree.SelectedNode = Entry(form, "Features");
        Assert.True(form.Page.FocusNamed("Feature X"));
        Settle();

        Item(form, "&Save").PerformClick();
        Settle();
        Assert.Equal("Saved mytune.hre", FirstNotice(form).Heading);
        Assert.True(form.Page.Controls.OfType<ThemedCheckBox>().Single(b => b.Text == "Feature X").Focused);
        Assert.False(form.CurrentTune!.IsDirty);
    });

    [Fact]
    public void ARomFileThatCannotBeOpenedOverATuneOffersAnotherFile() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        var tune = form.CurrentTune;

        form.OpenFile(Path.Combine(folder, "gone.bin"));
        Assert.Same(tune, form.CurrentTune);
        Assert.Equal("gone.bin is no longer there", FirstNotice(form).Heading);
        Assert.Contains("Choose another file...", form.Page.Controls.OfType<Button>().Select(b => b.Text));
    });

    [Fact]
    public void AnExportedRomIsShownAboveThePage() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        form.Tree.SelectedNode = Entry(form, "Features");

        var rom = Path.Combine(folder, "mytune-a.bin");
        Assert.True(form.ExportTo(rom));
        var notice = FirstNotice(form);
        Assert.Equal((Severity.Good, "ROM exported", $"Written to {rom}. It is built for the Board A."), (notice.Severity, notice.Heading, notice.Body));
        Assert.Equal("Features", form.Page.Page?.Title);
    });

    [Fact]
    public void ATuneOpenedBeforeTheWindowIsShownLeavesTheKeyboardInTheList() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        form.Show();
        Settle();
        Assert.False(form.Page.ContainsFocus);
        Assert.True(form.Tree.Focused);
    });

    [Fact]
    public void AProblemThatOnlySaidTheBuildWasRunningGoesWhenItEnds() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        var tune = form.CurrentTune!;

        gate.Hold();
        tune.PickEcu("b");
        PumpUntil(() => gate.Started == 2);
        Assert.False(form.ExportTo(Path.Combine(folder, "mytune-b.bin")));
        Assert.Equal("The ROM of this tune is not ready", FirstNotice(form).Heading);
        gate.Release();
        PumpUntil(() => !form.IsBuilding && tune.Shown!.EcuId == "b");
        Settle();
        Assert.DoesNotContain(form.Page.Page!.Blocks.OfType<PageBlock.Notice>(), n => n.Heading == "The ROM of this tune is not ready");
        Assert.Equal("mytune.hre", form.Page.Page.Title);

        // Another problem stays across a build.
        Assert.False(form.ExportTo(folder));
        Assert.Equal("That is not a file name Windows accepts", FirstNotice(form).Heading);
        tune.PickEcu("a");
        PumpUntil(() => !form.IsBuilding && tune.Shown!.EcuId == "a");
        Settle();
        Assert.Equal("That is not a file name Windows accepts", FirstNotice(form).Heading);
    });

    [Fact]
    public void ClosingTheWindowWithAnUnsavedTuneAsksFirst() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain);
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        _ = form.Handle;
        var asked = new List<string>();
        var answer = ChangesAnswer.Cancel;
        form.AskAboutChanges = name => {
            asked.Add(name);
            return answer;
        };
        form.OpenFile(path);
        Built(form);
        var tune = form.CurrentTune!;
        Assert.True(tune.Shown!.Document!.Apply("Change", [(FakeTuneBuilds.TblFuel, 0x77)]));

        form.Close();
        Assert.Equal(["mytune.hre"], asked);
        Assert.False(form.IsDisposed);
        Assert.Same(tune, form.CurrentTune);
        Assert.True(tune.IsDirty);
        Assert.True(Directory.Exists(tune.BuildFolder));

        answer = ChangesAnswer.Discard;
        form.Close();
        Assert.Equal(["mytune.hre", "mytune.hre"], asked);
        Assert.Null(form.CurrentTune);
        PumpUntil(() => !Directory.Exists(tune.BuildFolder));
        Assert.Equal(Plain, File.ReadAllText(path));
    });

    [Fact]
    public void SaveWritesToTheOpenFileAndANewTuneGoesToSaveAs() => AppShellTests.OnUiThread(() => {
        // The dialog of Save as has no stand-in in the tests: what is checked is where Save goes.
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        Assert.Null(form.SaveTarget);
        Assert.False(form.Save());

        form.NewTune();
        Built(form);
        Assert.Null(form.SaveTarget);
        var path = Path.Combine(folder, "fresh.hre");
        Assert.True(form.SaveTo(path));
        Assert.Equal(path, form.SaveTarget);
        Assert.True(form.Save());

        var bin = MiniRomIn(folder);
        form.OpenFile(bin);
        Assert.Equal(bin, form.SaveTarget);
    });

    [Fact]
    public void NothingOfATuneThatWasLeftReachesTheWindow() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        gate.Hold();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "first.hre", Plain));
        PumpUntil(() => gate.Started == 1);
        var left = form.CurrentTune!;

        var second = FakeTuneBuilds.WriteTune(folder, "second.hre", Plain);
        form.OpenFile(second);
        PumpUntil(() => gate.Started == 2);
        gate.Release();
        Built(form);
        PumpUntil(() => !Directory.Exists(left.BuildFolder));
        Settle();
        Assert.Equal(second, form.CurrentTune!.Path);
        Assert.Equal("second.hre - Honda ROM Editor", form.Text);
        Assert.Equal("second.hre", form.Page.Page?.Title);
        Assert.Equal(["second.hre", "minibase program"], form.StatusTexts);
        Assert.Null(left.Shown);
    });

    [AssemblerFact]
    public void TheMiniBaseTuneOpensBuildsAndExportsInTheWindow() => AppShellTests.OnUiThread(() => {
        var folder = NewFolder();
        var context = new TuneContext([FakeTuneBuilds.MiniBase], [FakeTuneBuilds.EcuA, FakeTuneBuilds.EcuB], Path.Combine(folder, "builds")) {
            Build = TuneContext.With(Tools.Assembler!),
        };
        var path = FakeTuneBuilds.WriteTune(folder, "real.hre", Plain + "\n[[edit]]\nsymbol = \"tbl_fuel\"\noffset = 4\nvalue = 99\n");
        using var form = Window(context, new AppSettings { LastEcu = "b" });
        form.OpenFile(path);
        Built(form);
        var tune = form.CurrentTune!;
        Assert.Null(tune.BuildFailure);
        Assert.Equal("b", tune.Shown!.EcuId);

        Assert.True(form.SelectParam("Fuel Map (Low Cam)"));
        var grid = form.Page.Grid!;
        grid.ClearSelection();
        grid[0, 0].Selected = true;
        grid.NudgeMore(1);
        Assert.True(tune.IsDirty);

        var rom = Path.Combine(folder, tune.ExportName);
        Assert.Equal("real-b.bin", tune.ExportName);
        Assert.True(form.ExportTo(rom));
        // Away from the window's thread, which is not pumped while it waits.
        var expected = Task.Run(() => TuneBuilder.BuildAsync(FakeTuneBuilds.MiniBase, tune.Current, "b", Tools.Assembler!, Path.Combine(folder, "library"))).WaitAsync(TimeSpan.FromMinutes(1)).GetAwaiter().GetResult();
        Assert.True(expected.Succeeded);
        Assert.Equal(expected.Image!.ToArray(), File.ReadAllBytes(rom));
        Assert.Equal(99, File.ReadAllBytes(rom)[0x104]);
    });
}
