using System.Diagnostics;
using System.Windows.Forms.Automation;
using HRE.Core;
using HRE.Definitions;
using Microsoft.Win32;

namespace HRE.App;

/// <summary>The main window: menus, the list of tables and settings, the page that describes what is selected, the status bar.</summary>
/// <remarks>
/// The controls are laid out in <c>MainForm.Designer.cs</c>, which the Visual Studio designer
/// edits; what depends on the settings, the theme or the screen is applied here at run time.
/// </remarks>
public sealed partial class MainForm : ThemedForm {
    private const string AppName = "Honda ROM Editor";
    private const string GettingStartedUrl = "https://github.com/VIRUXE/honda-rom-editor/wiki/Application";
    private const double ZoomStep = 0.1;

    /// <summary>Lets Windows remember the folder of this dialog apart from the other file dialogs to come.</summary>
    private static readonly Guid OpenRomDialog = new("6f6f2a55-7c0b-4a5e-9a57-1d2f7f1c8e01");

    private static readonly Guid SaveRomDialog = new("6f6f2a55-7c0b-4a5e-9a57-1d2f7f1c8e02");

    private static readonly Guid SaveTuneDialog = new("6f6f2a55-7c0b-4a5e-9a57-1d2f7f1c8e03");

    private static readonly Guid ExportRomDialog = new("6f6f2a55-7c0b-4a5e-9a57-1d2f7f1c8e04");

    private readonly IReadOnlyList<DefinitionPack> packs;
    private readonly IReadOnlyList<ProjectException> packErrors;
    private readonly AppSettings settings;
    private readonly TuneContext tunes;

    /// <summary>What the kind of ROM in the status bar says when pointed at; the designer holds it, a tune says something else there.</summary>
    private readonly string? romKindTip;

    /// <summary>What New tune says it does; the designer holds it, and it says why not while there is no assembler.</summary>
    private readonly string? newTuneTip;

    private IReadOnlyList<PageBlock>? problem;

    /// <summary>The problem shown when the ROM of the tune was not ready; when it is still above the page as a build ends, it goes.</summary>
    private IReadOnlyList<PageBlock>? buildingProblem;

    /// <summary>The notice that a ROM was exported; when it is still above the page as the tune or the ECU changes, it goes.</summary>
    private IReadOnlyList<PageBlock>? exportedNotice;

    /// <summary>An ECU was picked and what came of it is yet to be told, once its ROM is on screen.</summary>
    private bool pickToTell;

    /// <summary>The closing of the tunes let go of that has not completed yet (see <see cref="WhenTunesClosed"/>).</summary>
    private readonly List<Task> closing = [];

    private Font? bodyFont;
    private Font? barFont;

    /// <param name="tunes">The programs and ECUs tunes are made on, and how to build them; null for none.</param>
    public MainForm(IReadOnlyList<DefinitionPack> packs, IReadOnlyList<ProjectException> packErrors, AppSettings settings, TuneContext? tunes = null) {
        this.packs = packs;
        this.packErrors = packErrors;
        this.settings = settings;
        this.tunes = tunes ?? TuneContext.None;

        AskAboutChanges = AskInDialog;
        InitializeComponent();
        romKindTip = statusKind.ToolTipText;
        newTuneTip = newTuneItem.AccessibleDescription;
        // The name is the program's: the designer holds it too, in the title and the About command.
        Text = AppName;
        aboutItem.Text = $"&About {AppName}";
        foreach (ToolStripMenuItem top in menu.Items) {
            foreach (var item in top.DropDownItems.OfType<ToolStripMenuItem>()) Describe(item);
        }

        PlaceWindow();
        split.SplitterWidth = LogicalToDeviceUnits(7);
        split.Panel1MinSize = LogicalToDeviceUnits(160);

        page.ActionInvoked += RunPageAction;
        page.TechnicalToggled += ToggleTechnical;
        page.Announced += Announce;
        page.NotesPlaceChanged += beside => this.settings.NotesBesideRom = beside;
        page.FeatureSwitched += SwitchFeature;
        page.OptionChosen += ChooseOption;
        ecuSelector.Picked += PickEcu;
        page.ShowTechnical = this.settings.ShowTechnical;
        page.Smoothing = this.settings.Smoothing;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        ApplyTheme();
        ApplyTextSize();
        ShowSession();
    }

    /// <summary>The ROM that is open; null when none is.</summary>
    public RomSession? Session { get; private set; }

    /// <summary>The tune that is open; null when none is. At most one of it and <see cref="Session"/> is set.</summary>
    public TuneSession? CurrentTune { get; private set; }

    /// <summary>Whether the ROM of the open tune is being built.</summary>
    internal bool IsBuilding => CurrentTune?.IsBuilding == true;

    internal TreeView Tree => tree;
    internal PageView Page => page;
    internal FlowLayoutPanel TuneBar => tuneBar;
    internal Label TuneFileLabel => tuneFileLabel;
    internal Label EcuLabel => ecuLabel;
    internal EcuSelector EcuList => ecuSelector;
    internal Label FitLabel => fitLabel;
    internal Label UntestedLabel => untestedLabel;
    internal Label BuildLabel => buildLabel;

    /// <summary>The parts of the window F6 moves between: the list, the page, and the selector of the ECU while a tune is open.</summary>
    internal IReadOnlyList<Control> F6Order => CurrentTune is not null ? [tree, page, ecuSelector] : split.Panel1Collapsed ? [page] : [tree, page];
    internal IEnumerable<string> StatusTexts => new[] { statusFile, statusChanges, statusKind, statusChecksum }.Where(l => l.Available).Select(l => l.Text ?? "");

    /// <summary>
    /// Asks what to do with the changes to the named file, which are not saved, before its ROM is
    /// left. A dialog asks the user; a test answers in its place.
    /// </summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, ChangesAnswer> AskAboutChanges { get; set; }

    /// <summary>Opens a tune (a file ending in .hre) or a ROM file (any other), replacing what is open.</summary>
    public void OpenFile(string path) {
        if (path.EndsWith(".hre", StringComparison.OrdinalIgnoreCase)) OpenTune(path);
        else OpenRom(path);
    }

    /// <summary>
    /// Opens a ROM file, replacing the one that is open. A file that is missing, unreadable or
    /// not a ROM this version knows is explained at the top of the page, and what was open stays
    /// open. So it does when the open ROM has changes and the user chooses to go back to them.
    /// </summary>
    public void OpenRom(string path) {
        // The file that is open, asked for again: its changes are saved or given up before the file
        // is read, or what is read would be the file without them, and a later save would lose them.
        var left = IsOpenFile(path);
        if (left && !LeaveRom()) return;
        switch (RomSession.Open(path, packs)) {
            case OpenResult.Opened opened:
                if (!left && !LeaveRom()) break;
                DropTune();
                Session = opened.Session;
                // What a page says of a table follows the table as it is changed; so do the commands that undo and save.
                Session.Document.Changed += () => {
                    page.Revise(BuildPage());
                    ShowEditState();
                };
                // Typing in the notes changes only whether there is something to save.
                Session.Document.NotesChanged += ShowEditState;
                problem = null;
                settings.Remember(Session.Path);
                ShowSession();
                Announce($"Opened {Session.FileName}. Recognised as {Session.Pack.Name}. {ChecksumWords(Session.Checksum)}.");
                break;
            case OpenResult.Refused refused:
                if (refused.Problem == OpenProblem.NotFound) settings.Forget(refused.Path);
                // The start page has its own button to open a file; one is enough.
                problem = Details.Problem(refused, packs.Count == 0 ? 0 : packs.Min(p => p.RomSize), offerOpen: Session is not null || CurrentTune is not null);
                ShowRecentFiles();
                ShowPage();
                page.FocusFirst();
                if (problem[0] is PageBlock.Notice notice) Announce($"{notice.Heading}. {notice.Body}");
                break;
        }
    }

