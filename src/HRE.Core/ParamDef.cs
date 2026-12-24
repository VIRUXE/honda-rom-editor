namespace HRE.Core;

/// <summary>Half-open byte range <c>[Start, End)</c> inside a ROM.</summary>
public readonly record struct ByteRange(int Start, int End) {
    public int Length => End - Start;
    public bool Contains(int address) => address >= Start && address < End;
}

/// <summary>The ECU family a ROM runs on.</summary>
public enum RomPlatform {
    /// <summary>OBD1, OKI MSM66207 (<c>obd1-66207</c>).</summary>
    Obd1Oki66207,

    /// <summary>OBD0 ECUs built on an OKI 66k-family CPU (<c>obd0-66k</c>).</summary>
    Obd0Oki66k,

    /// <summary>OBD0 ECUs built on an 8051-family CPU (<c>obd0-8051</c>).</summary>
    Obd0I8051,
}

/// <summary>How one table cell, or a 16-bit scalar, is stored.</summary>
public enum CellFormat {
    /// <summary>One byte per cell.</summary>
    U8,

    /// <summary>Two bytes per cell, high byte first.</summary>
    U16BigEndian,

    /// <summary>Two bytes per cell, low byte first.</summary>
    U16LittleEndian,
}

/// <summary>How the breakpoints of an axis stored in the ROM are encoded.</summary>
public enum AxisEncoding {
    /// <summary>One big-endian 16-bit word per breakpoint.</summary>
    Words,

    /// <summary>One byte per breakpoint, each the increase over the one before; the first is the breakpoint itself.</summary>
    DeltaBytes,

    /// <summary>One byte per breakpoint. A zero after the first breakpoint stands for 256: it ends the list.</summary>
    Bytes,

    /// <summary>
    /// As <see cref="Bytes"/>, on a scale that doubles every 64 steps and is linear in between:
    /// byte <c>b</c> stands for <c>2^(b / 64) x (1 + (b % 64) / 64)</c>.
    /// </summary>
    LogBytes,

    /// <summary>One byte per breakpoint, as it is: a zero is zero.</summary>
    PlainBytes,

    /// <summary>One little-endian 16-bit word per breakpoint.</summary>
    WordsLittleEndian,
}

/// <summary>How a per-column multiplier byte scales the cells of its column.</summary>
public enum MultiplierKind {
    /// <summary>Cell value times the byte.</summary>
    Linear,

    /// <summary>Cell value times two to the power of the byte.</summary>
    Exponent,
}

/// <summary>One multiplier byte per table column, stored in the ROM at <see cref="Offset"/>.</summary>
public sealed record ColumnMultiplier(int Offset, MultiplierKind Kind, string? Symbol = null);

public abstract record ParamKind {
    /// <summary>2D map stored row-major; the cell width is the parameter's <see cref="ParamDef.Cell"/>.</summary>
    public sealed record Table(int Rows, int Cols) : ParamKind;

    /// <summary>16-bit scalar. <c>Min == Max</c> makes it read-only.</summary>
    public sealed record Word(ushort Min, ushort Max) : ParamKind;

    /// <summary>One-byte scalar. <c>Min == Max</c> makes it read-only.</summary>
    public sealed record ByteValue(byte Min, byte Max) : ParamKind;

    /// <summary>
    /// Something that is on or off: on while any bit of <see cref="Mask"/> is set in its byte.
    /// The other bits of the byte belong to something else and are left as they are.
    /// </summary>
    public sealed record Switch(byte Mask) : ParamKind;
}

/// <summary>
/// How the ECU makes the step a column axis is searched with from the reading of the manifold
/// pressure sensor, the one byte a datalog sends: reading x <see cref="Scale"/> +
/// <see cref="Bias"/>, in the units the breakpoints are stored in. The ECU takes readings from
/// <see cref="Min"/> to <see cref="Max"/> only.
/// </summary>
public sealed record MapStep(float Scale, float Bias, int Min = 0, int Max = byte.MaxValue) {
    /// <summary>The step of a reading, held to one byte; null for a reading the ECU does not take, as it then goes on with the step it had.</summary>
    public float? Of(int reading) => reading < Min || reading > Max ? null : Math.Clamp(reading * Scale + Bias, 0f, byte.MaxValue);
}

