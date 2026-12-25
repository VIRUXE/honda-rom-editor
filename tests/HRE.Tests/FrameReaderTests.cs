using HRE.Comms;
using HRE.Core;
using HRE.Datalog;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>A small ROM with a fuel table for each cam and two sets of them, whose positions can be worked out by hand.</summary>
internal static class SmallRom {
    /// <summary>
    /// Columns 10, 40, 80 and 120. Rows of the low cam at 500, 1000, 2000 and 4000 rpm (0, 64, 128
    /// and 192 on the scale that doubles every 64 steps), of the high cam at 1000, 3000, 5000 and
    /// 7000 rpm (20, 60, 100 and 140 times 50). The second set has its columns at 0, 100, 200 and 250.
    /// </summary>
    public static RomImage Image { get; } = Build();

    private static RomImage Build() {
        var rom = new byte[0x400];
        new byte[] { 10, 40, 80, 120 }.CopyTo(rom, 0x100);
        new byte[] { 0, 64, 128, 192 }.CopyTo(rom, 0x110);
        new byte[] { 20, 60, 100, 140 }.CopyTo(rom, 0x120);
        new byte[] { 0, 100, 200, 250 }.CopyTo(rom, 0x130);
        return new RomImage(rom);
    }

    public static ParamDef Low { get; } = Table("Fuel Map (Low Cam)", 0x200, false, 0x100);
    public static ParamDef High { get; } = Table("Fuel Map (High Cam)", 0x210, true, 0x100);
    public static ParamDef SecondLow { get; } = Table("Fuel Map 2 (Low Cam)", 0x220, false, 0x130);
    public static ParamDef SecondHigh { get; } = Table("Fuel Map 2 (High Cam)", 0x230, true, 0x130);

    private static ParamDef Table(string name, int at, bool high, int columns) => new() {
        Category = "Fuel",
        Name = name,
        Offset = at,
        Kind = new ParamKind.Table(4, 4),
        Vtec = high,
        RowAxis = high
            ? Axis.At("RPM", 0x120, null, AxisEncoding.Bytes) with { Scale = 50 }
            : Axis.At("RPM", 0x110, null, AxisEncoding.LogBytes) with { Scale = 500 },
        // As the factory programs have it: 2 x (reading - 24), for readings of 0Bh to A1h.
        ColAxis = Axis.At("MAP", columns, null, AxisEncoding.Bytes) with { FromMap = new MapStep(2, -48, 0x0B, 0xA1) },
    };

    /// <summary>A frame of <paramref name="layout"/> with these values, the others zero.</summary>
    public static byte[] Frame(DatalogLayout layout, params (string Id, int Value)[] values) {
        var frame = new byte[layout.Length];
        foreach (var (id, value) in values) {
            var channel = layout.Channels.Single(c => c.Id == id);
            frame[channel.Offset] = (byte)value;
            if (channel.Size == 2) frame[channel.Offset + 1] = (byte)(value >> 8);
        }
        return frame;
    }
}

/// <summary>What a frame of each protocol says of the engine and of its place in the fuel table (issue 22).</summary>
public class FrameReaderTests {
    /// <summary>The values of the P28-230 project's stream routine that matter here.</summary>
    private static readonly DatalogLayout Stream = new([("rpm_period", 2), ("injector", 2), ("map", 1), ("tps", 1), ("ect", 1), ("o2", 1)]);

    /// <summary>Those of the list most ROMs with the single-byte routine have.</summary>
    private static readonly DatalogLayout Common = new([("rpm_period", 2), ("map", 1), ("tps", 1), ("ect", 1), ("ram_11F", 1), ("ram_114", 1), ("ram_3D4", 1), ("ram_3D5", 1)]);

    private static readonly FuelTables OneCam = new(SmallRom.Low);
    private static readonly FuelTables TwoCams = new(SmallRom.Low, SmallRom.High);
    private static readonly FuelTables TwoSets = new(SmallRom.Low, SmallRom.High, SmallRom.SecondLow, SmallRom.SecondHigh);

    /// <summary>3000 rpm, 82 of the pressure sensor, half throttle, warm.</summary>
    private static readonly (string, int)[] Cruise = [("rpm_period", 625), ("map", 0x40), ("tps", 0x7F), ("ect", 0x21)];

