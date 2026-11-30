using System.Windows.Forms;
using HRE.App;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>A fuel table shown as stored value, as injector time and as duty cycle.</summary>
public class FuelViewTests {
    private const int RomSize = 0x8000;

    /// <summary>
    /// A fuel table of two rows (1200 and 6000 rpm) by two columns, shown as a quarter of cell x
    /// multiplier, with multipliers 2 and 4; and a dead-time curve of 0.8 ms at 12 V and 0.4 ms at
    /// 16 V, 0.6 ms at the 14 V the views read it at.
    /// </summary>
    private const string Pack = """
        [[param]]
        category = 'Fuel'
        name = 'Fuel'
        address = 0x100
        kind = 'table'
        rows = 2
        cols = 2
        scale = 0.25
        row_axis = { label = 'RPM', values = [1200, 6000] }
        col_axis = { label = 'MAP', values = [50, 100] }
        multiplier = { kind = 'linear' }
        injector_time = { ms_per_unit = 0.004, dead_time = 'Dead Time' }

        [[param]]
        category = 'Fuel'
        name = 'Dead Time'
        address = 0x200
        kind = 'curve'
        count = 2
        x = { label = 'Battery V', scale = 0.1 }
        cell = 'u16le'
        scale = 0.004
        unit = 'ms'
        """;

    private static RomImage Rom() {
        var bytes = new byte[RomSize];
        // Cells 10, 20 / 30, 40, then the multipliers 2 and 4.
        new byte[] { 10, 20, 30, 40, 2, 4 }.CopyTo(bytes, 0x100);
        // 16 V: 100 counts; 12 V: 200 counts. The stored breakpoint falls, as in the factory firmware.
        new byte[] { 160, 100, 0, 120, 200, 0 }.CopyTo(bytes, 0x200);
        return new RomImage(bytes);
    }

    private static (RomDocument Document, ParamDef Fuel) Fuel() {
        var image = Rom();
        var (defs, problems) = ParamDefinitions.Resolve(ParamDefinitions.Parse(Pack).Params, null, RomSize, image);
        Assert.Empty(problems);
        return (new RomDocument(image), defs[0]);
    }

    private static float Shown(RomDocument document, ParamDef def, int row, int col) => ParamAccess.CellDisplay(document.Image, def, row, col);

    [Fact]
    public void TheFuelTableKnowsItsDeadTimeCurve() {
        var (document, fuel) = Fuel();
        Assert.Equal("Dead Time", fuel.InjectorTime!.DeadTime.Name);
        Assert.Equal(0.004f, fuel.InjectorTime.MsPerUnit);
        Assert.Equal(0.6f, FuelViews.DeadTimeMs(document.Image, fuel.InjectorTime.DeadTime), 4);
    }

    [Fact]
    public void InjectorTimeIsCellTimesMultiplierInMillisecondsPlusTheDeadTime() {
        var (document, fuel) = Fuel();
        var time = FuelViews.Shown(document.Image, fuel, FuelView.Time);
        Assert.Equal("ms", time.Unit);
        // 10 x 2 = 20 units of 4 microseconds, and 0.6 ms of dead time.
        Assert.Equal(0.68f, Shown(document, time, 0, 0), 4);
        Assert.Equal(1.24f, Shown(document, time, 1, 1), 4);
        // The stored view is the table as the description has it.
        Assert.Same(fuel, FuelViews.Shown(document.Image, fuel, FuelView.Stored));
    }

    [Fact]
    public void DutyCycleIsInjectorTimeOverTheEngineCycleOfTheRow() {
        var (document, fuel) = Fuel();
        var duty = FuelViews.Shown(document.Image, fuel, FuelView.Duty);
        Assert.Equal("%", duty.Unit);
        // At 1200 rpm a cycle of two turns lasts 100 ms; at 6000 rpm, 20 ms.
        Assert.Equal(0.68f, Shown(document, duty, 0, 0), 4);
        Assert.Equal(6.2f, Shown(document, duty, 1, 1), 4);
        Assert.Equal("6.2", TableEdit.CellText(document.Image, duty, 1, 1));
    }

    [Fact]
    public void ATimeOrADutyTypedInIsStoredAsTheCellThatGivesIt() {
        var (document, fuel) = Fuel();
        // 2.2 ms less 0.6 ms of dead time is 400 units; over the multiplier of 4, a cell of 100.
        document.Apply("time", TableEdit.Set(document.Image, FuelViews.Shown(document.Image, fuel, FuelView.Time), [new CellRef(1, 1)], 2.2f));
        Assert.Equal(100, ParamAccess.Cell(document.Image, fuel, 1, 1));
        // 11 percent at 6000 rpm is 2.2 ms again, 400 units, a cell of 200 at a multiplier of 2. At
        // 1200 rpm it is 11 ms, more than the cell holds: it stops at 255.
        var duty = FuelViews.Shown(document.Image, fuel, FuelView.Duty);
        document.Apply("duty", TableEdit.Set(document.Image, duty, [new CellRef(1, 0), new CellRef(0, 0)], 11f));
        Assert.Equal(200, ParamAccess.Cell(document.Image, fuel, 1, 0));
        Assert.Equal(255, ParamAccess.Cell(document.Image, fuel, 0, 0));
        Assert.False(TableEdit.Fits(document.Image, duty, new CellRef(0, 0), 11f));
        Assert.Equal((0.6f, 2.64f), Rounded(TableEdit.Range(document.Image, FuelViews.Shown(document.Image, fuel, FuelView.Duty), new CellRef(0, 0))));
    }

