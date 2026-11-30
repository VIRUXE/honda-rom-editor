using System.ComponentModel;
using System.Reflection;
using System.Windows.Forms;
using HRE.App;
using HRE.Core;

namespace HRE.Tests;

/// <summary>
/// Interpolation (issue 77): the cells between the ends of a selection filled in a straight line,
/// along the rows, along the columns or from the four corners; one step to undo; the same
/// commands in the cells, in the Edit menu and in the graph.
/// </summary>
public class InterpolateTests {
    private static void OnUiThread(Action body) => AppShellTests.OnUiThread(body);

    /// <summary>The fuel map of the mini ROM laid out as <paramref name="rows"/> by <paramref name="cols"/> plain cells, filled with <paramref name="values"/> row by row.</summary>
    private static (RomDocument Document, ParamDef Table) Table(int rows, int cols, params byte[] values) {
        var session = AppShellTests.MiniSession();
        var table = session.Defs[0] with { Multiplier = null, Kind = new ParamKind.Table(rows, cols) };
        session.Document.Apply("fill", [.. values.Select((v, i) => (0x100 + i, v))]);
        return (session.Document, table);
    }

    private static CellRef[] Block(int top, int left, int bottom, int right) =>
        [.. from row in Enumerable.Range(top, bottom - top + 1) from col in Enumerable.Range(left, right - left + 1) select new CellRef(row, col)];

    private static byte[] Stored(RomDocument document, int count) => document.Image.Bytes.Slice(0x100, count).ToArray();

    [Fact]
    public void AlongARowTheCellsBetweenTheEndsGoInEvenSteps() {
        // The example of the help: 20, and 30 five cells further, make 22, 24, 26, 28 between.
        var (document, table) = Table(1, 6, 20, 0, 0, 0, 0, 30);
        document.Apply("interpolate", TableEdit.Interpolate(document.Image, table, Block(0, 0, 0, 5), Interpolation.AlongRows));
        Assert.Equal([20, 22, 24, 26, 28, 30], Stored(document, 6));
    }

    [Fact]
    public void EachRowRunsBetweenItsOwnFirstAndLastSelectedCell() {
        var (document, table) = Table(2, 4, 10, 0, 0, 40, 0, 8, 0, 2);
        // The second row is selected from its second cell: its ends are 8 and 2.
        CellRef[] cells = [.. Block(0, 0, 0, 3), .. Block(1, 1, 1, 3)];
        document.Apply("interpolate", TableEdit.Interpolate(document.Image, table, cells, Interpolation.AlongRows));
        Assert.Equal([10, 20, 30, 40, 0, 8, 5, 2], Stored(document, 8));
    }

    [Fact]
    public void AlongAColumnTheRowsBetweenFollowTheLine() {
        // Ignition from 20 to 30 over four rows: 22.5, 25 and 27.5 between, in half degrees.
        var (document, table) = Table(5, 1, 40, 0, 0, 0, 60);
        var ignition = table with { Scale = 0.5f, Unit = "° BTDC" };
        var cells = Block(0, 0, 4, 0);
        Assert.Equal([22.5f, 25f, 27.5f], TableEdit.InterpolationTargets(document.Image, ignition, cells, Interpolation.AlongColumns).OrderBy(t => t.Key.Row).Select(t => t.Value));
        document.Apply("interpolate", TableEdit.Interpolate(document.Image, ignition, cells, Interpolation.AlongColumns));
        Assert.Equal([40, 45, 50, 55, 60], Stored(document, 5));
    }

    [Fact]
    public void BothWaysABlockIsFilledFromItsFourCorners() {
        var (document, table) = Table(3, 3, 0, 9, 20, 9, 9, 9, 40, 9, 100);
        document.Apply("interpolate", TableEdit.Interpolate(document.Image, table, Block(0, 0, 2, 2), Interpolation.Both));
        Assert.Equal([0, 10, 20, 20, 40, 60, 40, 70, 100], Stored(document, 9));
    }

    [Fact]
    public void BothWaysOneRowIsTheStraightLineBetweenItsEnds() {
        var (document, table) = Table(1, 5, 4, 0, 0, 0, 12);
        document.Apply("interpolate", TableEdit.Interpolate(document.Image, table, Block(0, 0, 0, 4), Interpolation.Both));
        Assert.Equal([4, 6, 8, 10, 12], Stored(document, 5));
    }