    private static byte[] Frame(DatalogLayout layout, params (string, int)[] more) => SmallRom.Frame(layout, [.. Cruise, .. more]);

    [Fact]
    public void ThePlaceIsWorkedOutFromTheEngineSpeedAndThePressure() {
        var reading = new FrameReader(Stream, SmallRom.Image, OneCam).Read(Frame(Stream));
        Assert.Equal(FramePlace.InTable, reading.Place);
        Assert.Same(SmallRom.Low, reading.Table);
        Assert.Equal(3000, reading.Rpm);
        // 3000 rpm is 500 x 4 x 1.5: 2 x 64 + 32 = 160, halfway from row 2 (128) to row 3 (192).
        Assert.Equal(2.5, reading.Row!.Value, 4);
        // 2 x (64 - 24) = 80 is column 2.
        Assert.Equal(2, reading.Col!.Value, 4);

        // On the high cam's axis 3000 rpm is 60, row 1.
        var place = Assert.NotNull(new FrameReader(Stream, SmallRom.Image, TwoCams).PlaceIn(SmallRom.High, Frame(Stream)));
        Assert.Equal(1, place.Row, 4);
        Assert.Equal(2, place.Col, 4);
        // A reading of 29 is 10, the first column, and one of 32 is 16, a fifth of the way to 40.
        Assert.Equal(0.2, new FrameReader(Stream, SmallRom.Image, OneCam).Read(Frame(Stream, ("map", 32))).Col!.Value, 4);
        // Beyond the table the engine is at its edge, as it is for the ECU.
        Assert.Equal(3, new FrameReader(Stream, SmallRom.Image, OneCam).Read(Frame(Stream, ("map", 0xA1), ("rpm_period", 200))).Col!.Value);
    }

    [Fact]
    public void TheSensorsAreReadInTheUnitsOfAPerson() {
        var reader = new FrameReader(Stream, SmallRom.Image, OneCam);
        // Of the notes: 2Dh is 10 %, 7Fh 50 % and E6h 100 %; a coolant reading of 21h is 88 degrees.
        Assert.Equal(10, reader.Read(Frame(Stream, ("tps", 0x2D))).Throttle!.Value, 6);
        Assert.Equal(50, reader.Read(Frame(Stream)).Throttle!.Value, 0.2);
        Assert.Equal(100, reader.Read(Frame(Stream, ("tps", 0xE6))).Throttle!.Value, 6);
        Assert.Equal(87.7, reader.Read(Frame(Stream)).Coolant!.Value, 0.1);
        // An engine that is not turning.
        Assert.Equal(0, reader.Read(Frame(Stream, ("rpm_period", 0))).Rpm);
    }

    [Fact]
    public void LambdaIsWhatTheUsersSensorMakesOfItsInput() {
        var frame = Frame(Stream, ("o2", 51));
        // The frame has a voltage, and nothing says which sensor gives it.
        Assert.Null(new FrameReader(Stream, SmallRom.Image, OneCam).Read(frame).Lambda);
        var sensor = new SensorCurve("Bench", [new(0, 0.7), new(5, 1.2)]);
        var wideband = new FrameReader(Stream, SmallRom.Image, OneCam) { Sensor = sensor };
        Assert.Equal(0.8, wideband.Read(frame).Lambda!.Value, 6);
        Assert.False(wideband.Read(frame).NotMeasuring);
        // At 0 V it is unplugged.
        Assert.Equal((null, true), (wideband.Read(Frame(Stream)).Lambda, wideband.Read(Frame(Stream)).NotMeasuring));
        // A frame without the voltage says nothing of the sensor, and nor does one nobody named a sensor for.
        var without = new FrameReader(Common, SmallRom.Image, OneCam) { Sensor = sensor }.Read(Frame(Common));
        Assert.Equal((null, false), (without.Lambda, without.NotMeasuring));
        Assert.False(new FrameReader(Stream, SmallRom.Image, OneCam).Read(Frame(Stream)).NotMeasuring);
    }

    [Fact]
    public void NoProtocolTellsOfTheClosedLoop() => Assert.Null(new FrameReader(EctuneDriver.FullFrame, SmallRom.Image, OneCam).Read(Frame(EctuneDriver.FullFrame)).ClosedLoop);

