using System.Drawing;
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
[Collection(ShownWindows.Name)]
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
            DoEvents();
            Thread.Sleep(10);
        }
    }

    /// <summary>
    /// Lets the window handle the messages waiting for it. A message loop run outside
    /// <see cref="Application.Run()"/> leaves the thread with the context it had before, which runs what
    /// is posted to it on the thread pool; the window's context is put back, so that the builds of a
    /// tune opened afterwards come back to the window's thread, as they do in the program.
    /// </summary>
    private static void DoEvents() {
        Application.DoEvents();
        if (SynchronizationContext.Current is not WindowsFormsSynchronizationContext) SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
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
        for (var i = 0; i < 10; i++) DoEvents();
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
        Assert.Equal(["&New tune", "Make a &tune from this ROM", "&Open...", "&Recent files", "&Close", "-", "&Save", "Save &as...", "&Export ROM...", "-", "E&xit"],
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

    [OtherPathFact(OtherPath.Junction)]
    public void TheOpenTuneReachedThroughAJunctionIsTheOpenTune() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var tunes = Path.Combine(folder, "tunes");
        Directory.CreateDirectory(tunes);
        var path = FakeTuneBuilds.WriteTune(tunes, "mytune.hre", Plain);
        var other = FileIdentityTests.Make(OtherPath.Junction, path)!;
        try {
            using var form = Window(context, new AppSettings { LastEcu = "a" });
            form.AskAboutChanges = _ => ChangesAnswer.Save;
            form.OpenFile(path);
            Built(form);
            Assert.True(form.CurrentTune!.Shown!.Document!.Apply("Change", [(FakeTuneBuilds.TblFuel, 0x77)]));

            // The same file by another path: saved before it is read, so the tune read again has the change.
            form.OpenFile(other);
            Built(form);
            Assert.Equal(0x77, form.CurrentTune!.Shown!.Document!.Image[FakeTuneBuilds.TblFuel]);
            Assert.False(form.CurrentTune.IsDirty);
        } finally {
            FileIdentityTests.DeleteJunction(tunes);
        }
    });

    [Fact]
    public void TheKeyboardOnAChoiceStaysInItsOwnOptionWhenABuildEnds()=> AppShellTests.OnUiThread(() => {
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
        grid.Select();
        Settle();
        Assert.True(HasKeyboard(form, grid));

        var tune = form.CurrentTune;
        tune.SetFeature("FEATURE_X", false);
        PumpUntil(() => !form.IsBuilding && tune.Shown!.Job.Tune.Equals(tune.Current));
        Settle();
        Assert.Equal("Fuel Map (Low Cam)", Assert.IsType<ParamDef>(form.Tree.SelectedNode?.Tag).Name);
        // The table is that of the new build, with the change in it; what came before the build cannot be taken back.
        Assert.NotSame(grid, form.Page.Grid);
        Assert.True(HasKeyboard(form, form.Page.Grid!));
        Assert.Equal(value, tune.Shown!.Document!.Image[FakeTuneBuilds.TblFuel]);
        Assert.False(UndoItem(form).Enabled);
        Assert.Equal("&Undo", UndoItem(form).Text);
    });

    [Fact]
    public void ATableStaysWhereItWasScrolledToWithItsSelectionWhenABuildEnds() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.ClientSize = new Size(form.ClientSize.Width, 260);
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        Assert.True(form.SelectParam("Fuel Map (Low Cam)"));
        var grid = form.Page.Grid!;
        grid.CurrentCell = grid[1, 1];
        grid[2, 1].Selected = true;
        grid.Focus();
        Settle();
        // Scrolled down to just above the cells, which are all still in view.
        form.Page.AutoScrollPosition = new Point(0, grid.Top - form.Page.AutoScrollPosition.Y - 4);
        Settle();
        var scrolled = -form.Page.AutoScrollPosition.Y;
        Assert.True(scrolled > 0, "the page should scroll in a window this low");

        var tune = form.CurrentTune!;
        tune.SetFeature("FEATURE_X", false);
        PumpUntil(() => !form.IsBuilding && tune.Shown!.Job.Tune.Equals(tune.Current));
        Settle();
        var now = form.Page.Grid!;
        Assert.NotSame(grid, now);
        Assert.Equal(scrolled, -form.Page.AutoScrollPosition.Y);
        Assert.Equal([new CellRef(1, 1), new CellRef(1, 2)], now.SelectedRefs);
        Assert.Equal(new Point(1, 1), now.CurrentCellAddress);
        Assert.True(now.Focused);

        // Another entry, and back: that page starts at the top, with the first cell chosen, as any page does.
        form.Tree.SelectedNode = Entry(form, "Features");
        Assert.True(form.SelectParam("Fuel Map (Low Cam)"));
        Assert.Equal(0, form.Page.AutoScrollPosition.Y);
        Assert.Equal(new Point(0, 0), form.Page.Grid!.CurrentCellAddress);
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
        Assert.Equal((Severity.Good, "ROM exported", $"Written to {rom}. It is built for the Board A. Not run on a real engine computer yet."), (notice.Severity, notice.Heading, notice.Body));
        Assert.Equal("Features", form.Page.Page?.Title);

        // Board B was run on a real engine computer: nothing more is said.
        form.PickEcu("b");
        BuiltFor(form, "b");
        var tested = Path.Combine(folder, "mytune-b.bin");
        Assert.True(form.ExportTo(tested));
        Assert.Equal($"Written to {tested}. It is built for the Board B.", FirstNotice(form).Body);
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

    /// <summary>The texts of the selector's items, as a screen reader reads them.</summary>
    private static List<string> EcuTexts(MainForm form) => [.. form.EcuList.Items.Cast<object>().Select(i => form.EcuList.GetItemText(i) ?? "")];

    /// <summary>Waits until the ROM of the open tune is built for the ECU and on screen, from the tune as it is now.</summary>
    private static void BuiltFor(MainForm form, string ecuId) =>
        PumpUntil(() => !form.IsBuilding && form.CurrentTune?.Shown is { } shown && shown.EcuId == ecuId && shown.Job.Tune.Equals(form.CurrentTune.Current));

    /// <summary>A key as the window gets it before any control does.</summary>
    private static void Press(MainForm form, Keys keys) {
        var message = Message.Create(form.Handle, 0x0100, (nint)(keys & Keys.KeyCode), 0);
        object[] args = [message, keys];
        Assert.True((bool)typeof(MainForm).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, args)!);
        Settle();
    }

    [Fact]
    public void TheEcuSelectorIsBesideTheFileNameAndListsEveryEcu() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        Assert.False(form.TuneBar.Visible);
        var picked = new List<string>();
        form.EcuList.Picked += picked.Add;

        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Settle();
        Assert.True(form.TuneBar.Visible);
        Assert.Equal("Tune", form.TuneBar.AccessibleName);
        Assert.Equal(AccessibleRole.Grouping, form.TuneBar.AccessibleRole);
        Assert.Equal([form.TuneFileLabel, form.EcuLabel, form.EcuList, form.FitLabel, form.UntestedLabel, form.BuildLabel], form.TuneBar.Controls.Cast<Control>());
        Assert.Equal("mytune.hre", form.TuneFileLabel.Text);
        Assert.Equal("Tune: mytune.hre", form.TuneFileLabel.AccessibleName);
        Assert.Equal([
            "Board A - Fits. Not run on a real engine computer yet.",
            "Board B - Fits, with open points",
            "Board C - Cannot be built yet. Not run on a real engine computer yet.",
        ], EcuTexts(form));
        Assert.Equal("a", form.EcuList.SelectedId);
        // As wide as its widest ECU, with the button that opens it.
        Assert.True(form.EcuList.Width > TextRenderer.MeasureText("Board C - Cannot be built yet", form.EcuList.Font).Width + form.EcuList.Font.Height);
        // Under the menu, above the list and the page.
        var split = form.Tree.Parent!.Parent!;
        Assert.True(form.TuneBar.Top >= form.MainMenuStrip!.Bottom && form.TuneBar.Bottom <= split.Top);
        Built(form);
        Assert.True(form.TuneBar.Visible);
        // Filling the list and bringing it up to date is not a pick.
        Assert.Empty(picked);

        // The ROM file's window has no such row.
        form.OpenFile(MiniRomIn(folder));
        Settle();
        Assert.False(form.TuneBar.Visible);
        Assert.Equal(form.MainMenuStrip.Bottom, split.Top);
    });

    [Fact]
    public void TheBarHoldsAllItSaysAtTwiceTheTextSize() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a", TextZoom = AppSettings.LargestZoom });
        form.Show();
        gate.Hold();
        // Board A: nobody has run a tune on it, so the bar says that too.
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Settle();

        // The file, the ECU, the list, the state, that it is not run yet and the build: each whole, none over another, the row as tall as they need.
        void HoldsAll() {
            var parts = form.TuneBar.Controls.Cast<Control>().ToList();
            Assert.All(parts, part => Assert.True(part.Visible, part.Name));
            Assert.All(parts, part => Assert.True(form.TuneBar.ClientRectangle.Contains(part.Bounds), $"`{part.Name}` is cut off"));
            Assert.All(parts.OfType<Label>(), label => Assert.True(label.Width >= label.PreferredWidth && label.Height >= label.PreferredHeight, $"`{label.Text}` is cut off"));
            Assert.All(parts.SelectMany((a, i) => parts.Skip(i + 1).Select(b => (a, b))), pair =>
                Assert.False(pair.a.Bounds.IntersectsWith(pair.b.Bounds), $"`{pair.a.Name}` and `{pair.b.Name}` overlap"));
            Assert.True(form.EcuList.Width > TextRenderer.MeasureText("Board B - Fits, with open points", form.EcuList.Font).Width + form.EcuList.Font.Height);
            Assert.True(form.TuneBar.Bottom <= form.Tree.Parent!.Parent!.Top);
        }
        HoldsAll();
        gate.Release();
        BuiltFor(form, "a");

        // The longest state, of the ECU that cannot be built, with that nobody has run it and the build of the ECU it is shown as.
        gate.Hold();
        form.PickEcu("b");
        form.PickEcu("c");
        Settle();
        Assert.Equal("Cannot be built yet", form.FitLabel.Text);
        Assert.Equal("Building the ROM for the Board A...", form.BuildLabel.Text);
        HoldsAll();
        gate.Release();
        BuiltFor(form, "a");
    });

    [Fact]
    public void PickingAnEcuThatCannotBeBuiltWhileAFeatureIsBuiltSaysTheBuild() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        var told = new List<string>();
        form.Announced += told.Add;
        var tune = form.CurrentTune!;

        // A feature switched, and at once an ECU that cannot be built: the ROM of the feature is being built for the Board A.
        gate.Hold();
        tune.SetFeature("FEATURE_X", false);
        form.PickEcu("c");
        Assert.True(form.IsBuilding);
        Assert.Equal([Details.BuildingTold(tune)], told);
        Assert.Equal("Building the ROM for the Board A. Not run on a real engine computer yet.", told[0]);

        // Once it is on screen, that is said.
        gate.Release();
        BuiltFor(form, "a");
        Settle();
        Assert.Equal([Details.BuildingTold(tune), Details.ShownTold(tune)], told);
        Assert.StartsWith("Cannot be built for the Board C yet.", told[1]);
    });

    [Fact]
    public void PickingAnEcuRebuildsAtOnceWithoutAskingAndKeepsTheTuneSaved() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain);
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.AskAboutChanges = name => throw new Xunit.Sdk.XunitException($"asked about the changes to {name}");
        form.OpenFile(path);
        Built(form);
        var builds = gate.Started;

        form.PickEcu("b");
        Assert.True(form.IsBuilding);
        Assert.Equal("b", form.CurrentTune!.EcuId);
        Assert.Equal("b", form.EcuList.SelectedId);
        Assert.Equal("mytune.hre - Honda ROM Editor", form.Text);
        BuiltFor(form, "b");
        Assert.Equal(builds + 1, gate.Started);
        Assert.Equal(0x22, form.CurrentTune.Shown!.Document!.Image[FakeTuneBuilds.EcuByte]);
        Assert.Equal("Fits the Board B, with open points", FirstNotice(form).Heading);
        Assert.False(form.CurrentTune.IsDirty);
        Assert.Equal("mytune.hre - Honda ROM Editor", form.Text);
        Assert.Equal(Plain, File.ReadAllText(path));
    });

    [Fact]
    public void TheStateOfTheEcuIsSaidInWordsNotOnlyInColour() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);

        foreach (var (ecu, state, words, severity) in new[] {
            ("a", "Fits", "Fits. Not run on a real engine computer yet.", Severity.Good),
            ("b", "Fits, with open points", "Fits, with open points", Severity.Warning),
            ("c", "Cannot be built yet", "Cannot be built yet. Not run on a real engine computer yet.", Severity.Problem),
        }) {
            form.PickEcu(ecu);
            // The state alone is in its colour; a screen reader hears the whole line.
            Assert.Equal(state, form.FitLabel.Text);
            Assert.Equal($"State: {words}", form.FitLabel.AccessibleName);
            // The colour and the symbol come with the words, never in their place.
            Assert.Equal(DarkTheme.SeverityColor(severity), form.FitLabel.ForeColor);
            Assert.Equal(Glyphs.Family is not null, form.FitLabel.Image is not null);
            BuiltFor(form, ecu == "c" ? "a" : ecu);
            Assert.Equal(state, form.FitLabel.Text);
        }
    });

    [Fact]
    public void TheSelectorIsReachedFromTheKeyboard() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        Assert.True(form.EcuLabel.UseMnemonic);
        Assert.Contains("&U", form.EcuLabel.Text);
        Assert.Same(form.TuneBar, form.EcuLabel.Parent);
        Assert.Same(form.TuneBar, form.EcuList.Parent);
        Assert.Equal(form.EcuLabel.TabIndex + 1, form.EcuList.TabIndex);
        Assert.True(form.EcuList.TabStop);
        // The bar comes first in the order of Tab, as it comes first on the screen.
        Assert.Equal(0, form.TuneBar.TabIndex);
        Assert.Equal(ComboBoxStyle.DropDownList, form.EcuList.DropDownStyle);
        Assert.Equal("ECU", form.EcuList.AccessibleName);
        Assert.Equal("The engine computer this tune is built for. Picking another builds the ROM again; the tune itself does not change.", form.EcuList.AccessibleDescription);

        form.OpenFile(MiniRomIn(folder));
        Assert.Equal([form.Tree, form.Page], form.F6Order);
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Assert.Equal([form.Tree, form.Page, form.EcuList], form.F6Order);
        Built(form);

        // F6 goes round the list, the page and the selector; Shift+F6 the other way.
        form.Show();
        form.Tree.Select();
        Settle();
        Press(form, Keys.F6);
        Assert.True(form.Page.ContainsFocus);
        Press(form, Keys.F6);
        Assert.True(form.EcuList.Focused);
        Press(form, Keys.F6);
        Assert.True(form.Tree.Focused);
        Press(form, Keys.Shift | Keys.F6);
        Assert.True(form.EcuList.Focused);
        Press(form, Keys.Shift | Keys.F6);
        Assert.True(form.Page.ContainsFocus);
    });

    [Fact]
    public void TheBarSaysWhenTheRomIsBeingBuilt() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        Assert.False(form.BuildLabel.Visible);

        gate.Hold();
        form.PickEcu("b");
        Assert.True(form.BuildLabel.Visible);
        Assert.Equal("Building the ROM for the Board B...", form.BuildLabel.Text);
        gate.Release();
        BuiltFor(form, "b");
        Assert.False(form.BuildLabel.Visible);
    });

    [Fact]
    public void TheEcuPickedIsRememberedForTheTune() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain);
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.OpenFile(path);
        Built(form);
        form.PickEcu("b");
        BuiltFor(form, "b");
        Assert.True(form.CloseRom());

        form.OpenFile(path);
        Assert.Equal("b", form.CurrentTune!.EcuId);
        Assert.Equal("b", form.EcuList.SelectedId);
        BuiltFor(form, "b");

        // A tune never opened before starts on the ECU picked last.
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "other.hre", Plain));
        Assert.Equal("b", form.CurrentTune!.EcuId);
        Assert.Equal("b", form.EcuList.SelectedId);
    });

    [Fact]
    public void TheFirstTimeTheWindowAsksForTheEcuOnTheFirstPage() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var settings = new AppSettings();
        using var form = Window(context, settings);
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        // Filling the selector answers nothing: the question stays until the user picks.
        Assert.True(form.CurrentTune!.FirstEcuChoice);
        Assert.Equal("a", form.EcuList.SelectedId);
        Assert.Null(settings.LastEcu);
        Assert.Contains(form.Page.Page!.Blocks.OfType<PageBlock.Notice>(), n => n.Heading == "Which ECU will this tune go into?");

        form.PickEcu("b");
        Assert.DoesNotContain(form.Page.Page!.Blocks.OfType<PageBlock.Notice>(), n => n.Heading == "Which ECU will this tune go into?");
        Assert.Equal("b", settings.LastEcu);
        BuiltFor(form, "b");
        Assert.DoesNotContain(form.Page.Page!.Blocks.OfType<PageBlock.Notice>(), n => n.Heading == "Which ECU will this tune go into?");
    });

    [Fact]
    public void SwitchingTheEcuDuringABuildLosesNoEdit() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        Assert.True(form.SelectParam("Fuel Map (Low Cam)"));
        var tune = form.CurrentTune!;

        gate.Hold();
        form.PickEcu("b");
        PumpUntil(() => gate.Started == 2);
        // The table of the ROM still on screen is changed while the new one is built.
        var grid = form.Page.Grid!;
        Assert.False(grid.ReadOnly);
        grid.ClearSelection();
        grid[0, 0].Selected = true;
        grid.NudgeMore(1);
        var value = tune.Shown!.Document!.Image[FakeTuneBuilds.TblFuel];
        Assert.NotEqual(0x40, value);
        Assert.True(tune.IsDirty);

        gate.Release();
        BuiltFor(form, "b");
        Assert.Equal(value, tune.Shown!.Document!.Image[FakeTuneBuilds.TblFuel]);
        Assert.Contains(tune.Current.Overlay.Edits, e => e.Symbol == "tbl_fuel");
        Assert.NotSame(grid, form.Page.Grid);
        Assert.Same(tune.Shown.Document, form.Page.Grid!.Document);
        Assert.Equal("mytune.hre (changes not saved) - Honda ROM Editor", form.Text);
    });

    [Fact]
    public void PickingAndPickingBackLeavesTheTuneFileAsItWas() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain);
        var bytes = File.ReadAllBytes(path);
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.OpenFile(path);
        Built(form);
        var first = form.CurrentTune!.Shown!.Document!.Image.ToArray();

        form.PickEcu("b");
        BuiltFor(form, "b");
        form.PickEcu("a");
        BuiltFor(form, "a");
        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.False(form.CurrentTune.IsDirty);
        Assert.Equal("mytune.hre - Honda ROM Editor", form.Text);
        Assert.Equal(first, form.CurrentTune.Shown!.Document!.Image.ToArray());
    });

    [Fact]
    public void TheKeyboardStaysInTheSelectorWhenTheRomIsBuiltAgain() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        form.EcuList.Select();
        Settle();
        Assert.True(form.EcuList.Focused);

        form.PickEcu("b");
        BuiltFor(form, "b");
        Settle();
        Assert.True(form.EcuList.Focused);
        Assert.Equal("b", form.EcuList.SelectedId);
    });

    /// <summary>A key pressed in the selector, as Windows gives it to the list when it has the keyboard.</summary>
    private static void KeyInList(EcuSelector list, Keys key) {
        var message = Message.Create(list.Handle, 0x0100, (nint)key, 0);
        typeof(Control).GetMethod("WndProc", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(list, [message]);
    }

    [Fact]
    public void ArrowKeysInTheClosedListBuildOnlyForTheEcuTheyStopOn() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        var list = form.EcuList;
        // Long enough for the build of another change to end in between.
        list.SettleTime = TimeSpan.FromSeconds(2);
        var picked = new List<string>();
        list.Picked += picked.Add;
        list.Select();
        Settle();
        Assert.True(list.Focused);

        // Down twice and up once: each ECU is shown, and read, as it is reached; none is built for yet.
        KeyInList(list, Keys.Down);
        Assert.Equal("b", list.SelectedId);
        KeyInList(list, Keys.Down);
        Assert.Equal("c", list.SelectedId);
        KeyInList(list, Keys.Up);
        Assert.Equal("b", list.SelectedId);
        Assert.Empty(picked);
        Assert.Equal("a", form.CurrentTune!.EcuId);
        // The list is brought up to date meanwhile (a build of another change ending): it stays where the keys left it.
        form.CurrentTune.SetFeature("FEATURE_X", false);
        PumpUntil(() => !form.IsBuilding);
        Assert.Equal("b", list.SelectedId);
        Assert.Empty(picked);
        var builds = gate.Started;

        // Once the keys stop, the ECU they stopped on is picked, once.
        PumpUntil(() => picked.Count > 0);
        Assert.Equal(["b"], picked);
        Assert.Equal("b", form.CurrentTune.EcuId);
        PumpUntil(() => !form.IsBuilding);
        Assert.Equal(builds + 1, gate.Started);

        // Enter picks at once the ECU reached, as leaving the list does; nothing is picked again afterwards.
        list.SettleTime = TimeSpan.FromMilliseconds(300);
        KeyInList(list, Keys.Up);
        KeyInList(list, Keys.Return);
        Assert.Equal(["b", "a"], picked);
        KeyInList(list, Keys.Down);
        form.Tree.Select();
        Settle();
        Assert.Equal(["b", "a", "b"], picked);
        Thread.Sleep(400);
        Settle();
        Assert.Equal(["b", "a", "b"], picked);
    });

    [Fact]
    public void AnEcuChosenInTheOpenListIsPickedAtOnce() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        var list = form.EcuList;
        var picked = new List<string>();
        list.Picked += picked.Add;

        // A click in the open list: the choice is told without a key being pressed.
        list.SelectedIndex = 1;
        typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(list, [EventArgs.Empty]);
        Assert.Equal(["b"], picked);
    });

    [Fact]
    public void AnEcuTheKeysWereOnIsNotPickedForTheNextTune() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var settings = new AppSettings { LastEcu = "a" };
        using var form = Window(context, settings);
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "first.hre", Plain));
        Built(form);
        var list = form.EcuList;
        list.SettleTime = TimeSpan.FromMilliseconds(300);
        var picked = new List<string>();
        list.Picked += picked.Add;
        list.Select();
        Settle();

        // Down in the closed list, then another tune before the keys have rested.
        KeyInList(list, Keys.Down);
        Assert.Equal("b", list.SelectedId);
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "second.hre", Plain));
        Assert.Equal("a", list.SelectedId);
        Thread.Sleep(450);
        Settle();
        Assert.Empty(picked);
        Assert.Equal("a", form.CurrentTune!.EcuId);
        Assert.Equal("a", settings.LastEcu);

        // Closing the tune drops it too: nothing is picked once the next one is open.
        Built(form);
        list.Select();
        Settle();
        KeyInList(list, Keys.Down);
        Assert.True(form.CloseRom());
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "third.hre", Plain));
        Thread.Sleep(450);
        Settle();
        Assert.Empty(picked);
        Assert.Equal("a", form.CurrentTune!.EcuId);
    });

    [Fact]
    public void OpeningTheListDropsTheEcuTheKeysWereOn() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        var list = form.EcuList;
        list.SettleTime = TimeSpan.FromMilliseconds(300);
        var picked = new List<string>();
        list.Picked += picked.Add;
        list.Select();
        Settle();

        KeyInList(list, Keys.Down);
        // The list opens, as Alt+Down opens it: the user is choosing there now.
        typeof(ComboBox).GetMethod("OnDropDown", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(list, [EventArgs.Empty]);
        Thread.Sleep(450);
        Settle();
        Assert.Empty(picked);
        Assert.Equal("a", form.CurrentTune!.EcuId);
    });

    [Fact]
    public void ALetterInTheClosedListStepsAsAnArrowKeyDoes() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        var list = form.EcuList;
        list.SettleTime = TimeSpan.FromMilliseconds(300);
        var picked = new List<string>();
        list.Picked += picked.Add;
        list.Select();
        Settle();

        // Every ECU's name starts with "Board": each B steps to the next, as Windows gives letters, as characters.
        var wndProc = typeof(Control).GetMethod("WndProc", BindingFlags.Instance | BindingFlags.NonPublic)!;
        wndProc.Invoke(list, [Message.Create(list.Handle, 0x0102, 'B', 0)]);
        Assert.Equal("b", list.SelectedId);
        wndProc.Invoke(list, [Message.Create(list.Handle, 0x0102, 'B', 0)]);
        Assert.Equal("c", list.SelectedId);
        Assert.Empty(picked);
        PumpUntil(() => picked.Count > 0);
        Assert.Equal(["c"], picked);
    });

    [Fact]
    public void TheKeyboardIsNotLostWhenTheNoticeThatHadItGoes()=> AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        var tune = form.CurrentTune!;

        // The refusal while the ROM is built has the keyboard, and goes when the build ends.
        gate.Hold();
        tune.PickEcu("b");
        PumpUntil(() => gate.Started == 2);
        Assert.False(form.ExportTo(Path.Combine(folder, "mytune-b.bin")));
        Settle();
        Assert.True(form.Page.Controls.OfType<Button>().Single(b => b.Text == "Dismiss").Focused);
        gate.Release();
        BuiltFor(form, "b");
        Settle();
        Assert.DoesNotContain(form.Page.Page!.Blocks.OfType<PageBlock.Notice>(), n => n.Heading == "The ROM of this tune is not ready");
        var first = form.Page.Controls.Cast<Control>().Where(c => c.TabStop && c.CanSelect).OrderBy(c => c.TabIndex).First();
        Assert.True(first.Focused, $"the keyboard is not on `{first.AccessibleName ?? first.Text}`, the first thing on the page");

        // A refusal whose button is pressed and gives way to the notice of the export.
        Assert.False(form.ExportTo(folder));
        Settle();
        Assert.True(form.Page.Controls.OfType<Button>().Single(b => b.Text == "Export again...").Focused);
        Assert.True(form.ExportTo(Path.Combine(folder, "mytune-b.bin")));
        Settle();
        Assert.Equal("ROM exported", FirstNotice(form).Heading);
        Assert.True(form.Page.Controls.OfType<Button>().Single(b => b.Text == "Dismiss").Focused);
    });

    [Fact]
    public void TheNoticeOfAnExportGoesWhenTheTuneOrTheEcuChanges() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        static bool Exported(MainForm form) => form.Page.Page!.Blocks.OfType<PageBlock.Notice>().Any(n => n.Heading == "ROM exported");

        // Another ECU: the ROM written is not the one for it.
        Assert.True(form.ExportTo(Path.Combine(folder, "mytune-a.bin")));
        Assert.True(Exported(form));
        form.PickEcu("b");
        Assert.False(Exported(form));
        BuiltFor(form, "b");
        Assert.False(Exported(form));

        // A change of the tune: the ROM written no longer holds it.
        Assert.True(form.SelectParam("Fuel Map (Low Cam)"));
        Assert.True(form.ExportTo(Path.Combine(folder, "mytune-b.bin")));
        Assert.True(Exported(form));
        var grid = form.Page.Grid!;
        grid.ClearSelection();
        grid[0, 0].Selected = true;
        grid.NudgeMore(1);
        Assert.False(Exported(form));
        Assert.Same(grid, form.Page.Grid);
    });

    /// <summary>The heights of the selector's items, as the selector measures them for the open list.</summary>
    private static List<int> ItemHeights(EcuSelector list) {
        using var g = list.CreateGraphics();
        var measure = typeof(ComboBox).GetMethod("OnMeasureItem", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return [.. Enumerable.Range(0, list.Items.Count).Select(i => {
            var e = new MeasureItemEventArgs(g, i, list.ItemHeight);
            measure.Invoke(list, [e]);
            return e.ItemHeight;
        })];
    }

    [Fact]
    public void TheOpenListIsTallEnoughForEveryEcuAtAnyTextSize() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        var list = form.EcuList;
        var heights = ItemHeights(list);
        Assert.Equal(3, heights.Count);
        // An ECU nobody has run a tune on takes two lines, a tested one one.
        Assert.True(heights[0] > heights[1]);
        Assert.True(list.DropDownHeight >= heights.Sum(), $"{list.DropDownHeight} for items {string.Join(" + ", heights)}");
        var before = list.DropDownHeight;

        using var larger = new Font(list.Font.FontFamily, list.Font.SizeInPoints * 2);
        list.Font = larger;
        heights = ItemHeights(list);
        Assert.True(list.DropDownHeight > before);
        Assert.True(list.DropDownHeight >= heights.Sum(), $"{list.DropDownHeight} for items {string.Join(" + ", heights)}");
    });

    /// <summary>Every colour a picture holds.</summary>
    private static HashSet<int> Colours(Bitmap picture) {
        var found = new HashSet<int>();
        for (var y = 0; y < picture.Height; y++) {
            for (var x = 0; x < picture.Width; x++) found.Add(picture.GetPixel(x, y).ToArgb());
        }
        return found;
    }

    [Fact]
    public void AHighlightedEcuIsDrawnInTheColourOfHighlightedText() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        var list = form.EcuList;
        var draw = typeof(ComboBox).GetMethod("OnDrawItem", BindingFlags.Instance | BindingFlags.NonPublic)!;
        // Board C: cannot be built, and nobody has run it, so its symbol is in the colour of a problem and its second line dimmed.
        var index = 2;
        var size = new Size(list.DropDownWidth, ItemHeights(list)[index]);
        Bitmap Drawn(DrawItemState state) {
            var picture = new Bitmap(size.Width, size.Height);
            using var g = Graphics.FromImage(picture);
            draw.Invoke(list, [new DrawItemEventArgs(g, list.Font, new Rectangle(Point.Empty, size), index, state)]);
            return picture;
        }
        var dim = DarkTheme.TextDim.ToArgb();
        using var plain = Drawn(DrawItemState.None);
        using var highlighted = Drawn(DrawItemState.Selected);
        var (plainColours, highlightedColours) = (Colours(plain), Colours(highlighted));
        Assert.Contains(dim, plainColours);
        Assert.DoesNotContain(dim, highlightedColours);
        if (Glyphs.Family is not null) {
            // The symbol is smoothed at its edges: its colour is looked for nearly, not exactly.
            static bool Near(int argb, Color wanted) {
                var c = Color.FromArgb(argb);
                return Math.Abs(c.R - wanted.R) + Math.Abs(c.G - wanted.G) + Math.Abs(c.B - wanted.B) < 60;
            }
            var bad = DarkTheme.SeverityColor(Severity.Problem);
            Assert.Contains(plainColours, c => Near(c, bad));
            Assert.DoesNotContain(highlightedColours, c => Near(c, bad));
        }
        Assert.Contains(DarkTheme.SelectionText.ToArgb(), highlightedColours);
    });

    [Fact]
    public void TheBarSaysAnUntestedEcuInPlainTextApartFromItsState() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);

        // Board A fits, and nobody has run a tune on it: the state in green, the rest in the colour of text.
        Assert.Equal("Fits", form.FitLabel.Text);
        Assert.Equal(DarkTheme.SeverityColor(Severity.Good), form.FitLabel.ForeColor);
        Assert.Equal("State: Fits. Not run on a real engine computer yet.", form.FitLabel.AccessibleName);
        Assert.True(form.UntestedLabel.Visible);
        Assert.Equal(Details.Untested, form.UntestedLabel.Text);
        Assert.Equal(Details.Untested, form.UntestedLabel.AccessibleName);
        Assert.Equal(DarkTheme.Text, form.UntestedLabel.ForeColor);
        Assert.Null(form.UntestedLabel.Image);
        Assert.Equal(form.FitLabel.TabIndex + 1, form.UntestedLabel.TabIndex);

        // Board B was run on a real engine computer: nothing more is said.
        form.PickEcu("b");
        Assert.False(form.UntestedLabel.Visible);
        BuiltFor(form, "b");
        Assert.False(form.UntestedLabel.Visible);
        Assert.Equal("Fits, with open points", form.FitLabel.Text);
    });

    [Fact]
    public void TheBarsFileNameFollowsSaveAs() => AppShellTests.OnUiThread(() => {
        // The dialog of Save as has no stand-in in the tests: the save it ends in is made directly.
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        Assert.Equal("mytune.hre", form.TuneFileLabel.Text);

        Assert.True(form.SaveTo(Path.Combine(folder, "renamed.hre")));
        Assert.Equal("renamed.hre", form.TuneFileLabel.Text);
        Assert.Equal("Tune: renamed.hre", form.TuneFileLabel.AccessibleName);

        // A new tune too, once it has a file.
        form.NewTune();
        Built(form);
        Assert.Equal("New tune", form.TuneFileLabel.Text);
        Assert.True(form.SaveTo(Path.Combine(folder, "fresh.hre")));
        Assert.Equal("fresh.hre", form.TuneFileLabel.Text);
    });

    /// <summary>The key of a letter pressed with Alt, as the window passes it to its controls.</summary>
    private static bool Mnemonic(Control control, char key) =>
        (bool)typeof(Control).GetMethod("ProcessMnemonic", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(control, [key])!;

    [Fact]
    public void AltUTakesTheKeyboardToTheSelector() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        // A key reaches only the active window: the window is made the active one of its thread
        // even when another program is in front (or the desktop is locked) and Windows will not
        // bring it to the front.
        ActiveInItsThread(form);
        form.Tree.Select();
        Settle();
        Assert.True(form.Tree.Focused);

        Assert.True(Mnemonic(form, 'U'));
        Settle();
        Assert.True(form.EcuList.Focused);

        // A ROM file has no selector: the key does nothing.
        form.OpenFile(MiniRomIn(folder));
        ActiveInItsThread(form);
        form.Tree.Select();
        Settle();
        Assert.False(Mnemonic(form, 'U'));
        Settle();
        Assert.True(form.Tree.Focused);
        Assert.False(form.EcuList.Focused);
    });

    /// <summary>
    /// Makes the window the active one as far as it and its thread know, whether or not Windows lets
    /// it come to the front: Windows refuses that to a program that is not in front itself (another
    /// program is, or the desktop is locked), and the window then neither believes it is active nor
    /// puts the keyboard on the control it selects. The keyboard focus itself is kept for each
    /// thread, so once the window believes it is active the controls it selects have it, as when
    /// it is in front.
    /// </summary>
    private static void ActiveInItsThread(Form form) {
        form.Activate();
        Settle();
        if (form.ContainsFocus || Form.ActiveForm == form) return;
        const int WM_ACTIVATE = 0x0006, WA_ACTIVE = 1;
        object[] message = [Message.Create(form.Handle, WM_ACTIVATE, WA_ACTIVE, 0)];
        typeof(Form).GetMethod("WndProc", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, message);
        Settle();
    }

    /// <summary>
    /// Whether the control has the keyboard. While the window is the active one, it is the control
    /// Windows gives the keys to. While it is not (another program in front, a locked desktop),
    /// Windows gives keys to none of its controls and Focused is false for all of them; it is then
    /// the control the window gives the keyboard to once it is active again, as the window itself
    /// tells which control has it (see MainForm.KeyboardHolder).
    /// </summary>
    private static bool HasKeyboard(MainForm form, Control control) => form.ContainsFocus ? control.Focused : Remembered(form) == control;

    /// <summary>The control each container of the window remembers as its active one, followed down: what gets the keyboard once the window is active.</summary>
    private static Control? Remembered(ContainerControl container) {
        Control? holder = container.ActiveControl;
        while (holder is ContainerControl { ActiveControl: { } inner }) holder = inner;
        return holder;
    }

    [Fact]
    public void TheKeyboardIsPutBackWhenABuildEndsWhileTheWindowIsNotActive() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        form.Tree.SelectedNode = Entry(form, "Features");
        Assert.True(form.Page.FocusNamed("Feature X"));
        Settle();
        var box = form.Page.Controls.OfType<ThemedCheckBox>().Single(b => b.Text == "Feature X");
        Assert.True(box.Focused);

        // Another window is made the active one: this one only remembers which control has the keyboard.
        using var other = new Form { ShowInTaskbar = false };
        other.Show();
        Settle();
        Assert.False(form.ContainsFocus);
        Assert.Same(box, Remembered(form));

        // A build ends and the page is made anew: the new box is the one remembered, and has the keyboard once the window is active again.
        form.PickEcu("b");
        BuiltFor(form, "b");
        Settle();
        var again = form.Page.Controls.OfType<ThemedCheckBox>().Single(b => b.Text == "Feature X");
        Assert.NotSame(box, again);
        Assert.Same(again, Remembered(form));
        other.Close();
        form.Activate();
        Settle();
        Assert.True(again.Focused);
    });

    [Fact]
    public void AChangeMadeInTheDialogWhileABuildEndsReachesTheTuneTheFileAndTheRom() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        var path = FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain);
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(path);
        Built(form);
        Assert.True(form.SelectParam("Fuel Map (Low Cam)"));
        var tune = form.CurrentTune!;
        var grid = form.Page.Grid!;
        var left = grid.Document;
        grid.ClearSelection();
        grid[0, 0].Selected = true;
        grid.CurrentCell = grid[0, 0];

        // Another ECU is picked; back in the cells, Ctrl+E opens the dialog, and the build ends while it is open.
        gate.Hold();
        form.PickEcu("b");
        PumpUntil(() => gate.Started == 2);
        var asked = false;
        grid.AskDialog = dialog => {
            asked = true;
            dialog.Type("5");
            gate.Release();
            PumpUntil(() => !form.IsBuilding && tune.Shown!.EcuId == "b");
            // The page was made anew for the new ROM under the dialog: these cells are gone from it.
            Assert.NotSame(grid, form.Page.Grid);
            dialog.Confirm();
            return dialog.DialogResult;
        };
        Item(form, "&Change selected cells...").PerformClick();
        Assert.True(asked);
        var value = left.Image[FakeTuneBuilds.TblFuel];
        Assert.NotEqual(0x40, value);

        // The change is in the tune, and the ROM is built again with it.
        BuiltFor(form, "b");
        Assert.Contains(new OverlayEdit("tbl_fuel", 0, value), tune.Current.Overlay.Edits);
        Assert.True(tune.IsDirty);
        Assert.Equal("mytune.hre (changes not saved) - Honda ROM Editor", form.Text);
        Assert.Equal(value, tune.Shown!.Document!.Image[FakeTuneBuilds.TblFuel]);
        var shown = form.Page.Grid!;
        Assert.Same(tune.Shown.Document, shown.Document);
        Assert.Equal(TableEdit.CellText(left.Image, shown.Def, 0, 0), shown[0, 0].FormattedValue);

        var rom = Path.Combine(folder, "mytune-b.bin");
        Assert.True(form.ExportTo(rom));
        Assert.Equal(value, File.ReadAllBytes(rom)[FakeTuneBuilds.TblFuel]);
        Assert.True(form.SaveTo(path));
        Assert.Contains(new OverlayEdit("tbl_fuel", 0, value), TuneFile.Parse(File.ReadAllText(path)).Overlay.Edits);
    });

    [Fact]
    public void ANumberTypedIntoACellAndNotEnteredWhenABuildEndsIsKept() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        Assert.True(form.SelectParam("Fuel Map (Low Cam)"));
        var tune = form.CurrentTune!;
        var grid = form.Page.Grid!;
        var left = grid.Document;
        grid.Focus();
        grid.ClearSelection();
        grid.CurrentCell = grid[0, 0];
        Settle();

        gate.Hold();
        form.PickEcu("b");
        PumpUntil(() => gate.Started == 2);
        // 5 is typed into the cell, and Enter is not pressed yet.
        Assert.True(grid.TypeChar('5'));
        Assert.True(grid.IsCurrentCellInEditMode);
        Assert.Equal(0x40, left.Image[FakeTuneBuilds.TblFuel]);

        gate.Release();
        PumpUntil(() => form.Page.Grid != grid);
        BuiltFor(form, "b");
        Assert.Equal(5, left.Image[FakeTuneBuilds.TblFuel]);
        Assert.Contains(new OverlayEdit("tbl_fuel", 0, 5), tune.Current.Overlay.Edits);
        Assert.Equal(5, tune.Shown!.Document!.Image[FakeTuneBuilds.TblFuel]);
        Assert.Equal("5", form.Page.Grid![0, 0].FormattedValue);
        Assert.Equal("mytune.hre (changes not saved) - Honda ROM Editor", form.Text);
    });

    [Fact]
    public void PickingAnEcuThatCannotBeBuiltMakesTheTableReadOnlyAtOnce() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "b" });
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        Assert.True(form.SelectParam("Fuel Map (Low Cam)"));
        Assert.False(form.Page.Grid!.ReadOnly);

        // Shown as built for Board B; Board C is built as Board A, which takes a while.
        gate.Hold();
        form.PickEcu("c");
        Assert.True(form.IsBuilding);
        Assert.Equal("b", form.CurrentTune!.Shown!.EcuId);
        Assert.True(form.Page.Grid!.ReadOnly);
        Assert.Equal("Read only while the Board C is picked", FirstNotice(form).Heading);
        Assert.False(Item(form, "&Change selected cells...").Enabled);
        Assert.False(form.CurrentTune.IsDirty);
        gate.Release();
        BuiltFor(form, "a");
        Assert.True(form.Page.Grid!.ReadOnly);
        Assert.False(form.CurrentTune.IsDirty);
    });

    [Fact]
    public void ABuildThatFailsAfterAFeatureIsSwitchedIsToldOnTheFeaturesPage() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        var fake = context.Build!;
        // The build stops whenever Feature X is off.
        var failing = context with {
            Build = (romBase, tune, ecu, buildFolder, cancel) => tune.Features.GetValueOrDefault("FEATURE_X", true)
                ? fake(romBase, tune, ecu, buildFolder, cancel)
                : Task.FromException<BuildResult>(new BuildToolException("rasm66k.exe ended with code 3")),
        };
        using var form = Window(failing, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        form.Tree.SelectedNode = Entry(form, "Features");
        Assert.DoesNotContain(form.Page.Page!.Blocks.OfType<PageBlock.Notice>(), n => n.Severity == Severity.Problem);

        var tune = form.CurrentTune!;
        form.Page.Controls.OfType<ThemedCheckBox>().Single(b => b.Text == "Feature X").AccessibilityObject.DoDefaultAction();
        PumpUntil(() => !tune.Current.Features.GetValueOrDefault("FEATURE_X", true) && !form.IsBuilding && tune.BuildFailure is not null);
        Settle();
        Assert.Equal(ListPage.Features, form.Tree.SelectedNode?.Tag);
        Assert.Equal("Features", form.Page.Page?.Title);
        Assert.Equal("The ROM for the Board A could not be built", FirstNotice(form).Heading);
        Assert.Contains(form.Page.Controls.OfType<Button>(), b => b.Text == "Report a problem");
        // It is the notice the first page shows.
        Assert.Equal(Details.Tune(tune).Blocks.OfType<PageBlock.Notice>().First(n => n.Severity == Severity.Problem), FirstNotice(form));
    });

    [Fact]
    public void WithoutTheAssemblerNoNewTuneIsOfferedAndTheMenuSaysWhy() => AppShellTests.OnUiThread(() => {
        var (_, _, context) = Setup();
        using var form = Window(context with { Build = null }, new AppSettings { LastEcu = "a" });
        var newTune = Item(form, "&New tune");
        Assert.False(newTune.Enabled);
        Assert.Equal("Not available: Honda ROM Editor did not find the program rasm66k, which it needs to build the ROM of a tune", newTune.AccessibleDescription);
        Assert.Equal(Details.NewTuneUnavailable, newTune.AccessibleDescription);
        Assert.DoesNotContain(form.Page.Page!.Blocks.OfType<PageBlock.Actions>().SelectMany(a => a.Items), a => a.Command == PageCommand.NewTune);
        form.NewTune();
        Assert.Null(form.CurrentTune);

        // With it, the item is there and says what it does.
        using var built = Window(context, new AppSettings { LastEcu = "a" });
        Assert.True(Item(built, "&New tune").Enabled);
        Assert.Equal("Start a tune on the program that comes with Honda ROM Editor, with nothing changed", Item(built, "&New tune").AccessibleDescription);
    });

    [Fact]
    public void AfterTheWindowClosesTheBuildOfItsTuneEndsAndItsFolderGoes() => AppShellTests.OnUiThread(() => {
        var (folder, gate, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        _ = form.Handle;
        Assert.True(form.WhenTunesClosed().IsCompleted);
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        var tune = form.CurrentTune!;

        gate.Hold();
        tune.PickEcu("b");
        PumpUntil(() => gate.Started == 2);
        form.Close();
        // As the program does once its window has closed: no message is handled while it waits.
        Assert.True(form.WhenTunesClosed().Wait(TimeSpan.FromSeconds(5)), "the build of the tune did not end");
        Assert.Equal(1, gate.Cancelled);
        Assert.False(Directory.Exists(tune.BuildFolder));
        gate.Release();
    });

    [Fact]
    public void AnotherEntryPickedWhileACellIsTypedInKeepsTheNumberAndThrowsNothing() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        Assert.True(form.SelectParam("Fuel Map (Low Cam)"));
        var grid = form.Page.Grid!;
        grid.Focus();
        grid.ClearSelection();
        grid.CurrentCell = grid[0, 0];
        Settle();
        Assert.True(grid.TypeChar('5'));
        Assert.True(grid.IsCurrentCellInEditMode);

        // The list changes while the field for typing is still up, as a command of the menu can change it.
        Assert.True(form.SelectParam("Rev Limiter"));
        Settle();
        Assert.True(grid.IsDisposed);
        Assert.Equal("Rev Limiter", form.Page.Page?.Title);
        Assert.Contains(new OverlayEdit("tbl_fuel", 0, 5), form.CurrentTune!.Current.Overlay.Edits);
        Assert.Equal("mytune.hre (changes not saved) - Honda ROM Editor", form.Text);

        // A ROM file's table the same way.
        form.OpenFile(MiniRomIn(folder));
        Assert.True(form.SelectParam("Fuel Map"));
        var cells = form.Page.Grid!;
        cells.Focus();
        cells.ClearSelection();
        cells.CurrentCell = cells[0, 0];
        Settle();
        var before = form.Session!.Document.Image;
        Assert.True(cells.TypeChar('9'));
        Assert.True(form.ShowNotes());
        Settle();
        Assert.True(cells.IsDisposed);
        Assert.NotSame(before, form.Session.Document.Image);
        Assert.Equal("9", TableEdit.CellText(form.Session.Document.Image, cells.Def, 0, 0));
    });

    [Fact]
    public void AGridDisposedWhileACellIsTypedInEndsTheTypingFirst() => AppShellTests.OnUiThread(() => {
        var (folder, _, context) = Setup();
        using var form = Window(context, new AppSettings { LastEcu = "a" });
        form.Show();
        form.OpenFile(FakeTuneBuilds.WriteTune(folder, "mytune.hre", Plain));
        Built(form);
        Assert.True(form.SelectParam("Fuel Map (Low Cam)"));
        var grid = form.Page.Grid!;
        grid.Focus();
        grid.ClearSelection();
        grid.CurrentCell = grid[0, 0];
        Settle();
        // Not a number: nothing is changed, and no field for typing is left up.
        Assert.True(grid.TypeChar('.'));
        Assert.True(grid.IsCurrentCellInEditMode);
        grid.Dispose();
        Assert.True(grid.IsDisposed);
        Assert.False(form.CurrentTune!.IsDirty);
    });
}
