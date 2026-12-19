using System.ComponentModel;
using System.Runtime.InteropServices;
using HRE.Core;

namespace HRE.App;

/// <summary>
/// The cells of a table, to read and to change. It is the standard grid of Windows Forms, which
/// brings the keyboard and what a screen reader needs, with the cells drawn here: each in a
/// colour that runs from the smallest value of the table to the largest, the selection, where the
/// engine is running and how often it has been in each cell.
/// </summary>
public sealed class TableGrid : DataGridView {
    private readonly ParamKind.Table table;
    private RomImage? shown;
    private Font? hitFont;
    private int decimals;
    private float min;
    private float max;

    public TableGrid(RomDocument document, ParamDef def) {
        Document = document;
        Param = Def = def;
        table = (ParamKind.Table)def.Kind;
        AskDialog = dialog => dialog.ShowDialog(FindForm());
        AskSmoothDialog = dialog => dialog.ShowDialog(FindForm());

        AccessibleName = def.Name;
        AccessibleDescription = $"{table.Rows} rows of {def.RowAxis.Label} by {table.Cols} columns of {def.ColAxis.Label}";
        VirtualMode = true;
        AllowUserToAddRows = AllowUserToDeleteRows = AllowUserToOrderColumns = AllowUserToResizeColumns = AllowUserToResizeRows = false;
        SelectionMode = DataGridViewSelectionMode.CellSelect;
        MultiSelect = true;
        EditMode = DataGridViewEditMode.EditOnF2;
        // Tab leaves the grid for the next thing on the page; the arrow keys move inside it.
        StandardTab = true;
        // Copying is done here, so that what is copied can be pasted back.
        ClipboardCopyMode = DataGridViewClipboardCopyMode.Disable;
        ShowCellToolTips = false;
        BorderStyle = BorderStyle.None;
        CellBorderStyle = DataGridViewCellBorderStyle.None;
        ColumnHeadersBorderStyle = RowHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        EnableHeadersVisualStyles = false;
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        RowHeadersWidthSizeMode = DataGridViewRowHeadersWidthSizeMode.DisableResizing;
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
        DoubleBuffered = true;

        for (var col = 0; col < table.Cols; col++) {
            Columns.Add(new DataGridViewColumn(new Cell()) { SortMode = DataGridViewColumnSortMode.NotSortable, Resizable = DataGridViewTriState.False, ValueType = typeof(string) });
        }
        RowTemplate = new Row();
        RowCount = table.Rows;
        ContextMenuStrip = BuildMenu();
        ApplyTheme();
        if (document.IsReadOnly) ReadOnly = true;
        Reload();
        document.Changed += Reload;
    }

    /// <summary>Something happened that the user should be told: what an action did, or why it did nothing.</summary>
    public event Action<string>? Announced;

    /// <summary>The size at which every cell is in view changed: a longer number, another font, the counts of readings.</summary>
    public event Action? ContentSizeChanged;

    public RomDocument Document { get; }

    /// <summary>The table as the ROM description has it.</summary>
    public ParamDef Param { get; }

    /// <summary>The table as it is shown: <see cref="Param"/> in the chosen <see cref="View"/>. Everything the cells and the pictures say and change goes through it.</summary>
    public ParamDef Def { get; private set; }

    /// <summary>Whether the table can be shown as injector time and duty cycle: a fuel table whose ROM description says how.</summary>
    public bool HasFuelViews => Param.InjectorTime is not null;

