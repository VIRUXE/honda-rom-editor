namespace HRE.Core;

/// <summary>Reads parameters and axes out of a ROM image, and produces the byte writes that change them.</summary>
public static class ParamAccess {
    /// <summary>Whether every byte the parameter occupies lies inside the image.</summary>
    public static bool Contains(RomImage image, ParamDef def) {
        foreach (var span in def.Spans())
            if (span.Start < 0 || span.End > image.Length) return false;
        return true;
    }

    /// <summary>Raw cell of a table.</summary>
    public static int Cell(RomImage image, ParamDef def, int row, int col) {
        var at = CellAddress(def, row, col);
        return def.Cell == CellFormat.U8 ? image[at] : Word(image, at, def.LittleEndian);
    }

    /// <summary>Largest raw value a cell of the table can hold.</summary>
    public static int CellMax(ParamDef def) => def.Cell == CellFormat.U8 ? byte.MaxValue : ushort.MaxValue;

    /// <summary>The byte writes that store <paramref name="value"/> in a table cell, clamped to what the cell can hold.</summary>
    public static (int Address, byte Value)[] CellWrites(ParamDef def, int row, int col, int value) {
        var at = CellAddress(def, row, col);
        var raw = Math.Clamp(value, 0, CellMax(def));
        return def.Cell == CellFormat.U8 ? [(at, (byte)raw)] : WordWrites(at, (ushort)raw, def.LittleEndian);
    }

    /// <summary>
    /// What a cell of column <paramref name="col"/> is multiplied by before scale and bias: 1 for a
    /// table without column multipliers.
    /// </summary>
    public static float ColumnFactor(RomImage image, ParamDef def, int col) {
        if (def.Multiplier is not { } m) return 1f;
        var raw = image[m.Offset + col];
        return m.Kind == MultiplierKind.Linear ? raw : MathF.Pow(2f, raw);
    }

    /// <summary>A table cell in display units.</summary>
    public static float CellDisplay(RomImage image, ParamDef def, int row, int col) =>
        def.Display(Cell(image, def, row, col) * ColumnFactor(image, def, col)) * def.RowFactor(row);

    /// <summary>The raw value of a word parameter.</summary>
    public static ushort Word(RomImage image, ParamDef def) => Word(image, def.Offset, def.LittleEndian);

    /// <summary>The two byte writes that store a word parameter.</summary>
    public static (int Address, byte Value)[] WordWrites(ParamDef def, ushort value) => WordWrites(def.Offset, value, def.LittleEndian);

    /// <summary>The raw value of a single value: a word or a byte.</summary>
    public static int Value(RomImage image, ParamDef def) => def.Kind is ParamKind.ByteValue ? image[def.Offset] : Word(image, def);

    /// <summary>The byte writes that store a single value: a word or a byte.</summary>
    public static (int Address, byte Value)[] ValueWrites(ParamDef def, int value) =>
        def.Kind is ParamKind.ByteValue ? [(def.Offset, (byte)value)] : WordWrites(def, (ushort)value);

    /// <summary>Whether a switch is on.</summary>
    public static bool IsOn(RomImage image, ParamDef def) => (image[def.Offset] & ((ParamKind.Switch)def.Kind).Mask) != 0;

    /// <summary>The byte write that turns a switch on or off, leaving the other bits of its byte alone.</summary>
    public static (int Address, byte Value)[] SwitchWrites(RomImage image, ParamDef def, bool on) {
        var mask = ((ParamKind.Switch)def.Kind).Mask;
        return [(def.Offset, (byte)(on ? image[def.Offset] | mask : image[def.Offset] & ~mask))];
    }

    /// <summary>The largest value a single-byte breakpoint holds: a stored zero after the first breakpoint.</summary>
    private const int ByteAxisEnd = 256;

    /// <summary>Breakpoint <paramref name="i"/> of an axis, as stored.</summary>
    public static ushort AxisValue(RomImage image, Axis axis, int i) {
        if (axis.Values is { } values) return values[i];
        var at = axis.Offset + axis.Step * i;
        switch (axis.Encoding) {
            case AxisEncoding.Words:
                return image.Word(at);
            case AxisEncoding.WordsLittleEndian:
                return Word(image, at, littleEndian: true);
            case AxisEncoding.PlainBytes:
                return image[at];
            case AxisEncoding.Bytes or AxisEncoding.LogBytes:
                var stored = image[at];
                return stored == 0 && i > 0 ? (ushort)ByteAxisEnd : stored;
            default:
                var sum = 0;
                for (var k = 0; k <= i; k++) sum += image[axis.Offset + k];
                return (ushort)Math.Min(sum, ushort.MaxValue);
        }
    }