    [Theory]
    [InlineData(0x8000, 0.0)]
    [InlineData(0xC000, 50.0)]
    [InlineData(0x6000, -25.0)]
    [InlineData(0x8666, 4.998779296875)]    // 34406 of 32768 is 1.04998779296875
    [InlineData(0xBC15, 46.93908691406250)] // the highest the Gold program goes: 48149 of 32768
    [InlineData(0x0000, null)]              // nothing worked out yet: the engine has not run
    public void TheFrameOfTheGoldRomHasTheCorrectionByTheOxygenSensor(int word, double? percent) {
        var layout = new DatalogLayout([("rpm_period", 2), ("map", 1), ("tps", 1), ("ect", 1), ("ram_148", 1), ("ram_149", 1)]);
        var frame = Frame(layout, ("ram_148", word & 0xFF), ("ram_149", word >> 8));
        // L A, 148h; MUL; MOV 146h, er1: the program multiplies the fuel by it.
        var rom = SmallRom.Image.With(new byte[] { 0xE4, 0x48, 0x90, 0x35, 0x45, 0x7C, 0x46 }.Select((b, i) => (0x300 + i, b)));
        var reading = new FrameReader(layout, rom, OneCam).Read(frame);
        Assert.Equal(percent, reading.FuelTrim);
        Assert.Null(reading.ClosedLoop);
        // In another program the address can hold anything.
        Assert.Null(new FrameReader(layout, SmallRom.Image, OneCam).Read(frame).FuelTrim);
        // A list without the one half or the other has no value to read.
        var half = new DatalogLayout([("rpm_period", 2), ("ram_148", 1)]);
        Assert.Null(new FrameReader(half, rom, OneCam).Read(new byte[3]).FuelTrim);
    }

    [Fact]
    public void AnInjectorTimeOfZeroIsAFuelCutAndMoreIsNotTheEndOfOne() {
        var reader = new FrameReader(Stream, SmallRom.Image, OneCam);
        Assert.True(reader.Read(Frame(Stream)).FuelCut);
        // The rev limiter of the P30 type shuts the injectors and this value does not show it.
        Assert.Null(reader.Read(Frame(Stream, ("injector", 0x02E9))).FuelCut);
        // In eCtune's ROM the value was zero in both kinds of cut.
        var ectune = new FrameReader(EctuneDriver.FullFrame, SmallRom.Image, OneCam);
        Assert.True(ectune.Read(Frame(EctuneDriver.FullFrame)).FuelCut);
        Assert.False(ectune.Read(Frame(EctuneDriver.FullFrame, ("injector", 0x02C4))).FuelCut);
        // The common single-byte list has no injector time by name, but the two halves of another.
        var common = new FrameReader(Common, SmallRom.Image, OneCam);
        Assert.True(common.Read(Frame(Common)).FuelCut);
        Assert.Null(common.Read(Frame(Common, ("ram_3D5", 1))).FuelCut);
        Assert.Null(common.Read(Frame(Common, ("ram_3D4", 1))).FuelCut);
        // Nothing to tell it by.
        var without = new DatalogLayout([("rpm_period", 2), ("map", 1), ("tps", 1)]);
        Assert.Null(new FrameReader(without, SmallRom.Image, OneCam).Read(new byte[4]).FuelCut);
    }

    [Theory]
    [InlineData(0x00, "Fuel Map (Low Cam)")]
    [InlineData(0x02, "Fuel Map (High Cam)")]
    [InlineData(0xFD, "Fuel Map (Low Cam)")]    // every bit but the one
    public void TheSingleByteListTellsTheCam(int flags, string table) {
        foreach (var (id, others) in new[] { ("ram_11F", "ram_114"), ("ram_21F", "ram_11C") }) {
            var layout = new DatalogLayout([("rpm_period", 2), ("map", 1), ("tps", 1), ("ect", 1), (id, 1), (others, 1)]);
            var reading = new FrameReader(layout, SmallRom.Image, TwoCams).Read(Frame(layout, (id, flags)));
            Assert.Equal(table, reading.Table!.Name);
        }
    }

    [Fact]
    public void AFrameWithTheOtherRoadToTheHighCamTableIsNotTrustedToTellTheLowOne() {
        // With bit 5 of 114h the program can take the high-cam table with the flag clear.
        var reader = new FrameReader(Common, SmallRom.Image, TwoCams);
        var reading = reader.Read(Frame(Common, ("ram_114", 0x20)));
        Assert.Equal((FramePlace.TableNotKnown, null, null, null), (reading.Place, reading.Table, reading.Row, reading.Col));
        Assert.Same(SmallRom.High, reader.Read(Frame(Common, ("ram_114", 0x20), ("ram_11F", 0x02))).Table);
        Assert.Same(SmallRom.Low, reader.Read(Frame(Common, ("ram_114", 0xDF))).Table);
    }

