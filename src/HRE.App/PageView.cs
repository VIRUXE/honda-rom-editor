using System.ComponentModel;
using HRE.Core;

namespace HRE.App;

/// <summary>
/// Shows a <see cref="DetailPage"/> as real controls, so that a screen reader can read it, the
/// keyboard can walk it and its values can be copied: labels for text, read-only fields for
/// values, buttons for actions. It lays them out in one reading column and scrolls when the page
/// is taller than the view. All sizes come from the font, so the page follows the display
/// scaling and the user's text size.
/// </summary>
public sealed class PageView : Panel {
    /// <summary>The least width at which a picture of a table can be read, and its least height, in lines of text.</summary>
    private const float ChartWidth = 18f;

    private const float ChartHeight = 13f;

    private const TextFormatFlags Wrapped = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;

    /// <summary>Each part places its controls at (x, y) in the given width and returns the height it took.</summary>
    private readonly List<Func<int, int, int, int>> parts = [];

    private Font? titleFont;
    private Font? headingFont;
    private Font? glyphFont;
    private DetailPage? page;
    private TableGrid? grid;
    private TableGraph? graph;
    private TableSurface? surface;
    private SettingBox? setting;
    private SwitchBox? switchBox;
    private NotesBox? notesBox;
    private ThemedCheckBox? notesPlace;
    private Label? note;
    private bool arranging;
    private bool finishing;

    public PageView() {
        AutoScroll = true;
        DoubleBuffered = true;
        AccessibleName = "Details";
        BackColor = DarkTheme.Background;
        ForeColor = DarkTheme.Text;
    }

    /// <summary>The designer runs none of the program: placed on its surface, the page shows a table of example.</summary>
    public override ISite? Site {
        get => base.Site;
        set {
            base.Site = value;
            if (value is { DesignMode: true } && page is null) DesignSample.Show(this);
        }
    }

    /// <summary>A button of the page was pressed.</summary>
    public event Action<PageAction>? ActionInvoked;

    /// <summary>The button that shows or hides the technical sections was pressed.</summary>
    public event Action? TechnicalToggled;

    /// <summary>The table or the setting on the page has something to tell: what an action did, or why it did nothing.</summary>
    public event Action<string>? Announced;

    /// <summary>The choice of keeping the notes in a file beside the ROM was ticked (true) or cleared.</summary>
    public event Action<bool>? NotesPlaceChanged;

    /// <summary>The user switched a feature of a tune's program on (true) or off; the key says which. Not raised when the page is built.</summary>
    public event Action<string, bool>? FeatureSwitched;

    /// <summary>The user picked a choice of an option of a tune's program: the key of the option and the name of the choice. Not raised when the page is built.</summary>
    public event Action<string, string>? OptionChosen;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DetailPage? Page {
        get => page;
        set {
            page = value;
            AutoScrollPosition = Point.Empty;
            Rebuild();
        }
    }

    /// <summary>The cells of the table on the page; null when the page shows no table.</summary>
    public TableGrid? Grid => grid;

    /// <summary>The graph of the table on the page; null when the page shows no table.</summary>
    public TableGraph? Graph => graph;

    /// <summary>The surface of the table on the page; null when the page shows no table, or one of a single row or column.</summary>
    public TableSurface? Surface => surface;

    /// <summary>The field of the setting on the page; null when the page shows no setting that can be changed.</summary>
    public SettingBox? Setting => setting;

    /// <summary>The check box of the switch on the page; null when the page shows no switch.</summary>
    public SwitchBox? Switch => switchBox;

    /// <summary>The field of the notes; null when the page is not that of the notes.</summary>
    public NotesBox? Notes => notesBox;

    /// <summary>The choice of keeping the notes in a file beside the ROM; null when the page is not that of the notes.</summary>
    public CheckBox? NotesPlace => notesPlace;

    /// <summary>
    /// Writes what an action did on the line under the table or the setting, for those who do not
    /// hear it announced. A page without either has no such line.
    /// </summary>
    public void Say(string text) {
        if (note is null) return;
        note.Text = text;
        Arrange();
    }

    /// <summary>
    /// Takes what is being typed into a cell or into the setting as its value, as Enter would.
    /// Called before the document is saved or left, so that nothing typed is lost.
    /// </summary>
    public void FinishTyping() {
        grid?.EndEdit();
        setting?.FinishTyping();
    }