    /// <summary>All <paramref name="n"/> breakpoints of an axis, as stored.</summary>
    public static float[] AxisStoredValues(RomImage image, Axis axis, int n) {
        var values = new float[n];
        for (var i = 0; i < n; i++) values[i] = AxisValue(image, axis, i);
        return values;
    }

    /// <summary>All <paramref name="n"/> breakpoints of an axis, in display units.</summary>
    public static float[] AxisValues(RomImage image, Axis axis, int n) {
        var values = new float[n];
        for (var i = 0; i < n; i++) values[i] = axis.Display(AxisValue(image, axis, i));
        return values;
    }

    /// <summary>
    /// The value to store for breakpoint <paramref name="i"/> of an <paramref name="n"/>-point axis
    /// when the user asks for <paramref name="wanted"/> (both as stored): kept between its
    /// neighbours so that what the axis shows keeps rising, and to what the encoding can hold.
    /// The breakpoints of a curve may equal a neighbour, which makes a step; the others stay
    /// strictly between. With delta bytes each step still fits one byte; with single bytes only
    /// the last breakpoint can be 256. A fixed axis keeps its current value.
    /// </summary>
    public static ushort ClampAxisValue(RomImage image, Axis axis, int n, int i, ushort wanted) {
        var current = AxisValue(image, axis, i);
        if (axis.IsFixed) return current;
        int? before = i > 0 ? AxisValue(image, axis, i - 1) : null;
        int? after = i + 1 < n ? AxisValue(image, axis, i + 1) : null;
        // Where what is stored falls while what is shown rises, the neighbour shown before holds the larger number.
        var (below, above) = axis.StoredFalls ? (after, before) : (before, after);
        var gap = axis.AllowsRepeats ? 0 : 1;
        var most = axis.Width == 2 || axis.Encoding == AxisEncoding.DeltaBytes ? ushort.MaxValue : byte.MaxValue;
        var lo = below is { } p ? Math.Min(p + gap, most) : 0;
        var hi = above is { } q ? Math.Max(q - gap, 0) : most;
        switch (axis.Encoding) {
            case AxisEncoding.DeltaBytes:
                hi = Math.Min(above is { } next ? next - 1 : ushort.MaxValue, (before ?? 0) + byte.MaxValue);
                if (after is { } following) lo = Math.Max(lo, following - byte.MaxValue);
                break;
            case AxisEncoding.Bytes or AxisEncoding.LogBytes:
                // A stored zero means 256 everywhere but in the first breakpoint.
                hi = Math.Min(above is { } upper ? upper - 1 : ByteAxisEnd, i > 0 ? ByteAxisEnd : byte.MaxValue);
                break;
        }
        return lo <= hi ? (ushort)Math.Clamp(wanted, lo, hi) : current;
    }

    /// <summary>
    /// The byte writes that set breakpoint <paramref name="i"/> of an <paramref name="n"/>-point
    /// axis to <paramref name="wanted"/> (as stored), clamped as <see cref="ClampAxisValue"/> does.
    /// The other breakpoints keep their values: with delta bytes the following step is adjusted
    /// to match. A fixed axis has no writes.
    /// </summary>
    public static (int Address, byte Value)[] AxisWrites(RomImage image, Axis axis, int n, int i, ushort wanted) {
        if (axis.IsFixed) return [];
        var value = ClampAxisValue(image, axis, n, i, wanted);
        var at = axis.Offset + axis.Step * i;
        switch (axis.Encoding) {
            case AxisEncoding.Words:
                return WordWrites(at, value);
            case AxisEncoding.WordsLittleEndian:
                return WordWrites(at, value, littleEndian: true);
            case AxisEncoding.DeltaBytes:
                var prev = i > 0 ? AxisValue(image, axis, i - 1) : 0;
                var own = (axis.Offset + i, (byte)(value - prev));
                return i + 1 < n ? [own, (axis.Offset + i + 1, (byte)(AxisValue(image, axis, i + 1) - value))] : [own];
            default:
                // 256 is stored as zero.
                return [(at, (byte)value)];
        }
    }

    /// <summary>The two byte writes that store a 16-bit word, big-endian unless stated.</summary>
    public static (int Address, byte Value)[] WordWrites(int offset, ushort value, bool littleEndian = false) => littleEndian
        ? [(offset, (byte)value), (offset + 1, (byte)(value >> 8))]
        : [(offset, (byte)(value >> 8)), (offset + 1, (byte)value)];

    private static int CellAddress(ParamDef def, int row, int col) {
        var table = (ParamKind.Table)def.Kind;
        return def.Offset + (row * table.Cols + col) * def.CellStep;
    }

    private static ushort Word(RomImage image, int at, bool littleEndian) =>
        littleEndian ? (ushort)(image[at + 1] << 8 | image[at]) : image.Word(at);
}