    [Theory]
    [InlineData("ram_11F", 0x02)]
    [InlineData("ram_21F", 0x02)]
    [InlineData("ram_3B1", 0x08)]
    public void AListWithoutTheOtherRoadDoesNotTellTheLowCam(string flag, int set) {
        // The byte whose bit 5 says that the high-cam table can be in use all the same is not in it.
        var layout = new DatalogLayout([("rpm_period", 2), ("map", 1), ("tps", 1), ("ect", 1), (flag, 1)]);
        var reader = new FrameReader(layout, SmallRom.Image, TwoCams);
        Assert.False(reader.TellsTable);
        var clear = reader.Read(Frame(layout));
        Assert.Equal((FramePlace.TableNotKnown, null), (clear.Place, clear.Table));
        // The flag that is set does tell, whatever the user says; the one that is clear leaves it to them.
        Assert.Same(SmallRom.High, reader.Read(Frame(layout, (flag, set))).Table);
        var said = new FrameReader(layout, SmallRom.Image, TwoCams) { WhenNotTold = SmallRom.Low };
        Assert.Same(SmallRom.Low, said.Read(Frame(layout)).Table);
        Assert.Same(SmallRom.High, said.Read(Frame(layout, (flag, set))).Table);
        // With one table for both cams there is nothing to tell.
        var one = new FrameReader(layout, SmallRom.Image, OneCam);
        Assert.True(one.TellsTable);
        Assert.Same(SmallRom.Low, one.Read(Frame(layout)).Table);
    }

    [Fact]
    public void TheFullFrameOfEctuneTellsTheCamAndTheSetOfMaps() {
        var layout = EctuneDriver.FullFrame;
        var reader = new FrameReader(layout, SmallRom.Image, TwoSets);
        ParamDef? Table(params (string, int)[] more) => reader.Read(Frame(layout, more)).Table;
        Assert.Same(SmallRom.Low, Table());
        Assert.Same(SmallRom.High, Table(("ram_3B1", 0x08)));
        Assert.Same(SmallRom.SecondLow, Table(("ram_409", 0x20)));
        Assert.Same(SmallRom.SecondHigh, Table(("ram_3B1", 0x08), ("ram_409", 0x20)));
        Assert.Null(Table(("ram_11C", 0x20)));
        // The second set has other columns: 80 is eight tenths of the way from 0 to 100.
        Assert.Equal(0.8, reader.Read(Frame(layout, ("ram_409", 0x20))).Col!.Value, 4);
        // The definitions have no second set: its table is not known.
        Assert.Equal(FramePlace.TableNotKnown, new FrameReader(layout, SmallRom.Image, TwoCams).Read(Frame(layout, ("ram_409", 0x20))).Place);

        // The short frame has neither.
        Assert.False(new FrameReader(EctuneDriver.ShortFrame, SmallRom.Image, TwoSets).TellsTable);
        Assert.Equal(FramePlace.TableNotKnown, new FrameReader(EctuneDriver.ShortFrame, SmallRom.Image, TwoSets).Read(Frame(EctuneDriver.ShortFrame)).Place);
        Assert.True(reader.TellsTable);
    }

    [Fact]
    public void TheValveIsTheTableOnlyInAProgramThatSwitchesBothTogether() {
        var layout = new DatalogLayout([("rpm_period", 2), ("map", 1), ("tps", 1), ("ect", 1), ("ram_022", 1), ("ram_114", 1)]);
        // The factory program opens the valve first and takes the other table when the oil pressure has come.
        Assert.Equal(FramePlace.TableNotKnown, new FrameReader(layout, SmallRom.Image, TwoCams).Read(Frame(layout, ("ram_022", 0x47))).Place);

        // SB P1.0, SB 11Fh.1 ... RB P1.0, RB 11Fh.1
        byte[] set = [0xC5, 0x22, 0x18, 0xC4, 0x1F, 0x19], clear = [0xC5, 0x22, 0x08, 0xC4, 0x1F, 0x09];
        var rom = SmallRom.Image.With(set.Select((b, i) => (0x300 + i, b)));
        Assert.False(new FrameReader(layout, rom, TwoCams).TellsTable);
        var gold = new FrameReader(layout, rom.With(clear.Select((b, i) => (0x320 + i, b))), TwoCams);
        Assert.Same(SmallRom.High, gold.Read(Frame(layout, ("ram_022", 0x47))).Table);
        Assert.Same(SmallRom.Low, gold.Read(Frame(layout, ("ram_022", 0x46))).Table);
        // The Gold program has the other road to the high-cam table too.
        Assert.Null(gold.Read(Frame(layout, ("ram_022", 0x46), ("ram_114", 0x20))).Table);
    }

