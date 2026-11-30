using System.ComponentModel;

namespace HRE.App;

/// <summary>
/// A window in the colours of <see cref="DarkTheme"/>. It takes them in its constructor, and the
/// Visual Studio designer builds the base class of the form it opens, so the designer shows the
/// window black, as it runs. The colours and the icon are the theme's: the designer neither offers
/// nor saves them.
/// </summary>
public class ThemedForm : Form {
    public ThemedForm() => ApplyWindowTheme();

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Color BackColor { get => base.BackColor; set => base.BackColor = value; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Color ForeColor { get => base.ForeColor; set => base.ForeColor = value; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new Icon? Icon { get => base.Icon; set => base.Icon = value; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new Color FormCaptionBackColor { get => base.FormCaptionBackColor; set => base.FormCaptionBackColor = value; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new Color FormCaptionTextColor { get => base.FormCaptionTextColor; set => base.FormCaptionTextColor = value; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new Color FormBorderColor { get => base.FormBorderColor; set => base.FormBorderColor = value; }

    /// <summary>Icon, colours and title bar of the window. Call again when the contrast theme changes.</summary>
    protected void ApplyWindowTheme() {
        BackColor = DarkTheme.Background;
        ForeColor = DarkTheme.Text;
        Icon = DarkTheme.AppIcon;
        // Windows 11 lets a window choose these; under a contrast theme they are the system's.
        FormCaptionBackColor = DarkTheme.HighContrast ? Color.Empty : DarkTheme.Background;
        FormCaptionTextColor = DarkTheme.HighContrast ? Color.Empty : DarkTheme.Text;
        FormBorderColor = DarkTheme.HighContrast ? Color.Empty : DarkTheme.Border;
    }
}