/// <summary>
/// A table axis: breakpoints stored in the ROM at <see cref="Offset"/> in the given
/// <see cref="Encoding"/>, or a fixed list of breakpoints for ROMs that do not store them.
/// What the breakpoints show never falls from one to the next.
/// </summary>
public sealed record Axis(string Label, string? Symbol, int Offset, IReadOnlyList<ushort>? Values, AxisEncoding Encoding = AxisEncoding.Words) {
    /// <summary>Placeholder for parameters that are not tables.</summary>
    public static Axis None { get; } = new("", null, 0, null);

    /// <summary>Displayed breakpoint = stored value x Scale + Bias (the stored value first put through the log scale, if any).</summary>
    public float Scale { get; init; } = 1f;

    public float Bias { get; init; }

    /// <summary>How <see cref="Scale"/> and <see cref="Bias"/> turn a stored breakpoint into what is shown. <see cref="AxisEncoding.LogBytes"/> is always on the log scale.</summary>
    public Conversion Conversion { get; init; } = Conversion.Linear;

    /// <summary>
    /// Bytes from one breakpoint to the next in the ROM, when they are not packed one after the
    /// other: the breakpoints of a curve lie beside its values. Negative when the first
    /// breakpoint shown is the last one stored; <see cref="Offset"/> is then that last one. Zero
    /// for a packed axis.
    /// </summary>
    public int Stride { get; init; }

    /// <summary>For a column axis: how the reading of the manifold pressure sensor becomes a step on it. Null when the definitions do not say, or the ROM does it another way.</summary>
    public MapStep? FromMap { get; init; }

    public static Axis At(string label, int offset, string? symbol = null, AxisEncoding encoding = AxisEncoding.Words) =>
        new(label, symbol, offset, null, encoding);

    public static Axis Fixed(string label, IReadOnlyList<ushort> values) => new(label, null, 0, values);

    /// <summary>Fixed breakpoints are not in the ROM and cannot be edited.</summary>
    public bool IsFixed => Values is not null;

    /// <summary>Bytes one stored breakpoint takes.</summary>
    public int Width => Encoding is AxisEncoding.Words or AxisEncoding.WordsLittleEndian ? 2 : 1;

    /// <summary>Bytes from one stored breakpoint to the next shown: the stride, or the width of a packed one.</summary>
    public int Step => Stride != 0 ? Stride : Width;

    /// <summary>Bytes an axis of <paramref name="n"/> breakpoints occupies in the ROM, counting what lies between them; none when fixed.</summary>
    public int StoredLength(int n) => IsFixed || n == 0 ? 0 : Math.Abs(Step) * (n - 1) + Width;

    /// <summary>The address of the lowest byte an axis of <paramref name="n"/> breakpoints occupies.</summary>
    public int Start(int n) => Stride < 0 ? Offset + Stride * (n - 1) : Offset;

    /// <summary>
    /// Whether what is stored falls from one breakpoint to the next while what is shown rises:
    /// a temperature kept as a sensor reading, a speed kept as a period.
    /// </summary>
    public bool StoredFalls => !IsFixed && Encoding != AxisEncoding.LogBytes && !Conversions.Rises(Conversion, Scale);

    /// <summary>Whether two neighbouring breakpoints may be the same: in a curve, where that makes a step.</summary>
    public bool AllowsRepeats => Stride != 0;

    private Conversion Effective => Encoding == AxisEncoding.LogBytes ? Conversion.Log : Conversion;

    /// <summary>
    /// What a stored value stands for, in display units. Values between two stored ones are
    /// meaningful too: the ECU interpolates between breakpoints in stored units.
    /// </summary>
    public float Display(float stored) => Conversions.Display(Effective, Scale, Bias, stored);

    /// <summary>The stored value that stands for a displayed one: the inverse of <see cref="Display"/>.</summary>
    public float Stored(float display) => (float)(Conversions.Stored(Effective, Scale, Bias, display) ?? 0.0);
}

public sealed record ParamDef {
    public required string Category { get; init; }
    public required string Name { get; init; }

    /// <summary>What the parameter is, in words for someone who has not met it before. Empty when the definition gives none.</summary>
    public string Doc { get; init; } = "";

    /// <summary>Symbol the offset was resolved from, when the definition came from a project.</summary>
    public string? Symbol { get; init; }

