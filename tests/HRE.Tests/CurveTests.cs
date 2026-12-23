using HRE.App;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>Curves: lists of a breakpoint followed by its value, read as a table of one row.</summary>
public class CurveTests {
    private const int RomSize = 0x8000;

    /// <summary>The VTEC load threshold of the factory firmware: engine speed on the doubling scale, then a MAP code.</summary>
    private static readonly byte[] VtecLoad = [0xFF, 0x3F, 0xF8, 0x3F, 0xF0, 0x3F, 0xE8, 0x3F, 0xD5, 0x3F, 0xCA, 0xD0, 0x00, 0xD0];

    /// <summary>The idle speed of the factory firmware: a coolant sensor reading, then a crank period, low byte first.</summary>
    private static readonly byte[] IdleSpeed = [0xFF, 0xE2, 0x04, 0xA1, 0x3B, 0x05, 0x87, 0xA2, 0x05, 0x6E, 0x1B, 0x06, 0x34, 0x0B, 0x09, 0x28, 0xD0, 0x0B, 0x00, 0xD0, 0x0B];

    private const string VtecLoadEntry = "address = 0x654A\nkind = 'curve'\ncount = 7\nx = { label = 'RPM', conversion = 'log', scale = 500 }\nscale = 0.36105\nbias = 11.43\nunit = 'kPa'";
    private const string IdleSpeedEntry = "address = 0x68CB\nkind = 'curve'\ncount = 7\nx = { label = 'Coolant °C', conversion = 'temperature' }\ncell = 'u16le'\nconversion = 'reciprocal'\nscale = 1875000\nunit = 'rpm'";

    private static RomImage Rom() {
        var bytes = new byte[RomSize];
        VtecLoad.CopyTo(bytes, 0x654A);
        IdleSpeed.CopyTo(bytes, 0x68CB);
        return new RomImage(bytes);
    }

    private static (IReadOnlyList<ParamDef> Defs, IReadOnlyList<string> Problems) Resolve(string entries) =>
        ParamDefinitions.Resolve(ParamDefinitions.Parse(entries).Params, null, RomSize, Rom());

    private static string Param(string name, string rest) => $"[[param]]\ncategory = 'a'\nname = '{name}'\n{rest}\n";

    private static ParamDef One(string entry) {
        var (defs, problems) = Resolve(Param("Curve", entry));
        Assert.Empty(problems);
        return Assert.Single(defs);
    }

    private static int[] Rounded(IEnumerable<float> values) => [.. values.Select(v => (int)MathF.Round(v))];

    [Fact]
    public void ACurveWhoseBreakpointsRiseWithWhatIsStoredIsShownLastRecordFirst() {
        var rom = Rom();
        var curve = One(VtecLoadEntry);
        Assert.Equal(new ParamKind.Table(1, 7), curve.Kind);
        // The records are stored from the highest speed down; they are shown from the lowest up.
        Assert.Equal([500, 4625, 5312, 6500, 7000, 7500, 7938], Rounded(ParamAccess.AxisValues(rom, curve.ColAxis, 7)));
        Assert.Equal([0xD0, 0xD0, 0x3F, 0x3F, 0x3F, 0x3F, 0x3F], Enumerable.Range(0, 7).Select(c => ParamAccess.Cell(rom, curve, 0, c)));
        Assert.Equal(86.5f, ParamAccess.CellDisplay(rom, curve, 0, 0), 1);
        Assert.Equal(34.2f, ParamAccess.CellDisplay(rom, curve, 0, 6), 1);
        // It owns its records, breakpoints and values alike, and nothing else.
        Assert.Equal([new ByteRange(0x654B, 0x6558), new ByteRange(0x654A, 0x6557)], curve.Spans());
        Assert.True(ParamAccess.Contains(rom, curve));
        Assert.False(curve.ColAxis.StoredFalls);
    }

    [Fact]
    public void ACurveOverTemperatureIsShownInTheOrderItIsStored() {
        var rom = Rom();
        var idle = One(IdleSpeedEntry);
        // A higher reading is a colder sensor: the first record is the coldest.
        var coolant = ParamAccess.AxisValues(rom, idle.ColAxis, 7);
        Assert.True(coolant.Zip(coolant.Skip(1)).All(pair => pair.First < pair.Second));
        Assert.InRange(coolant[0], -27f, -26f);
        Assert.InRange(coolant[6], 140f, 142f);
        Assert.True(idle.ColAxis.StoredFalls);
        // 1875000 / period: 1500 rpm when coldest, 620 rpm when hottest.
        Assert.Equal([1500, 1400, 1300, 1200, 810, 620, 620], Rounded(Enumerable.Range(0, 7).Select(c => ParamAccess.CellDisplay(rom, idle, 0, c))));
        Assert.Equal(CellFormat.U16LittleEndian, idle.Cell);
        Assert.Equal([new ByteRange(0x68CC, 0x68E0), new ByteRange(0x68CB, 0x68DE)], idle.Spans());
    }