    [Theory]
    [InlineData("ram_114")]    // P30 type
    [InlineData("ram_11C")]    // P72 type
    public void TheValveIsTakenForTheTableWhereTheUserAsksForIt(string other) {
        var layout = new DatalogLayout([("rpm_period", 2), ("map", 1), ("tps", 1), ("ect", 1), ("ram_022", 1), (other, 1)]);
        var off = new FrameReader(layout, SmallRom.Image, TwoCams);
        Assert.Equal((false, null), (off.TellsTable, off.Read(Frame(layout, ("ram_022", 1))).Valve));

        var reader = new FrameReader(layout, SmallRom.Image, TwoCams) { ValveTellsTable = true };
        Assert.True(reader.TellsTable);
        // Every bit but the one, and that one alone.
        var (shut, open) = (reader.Read(Frame(layout, ("ram_022", 0xFE))), reader.Read(Frame(layout, ("ram_022", 0x01))));
        Assert.Equal((FramePlace.InTable, SmallRom.Low, false), (shut.Place, shut.Table, shut.Valve));
        Assert.Equal((FramePlace.InTable, SmallRom.High, true), (open.Place, open.Table, open.Valve));
        // The other road to the high-cam table counts here too.
        var either = reader.Read(Frame(layout, ("ram_022", 0xFE), (other, 0x20)));
        Assert.Equal((FramePlace.TableNotKnown, null, false), (either.Place, either.Table, either.Valve));
    }

    [Fact]
    public void TheValveIsTakenForTheTableOnlyWhereNothingBetterTellsIt() {
        FrameReader Asked(DatalogLayout layout, RomImage image, FuelTables tables) => new(layout, image, tables) { ValveTellsTable = true };
        // A list with the flag itself: the flag goes, whatever the valve does.
        var flagged = new DatalogLayout([("rpm_period", 2), ("map", 1), ("tps", 1), ("ect", 1), ("ram_022", 1), ("ram_11F", 1), ("ram_114", 1)]);
        var byFlag = Asked(flagged, SmallRom.Image, TwoCams).Read(Frame(flagged, ("ram_022", 1)));
        Assert.Equal((SmallRom.Low, null), (byFlag.Table, byFlag.Valve));
        // One table for both cams, and a list without the valve.
        var valve = new DatalogLayout([("rpm_period", 2), ("map", 1), ("tps", 1), ("ect", 1), ("ram_022", 1), ("ram_114", 1)]);
        var one = Asked(valve, SmallRom.Image, OneCam).Read(Frame(valve, ("ram_022", 1)));
        Assert.Equal((SmallRom.Low, null), (one.Table, one.Valve));
        Assert.False(Asked(Stream, SmallRom.Image, TwoCams).TellsTable);
        // The program that switches both at once needs no waiting after the valve.
        byte[] both = [0xC5, 0x22, 0x18, 0xC4, 0x1F, 0x19, 0xC5, 0x22, 0x08, 0xC4, 0x1F, 0x09];
        var gold = Asked(valve, SmallRom.Image.With(both.Select((b, i) => (0x300 + i, b))), TwoCams).Read(Frame(valve, ("ram_022", 1)));
        Assert.Equal((SmallRom.High, null), (gold.Table, gold.Valve));
        // Where no frame can be placed at all there is nothing to wait for.
        var nowhere = new FuelTables(SmallRom.Low with { Offset = 0x3F8 }, SmallRom.High with { Offset = 0x3F8 });
        var none = Asked(valve, SmallRom.Image, nowhere).Read(Frame(valve, ("ram_022", 1)));
        Assert.Equal((FramePlace.NotPossible, null), (none.Place, none.Valve));
        // Without the byte of the other road a shut valve says nothing.
        var alone = new DatalogLayout([("rpm_period", 2), ("map", 1), ("tps", 1), ("ect", 1), ("ram_022", 1)]);
        var reader = Asked(alone, SmallRom.Image, TwoCams);
        Assert.Equal((false, null), (reader.TellsTable, reader.Read(Frame(alone)).Table));
    }