    public required int Offset { get; init; }
    public required ParamKind Kind { get; init; }

    /// <summary>
    /// Storage of a table's cells. For a word only the byte order matters: little-endian when
    /// <see cref="CellFormat.U16LittleEndian"/>, big-endian otherwise.
    /// </summary>
    public CellFormat Cell { get; init; } = CellFormat.U8;

    public string Unit { get; init; } = "";

    /// <summary>Displayed value = raw * Scale + Bias (raw already scaled by the column multiplier, if any).</summary>
    public float Scale { get; init; } = 1f;

    public float Bias { get; init; }

    /// <summary>How <see cref="Scale"/> and <see cref="Bias"/> turn what is stored into what is shown.</summary>
    public Conversion Conversion { get; init; } = Conversion.Linear;

    /// <summary>Decimals a single value, or the cells of a table, are written with; null leaves it to the size of the step.</summary>
    public int? Decimals { get; init; }

    /// <summary>
    /// Bytes from one cell of a row to the next in the ROM, when they are not packed one after
    /// the other: the values of a curve lie beside its breakpoints. Negative when the first cell
    /// shown is the last one stored; <see cref="Offset"/> is then that last one. Zero for packed
    /// cells.
    /// </summary>
    public int CellStride { get; init; }

    public Axis RowAxis { get; init; } = Axis.None;
    public Axis ColAxis { get; init; } = Axis.None;

    /// <summary>Per-column multiplier bytes of a table, when the ROM has them.</summary>
    public ColumnMultiplier? Multiplier { get; init; }

    /// <summary>For cam-specific maps: which VTEC state the ECU reads this table in.</summary>
    public bool? Vtec { get; init; }

    /// <summary>
    /// What the cells of each row are multiplied by after scale and bias, one factor per row;
    /// null when every row is shown as it is. A view of a table that depends on the step of its
    /// row (the duty cycle of a fuel table depends on the engine speed) has them.
    /// </summary>
    public IReadOnlyList<float>? RowFactors { get; init; }

    /// <summary>For a fuel table: how its cells become the time the injectors are open. Null for other tables.</summary>
    public InjectorTime? InjectorTime { get; init; }

    /// <summary>What the cells of <paramref name="row"/> are multiplied by after scale and bias.</summary>
    public float RowFactor(int row) => RowFactors is { } factors ? factors[row] : 1f;

    /// <summary>Bytes per table cell.</summary>
    public int CellBytes => Cell == CellFormat.U8 ? 1 : 2;

    public bool LittleEndian => Cell == CellFormat.U16LittleEndian;

    /// <summary>Bytes of data (cells, the two bytes of a word, the one of a byte or a switch).</summary>
    public int Length => Kind switch {
        ParamKind.Table t => t.Rows * t.Cols * CellBytes,
        ParamKind.ByteValue or ParamKind.Switch => 1,
        _ => 2,
    };

    /// <summary>Bytes from one stored cell to the next shown: the stride, or the width of a packed one.</summary>
    public int CellStep => CellStride != 0 ? CellStride : CellBytes;

    public float Display(float raw) => Conversions.Display(Conversion, Scale, Bias, raw);

    /// <summary>
    /// Byte ranges this parameter occupies: its data and, for tables, the axes and column
    /// multipliers stored in the ROM (fixed axes occupy nothing).
    /// </summary>
    public IReadOnlyList<ByteRange> Spans() {
        if (Kind is not ParamKind.Table t) return [new(Offset, Offset + Length)];
        // Cells that are not packed lie a stride apart; the last of them shown may be the first stored.
        var cells = t.Rows * t.Cols;
        var first = CellStride < 0 ? Offset + CellStride * (cells - 1) : Offset;
        var spans = new List<ByteRange>(4) { new(first, first + Math.Abs(CellStep) * (cells - 1) + CellBytes) };
        if (!RowAxis.IsFixed) spans.Add(new(RowAxis.Start(t.Rows), RowAxis.Start(t.Rows) + RowAxis.StoredLength(t.Rows)));
        if (!ColAxis.IsFixed) spans.Add(new(ColAxis.Start(t.Cols), ColAxis.Start(t.Cols) + ColAxis.StoredLength(t.Cols)));
        if (Multiplier is { } m) spans.Add(new(m.Offset, m.Offset + t.Cols));
        return spans;
    }
}