    [Fact]
    public void TheCellsOfACurveAreChangedWhereTheyLie() {
        var rom = Rom();
        var idle = One(IdleSpeedEntry);
        // The warm idle, the sixth point: 620 rpm to 800 rpm is the period 2344, at the sixth record's value.
        var faster = rom.With(TableEdit.Set(rom, idle, [new CellRef(0, 5)], 800f));
        Assert.Equal((0x28, 0x28, 0x09), (faster[0x68DA], faster[0x68DB], faster[0x68DC]));
        Assert.Equal(800, (int)MathF.Round(ParamAccess.CellDisplay(faster, idle, 0, 5)));
        Assert.Equal(rom[0x68DA], faster[0x68DA]);
        // Raising what is shown lowers the period.
        var raised = rom.With(TableEdit.Step(rom, idle, [new CellRef(0, 0)], 1));
        Assert.Equal(1249, ParamAccess.Cell(raised, idle, 0, 0));
        Assert.Equal(0, TableEdit.Decimals(rom, idle));

        var vtec = One(VtecLoadEntry);
        var changed = rom.With(TableEdit.Set(rom, vtec, [new CellRef(0, 0)], 50f));
        // The first cell shown is the value of the last record.
        Assert.Equal((0x00, 107), (changed[0x6556], changed[0x6557]));
        Assert.Equal(3, TableEdit.Decimals(rom, vtec));
    }

    [Fact]
    public void ABreakpointStaysBetweenItsNeighboursWhicheverWayItIsStored() {
        var rom = Rom();
        var vtec = One(VtecLoadEntry);
        // Shown rising, stored rising too: the third point, CA..E8 around D5, may equal a neighbour.
        Assert.Equal(0xE8, ParamAccess.ClampAxisValue(rom, vtec.ColAxis, 7, 2, 0xFF));
        Assert.Equal(0xCA, ParamAccess.ClampAxisValue(rom, vtec.ColAxis, 7, 2, 0x10));
        Assert.Equal([(0x6552, (byte)0xE0)], ParamAccess.AxisWrites(rom, vtec.ColAxis, 7, 2, 0xE0));

        var idle = One(IdleSpeedEntry);
        // Shown rising, stored falling: the second point, A1, lies between FF before it and 87 after it.
        Assert.Equal(0xFF, ParamAccess.ClampAxisValue(rom, idle.ColAxis, 7, 1, 0xFF));
        Assert.Equal(0x87, ParamAccess.ClampAxisValue(rom, idle.ColAxis, 7, 1, 0x00));
        Assert.Equal([(0x68CE, (byte)0x90)], ParamAccess.AxisWrites(rom, idle.ColAxis, 7, 1, 0x90));
    }

    [Fact]
    public void ACurveIsReadBetweenItsPointsAsTheFirmwareReadsIt() {
        var rom = Rom();
        var idle = One(IdleSpeedEntry);
        var coolant = ParamAccess.AxisValues(rom, idle.ColAxis, 7);
        // At a point, the value of the point; beyond the ends, the value of the end.
        Assert.Equal(1300f, TableMath.Lookup(rom, idle, 0f, coolant[2])!.Value, 0);
        Assert.Equal(1500f, TableMath.Lookup(rom, idle, 0f, -60f)!.Value, 0);
        Assert.Equal(620f, TableMath.Lookup(rom, idle, 0f, 200f)!.Value, 0);
        // Half-way between two readings, half-way between their periods.
        var between = idle.ColAxis.Display((0xA1 + 0x87) / 2f);
        Assert.Equal(1875000f / ((0x053B + 0x05A2) / 2f), TableMath.Lookup(rom, idle, 0f, between)!.Value, 0);
    }

