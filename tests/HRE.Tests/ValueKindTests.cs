using HRE.App;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>Single bytes, values whose conversion is not linear, and switches.</summary>
public class ValueKindTests {
    private const int RomSize = 0x8000;

    private static RomImage Rom(params (int Address, byte Value)[] bytes) => new RomImage(new byte[RomSize]).With(bytes);

    private static (IReadOnlyList<ParamDef> Defs, IReadOnlyList<string> Problems) Resolve(string entries, RomImage? image = null) =>
        ParamDefinitions.Resolve(ParamDefinitions.Parse(entries).Params, null, RomSize, image ?? Rom());

    private static string Param(string name, string rest) => $"[[param]]\ncategory = 'a'\nname = '{name}'\n{rest}\n";

    [Fact]
    public void AByteIsReadAndWrittenAsOneByte() {
        var (defs, problems) = Resolve(Param("Speed", "address = 0x1831\nkind = 'byte'\nunit = 'km/h'\nmin = 10\nmax = 250") + Param("Any", "address = 0x10\nkind = 'byte'"));
        Assert.Empty(problems);
        var (speed, any) = (defs[0], defs[1]);
        Assert.Equal((new ParamKind.ByteValue(10, 250), 1, CellFormat.U8), (speed.Kind, speed.Length, speed.Cell));
        Assert.Equal(new ParamKind.ByteValue(0, 255), any.Kind);
        Assert.Equal([new ByteRange(0x1831, 0x1832)], speed.Spans());

        var rom = Rom((0x1831, 185), (0x1832, 0x77));
        Assert.Equal((185, 185f, "185"), (ParamAccess.Value(rom, speed), ValueEdit.Value(rom, speed), ValueEdit.Text(rom, speed)));
        Assert.Equal((10f, 250f), ValueEdit.Range(speed));
        var set = rom.With(ValueEdit.Set(speed, 300));
        // Only its own byte is written.
        Assert.Equal((250, 0x77), (set[0x1831], set[0x1832]));
        Assert.Equal(186, rom.With(ValueEdit.Move(rom, speed, 1))[0x1831]);
    }

    [Fact]
    public void ImpossibleBytesAndSwitchesAreReported() {
        var (defs, problems) = Resolve(
            Param("Wide", "address = 0x10\nkind = 'byte'\ncell = 'u16le'")
            + Param("Big", "address = 0x10\nkind = 'byte'\nmax = 300")
            + Param("Upside", "address = 0x10\nkind = 'byte'\nmin = 9\nmax = 3")
            + Param("Flat", "address = 0x10\nkind = 'byte'\nscale = 0")
            + Param("Zero period", "address = 0x10\nkind = 'word'\nconversion = 'reciprocal'\nscale = 1875000")
            + Param("Odd switch", "address = 0x10\nkind = 'switch'\nconversion = 'log'")
            + Param("Past the end", "address = 0x8000\nkind = 'switch'"));
        Assert.Empty(defs);
        Assert.Equal([
            "Wide: a byte is u8",
            "Big: max 300 does not fit a byte",
            "Upside: min 9 is above max 3",
            "Flat: scale must not be 0",
            "Zero period: a reciprocal value needs a min of 1 or more",
            "Odd switch: a switch has no conversion and no decimals",
            "Past the end: data is outside the 0x8000-byte ROM",
        ], problems);
        Assert.Throws<HreFormatException>(() => ParamDefinitions.Parse(Param("x", "address = 1\nkind = 'byte'\nconversion = 'cubic'")));
        Assert.Throws<HreFormatException>(() => ParamDefinitions.Parse(Param("x", "address = 1\nkind = 'switch'\nmask = 0")));
    }

