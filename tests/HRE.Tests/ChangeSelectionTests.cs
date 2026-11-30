using System.ComponentModel;
using System.Reflection;
using System.Windows.Forms;
using HRE.App;
using HRE.Core;

namespace HRE.Tests;

/// <summary>
/// Changing many cells at once (issue 76): set, add and percent, the larger step of Page Up and
/// Page Down, what the line under the cells says after rounding, the dialog and the menus.
/// </summary>
public class ChangeSelectionTests {
    private static void OnUiThread(Action body) => AppShellTests.OnUiThread(body);

    /// <summary>The fuel map of the mini ROM: stored 1..6 in two rows, the columns multiplied by 1, 2 and 4, so it shows 1 4 12 / 4 10 24.</summary>
    private static (RomDocument Document, ParamDef Fuel) Mini() {
        var session = AppShellTests.MiniSession();
        return (session.Document, session.Defs[0]);
    }

    private static CellRef[] Cells(params (int Row, int Col)[] at) => [.. at.Select(a => new CellRef(a.Row, a.Col))];

    private static byte[] Stored(RomDocument document) => document.Image.Bytes.Slice(0x100, 6).ToArray();

    private static TableGrid Grid(RomDocument document, ParamDef def, List<string> said, params (int Row, int Col)[] selected) {
        var grid = new TableGrid(document, def);
        grid.Announced += said.Add;
        _ = grid.Handle;
        grid.ClearSelection();
        foreach (var (row, col) in selected) grid[col, row].Selected = true;
        return grid;
    }

    [Fact]
    public void APercentageIsOfEachCellAndRoundsToWhatItHolds() {
        var (document, fuel) = Mini();
        var cells = Cells((0, 0), (1, 2));
        var before = document.Image;
        // 1 + 50% is 1.5, which rounds up to 2; 24 + 50% is 36, stored 9 times 4.
        document.Apply("percent", TableEdit.Change(before, fuel, cells, ChangeMode.Percent, 50f));
        Assert.Equal([2, 2, 3, 4, 5, 9], Stored(document));
        Assert.Equal(new ChangeOutcome(2, 0, 50f, 100f), TableEdit.Outcome(before, document.Image, fuel, cells, ChangeMode.Percent, 50f));

        // Plus is up for a negative value too: -18 plus 10 percent is -16.2, stored 3.8, so 4.
        var signed = fuel with { Bias = -20f };
        Assert.Equal(-18f, ParamAccess.CellDisplay(document.Image, signed, 0, 0));
        Assert.Equal(4, document.Image.With(TableEdit.Percent(document.Image, signed, Cells((0, 0)), 10f))[0x100]);
    }

    [Fact]
    public void AddingAndSettingSayWhatCameOutAndWhichCellsStoppedAtTheEnd() {
        var (document, fuel) = Mini();
        var before = document.Image;
        // The middle column moves in twos: 4 + 3 is 7, which a cell there shows as 8.
        document.Apply("add", TableEdit.Change(before, fuel, Cells((0, 1)), ChangeMode.Add, 3f));
        Assert.Equal(new ChangeOutcome(1, 0, 4f, 4f), TableEdit.Outcome(before, document.Image, fuel, Cells((0, 1)), ChangeMode.Add, 3f));

        before = document.Image;
        document.Apply("set", TableEdit.Change(before, fuel, Cells((0, 0), (0, 2)), ChangeMode.Set, 2000f));
        Assert.Equal(new ChangeOutcome(2, 2, 255f, 1020f), TableEdit.Outcome(before, document.Image, fuel, Cells((0, 0), (0, 2)), ChangeMode.Set, 2000f));
    }

    [Fact]
    public void TheLargerStepIsADegreeOfIgnitionAndTwoPercentOfTheRest() {
        var (_, fuel) = Mini();
        Assert.Equal(new LargeStep(ChangeMode.Percent, 2f, "2 percent", "percent"), TableEdit.LargeStepOf(fuel));
        Assert.Equal(new LargeStep(ChangeMode.Add, 1f, "1 degree", "degrees"), TableEdit.LargeStepOf(fuel with { Unit = "° BTDC" }));
        Assert.Equal(ChangeMode.Percent, TableEdit.LargeStepOf(fuel with { Unit = "°C" }).Mode);
        Assert.Equal(new LargeStep(ChangeMode.Add, 0.02f, "0.02 lambda", "lambda"), TableEdit.LargeStepOf(fuel with { Unit = "λ" }));
    }

