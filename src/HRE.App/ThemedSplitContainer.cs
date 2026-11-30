using System.ComponentModel;

namespace HRE.App;

/// <summary>
/// A divider in the colours of <see cref="DarkTheme"/>, from its constructor on, so the designer
/// shows it as it runs: the bar between the panels grey, to see where to grab it, the panels black.
/// </summary>
public sealed class ThemedSplitContainer : SplitContainer {
    public ThemedSplitContainer() => ApplyTheme();

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Color BackColor { get => base.BackColor; set => base.BackColor = value; }

    /// <summary>Takes the colours of the theme: at start, and when a Windows contrast theme is turned on or off.</summary>
    public void ApplyTheme() {
        BackColor = DarkTheme.ControlBorder;
        Panel1.BackColor = Panel2.BackColor = DarkTheme.Background;
    }
}