    /// <summary>
    /// Opens a tune file, replacing what is open, and starts building its ROM. A file that is
    /// missing, unreadable or not a tune this version can open is explained at the top of the page,
    /// and what was open stays open. So it does when what is open has changes and the user chooses
    /// to go back to them.
    /// </summary>
    public void OpenTune(string path) {
        // The tune that is open, asked for again: its changes are saved or given up before the file
        // is read, or what is read would be the file without them, and a later save would lose them.
        var left = IsOpenFile(path);
        if (left && !LeaveRom()) return;
        switch (TuneSession.Open(path, tunes, settings)) {
            case TuneOpenResult.Opened opened:
                if (!left && !LeaveRom()) {
                    opened.Session.Dispose();
                    break;
                }
                var tune = opened.Session;
                DropTune();
                Session = null;
                UseTune(tune);
                problem = null;
                settings.Remember(tune.Path!);
                ShowSession();
                Announce(tune.CanBuild ? $"Opened {tune.FileName}. Building the ROM for the {tune.BuildEcu.Name}." : $"Opened {tune.FileName}. The ROM cannot be built on this computer.");
                break;
            case TuneOpenResult.Refused refused:
                if (refused.Problem == TuneOpenProblem.NotFound) settings.Forget(refused.Path);
                problem = Details.Problem(refused, offerOpen: Session is not null || CurrentTune is not null);
                ShowRecentFiles();
                ShowPage();
                page.FocusFirst();
                if (problem[0] is PageBlock.Notice notice) Announce($"{notice.Heading}. {notice.Body}");
                break;
        }
    }

    /// <summary>
    /// Starts a tune on the program that comes with Honda ROM Editor, with nothing changed, in
    /// place of what is open. Does nothing when no program came with it, when the assembler was not
    /// found (its ROM could never be built, nor the tune saved), or when what is open has changes and
    /// the user chooses to go back to them.
    /// </summary>
    public void NewTune() {
        if (tunes.Bases.Count == 0 || tunes.Build is null || !LeaveRom()) return;
        DropTune();
        Session = null;
        var tune = TuneSession.New(tunes.Bases[0], tunes, settings);
        UseTune(tune);
        problem = null;
        ShowSession();
        Announce(tune.CanBuild ? $"New tune on the {tune.Base.Manifest.Name} program. Building the ROM for the {tune.BuildEcu.Name}." : $"New tune on the {tune.Base.Manifest.Name} program. The ROM cannot be built on this computer.");
    }

    /// <summary>The programs built to compare a ROM with, by the id of the program. Built once per run of the editor; one that did not build is built again when asked for.</summary>
    private readonly Dictionary<string, Task<ImportTarget>> importTargets = [];

    /// <summary>The build of the program that the report of the open ROM waits for or was made with; null before the command was used.</summary>
    internal Task? ImportReady { get; private set; }

    /// <summary>The ROM the report was last asked for; what a build of the program gave is told only while it is still open.</summary>
    private RomSession? importFor;

    /// <summary>The builds of the programs whose end is already waited for, each once however often the command is used meanwhile.</summary>
    private readonly HashSet<Task> importWatched = [];

    /// <summary>Stops the builds of the programs when the window closes.</summary>
    private readonly CancellationTokenSource importCancel = new();