    [Fact]
    public void BreakpointsOfTwoBytesAreReadLowByteFirst() {
        var bytes = new byte[RomSize];
        // Two records of a period and a byte, the longer period first as the firmware keeps them: 1000 rpm and 2000 rpm.
        byte[] records = [0x53, 0x07, 20, 0xA9, 0x03, 10];
        records.CopyTo(bytes, 0x100);
        var (defs, problems) = ParamDefinitions.Resolve(ParamDefinitions.Parse(
            Param("Wide", "address = 0x100\nkind = 'curve'\ncount = 2\nx = { label = 'RPM', cell = 'u16le', conversion = 'reciprocal', scale = 1875000 }")).Params, null, RomSize, new RomImage(bytes));
        Assert.Empty(problems);
        var rom = new RomImage(bytes);
        Assert.Equal(AxisEncoding.WordsLittleEndian, defs[0].ColAxis.Encoding);
        // A larger period is a lower speed: the records are shown as they are stored.
        Assert.Equal([1000, 2001], Rounded(ParamAccess.AxisValues(rom, defs[0].ColAxis, 2)));
        Assert.Equal([20, 10], Enumerable.Range(0, 2).Select(c => ParamAccess.Cell(rom, defs[0], 0, c)));
    }

    [Fact]
    public void ImpossibleCurvesAreReported() {
        var (defs, problems) = Resolve(
            Param("No x", "address = 0x10\nkind = 'curve'\ncount = 4")
            + Param("Short", "address = 0x10\nkind = 'curve'\ncount = 1\nx = { label = 'RPM' }")
            + Param("Both", "address = 0x10\nkind = 'curve'\ncount = 4\nx = { label = 'RPM' }\nmultiplier = { kind = 'linear' }")
            + Param("Big end", "address = 0x10\nkind = 'curve'\ncount = 4\nx = { label = 'RPM' }\ncell = 'u16be'")
            + Param("Past the end", "address = 0x7FFC\nkind = 'curve'\ncount = 4\nx = { label = 'RPM' }")
            + Param("Not a curve", "address = 0x10\nkind = 'byte'\ncount = 4"));
        Assert.Empty(defs);
        Assert.Equal([
            "No x: a curve needs `x`, its breakpoints",
            "Short: a curve needs a `count` of 2 or more",
            "Both: a curve has `x`, not row_axis, col_axis or multiplier",
            "Big end: the values of a curve are u8 or u16le",
            "Past the end: data is outside the 0x8000-byte ROM",
            "Not a curve: only a curve has `x` and `count`",
        ], problems);
        Assert.Throws<HreFormatException>(() => ParamDefinitions.Parse(Param("x", "address = 1\nkind = 'curve'\ncount = 2\nx = { label = 'RPM', steps = 3 }")));
        Assert.Throws<HreFormatException>(() => ParamDefinitions.Parse(Param("x", "address = 1\nkind = 'curve'\ncount = 2\nx = { label = 'RPM', scale = 0 }")));
        Assert.Throws<HreFormatException>(() => ParamDefinitions.Parse(Param("x", "address = 1\nkind = 'curve'\ncount = 2\nx = { label = 'RPM', cell = 'u16be' }")));
    }

    /// <summary>The two curves, located by symbols as a program's definitions locate them, with a symbol after each that is not part of it.</summary>
    private static (IReadOnlyList<ParamDef> Defs, SymbolMap Map) BySymbol() {
        static SymbolEntry Label(string name, long value) => new(name, value, SymbolKind.Label, "curves.asm", 1);
        var map = new SymbolMap(RomSize, "curves.asm", [Label("vtec_load", 0x654A), Label("after_vtec", 0x6558), Label("idle_speed", 0x68CB), Label("after_idle", 0x68E0)]);
        var entries = Param("VTEC load", VtecLoadEntry.Replace("address = 0x654A", "symbol = 'vtec_load'", StringComparison.Ordinal))
            + Param("Idle speed", IdleSpeedEntry.Replace("address = 0x68CB", "symbol = 'idle_speed'", StringComparison.Ordinal));
        var (defs, problems) = ParamDefinitions.Resolve(ParamDefinitions.Parse(entries).Params, map, RomSize, Rom());
        Assert.Empty(problems);
        Assert.Equal(2, defs.Count);
        return (defs, map);
    }

    [Fact]
    public void EveryByteOfACurveComesBackFromItsEdits() {
        var rom = Rom();
        var (defs, map) = BySymbol();
        var checkedBytes = 0;
        foreach (var def in defs) {
            // The spans of its values and of its breakpoints overlap: each byte of the records once.
            var bytes = def.Spans().SelectMany(s => Enumerable.Range(s.Start, s.End - s.Start)).Distinct().Order().ToList();
            var first = (int)map.Get(def.Symbol!)!.Value;
            Assert.Equal(first, bytes[0]);
            foreach (var at in bytes) {
                // A breakpoint or a value changed, as a cell or a step of the row of steps changes it.
                var edited = rom.With([(at, (byte)(rom[at] ^ 0xA5))]);
                foreach (var overlay in (Overlay[])[OverlayOps.TrackChange(Overlay.Empty, rom, edited, rom, defs, map, RomSize - 1), OverlayOps.Track(Overlay.Empty, rom, edited, defs, map, RomSize - 1)]) {
                    var edit = Assert.Single(overlay.Edits);
                    Assert.Equal(new OverlayEdit(def.Symbol!, (uint)(at - first), edited[at]), edit);
                    Assert.Equal(edited.Bytes, OverlayOps.Apply(overlay, rom, map).Bytes);
                }
                checkedBytes++;
            }
        }
        // Seven records of a byte and a byte, and seven of a byte and two.
        Assert.Equal(7 * 2 + 7 * 3, checkedBytes);
    }

