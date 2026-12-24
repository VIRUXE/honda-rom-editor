namespace HRE.App;

/// <summary>
/// The list of the ECUs a tune can be built for, the standard drop-down list of Windows Forms,
/// which brings the keyboard and what a screen reader needs, drawn in the theme. Each ECU is shown
/// with the symbol of how the tune's program fits it, in its colour, then its name and the state in
/// words; in the open list an ECU nobody has run a tune on yet says so on a second line. A screen
/// reader reads the item's text, which says all of it. All sizes come from the font. In the
/// designer it is an empty list.
/// </summary>
public sealed class EcuSelector : ComboBox {
    private const TextFormatFlags Line = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;

    private const TextFormatFlags Symbol = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;

    /// <summary>How a line is measured: in full, whatever room it is given.</summary>
    private const TextFormatFlags Measured = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

    /// <summary>The height Windows Forms gives the open list until it is set.</summary>
    private const int DefaultDropDownHeight = 106;

    private IReadOnlyList<EcuChoice>? choices;
    private string? wanted;
    private Font? glyphFont;

    /// <summary>The width that holds the widest ECU; 0 until there are ECUs to measure.</summary>
    private int fitted;

    /// <summary>Whether a key or a letter pressed while the list is closed is being handled: what it changes is a step through the list, not yet a pick.</summary>
    private bool keying;

    /// <summary>Raises <see cref="Picked"/> for the ECU the keys stopped on, once they have stopped for <see cref="SettleTime"/>.</summary>
    private readonly System.Windows.Forms.Timer settle = new();

    public EcuSelector() {
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawVariable;
        // The row it stands in asks it for its size: the width of its widest ECU, the height of its items.
        AutoSize = true;
        AccessibleName = "ECU";
        AccessibleDescription = "The engine computer this tune is built for. Picking another builds the ROM again; the tune itself does not change.";
        ItemHeight = LineHeight;
        ApplyTheme();
        settle.Interval = (int)SettleTime.TotalMilliseconds;
        settle.Tick += (_, _) => PickNow();
    }

