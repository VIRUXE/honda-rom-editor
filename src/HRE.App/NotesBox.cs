using HRE.Core;

namespace HRE.App;

/// <summary>
/// The notes of a ROM, to write in: a plain text field of several lines. What is typed goes into
/// the document at once, so the window knows there is something to save; Ctrl+Z takes back the
/// last typing, as in any text field.
/// </summary>
public sealed class NotesBox : TextBox {
    private bool loading;

    public NotesBox(RomDocument document) {
        Document = document;
        AccessibleName = "Notes";
        Multiline = true;
        AcceptsReturn = true;
        WordWrap = true;
        ScrollBars = ScrollBars.Vertical;
        MaxLength = RomNotes.Longest;
        BorderStyle = BorderStyle.FixedSingle;
        VisualStylesMode = VisualStylesMode.Classic;
        ApplyTheme();
        Reload();
        document.NotesChanged += Reload;
    }

    public RomDocument Document { get; }

    /// <summary>Takes the colours of the theme: at start, and when a Windows contrast theme is turned on or off.</summary>
    public void ApplyTheme() {
        BackColor = DarkTheme.Surface;
        ForeColor = DarkTheme.Text;
    }

    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        SetMargins();
    }

    protected override void OnFontChanged(EventArgs e) {
        base.OnFontChanged(e);
        if (IsHandleCreated) SetMargins();
    }

    protected override void OnTextChanged(EventArgs e) {
        base.OnTextChanged(e);
        if (!loading) Document.SetNotes(Text);
    }

    protected override void OnKeyDown(KeyEventArgs e) {
        // A text field of several lines does not select all on Ctrl+A by itself.
        if (e.KeyData == (Keys.Control | Keys.A)) {
            SelectAll();
            e.SuppressKeyPress = e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void Dispose(bool disposing) {
        if (disposing) Document.NotesChanged -= Reload;
        base.Dispose(disposing);
    }

    /// <summary>Keeps the text off the border by a third of a line on the left and on the right, as the text size changes.</summary>
    private void SetMargins() {
        const int SetMarginsMessage = 0xD3, LeftAndRight = 0x1 | 0x2;
        var margin = Math.Max(Font.Height / 3, 2);
        SendMessage(Handle, SetMarginsMessage, LeftAndRight, margin | margin << 16);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    /// <summary>Takes in the notes of the document, when they changed other than by typing here.</summary>
    private void Reload() {
        // The field breaks lines only at CR LF; notes written in another program may have LF alone.
        var notes = Document.Notes.ReplaceLineEndings("\r\n");
        if (Text == notes) return;
        loading = true;
        Text = notes;
        loading = false;
    }
}