    [Fact]
    public void WhereTheFrameDoesNotTellTheUserCan() {
        var reader = new FrameReader(Stream, SmallRom.Image, TwoCams);
        Assert.False(reader.TellsTable);
        var reading = reader.Read(Frame(Stream, ("injector", 700)));
        Assert.Equal((FramePlace.TableNotKnown, null), (reading.Place, reading.Table));
        // What does not hang on the table is known all the same.
        Assert.Equal(3000, reading.Rpm);

        var said = new FrameReader(Stream, SmallRom.Image, TwoCams) { WhenNotTold = SmallRom.Low }.Read(Frame(Stream));
        Assert.Equal((FramePlace.InTable, SmallRom.Low), (said.Place, said.Table));
        // What the frame does tell goes before what was said.
        var told = new FrameReader(Common, SmallRom.Image, TwoCams) { WhenNotTold = SmallRom.Low };
        Assert.Same(SmallRom.High, told.Read(Frame(Common, ("ram_11F", 0x02))).Table);
        Assert.Throws<ArgumentException>(() => new FrameReader(Stream, SmallRom.Image, OneCam) { WhenNotTold = SmallRom.High });
    }

    [Fact]
    public void APressureTheEcuDoesNotTakeGivesNoPlace() {
        var reader = new FrameReader(Stream, SmallRom.Image, OneCam);
        foreach (var map in new[] { 0x0A, 0xA2 }) {
            var reading = reader.Read(Frame(Stream, ("map", map)));
            Assert.Equal((FramePlace.PressureNotTaken, null, null), (reading.Place, reading.Row, reading.Col));
            Assert.Same(SmallRom.Low, reading.Table);
        }
    }

    [Fact]
    public void WhatCannotBePlacedSaysWhy() {
        void Expect(string why, DatalogLayout layout, FuelTables? tables) {
            var reader = new FrameReader(layout, SmallRom.Image, tables);
            Assert.Contains(why, reader.Problem, StringComparison.Ordinal);
            var reading = reader.Read(new byte[layout.Length]);
            Assert.Equal((FramePlace.NotPossible, reader.Problem), (reading.Place, reading.Problem));
            Assert.All(tables?.All ?? [], t => Assert.Equal(reader.Problem, reader.ProblemOf(t)));
        }
        Expect("no fuel map", Stream, null);
        Expect("engine speed", new([("map", 1), ("tps", 1)]), OneCam);
        Expect("manifold pressure", new([("rpm_period", 2), ("tps", 1)]), OneCam);
        Expect("throttle", new([("rpm_period", 2), ("map", 1)]), OneCam);
        Expect("column", Stream, new FuelTables(SmallRom.Low with { ColAxis = SmallRom.Low.ColAxis with { FromMap = null } }));
        // A table whose cells or whose rows lie behind the end of the ROM.
        Expect("outside the ROM", Stream, new FuelTables(SmallRom.Low with { Offset = 0x3F8 }));
        Expect("outside the ROM", Stream, new FuelTables(SmallRom.Low with { RowAxis = Axis.At("RPM", 0x3FE, null, AxisEncoding.LogBytes) }));
        var fine = new FrameReader(Stream, SmallRom.Image, TwoCams);
        Assert.Equal((null, null, null), (fine.Problem, fine.ProblemOf(SmallRom.Low), fine.ProblemOf(SmallRom.High)));
        Assert.Throws<ArgumentException>(() => fine.ProblemOf(SmallRom.SecondLow));
    }