    /// <summary>
    /// How long the keys must rest in the closed list before the ECU they are on is picked. Each ECU
    /// is shown, and read by a screen reader, as it is reached; only the one stopped on is built for.
    /// </summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public TimeSpan SettleTime {
        get;
        set {
            field = value;
            settle.Interval = Math.Max(1, (int)value.TotalMilliseconds);
        }
    } = TimeSpan.FromMilliseconds(600);

    /// <summary>
    /// The user picked an ECU: in the open list at once; with the keys while the list is closed, for
    /// the ECU they stop on, once they have rested for <see cref="SettleTime"/>, or at once on Enter or
    /// when the keyboard leaves the list. The id says which. Never raised by <see cref="SetChoices"/>.
    /// </summary>
    public event Action<string>? Picked;

    /// <summary>The id of the ECU shown as picked; null when the list is empty.</summary>
    public string? SelectedId => (SelectedItem as EcuChoice)?.Ecu.Id;

    /// <summary>
    /// Shows these ECUs, with the one of <paramref name="selectedId"/> picked, without raising
    /// <see cref="Picked"/>. The same list given again keeps its items. While the list is open, or the
    /// keys are going through it closed, the user is looking through it: the ECU is shown as picked
    /// once it closes, or once the ECU the keys stopped on is picked. Another list is that of another
    /// tune: an ECU the keys were on in the list before is not picked.
    /// </summary>
    public void SetChoices(IReadOnlyList<EcuChoice> choices, string selectedId) {
        ArgumentNullException.ThrowIfNull(choices);
        wanted = selectedId;
        if (!ReferenceEquals(choices, this.choices)) {
            settle.Stop();
            this.choices = choices;
            BeginUpdate();
            try {
                Items.Clear();
                Items.AddRange([.. choices]);
            } finally {
                EndUpdate();
            }
            FitWidth();
            FitHeight();
        }
        if (!DroppedDown && !settle.Enabled) ShowWanted();
    }

    /// <summary>
    /// Forgets the ECU the keys were on in the closed list and had not rested on long enough to be
    /// picked: the tune it was for is no longer open.
    /// </summary>
    public void DropPick() {
        if (!settle.Enabled) return;
        settle.Stop();
        if (!DroppedDown) ShowWanted();
    }

    /// <summary>Takes the colours of the theme: at start, and when a Windows contrast theme is turned on or off.</summary>
    public void ApplyTheme() {
        BackColor = DarkTheme.Surface;
        ForeColor = DarkTheme.Text;
        Invalidate();
    }

    /// <summary>A line of text and the room around it.</summary>
    private int LineHeight => Font.Height + 2 * Pad;

    private int Pad => Math.Max(Font.Height / 5, 2);

    /// <summary>The room taken by the symbol before the name, with the gap after it.</summary>
    private int GlyphRoom => Glyphs.Family is null ? 0 : Font.Height * 3 / 2;

    /// <summary>
    /// The width that holds the widest ECU, which the row it stands in gives it, and the height the
    /// list has: that of its items, which follow the font, and not only of a line of text.
    /// </summary>
    public override Size GetPreferredSize(Size proposedSize) {
        var size = base.GetPreferredSize(proposedSize);
        return new Size(fitted > 0 ? fitted : size.Width, Math.Max(size.Height, Height));
    }

    protected override void OnSizeChanged(EventArgs e) {
        base.OnSizeChanged(e);
        // Windows sets the height of the list from its items once it is a window, after the row it
        // stands in was laid out for a line of text: the row is laid out again for the list as it is.
        Parent?.PerformLayout(this, nameof(Height));
    }

    protected override void WndProc(ref Message m) {
        const int WM_KEYDOWN = 0x0100;
        const int WM_CHAR = 0x0102;
        // A letter goes to the next ECU whose name starts with it, as an arrow key goes to the next one.
        if (m.Msg is not (WM_KEYDOWN or WM_CHAR) || DroppedDown) {
            base.WndProc(ref m);
            return;
        }
        // Enter takes the ECU the keys are on.
        if (m.Msg == WM_KEYDOWN && (Keys)(int)m.WParam == Keys.Return && settle.Enabled) PickNow();
        keying = true;
        try {
            base.WndProc(ref m);
        } finally {
            keying = false;
        }
    }

    protected override void OnSelectionChangeCommitted(EventArgs e) {
        base.OnSelectionChangeCommitted(e);
        // An arrow key in the closed list steps to the next ECU: it is picked once the keys rest on it.
        if (keying) {
            settle.Stop();
            settle.Start();
            return;
        }
        settle.Stop();
        if (SelectedId is { } id) Picked?.Invoke(id);
    }

    protected override void OnLeave(EventArgs e) {
        base.OnLeave(e);
        if (settle.Enabled) PickNow();
    }

    /// <summary>Picks the ECU the keys stopped on.</summary>
    private void PickNow() {
        settle.Stop();
        if (!IsDisposed && !Disposing && SelectedId is { } id) Picked?.Invoke(id);
    }

    protected override void OnDropDown(EventArgs e) {
        // The list opens on the ECU the keys were on: the user chooses there now, and nothing is picked until they do.
        settle.Stop();
        base.OnDropDown(e);
    }

    protected override void OnHandleDestroyed(EventArgs e) {
        // A list that is gone picks nothing.
        settle.Stop();
        base.OnHandleDestroyed(e);
    }

    protected override void OnDropDownClosed(EventArgs e) {
        base.OnDropDownClosed(e);
        // Windows tells of the choice made and of the list closing in no set order: the ECU picked is
        // shown once both have been told, or the choice would be undone before it was heard.
        if (IsHandleCreated) BeginInvoke(() => {
            if (!IsDisposed && !DroppedDown) ShowWanted();
        });
    }

    protected override void OnFontChanged(EventArgs e) {
        base.OnFontChanged(e);
        glyphFont?.Dispose();
        glyphFont = null;
        ItemHeight = LineHeight;
        // Each item is measured as it is added: they are measured again in the new size.
        if (Items.Count > 0) RefreshItems();
        FitWidth();
        FitHeight();
    }

    protected override void OnMeasureItem(MeasureItemEventArgs e) {
        base.OnMeasureItem(e);
        if (e.Index < 0 || e.Index >= Items.Count || Items[e.Index] is not EcuChoice choice) return;
        e.ItemHeight = OpenHeight(choice);
        e.ItemWidth = OpenWidth(choice);
    }

    protected override void OnDrawItem(DrawItemEventArgs e) {
        var g = e.Graphics;
        var selected = (e.State & DrawItemState.Selected) != 0;
        using (var back = new SolidBrush(selected ? DarkTheme.Selection : DarkTheme.Surface)) g.FillRectangle(back, e.Bounds);
        if (e.Index >= 0 && e.Index < Items.Count && Items[e.Index] is EcuChoice choice) {
            var closed = (e.State & DrawItemState.ComboBoxEdit) != 0;
            var severity = Details.FitSeverity(choice.State);
            var left = e.Bounds.Left + Pad;
            var top = e.Bounds.Top + Pad;
            if (Glyphs.Family is { } family) {
                // As the symbol beside the list is drawn: centred in a square as tall as the line. On
                // the highlight it takes the colour of the highlighted text, which every theme makes
                // readable there; the symbol's shape and the words still say the state.
                glyphFont ??= new Font(family, Font.Height * 0.72f, GraphicsUnit.Pixel);
                TextRenderer.DrawText(g, Glyphs.For(severity), glyphFont, new Rectangle(left, top, Font.Height, Font.Height), selected ? DarkTheme.SelectionText : DarkTheme.SeverityColor(severity), Symbol);
            }
            var textLeft = left + GlyphRoom;
            var width = Math.Max(e.Bounds.Right - textLeft - Pad, 1);
            TextRenderer.DrawText(g, FirstLine(choice), Font, new Rectangle(textLeft, top, width, Font.Height), selected ? DarkTheme.SelectionText : DarkTheme.Text, Line);
            // The closed list has no room for it: the state beside the list says it.
            if (!closed && !choice.Ecu.Tested) {
                TextRenderer.DrawText(g, Details.Untested, Font, new Rectangle(textLeft, top + Font.Height, width, Font.Height), selected ? DarkTheme.SelectionText : DarkTheme.TextDim, Line);
            }
        }
        if ((e.State & DrawItemState.Focus) != 0 && (e.State & DrawItemState.NoFocusRect) == 0) {
            using var pen = new Pen(DarkTheme.SelectionText) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot };
            g.DrawRectangle(pen, e.Bounds.Left, e.Bounds.Top, e.Bounds.Width - 1, e.Bounds.Height - 1);
        }
    }

    protected override void Dispose(bool disposing) {
        if (disposing) {
            settle.Stop();
            settle.Dispose();
            glyphFont?.Dispose();
        }
        base.Dispose(disposing);
    }

    /// <summary>What the closed list shows of an ECU, after the symbol: its name and the state in words.</summary>
    private static string FirstLine(EcuChoice choice) => $"{choice.Ecu.Name} - {Details.FitWords(choice.State)}";

    /// <summary>The height an item takes in the open list: a line, and a second one for an ECU nobody has run a tune on yet.</summary>
    private int OpenHeight(EcuChoice choice) => choice.Ecu.Tested ? LineHeight : LineHeight + Font.Height;

    /// <summary>The width an item takes in the open list, with its second line.</summary>
    private int OpenWidth(EcuChoice choice) {
        var text = TextRenderer.MeasureText(FirstLine(choice), Font, Size.Empty, Measured).Width;
        if (!choice.Ecu.Tested) text = Math.Max(text, TextRenderer.MeasureText(Details.Untested, Font, Size.Empty, Measured).Width);
        return 2 * Pad + GlyphRoom + text;
    }

    /// <summary>As wide as the widest ECU, with room for the button that opens the list; the open list as wide as its widest item.</summary>
    private void FitWidth() {
        if (choices is not { Count: > 0 } all) return;
        var button = Font.Height * 2;
        var closed = all.Max(c => 2 * Pad + GlyphRoom + TextRenderer.MeasureText(FirstLine(c), Font, Size.Empty, Measured).Width);
        fitted = closed + button;
        DropDownWidth = Math.Max(fitted, all.Max(OpenWidth) + button);
        Width = fitted;
        Parent?.PerformLayout(this, nameof(Width));
    }

    /// <summary>
    /// The open list as tall as all its items and its border, so that every ECU is seen without a
    /// scroll bar; no taller than most of the screen it opens on, where it scrolls.
    /// </summary>
    private void FitHeight() {
        if (choices is not { Count: > 0 } all) return;
        var height = all.Sum(OpenHeight) + 2 * SystemInformation.BorderSize.Height;
        var screen = Screen.FromControl(this).WorkingArea.Height;
        height = Math.Min(height, Math.Max(screen * 3 / 4, LineHeight));
        // Windows Forms takes its default height to mean "not set", and then sizes the list from one line per item.
        if (height == DefaultDropDownHeight) height++;
        DropDownHeight = height;
    }

    private void ShowWanted() {
        var index = choices is null ? -1 : choices.ToList().FindIndex(c => c.Ecu.Id == wanted);
        if (SelectedIndex != index) SelectedIndex = index;
    }
}
