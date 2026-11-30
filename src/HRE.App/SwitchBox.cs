using HRE.Core;

namespace HRE.App;

/// <summary>
/// A switch, which is on or off, to read and to change. It is the standard check box of Windows
/// Forms, which brings the space bar and what a screen reader needs: its name and whether it is
/// ticked. Its label says what on means, in the words of the switch's own name.
/// </summary>
public sealed class SwitchBox : CheckBox {
    private bool loading;

    public SwitchBox(RomDocument document, ParamDef def) {
        Document = document;
        Def = def;
        Text = def.Name;
        AccessibleName = def.Name;
        AutoSize = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Reload();
        document.Changed += Reload;
    }

    /// <summary>Something happened that the user should be told: what the switch was set to.</summary>
    public event Action<string>? Announced;

    public RomDocument Document { get; }
    public ParamDef Def { get; }

    /// <summary>Takes the colours of the theme: at start, and when a Windows contrast theme is turned on or off.</summary>
    public void ApplyTheme() {
        BackColor = DarkTheme.Background;
        ForeColor = DarkTheme.Text;
    }

    /// <summary>Turns the switch on or off in the document, as one step that can be undone.</summary>
    public void Turn(bool on) {
        if (ParamAccess.IsOn(Document.Image, Def) == on) return;
        Document.Apply($"Turn {Def.Name} {(on ? "on" : "off")}", ParamAccess.SwitchWrites(Document.Image, Def, on));
        Announced?.Invoke($"{Def.Name}: {(on ? "on" : "off")}");
    }

    /// <summary>
    /// Windows draws the box in the accent colour of the system, which is neither the theme's nor
    /// Honda red; the switch draws a grey square, and a light square with a dark tick when it is on.
    /// Under a contrast theme Windows draws it.
    /// </summary>
    /// <summary>The square grows with the text, so that it is still easy to see and to hit when the text is made larger.</summary>
    private int GlyphSize => Math.Max(LogicalToDeviceUnits(16), Font.Height * 3 / 4);

    /// <summary>The size Windows gives the box, wider by as much as the square grew with the text.</summary>
    public override Size GetPreferredSize(Size proposedSize) {
        var size = base.GetPreferredSize(proposedSize);
        return new Size(size.Width + GlyphSize - LogicalToDeviceUnits(16), Math.Max(size.Height, GlyphSize));
    }

    protected override void OnPaint(PaintEventArgs pevent) {
        if (DarkTheme.HighContrast) {
            base.OnPaint(pevent);
            return;
        }
        var g = pevent.Graphics;
        g.Clear(Parent?.BackColor ?? DarkTheme.Background);
        var size = GlyphSize;
        var box = new Rectangle(Padding.Left, (ClientSize.Height - size) / 2, size - 1, size - 1);
        var ink = Enabled ? DarkTheme.Text : DarkTheme.TextDim;
        if (Checked) {
            using var fill = new SolidBrush(ink);
            g.FillRectangle(fill, box);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var tick = new Pen(DarkTheme.Background, Math.Max(LogicalToDeviceUnits(2), size / 8f)) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
            float x = box.Left, y = box.Top, s = box.Width;
            g.DrawLines(tick, [new PointF(x + s * 0.22f, y + s * 0.52f), new PointF(x + s * 0.42f, y + s * 0.72f), new PointF(x + s * 0.78f, y + s * 0.3f)]);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
        } else {
            using var border = new Pen(Focused ? ink : DarkTheme.ControlBorder, LogicalToDeviceUnits(1) * 1.5f);
            g.DrawRectangle(border, box);
        }

        var left = box.Right + LogicalToDeviceUnits(4);
        var text = new Rectangle(left, 0, Math.Max(ClientSize.Width - left, 1), ClientSize.Height);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis;
        if (!ShowKeyboardCues) flags |= TextFormatFlags.HidePrefix;
        TextRenderer.DrawText(g, Text, Font, text, ink, flags);
        if (Focused && ShowFocusCues) {
            var measured = TextRenderer.MeasureText(g, Text, Font, text.Size, flags);
            var outline = new Rectangle(left - 1, (ClientSize.Height - measured.Height) / 2 - 1, Math.Min(measured.Width, text.Width) + 1, measured.Height + 1);
            using var pen = new Pen(DarkTheme.ControlBorder) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot };
            g.DrawRectangle(pen, outline);
        }
    }

    protected override void OnCheckedChanged(EventArgs e) {
        base.OnCheckedChanged(e);
        if (!loading) Turn(Checked);
    }

    protected override void Dispose(bool disposing) {
        if (disposing) Document.Changed -= Reload;
        base.Dispose(disposing);
    }

    /// <summary>Takes in the document as it is now: after a change, an undo or a redo.</summary>
    private void Reload() {
        loading = true;
        Checked = ParamAccess.IsOn(Document.Image, Def);
        loading = false;
    }
}