    [Fact]
    public void TheLargerStepMovesACellAtLeastOneStep() {
        var (document, fuel) = Mini();
        // Two percent of 1 and of 24 is less than a step: each still moves one.
        document.Apply("up", TableEdit.StepLarge(document.Image, fuel, Cells((0, 0), (1, 2)), 1));
        Assert.Equal([2, 2, 3, 4, 5, 7], Stored(document));
        document.Apply("down", TableEdit.StepLarge(document.Image, fuel, Cells((0, 0)), -1));
        document.Apply("down", TableEdit.StepLarge(document.Image, fuel, Cells((0, 0)), -1));
        // At zero there is nothing lower to go to.
        Assert.Equal(0, document.Image[0x100]);
        Assert.False(document.Apply("down", TableEdit.StepLarge(document.Image, fuel, Cells((0, 0)), -1)));

        // Ignition in quarter degrees: one degree is four steps.
        var ignition = fuel with { Unit = "° BTDC", Scale = 0.25f };
        document.Apply("up", TableEdit.StepLarge(document.Image, ignition, Cells((0, 0)), 1));
        Assert.Equal(4, document.Image[0x100]);
    }

    [Fact]
    public void TheGridSaysWhatAChangeCameToAfterRounding() => OnUiThread(() => {
        var said = new List<string>();
        var (document, fuel) = Mini();
        using var grid = Grid(document, fuel, said, (0, 0), (1, 2));
        grid.Change(ChangeMode.Percent, 50f);
        Assert.Equal(("Change Fuel Map by +50 percent", "Changed 2 cells by +50 percent. After rounding to what a cell holds, they changed by +50 to +100 percent."), (document.UndoLabel, said[^1]));

        grid.ClearSelection();
        grid[1, 0].Selected = true;
        grid.Change(ChangeMode.Add, 3f);
        Assert.Equal(("Add 3 to Fuel Map", "Added 3 to 1 cell. After rounding to what a cell holds, it changed by +4."), (document.UndoLabel, said[^1]));
        grid.Change(ChangeMode.Add, -2f);
        Assert.Equal(("Take 2 from Fuel Map", "Took 2 from 1 cell."), (document.UndoLabel, said[^1]));
        grid.Change(ChangeMode.Add, 0f);
        Assert.Equal("Nothing was changed: the cells already hold the nearest value they can to that.", said[^1]);

        grid.ClearSelection();
        grid[0, 0].Selected = grid[2, 0].Selected = true;
        grid.Change(ChangeMode.Set, 2000f);
        Assert.Equal("Set 2 cells to 2000. After rounding to what a cell holds, they show 255 to 1020. 2 cells stopped at the end of what they can hold.", said[^1]);
        grid.Change(ChangeMode.Set, 5000f);
        Assert.Equal("Nothing was changed: the cells are already at the end of what they can hold.", said[^1]);
        grid.Change(ChangeMode.Set, 8f);
        Assert.Equal("Set 2 cells to 8.", said[^1]);
    });

    [Fact]
    public void PageUpAndPageDownTakeTheLargerStep() => OnUiThread(() => {
        var said = new List<string>();
        var (document, fuel) = Mini();
        using var grid = Grid(document, fuel, said, (1, 2));
        bool Press(Keys key) {
            var message = new Message();
            object[] args = [message, key];
            return (bool)typeof(TableGrid).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(grid, args)!;
        }
        Assert.Equal("2 percent", grid.LargeStepText);
        Assert.True(Press(Keys.PageUp));
        Assert.Equal((7, "Raise Fuel Map by 2 percent", "Raised 1 cell by 2 percent. After rounding to what a cell holds, it changed by +16.7 percent."), (document.Image[0x105], document.UndoLabel, said[^1]));
        Assert.True(Press(Keys.PageDown));
        Assert.Equal((6, "Lowered 1 cell by 2 percent. After rounding to what a cell holds, it changed by -14.3 percent."), (document.Image[0x105], said[^1]));

        grid.ClearSelection();
        grid[0, 0].Selected = true;
        Press(Keys.PageDown);
        Assert.Equal(0, document.Image[0x100]);
        Press(Keys.PageDown);
        Assert.Equal("Already at the smallest value a cell here holds.", said[^1]);

        // A table that cannot be changed keeps the keys for moving a page.
        grid.ReadOnly = true;
        var before = document.Image;
        Press(Keys.PageUp);
        Assert.Same(before, document.Image);
    });

