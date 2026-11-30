using System.Drawing.Drawing2D;

namespace HRE.App;

/// <summary>
/// A choice of one among several in the colours of <see cref="DarkTheme"/>, drawn by itself so
/// that the Visual Studio designer shows it as it runs. Windows draws the circle of a radio button
/// in the accent colour of the system, which is neither the theme's nor Honda red; this one draws
/// a grey ring, and a light ring with a light dot when it is chosen. Keys, mnemonics and what a
/// screen reader hears are the standard radio button's. Under a contrast theme Windows draws it.
/// </summary>
public sealed class ThemedRadioButton : RadioButton {
    private const int Glyph = 16;
    private const int Gap = 4;

    public ThemedRadioButton() => SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);

    /// <summary>The circle grows with the text, so that it is still easy to see and to hit when the text is made larger.</summary>
    private int GlyphSize => Math.Max(LogicalToDeviceUnits(Glyph), Font.Height * 3 / 4);

    /// <summary>The size Windows gives the button, wider by as much as the circle grew with the text.</summary>
    public override Size GetPreferredSize(Size proposedSize) {
        var size = base.GetPreferredSize(proposedSize);
        return new Size(size.Width + GlyphSize - LogicalToDeviceUnits(Glyph), Math.Max(size.Height, GlyphSize));
    }

    protected override void OnPaint(PaintEventArgs pevent) {
        if (DarkTheme.HighContrast) {
            base.OnPaint(pevent);
            return;
        }
        var g = pevent.Graphics;
        g.Clear(Parent?.BackColor ?? DarkTheme.Background);
        var size = GlyphSize;
        var circle = new Rectangle(Padding.Left, (ClientSize.Height - size) / 2, size - 1, size - 1);
        var ink = Enabled ? DarkTheme.Text : DarkTheme.TextDim;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var ring = new Pen(Checked || Focused ? ink : DarkTheme.ControlBorder, LogicalToDeviceUnits(1) * 1.5f)) g.DrawEllipse(ring, circle);
        if (Checked) {
            var inset = size * 5 / Glyph;
            using var dot = new SolidBrush(ink);
            g.FillEllipse(dot, Rectangle.Inflate(circle, -inset + 1, -inset + 1));
        }
        g.SmoothingMode = SmoothingMode.Default;

        var left = circle.Right + LogicalToDeviceUnits(Gap);
        var text = new Rectangle(left, 0, Math.Max(ClientSize.Width - left, 1), ClientSize.Height);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis;
        if (!ShowKeyboardCues) flags |= TextFormatFlags.HidePrefix;
        TextRenderer.DrawText(g, Text, Font, text, ink, flags);
        if (Focused && ShowFocusCues) {
            var measured = TextRenderer.MeasureText(g, Text, Font, text.Size, flags);
            var box = new Rectangle(left - 1, (ClientSize.Height - measured.Height) / 2 - 1, Math.Min(measured.Width, text.Width) + 1, measured.Height + 1);
            using var pen = new Pen(DarkTheme.ControlBorder) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(pen, box);
        }
    }
}
