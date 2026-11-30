using System.Windows.Forms;
using HRE.App;
using HRE.Core;

namespace HRE.Tests;

/// <summary>
/// Smoothing (issue 78): cells that stand out pulled halfway towards their neighbours, in the
/// selection or the whole table, all around or along the rows only, with a threshold under which
/// a cell is left alone; one step to undo; the choices remembered in the settings.
/// </summary>
public class SmoothTests {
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

    private static void Smooth(RomDocument document, ParamDef table, CellRef[] cells, SmoothWay way, float threshold = 0f) =>
        document.Apply("smooth", TableEdit.Smooth(document.Image, table, TableEdit.SmoothTargets(document.Image, table, cells, way, threshold)));

    [Fact]
    public void ASpikeIsPulledHalfwayToItsNeighbours() {
        // The example of the help: one cell 12 percent above the cells around it.
        var (document, table) = Table(3, 3, 50, 50, 50, 50, 62, 50, 50, 50, 50);
        Smooth(document, table, [new CellRef(1, 1)], SmoothWay.Around);
        Assert.Equal([50, 50, 50, 50, 56, 50, 50, 50, 50], Stored(document, 9));
    }

    [Fact]
    public void StraightLinesAndFlatSlopesStayAsTheyAre() {
        var (document, table) = Table(3, 4, 10, 20, 30, 40, 20, 30, 40, 50, 30, 40, 50, 60);
        var plan = TableEdit.SmoothTargets(document.Image, table, Block(0, 0, 2, 3), SmoothWay.Around, 0f);
        Assert.Empty(plan.Targets);
        Assert.Equal(4, plan.NoNeighbours);
    }

    [Fact]
    public void AllCellsAreWorkedOutFromTheTableAsItWas() {
        // Along the row: 10 10 30 10 10. The ends have one neighbour each and keep their values.
        var (document, table) = Table(1, 5, 10, 10, 30, 10, 10);
        var plan = TableEdit.SmoothTargets(document.Image, table, Block(0, 0, 0, 4), SmoothWay.AlongRows, 0f);
        Assert.Equal(2, plan.NoNeighbours);
        Smooth(document, table, Block(0, 0, 0, 4), SmoothWay.AlongRows);
        Assert.Equal([10, 15, 20, 15, 10], Stored(document, 5));
    }

    [Fact]
    public void AlongTheRowsTheRowsAboveAndBelowDoNotCount() {
        var (document, table) = Table(3, 3, 90, 90, 90, 10, 10, 10, 90, 90, 90);
        Assert.Empty(TableEdit.SmoothTargets(document.Image, table, [new CellRef(1, 1)], SmoothWay.AlongRows, 0f).Targets);
        Smooth(document, table, [new CellRef(1, 1)], SmoothWay.Around);
        // Above and below say 90, across the corners 90, beside it 10: 70 in all, halfway is 40.
        Assert.Equal(40, Stored(document, 9)[4]);
    }

    [Fact]
    public void AFuelCellWithinTheThresholdPercentIsLeftAlone() {
        // 52 among 50s is 4 percent above its neighbours.
        var (document, table) = Table(3, 3, 50, 50, 50, 50, 52, 50, 50, 50, 50);
        var plan = TableEdit.SmoothTargets(document.Image, table, [new CellRef(1, 1)], SmoothWay.Around, 5f);
        Assert.Equal((0, 1), (plan.Targets.Count, plan.Within));
        Smooth(document, table, [new CellRef(1, 1)], SmoothWay.Around, 3f);
        Assert.Equal(51, Stored(document, 9)[4]);
    }

    [Fact]
    public void AnIgnitionThresholdIsInDegrees() {
        // Half degrees: 20 20 22 20 20 along the row. The middle is 2 degrees above its neighbours.
        var (document, table) = Table(1, 5, 40, 40, 44, 40, 40);
        var ignition = table with { Scale = 0.5f, Unit = "° BTDC" };
        Assert.Empty(TableEdit.SmoothTargets(document.Image, ignition, [new CellRef(0, 2)], SmoothWay.AlongRows, 2.5f).Targets);
        Assert.Equal(21f, TableEdit.SmoothTargets(document.Image, ignition, [new CellRef(0, 2)], SmoothWay.AlongRows, 1.5f).Targets[new CellRef(0, 2)]);
    }

    [Fact]
    public void TheGridSmoothsAsOneStepAndSaysWhatItDid() => OnUiThread(() => {
        var said = new List<string>();
        var (document, table) = Table(3, 3, 50, 50, 50, 50, 62, 50, 50, 50, 50);
        using var grid = new TableGrid(document, table);
        grid.Announced += said.Add;
        _ = grid.Handle;
        grid.ClearSelection();
        grid[1, 1].Selected = true;

        grid.Smooth(SmoothWay.Around, 0f, wholeTable: false);
        Assert.Equal(("Smooth Fuel Map", "Smoothed 1 cell."), (document.UndoLabel, said[^1]));
        Assert.Equal(56, Stored(document, 9)[4]);

        // 56 among 50s is 12 percent off. The cells on the edges see only the cells beside them, which agree with them.
        grid.Smooth(SmoothWay.Around, 20f, wholeTable: true);
        Assert.Equal("Nothing was changed. 1 cell was less than 20 percent from its neighbours and was left alone. The corners of the table have no cells on both sides and keep their values.", said[^1]);

        document.Undo();
        Assert.Equal(62, Stored(document, 9)[4]);
    });

