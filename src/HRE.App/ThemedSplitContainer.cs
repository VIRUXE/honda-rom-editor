using System.ComponentModel;

namespace HRE.App;

/// <summary>
/// The divider between the list and the page, in the colours of <see cref="DarkTheme"/> and drawn
/// by itself so that the Visual Studio designer shows it as it runs: black, with a line down the
/// middle of the bar, which is wide enough to grab.
/// </summary>
public sealed class ThemedSplitContainer : SplitContainer {
    public ThemedSplitContainer() => ApplyTheme();

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Color BackColor { get => base.BackColor; set => base.BackColor = value; }

    /// <summary>Takes the colours of the theme: at start, and when a Windows contrast theme is turned on or off.</summary>
    public void ApplyTheme() {
        BackColor = DarkTheme.Background;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        if (Panel1Collapsed || Panel2Collapsed) return;
        using var pen = new Pen(DarkTheme.ControlBorder);
        var x = SplitterRectangle.Left + SplitterRectangle.Width / 2;
        e.Graphics.DrawLine(pen, x, 0, x, Height);
    }
}
