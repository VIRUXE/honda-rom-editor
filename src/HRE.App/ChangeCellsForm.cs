using HRE.Core;

namespace HRE.App;

/// <summary>
/// Changes every selected cell of a table at once: sets them to a value, adds an amount, or
/// changes them by a percentage. Enter changes, Esc leaves the cells as they are. What is typed
/// is checked here; a text that is not a number keeps the window open and says so.
/// </summary>
/// <remarks>
/// The controls are laid out in <c>ChangeCellsForm.Designer.cs</c>, which the Visual Studio
/// designer edits; the names, the fonts and the sizes that follow them are applied here.
/// </remarks>
public sealed partial class ChangeCellsForm : ThemedForm {
    private readonly Font headingFont;
    private readonly string cellUnit;

    /// <param name="table">The name of the table.</param>
    /// <param name="count">How many cells are selected.</param>
    /// <param name="now">What the selected cells show now, in a sentence.</param>
    /// <param name="unit">The unit of the cells; empty when they have none.</param>
    /// <param name="mode">The way that is chosen when the window opens.</param>
    /// <param name="textFont">The font of the page the table is on.</param>
    public ChangeCellsForm(string table, int count, string now, string unit, ChangeMode mode, Font textFont) {
        InitializeComponent();
        SuspendLayout();
        Font = textFont;
        headingFont = new Font(Font.FontFamily, Font.SizeInPoints * 1.3f, FontStyle.Bold);
        cellUnit = unit;

        // Everything sizes itself to its text, so larger text and other scalings cannot clip it.
        var wrap = new Size(Font.Height * 24, 0);
        heading.Text = count == 1 ? $"Change 1 cell of {table}" : $"Change {count} cells of {table}";
        heading.Font = headingFont;
        this.now.Text = now;
        heading.MaximumSize = this.now.MaximumSize = hint.MaximumSize = problem.MaximumSize = wrap;
        this.now.ForeColor = hint.ForeColor = DarkTheme.TextDim;
        problem.ForeColor = DarkTheme.SeverityColor(Severity.Warning);
        AccessibleDescription = $"{heading.Text}. {now}";
        amount.Width = Font.Height * 6;

        var padding = new Padding(Font.Height / 2, Font.Height / 8, Font.Height / 2, Font.Height / 8);
        change.Padding = cancel.Padding = padding;
        modes.Margin = amountRow.Margin = new Padding(0, Font.Height, 0, 0);
        buttons.Margin = new Padding(0, Font.Height, 0, 0);
        (mode switch { ChangeMode.Set => setMode, ChangeMode.Add => addMode, _ => percentMode }).Checked = true;
        ShowMode();
        ResumeLayout();
    }

    /// <summary>The way chosen.</summary>
    public ChangeMode Mode => setMode.Checked ? ChangeMode.Set : addMode.Checked ? ChangeMode.Add : ChangeMode.Percent;

    /// <summary>The number typed; null while it is not a number.</summary>
    public float? Amount => TableEdit.Parse(amount.Text);

    /// <summary>Puts a number into the field, as typing would.</summary>
    internal void Type(string text) => amount.Text = text;

    /// <summary>Presses the Change button: closes the window when what was typed is a number, and says why not otherwise.</summary>
    internal void Confirm() {
        if (Amount is null) {
            problem.Text = amount.Text.Trim().Length == 0
                ? "Type a number first, such as 4 or -2.5."
                : $"\"{amount.Text.Trim()}\" is not a number. Type a number such as 4 or -2.5.";
            problem.Visible = true;
            amount.Focus();
            amount.SelectAll();
            return;
        }
        DialogResult = DialogResult.OK;
    }

    protected override void OnShown(EventArgs e) {
        base.OnShown(e);
        amount.Focus();
    }

    protected override void Dispose(bool disposing) {
        if (disposing) {
            components?.Dispose();
            headingFont.Dispose();
        }
        base.Dispose(disposing);
    }

    private void Change_Click(object? sender, EventArgs e) => Confirm();

    private void Mode_CheckedChanged(object? sender, EventArgs e) => ShowMode();

    private void Amount_TextChanged(object? sender, EventArgs e) => problem.Visible = false;

    /// <summary>The unit beside the field and the example under it follow the way chosen.</summary>
    private void ShowMode() {
        (unit.Text, hint.Text) = Mode switch {
            ChangeMode.Set => (cellUnit, "Every selected cell gets this value."),
            ChangeMode.Add => (cellUnit, "Type 2 to add 2 to every selected cell, -2 to take 2 away."),
            _ => ("percent", "Type 4 for 4 percent more, -3 for 3 percent less. Fractions such as 2.5 work too."),
        };
        amount.AccessibleDescription = hint.Text;
    }
}