    [Fact]
    public void WhereOnlySomeTablesCanBePlacedEachSaysItsReason() {
        // An eCtune ROM whose first set goes by something else than the sensor, and whose second high-cam map is not there.
        static ParamDef Other(ParamDef table) => table with { ColAxis = table.ColAxis with { FromMap = null } };
        var tables = new FuelTables(Other(SmallRom.Low), Other(SmallRom.High), SmallRom.SecondLow, SmallRom.SecondHigh with { Offset = 0x3F8 });
        var reader = new FrameReader(EctuneDriver.FullFrame, SmallRom.Image, tables);
        // There is a table that can be placed, so it is not the ROM as a whole that cannot.
        Assert.Null(reader.Problem);
        Assert.Contains("which column of Fuel Map (Low Cam)", reader.ProblemOf(tables.Low), StringComparison.Ordinal);
        Assert.Null(reader.ProblemOf(tables.SecondLow!));

        FrameReading Read(params (string, int)[] more) => reader.Read(Frame(EctuneDriver.FullFrame, more));
        var first = Read();
        Assert.Equal((FramePlace.NotPossible, tables.Low, reader.ProblemOf(tables.Low), null), (first.Place, first.Table, first.Problem, first.Col));
        Assert.Contains("which column of Fuel Map (High Cam)", Read(("ram_3B1", 0x08)).Problem, StringComparison.Ordinal);
        var second = Read(("ram_409", 0x20));
        Assert.Equal((FramePlace.InTable, null), (second.Place, second.Problem));
        var outside = Read(("ram_409", 0x20), ("ram_3B1", 0x08));
        Assert.Equal(FramePlace.NotPossible, outside.Place);
        Assert.Contains("Fuel Map 2 (High Cam) lies outside the ROM", outside.Problem, StringComparison.Ordinal);
        // A reading the ECU does not take is no fault of the ROM's.
        Assert.Equal((FramePlace.PressureNotTaken, null), (Read(("ram_409", 0x20), ("map", 0xFF)).Place, Read(("ram_409", 0x20), ("map", 0xFF)).Problem));
    }

    [Fact]
    public void AReadingBecomesASample() {
        var reader = new FrameReader(Stream, SmallRom.Image, OneCam) { Sensor = new SensorCurve("Bench", [new(0, 0.95), new(5, 0.95)]) };
        var sample = Assert.NotNull(reader.Read(Frame(Stream, ("injector", 700), ("o2", 51))).At(12.5));
        Assert.Equal((12.5, 3000, 0.95, null, null), (sample.Time, sample.Rpm, sample.Lambda, sample.FuelCut, sample.ClosedLoop));
        Assert.Equal((false, true), (sample.NotMeasuring, Assert.NotNull(reader.Read(Frame(Stream)).At(1)).NotMeasuring));
        Assert.Equal(2.5, sample.Row!.Value, 4);
        Assert.Equal(87.7, sample.Coolant!.Value, 0.1);
        // Without a place it is still a sample; without engine speed or throttle it is none.
        Assert.Null(Assert.NotNull(reader.Read(Frame(Stream, ("map", 0))).At(1)).Row);
        Assert.Null(new FrameReader(new([("map", 1), ("tps", 1)]), SmallRom.Image, OneCam).Read(new byte[2]).At(1));
    }

    [Fact]
    public void TheFuelMapsAreFoundByTheNamesTheDefinitionsGiveThem() {
        Assert.Null(FuelTables.Of([]));
        Assert.Null(FuelTables.Of([SmallRom.High]));
        Assert.Equal(OneCam, FuelTables.Of([SmallRom.Low]));
        Assert.Equal(TwoSets, FuelTables.Of([SmallRom.SecondHigh, SmallRom.High, SmallRom.SecondLow, SmallRom.Low]));
        Assert.Equal(["Fuel Map (Low Cam)", "Fuel Map (High Cam)"], TwoCams.All.Select(t => t.Name));

        // Every pack that ships has them under these names; so does the base.
        var (packs, errors) = DefinitionPacks.LoadDirectory(Path.Combine(Workspace.RepositoryRoot, "packs"));
        Assert.Empty(errors);
        Assert.All(packs, p => {
            var names = p.Params.Select(d => d.Name).ToList();
            Assert.Contains(FuelTables.LowName, names);
            Assert.Contains(FuelTables.HighName, names);
            Assert.Equal(p.Id == "ectune-273", names.Contains(FuelTables.SecondLowName) && names.Contains(FuelTables.SecondHighName));
        });
        var project = ParamDefinitions.Parse(File.ReadAllText(Path.Combine(Workspace.P28Base, "definitions.toml"))).Params.Select(p => p.Name).ToList();
        Assert.Contains(FuelTables.LowName, project);
        Assert.Contains(FuelTables.HighName, project);
    }
}
