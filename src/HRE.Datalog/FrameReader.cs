using HRE.Comms;
using HRE.Core;

namespace HRE.Datalog;

/// <summary>Whether it is known where in the fuel table the engine was, or why not.</summary>
public enum FramePlace {
    /// <summary>The table and the place in it are known.</summary>
    InTable,

    /// <summary>The ROM has several fuel tables, and the frame does not tell which was in use.</summary>
    TableNotKnown,

    /// <summary>The ECU does not take this reading of the pressure sensor and goes on with the column it had, which the frame does not tell.</summary>
    PressureNotTaken,

    /// <summary>No frame of this ROM can be placed in this table; <see cref="FrameReading.Problem"/> says why.</summary>
    NotPossible,
}

/// <summary>What a frame says of the engine, in the units a person reads. What it does not tell is null.</summary>
public readonly record struct FrameReading {
    public required FramePlace Place { get; init; }

    /// <summary>Why no frame can be placed in the table in use, in words for the user; null unless <see cref="Place"/> is <see cref="FramePlace.NotPossible"/>.</summary>
    public required string? Problem { get; init; }

    /// <summary>The fuel table in use.</summary>
    public required ParamDef? Table { get; init; }

    /// <summary>
    /// Whether the valve that changes the cams was open, where <see cref="FrameReader.ValveTellsTable"/>
    /// has the table go by it; null everywhere else.
    /// </summary>
    public required bool? Valve { get; init; }

    /// <summary>The place in it, as <c>TableMath.TablePos</c> gives it.</summary>
    public required double? Row { get; init; }

    public required double? Col { get; init; }

    public required double? Rpm { get; init; }

    /// <summary>How far the throttle is open, in percent.</summary>
    public required double? Throttle { get; init; }

    /// <summary>Coolant temperature in degrees Celsius.</summary>
    public required double? Coolant { get; init; }

    public required double? Lambda { get; init; }

    /// <summary>Whether <see cref="FrameReader.Sensor"/> was not measuring: at an end of its curve, warming up or on a fault. There is no lambda then.</summary>
    public required bool NotMeasuring { get; init; }

    /// <summary>Whether the ECU kept the injectors shut.</summary>
    public required bool? FuelCut { get; init; }

    /// <summary>Whether the ECU was correcting the fuel by the oxygen sensor.</summary>
    public required bool? ClosedLoop { get; init; }

    /// <summary>
    /// How much more fuel the ECU gave because of the oxygen sensor, in percent, less being below
    /// zero; null where the frame does not have it. Zero does not mean open loop, for a correction
    /// passes through it, and another value does not mean closed loop.
    /// </summary>
    public required double? FuelTrim { get; init; }

    /// <summary>
    /// The sample the pipeline takes, taken at <paramref name="time"/> seconds; null when the
    /// frame has no engine speed or no throttle.
    /// </summary>
    public Sample? At(double time) => Rpm is not { } rpm || Throttle is not { } throttle ? null : new Sample {
        Time = time,
        Row = Row,
        Col = Col,
        Rpm = rpm,
        Lambda = Lambda,
        NotMeasuring = NotMeasuring,
        Throttle = throttle,
        Coolant = Coolant,
        FuelCut = FuelCut,
        ClosedLoop = ClosedLoop,
    };
}

/// <summary>
/// Turns the frames of a driver into what they say of the engine: a frame has the values as the
/// ECU stores them, and the ROM's definitions say what they mean on its fuel tables. What a frame
/// cannot tell is left null and never guessed. What each protocol tells, and how that was found,
/// is in docs/research/Datalog-feed.md.
/// </summary>
public sealed class FrameReader {
    /// <summary>
    /// The values that tell which cam's table is in use, and the bit of each. The last one of a
    /// row has in bit 5 that the program can take the high-cam table with the first one clear, so
    /// without it a flag that is clear says nothing.
    /// </summary>
    private static readonly (string Id, int Bit, string Other)[] CamFlags = [
        ("ram_3B1", 3, "ram_11C"),    // eCtune
        ("ram_11F", 1, "ram_114"),    // CROME QD2, P30 type
        ("ram_21F", 1, "ram_11C"),    // CROME QD2, P72 type
    ];

    /// <summary>Port 1, whose bit 0 is the valve that changes the cams.</summary>
    private const string ValvePort = "ram_022";

    /// <summary>The value whose bit 5 says that the second set of maps is in use.</summary>
    private const string SetFlag = "ram_409";

    /// <summary>
    /// The instructions with which the CROME Gold program opens the valve and takes the high-cam
    /// table in one go, and those for the way back. The factory programs open the valve first and
    /// change the table when the oil pressure has come.
    /// </summary>
    private static ReadOnlySpan<byte> BothOn => [0xC5, 0x22, 0x18, 0xC4, 0x1F, 0x19];

    private static ReadOnlySpan<byte> BothOff => [0xC5, 0x22, 0x08, 0xC4, 0x1F, 0x09];