    [Fact]
    public void ASpeedStoredAsAPeriodIsShownAndSetInRpm() {
        // The rev limit of the factory firmware: a crank period, low byte first; rpm = 1875000 / period.
        var (defs, problems) = Resolve(Param("Rev Limit", "address = 0x649B\nkind = 'word'\ncell = 'u16le'\nconversion = 'reciprocal'\nscale = 1875000\nunit = 'rpm'\nmin = 150\nmax = 3750"));
        Assert.Empty(problems);
        var limit = defs[0];
        var rom = Rom((0x649B, 253), (0x649C, 0));
        Assert.Equal("7411", ValueEdit.Text(rom, limit));
        Assert.Equal((500f, 12500f), ValueEdit.Range(limit));
        // The nearest period: 1875000 / 8000 = 234.4.
        Assert.Equal(234, ValueEdit.Stored(limit, 8000));
        Assert.Equal("8013", ValueEdit.Text(rom.With(ValueEdit.Set(limit, 8000)), limit));
        // Raising what is shown lowers what is stored.
        var raised = rom.With(ValueEdit.Move(rom, limit, 1));
        Assert.Equal((252, "7440"), (ParamAccess.Value(raised, limit), ValueEdit.Text(raised, limit)));
        // The step is the one around the value as it stands, and grows with the speed.
        Assert.Equal(29.2f, ValueEdit.Step(limit, 253), 1);
        Assert.True(ValueEdit.Step(limit, 160) > ValueEdit.Step(limit, 253));
        // Outside what the limits allow is not taken as fitting, and ends up on the limit.
        Assert.False(ValueEdit.Fits(limit, 20000));
        Assert.True(ValueEdit.Fits(limit, 12500));
        Assert.Equal(150, ValueEdit.Stored(limit, 20000));
        Assert.Equal(3750, ValueEdit.Stored(limit, 1));
    }

    [Fact]
    public void TheDoublingScaleAndTheSensorCurveConvertBothWays() {
        var (defs, problems) = Resolve(
            Param("VTEC On", "address = 0x6543\nkind = 'byte'\nconversion = 'log'\nscale = 500\nunit = 'rpm'")
            + Param("Coolant", "address = 0x20\nkind = 'byte'\nconversion = 'temperature'\nunit = '°C'\nmin = 5\nmax = 250"));
        Assert.Empty(problems);
        var (vtec, coolant) = (defs[0], defs[1]);
        // 64 steps per doubling from 500 rpm: 221 is 4000 x (1 + 29 / 64).
        Assert.Equal(5812.5f, vtec.Display(221), 1);
        Assert.Equal((500f, 4000f, 6000f), (vtec.Display(0), vtec.Display(192), vtec.Display(224)));
        Assert.Equal(221, ValueEdit.Stored(vtec, 5800));
        Assert.Equal(224, ValueEdit.Stored(vtec, 6010));

        // A higher reading is a colder sensor, all the way.
        for (var raw = 6; raw <= 250; raw++) Assert.True(coolant.Display(raw) < coolant.Display(raw - 1), $"reading {raw}");
        Assert.InRange(coolant.Display(250), -25f, -22f);
        Assert.InRange(coolant.Display(5), 128f, 132f);
        for (var raw = 5; raw <= 250; raw++) Assert.Equal(raw, ValueEdit.Stored(coolant, coolant.Display(raw)));
        // Raising the temperature lowers what is stored.
        var rom = Rom((0x20, 100));
        Assert.Equal(99, ParamAccess.Value(rom.With(ValueEdit.Move(rom, coolant, 1)), coolant));
    }

