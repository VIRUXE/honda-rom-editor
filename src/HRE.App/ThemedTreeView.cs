using System.ComponentModel;

namespace HRE.App;

/// <summary>
/// The list of the window in the colours of <see cref="DarkTheme"/>, drawn by itself so that the
/// Visual Studio designer shows it as it runs: each row across the whole width, the selected one
/// filled, with a bar in the accent that shows on black where the fill alone is faint, and
/// outlined while the list has the keyboard focus. A row with rows under it is a heading, in bold.
/// In the designer it holds a few rows of example, which are not saved.
/// </summary>
public sealed class ThemedTreeView : TreeView {
    private Font? headingFont;

    public ThemedTreeView() {
        DrawMode = TreeViewDrawMode.OwnerDrawText;
        ApplyTheme();
    }

    /// <summary>Placed on the designer's surface, the list takes a few rows of example.</summary>
    public override ISite? Site {
        get => base.Site;
        set {
            base.Site = value;
            if (value is { DesignMode: true } && base.Nodes.Count == 0) AddExample();
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Color BackColor { get => base.BackColor; set => base.BackColor = value; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Color ForeColor { get => base.ForeColor; set => base.ForeColor = value; }

    /// <summary>The rows are filled at run time; the designer neither shows nor saves them as its own.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new TreeNodeCollection Nodes => base.Nodes;

    /// <summary>Takes the colours of the theme: at start, and when a Windows contrast theme is turned on or off.</summary>
    public void ApplyTheme() {
        BackColor = DarkTheme.Background;
        ForeColor = DarkTheme.Text;
        Invalidate();
    }

    protected override void OnFontChanged(EventArgs e) {
        headingFont?.Dispose();
        headingFont = null;
        base.OnFontChanged(e);
    }

    protected override void OnGotFocus(EventArgs e) {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e) {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnDrawNode(DrawTreeNodeEventArgs e) {
        base.OnDrawNode(e);
        if (e.Node is not { } node || e.Bounds.IsEmpty) return;
        var selected = (e.State & TreeNodeStates.Selected) != 0;
        var row = new Rectangle(0, e.Bounds.Top, ClientSize.Width, e.Bounds.Height);
        var bar = LogicalToDeviceUnits(4);
        using (var back = new SolidBrush(selected ? DarkTheme.Selection : DarkTheme.Background)) e.Graphics.FillRectangle(back, row);
        if (selected) {
            using var accent = new SolidBrush(DarkTheme.HighContrast ? DarkTheme.SelectionText : DarkTheme.Accent);
            e.Graphics.FillRectangle(accent, 0, row.Top, bar, row.Height);
            if (Focused) {
                using var pen = new Pen(DarkTheme.SelectionText);
                e.Graphics.DrawRectangle(pen, bar + 1, row.Top + 1, row.Width - bar - 3, row.Height - 3);
            }
        }
        // Headings in bold, so that they read as headings of what is under them.
        var font = node.Nodes.Count > 0 ? headingFont ??= new Font(Font, FontStyle.Bold) : Font;
        var left = bar + LogicalToDeviceUnits(10) + node.Level * Indent;
        var text = new Rectangle(left, row.Top, Math.Max(row.Width - left - bar, 1), row.Height);
        TextRenderer.DrawText(e.Graphics, node.Text, font, text, selected ? DarkTheme.SelectionText : DarkTheme.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing) {
        if (disposing) headingFont?.Dispose();
        base.Dispose(disposing);
    }

    /// <summary>What the list looks like with a ROM open, for the designer.</summary>
    private void AddExample() {
        Nodes.Add("Overview");
        foreach (var (heading, rows) in new[] {
            ("Fuel", new[] { "Fuel Map (Low Cam)", "Fuel Map (High Cam)", "Injector Dead Time" }),
            ("Ignition", new[] { "Ignition Map (Low Cam)", "Ignition Map (High Cam)" }),
            ("VTEC", new[] { "VTEC Load Threshold", "VTEC Enabled" }),
        }) {
            var group = Nodes.Add(heading);
            foreach (var name in rows) group.Nodes.Add(name);
        }
        ExpandAll();
        SelectedNode = Nodes[1].Nodes[0];
    }
}
