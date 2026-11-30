using System.ComponentModel;

namespace HRE.App;

/// <summary>A list in the colours of <see cref="DarkTheme"/>, from its constructor on, so the designer shows it as it runs.</summary>
public sealed class ThemedTreeView : TreeView {
    public ThemedTreeView() => ApplyTheme();

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Color BackColor { get => base.BackColor; set => base.BackColor = value; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Color ForeColor { get => base.ForeColor; set => base.ForeColor = value; }

    /// <summary>Takes the colours of the theme: at start, and when a Windows contrast theme is turned on or off.</summary>
    public void ApplyTheme() {
        BackColor = DarkTheme.Background;
        ForeColor = DarkTheme.Text;
    }
}
