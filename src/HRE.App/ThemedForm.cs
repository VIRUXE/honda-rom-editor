using System.ComponentModel;

namespace HRE.App;

/// <summary>
/// A window in the colours of <see cref="DarkTheme"/>. It takes them in its constructor, and the
/// Visual Studio designer builds the base class of the form it opens, so the designer shows the
/// window black, as it runs. The colours are the theme's: the designer neither offers nor saves them.
/// </summary>
public class ThemedForm : Form {
    public ThemedForm() => ApplyWindowTheme();

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Color BackColor { get => base.BackColor; set => base.BackColor = value; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Color ForeColor { get => base.ForeColor; set => base.ForeColor = value; }

    /// <summary>Icon, colours and title bar of the window. Call again when the contrast theme changes.</summary>
    protected void ApplyWindowTheme() {
        BackColor = DarkTheme.Background;
        ForeColor = DarkTheme.Text;
        // The designer draws a frame of its own, and would save the icon into the form's resources.
        if (LicenseManager.UsageMode == LicenseUsageMode.Designtime) return;
        Icon = DarkTheme.AppIcon;
        // Windows 11 lets a window choose these; under a contrast theme they are the system's.
        FormCaptionBackColor = DarkTheme.HighContrast ? Color.Empty : DarkTheme.Background;
        FormCaptionTextColor = DarkTheme.HighContrast ? Color.Empty : DarkTheme.Text;
        FormBorderColor = DarkTheme.HighContrast ? Color.Empty : DarkTheme.Border;
    }
}
