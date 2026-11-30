using System.ComponentModel;
using System.Runtime.InteropServices;
using HRE.Core;

namespace HRE.App;

/// <summary>
/// The cells of a table, to read and to change. It is the standard grid of Windows Forms, which
/// brings the keyboard and what a screen reader needs. Windows draws it; the cell styles give each
/// cell a colour that runs from the smallest value of the table to the largest, and the cell where
/// the engine is running the accent. How often the engine was in a cell is in its tooltip.
/// </summary>
public sealed class TableGrid : DataGridView {
    private readonly ParamKind.Table table;
    private RomImage? shown;
    private int decimals;
    private float min;
    private float max;

    public TableGrid(RomDocument document, ParamDef def) {
        Document = document;
        Def = def;
        table = (ParamKind.Table)def.Kind;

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
        ShowCellToolTips = true;
        BorderStyle = BorderStyle.None;
        // The lines between cells are in the background colour: a gap that parts the colours.
        CellBorderStyle = DataGridViewCellBorderStyle.Single;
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
        ApplyTheme();
        Reload();
        document.Changed += Reload;
    }

    /// <summary>Something happened that the user should be told: what an action did, or why it did nothing.</summary>
    public event Action<string>? Announced;

    /// <summary>The size at which every cell is in view changed: a longer number, another font, the counts of readings.</summary>
    public event Action? ContentSizeChanged;

    public RomDocument Document { get; }
    public ParamDef Def { get; }

    /// <summary>
    /// Where the engine is running, as a position between the cells (see <see cref="TableMath.TablePos"/>);
    /// null when nothing is being logged. The nearest cell takes the accent colour and says so in
    /// its tooltip and its description.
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
    /// count is told in the cell's tooltip and its description.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IReadOnlyList<int>? Hits {
        get;
        set {
            if (value is not null) ArgumentOutOfRangeException.ThrowIfNotEqual(value.Count, table.Rows * table.Cols);
            field = value;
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
        // Each cell's own colour comes in OnCellFormatting; these are what the field for typing a value takes.
        DefaultCellStyle.BackColor = DarkTheme.Background;
        DefaultCellStyle.ForeColor = DarkTheme.Text;
        foreach (var style in new[] { DefaultCellStyle, ColumnHeadersDefaultCellStyle, RowHeadersDefaultCellStyle }) {
            style.SelectionBackColor = DarkTheme.Selection;
            style.SelectionForeColor = DarkTheme.SelectionText;
            style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        }
        foreach (var style in new[] { ColumnHeadersDefaultCellStyle, RowHeadersDefaultCellStyle }) {
            style.BackColor = DarkTheme.Background;
            style.ForeColor = DarkTheme.TextDim;
        }
        Invalidate();
    }

    /// <summary>The name of a cell: where it is, in the words of the two sides of the table.</summary>
    public string CellName(int row, int col) => $"{Def.RowAxis.Label} {RowHeader(row)}, {Def.ColAxis.Label} {ColumnHeader(col)}";

    /// <summary>What the overlays say about a cell, in words; empty when they say nothing.</summary>
    public string CellNote(int row, int col) {
        var notes = new List<string>();
        if (Trace is { } trace && (int)MathF.Round(trace.Row) == row && (int)MathF.Round(trace.Col) == col) notes.Add("The engine is running here");
        if (Hits is { } hits) notes.Add(hits[row * table.Cols + col] switch { 0 => "No readings here", 1 => "1 reading here", var n => $"{n} readings here" });
        return string.Join(". ", notes);
    }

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
        if (!TableEdit.Fits(Document.Image, Def, col, value)) {
            var (min, max) = TableEdit.Range(Document.Image, Def, col);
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
                UseClipboard(() => {
                    var text = CopyText();
                    if (text.Length == 0) return;
                    Clipboard.SetText(text);
                    Announced?.Invoke(SelectedCells.Count == 1 ? "Copied 1 cell" : $"Copied {SelectedCells.Count} cells");
                });
                return true;
            case Keys.Control | Keys.V:
                UseClipboard(() => Paste(Clipboard.GetText()));
                return true;
            default:
                return base.ProcessCmdKey(ref msg, keyData);
        }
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

    protected override void OnCellFormatting(DataGridViewCellFormattingEventArgs e) {
        base.OnCellFormatting(e);
        if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.CellStyle is not { } style) return;
        var traced = IsTraced(e.RowIndex, e.ColumnIndex);
        style.BackColor = traced ? DarkTheme.Accent : DarkTheme.Heat(Warmth(e.RowIndex, e.ColumnIndex));
        style.ForeColor = traced ? DarkTheme.SelectionText : DarkTheme.HeatText;
    }

    protected override void OnCellToolTipTextNeeded(DataGridViewCellToolTipTextNeededEventArgs e) {
        base.OnCellToolTipTextNeeded(e);
        if (e.RowIndex >= 0 && e.ColumnIndex >= 0) e.ToolTipText = CellNote(e.RowIndex, e.ColumnIndex);
    }

    protected override void Dispose(bool disposing) {
        if (disposing) Document.Changed -= Reload;
        base.Dispose(disposing);
    }

    /// <summary>Whether the engine is running nearest this cell.</summary>
    private bool IsTraced(int row, int col) => Trace is { } trace && (int)MathF.Round(trace.Row) == row && (int)MathF.Round(trace.Col) == col;

    private const TextFormatFlags OneLine = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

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
        int Widest(IEnumerable<string> texts) => texts.DefaultIfEmpty("").Max(t => TextRenderer.MeasureText(t, Font, Size.Empty, OneLine).Width);
        var pad = Font.Height * 3 / 4;
        var cells = Enumerable.Range(0, table.Rows).SelectMany(row => Enumerable.Range(0, table.Cols).Select(col => TableEdit.CellText(image, Def, row, col)));
        var columnWidth = Widest(cells.Concat(Columns.Cast<DataGridViewColumn>().Select(c => c.HeaderText))) + pad;
        var rowHeight = Font.Height + Font.Height / 2;
        foreach (DataGridViewColumn column in Columns) column.Width = columnWidth;
        RowTemplate.Height = rowHeight;
        foreach (DataGridViewRow row in Rows) row.Height = rowHeight;
        // Windows marks the row of the current cell with an arrow at the left of its header.
        RowHeadersWidth = Widest(Rows.Cast<DataGridViewRow>().Select(r => r.HeaderCell.Value?.ToString() ?? "")) + pad + Font.Height;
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