    /// <summary>
    /// Shows what of the open ROM carries over to a tune: adds the entry of the report to the list
    /// and selects it. Nothing is made and the ROM is not changed. Does nothing when no ROM is
    /// open or no tune can be made from it; the File menu and the ROM's first page say why.
    /// </summary>
    public void MakeTuneFromRom() {
        if (Session is not { } session || RomImports.Bar(session, tunes) is not null || RomImports.ProgramFor(session.Pack, tunes) is not { } romBase) return;
        if (!importTargets.TryGetValue(romBase.Id, out var target) || target.IsFaulted || target.IsCanceled) {
            importTargets[romBase.Id] = target = RomImports.BuildProgramAsync(romBase, tunes, importCancel.Token);
        }
        ImportReady = target;
        importFor = session;

        var node = tree.Nodes.Cast<TreeNode>().FirstOrDefault(n => n.Tag is ListPage.Import);
        if (node is null) {
            node = new TreeNode(Details.ImportEntry) { Tag = ListPage.Import, ToolTipText = Details.ImportEntryTip };
            var notes = tree.Nodes.Cast<TreeNode>().FirstOrDefault(n => n.Tag is ListPage.Notes);
            tree.Nodes.Insert(notes is null ? 1 : notes.Index + 1, node);
        }
        tree.SelectedNode = node;
        problem = null;
        ShowPage();
        if (target.IsCompleted) {
            TellImport(session, romBase, target);
            return;
        }
        if (!page.FocusFirst()) tree.Select();
        Announce($"Looking at what carries over. Building the {romBase.Manifest.Name} program to compare with.");
        if (!importWatched.Add(target)) return;
        // The build ends on another thread; what it gave is shown on the window's own.
        var context = SynchronizationContext.Current;
        target.ContinueWith(_ => {
            if (context is not null) context.Post(_ => ImportBuilt(target), null);
            else if (IsHandleCreated && !IsDisposed) BeginInvoke(() => ImportBuilt(target));
        }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    /// <summary>A build of a program ended: when it is the one the report of the open ROM waits for, the report is shown and told.</summary>
    private void ImportBuilt(Task<ImportTarget> target) {
        importWatched.Remove(target);
        if (IsDisposed || Session is not { } session || !ReferenceEquals(session, importFor) || !ReferenceEquals(ImportReady, target)) return;
        if (RomImports.ProgramFor(session.Pack, tunes) is not { } romBase) return;
        if (tree.SelectedNode?.Tag is ListPage.Import) ShowPage();
        TellImport(session, romBase, target);
    }

    /// <summary>
    /// Stops the builds of the programs still running, and lets the program wait for them as it
    /// waits for the tunes let go of, so that their build folders go before it ends.
    /// </summary>
    private void StopImportBuilds() {
        if (importCancel.IsCancellationRequested) return;
        importCancel.Cancel();
        foreach (var target in importTargets.Values.Where(t => !t.IsCompleted)) {
            // Waited for, never thrown: a build that was stopped, or did not build, has still ended.
            closing.Add(target.ContinueWith(static _ => { }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default));
        }
    }

    /// <summary>Puts the keyboard on the first button of the report, when the report is on screen, and tells a screen reader what it found.</summary>
    private void TellImport(RomSession session, RomBase romBase, Task<ImportTarget> target) {
        if (tree.SelectedNode?.Tag is ListPage.Import && !page.FocusFirst()) tree.Select();
        Announce(target.IsCompletedSuccessfully ? Details.ImportTold(RomImports.Report(session, target.Result, packs)) : Details.ImportFailedTold(romBase));
    }

    /// <summary>The page of the report: what carries over from the ROM as it is on screen now, or that the program is still being built, or that it could not be.</summary>
    private DetailPage ImportPage(RomSession session) {
        if (RomImports.Bar(session, tunes) is not null || RomImports.ProgramFor(session.Pack, tunes) is not { } romBase || !importTargets.TryGetValue(romBase.Id, out var target)) {
            return Details.RomWithOffer(session, tunes);
        }
        if (!target.IsCompleted) return Details.ImportWorking(session, romBase);
        if (!target.IsCompletedSuccessfully) return Details.ImportFailed(session, romBase, target.Exception?.GetBaseException() ?? new OperationCanceledException());
        return Details.Import(RomImports.Report(session, target.Result, packs), tunes.Ecus);
    }

    /// <summary>
    /// Starts a tune that holds what carries over from the open ROM, in place of the ROM. The tune
    /// is not saved anywhere yet, and the ROM file is not changed. Returns false, with everything
    /// as it was, when there is no finished report, when nothing carries over, or when the ROM has
    /// changes and the user chooses to go back to them.
    /// </summary>
    internal bool StartImportedTune() {
        if (Session is not { } session || RomImports.Bar(session, tunes) is not null || RomImports.ProgramFor(session.Pack, tunes) is not { } romBase) return false;
        if (!importTargets.TryGetValue(romBase.Id, out var target) || !target.IsCompletedSuccessfully) return false;
        page.FinishTyping();
        // The ROM as it is on screen: a change that was not saved to the ROM file is in the tune all the same.
        var report = RomImports.Report(session, target.Result, packs);
        if (report.Carried == 0 || !LeaveRom()) return false;
        Session = null;
        var tune = TuneSession.New(romBase, tunes, settings, report.Tune, Path.ChangeExtension(session.FileName, TuneFile.FileSuffix));
        UseTune(tune);
        problem = null;
        ShowSession();
        ShowProblem(Details.ImportStarted(report));
        return true;
    }

    /// <summary>Closes the open ROM or tune. Returns false when it has changes and the user chose to go back to them.</summary>
    public bool CloseRom() {
        if (!LeaveRom()) return false;
        DropTune();
        Session = null;
        problem = null;
        ShowSession();
        return true;
    }

    /// <summary>
    /// Saves the open ROM or tune to its file; a new tune, which has none yet, asks for one. Returns
    /// false when nothing was saved; the page then says why.
    /// </summary>
    public bool Save() {
        if (CurrentTune is null && Session is null) return false;
        return SaveTarget is { } path ? SaveTo(path) : SaveAs();
    }

    /// <summary>The file <see cref="Save"/> writes to: that of the open ROM or tune; null for a new tune, which goes to Save as, and when nothing is open.</summary>
    internal string? SaveTarget => CurrentTune is { } tune ? tune.Path : Session?.Path;

    /// <summary>Asks for a file name and saves the open ROM or tune there. Returns false when nothing was saved.</summary>
    public bool SaveAs() {
        if (CurrentTune is { } tune) return SaveTuneAs(tune);
        if (Session is not { } session) return false;
        using var dialog = new SaveFileDialog {
            Title = "Save the ROM as",
            Filter = "ROM files (*.bin)|*.bin|All files (*.*)|*.*",
            DefaultExt = "bin",
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = Path.GetDirectoryName(session.Path),
            FileName = session.FileName,
            ClientGuid = SaveRomDialog,
        };
        return dialog.ShowDialog(this) == DialogResult.OK && SaveTo(dialog.FileName);
    }

    /// <summary>
    /// Asks for a file name and writes there the ROM of the open tune, built for the ECU picked.
    /// Returns false when nothing was written. For an ECU the program cannot be built for, no file
    /// is asked for: the page says why at once.
    /// </summary>
    public bool ExportRom() {
        if (CurrentTune is not { } tune) return false;
        if (tune.Fit.State == FitState.CannotBuild) {
            ShowProblem(Details.Problem(new ExportResult.Refused(ExportProblem.CannotBuild, tune.ExportName), tune));
            return false;
        }
        using var dialog = new SaveFileDialog {
            Title = Details.ExportTitle(tune.Ecu),
            Filter = "ROM files (*.bin)|*.bin|All files (*.*)|*.*",
            DefaultExt = "bin",
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = tune.Path is { } path ? Path.GetDirectoryName(path) : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            FileName = tune.ExportName,
            ClientGuid = ExportRomDialog,
        };
        return dialog.ShowDialog(this) == DialogResult.OK && ExportTo(dialog.FileName);
    }

    /// <summary>
    /// Writes the ROM of the open tune, for the ECU picked, to the given file. A ROM that is not
    /// ready, or a file that cannot be written, is explained at the top of the page.
    /// </summary>
    internal bool ExportTo(string path) {
        if (CurrentTune is not { } tune) return false;
        page.FinishTyping();
        switch (tune.Export(path)) {
            case ExportResult.Written written:
                // A page with no line under a table says nothing of it: the notice above the page does.
                var focused = FocusInPage();
                problem = exportedNotice = Details.Exported(written, tune);
                page.Revise(BuildPage());
                PutFocusBack(focused);
                Tell(Details.ExportedTold(written, tune));
                return true;
            case ExportResult.Refused refused:
                var blocks = Details.Problem(refused, tune);
                ShowProblem(blocks);
                if (refused.Problem == ExportProblem.NotReady) buildingProblem = blocks;
                return false;
            default:
                return false;
        }
    }

    /// <summary>Takes back the last change.</summary>
    public void Undo() {
        // While a number is being typed into a cell, the key belongs to the typing.
        if (page.Grid is { IsCurrentCellInEditMode: true, EditingControl: TextBox typing }) {
            typing.Undo();
            return;
        }
        // In the notes, as in any text field, it takes back the last typing.
        if (page.Notes is { Focused: true } notes) {
            notes.Undo();
            return;
        }
        if (OpenDocument is not { UndoLabel: { } label } document) return;
        document.Undo();
        Tell($"Undone: {label}");
    }

    /// <summary>Makes the change again that was taken back last.</summary>
    public void Redo() {
        if (page.Grid is { IsCurrentCellInEditMode: true } || page.Notes is { Focused: true }) return;
        if (OpenDocument is not { RedoLabel: { } label } document) return;
        document.Redo();
        Tell($"Redone: {label}");
    }

    /// <summary>
    /// Saves the open ROM or tune to the given file, which becomes the file of the window. A file
    /// that cannot be written is explained at the top of the page, and the changes stay.
    /// </summary>
    internal bool SaveTo(string path) {
        if (CurrentTune is { } tune) {
            page.FinishTyping();
            return ShowSaved(tune.Save(path));
        }
        if (Session is not { } session) return false;
        page.FinishTyping();
        return ShowSaved(session.Save(path, settings.NotesBesideRom));
    }

    /// <summary>Tells what came of a save, of a ROM or of a tune alike.</summary>
    private bool ShowSaved(SaveResult result) {
        switch (result) {
            case SaveResult.Saved saved:
                settings.Remember(saved.Path);
                settings.Saves++;
                // The copy kept of the file comes first; the reminder waits for another save.
                problem = saved.Backup is not null ? Details.KeptCopy(saved)
                    : settings.SupportReminders && Details.RemindsOfSupport(settings.Saves) ? Details.SupportReminder(settings.Saves)
                    : null;
                ShowRecentFiles();
                ShowEditState();
                ShowStatus();
                // The page of a tune is made anew: the keyboard goes back where it was. A ROM file's page is as before.
                var focused = CurrentTune is not null ? FocusInPage() : null;
                page.Revise(BuildPage());
                PutFocusBack(focused);
                Tell(Details.Said(saved));
                return true;
            case SaveResult.Refused refused:
                problem = Details.Problem(refused);
                ShowPage();
                page.FocusFirst();
                if (problem[0] is PageBlock.Notice notice) Announce($"{notice.Heading}. {notice.Body}");
                return false;
            default:
                return false;
        }
    }

    /// <summary>Selects a table or a setting in the list by name. Returns false when the open ROM has none of that name.</summary>
    public bool SelectParam(string name) {
        var node = tree.Nodes.Cast<TreeNode>().SelectMany(Descendants).FirstOrDefault(n => n.Tag is ParamDef def && def.Name == name);
        if (node is null) return false;
        tree.SelectedNode = node;
        node.EnsureVisible();
        ShowPage();
        return true;
    }

    /// <summary>Shows the notes kept with the open ROM, with the keyboard in them. Returns false when no ROM is open.</summary>
    public bool ShowNotes() {
        var node = tree.Nodes.Cast<TreeNode>().FirstOrDefault(n => n.Tag is ListPage.Notes);
        if (node is null) return false;
        tree.SelectedNode = node;
        ShowPage();
        page.Notes?.Select();
        return true;
    }

    /// <summary>Tells the user that the program itself went wrong, at the top of the page, and keeps running.</summary>
    public void ReportFault(Exception fault) {
        problem = Details.Fault(fault);
        ShowPage();
        Announce("Something went wrong in Honda ROM Editor. Your files were not changed.");
    }

    protected override void OnShown(EventArgs e) {
        base.OnShown(e);
        // With a file open, the keyboard starts in the list; a tune opened from the command line too,
        // though the row of the tune comes before the list in the order of Tab.
        if (Session is null && CurrentTune is null) page.FocusFirst();
        else if (CurrentTune is not null) tree.Select();
    }

    protected override void OnDragEnter(DragEventArgs drgevent) {
        base.OnDragEnter(drgevent);
        drgevent.Effect = drgevent.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
    }

    protected override void OnDragDrop(DragEventArgs drgevent) {
        base.OnDragDrop(drgevent);
        if (drgevent.Data is { } data && data.TryGetData(DataFormats.FileDrop, out string[]? files) && files is [var first, ..]) OpenFile(first);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
        // F6 moves between the list and the page, as in Explorer.
        if (keyData is not (Keys.F6 or (Keys.Shift | Keys.F6))) return base.ProcessCmdKey(ref msg, keyData);
        if (CurrentTune is null) {
            if (!split.Panel1Collapsed && !tree.ContainsFocus) tree.Select();
            else page.FocusFirst();
            return true;
        }
        // A tune has a third part, the selector of the ECU: F6 goes round the three, Shift+F6 the other way.
        var order = F6Order;
        var step = keyData == Keys.F6 ? 1 : -1;
        var at = Array.FindIndex([.. order], part => part.ContainsFocus);
        var start = at < 0 ? 0 : at + step;
        for (var i = 0; i < order.Count; i++) {
            var next = order[((start + i * step) % order.Count + order.Count) % order.Count];
            if (next == page) {
                if (page.FocusFirst()) break;
            } else if (next.CanSelect) {
                next.Select();
                break;
            }
        }
        return true;
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e) {
        base.OnDpiChanged(e);
        ApplyTextSize();
        ShowStatus();
    }

    protected override void OnFormClosing(FormClosingEventArgs e) {
        base.OnFormClosing(e);
        if (e.Cancel) return;
        if (!LeaveRom()) {
            e.Cancel = true;
            return;
        }
        // While the window still has its handle: the build stops, and nothing of it comes back to a window that is gone.
        DropTune();
        StopImportBuilds();
        var bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        settings.Window = new WindowPlace(bounds.X, bounds.Y, bounds.Width, bounds.Height, WindowState == FormWindowState.Maximized);
        if (!split.Panel1Collapsed) settings.ListWidth = (int)(split.SplitterDistance * 96 / DeviceDpi / settings.TextZoom);
    }

    protected override void Dispose(bool disposing) {
        if (disposing) {
            // A window disposed without being closed still stops the build first.
            DropTune();
            StopImportBuilds();
            importCancel.Dispose();
            components?.Dispose();
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            bodyFont?.Dispose();
            barFont?.Dispose();
            fitLabel.Image?.Dispose();
        }
        base.Dispose(disposing);
    }

    private static IEnumerable<TreeNode> Descendants(TreeNode node) => node.Nodes.Cast<TreeNode>().SelectMany(Descendants).Prepend(node);

    private static string ChecksumWords(ChecksumState state) => state switch {
        ChecksumState.Valid => "Checksum correct",
        ChecksumState.Wrong => "Checksum wrong",
        ChecksumState.None => "No checksum",
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };

    private static void OpenLink(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();

    /// <summary>
    /// Says what a command does: to screen readers, and in the status bar while the command is
    /// highlighted. The description is the item's accessible description, which the designer holds.
    /// </summary>
    private void Describe(ToolStripMenuItem item, string? description = null) {
        if (description is not null) item.AccessibleDescription = description;
        item.SelectedChanged += (_, _) => {
            if (item.Selected) statusFile.Text = item.AccessibleDescription;
            else ShowStatus();
        };
    }

    private void NewTuneItem_Click(object? sender, EventArgs e) => NewTune();

    private void MakeTuneItem_Click(object? sender, EventArgs e) => MakeTuneFromRom();

    private void OpenItem_Click(object? sender, EventArgs e) => ChooseFile();

    private void CloseItem_Click(object? sender, EventArgs e) => CloseRom();

    private void SaveItem_Click(object? sender, EventArgs e) => Save();

    private void SaveAsItem_Click(object? sender, EventArgs e) => SaveAs();

    private void ExportItem_Click(object? sender, EventArgs e) => ExportRom();

    private void ExitItem_Click(object? sender, EventArgs e) => Close();

    private void UndoItem_Click(object? sender, EventArgs e) => Undo();

    private void RedoItem_Click(object? sender, EventArgs e) => Redo();

    private void ChangeCellsItem_Click(object? sender, EventArgs e) => page.Grid?.AskChange();

    private void RaiseMoreItem_Click(object? sender, EventArgs e) => page.Grid?.NudgeMore(1);

    private void LowerMoreItem_Click(object? sender, EventArgs e) => page.Grid?.NudgeMore(-1);

    private void InterpolateItem_Click(object? sender, EventArgs e) => page.Grid?.Interpolate(Interpolation.Both);

    private void InterpolateRowsItem_Click(object? sender, EventArgs e) => page.Grid?.Interpolate(Interpolation.AlongRows);

    private void InterpolateColumnsItem_Click(object? sender, EventArgs e) => page.Grid?.Interpolate(Interpolation.AlongColumns);

    private void SmoothItem_Click(object? sender, EventArgs e) => page.Grid?.AskSmooth();

    private void NotesItem_Click(object? sender, EventArgs e) => ShowNotes();

    private void TechnicalItem_Click(object? sender, EventArgs e) => ToggleTechnical();

    private void LargerItem_Click(object? sender, EventArgs e) => SetZoom(settings.TextZoom + ZoomStep);

    private void SmallerItem_Click(object? sender, EventArgs e) => SetZoom(settings.TextZoom - ZoomStep);

    private void NormalItem_Click(object? sender, EventArgs e) => SetZoom(1.0);

    private void GettingStartedItem_Click(object? sender, EventArgs e) => OpenLink(GettingStartedUrl);

    private void SupportedRomsItem_Click(object? sender, EventArgs e) => OpenLink(Details.SupportedRomsUrl);

    private void ReportItem_Click(object? sender, EventArgs e) => OpenLink(Details.ReportUrl);

    private void SupportItem_Click(object? sender, EventArgs e) => OpenLink(Details.SupportUrl);

    private void AboutItem_Click(object? sender, EventArgs e) => ShowAbout();

    private void Tree_AfterSelect(object? sender, TreeViewEventArgs e) {
        problem = null;
        ShowPage();
    }

    /// <summary>The groups stay open: there is nothing to gain from hiding a handful of rows.</summary>
    private void Tree_BeforeCollapse(object? sender, TreeViewCancelEventArgs e) => e.Cancel = true;

    /// <summary>Starts where the window was last time, when that place is still on a screen; otherwise centred, no larger than the screen.</summary>
    private void PlaceWindow() {
        if (settings.Window is { } place && Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(new Rectangle(place.X, place.Y, place.Width, place.Height)))) {
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(place.X, place.Y, place.Width, place.Height);
            if (place.Maximised) WindowState = FormWindowState.Maximized;
            return;
        }
        var area = Screen.PrimaryScreen?.WorkingArea.Size ?? new Size(1280, 720);
        Size = new Size(Math.Min(LogicalToDeviceUnits(1180), area.Width * 9 / 10), Math.Min(LogicalToDeviceUnits(760), area.Height * 9 / 10));
        StartPosition = FormStartPosition.CenterScreen;
    }

    private void ChooseFile() {
        using var dialog = new OpenFileDialog {
            Title = "Open a tune or a ROM file",
            Filter = "Tunes and ROM files (*.hre;*.bin)|*.hre;*.bin|Tunes (*.hre)|*.hre|ROM files (*.bin)|*.bin|All files (*.*)|*.*",
            CheckFileExists = true,
            ClientGuid = OpenRomDialog,
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) OpenFile(dialog.FileName);
    }

    private bool SaveTuneAs(TuneSession tune) {
        using var dialog = new SaveFileDialog {
            Title = "Save the tune as",
            Filter = "Tunes (*.hre)|*.hre|All files (*.*)|*.*",
            DefaultExt = "hre",
            AddExtension = true,
            OverwritePrompt = true,
            // A new tune goes where Windows last saved one.
            InitialDirectory = tune.Path is { } path ? Path.GetDirectoryName(path) : "",
            FileName = tune.Path is null ? tune.SuggestedName ?? "tune.hre" : tune.FileName,
            ClientGuid = SaveTuneDialog,
        };
        return dialog.ShowDialog(this) == DialogResult.OK && SaveTo(dialog.FileName);
    }

    internal void RunPageAction(PageAction action) {
        switch (action.Command) {
            case PageCommand.OpenFile:
                ChooseFile();
                break;
            case PageCommand.OpenRecent:
                OpenFile(action.Argument!);
                break;
            case PageCommand.NewTune:
                NewTune();
                break;
            case PageCommand.ExportRom:
                ExportRom();
                break;
            case PageCommand.MakeTune:
                MakeTuneFromRom();
                break;
            case PageCommand.StartTune:
                StartImportedTune();
                break;
            case PageCommand.BackToRom:
                if (tree.Nodes.Count > 0) tree.SelectedNode = tree.Nodes[0];
                ShowPage();
                tree.Select();
                break;
            case PageCommand.OpenLink:
                OpenLink(action.Argument!);
                break;
            case PageCommand.SaveAs:
                SaveAs();
                break;
            case PageCommand.Dismiss:
                problem = null;
                ShowPage();
                if (!page.FocusFirst()) tree.Select();
                break;
            case PageCommand.StopSupportReminders:
                settings.SupportReminders = false;
                problem = null;
                ShowPage();
                if (!page.FocusFirst()) tree.Select();
                Announce("No more reminders. Support on Ko-fi stays in the Help menu.");
                break;
        }
    }

    private void ToggleTechnical() {
        settings.ShowTechnical = !settings.ShowTechnical;
        technicalItem.Checked = settings.ShowTechnical;
        page.ShowTechnical = settings.ShowTechnical;
        Announce(settings.ShowTechnical ? "Technical details shown" : "Technical details hidden");
    }

    private void SetZoom(double zoom) {
        settings.TextZoom = Math.Clamp(Math.Round(zoom, 1), AppSettings.SmallestZoom, AppSettings.LargestZoom);
        ApplyTextSize();
        Announce($"Text size {settings.TextZoom:P0}");
    }

    /// <summary>
    /// Rebuilds the list, the page, the status bar and the title for the current session. With
    /// <paramref name="keepSelection"/>, used when the build of a tune ended, the entry selected in
    /// the list is selected again (the Overview when it is gone), the problem above the page stays,
    /// and the keyboard goes back to the control of the page that had it.
    /// </summary>
    private void ShowSession(bool keepSelection = false) {
        var selected = keepSelection ? tree.SelectedNode?.Tag : null;
        var focused = keepSelection ? FocusedInPage() : null;
        // Read before the list is made anew: choosing an entry in it shows its page from the top.
        var scrolled = -page.AutoScrollPosition.Y;
        var shownProblem = problem;
        using (tree.SuspendPainting()) {
            tree.Nodes.Clear();
            if (Session is { } session) {
                var overview = new TreeNode("Overview") { Tag = session, ToolTipText = "What this file is" };
                tree.Nodes.Add(overview);
                tree.Nodes.Add(new TreeNode("Notes") { Tag = ListPage.Notes, ToolTipText = "What you wrote about this tune" });
                AddCategories(session.Defs);
                tree.ExpandAll();
                tree.SelectedNode = overview;
            } else if (CurrentTune is { } tune) {
                var overview = new TreeNode("Overview") { Tag = tune, ToolTipText = "What this tune is, and how it fits the ECU" };
                tree.Nodes.Add(overview);
                // The notes are written in the ROM on screen: without one there is nowhere to write them.
                if (tune.Shown?.Document is not null) tree.Nodes.Add(new TreeNode("Notes") { Tag = ListPage.Notes, ToolTipText = "What you wrote about this tune" });
                tree.Nodes.Add(new TreeNode("Features") { Tag = ListPage.Features, ToolTipText = "What the program in this tune does, switched on or off" });
                AddCategories(tune.Shown?.Defs ?? []);
                tree.ExpandAll();
                tree.SelectedNode = NodeLike(selected) ?? overview;
            }
        }
        // A problem that only said the build was still running is out of date once it has ended.
        if (keepSelection) problem = ReferenceEquals(shownProblem, buildingProblem) ? null : shownProblem;
        // With no file open there is nothing to list: the page has the whole window.
        split.Panel1Collapsed = Session is null && CurrentTune is null;
        ShowEditState();
        ShowRecentFiles();
        ShowStatus();
        ShowTuneBar();
        ShowPage();
        // The table or setting that was on screen stays where it was scrolled to (a table keeps the cells
        // chosen in it, see PageView). Any other page starts at the top, where what came of the build is told.
        if (keepSelection && selected is ParamDef && tree.SelectedNode is { Tag: ParamDef } node && node == NodeLike(selected)) page.AutoScrollPosition = new Point(0, scrolled);
        // The control that had the keyboard may have gone with the problem that held it: the page keeps it all the same.
        if (focused is not null && !page.FocusNamed(focused) && !page.FocusFirst()) tree.Select();
    }

    /// <summary>The categories of the list, each with its tables and settings.</summary>
    private void AddCategories(IReadOnlyList<ParamDef> defs) {
        foreach (var category in ParamTree.Build(defs)) {
            var group = new TreeNode(category.Name) { Tag = category, ToolTipText = Details.Count(category.Params) };
            foreach (var def in category.Params) {
                group.Nodes.Add(new TreeNode(def.Name) { Tag = def, ToolTipText = def.Doc.Length > 0 ? def.Doc : Details.KindText(def) });
            }
            tree.Nodes.Add(group);
        }
    }

    /// <summary>The entry of the list that is of the same kind and name as one of a list made before; null for the first page or when there is none.</summary>
    private TreeNode? NodeLike(object? tag) {
        static bool Same(object? now, object before) => (now, before) switch {
            (ListPage a, ListPage b) => a == b,
            (ParamCategory a, ParamCategory b) => a.Name == b.Name,
            (ParamDef a, ParamDef b) => a.Name == b.Name && a.Category == b.Category,
            _ => false,
        };
        if (tag is null or TuneSession) return null;
        return tree.Nodes.Cast<TreeNode>().SelectMany(Descendants).FirstOrDefault(n => Same(n.Tag, tag));
    }

    /// <summary>The accessible name of the control of the page that has the keyboard, or of the nearest named control around it; null when the page does not have it.</summary>
    private string? FocusedInPage() => FocusInPage()?.Name;

    /// <summary>The control of the page that has the keyboard, and the name it is found again by (see <see cref="FocusedInPage"/>); null when the page does not have it.</summary>
    private (Control Holder, string Name)? FocusInPage() {
        var holder = KeyboardHolder();
        if (holder is null || holder == page || !page.Contains(holder)) return null;
        // A field being typed in, inside the cells, is named by the cells around it; a check box by its text.
        // A choice by the name of its group: two options may offer a choice of the same text, and the
        // group puts the keyboard back on its chosen choice.
        for (var control = holder; control is not null && control != page; control = control.Parent) {
            if (control is RadioButton && control.Parent is { AccessibleName: { Length: > 0 } group }) return (holder!, group);
            if (control.AccessibleName is { Length: > 0 } given) return (holder!, given);
            if (control is ButtonBase { Text.Length: > 0 } button) return (holder!, button.Text);
        }
        return null;
    }

    /// <summary>
    /// The control that has the keyboard, or has it again once the window is active: the one Windows
    /// gives the keys to while the window has them; otherwise the one each container of the window
    /// remembers as its active control, followed down. Null when there is none.
    /// </summary>
    private Control? KeyboardHolder() {
        if (ContainsFocus) {
            static IEnumerable<Control> All(Control parent) => parent.Controls.Cast<Control>().SelectMany(c => All(c).Prepend(c));
            return All(this).FirstOrDefault(c => c.Focused);
        }
        Control? holder = ActiveControl;
        while (holder is ContainerControl { ActiveControl: { } inner }) holder = inner;
        return holder is { IsDisposed: false } ? holder : null;
    }

    /// <summary>
    /// Whether the open ROM or tune may be left: it has no changes, or the user saved them or gave
    /// them up. What is being typed counts as a change.
    /// </summary>
    private bool LeaveRom() {
        page.FinishTyping();
        if (CurrentTune is { IsDirty: true } tune) {
            return AskAboutChanges(tune.FileName) switch {
                ChangesAnswer.Save => Save(),
                ChangesAnswer.Discard => true,
                _ => false,
            };
        }
        if (Session is not { Document.IsDirty: true } session) return true;
        return AskAboutChanges(session.FileName) switch {
            ChangesAnswer.Save => Save(),
            ChangesAnswer.Discard => true,
            _ => false,
        };
    }

    /// <summary>Whether the file is that of the open ROM or tune, by whatever path it is reached.</summary>
    private bool IsOpenFile(string path) => SaveTarget is { } open && FileIdentity.SameFile(path, open);

    private ChangesAnswer AskInDialog(string fileName) {
        using var ask = new ChangesForm(fileName, barFont ?? Font);
        ask.ShowDialog(this);
        return ask.Answer;
    }

    /// <summary>
    /// Brings what depends on the changes in line with them: the commands that undo, redo and
    /// save, the title and the status bar.
    /// </summary>
    private void ShowEditState() {
        var document = OpenDocument;
        // A name with an ampersand in it must not make an access key.
        static string Named(string command, string? step) => step is null ? command : $"{command} {step.Replace("&", "&&")}";
        undoItem.Text = Named("&Undo", document?.UndoLabel);
        redoItem.Text = Named("&Redo", document?.RedoLabel);
        undoItem.Enabled = document?.CanUndo == true;
        redoItem.Enabled = document?.CanRedo == true;
        closeItem.Enabled = Session is not null || CurrentTune is not null;
        // A tune whose ROM cannot be built cannot be changed, so there is nothing to save or export.
        saveItem.Enabled = saveAsItem.Enabled = Session is not null || CurrentTune is { CanBuild: true };
        notesItem.Enabled = Session is not null || CurrentTune?.Shown?.Document is not null;
        exportItem.Enabled = CurrentTune is { CanBuild: true, IsBuilding: false };
        // Without the assembler a new tune could never be built, changed or saved.
        newTuneItem.Enabled = tunes.Bases.Count > 0 && tunes.Build is not null;
        newTuneItem.AccessibleDescription = tunes.Bases.Count > 0 && tunes.Build is null ? Details.NewTuneUnavailable : newTuneTip;
        var importBar = Session is { } rom ? RomImports.Bar(rom, tunes) : null;
        makeTuneItem.Enabled = Session is not null && importBar is null;
        makeTuneItem.AccessibleDescription = Session is null ? Details.MakeTuneNoRom : importBar is { } bar ? Details.ImportBarWords(bar, Session.Pack) : Details.MakeTuneDescription;
        ShowCellCommands();
        var changed = CurrentTune is { } tune ? tune.IsDirty : document?.IsDirty == true;
        statusChanges.Available = changed;
        var fileName = Session?.FileName ?? CurrentTune?.FileName;
        Text = fileName is null ? AppName : $"{fileName}{(changed ? " (changes not saved)" : "")} - {AppName}";
    }

    /// <summary>The ROM on screen, of a file or of the build of a tune; null when there is none.</summary>
    private RomDocument? OpenDocument => Session?.Document ?? CurrentTune?.Shown?.Document;

    /// <summary>
    /// The commands that change the selected cells work on the table of the page: they are
    /// there when the page shows one that can be changed, and name its larger step.
    /// </summary>
    private void ShowCellCommands() {
        var grid = page.Grid is { ReadOnly: false } shown ? shown : null;
        changeCellsItem.Enabled = raiseMoreItem.Enabled = lowerMoreItem.Enabled = grid is not null;
        interpolateItem.Enabled = interpolateRowsItem.Enabled = interpolateColumnsItem.Enabled = smoothItem.Enabled = grid is not null;
        raiseMoreItem.Text = grid is null ? "Raise by a &larger step" : $"Raise by &{grid.LargeStepText}";
        lowerMoreItem.Text = grid is null ? "Lo&wer by a larger step" : $"Lo&wer by {grid.LargeStepText}";
    }

    /// <summary>Shows the page of what is selected, under the problem to report when there is one.</summary>
    private void ShowPage() {
        page.Page = BuildPage();
        ShowCellCommands();
    }

    private DetailPage BuildPage() {
        var page = Session is { } session ? tree.SelectedNode?.Tag switch {
            ParamDef def => Details.Param(session.Document, def),
            ParamCategory category => Details.Category(category),
            ListPage.Notes => Details.Notes(session, settings.NotesBesideRom),
            ListPage.Import => ImportPage(session),
            _ => Details.RomWithOffer(session, tunes),
        } : CurrentTune is { } tune ? TunePage(tune) : Details.Start(packs, packErrors, settings.RecentFiles, tunes);
        return problem is null ? page : page with { Blocks = [.. problem, .. page.Blocks] };
    }

    /// <summary>The page of what is selected in the list of a tune.</summary>
    private DetailPage TunePage(TuneSession tune) {
        var document = tune.Shown?.Document;
        switch (tree.SelectedNode?.Tag) {
            case ParamDef def when document is not null:
                var param = Details.Param(document, def);
                return document.IsReadOnly ? param with { Blocks = [Details.ReadOnlyNotice(tune), .. param.Blocks] } : param;
            case ParamCategory category:
                return Details.Category(category);
            case ListPage.Notes when document is not null:
                return Details.TuneNotes(tune);
            case ListPage.Features:
                return Details.Features(tune);
            default:
                return Details.Tune(tune);
        }
    }

    private void ShowRecentFiles() {
        recentMenu.DropDownItems.Clear();
        var number = 1;
        foreach (var path in settings.RecentFiles) {
            var item = new ToolStripMenuItem($"&{number++}  {Path.GetFileName(path)}   ({Path.GetDirectoryName(path)})");
            item.Click += (_, _) => OpenFile(path);
            Describe(item, $"Open {path}");
            recentMenu.DropDownItems.Add(item);
        }
        if (settings.RecentFiles.Count == 0) recentMenu.DropDownItems.Add(new ToolStripMenuItem("No recent files") { Enabled = false });
    }

    private void ShowStatus() {
        var session = Session;
        statusKind.Available = statusChecksum.Available = session is not null;
        statusFile.ForeColor = DarkTheme.Text;
        if (session is null && CurrentTune is { } tune) {
            // A tune has no checksum of its own: the ROM built from it is corrected when exported.
            var program = tune.Base.Manifest.Name;
            statusFile.Text = tune.FileName;
            statusFile.ToolTipText = tune.Path ?? "Not saved yet";
            statusFile.AccessibleName = $"Tune: {tune.Path ?? tune.FileName}";
            statusKind.Available = true;
            statusKind.Text = $"{program} program";
            statusKind.ToolTipText = "The program this tune is made on";
            statusKind.AccessibleName = $"Program: {program}";
            statusKind.ForeColor = DarkTheme.Text;
            statusChanges.ForeColor = DarkTheme.SeverityColor(Severity.Warning);
            return;
        }
        if (session is null) {
            statusFile.Text = "No file open";
            statusFile.AccessibleName = statusFile.ToolTipText = null;
            return;
        }
        statusFile.Text = session.FileName;
        statusFile.ToolTipText = session.Path;
        statusFile.AccessibleName = $"File: {session.Path}";
        statusKind.Text = session.Pack.Name;
        statusKind.ToolTipText = romKindTip;
        statusKind.ForeColor = DarkTheme.Text;
        statusChanges.ForeColor = DarkTheme.SeverityColor(Severity.Warning);
        statusKind.AccessibleName = $"Kind of ROM: {session.Pack.Name}";

        var (severity, tip) = session.Checksum switch {
            ChecksumState.Valid => (Severity.Good, "The self-check built into the ROM is correct: the file is intact. It is corrected each time the ROM is saved"),
            ChecksumState.Wrong => (Severity.Warning, "The self-check built into the ROM is wrong: the file may be damaged"),
            ChecksumState.None => (Severity.Info, "This kind of ROM has no self-check"),
            _ => throw new ArgumentOutOfRangeException(nameof(session)),
        };
        statusChecksum.Text = ChecksumWords(session.Checksum);
        statusChecksum.ToolTipText = tip;
        statusChecksum.ForeColor = session.Checksum == ChecksumState.None ? DarkTheme.TextDim : DarkTheme.SeverityColor(severity);
        var old = statusChecksum.Image;
        statusChecksum.Image = Glyphs.Render(Glyphs.For(severity), statusChecksum.ForeColor, LogicalToDeviceUnits((int)(16 * settings.TextZoom)));
        old?.Dispose();
    }

    /// <summary>Applies the user's text size to the window: the list and the page in the body size, the bars in the system size.</summary>
    private void ApplyTextSize() {
        var (body, bar) = (bodyFont, barFont);
        bodyFont = DarkTheme.BodyFont(Font, settings.TextZoom);
        barFont = DarkTheme.BarFont(Font, settings.TextZoom);
        tree.Font = page.Font = bodyFont;
        menu.Font = status.Font = tuneBar.Font = barFont;
        tree.ItemHeight = bodyFont.Height + LogicalToDeviceUnits(14);
        tree.Indent = bodyFont.Height;
        // The list grows with its text, as far as the window allows.
        var wanted = LogicalToDeviceUnits((int)(settings.ListWidth * settings.TextZoom));
        split.SplitterDistance = Math.Clamp(wanted, split.Panel1MinSize, Math.Max(split.Panel1MinSize, split.Width / 2));
        status.ImageScalingSize = new Size(LogicalToDeviceUnits((int)(16 * settings.TextZoom)), LogicalToDeviceUnits((int)(16 * settings.TextZoom)));
        ShowStatus();
        ShowTuneBar();
        largerItem.Enabled = settings.TextZoom < AppSettings.LargestZoom;
        smallerItem.Enabled = settings.TextZoom > AppSettings.SmallestZoom;
        body?.Dispose();
        bar?.Dispose();
    }

    /// <summary>Gives every part of the window its colours: at start, and when the user turns a Windows contrast theme on or off.</summary>
    private void ApplyTheme() {
        ApplyWindowTheme();
        menu.ApplyTheme();
        status.ApplyTheme();
        foreach (ToolStripMenuItem top in menu.Items) {
            top.DropDown.BackColor = DarkTheme.Surface;
            top.DropDown.ForeColor = DarkTheme.Text;
            // No command has a picture; only the View menu has a tick.
            if (top.DropDown is ToolStripDropDownMenu drop) (drop.ShowImageMargin, drop.ShowCheckMargin) = (false, top.DropDownItems.Contains(technicalItem));
        }
        technicalItem.Checked = settings.ShowTechnical;
        split.ApplyTheme();
        tree.ApplyTheme();
        tuneBar.BackColor = DarkTheme.Surface;
        tuneFileLabel.ForeColor = ecuLabel.ForeColor = untestedLabel.ForeColor = buildLabel.ForeColor = DarkTheme.Text;
        ecuSelector.ApplyTheme();
        page.Rebuild();
        ShowStatus();
        ShowTuneBar();
        Invalidate(true);
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e) {
        if (IsHandleCreated && e.Category is UserPreferenceCategory.Accessibility or UserPreferenceCategory.Color or UserPreferenceCategory.General) BeginInvoke(ApplyTheme);
    }

    /// <summary>Makes the tune the one of the window and follows it. The window does not follow its documents: the tune tells of every change of them.</summary>
    private void UseTune(TuneSession tune) {
        CurrentTune = tune;
        tune.ShownChanged += OnTuneShown;
        tune.TuneChanged += OnTuneChanged;
        tune.BuildingChanged += OnTuneBuilding;
        tune.EcuChanged += OnTuneEcu;
    }

    /// <summary>
    /// Completes when every tune the window let go of is closed, and every build of a program to
    /// compare a ROM with that the closing stopped has ended: its build stopped and returned, its
    /// build folder gone. The program waits a moment for it once the window has closed, so that the
    /// end of the process does not cut that short.
    /// </summary>
    internal Task WhenTunesClosed() {
        closing.RemoveAll(t => t.IsCompleted);
        return Task.WhenAll(closing);
    }

    /// <summary>Lets go of the open tune: its build stops and its build folder goes once the build has returned. Does not wait.</summary>
    private void DropTune() {
        if (CurrentTune is not { } tune) return;
        tune.ShownChanged -= OnTuneShown;
        tune.TuneChanged -= OnTuneChanged;
        tune.BuildingChanged -= OnTuneBuilding;
        tune.EcuChanged -= OnTuneEcu;
        CurrentTune = null;
        // An ECU the keys were on in the closed list was for this tune, and is not picked for the next.
        ecuSelector.DropPick();
        pickToTell = false;
        exportedNotice = null;
        tune.Dispose();
        if (tune.Closed is { IsCompleted: false } closed) closing.Add(closed);
    }

    /// <summary>
    /// A build ended: its tables are listed, and what was selected stays selected. A build that gave
    /// no ROM is told as the page tells it; when an ECU was picked, what came of it is told once its
    /// ROM is on screen.
    /// </summary>
    private void OnTuneShown() {
        ShowSession(keepSelection: true);
        if (CurrentTune is not { } tune) return;
        if (tune.Shown?.Document is null) {
            pickToTell = false;
            if (Details.BuildProblem(tune) is [PageBlock.Notice notice, ..]) Announce($"{notice.Heading}. {notice.Body}");
            return;
        }
        // The image already on screen, made read only at once while the ROM for the ECU picked is built: told once that is on screen.
        // An image of the program as it was before a feature or an option changed is not that ROM, though built for the same ECU.
        if (!pickToTell || tune.Shown.EcuId != tune.BuildEcu.Id || !tune.ShowsCurrentProgram) return;
        pickToTell = false;
        Announce(Details.ShownTold(tune));
    }

    /// <summary>
    /// The tune changed: the title, the commands, the row of the tune (its file name after a save)
    /// and the page follow, except the notes, which are being typed. The notice of an export goes:
    /// the ROM written no longer holds the tune.
    /// </summary>
    private void OnTuneChanged() {
        ShowEditState();
        ShowTuneBar();
        var dropped = DropExportedNotice();
        if (dropped || tree.SelectedNode?.Tag is not ListPage.Notes) ReviseKeepingFocus();
    }

    /// <summary>A build started or ended: the row of the tune and the first page of the tune say so.</summary>
    private void OnTuneBuilding() {
        ShowEditState();
        ShowTuneBar();
        if (tree.SelectedNode?.Tag is TuneSession) ReviseKeepingFocus();
    }

    /// <summary>Another ECU was picked: the row of the tune and its first page say so, and the notice of an export, which was for the ECU before, goes.</summary>
    private void OnTuneEcu() {
        var dropped = DropExportedNotice();
        ShowEditState();
        ShowTuneBar();
        if (dropped || tree.SelectedNode?.Tag is TuneSession) ReviseKeepingFocus();
    }

    /// <summary>Takes the notice of the last export from above the page. True when it was there.</summary>
    private bool DropExportedNotice() {
        var shown = exportedNotice is not null && ReferenceEquals(problem, exportedNotice);
        exportedNotice = null;
        if (shown) problem = null;
        return shown;
    }

    /// <summary>
    /// Picks the ECU of the open tune, as the selector does: its ROM is built at once. Nothing is
    /// asked, and the tune is not changed by it; what came of it is told when the ROM is on screen.
    /// </summary>
    internal void PickEcu(string id) {
        if (CurrentTune is not { } tune) return;
        var confirmed = tune.FirstEcuChoice && id == tune.EcuId;
        pickToTell = true;
        tune.PickEcu(id);
        // The ROM already on screen may have been shown again at once, and told.
        if (!pickToTell) return;
        if (tune.IsBuilding) {
            Announce(Details.BuildingTold(tune));
            return;
        }
        pickToTell = false;
        // Nothing is built: the pick is still told, as opening a tune tells it.
        if (!tune.CanBuild) Announce(Details.PickedUnbuiltTold(tune));
        else if (confirmed) Announce(tune.Fit.State == FitState.CannotBuild ? Details.ShownTold(tune) : Details.WithUntested($"The ROM is built for the {tune.Ecu.Name}", tune.Ecu));
    }

    /// <summary>
    /// Brings the row of the tune up to date: the file, the ECU picked, how the program fits it in
    /// words, with its symbol and colour, and whether its ROM is being built. Hidden while no tune is
    /// open. Filling the selector picks nothing: only the user does.
    /// </summary>
    private void ShowTuneBar() {
        if (CurrentTune is not { } tune) {
            tuneBar.Visible = false;
            return;
        }
        tuneFileLabel.Text = tune.FileName;
        tuneFileLabel.AccessibleName = $"Tune: {tune.FileName}";
        ecuSelector.SetChoices(tune.Choices, tune.EcuId);
        var severity = Details.FitSeverity(tune.Fit.State);
        var color = DarkTheme.SeverityColor(severity);
        var old = fitLabel.Image;
        fitLabel.Image = Glyphs.Render(Glyphs.For(severity), color, fitLabel.Font.Height);
        old?.Dispose();
        // Only the state is in its colour; that nobody has run the ECU yet is said apart, in plain
        // text, or a green "fits" would read as all good. A screen reader hears the whole line at once.
        fitLabel.ForeColor = color;
        fitLabel.Text = Details.FitWords(tune.Fit.State);
        fitLabel.AccessibleName = $"State: {Details.FitLine(tune.Fit, tune.Ecu)}";
        untestedLabel.Visible = !tune.Ecu.Tested;
        buildLabel.Text = $"Building the ROM for the {tune.BuildEcu.Name}...";
        buildLabel.Visible = tune.IsBuilding;
        tuneBar.Visible = true;
        // The symbol is part of the size of the state, and may have changed size alone.
        tuneBar.PerformLayout();
    }

    /// <summary>Shows the page of the tune again; the keyboard goes back to the control of the page that had it, made anew.</summary>
    private void ReviseKeepingFocus() {
        var focused = FocusInPage();
        page.Revise(BuildPage());
        PutFocusBack(focused);
    }

    /// <summary>
    /// Puts the keyboard back on the control of the page found by the name of the one that had it,
    /// when that one went as the page was made anew; a control that was kept (a table, the notes,
    /// a field being typed in) still has it, and is left alone.
    /// </summary>
    private void PutFocusBack((Control Holder, string Name)? focused) {
        if (focused is not { } before || (!before.Holder.IsDisposed && KeyboardHolder() == before.Holder)) return;
        // A control of that name may be gone with the notice that had it: the keyboard stays on the page all the same.
        if (!page.FocusNamed(before.Name) && !page.FocusFirst()) tree.Select();
    }

    /// <summary>
    /// A feature was switched on the page. The check box raised it as its state changed, and the
    /// page made anew for the change would take it away under its own feet: the change is made
    /// once the check box is done, and the keyboard is put back on the new one.
    /// </summary>
    private void SwitchFeature(string key, bool on) {
        if (CurrentTune is not { } tune) return;
        var label = tune.Base.Manifest.Features.FirstOrDefault(f => f.Key == key)?.Label ?? key;
        Later(() => {
            if (CurrentTune != tune) return;
            tune.SetFeature(key, on);
            page.FocusNamed(label);
            Announce($"{label} switched {(on ? "on" : "off")}. Building the ROM again.");
        });
    }

    /// <summary>A choice of an option was picked on the page; made once the choice is done, as a feature is.</summary>
    private void ChooseOption(string key, string choice) {
        if (CurrentTune is not { } tune) return;
        var option = tune.Base.Manifest.Options.FirstOrDefault(o => o.Key == key);
        var label = option?.Label ?? key;
        var chosen = option?.Choice(choice)?.Label ?? choice;
        Later(() => {
            if (CurrentTune != tune) return;
            tune.SetOption(key, choice);
            page.FocusNamed(label);
            Announce($"{label}: {chosen}. Building the ROM again.");
        });
    }

    /// <summary>Runs after the handler that is running has returned, on the window's thread.</summary>
    private void Later(Action action) {
        if (SynchronizationContext.Current is not { } context) {
            action();
            return;
        }
        context.Post(_ => {
            if (!IsDisposed) action();
        }, null);
    }

    /// <summary>Shows a problem above the page, with the keyboard on its first button, and tells a screen reader.</summary>
    private void ShowProblem(IReadOnlyList<PageBlock> blocks) {
        problem = blocks;
        ShowPage();
        page.FocusFirst();
        if (blocks[0] is PageBlock.Notice notice) Announce($"{notice.Heading}. {notice.Body}");
    }

    /// <summary>Something was told to a screen reader: for the tests, which hear no screen reader.</summary>
    internal event Action<string>? Announced;

    /// <summary>Tells a screen reader what just happened; it is also what a sighted user reads on the page.</summary>
    private void Announce(string text) {
        if (IsHandleCreated) AccessibilityObject.RaiseAutomationNotification(AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.MostRecent, text);
        Announced?.Invoke(text);
    }

    /// <summary>Tells what a command did: to a screen reader, and on the line under the table or the setting.</summary>
    private void Tell(string text) {
        page.Say(text);
        Announce(text);
    }

    private void ShowAbout() {
        using var about = new AboutForm(AppName, Details.ReportUrl, Details.SupportUrl);
        about.ShowDialog(this);
    }
}