    [Fact]
    public void WithoutCellsBetweenTheEndsThereIsNothingToFill() {
        var (document, table) = Table(2, 2, 1, 2, 3, 4);
        Assert.Empty(TableEdit.InterpolationTargets(document.Image, table, Block(0, 0, 1, 1), Interpolation.AlongRows));
        Assert.Empty(TableEdit.InterpolationTargets(document.Image, table, Block(0, 0, 1, 1), Interpolation.Both));
        Assert.Empty(TableEdit.InterpolationTargets(document.Image, table, [new CellRef(0, 0)], Interpolation.Both));
        // A single column has no rows to fill along.
        Assert.Empty(TableEdit.InterpolationTargets(document.Image, table, Block(0, 0, 1, 0), Interpolation.AlongRows));
    }

    [Fact]
    public void TheGridFillsTheSelectionAsOneStepAndSaysWhatItDid() => OnUiThread(() => {
        var said = new List<string>();
        var (document, table) = Table(1, 6, 20, 0, 0, 0, 0, 30);
        using var grid = new TableGrid(document, table);
        grid.Announced += said.Add;
        _ = grid.Handle;
        grid.ClearSelection();
        for (var col = 0; col < 6; col++) grid[col, 0].Selected = true;

        grid.Interpolate(Interpolation.AlongColumns);
        Assert.Equal("Nothing to fill: select at least three cells one above the other in a column, the two ends and the cells between them.", said[^1]);

        grid.Interpolate(Interpolation.AlongRows);
        Assert.Equal(("Interpolate Fuel Map along the rows", "Filled 4 cells along the rows."), (document.UndoLabel, said[^1]));
        Assert.Equal([20, 22, 24, 26, 28, 30], Stored(document, 6));

        grid.Interpolate(Interpolation.Both);
        Assert.Equal("Nothing was changed: the cells between the ends already lie on the line, as nearly as they can hold it.", said[^1]);

        document.Undo();
        Assert.Equal([20, 0, 0, 0, 0, 30], Stored(document, 6));
    });

    [Fact]
    public void TheGraphHasTheMenuOfTheCells() => OnUiThread(() => {
        var said = new List<string>();
        var (document, table) = Table(1, 6, 20, 0, 0, 0, 0, 30);
        using var grid = new TableGrid(document, table);
        grid.Announced += said.Add;
        _ = grid.Handle;
        using var graph = new TableGraph(grid);
        Assert.Same(grid.ContextMenuStrip, graph.ContextMenuStrip);

        grid.ClearSelection();
        for (var col = 0; col < 6; col++) grid[col, 0].Selected = true;
        var menu = graph.ContextMenuStrip!;
        typeof(ToolStripDropDown).GetMethod("OnOpening", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(menu, [new CancelEventArgs()]);
        menu.Items.OfType<ToolStripMenuItem>().Single(i => i.ShortcutKeyDisplayString == "Ctrl+I").PerformClick();
        Assert.Equal("Filled 4 cells from the corners.", said[^1]);
        Assert.Equal([20, 22, 24, 26, 28, 30], Stored(document, 6));
    });

    [Fact]
    public void TheEditMenuInterpolatesTheTableOnThePage() => OnUiThread(() => EditingTests.WithMiniFile((_, path) => {
        using var form = new MainForm([DefinitionPackTests.Mini()], [], new AppSettings());
        var menu = form.MainMenuStrip!.Items.Cast<ToolStripMenuItem>().SelectMany(t => t.DropDownItems.OfType<ToolStripMenuItem>()).ToList();
        var both = menu.Single(i => i.ShortcutKeys == (Keys.Control | Keys.I));
        var (rows, columns) = (menu.Single(i => i.Text == "Interpolate &along the rows"), menu.Single(i => i.Text == "Interpolate along the colu&mns"));
        Assert.False(both.Enabled || rows.Enabled || columns.Enabled);

        form.OpenRom(path);
        Assert.True(form.SelectParam("Fuel Map"));
        Assert.True(both.Enabled && rows.Enabled && columns.Enabled);

        // The mini fuel map shows 1 4 12 / 4 10 24; its columns hold steps of 1, 2 and 4.
        var grid = form.Page.Grid!;
        grid.ClearSelection();
        for (var col = 0; col < 3; col++) grid[col, 1].Selected = true;
        rows.PerformClick();
        // Halfway between 4 and 24 is 14, which the middle column stores as 7.
        Assert.Equal(7, form.Session!.Image[0x104]);
        Assert.Contains("Filled 1 cell along the rows.", form.Page.Controls.OfType<Label>().Select(l => l.Text));
    }));
}