    /// <summary>Whether the technical sections of a page are shown.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowTechnical {
        get;
        set {
            if (field == value) return;
            field = value;
            Rebuild();
        }
    }

    /// <summary>How the cells were last smoothed, handed to the cells of every table the page shows.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public SmoothingChoice Smoothing {
        get;
        set {
            field = value;
            grid?.Smoothing = value;
        }
    } = new();

    /// <summary>How fuel tables are shown: the last choice made, which the next fuel table opens in.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public FuelView FuelView { get; set; }

    /// <summary>Gives the keyboard focus to the first thing on the page that takes it. False when nothing does.</summary>
    public bool FocusFirst() {
        var first = Controls.Cast<Control>().Where(c => c.TabStop && c.CanSelect).OrderBy(c => c.TabIndex).FirstOrDefault();
        first?.Select();
        return first is not null;
    }

    /// <summary>
    /// Gives the keyboard focus to the control of the page with this accessible name: a check box
    /// or a field by its name, a group of choices by the name of the group (its chosen choice, or
    /// its first when none is chosen). The page is made anew when it is revised, so whoever revised
    /// it puts the focus back with this. Putting the focus changes nothing: a choice that takes the
    /// focus is not taken, and nothing is raised. False when no control of that name can take the focus.
    /// </summary>
    public bool FocusNamed(string accessibleName) {
        foreach (var control in Descendants(this)) {
            var name = control.AccessibleName is { Length: > 0 } given ? given : control.Text;
            if (name != accessibleName) continue;
            var target = control.CanSelect
                ? control
                : Descendants(control).Where(c => c.CanSelect).OrderBy(c => c is not RadioButton { Checked: true }).FirstOrDefault();
            if (target is null) continue;
            SelectWithoutChoosing(target);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Selects a control as the keyboard does, except that a choice is not taken by it: a radio
    /// button checks itself when focus reaches it without a mouse button, which for the page would
    /// be a choice nobody made. The choice is made again by a press as usual once the focus is on it.
    /// </summary>
    private static void SelectWithoutChoosing(Control target) {
        if (target is not RadioButton { AutoCheck: true } radio) {
            target.Select();
            return;
        }
        radio.AutoCheck = false;
        try {
            radio.Select();
        } finally {
            if (radio.Focused || !radio.IsHandleCreated) {
                radio.AutoCheck = true;
            } else {
                // The window is not active: the focus, and the check that goes with it, come when it is. Press or arrival, whichever is first, is the end of it.
                void Restore(object? sender, EventArgs e) {
                    radio.Enter -= Restore;
                    radio.MouseDown -= Restore;
                    if (radio.IsHandleCreated) radio.BeginInvoke(() => radio.AutoCheck = true);
                    else radio.AutoCheck = true;
                }
                radio.Enter += Restore;
                radio.MouseDown += Restore;
            }
        }
    }

    private static IEnumerable<Control> Descendants(Control parent) {
        foreach (Control child in parent.Controls) {
            yield return child;
            foreach (var inner in Descendants(child)) yield return inner;
        }
    }

    /// <summary>
    /// Shows the page again after what it describes changed. The view stays where it was scrolled
    /// to, and the table keeps its selection and the keyboard focus.
    /// </summary>
    public void Revise(DetailPage page) {
        var scrolled = -AutoScrollPosition.Y;
        this.page = page;
        Rebuild();
        AutoScrollPosition = new Point(0, scrolled);
    }

    /// <summary>Creates the controls of the page anew: after the page, the colours or the font changed.</summary>
    public void Rebuild() {
        // A page asked for while what was typed is being taken in is the one made below, once it has been.
        if (finishing) return;
        // What is being typed into a table or a setting that goes with the old page is taken in, as
        // leaving the cell would: a number half typed when a build ends is kept, not dropped.
        finishing = true;
        try {
            if (grid is { IsCurrentCellInEditMode: true } typing && KeptGrid() != typing) typing.FinishTyping();
            if (setting is { } field && KeptSetting() != field) field.FinishTyping();
        } finally {
            finishing = false;
        }
        SuspendLayout();
        // The table or the setting of the page stays when the new page shows the same one: it has the selection and may have the focus.
        var keptGrid = KeptGrid();
        var keptSetting = KeptSetting();
        var keptSwitch = Page?.Blocks.OfType<PageBlock.Switch>().FirstOrDefault() is { } flag && switchBox is { } check && ReferenceEquals(check.Document, flag.Document) && check.Def == flag.Def ? check : null;
        // So do the notes, with what is selected in them; the choice of where they are kept goes with them.
        var keptNotes = Page?.Blocks.OfType<PageBlock.Notes>().FirstOrDefault() is { } notesBlock && notesBox is { } written && ReferenceEquals(written.Document, notesBlock.Document) ? written : null;
        var keptPlace = keptNotes is null || Page!.Blocks.OfType<PageBlock.Notes>().First().SideFile is null ? null : notesPlace;
        // The same table in another document (the ROM of a tune built again) is shown by cells made
        // anew; they take the cells chosen in the old ones and where they were scrolled to.
        var carried = keptGrid is null && grid is { } before && Page?.Blocks.OfType<PageBlock.Grid>().FirstOrDefault() is { } next && SameTable(before.Param, next.Def)
            ? (Current: before.CurrentCellAddress, Selected: before.SelectedRefs, Across: before.HorizontalScrollingOffset)
            : default((Point Current, IReadOnlyList<CellRef> Selected, int Across)?);
        // What the line under it said last stays too.
        var said = keptGrid is not null || keptSetting is not null || keptSwitch is not null ? note?.Text ?? "" : "";
        // The pictures of a table stay with its cells: the surface is as it was turned.
        if (keptGrid is null) (graph, surface) = (null, null);
        foreach (var old in Controls.Cast<Control>().ToArray()) {
            if (old != keptGrid && old != keptSetting && old != keptSwitch && old != keptNotes && old != keptPlace && old != graph && old != surface) old.Dispose();
        }
        this.grid = keptGrid;
        setting = keptSetting;
        switchBox = keptSwitch;
        notesBox = keptNotes;
        notesPlace = keptPlace;
        note = null;
        parts.Clear();
        titleFont?.Dispose();
        headingFont?.Dispose();
        glyphFont?.Dispose();
        titleFont = new Font(Font.FontFamily, Font.SizeInPoints * 1.9f, FontStyle.Bold);
        headingFont = new Font(Font, FontStyle.Bold);
        glyphFont = Glyphs.FontLike(Font, 1.25f);
        BackColor = DarkTheme.Background;
        ForeColor = DarkTheme.Text;

        if (Page is { } page) {
            // Large bold type sits a little to the right of its box; pull it back in line with the text under it.
            var title = NewLabel(page.Title, titleFont, DarkTheme.Text);
            parts.Add((x, y, width) => Fit(title, x - Em(0.2f), y, width));
            if (page.Subtitle.Length > 0) AddText(page.Subtitle, null, DarkTheme.TextDim, 0);
            foreach (var block in page.Blocks) {
                switch (block) {
                    case PageBlock.Paragraph paragraph:
                        AddText(paragraph.Value, null, DarkTheme.Text, 0.6f);
                        break;
                    case PageBlock.Notice notice:
                        AddNotice(notice);
                        break;
                    case PageBlock.Section section when ShowTechnical || !section.Technical:
                        AddSection(section);
                        break;
                    case PageBlock.Actions actions:
                        AddActions(actions);
                        break;
                    case PageBlock.Grid cells:
                        AddGrid(cells);
                        break;
                    case PageBlock.Setting setting:
                        AddSetting(setting);
                        break;
                    case PageBlock.Switch onOff:
                        AddSwitch(onOff);
                        break;
                    case PageBlock.Notes notes:
                        AddNotes(notes);
                        break;
                    case PageBlock.Feature feature:
                        AddFeature(feature);
                        break;
                    case PageBlock.Choice choice:
                        AddChoice(choice);
                        break;
                }
            }
            if (page.Blocks.Any(b => b is PageBlock.Section { Technical: true })) {
                var toggle = NewButton(ShowTechnical ? "Hide technical details" : "Show technical details", primary: false);
                toggle.Click += (_, _) => TechnicalToggled?.Invoke();
                parts.Add((x, y, _) => {
                    toggle.Location = new Point(x, y + Em(1f));
                    return toggle.Height + Em(1f);
                });
            }
        }
        note?.Text = said;
        var index = 0;
        foreach (Control control in Controls) control.TabIndex = index++;
        ResumeLayout();
        Arrange();
        if (carried is { } state && grid is { } made) Choose(made, state.Current, state.Selected, state.Across);
    }

    /// <summary>Whether two descriptions are of the same table: the same name, in the same category, of the same size.</summary>
    private static bool SameTable(ParamDef a, ParamDef b) =>
        a.Name == b.Name && a.Category == b.Category && a.Kind is ParamKind.Table x && b.Kind is ParamKind.Table y && (x.Rows, x.Cols) == (y.Rows, y.Cols);

    /// <summary>Chooses in the cells the cell the keyboard is on and the cells selected, and scrolls them across as they were.</summary>
    private static void Choose(TableGrid grid, Point current, IReadOnlyList<CellRef> selected, int across) {
        if (current is { X: >= 0, Y: >= 0 }) grid.CurrentCell = grid[current.X, current.Y];
        grid.ClearSelection();
        foreach (var cell in selected) grid[cell.Col, cell.Row].Selected = true;
        if (across > 0) grid.HorizontalScrollingOffset = across;
    }

    /// <summary>The table on the page when the page shows the same one, of the same document; null otherwise.</summary>
    private TableGrid? KeptGrid() =>
        Page?.Blocks.OfType<PageBlock.Grid>().FirstOrDefault() is { } table && grid is { } shown && ReferenceEquals(shown.Document, table.Document) && shown.Param == table.Def ? shown : null;

    /// <summary>The field of the setting on the page when the page shows the same one, of the same document; null otherwise.</summary>
    private SettingBox? KeptSetting() =>
        Page?.Blocks.OfType<PageBlock.Setting>().FirstOrDefault() is { } value && setting is { } box && ReferenceEquals(box.Document, value.Document) && box.Def == value.Def ? box : null;

    protected override void OnClientSizeChanged(EventArgs e) {
        base.OnClientSizeChanged(e);
        Arrange();
    }

    protected override void OnFontChanged(EventArgs e) {
        base.OnFontChanged(e);
        Rebuild();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
        // The page scrolls from the keyboard wherever the focus is inside it.
        var step = keyData switch {
            Keys.PageDown => ClientSize.Height * 9 / 10,
            Keys.PageUp => -ClientSize.Height * 9 / 10,
            Keys.Control | Keys.End => int.MaxValue / 2,
            Keys.Control | Keys.Home => -int.MaxValue / 2,
            _ => 0,
        };
        // In the table these keys move between cells, and the page follows the cell; in the notes they move in the text.
        if (step == 0 || grid?.ContainsFocus == true || notesBox?.Focused == true) return base.ProcessCmdKey(ref msg, keyData);
        AutoScrollPosition = new Point(0, Math.Max(0, -AutoScrollPosition.Y + step));
        return true;
    }

    /// <summary>
    /// Where to scroll when a control takes the focus. The table is taller than most views, and
    /// bringing its top into view would move it away under the pointer: the page follows the
    /// cell instead (<see cref="RevealCell"/>).
    /// </summary>
    protected override Point ScrollToControl(Control activeControl) =>
        // A picture taken hold of with the mouse must not move away under the pointer either.
        activeControl == grid || (activeControl is TableChart && MouseButtons != MouseButtons.None) ? DisplayRectangle.Location : base.ScrollToControl(activeControl);

    protected override void Dispose(bool disposing) {
        if (disposing) {
            titleFont?.Dispose();
            headingFont?.Dispose();
            glyphFont?.Dispose();
        }
        base.Dispose(disposing);
    }

    /// <summary>A length in units of the line height, which follows scaling and text size.</summary>
    private int Em(float lines) => (int)Math.Round(Font.Height * lines);

    /// <summary>Places every part, top to bottom, in a column no wider than is comfortable to read.</summary>
    private void Arrange() {
        if (arranging || parts.Count == 0) return;
        arranging = true;
        SuspendLayout();
        var margin = Em(1.25f);
        var width = Math.Clamp(ClientSize.Width - 2 * margin, Em(10f), Em(42f));
        var y = margin + AutoScrollPosition.Y;
        foreach (var part in parts) y += part(margin, y, width);
        AutoScrollMargin = new Size(0, margin);
        ResumeLayout();
        arranging = false;
    }

    /// <summary>Sizes a control to its wrapped text in the given width, and places it. Returns its height.</summary>
    private static int Fit(Control control, int x, int y, int width) {
        const int Slack = 8; // what labels and text fields keep free around their text
        var height = TextRenderer.MeasureText(control.Text, control.Font, new Size(Math.Max(width - Slack, 1), int.MaxValue), Wrapped).Height + 2;
        control.SetBounds(x, y, width, height);
        return height;
    }

    private Label NewLabel(string text, Font? font, Color color) {
        var label = new Label { Text = text, ForeColor = color, AutoSize = false, UseMnemonic = false };
        if (font is not null) label.Font = font;
        Controls.Add(label);
        return label;
    }

    /// <summary>A value that can be reached with Tab, selected and copied.</summary>
    private TextBox NewValue(string name, string text) {
        var box = new TextBox {
            Text = text,
            AccessibleName = name,
            ReadOnly = true,
            Multiline = true,
            WordWrap = true,
            BorderStyle = BorderStyle.None,
            VisualStylesMode = VisualStylesMode.Classic,
            BackColor = DarkTheme.Background,
            ForeColor = DarkTheme.Text,
        };
        box.Enter += (_, _) => box.SelectAll();
        box.Leave += (_, _) => box.DeselectAll();
        Controls.Add(box);
        return box;
    }

    private ThemedButton NewButton(string text, bool primary) {
        var button = new ThemedButton {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(Em(0.5f), Em(0.15f), Em(0.5f), Em(0.15f)),
            UseMnemonic = false,
            Primary = primary,
        };
        Controls.Add(button);
        return button;
    }

    private void AddText(string text, Font? font, Color color, float gapBefore) {
        var label = NewLabel(text, font, color);
        parts.Add((x, y, width) => Em(gapBefore) + Fit(label, x, y + Em(gapBefore), width));
    }

    private void AddHeading(string text) => AddText(text, headingFont, DarkTheme.Text, 1.1f);

    private void AddNotice(PageBlock.Notice notice) {
        var box = new NoticeBox(notice, headingFont!, glyphFont);
        Controls.Add(box);
        parts.Add((x, y, width) => {
            box.SetBounds(x, y + Em(0.8f), width, box.Arrange(width));
            return box.Height + Em(0.8f);
        });
    }

    private void AddSection(PageBlock.Section section) {
        AddHeading(section.Heading);
        var rows = new List<(Label? Label, Control Value)>();
        foreach (var row in section.Rows) {
            if (row.Label.Length > 0) rows.Add((NewLabel(row.Label, null, DarkTheme.TextDim), NewValue(row.Label, row.Value)));
            // Running text is read, not copied; in a technical section even a bare line is worth copying.
            else rows.Add((null, section.Technical ? NewValue(section.Heading, row.Value) : NewLabel(row.Value, null, DarkTheme.Text)));
        }
        parts.Add((x, y, width) => {
            var gap = Em(0.75f);
            var widest = rows.Where(r => r.Label is not null).Select(r => TextRenderer.MeasureText(r.Label!.Text, Font).Width).DefaultIfEmpty(0).Max();
            var labelWidth = Math.Min(widest + gap, width / 3);
            var height = Em(0.35f);
            foreach (var (label, value) in rows) {
                var taken = label is null
                    ? Fit(value, x, y + height, width)
                    : Math.Max(Fit(label, x, y + height, labelWidth), Fit(value, x + labelWidth + gap, y + height, width - labelWidth - gap));
                height += taken + Em(0.3f);
            }
            return height;
        });
    }

    private void AddGrid(PageBlock.Grid block) {
        if (this.grid is null) {
            this.grid = new TableGrid(block.Document, block.Def) { Smoothing = Smoothing };
            this.grid.View = FuelView;
            this.grid.Announced += text => {
                Say(text);
                Announced?.Invoke(text);
            };
            this.grid.ContentSizeChanged += () => {
                Arrange();
                RevealCell();
            };
            this.grid.CurrentCellChanged += (_, _) => RevealCell();
            this.grid.Enter += (_, _) => RevealCell();
            Controls.Add(this.grid);
            var table = (ParamKind.Table)block.Def.Kind;
            if (table.Rows > 1 && table.Cols > 1) surface = new TableSurface(this.grid);
            if (table.Rows * table.Cols > 0) graph = new TableGraph(this.grid);
            foreach (var chart in Charts()) {
                // Which cell a picture moved to is for a screen reader; the cells show it to the eye.
                chart.Announced += text => Announced?.Invoke(text);
                Controls.Add(chart);
            }
        } else {
            this.grid.ApplyTheme();
        }
        var grid = this.grid;
        // A fuel table can be shown three ways; the choice comes before the cells it changes.
        if (grid.HasFuelViews) AddFuelViews(grid);
        // The tab order is the order of the controls: the table comes after what was created before it.
        Controls.SetChildIndex(grid, Controls.Count - 1);
        // What the last action did, for those who do not hear it announced. It keeps its line, so nothing moves when it speaks.
        var note = this.note = NewLabel("", null, DarkTheme.Text);
        var charts = Charts().ToArray();
        foreach (var chart in charts) Controls.SetChildIndex(chart, Controls.Count - 1);
        parts.Add((x, y, width) => {
            var (gap, top) = (Em(0.8f), y + Em(0.8f));
            // The table may be wider than the reading column, up to the width of the view.
            var room = ClientSize.Width - x - Em(1.25f);
            var size = grid.FitSize(room);
            grid.SetBounds(x, top, size.Width, size.Height);
            // The pictures stand beside the cells, where a change shows in them at once, when the view is wide enough.
            var column = Math.Max(size.Width, Em(12f));
            var beside = charts.Length > 0 && room - column - 2 * gap >= Em(ChartWidth);
            var noteHeight = Math.Max(Fit(note, x, grid.Bottom + Em(0.4f), beside ? column : width), Em(1f));
            var bottom = grid.Bottom + Em(0.4f) + noteHeight;
            if (beside) {
                // As tall together as the cells, each no lower than can be read.
                var each = Math.Max((bottom - top - (charts.Length - 1) * gap) / charts.Length, Em(ChartHeight));
                for (var i = 0; i < charts.Length; i++) {
                    charts[i].SetBounds(x + column + 2 * gap, top + i * (each + gap), Math.Min(room - column - 2 * gap, Em(2 * ChartWidth)), each);
                }
                bottom = Math.Max(bottom, charts[^1].Bottom);
            } else {
                // Under the cells: side by side where both have room, one over the other where not.
                var across = room >= charts.Length * Em(ChartWidth) + (charts.Length - 1) * gap;
                var each = across ? Math.Min((room - (charts.Length - 1) * gap) / charts.Length, Em(2 * ChartWidth)) : Math.Max(Math.Min(room, Em(2 * ChartWidth)), Em(10f));
                var under = bottom + gap;
                for (var i = 0; i < charts.Length; i++) {
                    charts[i].SetBounds(across ? x + i * (each + gap) : x, across ? under : under + i * (Em(1.25f * ChartHeight) + gap), each, Em(1.25f * ChartHeight));
                }
                bottom = charts.Length > 0 ? charts[^1].Bottom : bottom;
            }
            return bottom - y;
        });
        // Under the cells: nothing but the name of the table stands between the tuner and the table.
        AddText(Details.GridHelp, null, DarkTheme.TextDim, 0.2f);
        if (grid.HasFuelViews) AddText(Details.FuelViewHelp, null, DarkTheme.TextDim, 0.4f);
        if (charts.Length > 0) AddText(Details.ChartHelp(block.Def), null, DarkTheme.TextDim, 0.4f);
    }

    /// <summary>The three ways of showing a fuel table, as a group of choices one beside the other.</summary>
    private void AddFuelViews(TableGrid grid) {
        var group = new Panel { AccessibleName = "Show the fuel as", AccessibleRole = AccessibleRole.Grouping, BackColor = DarkTheme.Background };
        var choices = new List<ThemedRadioButton>();
        foreach (var (view, text, description) in new[] {
            (FuelView.Stored, "Stored value", "The number the engine computer keeps. Bigger means more fuel."),
            (FuelView.Time, "Injector time (ms)", "How long the injectors stay open each time, in milliseconds."),
            (FuelView.Duty, "Duty cycle (%)", $"How much of the time the injectors are open, in percent. Cells over {FuelViews.DutyLimit:0} percent are marked."),
        }) {
            var choice = new ThemedRadioButton { Text = text, AutoSize = true, UseMnemonic = false, Checked = grid.View == view, AccessibleDescription = description, ForeColor = DarkTheme.Text, BackColor = DarkTheme.Background };
            choice.CheckedChanged += (_, _) => {
                if (!choice.Checked) return;
                grid.View = FuelView = view;
                Announced?.Invoke($"{grid.Def.Name} shown as {Details.FuelViewWords(view)}");
            };
            group.Controls.Add(choice);
            choices.Add(choice);
        }
        AddChoiceGroup(group, choices);
    }

    /// <summary>A group of choices, one beside the other while they fit and one under the other where not.</summary>
    private void AddChoiceGroup(Panel group, List<ThemedRadioButton> choices) {
        Controls.Add(group);
        Controls.SetChildIndex(group, Controls.Count - 1);
        parts.Add((x, y, width) => {
            var (gap, left, top, rowHeight) = (Em(1.2f), 0, 0, 0);
            foreach (var choice in choices) {
                var size = choice.GetPreferredSize(Size.Empty);
                if (left > 0 && left + size.Width > width) (left, top, rowHeight) = (0, top + rowHeight + Em(0.2f), 0);
                choice.SetBounds(left, top, size.Width, size.Height);
                left += size.Width + gap;
                rowHeight = Math.Max(rowHeight, size.Height);
            }
            group.SetBounds(x, y + Em(0.8f), width, top + rowHeight);
            return Em(0.8f) + group.Height;
        });
    }

    /// <summary>
    /// Raises an event of the page once the control that caused it has returned from its own
    /// handler, so that whoever listens can revise the page without taking the control away under
    /// its own feet. A page that is not on screen has nothing to wait for.
    /// </summary>
    private void Raise(Action raise) {
        if (!IsHandleCreated) {
            raise();
            return;
        }
        BeginInvoke(() => {
            if (!IsDisposed) raise();
        });
    }

    /// <summary>A feature of a tune's program: a check box that says what it is, and what it does under it.</summary>
    private void AddFeature(PageBlock.Feature block) {
        var box = new ThemedCheckBox { Text = block.Label, UseMnemonic = false, AccessibleName = block.Label, AccessibleDescription = block.Doc, Checked = block.On, Enabled = block.Enabled };
        box.CheckedChanged += (_, _) => {
            var on = box.Checked;
            Raise(() => FeatureSwitched?.Invoke(block.Key, on));
        };
        Controls.Add(box);
        parts.Add((x, y, width) => {
            var size = box.GetPreferredSize(new Size(width, 0));
            box.SetBounds(x, y + Em(1f), Math.Min(size.Width, width), size.Height);
            return Em(1f) + box.Height;
        });
        if (block.Doc.Length > 0) AddText(block.Doc, null, DarkTheme.TextDim, 0.1f);
    }

    /// <summary>An option of a tune's program: its name as a heading, a group of its choices, and what it does under them.</summary>
    private void AddChoice(PageBlock.Choice block) {
        AddHeading(block.Label);
        var group = new Panel { AccessibleName = block.Label, AccessibleDescription = block.Doc, AccessibleRole = AccessibleRole.Grouping, BackColor = DarkTheme.Background };
        var choices = new List<ThemedRadioButton>();
        foreach (var choice in block.Choices) {
            var radio = new ThemedRadioButton {
                Text = choice.Label,
                AutoSize = true,
                UseMnemonic = false,
                Checked = choice.Name == block.Chosen,
                AccessibleDescription = choice.Doc,
                Enabled = block.Enabled,
                ForeColor = DarkTheme.Text,
                BackColor = DarkTheme.Background,
            };
            radio.CheckedChanged += (_, _) => {
                if (radio.Checked) Raise(() => OptionChosen?.Invoke(block.Key, choice.Name));
            };
            group.Controls.Add(radio);
            choices.Add(radio);
        }
        AddChoiceGroup(group, choices);
        if (block.Doc.Length > 0) AddText(block.Doc, null, DarkTheme.TextDim, 0.4f);
    }

    /// <summary>The pictures of the table on the page, top to bottom.</summary>
    private IEnumerable<TableChart> Charts() => new TableChart?[] { surface, graph }.OfType<TableChart>();

    private void AddSetting(PageBlock.Setting block) {
        if (setting is null) {
            setting = new SettingBox(block.Document, block.Def);
            setting.Announced += text => {
                Say(text);
                Announced?.Invoke(text);
            };
            Controls.Add(setting);
        }
        setting.ApplyTheme();
        Controls.SetChildIndex(setting, Controls.Count - 1);
        var box = setting;
        var unit = block.Def.Unit.Length > 0 ? NewLabel(block.Def.Unit, null, DarkTheme.TextDim) : null;
        var note = this.note = NewLabel("", null, DarkTheme.Text);
        parts.Add((x, y, width) => {
            // Room for the largest value it can take, and for the two small buttons.
            var widest = TextRenderer.MeasureText(box.Maximum.ToString("F" + box.DecimalPlaces, System.Globalization.CultureInfo.InvariantCulture), Font).Width;
            box.SetBounds(x, y + Em(0.8f), Math.Min(widest + Em(3f), width), box.PreferredHeight);
            if (unit is not null) {
                var size = TextRenderer.MeasureText(unit.Text, Font);
                unit.SetBounds(box.Right + Em(0.5f), box.Top + (box.Height - size.Height) / 2, size.Width + 8, size.Height);
            }
            var noteHeight = Math.Max(Fit(note, x, box.Bottom + Em(0.4f), width), Em(1f));
            return Em(0.8f) + box.Height + Em(0.4f) + noteHeight;
        });
        AddText(Details.SettingHelp, null, DarkTheme.TextDim, 0.2f);
    }

    private void AddSwitch(PageBlock.Switch block) {
        if (switchBox is null) {
            switchBox = new SwitchBox(block.Document, block.Def);
            switchBox.Announced += text => {
                Say(text);
                Announced?.Invoke(text);
            };
            Controls.Add(switchBox);
        }
        switchBox.ApplyTheme();
        Controls.SetChildIndex(switchBox, Controls.Count - 1);
        var box = switchBox;
        var note = this.note = NewLabel("", null, DarkTheme.Text);
        parts.Add((x, y, width) => {
            var size = box.GetPreferredSize(new Size(width, 0));
            box.SetBounds(x, y + Em(0.8f), Math.Min(size.Width, width), size.Height);
            var noteHeight = Math.Max(Fit(note, x, box.Bottom + Em(0.4f), width), Em(1f));
            return Em(0.8f) + box.Height + Em(0.4f) + noteHeight;
        });
        AddText(Details.SwitchHelp, null, DarkTheme.TextDim, 0.2f);
    }

    /// <summary>
    /// The notes: a field as wide as the reading column and about as tall as the view, what they
    /// are for under it, then the choice of where they are kept and what that means.
    /// </summary>
    private void AddNotes(PageBlock.Notes block) {
        if (notesBox is null) {
            notesBox = new NotesBox(block.Document);
            Controls.Add(notesBox);
        }
        // Notes kept in a tune have no side file, and so no choice of where they are kept.
        if (block.SideFile is { } sideFile && notesPlace is null) {
            var created = notesPlace = new ThemedCheckBox { Text = "Keep the notes in a separate file beside the ROM file", UseMnemonic = false, Checked = block.Beside };
            created.AccessibleName = created.Text;
            created.CheckedChanged += (_, _) => {
                NotesPlaceChanged?.Invoke(created.Checked);
                Announced?.Invoke(created.Checked ? $"The notes will be kept in {Path.GetFileName(sideFile)} from the next save" : "The notes will be kept in the ROM file from the next save");
            };
            Controls.Add(created);
        }
        var (box, place) = (notesBox, notesPlace);
        box.ApplyTheme();
        place?.ApplyTheme();
        Controls.SetChildIndex(box, Controls.Count - 1);
        parts.Add((x, y, width) => {
            // Room to write in, with what is said under the field still in view; never less than a few lines.
            var lines = Math.Max(6, (ClientSize.Height - Em(17f)) / Font.Height);
            box.SetBounds(x, y + Em(0.8f), width, lines * Font.Height + Em(0.6f));
            return Em(0.8f) + box.Height;
        });
        AddText(Details.NotesHelp, null, DarkTheme.TextDim, 0.4f);
        if (place is null || block.SideFile is null) return;
        Controls.SetChildIndex(place, Controls.Count - 1);
        parts.Add((x, y, width) => {
            var size = place.GetPreferredSize(new Size(width, 0));
            place.SetBounds(x, y + Em(1.1f), Math.Min(size.Width, width), size.Height);
            return Em(1.1f) + place.Height;
        });
        AddText(Details.NotesPlaceHelp(block.SideFile), null, DarkTheme.TextDim, 0.2f);
    }

    /// <summary>Scrolls the page so that the cell the keyboard is on is in view.</summary>
    private void RevealCell() {
        // A cell chosen in a picture is looked at there: the page stays where it is.
        if (Charts().Any(c => c.Focused)) return;
        if (arranging || this.grid is not { CurrentCellAddress: { X: >= 0, Y: >= 0 } at } grid) return;
        var cell = grid.GetCellDisplayRectangle(at.X, at.Y, cutOverflow: false);
        if (cell.IsEmpty) return;
        cell.Offset(grid.Location);
        var margin = Em(0.5f);
        var move = cell.Top - margin < 0 ? cell.Top - margin : cell.Bottom + margin > ClientSize.Height ? cell.Bottom + margin - ClientSize.Height : 0;
        if (move != 0) AutoScrollPosition = new Point(0, Math.Max(0, -AutoScrollPosition.Y + move));
    }

    private void AddActions(PageBlock.Actions actions) {
        if (actions.Heading is { } heading) AddHeading(heading);
        var buttons = new List<Button>();
        foreach (var action in actions.Items) {
            var button = NewButton(action.Label, action.Primary);
            if (action.Argument is { } argument) button.AccessibleDescription = argument;
            button.Click += (_, _) => ActionInvoked?.Invoke(action);
            buttons.Add(button);
        }
        // A list under a heading runs down the page; a few buttons side by side otherwise.
        var stacked = actions.Heading is not null;
        parts.Add((x, y, width) => {
            var gap = Em(0.5f);
            var (left, top, rowHeight) = (x, y + Em(0.8f), 0);
            foreach (var button in buttons) {
                if (left > x && (stacked || left + button.Width > x + width)) (left, top, rowHeight) = (x, top + rowHeight + gap, 0);
                button.Location = new Point(left, top);
                left += button.Width + gap;
                rowHeight = Math.Max(rowHeight, button.Height);
            }
            return top + rowHeight - y;
        });
    }

    /// <summary>A notice: a coloured edge, a symbol, a heading and a sentence, on a card.</summary>
    private sealed class NoticeBox : Panel {
        private readonly Label? glyph;
        private readonly Label heading;
        private readonly Label body;
        private readonly Color edge;

        public NoticeBox(PageBlock.Notice notice, Font headingFont, Font? glyphFont) {
            edge = DarkTheme.SeverityColor(notice.Severity);
            BackColor = DarkTheme.Card;
            AccessibleRole = notice.Severity is Severity.Warning or Severity.Problem ? AccessibleRole.Alert : AccessibleRole.Grouping;
            AccessibleName = notice.Heading;
            AccessibleDescription = notice.Body;
            if (glyphFont is not null) {
                // The symbol repeats what the heading says; a screen reader has no use for it.
                glyph = new Label { Text = Glyphs.For(notice.Severity), Font = glyphFont, ForeColor = edge, UseMnemonic = false, AccessibleRole = AccessibleRole.None };
                Controls.Add(glyph);
            }
            heading = new Label { Text = notice.Heading, Font = headingFont, ForeColor = DarkTheme.Text, UseMnemonic = false };
            body = new Label { Text = notice.Body, ForeColor = DarkTheme.Text, UseMnemonic = false };
            Controls.Add(heading);
            Controls.Add(body);
        }

        /// <summary>Places the symbol and the two texts for the given width. Returns the height the notice needs.</summary>
        public int Arrange(int width) {
            var em = Font.Height;
            var (pad, edge) = (em * 3 / 4, Math.Max(em / 5, 3));
            var textLeft = edge + pad + (glyph is null ? 0 : em * 2);
            glyph?.SetBounds(edge + pad - em / 4, pad - em / 8, em * 2, em * 3 / 2);
            var y = pad + Fit(heading, textLeft, pad, width - textLeft - pad);
            y += em / 6 + Fit(body, textLeft, y + em / 6, width - textLeft - pad);
            return y + pad;
        }

        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            using var brush = new SolidBrush(edge);
            e.Graphics.FillRectangle(brush, 0, 0, Math.Max(Font.Height / 5, 3), Height);
            if (!DarkTheme.HighContrast) return;
            using var pen = new Pen(DarkTheme.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