    /// <summary>
    /// The instructions with which a P30-type program multiplies the fuel by the word at 148h, its
    /// correction by the oxygen sensor. In other programs the address holds something else.
    /// </summary>
    private static ReadOnlySpan<byte> TimesTrim => [0xE4, 0x48, 0x90, 0x35, 0x45, 0x7C, 0x46];

    private readonly RomImage image;
    private readonly bool hasTrim;
    private readonly (string Id, int Bit, string Other)? camFlag;

    /// <summary>The valve of a program that changes the table some time after it; null where there is no need of it.</summary>
    private readonly (string Id, int Bit, string Other)? lateValve;
    private readonly ParamDef? whenNotTold;

    /// <summary>The tables, and why no frame can be placed in each; null for one it can be.</summary>
    private readonly List<(ParamDef Table, string? Problem)> problems = [];

    /// <summary>
    /// A reader of frames of <paramref name="layout"/> from an ECU that runs <paramref name="image"/>,
    /// whose fuel tables are <paramref name="tables"/>. Without tables the sensors are read all the same.
    /// </summary>
    public FrameReader(DatalogLayout layout, RomImage image, FuelTables? tables) {
        Layout = layout;
        Tables = tables;
        this.image = image;
        foreach (var flag in CamFlags) {
            if (camFlag is null && layout.Has(flag.Id)) camFlag = flag;
        }
        if (camFlag is null && layout.Has(ValvePort) && image.Bytes.IndexOf(BothOn) >= 0 && image.Bytes.IndexOf(BothOff) >= 0) camFlag = (ValvePort, 0, "ram_114");
        hasTrim = layout.Has("ram_148") && layout.Has("ram_149") && image.Bytes.IndexOf(TimesTrim) >= 0;
        if (camFlag is null && tables?.High is not null && layout.Has(ValvePort)) lateValve = (ValvePort, 0, layout.Has("ram_11C") ? "ram_11C" : "ram_114");
        var ofAll = !layout.Has("rpm_period") ? "the ROM does not log the engine speed"
            : !layout.Has("map") ? "the ROM does not log the manifold pressure"
            : !layout.Has("tps") ? "the ROM does not log the throttle"
            : tables is null ? "the definitions of this ROM have no fuel map"
            : null;
        foreach (var table in tables?.All ?? []) {
            problems.Add((table, ofAll
                ?? (!ParamAccess.Contains(image, table) ? $"{table.Name} lies outside the ROM"
                : table.ColAxis.FromMap is null ? $"the definitions do not say which column of {table.Name} this ROM takes for a manifold pressure"
                : null)));
        }
        Problem = ofAll ?? (problems.All(p => p.Problem is not null) ? problems[0].Problem : null);
    }

    public DatalogLayout Layout { get; }

    public FuelTables? Tables { get; }

    /// <summary>
    /// Why no frame of this ROM can be placed in any of its fuel tables, in words for the user;
    /// null when there is one it can be. That one need not be the one in use: see <see cref="ProblemOf"/>.
    /// </summary>
    public string? Problem { get; }

    /// <summary>
    /// Why no frame can be placed in <paramref name="table"/>, in words for the user; null when
    /// they can. An eCtune ROM can have a set of maps whose columns do not go by the pressure
    /// sensor, and another whose do.
    /// </summary>
    public string? ProblemOf(ParamDef table) {
        foreach (var (of, problem) in problems) {
            if (of == table) return problem;
        }
        throw new ArgumentException("the table is not one of this ROM's", nameof(table));
    }

    /// <summary>
    /// Whether the frames say which of the fuel tables is in use. Where they do not, nothing is
    /// placed unless <see cref="WhenNotTold"/> says one; a flag that is there and set is believed all the same.
    /// </summary>
    public bool TellsTable => Tables is { } tables && (tables.High is null || TableFlag is { } told && Layout.Has(told.Other)) && (tables.SecondLow is null || Layout.Has(SetFlag));

    /// <summary>
    /// Whether to go by the valve that changes the cams where the frames have it and not the flag
    /// of the table, as the 23-value lists of CROME do. The program changes the table only when the
    /// oil pressure has come or gone and a tenth of a second more, so a frame by itself says the
    /// other table too early: <see cref="DatalogFeed"/> takes none for a while after the valve has
    /// moved. Where the pressure does not follow the valve the table is the wrong one for longer
    /// than that, and nothing in the frame says so; therefore this is off unless the user asks for it.
    /// </summary>
    public bool ValveTellsTable { get; init; }

    /// <summary>What the table goes by.</summary>
    private (string Id, int Bit, string Other)? TableFlag => camFlag ?? (ValveTellsTable ? lateValve : null);

    /// <summary>
    /// The sensor that makes lambda of the value "o2", the voltage at the ECU's oxygen sensor
    /// input as the ECU stores it (one byte, about 51 to the volt). Null, the default, gives no
    /// lambda: the factory sensor only says rich or lean, and no ROM says that another one is
    /// wired there. For the user who knows that a wideband is, and which. What its offset makes
    /// zero or less of is taken for no reading.
    /// </summary>
    public SensorCurve? Sensor { get; init; }