    [Fact]
    public void TheWindowSmoothsTheWholeTableAndRemembersTheChoices() => OnUiThread(() => {
        var said = new List<string>();
        var (document, table) = Table(1, 5, 10, 10, 30, 10, 10);
        var choice = new SmoothingChoice();
        using var grid = new TableGrid(document, table) { Smoothing = choice };
        grid.Announced += said.Add;
        _ = grid.Handle;
        grid.ClearSelection();
        grid[0, 0].Selected = true;

        SmoothForm? shown = null;
        grid.AskSmoothDialog = dialog => {
            shown = dialog;
            Assert.Equal(SmoothWay.Around, dialog.Way);
            Assert.False(dialog.WholeTable);
            Assert.Equal("percent from their neighbours", dialog.Controls.Find("unit", true).Single().Text);
            Assert.Equal("The whole table (5 cells)", dialog.Controls.Find("tableScope", true).Single().Text.Replace("&", ""));
            dialog.Type("-1");
            dialog.Confirm();
            Assert.Equal(DialogResult.None, dialog.DialogResult);
            Assert.StartsWith("The threshold cannot be less than 0.", dialog.Controls.Find("problem", true).Single().Text);
            dialog.Type("1");
            dialog.ChooseWholeTable(true);
            dialog.Choose(SmoothWay.AlongRows);
            dialog.Confirm();
            return dialog.DialogResult;
        };
        grid.AskSmooth();
        Assert.NotNull(shown);
        Assert.Equal([10, 15, 20, 15, 10], Stored(document, 5));
        Assert.Equal("Smoothed 3 cells along the rows. The first and the last column have no cells on both sides and keep their values.", said[^1]);
        Assert.Equal("Smooth Fuel Map along the rows", document.UndoLabel);
        Assert.True(choice.AlongRows);
        Assert.Equal(1f, choice.ThresholdIn("percent"));

        // The next time it opens on what was chosen, but on the selected cells again.
        grid.AskSmoothDialog = dialog => {
            Assert.Equal(SmoothWay.AlongRows, dialog.Way);
            Assert.Equal(1f, dialog.Threshold);
            Assert.False(dialog.WholeTable);
            return DialogResult.Cancel;
        };
        var before = document.Image;
        grid.AskSmooth();
        Assert.Same(before, document.Image);
    });

    [Fact]
    public void TheChoicesAreKeptInTheSettingsFile() {
        var path = Path.Combine(Path.GetTempPath(), $"hre-smooth-{Guid.NewGuid():N}.json");
        try {
            var settings = new AppSettings();
            settings.Smoothing.AlongRows = true;
            settings.Smoothing.Thresholds["percent"] = 3f;
            settings.Smoothing.Thresholds["degrees"] = 0.5f;
            Assert.True(SettingsFile.Save(path, settings));
            var read = SettingsFile.Load(path);
            Assert.True(read.Smoothing.AlongRows);
            Assert.Equal((3f, 0.5f, 0f), (read.Smoothing.ThresholdIn("percent"), read.Smoothing.ThresholdIn("degrees"), read.Smoothing.ThresholdIn("lambda")));

            // A threshold below zero is not one: it is dropped, as a damaged file would be.
            File.WriteAllText(path, """{ "Smoothing": { "Thresholds": { "percent": -2 } } }""");
            Assert.Equal(0f, SettingsFile.Load(path).Smoothing.ThresholdIn("percent"));
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public void TheEditMenuAndTheCellsHaveSmooth() => OnUiThread(() => EditingTests.WithMiniFile((_, path) => {
        var settings = new AppSettings();
        settings.Smoothing.Thresholds["percent"] = 7f;
        using var form = new MainForm([DefinitionPackTests.Mini()], [], settings);
        var menu = form.MainMenuStrip!.Items.Cast<ToolStripMenuItem>().SelectMany(t => t.DropDownItems.OfType<ToolStripMenuItem>()).ToList();
        var smooth = menu.Single(i => i.ShortcutKeys == (Keys.Control | Keys.M));
        Assert.False(smooth.Enabled);

        form.OpenRom(path);
        Assert.True(form.SelectParam("Fuel Map"));
        Assert.True(smooth.Enabled);
        var grid = form.Page.Grid!;
        grid.ClearSelection();
        grid[0, 0].Selected = true;
        Assert.Contains(grid.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>(), i => i.ShortcutKeyDisplayString == "Ctrl+M");

        // The window opens on the threshold of the settings.
        float? opened = null;
        grid.AskSmoothDialog = dialog => {
            opened = dialog.Threshold;
            return DialogResult.Cancel;
        };
        smooth.PerformClick();
        Assert.Equal(7f, opened);
    }));
}
