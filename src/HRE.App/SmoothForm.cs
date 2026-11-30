using HRE.Core;

namespace HRE.App;

/// <summary>
/// Smooths the cells of a table: the selected ones or the whole table, towards the cells all
/// around each one or along the rows only, leaving alone cells that lie within a threshold of
/// their neighbours. Enter smooths, Esc leaves the cells as they are. The threshold is checked
/// here; a text that is not a number of zero or more keeps the window open and says so.
/// </summary>
/// <remarks>
/// The controls are laid out in <c>SmoothForm.Designer.cs</c>, which the Visual Studio designer
/// edits; the names, the fonts and the sizes that follow them are applied here.
/// </remarks>
public sealed partial class SmoothForm : ThemedForm {
    private readonly Font headingFont;

    /// <param name="table">The name of the table.</param>
    /// <param name="selected">How many cells are selected.</param>
    /// <param name="all">How many cells the table has.</param>
    /// <param name="unit">What the threshold is typed in: "percent", "degrees", "lambda".</param>
    /// <param name="way">The neighbours chosen when the window opens.</param>
    /// <param name="kept">The threshold the window opens with.</param>
    /// <param name="textFont">The font of the page the table is on.</param>
    public SmoothForm(string table, int selected, int all, string unit, SmoothWay way, float kept, Font textFont) {
        InitializeComponent();
        SuspendLayout();
        Font = textFont;
        headingFont = new Font(Font.FontFamily, Font.SizeInPoints * 1.3f, FontStyle.Bold);

        // Everything sizes itself to its text, so larger text and other scalings cannot clip it.
        var wrap = new Size(Font.Height * 26, 0);
        heading.Text = $"Smooth {table}";
        heading.Font = headingFont;
        heading.MaximumSize = advice.MaximumSize = hint.MaximumSize = problem.MaximumSize = wrap;
        advice.ForeColor = hint.ForeColor = DarkTheme.TextDim;
        problem.ForeColor = DarkTheme.SeverityColor(Severity.Warning);
        AccessibleDescription = $"{heading.Text}. {advice.Text}";
        selectionScope.Text = selected == 1 ? "The &selected cell" : $"The &selected cells ({selected})";
        tableScope.Text = $"The &whole table ({all} cells)";
        this.unit.Text = $"{unit} from their neighbours";
        threshold.Text = TableEdit.Text(kept, 3);
        threshold.Width = Font.Height * 4;

        var padding = new Padding(Font.Height / 2, Font.Height / 8, Font.Height / 2, Font.Height / 8);
        smooth.Padding = cancel.Padding = padding;
        scopes.Margin = ways.Margin = thresholdRow.Margin = new Padding(0, Font.Height, 0, 0);
        buttons.Margin = new Padding(0, Font.Height, 0, 0);
        (way == SmoothWay.AlongRows ? rowsWay : aroundWay).Checked = true;
        ResumeLayout();
    }

    /// <summary>Whether the whole table is to be smoothed, not only the selected cells.</summary>
    public bool WholeTable => tableScope.Checked;

    /// <summary>The neighbours chosen.</summary>
    public SmoothWay Way => rowsWay.Checked ? SmoothWay.AlongRows : SmoothWay.Around;

    /// <summary>The threshold typed; null while it is not a number of zero or more.</summary>
    public float? Threshold => TableEdit.Parse(threshold.Text) is { } value && value >= 0f ? value : null;

    /// <summary>Puts a number into the field, as typing would.</summary>
    internal void Type(string text) => threshold.Text = text;

    /// <summary>Chooses the whole table, or the selected cells, as a click would.</summary>
    internal void ChooseWholeTable(bool whole) => (whole ? tableScope : selectionScope).Checked = true;

    /// <summary>Chooses the neighbours, as a click would.</summary>
    internal void Choose(SmoothWay way) => (way == SmoothWay.AlongRows ? rowsWay : aroundWay).Checked = true;

    /// <summary>Presses the Smooth button: closes the window when the threshold is a number of zero or more, and says why not otherwise.</summary>
    internal void Confirm() {
        if (Threshold is null) {
            var typed = threshold.Text.Trim();
            problem.Text = typed.Length == 0
                ? "Type a number first: 0 smooths every cell that stands out."
                : TableEdit.Parse(typed) is not null
                    ? "The threshold cannot be less than 0. Type 0 to smooth every cell that stands out."
                    : $"\"{typed}\" is not a number. Type a number such as 0 or 3.";
            problem.Visible = true;
            threshold.Focus();
            threshold.SelectAll();
            return;
        }
        DialogResult = DialogResult.OK;
    }

    protected override void OnShown(EventArgs e) {
        base.OnShown(e);
        smooth.Focus();
    }

    protected override void Dispose(bool disposing) {
        if (disposing) {
            components?.Dispose();
            headingFont.Dispose();
        }
        base.Dispose(disposing);
    }

    private void Smooth_Click(object? sender, EventArgs e) => Confirm();

    private void Threshold_TextChanged(object? sender, EventArgs e) => problem.Visible = false;
}
