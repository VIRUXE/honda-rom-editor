namespace HRE.App;

/// <summary>
/// A label with its picture before its text, sized to hold both. A standard label draws its picture
/// over its text and leaves it out of its size; this one puts the picture, a symbol that says the
/// same as the words, at the left, and the text after it. The gap follows the font.
/// </summary>
public sealed class GlyphLabel : Label {
    private const TextFormatFlags Flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

    private int Gap => Font.Height / 3;

    public override Size GetPreferredSize(Size proposedSize) {
        var size = base.GetPreferredSize(proposedSize);
        return Image is { } image ? new Size(size.Width + image.Width + Gap, Math.Max(size.Height, image.Height + Padding.Vertical)) : size;
    }

    protected override void OnPaint(PaintEventArgs e) {
        var face = new Rectangle(Padding.Left, Padding.Top, Math.Max(ClientSize.Width - Padding.Horizontal, 1), Math.Max(ClientSize.Height - Padding.Vertical, 1));
        var left = face.Left;
        if (Image is { } image) {
            e.Graphics.DrawImage(image, left, face.Top + (face.Height - image.Height) / 2, image.Width, image.Height);
            left += image.Width + Gap;
        }
        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(left, face.Top, Math.Max(face.Right - left, 1), face.Height), Enabled ? ForeColor : DarkTheme.TextDim, Flags);
    }
}