    [Fact]
    public void TheMenuOfTheRightButtonNamesTheKeysAndTheLargerStep() => OnUiThread(() => {
        var said = new List<string>();
        var (document, fuel) = Mini();
        using var grid = Grid(document, fuel with { Unit = "° BTDC" }, said, (0, 0));
        var menu = Assert.IsType<ContextMenuStrip>(grid.ContextMenuStrip);
        typeof(ToolStripDropDown).GetMethod("OnOpening", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(menu, [new CancelEventArgs()]);
        var items = menu.Items.OfType<ToolStripMenuItem>().ToList();
        Assert.Equal(["&Change selected cells...", "&Raise by 1 degree", "&Lower by 1 degree", "Raise a s&tep", "Lower a st&ep", "&Interpolate", "Interpolate &along the rows", "Interpolate along the colu&mns", "&Smooth...", "C&opy", "&Paste"], items.Select(i => i.Text));
        Assert.Equal(["Ctrl+E", "Page Up", "Page Down", "+", "-", "Ctrl+I", "", "", "Ctrl+M", "Ctrl+C", "Ctrl+V"], items.Select(i => i.ShortcutKeyDisplayString));
        Assert.All(items, i => Assert.True(i.Enabled && i.AccessibleDescription is { Length: > 0 }, i.Text));
        items[1].PerformClick();
        Assert.Equal("Raised 1 cell by 1 degree.", said[^1]);

        // In a table that cannot be changed only copying is left.
        grid.ReadOnly = true;
        typeof(ToolStripDropDown).GetMethod("OnOpening", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(menu, [new CancelEventArgs()]);
        Assert.Equal(["C&opy"], items.Where(i => i.Enabled).Select(i => i.Text));
    });

    [Fact]
    public void TheDialogKeepsItsWindowOpenUntilANumberIsTyped() => OnUiThread(() => {
        using var dialog = new ChangeCellsForm("Fuel Map", 12, "They show 1 to 24 now.", "", ChangeMode.Percent, Control.DefaultFont);
        Assert.Equal(ChangeMode.Percent, dialog.Mode);
        dialog.Confirm();
        Assert.Equal(DialogResult.None, dialog.DialogResult);
        var problem = dialog.Controls.Find("problem", true).Single();
        Assert.Equal("Type a number first, such as 4 or -2.5.", problem.Text);
        dialog.Type("four");
        dialog.Confirm();
        Assert.Equal("\"four\" is not a number. Type a number such as 4 or -2.5.", problem.Text);
        dialog.Type("-2,5");
        dialog.Confirm();
        Assert.Equal((DialogResult.OK, -2.5f), (dialog.DialogResult, dialog.Amount));
        Assert.Equal("Change 12 cells of Fuel Map", dialog.Controls.Find("heading", true).Single().Text);
    });

    [Fact]
    public void TheDialogChangesTheSelectionAndOpensOnTheWayOfTheTable() => OnUiThread(() => {
        var said = new List<string>();
        var (document, fuel) = Mini();
        using var grid = Grid(document, fuel with { Unit = "° BTDC" }, said, (1, 0), (1, 1));
        ChangeCellsForm? shown = null;
        grid.AskDialog = dialog => {
            shown = dialog;
            Assert.Equal(ChangeMode.Add, dialog.Mode);
            Assert.Equal("They show 4 to 10 now.", dialog.Controls.Find("now", true).Single().Text);
            Assert.Equal("° BTDC", dialog.Controls.Find("unit", true).Single().Text);
            dialog.Type("2");
            dialog.Confirm();
            return dialog.DialogResult;
        };
        grid.AskChange();
        Assert.NotNull(shown);
        Assert.Equal("Added 2 to 2 cells.", said[^1]);
        // 4 + 2 is stored 6; 10 + 2 in the column that doubles is stored 6 as well.
        Assert.Equal([6, 6], Stored(document)[3..5]);

        // Cancelled: nothing changes.
        var before = document.Image;
        grid.AskDialog = _ => DialogResult.Cancel;
        grid.AskChange();
        Assert.Same(before, document.Image);
    });

    [Fact]
    public void TheEditMenuChangesTheTableOnThePage() => OnUiThread(() => EditingTests.WithMiniFile((_, path) => {
        using var form = new MainForm([DefinitionPackTests.Mini()], [], new AppSettings());
        var menu = form.MainMenuStrip!.Items.Cast<ToolStripMenuItem>().SelectMany(t => t.DropDownItems.OfType<ToolStripMenuItem>()).ToList();
        var change = menu.Single(i => i.ShortcutKeys == (Keys.Control | Keys.E));
        var (raise, lower) = (menu.Single(i => i.ShortcutKeyDisplayString == "Page Up"), menu.Single(i => i.ShortcutKeyDisplayString == "Page Down"));
        Assert.False(change.Enabled || raise.Enabled || lower.Enabled);

        form.OpenRom(path);
        Assert.False(change.Enabled);
        Assert.True(form.SelectParam("Fuel Map"));
        Assert.True(change.Enabled && raise.Enabled && lower.Enabled);
        Assert.Equal(("Raise by &2 percent", "Lo&wer by 2 percent"), (raise.Text, lower.Text));

        var grid = form.Page.Grid!;
        grid.ClearSelection();
        grid[2, 1].Selected = true;
        raise.PerformClick();
        Assert.Equal(7, form.Session!.Image[0x105]);
        Assert.Contains("Raised 1 cell by 2 percent. After rounding to what a cell holds, it changed by +16.7 percent.", form.Page.Controls.OfType<Label>().Select(l => l.Text));
        lower.PerformClick();
        Assert.Equal(6, form.Session.Image[0x105]);

        grid.AskDialog = dialog => {
            dialog.Type("10");
            dialog.Confirm();
            return dialog.DialogResult;
        };
        change.PerformClick();
        Assert.Equal(7, form.Session.Image[0x105]);
    }));
}
