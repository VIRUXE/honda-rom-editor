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
    private const string ReportUrl = "https://github.com/VIRUXE/honda-rom-editor/issues";
    private const double ZoomStep = 0.1;

    /// <summary>Lets Windows remember the folder of this dialog apart from the other file dialogs to come.</summary>
    private static readonly Guid OpenRomDialog = new("6f6f2a55-7c0b-4a5e-9a57-1d2f7f1c8e01");

    private static readonly Guid SaveRomDialog = new("6f6f2a55-7c0b-4a5e-9a57-1d2f7f1c8e02");

    private readonly IReadOnlyList<DefinitionPack> packs;
    private readonly IReadOnlyList<ProjectException> packErrors;
    private readonly AppSettings settings;

    private IReadOnlyList<PageBlock>? problem;
    private Font? bodyFont;
    private Font? barFont;

    public MainForm(IReadOnlyList<DefinitionPack> packs, IReadOnlyList<ProjectException> packErrors, AppSettings settings) {
        this.packs = packs;
        this.packErrors = packErrors;
        this.settings = settings;

        AskAboutChanges = AskInDialog;
        InitializeComponent();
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
        page.ShowTechnical = this.settings.ShowTechnical;
        page.Smoothing = this.settings.Smoothing;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        ApplyTheme();
        ApplyTextSize();
        ShowSession();
    }

    /// <summary>The ROM that is open; null when none is.</summary>
    public RomSession? Session { get; private set; }

    internal TreeView Tree => tree;
    internal PageView Page => page;
    internal IEnumerable<string> StatusTexts => new[] { statusFile, statusChanges, statusKind, statusChecksum }.Where(l => l.Available).Select(l => l.Text ?? "");

    /// <summary>
    /// Asks what to do with the changes to the named file, which are not saved, before its ROM is
    /// left. A dialog asks the user; a test answers in its place.
    /// </summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, ChangesAnswer> AskAboutChanges { get; set; }

    /// <summary>
    /// Opens a ROM file, replacing the one that is open. A file that is missing, unreadable or
    /// not a ROM this version knows is explained at the top of the page, and what was open stays
    /// open. So it does when the open ROM has changes and the user chooses to go back to them.
    /// </summary>
    public void OpenRom(string path) {
        switch (RomSession.Open(path, packs)) {
            case OpenResult.Opened opened:
                if (!LeaveRom()) break;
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
                problem = Details.Problem(refused, packs.Count == 0 ? 0 : packs.Min(p => p.RomSize), offerOpen: Session is not null);
                ShowRecentFiles();
                ShowPage();
                page.FocusFirst();
                if (problem[0] is PageBlock.Notice notice) Announce($"{notice.Heading}. {notice.Body}");
                break;
        }
    }

    /// <summary>Closes the open ROM. Returns false when it has changes and the user chose to go back to them.</summary>
    public bool CloseRom() {
        if (!LeaveRom()) return false;
        Session = null;
        problem = null;
        ShowSession();
        return true;
    }

    /// <summary>Saves the open ROM to its file. Returns false when nothing was saved; the page then says why.</summary>
    public bool Save() => Session is { } session && SaveTo(session.Path);

    /// <summary>Asks for a file name and saves the open ROM there. Returns false when nothing was saved.</summary>
    public bool SaveAs() {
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
        if (Session?.Document is not { UndoLabel: { } label } document) return;
        document.Undo();
        Tell($"Undone: {label}");
    }

    /// <summary>Makes the change again that was taken back last.</summary>
    public void Redo() {
        if (page.Grid is { IsCurrentCellInEditMode: true } || page.Notes is { Focused: true }) return;
        if (Session?.Document is not { RedoLabel: { } label } document) return;
        document.Redo();
        Tell($"Redone: {label}");
    }

    /// <summary>
    /// Saves the open ROM to the given file, which becomes the file of the window. A file that
    /// cannot be written is explained at the top of the page, and the changes stay.
    /// </summary>
    internal bool SaveTo(string path) {
        if (Session is not { } session) return false;
        page.FinishTyping();
        switch (session.Save(path, settings.NotesBesideRom)) {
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
                page.Revise(BuildPage());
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
        if (Session is null) page.FocusFirst();
    }

    protected override void OnDragEnter(DragEventArgs drgevent) {
        base.OnDragEnter(drgevent);
        drgevent.Effect = drgevent.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
    }

    protected override void OnDragDrop(DragEventArgs drgevent) {
        base.OnDragDrop(drgevent);
        if (drgevent.Data is { } data && data.TryGetData(DataFormats.FileDrop, out string[]? files) && files is [var first, ..]) OpenRom(first);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
        // F6 moves between the list and the page, as in Explorer.
        if (keyData is not (Keys.F6 or (Keys.Shift | Keys.F6))) return base.ProcessCmdKey(ref msg, keyData);
        if (!split.Panel1Collapsed && !tree.ContainsFocus) tree.Select();
        else page.FocusFirst();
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
        var bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        settings.Window = new WindowPlace(bounds.X, bounds.Y, bounds.Width, bounds.Height, WindowState == FormWindowState.Maximized);
        if (!split.Panel1Collapsed) settings.ListWidth = (int)(split.SplitterDistance * 96 / DeviceDpi / settings.TextZoom);
    }

    protected override void Dispose(bool disposing) {
        if (disposing) {
            components?.Dispose();
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            bodyFont?.Dispose();
            barFont?.Dispose();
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

    private void OpenItem_Click(object? sender, EventArgs e) => ChooseRom();

    private void CloseItem_Click(object? sender, EventArgs e) => CloseRom();

    private void SaveItem_Click(object? sender, EventArgs e) => Save();

    private void SaveAsItem_Click(object? sender, EventArgs e) => SaveAs();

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

    private void ReportItem_Click(object? sender, EventArgs e) => OpenLink(ReportUrl);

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

    private void ChooseRom() {
        using var dialog = new OpenFileDialog {
            Title = "Open a ROM file",
            Filter = "ROM files (*.bin)|*.bin|All files (*.*)|*.*",
            CheckFileExists = true,
            ClientGuid = OpenRomDialog,
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) OpenRom(dialog.FileName);
    }

    internal void RunPageAction(PageAction action) {
        switch (action.Command) {
            case PageCommand.OpenFile:
                ChooseRom();
                break;
            case PageCommand.OpenRecent:
                OpenRom(action.Argument!);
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

    /// <summary>Rebuilds the list, the page, the status bar and the title for the current session.</summary>
    private void ShowSession() {
        using (tree.SuspendPainting()) {
            tree.Nodes.Clear();
            if (Session is { } session) {
                var overview = new TreeNode("Overview") { Tag = session, ToolTipText = "What this file is" };
                tree.Nodes.Add(overview);
                tree.Nodes.Add(new TreeNode("Notes") { Tag = ListPage.Notes, ToolTipText = "What you wrote about this tune" });
                foreach (var category in ParamTree.Build(session.Defs)) {
                    var group = new TreeNode(category.Name) { Tag = category, ToolTipText = Details.Count(category.Params) };
                    foreach (var def in category.Params) {
                        group.Nodes.Add(new TreeNode(def.Name) { Tag = def, ToolTipText = def.Doc.Length > 0 ? def.Doc : Details.KindText(def) });
                    }
                    tree.Nodes.Add(group);
                }
                tree.ExpandAll();
                tree.SelectedNode = overview;
            }
        }
        // With no file open there is nothing to list: the page has the whole window.
        split.Panel1Collapsed = Session is null;
        ShowEditState();
        ShowRecentFiles();
        ShowStatus();
        ShowPage();
    }

    /// <summary>
    /// Whether the open ROM may be left: it has no changes, or the user saved them or gave them
    /// up. What is being typed counts as a change.
    /// </summary>
    private bool LeaveRom() {
        page.FinishTyping();
        if (Session is not { Document.IsDirty: true } session) return true;
        return AskAboutChanges(session.FileName) switch {
            ChangesAnswer.Save => Save(),
            ChangesAnswer.Discard => true,
            _ => false,
        };
    }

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
        var document = Session?.Document;
        // A name with an ampersand in it must not make an access key.
        static string Named(string command, string? step) => step is null ? command : $"{command} {step.Replace("&", "&&")}";
        undoItem.Text = Named("&Undo", document?.UndoLabel);
        redoItem.Text = Named("&Redo", document?.RedoLabel);
        undoItem.Enabled = document?.CanUndo == true;
        redoItem.Enabled = document?.CanRedo == true;
        closeItem.Enabled = saveItem.Enabled = saveAsItem.Enabled = notesItem.Enabled = Session is not null;
        ShowCellCommands();
        var changed = document?.IsDirty == true;
        statusChanges.Available = changed;
        Text = Session is null ? AppName : $"{Session.FileName}{(changed ? " (changes not saved)" : "")} - {AppName}";
    }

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
        var page = Session is not { } session ? Details.Start(packs, packErrors, settings.RecentFiles) : tree.SelectedNode?.Tag switch {
            ParamDef def => Details.Param(session.Document, def),
            ParamCategory category => Details.Category(category),
            ListPage.Notes => Details.Notes(session, settings.NotesBesideRom),
            _ => Details.Rom(session),
        };
        return problem is null ? page : page with { Blocks = [.. problem, .. page.Blocks] };
    }

    private void ShowRecentFiles() {
        recentMenu.DropDownItems.Clear();
        var number = 1;
        foreach (var path in settings.RecentFiles) {
            var item = new ToolStripMenuItem($"&{number++}  {Path.GetFileName(path)}   ({Path.GetDirectoryName(path)})");
            item.Click += (_, _) => OpenRom(path);
            Describe(item, $"Open {path}");
            recentMenu.DropDownItems.Add(item);
        }
        if (settings.RecentFiles.Count == 0) recentMenu.DropDownItems.Add(new ToolStripMenuItem("No recent files") { Enabled = false });
    }

    private void ShowStatus() {
        var session = Session;
        statusKind.Available = statusChecksum.Available = session is not null;
        statusFile.ForeColor = DarkTheme.Text;
        if (session is null) {
            statusFile.Text = "No file open";
            statusFile.AccessibleName = statusFile.ToolTipText = null;
            return;
        }
        statusFile.Text = session.FileName;
        statusFile.ToolTipText = session.Path;
        statusFile.AccessibleName = $"File: {session.Path}";
        statusKind.Text = session.Pack.Name;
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
        menu.Font = status.Font = barFont;
        tree.ItemHeight = bodyFont.Height + LogicalToDeviceUnits(14);
        tree.Indent = bodyFont.Height;
        // The list grows with its text, as far as the window allows.
        var wanted = LogicalToDeviceUnits((int)(settings.ListWidth * settings.TextZoom));
        split.SplitterDistance = Math.Clamp(wanted, split.Panel1MinSize, Math.Max(split.Panel1MinSize, split.Width / 2));
        status.ImageScalingSize = new Size(LogicalToDeviceUnits((int)(16 * settings.TextZoom)), LogicalToDeviceUnits((int)(16 * settings.TextZoom)));
        ShowStatus();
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
        page.Rebuild();
        ShowStatus();
        Invalidate(true);
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e) {
        if (IsHandleCreated && e.Category is UserPreferenceCategory.Accessibility or UserPreferenceCategory.Color or UserPreferenceCategory.General) BeginInvoke(ApplyTheme);
    }

    /// <summary>Tells a screen reader what just happened; it is also what a sighted user reads on the page.</summary>
    private void Announce(string text) {
        if (IsHandleCreated) AccessibilityObject.RaiseAutomationNotification(AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.MostRecent, text);
    }

    /// <summary>Tells what a command did: to a screen reader, and on the line under the table or the setting.</summary>
    private void Tell(string text) {
        page.Say(text);
        Announce(text);
    }

    private void ShowAbout() {
        using var about = new AboutForm(AppName, ReportUrl, Details.SupportUrl);
        about.ShowDialog(this);
    }
}
