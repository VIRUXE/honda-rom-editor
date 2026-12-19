using HRE.Core;

namespace HRE.App;

/// <summary>
/// A switch, which is on or off, to read and to change: a check box in the theme. Its label says
/// what on means, in the words of the switch's own name.
/// </summary>
public sealed class SwitchBox : ThemedCheckBox {
    private bool loading;

    public SwitchBox(RomDocument document, ParamDef def) {
        Document = document;
        Def = def;
        Text = def.Name;
        AccessibleName = def.Name;
        if (document.IsReadOnly) AutoCheck = false;
        Reload();
        document.Changed += Reload;
    }

    /// <summary>Something happened that the user should be told: what the switch was set to.</summary>
    public event Action<string>? Announced;

    public RomDocument Document { get; }
    public ParamDef Def { get; }

    /// <summary>Turns the switch on or off in the document, as one step that can be undone.</summary>
    public void Turn(bool on) {
        if (Document.IsReadOnly) return;
        if (ParamAccess.IsOn(Document.Image, Def) == on) return;
        Document.Apply($"Turn {Def.Name} {(on ? "on" : "off")}", ParamAccess.SwitchWrites(Document.Image, Def, on));
        Announced?.Invoke($"{Def.Name}: {(on ? "on" : "off")}");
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