    private static (float, float) Rounded((float Min, float Max) range) => (MathF.Round(range.Min, 3), MathF.Round(range.Max, 3));

    [Fact]
    public void ATableWithoutInjectorTimeHasOnlyTheStoredView() {
        var (document, fuel) = Fuel();
        var plain = fuel with { InjectorTime = null };
        Assert.Same(plain, FuelViews.Shown(document.Image, plain, FuelView.Duty));
    }

    [Fact]
    public void InjectorTimeNeedsATableAndADeadTimeCurve() {
        // Without its curve the table is still shown, only not as injector time; the curve's absence is reported where it is left out.
        var missing = Pack.Replace("dead_time = 'Dead Time'", "dead_time = 'Nothing'");
        var (defs, problems) = ParamDefinitions.Resolve(ParamDefinitions.Parse(missing).Params, null, RomSize, Rom());
        Assert.Empty(problems);
        Assert.Null(defs[0].InjectorTime);
        Assert.Throws<HreFormatException>(() => ParamDefinitions.Parse(Pack.Replace("ms_per_unit = 0.004", "ms_per_unit = 0")));
        Assert.Throws<HreFormatException>(() => ParamDefinitions.Parse(Pack.Replace("ms_per_unit = 0.004,", "ms_per_unit = 0.004, battery = 14,")));
        Assert.Throws<HreFormatException>(() => ParamDefinitions.Parse(Pack.Replace("injector_time = {", "injector_time = 1 #")));
    }

    [Fact]
    public void TheGridShowsTheChosenViewAndMarksDutyOverTheLimit() => AppShellTests.OnUiThread(() => {
        var (document, fuel) = Fuel();
        document.Apply("rich", TableEdit.Set(document.Image, fuel, [new CellRef(1, 1)], 255f));
        using var grid = new TableGrid(document, fuel);
        Assert.True(grid.HasFuelViews);
        var changed = 0;
        grid.ViewChanged += () => changed++;
        grid.View = FuelView.Duty;
        Assert.Equal((1, "%"), (changed, grid.Def.Unit));
        Assert.Same(fuel, grid.Param);
        // 255 x 4 x 0.004 + 0.6 = 4.68 ms; at 6000 rpm 23.4 percent: under the limit.
        Assert.False(grid.OverDutyLimit(1, 1));
        grid.View = FuelView.Time;
        Assert.Equal("4.68", TableEdit.CellText(document.Image, grid.Def, 1, 1));
        grid.View = FuelView.Stored;
        Assert.Same(fuel, grid.Def);
    });

    [Fact]
    public void ADutyCycleOverTheLimitIsMarkedAndSaid() => AppShellTests.OnUiThread(() => {
        var (document, fuel) = Fuel();
        // A dead time of 20 ms at 14 V: every cell at 6000 rpm is over 100 percent.
        var bytes = document.Image.Bytes.ToArray();
        new byte[] { 160, 0x88, 0x13, 120, 0x88, 0x13 }.CopyTo(bytes, 0x200);
        var heavy = new RomDocument(new RomImage(bytes));
        using var grid = new TableGrid(heavy, fuel) { View = FuelView.Duty };
        Assert.True(grid.OverDutyLimit(1, 0));
        Assert.Contains("Over 85 percent", grid.CellNote(1, 0));
        // At 1200 rpm the same 20 ms is 20 percent.
        Assert.False(grid.OverDutyLimit(0, 0));
        Assert.True(FuelViews.OverLimit(85.1f));
        Assert.False(FuelViews.OverLimit(85f));
    });

    [Fact]
    public void TheFuelPageOffersTheThreeViewsAndRemembersTheChoice() => AppShellTests.OnUiThread(() => {
        var (document, fuel) = Fuel();
        using var view = new PageView { Size = new System.Drawing.Size(900, 700), Page = Details.Param(document, fuel) };
        var group = view.Controls.OfType<Panel>().Single(p => p.AccessibleName == "Show the fuel as");
        var choices = group.Controls.OfType<ThemedRadioButton>().ToArray();
        Assert.Equal(["Stored value", "Injector time (ms)", "Duty cycle (%)"], choices.Select(c => c.Text));
        Assert.True(choices[0].Checked);
        var said = new List<string>();
        view.Announced += said.Add;
        choices[2].Checked = true;
        Assert.Equal(FuelView.Duty, view.Grid!.View);
        Assert.Equal(FuelView.Duty, view.FuelView);
        Assert.Equal("Fuel shown as duty cycle", said.Single());
        // The choice comes before the cells when moving with Tab.
        Assert.True(view.Controls.GetChildIndex(group) < view.Controls.GetChildIndex(view.Grid));
        // The page of the dead-time curve has no such choice.
        view.Page = Details.Param(document, fuel.InjectorTime!.DeadTime);
        Assert.DoesNotContain(view.Controls.OfType<Panel>(), p => p.AccessibleName == "Show the fuel as");
        // Another fuel table opens in the view chosen last.
        view.Page = Details.Param(document, fuel with { Name = "Fuel 2" });
        Assert.Equal(FuelView.Duty, view.Grid!.View);
    });
}