    /// <summary>The table the user says is in use, taken where a frame does not tell: an engine with its VTEC valve unplugged only ever uses the low-cam one.</summary>
    public ParamDef? WhenNotTold {
        get => whenNotTold;
        init => whenNotTold = value is null || Tables?.All.Contains(value) == true ? value : throw new ArgumentException("the table is not one of this ROM's", nameof(value));
    }

    /// <summary>What <paramref name="frame"/> says.</summary>
    public FrameReading Read(ReadOnlySpan<byte> frame) {
        var table = Problem is null ? InUse(frame) ?? WhenNotTold : null;
        var problem = table is null ? Problem : ProblemOf(table);
        var place = table is null || problem is not null ? null : PlaceIn(table, frame);
        var o2 = Sensor is null ? null : Value(frame, "o2");
        var lambda = o2 is { } count ? Sensor!.OfCount(count) : null;
        return new FrameReading {
            Place = problem is not null ? FramePlace.NotPossible
                : table is null ? FramePlace.TableNotKnown
                : place is null ? FramePlace.PressureNotTaken
                : FramePlace.InTable,
            Problem = problem,
            Table = table,
            Valve = ValveTellsTable && Problem is null && lateValve is { } valve ? Bit(frame, valve.Id, valve.Bit) : null,
            Row = place?.Row,
            Col = place?.Col,
            Rpm = Value(frame, "rpm_period") is { } period ? DatalogLayout.Rpm(period) : null,
            Throttle = Value(frame, "tps") is { } tps ? Percent(tps) : null,
            Coolant = Value(frame, "ect") is { } ect ? Conversions.Display(Conversion.Temperature, 1, 0, ect) : null,
            Lambda = lambda > 0 ? lambda : null,
            NotMeasuring = o2 is not null && lambda is null,
            FuelCut = Cut(frame),
            // No value of any protocol has been identified as the state of the closed loop.
            ClosedLoop = null,
            FuelTrim = hasTrim && (Value(frame, "ram_149") << 8 | Value(frame, "ram_148")) is > 0 and var trim ? trim * 100 / 32768.0 - 100 : null,
        };
    }

    /// <summary>
    /// Where the engine of <paramref name="frame"/> is in <paramref name="table"/>, whether or not
    /// that is the one in use; null when it cannot be told. The column is the one of the pressure:
    /// what the ECU adds to it for a moment while the load rises is not in it.
    /// </summary>
    public (double Row, double Col)? PlaceIn(ParamDef table, ReadOnlySpan<byte> frame) {
        if (Value(frame, "rpm_period") is not { } period || Value(frame, "map") is not { } map) return null;
        if (table.ColAxis.FromMap?.Of(map) is not { } step) return null;
        return TableMath.TablePos(image, table, (float)DatalogLayout.Rpm(period), table.ColAxis.Display(step));
    }

    private int? Value(ReadOnlySpan<byte> frame, string id) => Layout.Has(id) ? Layout.Value(frame, id) : null;

    /// <summary>
    /// The throttle on the line through the two ends of the sensor of the notes: 45 counts at
    /// 10 percent and 230 at 100. How fast it moves is judged by it, for which a sensor whose ends
    /// are elsewhere changes little, and how far open it is only where the user sets a limit.
    /// </summary>
    private static double Percent(int tps) => 10 + (tps - 45) * 90 / 185.0;

    /// <summary>The fuel table the frame says is in use; null when it does not tell.</summary>
    private ParamDef? InUse(ReadOnlySpan<byte> frame) {
        if (Tables is not { } tables) return null;
        var second = Bit(frame, SetFlag, 5);
        if (second is null && tables.SecondLow is not null) return null;
        var (low, high) = second == true ? (tables.SecondLow, tables.SecondHigh) : (tables.Low, tables.High);
        if (TableFlag is { } flag && Bit(frame, flag.Id, flag.Bit) == true) return high;
        var other = TableFlag is { } clear ? Bit(frame, clear.Other, 5) : null;
        return other == false || other is null && tables.High is null ? low : null;
    }

    /// <summary>Whether a bit of a value is set; null when the frame has no such value.</summary>
    private bool? Bit(ReadOnlySpan<byte> frame, string id, int bit) => Value(frame, id) is { } value ? (value >> bit & 1) != 0 : null;

    /// <summary>
    /// Whether the ECU kept the injectors shut. An injector time of zero is a cut in every ROM
    /// tried. More than zero is not the end of it: the rev limiter of the P30 type shuts the
    /// injectors and the value goes on. In eCtune's ROM it was zero in both kinds of cut.
    /// </summary>
    private bool? Cut(ReadOnlySpan<byte> frame) {
        if (Value(frame, "injector") is { } injector) return injector == 0 ? true : Layout.Has("ram_3B1") ? false : null;
        // The older single-byte lists have the time by its two halves, and zero there was a cut of either kind.
        return Value(frame, "ram_3D4") == 0 && Value(frame, "ram_3D5") == 0 ? true : null;
    }
}