    [Fact]
    public void ChangesOfACurveBecomeEditsOfItsSymbolAndNothingAroundItDoes() {
        var rom = Rom();
        var (defs, map) = BySymbol();
        var (vtec, idle) = (defs[0], defs[1]);

        // The first cell shown is the value of the last record: 13 bytes after the symbol.
        var changed = rom.With(TableEdit.Set(rom, vtec, [new CellRef(0, 0)], 50f));
        var tracked = OverlayOps.Track(Overlay.Empty, rom, changed, defs, map, RomSize - 1);
        Assert.Equal([new OverlayEdit("vtec_load", 13, 107)], tracked.Edits);

        // A step of the row of steps: the second breakpoint of the idle speed, the third byte of its records.
        var stepped = changed.With(ParamAccess.AxisWrites(changed, idle.ColAxis, 7, 1, 0x90));
        tracked = OverlayOps.TrackChange(tracked, changed, stepped, rom, defs, map, RomSize - 1);
        Assert.Equal([new OverlayEdit("idle_speed", 3, 0x90), new OverlayEdit("vtec_load", 13, 107)], tracked.Edits);
        Assert.Equal(stepped.Bytes, OverlayOps.Apply(tracked, rom, map).Bytes);

        // Put back as it was built: the edit goes.
        var back = stepped.With(0x6557, rom[0x6557]);
        Assert.Equal([new OverlayEdit("idle_speed", 3, 0x90)], OverlayOps.Track(tracked, rom, back, defs, map, RomSize - 1).Edits);
        Assert.Equal([new OverlayEdit("idle_speed", 3, 0x90)], OverlayOps.TrackChange(tracked, stepped, back, rom, defs, map, RomSize - 1).Edits);

        // The bytes just before and just after the records belong to no curve.
        var around = rom.With([(0x6549, 1), (0x6558, 1), (0x68CA, 1), (0x68E0, 1)]);
        Assert.Empty(OverlayOps.Track(Overlay.Empty, rom, around, defs, map, RomSize - 1).Edits);
        Assert.Empty(OverlayOps.FromDiff(rom, around, defs, RomSize - 1).Edits);
    }

    [Fact]
    public void ItsPageSaysItIsACurve() {
        var document = new RomDocument(Rom());
        var vtec = One(VtecLoadEntry);
        var page = Details.Param(document, vtec);
        Assert.Equal(new PageBlock.Grid(document, vtec), page.Blocks[0]);
        Assert.Equal("Curve of 7 points, in kPa", Details.KindText(vtec));
        var rows = page.Blocks.OfType<PageBlock.Section>().SelectMany(s => s.Rows).ToList();
        Assert.DoesNotContain(rows, r => r.Label == "Rows");
        Assert.Equal("RPM: 7 steps, from 500 to 7938", rows.First(r => r.Label == "Columns").Value);
        Assert.Equal("34.2 to 86.5 kPa", rows.First(r => r.Label == "Values").Value);
        Assert.Equal("0x654B to 0x6557 (13 bytes)", rows.First(r => r.Label == "Address").Value);
        Assert.Equal("Bytes, each before its value, 0x654A to 0x6556 (13 bytes)", rows.First(r => r.Label == "Column steps").Value);
    }

    [Fact]
    public void TheGridOfACurveHasOneRowNamedForWhatItHolds() => AppShellTests.OnUiThread(() => {
        var document = new RomDocument(Rom());
        var idle = One(IdleSpeedEntry);
        using var grid = new TableGrid(document, idle);
        Assert.Equal((1, 7), (grid.Rows.Count, grid.Columns.Count));
        Assert.Equal("Value", grid.RowHeader(0));
        Assert.Equal(("-26.3", "141"), (grid.ColumnHeader(0), grid.ColumnHeader(6)));
        using var view = new PageView { Page = Details.Param(document, idle) };
        Assert.NotNull(view.Graph);
        Assert.Null(view.Surface);
    });
}