    /// <summary>The way the cells are shown: as stored, as injector time or as duty cycle.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public FuelView View {
        get;
        set {
            if (field == value || (value != FuelView.Stored && !HasFuelViews)) return;
            field = value;
            EndEdit();
            shown = null;
            Reload();
            ViewChanged?.Invoke();
        }
    }

    /// <summary>The cells are shown another way: the pictures draw them again.</summary>
    public event Action? ViewChanged;

    /// <summary>
    /// Where the engine is running, as a position between the cells (see <see cref="TableMath.TablePos"/>);
    /// null when nothing is being logged. The cells around it are framed, the nearest most
    /// heavily, and the nearest says so in its description.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public (float Row, float Col)? Trace {
        get;
        set {
            field = value;
            Invalidate();
        }
    }

    /// <summary>
    /// How many logged readings fell in each cell, row by row; null when nothing was logged. The
    /// count is written in the corner of its cell and told in its description.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IReadOnlyList<int>? Hits {
        get;
        set {
            if (value is not null) ArgumentOutOfRangeException.ThrowIfNotEqual(value.Count, table.Rows * table.Cols);
            var resize = (field is null) != (value is null);
            field = value;
            if (resize) Measure();
            Invalidate();
        }
    }

    /// <summary>The size at which every cell is in view.</summary>
    public Size ContentSize {
        get {
            Reload();
            return new Size(RowHeadersWidth + Columns.GetColumnsWidth(DataGridViewElementStates.Visible), ColumnHeadersHeight + Rows.GetRowsHeight(DataGridViewElementStates.Visible));
        }
    }

    /// <summary>The cells an action works on: the selected ones.</summary>
    public IReadOnlyList<CellRef> SelectedRefs => [.. SelectedCells.Cast<DataGridViewCell>().Select(c => new CellRef(c.RowIndex, c.ColumnIndex)).Order(Comparer<CellRef>.Create((a, b) => (a.Row, a.Col).CompareTo((b.Row, b.Col))))];

    /// <summary>The size to give the grid where no more than <paramref name="width"/> is free: all of it, or as wide as there is room with a scroll bar under it.</summary>
    public Size FitSize(int width) {
        var content = ContentSize;
        return content.Width <= width ? content : new Size(Math.Max(width, RowHeadersWidth + Columns[0].Width), content.Height + SystemInformation.HorizontalScrollBarHeight);
    }

    /// <summary>Takes the colours of the theme: at start, and when a Windows contrast theme is turned on or off.</summary>
    public void ApplyTheme() {
        BackgroundColor = GridColor = DarkTheme.Background;
        // The cells are drawn here; these colours are what the field for typing a value takes.
        DefaultCellStyle.BackColor = ColumnHeadersDefaultCellStyle.BackColor = RowHeadersDefaultCellStyle.BackColor = DarkTheme.Background;
        DefaultCellStyle.ForeColor = DarkTheme.Text;
        DefaultCellStyle.SelectionBackColor = DarkTheme.Selection;
        DefaultCellStyle.SelectionForeColor = DarkTheme.SelectionText;
        DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        if (ContextMenuStrip is { } menu) DarkTheme.ApplyToStrip(menu);
        Invalidate();
    }

    /// <summary>The name of a cell: where it is, in the words of the two sides of the table.</summary>
    public string CellName(int row, int col) => $"{Def.RowAxis.Label} {RowHeader(row)}, {Def.ColAxis.Label} {ColumnHeader(col)}";

    /// <summary>What the overlays say about a cell, in words; empty when they say nothing.</summary>
    public string CellNote(int row, int col) {
        var notes = new List<string>();
        if (OverDutyLimit(row, col)) notes.Add($"Over {FuelViews.DutyLimit:0} percent: the injectors are near the end of what they can deliver");
        if (Trace is { } trace && (int)MathF.Round(trace.Row) == row && (int)MathF.Round(trace.Col) == col) notes.Add("The engine is running here");
        if (Hits is { } hits) notes.Add(hits[row * table.Cols + col] switch { 0 => "No readings here", 1 => "1 reading here", var n => $"{n} readings here" });
        return string.Join(". ", notes);
    }

    /// <summary>Whether the cell is shown as a duty cycle above <see cref="FuelViews.DutyLimit"/>.</summary>
    public bool OverDutyLimit(int row, int col) =>
        View == FuelView.Duty && FuelViews.OverLimit(ParamAccess.CellDisplay(Document.Image, Def, row, col));

    /// <summary>Sets the cell at (row, col) to what was typed; when that cell is one of several selected, all of them.</summary>
    public void TypeValue(int row, int col, string typed) {
        if (ReadOnly) return;
        if (TableEdit.Parse(typed) is not { } value) {
            Announced?.Invoke($"\"{typed.Trim()}\" is not a number, so nothing was changed. Type a number such as 12.5.");
            return;
        }
        var cells = SelectedRefs is { Count: > 1 } selected && selected.Contains(new CellRef(row, col)) ? selected : [new CellRef(row, col)];
        Document.Apply($"Change {Def.Name}", TableEdit.Set(Document.Image, Def, cells, value));
        var shown = TableEdit.CellText(Document.Image, Def, row, col);
        if (!TableEdit.Fits(Document.Image, Def, new CellRef(row, col), value)) {
            var (min, max) = TableEdit.Range(Document.Image, Def, new CellRef(row, col));
            Announced?.Invoke($"A cell here holds {TableEdit.Text(min, decimals)} to {TableEdit.Text(max, decimals)}. It was set to {shown}.");
        } else {
            Announced?.Invoke(cells.Count == 1 ? $"Set to {shown}" : $"Set {cells.Count} cells to {shown}");
        }
    }

    /// <summary>Raises (or, with a negative count, lowers) the selected cells by that many of the smallest step a cell can take.</summary>
    public void Nudge(int steps) {
        var cells = SelectedRefs;
        if (ReadOnly || cells.Count == 0 || steps == 0) return;
        var up = steps > 0;
        if (!Document.Apply($"{(up ? "Raise" : "Lower")} {Def.Name}", TableEdit.Step(Document.Image, Def, cells, steps))) {
            Announced?.Invoke(up ? "Already at the largest value a cell here holds." : "Already at the smallest value a cell here holds.");
        } else if (cells.Count == 1) {
            Announced?.Invoke(TableEdit.CellText(Document.Image, Def, cells[0].Row, cells[0].Col));
        } else {
            Announced?.Invoke($"{(up ? "Raised" : "Lowered")} {cells.Count} cells");
        }
    }

    /// <summary>The larger step of this table in words, as the commands name it: "1 degree", "2 percent".</summary>
    public string LargeStepText => TableEdit.LargeStepOf(Def).Words;

    /// <summary>
    /// Raises (<paramref name="direction"/> 1) or lowers (-1) the selected cells by the larger
    /// step of the table: one degree of ignition, two percent of fuel. Page Up and Page Down.
    /// </summary>
    public void NudgeMore(int direction) {
        var cells = SelectedRefs;
        if (ReadOnly || cells.Count == 0 || direction == 0) return;
        var up = direction > 0;
        var step = TableEdit.LargeStepOf(Def);
        var before = Document.Image;
        if (!Document.Apply($"{(up ? "Raise" : "Lower")} {Def.Name} by {LargeStepText}", TableEdit.StepLarge(before, Def, cells, Math.Sign(direction)))) {
            Announced?.Invoke(up ? "Already at the largest value a cell here holds." : "Already at the smallest value a cell here holds.");
            return;
        }
        var outcome = TableEdit.Outcome(before, Document.Image, Def, cells, step.Mode, Math.Sign(direction) * step.Amount);
        var count = cells.Count == 1 ? "1 cell" : $"{cells.Count} cells";
        Announced?.Invoke(Said(cells, step.Mode, Math.Sign(direction) * step.Amount, outcome, $"{(up ? "Raised" : "Lowered")} {count} by {LargeStepText}."));
    }

    /// <summary>
    /// Changes every selected cell in one of the ways of the change dialog, as one step that can
    /// be undone, and says what came out after each cell was rounded to what it can hold.
    /// </summary>
    public void Change(ChangeMode mode, float amount) => Change(SelectedRefs, mode, amount);

    /// <summary>Changes the given cells; the dialog hands in the cells that were selected when it opened.</summary>
    private void Change(IReadOnlyList<CellRef> cells, ChangeMode mode, float amount) {
        if (ReadOnly || cells.Count == 0) return;
        var before = Document.Image;
        var writes = TableEdit.Change(before, Def, cells, mode, amount);
        var outcome = TableEdit.Outcome(before, before.With(writes), Def, cells, mode, amount);
        if (!Document.Apply(ChangeLabel(mode, amount), writes)) {
            Announced?.Invoke(outcome.AtEnd > 0
                ? "Nothing was changed: the cells are already at the end of what they can hold."
                : "Nothing was changed: the cells already hold the nearest value they can to that.");
            return;
        }
        Announced?.Invoke(Said(cells, mode, amount, outcome));
    }

    /// <summary>
    /// Fills the selected cells between the ends of the selection in a straight line, as one
    /// step that can be undone: along the rows, along the columns, or from the four corners.
    /// </summary>
    public void Interpolate(Interpolation way) {
        var cells = SelectedRefs;
        if (ReadOnly || cells.Count == 0) return;
        var targets = TableEdit.InterpolationTargets(Document.Image, Def, cells, way);
        if (targets.Count == 0) {
            Announced?.Invoke(way switch {
                Interpolation.AlongRows => "Nothing to fill: select at least three cells side by side in a row, the two ends and the cells between them.",
                Interpolation.AlongColumns => "Nothing to fill: select at least three cells one above the other in a column, the two ends and the cells between them.",
                _ => "Nothing to fill: select a block of cells, or at least three cells in a row or a column. The corners are the ends.",
            });
            return;
        }
        var words = WayWords(way);
        if (!Document.Apply($"Interpolate {Def.Name} {words}", TableEdit.Interpolate(Document.Image, Def, cells, way))) {
            Announced?.Invoke("Nothing was changed: the cells between the ends already lie on the line, as nearly as they can hold it.");
            return;
        }
        Announced?.Invoke(targets.Count == 1 ? $"Filled 1 cell {words}." : $"Filled {targets.Count} cells {words}.");
    }

    /// <summary>The way of an interpolation in words, as the commands name it.</summary>
    private static string WayWords(Interpolation way) => way switch {
        Interpolation.AlongRows => "along the rows",
        Interpolation.AlongColumns => "along the columns",
        _ => "from the corners",
    };

    /// <summary>How the cells were last smoothed, which the smooth window opens on and keeps; the page hands in the one of the settings.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public SmoothingChoice Smoothing { get; set; } = new();

    /// <summary>What the threshold of a smoothing of this table is typed in, as its larger step is: "percent" for fuel, "degrees" for ignition, "lambda".</summary>
    public string ThresholdUnit => TableEdit.LargeStepOf(Def).Unit;

    /// <summary>
    /// Pulls the cells that stand out halfway towards their neighbours, as one step that can be
    /// undone: the selected cells, or all of them with <paramref name="wholeTable"/>. Cells less
    /// than <paramref name="threshold"/> from their neighbours are left alone.
    /// </summary>
    public void Smooth(SmoothWay way, float threshold, bool wholeTable) => Smooth(wholeTable ? AllRefs : SelectedRefs, way, threshold);

    /// <summary>Smooths the given cells; the dialog hands in the cells that were selected when it opened.</summary>
    private void Smooth(IReadOnlyList<CellRef> cells, SmoothWay way, float threshold) {
        if (ReadOnly || cells.Count == 0) return;
        var plan = TableEdit.SmoothTargets(Document.Image, Def, cells, way, threshold);
        var words = way == SmoothWay.AlongRows ? " along the rows" : "";
        var before = Document.Image;
        var changed = Document.Apply($"Smooth {Def.Name}{words}", TableEdit.Smooth(before, Def, plan))
            ? cells.Count(c => ParamAccess.Cell(before, Def, c.Row, c.Col) != ParamAccess.Cell(Document.Image, Def, c.Row, c.Col))
            : 0;
        var parts = new List<string> {
            changed == 1 ? $"Smoothed 1 cell{words}." : changed > 1 ? $"Smoothed {changed} cells{words}."
                : plan.Targets.Count > 0 ? "Nothing was changed: the cells that stand out are already as near their neighbours as they can be held."
                : plan.Within > 0 ? "Nothing was changed."
                : "Nothing was changed: no cell stands out from its neighbours.",
        };
        var amount = $"{TableEdit.Text(threshold, 3)} {ThresholdUnit}";
        if (plan.Within > 0) parts.Add(plan.Within == 1 ? $"1 cell was less than {amount} from its neighbours and was left alone." : $"{plan.Within} cells were less than {amount} from their neighbours and were left alone.");
        if (plan.NoNeighbours > 0) {
            parts.Add(way == SmoothWay.AlongRows
                ? "The first and the last column have no cells on both sides and keep their values."
                : "The corners of the table have no cells on both sides and keep their values.");
        }
        Announced?.Invoke(string.Join(' ', parts));
    }

    /// <summary>Opens the window that smooths the selected cells or the whole table, and remembers what was chosen in it.</summary>
    public void AskSmooth() {
        var cells = SelectedRefs;
        if (ReadOnly || cells.Count == 0) return;
        EndEdit();
        using var dialog = NewSmoothDialog();
        // The ROM may be built again while the window is open, and these cells replaced on the page:
        // the change still goes to their document, which the tune follows until it is built again.
        if (AskSmoothDialog(dialog) == DialogResult.OK && dialog.Threshold is { } threshold) {
            Smoothing.AlongRows = dialog.Way == SmoothWay.AlongRows;
            Smoothing.Thresholds[ThresholdUnit] = threshold;
            Smooth(dialog.WholeTable ? AllRefs : cells, dialog.Way, threshold);
        }
        if (!IsDisposed) Focus();
    }

    /// <summary>The smooth window for this table, on the neighbours and the threshold chosen last time; it always opens on the selected cells.</summary>
    public SmoothForm NewSmoothDialog() {
        var table = (ParamKind.Table)Def.Kind;
        return new SmoothForm(Def.Name, SelectedRefs.Count, table.Rows * table.Cols, ThresholdUnit, Smoothing.AlongRows ? SmoothWay.AlongRows : SmoothWay.Around, Smoothing.ThresholdIn(ThresholdUnit), Font);
    }

    /// <summary>Shows the smooth window over the window. A test answers in its place.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<SmoothForm, DialogResult> AskSmoothDialog { get; set; }

    /// <summary>Every cell of the table.</summary>
    private IReadOnlyList<CellRef> AllRefs {
        get {
            var table = (ParamKind.Table)Def.Kind;
            return [.. from row in Enumerable.Range(0, table.Rows) from col in Enumerable.Range(0, table.Cols) select new CellRef(row, col)];
        }
    }

    /// <summary>Opens the dialog that sets, adds to or changes by a percentage every selected cell.</summary>
    public void AskChange() {
        var cells = SelectedRefs;
        if (ReadOnly || cells.Count == 0) return;
        EndEdit();
        using var dialog = NewChangeDialog();
        // The ROM may be built again while the window is open, and these cells replaced on the page:
        // the change still goes to their document, which the tune follows until it is built again.
        if (AskDialog(dialog) == DialogResult.OK && dialog.Amount is { } amount) Change(cells, dialog.Mode, amount);
        if (!IsDisposed) Focus();
    }

    /// <summary>
    /// The change dialog for the selected cells: it names them and what they show now, and opens
    /// on the way of the larger step of the table, a percentage for fuel, an amount for ignition.
    /// </summary>
    public ChangeCellsForm NewChangeDialog() {
        var cells = SelectedRefs;
        var values = cells.Select(c => ParamAccess.CellDisplay(Document.Image, Def, c.Row, c.Col)).DefaultIfEmpty(0f).ToArray();
        var (least, most) = (TableEdit.Text(values.Min(), decimals), TableEdit.Text(values.Max(), decimals));
        var now = cells.Count == 1 ? $"It shows {least} now." : least == most ? $"They all show {least} now." : $"They show {least} to {most} now.";
        return new ChangeCellsForm(Def.Name, cells.Count, now, Def.Unit, TableEdit.LargeStepOf(Def).Mode, Font);
    }

    /// <summary>Shows the change dialog over the window. A test answers in its place.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<ChangeCellsForm, DialogResult> AskDialog { get; set; }

    /// <summary>The name of a change in the list of what can be undone.</summary>
    private string ChangeLabel(ChangeMode mode, float amount) => mode switch {
        ChangeMode.Set => $"Set {Def.Name} to {TableEdit.Text(amount, TypedDecimals)}",
        ChangeMode.Add when amount >= 0f => $"Add {TableEdit.Text(amount, TypedDecimals)} to {Def.Name}",
        ChangeMode.Add => $"Take {TableEdit.Text(-amount, TypedDecimals)} from {Def.Name}",
        _ => $"Change {Def.Name} by {Signed(amount, 2)} percent",
    };

    /// <summary>
    /// What a change of several cells did, in a sentence: the change asked for, then, where
    /// rounding to what a cell can hold made it come out otherwise, what it came to, and how many
    /// cells stopped at the end of what they hold.
    /// </summary>
    private string Said(IReadOnlyList<CellRef> cells, ChangeMode mode, float amount, ChangeOutcome outcome, string? lead = null) {
        var count = cells.Count == 1 ? "1 cell" : $"{cells.Count} cells";
        string Range(int places, string unit) {
            var (least, most) = (Signed(outcome.Least, places, mode != ChangeMode.Set), Signed(outcome.Most, places, mode != ChangeMode.Set));
            return least == most ? $"{least}{unit}" : $"{least} to {most}{unit}";
        }
        var asked = mode switch {
            ChangeMode.Set => TableEdit.Text(amount, decimals),
            ChangeMode.Add => Signed(amount, decimals),
            _ => Signed(amount, 1),
        };
        var sentence = lead ?? mode switch {
            ChangeMode.Set => $"Set {count} to {TableEdit.Text(amount, TypedDecimals)}.",
            ChangeMode.Add => amount >= 0f ? $"Added {TableEdit.Text(amount, decimals)} to {count}." : $"Took {TableEdit.Text(-amount, decimals)} from {count}.",
            _ => $"Changed {count} by {Signed(amount, 2)} percent.",
        };
        var came = mode switch {
            ChangeMode.Set => Range(decimals, ""),
            ChangeMode.Add => Range(decimals, ""),
            _ => Range(1, " percent"),
        };
        if (came != (mode == ChangeMode.Percent ? $"{asked} percent" : asked)) {
            sentence += mode == ChangeMode.Set
                ? $" After rounding to what a cell holds, {(cells.Count == 1 ? "it shows" : "they show")} {came}."
                : $" After rounding to what a cell holds, {(cells.Count == 1 ? "it" : "they")} changed by {came}.";
        }
        if (outcome.AtEnd > 0) sentence += outcome.AtEnd == 1 ? " 1 cell stopped at the end of what it can hold." : $" {outcome.AtEnd} cells stopped at the end of what they can hold.";
        return sentence;
    }

    /// <summary>A number with its sign: "+4", "-1.5", "0".</summary>
    private static string Signed(float value, int places, bool sign = true) {
        var text = TableEdit.Text(value, places);
        return sign && text != "0" && !text.StartsWith('-') ? "+" + text : text;
    }

    /// <summary>
    /// Adds an amount to what the selected cells show (a negative amount takes away), as one
    /// step. Each cell lands on the nearest value it can hold. It is what dragging a point of
    /// the graph does.
    /// </summary>
    public void Add(float amount) {
        var cells = SelectedRefs;
        if (ReadOnly || cells.Count == 0 || amount == 0f) return;
        if (!Document.Apply($"Change {Def.Name}", TableEdit.Add(Document.Image, Def, cells, amount))) return;
        Announced?.Invoke(cells.Count == 1
            ? $"Set to {TableEdit.CellText(Document.Image, Def, cells[0].Row, cells[0].Col)}"
            : $"{(amount > 0f ? "Raised" : "Lowered")} {cells.Count} cells by {TableEdit.Text(MathF.Abs(amount), decimals)}");
    }

    /// <summary>The selected cells as text for the clipboard.</summary>
    public string CopyText() => TableEdit.CopyText(Document.Image, Def, SelectedRefs);

    /// <summary>Pastes clipboard text at the selection: one number into every selected cell, a block from the top left selected cell.</summary>
    public void Paste(string text) {
        if (ReadOnly) return;
        var (writes, count) = TableEdit.Paste(Document.Image, Def, SelectedRefs, text);
        if (count == 0) {
            Announced?.Invoke("There are no numbers to paste. Copy cells from a table or a spreadsheet first.");
            return;
        }
        Document.Apply($"Paste into {Def.Name}", writes);
        Announced?.Invoke(count == 1 ? "Pasted 1 cell" : $"Pasted {count} cells");
    }

    /// <summary>
    /// A character typed while no cell is being edited: a digit starts typing a value, + and -
    /// raise and lower the selection. False when the character means nothing here.
    /// </summary>
    internal bool TypeChar(char typed) {
        if (ReadOnly || IsCurrentCellInEditMode || CurrentCell is null) return false;
        switch (typed) {
            // On keyboards where + is Shift and =, the bare key does the same.
            case '+' or '=':
                Nudge(1);
                return true;
            case '-':
                Nudge(-1);
                return true;
            case '.' or ',' or (>= '0' and <= '9'):
                if (BeginEdit(false) && EditingControl is TextBox box) {
                    box.Text = typed.ToString();
                    box.SelectionStart = 1;
                }
                return true;
            default:
                return false;
        }
    }

    protected override void OnCellValueNeeded(DataGridViewCellValueEventArgs e) {
        base.OnCellValueNeeded(e);
        e.Value = TableEdit.CellText(Document.Image, Def, e.RowIndex, e.ColumnIndex);
    }

    protected override void OnCellValuePushed(DataGridViewCellValueEventArgs e) {
        base.OnCellValuePushed(e);
        TypeValue(e.RowIndex, e.ColumnIndex, e.Value?.ToString() ?? "");
    }

    protected override void OnKeyPress(KeyPressEventArgs e) {
        base.OnKeyPress(e);
        if (!e.Handled) e.Handled = TypeChar(e.KeyChar);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
        if (IsCurrentCellInEditMode) return base.ProcessCmdKey(ref msg, keyData);
        switch (keyData) {
            case Keys.Control | Keys.C:
                Copy();
                return true;
            case Keys.Control | Keys.V:
                PasteClipboard();
                return true;
            // The larger step. A table that cannot be changed keeps the keys for moving a page.
            case Keys.PageUp when !ReadOnly:
                NudgeMore(1);
                return true;
            case Keys.PageDown when !ReadOnly:
                NudgeMore(-1);
                return true;
            default:
                return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    /// <summary>A right click on a cell outside the selection selects that cell, as in Explorer, so the menu works on what was clicked.</summary>
    protected override void OnCellMouseDown(DataGridViewCellMouseEventArgs e) {
        if (e.Button == MouseButtons.Right && e.RowIndex >= 0 && e.ColumnIndex >= 0 && !this[e.ColumnIndex, e.RowIndex].Selected) {
            ClearSelection();
            CurrentCell = this[e.ColumnIndex, e.RowIndex];
        }
        base.OnCellMouseDown(e);
    }

    /// <summary>Copies the selected cells to the clipboard.</summary>
    private void Copy() => UseClipboard(() => {
        var text = CopyText();
        if (text.Length == 0) return;
        Clipboard.SetText(text);
        Announced?.Invoke(SelectedCells.Count == 1 ? "Copied 1 cell" : $"Copied {SelectedCells.Count} cells");
    });

    private void PasteClipboard() => UseClipboard(() => Paste(Clipboard.GetText()));

    /// <summary>
    /// The menu of the right mouse button and of the menu key: the commands that change the
    /// selected cells, each with the key that does the same.
    /// </summary>
    private ContextMenuStrip BuildMenu() {
        var menu = new ContextMenuStrip { ShowImageMargin = false };
        ToolStripMenuItem Item(string text, string keys, string description, Action action) {
            var item = new ToolStripMenuItem(text) { ShortcutKeyDisplayString = keys, AccessibleDescription = description };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
            return item;
        }
        Item("&Change selected cells...", "Ctrl+E", "Set the selected cells to a value, add to them, or change them by a percentage", AskChange);
        var more = Item("", "Page Up", "", () => NudgeMore(1));
        var less = Item("", "Page Down", "", () => NudgeMore(-1));
        Item("Raise a s&tep", "+", "Raise the selected cells by the smallest step a cell can take", () => Nudge(1));
        Item("Lower a st&ep", "-", "Lower the selected cells by the smallest step a cell can take", () => Nudge(-1));
        menu.Items.Add(new ToolStripSeparator());
        Item("&Interpolate", "Ctrl+I", "Fill the selected cells between the corners of the selection in straight lines", () => Interpolate(Interpolation.Both));
        Item("Interpolate &along the rows", "", "Fill each selected row between its first and its last selected cell in a straight line", () => Interpolate(Interpolation.AlongRows));
        Item("Interpolate along the colu&mns", "", "Fill each selected column between its first and its last selected cell in a straight line", () => Interpolate(Interpolation.AlongColumns));
        Item("&Smooth...", "Ctrl+M", "Pull cells that stand out towards their neighbours, in the selection or the whole table", AskSmooth);
        menu.Items.Add(new ToolStripSeparator());
        var copy = Item("C&opy", "Ctrl+C", "Copy the selected cells, to paste them here or into a spreadsheet", Copy);
        Item("&Paste", "Ctrl+V", "Paste numbers from the clipboard into the selected cells", PasteClipboard);
        menu.Opening += (_, e) => {
            e.Cancel = SelectedCells.Count == 0;
            (more.Text, less.Text) = ($"&Raise by {LargeStepText}", $"&Lower by {LargeStepText}");
            (more.AccessibleDescription, less.AccessibleDescription) = ($"Raise the selected cells by {LargeStepText}", $"Lower the selected cells by {LargeStepText}");
            // Copying reads the table, so it works in one that cannot be changed too.
            foreach (ToolStripItem item in menu.Items) item.Enabled = item == copy || !ReadOnly;
        };
        DarkTheme.ApplyToStrip(menu);
        return menu;
    }

    protected override void OnEditingControlShowing(DataGridViewEditingControlShowingEventArgs e) {
        base.OnEditingControlShowing(e);
        e.CellStyle.BackColor = DarkTheme.Background;
        e.CellStyle.ForeColor = DarkTheme.Text;
        if (e.Control is not TextBox box) return;
        box.TextAlign = HorizontalAlignment.Center;
        box.AccessibleName = CurrentCell is { } cell ? CellName(cell.RowIndex, cell.ColumnIndex) : Def.Name;
    }

    protected override void OnFontChanged(EventArgs e) {
        base.OnFontChanged(e);
        Measure();
    }

    protected override void OnGotFocus(EventArgs e) {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e) {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnCurrentCellChanged(EventArgs e) {
        base.OnCurrentCellChanged(e);
        // The headers of the current cell's row and column stand out.
        Invalidate();
    }

    protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e) {
        base.OnCellPainting(e);
        if (e.Handled || e.Graphics is not { } g) return;
        e.Handled = true;
        using (var gap = new SolidBrush(DarkTheme.Background)) g.FillRectangle(gap, e.CellBounds);
        if (e.RowIndex < 0 && e.ColumnIndex < 0) return;
        if (e.RowIndex < 0 || e.ColumnIndex < 0) {
            var current = e.RowIndex < 0 ? CurrentCellAddress.X == e.ColumnIndex : CurrentCellAddress.Y == e.RowIndex;
            var text = e.RowIndex < 0 ? ColumnHeader(e.ColumnIndex) : RowHeader(e.RowIndex);
            TextRenderer.DrawText(g, text, Font, e.CellBounds, current ? DarkTheme.Text : DarkTheme.TextDim, Centred);
            return;
        }

        var selected = (e.State & DataGridViewElementStates.Selected) != 0;
        var back = selected ? DarkTheme.Selection : DarkTheme.Heat(Warmth(e.RowIndex, e.ColumnIndex));
        var fore = selected ? DarkTheme.SelectionText : DarkTheme.HeatText;
        // One pixel of the background stays between cells.
        var box = new Rectangle(e.CellBounds.X, e.CellBounds.Y, e.CellBounds.Width - 1, e.CellBounds.Height - 1);
        using (var fill = new SolidBrush(back)) g.FillRectangle(fill, box);

        var value = box;
        if (Hits is { } hits && this.hitFont is { } hitFont) {
            var count = hits[e.RowIndex * table.Cols + e.ColumnIndex];
            // Clear of the frame that shows where the engine is.
            var band = new Rectangle(box.X, box.Y + Font.Height / 5, box.Width - Font.Height * 2 / 5, hitFont.Height);
            if (count > 0) TextRenderer.DrawText(g, count.ToString(System.Globalization.CultureInfo.InvariantCulture), hitFont, band, fore, TextFormatFlags.Right | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            value = Rectangle.FromLTRB(box.Left, box.Top + hitFont.Height, box.Right, box.Bottom);
        }
        TextRenderer.DrawText(g, e.FormattedValue?.ToString() ?? "", Font, value, fore, Centred);

        if (OverDutyLimit(e.RowIndex, e.ColumnIndex)) {
            // A triangle in the corner, in the colour of the number: a shape, which reads on every colour of the scale.
            var side = Math.Max(7, Font.Height * 2 / 3);
            var corner = new[] { new Point(box.X, box.Y), new Point(box.X + side, box.Y), new Point(box.X, box.Y + side) };
            using var mark = new SolidBrush(fore);
            g.FillPolygon(mark, corner);
        }

        if (CurrentCellAddress == new Point(e.ColumnIndex, e.RowIndex) && ContainsFocus) {
            var width = Math.Max(2, Font.Height / 10);
            using var pen = new Pen(fore, width) { Alignment = System.Drawing.Drawing2D.PenAlignment.Inset };
            g.DrawRectangle(pen, box.X, box.Y, box.Width, box.Height);
        }
    }

    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        if (Trace is not { } trace || table.Rows == 0 || table.Cols == 0) return;
        // A position between steps lies between cells: the engine computer blends the four around
        // it. Each is framed, the heavier the more it counts. The frames stay clear of the numbers.
        var (width, height) = (Columns[0].Width, Rows[0].Height);
        var (row, col) = (Math.Clamp(trace.Row, 0f, table.Rows - 1), Math.Clamp(trace.Col, 0f, table.Cols - 1));
        var (top, left) = ((int)row, (int)col);
        var stroke = Math.Max(2f, Font.Height / 9f);
        var g = e.Graphics;
        var state = g.Save();
        g.SetClip(Rectangle.FromLTRB(RowHeadersWidth, ColumnHeadersHeight, ClientSize.Width, ClientSize.Height));
        foreach (var (r, c, share) in new[] {
            (top, left, (1 - (row - top)) * (1 - (col - left))), (top, left + 1, (1 - (row - top)) * (col - left)),
            (top + 1, left, (row - top) * (1 - (col - left))), (top + 1, left + 1, (row - top) * (col - left)),
        }) {
            if (share < 0.02f || r >= table.Rows || c >= table.Cols) continue;
            var box = new Rectangle(RowHeadersWidth - HorizontalScrollingOffset + c * width, ColumnHeadersHeight - VerticalScrollingOffset + r * height, width - 1, height - 1);
            var line = (int)MathF.Round(stroke * (0.5f + 2f * share));
            // Dark around light: one of the two shows on any cell.
            using var outer = new Pen(DarkTheme.Background, line + 2) { Alignment = System.Drawing.Drawing2D.PenAlignment.Inset };
            using var inner = new Pen(DarkTheme.SelectionText, line) { Alignment = System.Drawing.Drawing2D.PenAlignment.Inset };
            g.DrawRectangle(outer, box);
            g.DrawRectangle(inner, Rectangle.Inflate(box, -1, -1));
        }
        g.Restore(state);
    }

    /// <summary>
    /// Takes what is being typed into a cell as its value, as leaving the cell would; when it cannot
    /// be taken, the typing is given up. Either way no field for typing is left up: a grid is
    /// disposed or replaced only after this, as the standard grid cannot be disposed with one up.
    /// </summary>
    public void FinishTyping() {
        if (!IsCurrentCellInEditMode) return;
        if (EndEdit()) return;
        CancelEdit();
        EndEdit();
    }

    protected override void Dispose(bool disposing) {
        // Whoever disposes the grid may not have ended the typing first.
        if (disposing && !IsDisposed) FinishTyping();
        if (disposing) {
            Document.Changed -= Reload;
            hitFont?.Dispose();
            ContextMenuStrip?.Dispose();
        }
        base.Dispose(disposing);
    }

    /// <summary>The decimals a typed amount is repeated with: as many as a cell is ever written with.</summary>
    private const int TypedDecimals = 3;

    private const TextFormatFlags Centred = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

    /// <summary>A step of the rows, as it is written down the left side.</summary>
    internal string RowHeader(int row) => table.Rows == 1 && Def.RowAxis.IsFixed ? Def.RowAxis.Label : AxisText(Def.RowAxis, row);

    /// <summary>A step of the columns, as it is written along the top.</summary>
    internal string ColumnHeader(int col) => AxisText(Def.ColAxis, col);

    /// <summary>A step of a row or a column, rounded for reading: whole from a thousand up, one decimal below.</summary>
    private string AxisText(Axis axis, int i) {
        var value = axis.Display(ParamAccess.AxisValue(Document.Image, axis, i));
        return TableEdit.Text(value, MathF.Abs(value) >= 1000f ? 0 : 1);
    }

    /// <summary>Where a cell lies between the smallest value of the table (0) and the largest (1).</summary>
    private double Warmth(int row, int col) =>
        max > min ? (ParamAccess.CellDisplay(Document.Image, Def, row, col) - min) / (max - min) : 0.5;

    /// <summary>Takes in the document as it is now: after a change, an undo or a redo.</summary>
    private void Reload() {
        if (ReferenceEquals(shown, Document.Image)) return;
        shown = Document.Image;
        // The dead time and the engine speed of the rows are read from the image, which may have changed with them.
        Def = FuelViews.Shown(shown, Param, View);
        decimals = TableEdit.Decimals(shown, Def);
        (min, max) = (float.MaxValue, float.MinValue);
        for (var row = 0; row < table.Rows; row++) {
            for (var col = 0; col < table.Cols; col++) {
                var value = ParamAccess.CellDisplay(shown, Def, row, col);
                (min, max) = (MathF.Min(min, value), MathF.Max(max, value));
            }
        }
        for (var col = 0; col < table.Cols; col++) Columns[col].HeaderText = $"{Def.ColAxis.Label} {ColumnHeader(col)}";
        for (var row = 0; row < table.Rows; row++) Rows[row].HeaderCell.Value = $"{Def.RowAxis.Label} {RowHeader(row)}";
        Measure();
        Invalidate();
    }

    /// <summary>Sizes rows, columns and headers to the font and to the widest text they hold.</summary>
    private void Measure() {
        if (shown is not { } image) return;
        var before = (RowHeadersWidth, ColumnHeadersHeight, Columns[0].Width, Rows[0].Height);
        hitFont?.Dispose();
        hitFont = Hits is null ? null : new Font(Font.FontFamily, Font.SizeInPoints * 0.72f);
        int Widest(IEnumerable<string> texts) => texts.DefaultIfEmpty("").Max(t => TextRenderer.MeasureText(t, Font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width);
        var pad = Font.Height * 3 / 4;
        var cells = Enumerable.Range(0, table.Rows).SelectMany(row => Enumerable.Range(0, table.Cols).Select(col => TableEdit.CellText(image, Def, row, col)));
        var columnWidth = Widest(cells.Concat(Enumerable.Range(0, table.Cols).Select(ColumnHeader))) + pad;
        var rowHeight = Font.Height + Font.Height / 2 + (hitFont?.Height ?? 0);
        foreach (DataGridViewColumn column in Columns) column.Width = columnWidth;
        RowTemplate.Height = rowHeight;
        foreach (DataGridViewRow row in Rows) row.Height = rowHeight;
        RowHeadersWidth = Widest(Enumerable.Range(0, table.Rows).Select(RowHeader)) + pad;
        ColumnHeadersHeight = Font.Height + Font.Height / 2;
        if (before != (RowHeadersWidth, ColumnHeadersHeight, columnWidth, rowHeight)) ContentSizeChanged?.Invoke();
    }

    /// <summary>Another program can hold the clipboard for a moment; that is told, not thrown.</summary>
    private void UseClipboard(Action action) {
        try {
            action();
        } catch (ExternalException) {
            Announced?.Invoke("Another program is using the clipboard. Try again.");
        }
    }

    /// <summary>A cell that starts typing only through <see cref="TypeChar"/>, and tells a screen reader where it is and what the overlays show.</summary>
    private sealed class Cell : DataGridViewTextBoxCell {
        public override bool KeyEntersEditMode(KeyEventArgs e) => false;

        protected override AccessibleObject CreateAccessibilityInstance() => new Accessible(this);

        private sealed class Accessible(Cell owner) : DataGridViewTextBoxCellAccessibleObject(owner) {
            public override string? Name => owner.DataGridView is TableGrid grid ? grid.CellName(owner.RowIndex, owner.ColumnIndex) : base.Name;

            public override string? Description => Note ?? base.Description;

            // Screen readers differ in which of the two they read; both say the same.
            public override string? Help => Note ?? base.Help;

            private string? Note => owner.DataGridView is TableGrid grid && grid.CellNote(owner.RowIndex, owner.ColumnIndex) is { Length: > 0 } note ? note : null;
        }
    }

    /// <summary>A row that is called by its step ("RPM 3000"), not by its number.</summary>
    private sealed class Row : DataGridViewRow {
        protected override AccessibleObject CreateAccessibilityInstance() => new Accessible(this);

        private sealed class Accessible(Row owner) : DataGridViewRowAccessibleObject(owner) {
            public override string Name => owner.DataGridView is TableGrid grid && owner.Index >= 0 ? $"{grid.Def.RowAxis.Label} {grid.RowHeader(owner.Index)}" : base.Name;
        }
    }
}