    [Fact]
    public void ASwitchTurnsOnlyItsOwnBits() {
        var (defs, problems) = Resolve(Param("VTEC Enabled", "address = 0x60E6\nkind = 'switch'") + Param("Bit Two", "address = 0x60F0\nkind = 'switch'\nmask = 0x04"));
        Assert.Empty(problems);
        var (whole, bit) = (defs[0], defs[1]);
        Assert.Equal((new ParamKind.Switch(0xFF), 1), (whole.Kind, whole.Length));
        Assert.Equal(new ParamKind.Switch(0x04), bit.Kind);

        var rom = Rom((0x60E6, 0xFF), (0x60F0, 0xA1));
        Assert.True(ParamAccess.IsOn(rom, whole));
        Assert.False(ParamAccess.IsOn(rom, bit));
        var changed = rom.With(ParamAccess.SwitchWrites(rom, whole, false)).With(ParamAccess.SwitchWrites(rom, bit, true));
        Assert.Equal((0x00, 0xA5), (changed[0x60E6], changed[0x60F0]));
        Assert.Equal(0xA1, changed.With(ParamAccess.SwitchWrites(changed, bit, false))[0x60F0]);
        // A byte that is neither 0 nor FF counts as on.
        Assert.True(ParamAccess.IsOn(Rom((0x60E6, 0x01)), whole));
    }

    [Fact]
    public void TheirPagesSayWhatTheyAre() {
        var (defs, _) = Resolve(
            Param("VTEC Enabled", "address = 0x60E6\nkind = 'switch'\ndoc = 'Ticked: the engine computer uses VTEC.'")
            + Param("Rev Limit", "address = 0x649B\nkind = 'word'\ncell = 'u16le'\nconversion = 'reciprocal'\nscale = 1875000\nunit = 'rpm'\nmin = 150\nmax = 3750")
            + Param("Speed", "address = 0x1831\nkind = 'byte'\nunit = 'km/h'"));
        var document = new RomDocument(Rom((0x60E6, 0xFF), (0x649B, 253), (0x1831, 185)));

        var flag = Details.Param(document, defs[0]);
        Assert.Equal(new PageBlock.Switch(document, defs[0]), flag.Blocks[0]);
        Assert.Equal("255: on when the byte is not 0", Row(flag, "Stored"));
        Assert.Equal("Switch, on or off", Details.KindText(defs[0]));

        var limit = Details.Param(document, defs[1]);
        Assert.IsType<PageBlock.Setting>(limit.Blocks[0]);
        Assert.Equal("500 to 12500 rpm", Row(limit, "Range"));
        Assert.Equal("29 rpm", Row(limit, "Step here"));
        Assert.Equal("1875000 / stored", Row(limit, "Shown as"));
        Assert.Equal("253, 16-bit, low byte first", Row(limit, "Stored"));

        Assert.Equal("185, one byte", Row(Details.Param(document, defs[2]), "Stored"));
        Assert.Equal("3 settings", Details.Count(defs));
    }

    [Fact]
    public void ASwitchIsACheckBoxThatCanBeUndone() => AppShellTests.OnUiThread(() => {
        var (defs, _) = Resolve(Param("VTEC Enabled", "address = 0x60E6\nkind = 'switch'"));
        var document = new RomDocument(Rom((0x60E6, 0xFF)));
        using var box = new SwitchBox(document, defs[0]);
        var said = new List<string>();
        box.Announced += said.Add;
        Assert.Equal((true, "VTEC Enabled", "VTEC Enabled"), (box.Checked, box.Text, box.AccessibleName));

        box.Checked = false;
        Assert.Equal((0, "Turn VTEC Enabled off", "VTEC Enabled: off"), (document.Image[0x60E6], document.UndoLabel, said[^1]));
        // Undoing, which changes the document behind the box, shows at once and is not taken for a click.
        document.Undo();
        Assert.Equal((true, 0xFF, 1), (box.Checked, document.Image[0x60E6], said.Count));

        // The page keeps the box while the switch changes.
        using var view = new PageView { Page = Details.Param(document, defs[0]) };
        var shown = Assert.IsType<SwitchBox>(view.Switch);
        shown.Turn(false);
        view.Revise(Details.Param(document, defs[0]));
        Assert.Same(shown, view.Switch);
        Assert.False(shown.Checked);
    });

    private static string Row(DetailPage page, string label) =>
        page.Blocks.OfType<PageBlock.Section>().SelectMany(s => s.Rows).First(r => r.Label == label).Value;
}
