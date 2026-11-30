using System.ComponentModel;

namespace HRE.App;

/// <summary>
/// A button in the colours of <see cref="DarkTheme"/>, from its constructor on, so the designer
/// shows it as it runs: the main button of a window in the accent, the others on a card. Windows
/// paints the default button of a window, which is the one Enter presses, in the accent colour of
/// the system, over the colour of the program; this one does not take that look. The focus still
/// shows as its outline. Under a contrast theme it keeps the system's colours.
/// </summary>
public sealed class ThemedButton : Button {
    private bool primary;

    public ThemedButton() => ApplyTheme();

    /// <summary>Whether this is the main button of its window, the one in the accent colour.</summary>
    [Category("Appearance"), DefaultValue(false), Description("Whether this is the main button of its window, the one in the accent colour.")]
    public bool Primary {
        get => primary;
        set {
            primary = value;
            ApplyTheme();
        }
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Color BackColor { get => base.BackColor; set => base.BackColor = value; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Color ForeColor { get => base.ForeColor; set => base.ForeColor = value; }

    public override void NotifyDefault(bool value) => base.NotifyDefault(false);

    private void ApplyTheme() {
        if (DarkTheme.HighContrast) return;
        // Dark text on the accent: light text on it would be too faint to read.
        BackColor = primary ? DarkTheme.Accent : DarkTheme.Card;
        ForeColor = primary ? Color.Black : DarkTheme.Text;
    }
}
