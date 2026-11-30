using System.Globalization;

namespace HRE.Core;

/// <summary>A cell of a table.</summary>
public readonly record struct CellRef(int Row, int Col);

/// <summary>How a change of several cells at once works on each of them.</summary>
public enum ChangeMode {
    /// <summary>Every cell is set to the amount.</summary>
    Set,

    /// <summary>The amount is added to what every cell shows; a negative amount takes away.</summary>
    Add,

    /// <summary>Every cell changes by the amount, in percent of what it shows.</summary>
    Percent,
}

/// <summary>Which way an interpolation fills the cells between the ends of a selection.</summary>
public enum Interpolation {
    /// <summary>In each row, between its first and its last selected cell.</summary>
    AlongRows,

    /// <summary>In each column, between its first and its last selected cell.</summary>
    AlongColumns,

    /// <summary>From the four corners of the selection, along the rows and the columns at once.</summary>
    Both,
}

/// <summary>
/// The larger step of a kind of table, which Page Up and Page Down take: an amount in what the
/// cells show (ignition in degrees), or a percentage of each cell (fuel).
/// </summary>
public readonly record struct LargeStep(ChangeMode Mode, float Amount, string Words);

/// <summary>
/// What a change of several cells did, after each was rounded to what it can hold. Least and
/// Most are what the cells show after a Set, by how much they changed after an Add, and by how
/// many percent after a Percent (cells that showed zero have no percentage and are left out).
/// </summary>
public readonly record struct ChangeOutcome(int Changed, int AtEnd, float Least, float Most);

/// <summary>
/// Table cells as the user reads and writes them: the text of a cell, the number a text stands
/// for, and the byte writes that set, raise, lower or paste cells. Values are in display units;
/// what is stored is rounded to the nearest step and kept inside what a cell can hold.
/// </summary>
public static class TableEdit {
    /// <summary>More decimals than this tell nothing a tuner can use.</summary>
    private const int MostDecimals = 3;

    private static readonly CultureInfo Format = CultureInfo.InvariantCulture;

    /// <summary>
    /// How many decimals the cells of a table are written with: as few as tell two neighbouring
    /// stored values apart, so that raising a cell by one step always changes what is shown.
    /// </summary>
    public static int Decimals(RomImage image, ParamDef def) {
        if (def.Decimals is { } stated) return stated;
        // Where the steps are not all the same size no count of decimals tells every two apart.
        if (def.Conversion != Conversion.Linear) return 0;
        var table = (ParamKind.Table)def.Kind;
        var step = float.MaxValue;
        for (var col = 0; col < table.Cols; col++) {
            var size = MathF.Abs(def.Scale * ParamAccess.ColumnFactor(image, def, col));
            if (size > 0f) step = MathF.Min(step, size);
        }
        return step == float.MaxValue ? 0 : DecimalsFor(step);
    }

    /// <summary>How many decimals tell two values apart that lie <paramref name="step"/> from each other: three at most.</summary>
    public static int DecimalsFor(float step) {
        for (var decimals = 0; decimals < MostDecimals; decimals++) {
            var scaled = step * MathF.Pow(10f, decimals);
            if (MathF.Abs(scaled - MathF.Round(scaled)) < 0.001f) return decimals;
        }
        return MostDecimals;
    }

    /// <summary>A number with at most <paramref name="decimals"/> decimals, a point as the decimal mark, no trailing zeros.</summary>
    public static string Text(float value, int decimals) {
        var text = Math.Round(value, decimals, MidpointRounding.AwayFromZero).ToString("0." + new string('#', decimals), Format);
        return text == "-0" ? "0" : text;
    }

    /// <summary>What a cell shows.</summary>
    public static string CellText(RomImage image, ParamDef def, int row, int col) =>
        Text(ParamAccess.CellDisplay(image, def, row, col), Decimals(image, def));

    /// <summary>
    /// The number a typed or pasted text stands for; null when it is not a number. A comma is
    /// taken as the decimal mark too: it is what the number pad types on many keyboards.
    /// </summary>
    public static float? Parse(string text) {
        var trimmed = text.Trim();
        if (!trimmed.Contains('.')) trimmed = trimmed.Replace(',', '.');
        return float.TryParse(trimmed, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, Format, out var value) && float.IsFinite(value) ? value : null;
    }

    /// <summary>The smallest and the largest value a cell of column <paramref name="col"/> can show.</summary>
    public static (float Min, float Max) Range(RomImage image, ParamDef def, int col) {
        var factor = ParamAccess.ColumnFactor(image, def, col);
        // A period of zero is no speed: the smallest a reciprocal cell holds is one.
        var (a, b) = (def.Display(def.Conversion == Conversion.Reciprocal ? 1f : 0f), def.Display(ParamAccess.CellMax(def) * factor));
        return (MathF.Min(a, b), MathF.Max(a, b));
    }

    /// <summary>Whether a cell of column <paramref name="col"/> can hold <paramref name="display"/>, give or take half a step.</summary>
    public static bool Fits(RomImage image, ParamDef def, int col, float display) {
        var raw = Stored(image, def, col, display);
        return raw is null || (raw >= -0.5 && raw <= ParamAccess.CellMax(def) + 0.5);
    }

    /// <summary>The byte writes that set every one of <paramref name="cells"/> to <paramref name="display"/>.</summary>
    public static List<(int Address, byte Value)> Set(RomImage image, ParamDef def, IEnumerable<CellRef> cells, float display) {
        var writes = new List<(int, byte)>();
        foreach (var cell in cells) AddSet(writes, image, def, cell, display);
        return writes;
    }

    /// <summary>
    /// The byte writes that add <paramref name="amount"/> to what every one of <paramref name="cells"/>
    /// shows (a negative amount takes away). Each cell lands on the nearest value it can hold.
    /// </summary>
    public static List<(int Address, byte Value)> Add(RomImage image, ParamDef def, IEnumerable<CellRef> cells, float amount) {
        var writes = new List<(int, byte)>();
        foreach (var cell in cells) AddSet(writes, image, def, cell, ParamAccess.CellDisplay(image, def, cell.Row, cell.Col) + amount);
        return writes;
    }

    /// <summary>
    /// The byte writes that change every one of <paramref name="cells"/> by <paramref name="percent"/>
    /// percent of what it shows (a negative percentage takes away). Each cell lands on the nearest value it can hold.
    /// </summary>
    public static List<(int Address, byte Value)> Percent(RomImage image, ParamDef def, IEnumerable<CellRef> cells, float percent) {
        var writes = new List<(int, byte)>();
        foreach (var cell in cells) AddSet(writes, image, def, cell, Target(image, def, cell, ChangeMode.Percent, percent));
        return writes;
    }

    /// <summary>The byte writes of a change of <paramref name="cells"/> in the given way.</summary>
    public static List<(int Address, byte Value)> Change(RomImage image, ParamDef def, IReadOnlyCollection<CellRef> cells, ChangeMode mode, float amount) => mode switch {
        ChangeMode.Set => Set(image, def, cells, amount),
        ChangeMode.Add => Add(image, def, cells, amount),
        ChangeMode.Percent => Percent(image, def, cells, amount),
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    /// <summary>
    /// What a change did to <paramref name="cells"/>, from the image before it to the image after
    /// it: how many cells changed, how many could not go as far as asked because a cell holds no
    /// more (or no less), and the range of what came out once each was rounded to what it can hold.
    /// </summary>
    public static ChangeOutcome Outcome(RomImage before, RomImage after, ParamDef def, IReadOnlyCollection<CellRef> cells, ChangeMode mode, float amount) {
        var (changed, atEnd, least, most) = (0, 0, float.MaxValue, float.MinValue);
        foreach (var cell in cells) {
            var (was, now) = (ParamAccess.CellDisplay(before, def, cell.Row, cell.Col), ParamAccess.CellDisplay(after, def, cell.Row, cell.Col));
            if (ParamAccess.Cell(before, def, cell.Row, cell.Col) != ParamAccess.Cell(after, def, cell.Row, cell.Col)) changed++;
            if (!Fits(before, def, cell.Col, Target(before, def, cell, mode, amount))) atEnd++;
            float? measure = mode switch {
                ChangeMode.Set => now,
                ChangeMode.Add => now - was,
                _ => was == 0f ? null : (now - was) / MathF.Abs(was) * 100f,
            };
            if (measure is { } m) (least, most) = (MathF.Min(least, m), MathF.Max(most, m));
        }
        return least == float.MaxValue ? new ChangeOutcome(changed, atEnd, 0f, 0f) : new ChangeOutcome(changed, atEnd, least, most);
    }

    /// <summary>
    /// The larger step of a table: one degree for ignition, 0.02 for a table in lambda, and two
    /// percent of each cell for fuel and the rest. Temperatures ("°C") are not ignition.
    /// </summary>
    public static LargeStep LargeStepOf(ParamDef def) {
        var unit = def.Unit.Trim();
        if (unit == "°" || unit.Contains("TDC", StringComparison.Ordinal)) return new LargeStep(ChangeMode.Add, 1f, "1 degree");
        if (unit is "λ" || unit.Equals("lambda", StringComparison.OrdinalIgnoreCase)) return new LargeStep(ChangeMode.Add, 0.02f, "0.02 lambda");
        return new LargeStep(ChangeMode.Percent, 2f, "2 percent");
    }

    /// <summary>
    /// The byte writes that raise (<paramref name="direction"/> 1) or lower (-1) every one of
    /// <paramref name="cells"/> by the larger step of the table. A cell moves at least the single
    /// step of <see cref="Step"/>, so a small value still changes by a percentage.
    /// </summary>
    public static List<(int Address, byte Value)> StepLarge(RomImage image, ParamDef def, IEnumerable<CellRef> cells, int direction) {
        var step = LargeStepOf(def);
        var single = Conversions.Rises(def.Conversion, def.Scale) ? direction : -direction;
        var writes = new List<(int, byte)>();
        foreach (var cell in cells) {
            var target = Target(image, def, cell, step.Mode, direction * step.Amount);
            if (Stored(image, def, cell.Col, target) is null) continue;
            var (now, raw) = (ParamAccess.Cell(image, def, cell.Row, cell.Col), Raw(image, def, cell.Col, target));
            if (raw == now) raw = Math.Clamp(now + single, 0, ParamAccess.CellMax(def));
            writes.AddRange(ParamAccess.CellWrites(def, cell.Row, cell.Col, raw));
        }
        return writes;
    }

    /// <summary>
    /// What an interpolation asks each cell between the ends to show, before it is rounded to
    /// what the cell can hold. The ends keep what they show and are left out. Cells are evenly
    /// spaced, as they are drawn: a cell halfway between the ends gets the value halfway between
    /// them. Along the rows, each row of <paramref name="cells"/> with two cells or more runs
    /// from its first selected cell to its last; along the columns the same down each column.
    /// Both ways, the four corners of the rectangle around the cells are the ends, and a cell
    /// takes from each corner as much as it lies near it; for a selection of one row or one
    /// column that is the straight line between its two ends.
    /// </summary>
    public static Dictionary<CellRef, float> InterpolationTargets(RomImage image, ParamDef def, IReadOnlyCollection<CellRef> cells, Interpolation way) {
        var targets = new Dictionary<CellRef, float>();
        float Shown(int row, int col) => ParamAccess.CellDisplay(image, def, row, col);
        static float Between(float from, float to, int at, int first, int last) => from + (to - from) * (at - first) / (last - first);
        if (way == Interpolation.Both) {
            if (cells.Count == 0) return targets;
            var (top, bottom) = (cells.Min(c => c.Row), cells.Max(c => c.Row));
            var (left, right) = (cells.Min(c => c.Col), cells.Max(c => c.Col));
            if (top == bottom && left == right) return targets;
            foreach (var cell in cells) {
                var corner = (cell.Row == top || cell.Row == bottom) && (cell.Col == left || cell.Col == right);
                if (corner) continue;
                // Along the top and the bottom rows first, then down between the two.
                float Edge(int row) => left == right ? Shown(row, left) : Between(Shown(row, left), Shown(row, right), cell.Col, left, right);
                targets[cell] = top == bottom ? Edge(top) : Between(Edge(top), Edge(bottom), cell.Row, top, bottom);
            }
            return targets;
        }
        var rows = way == Interpolation.AlongRows;
        foreach (var line in cells.GroupBy(c => rows ? c.Row : c.Col)) {
            var (first, last) = (line.Min(c => rows ? c.Col : c.Row), line.Max(c => rows ? c.Col : c.Row));
            if (first == last) continue;
            var (from, to) = rows ? (Shown(line.Key, first), Shown(line.Key, last)) : (Shown(first, line.Key), Shown(last, line.Key));
            foreach (var cell in line) {
                var at = rows ? cell.Col : cell.Row;
                if (at != first && at != last) targets[cell] = Between(from, to, at, first, last);
            }
        }
        return targets;
    }

    /// <summary>The byte writes of an interpolation of <paramref name="cells"/> (see <see cref="InterpolationTargets"/>).</summary>
    public static List<(int Address, byte Value)> Interpolate(RomImage image, ParamDef def, IReadOnlyCollection<CellRef> cells, Interpolation way) {
        var writes = new List<(int, byte)>();
        foreach (var (cell, target) in InterpolationTargets(image, def, cells, way)) AddSet(writes, image, def, cell, target);
        return writes;
    }

    /// <summary>What a cell of column <paramref name="col"/> shows once it is set to <paramref name="display"/>: the nearest value it can hold.</summary>
    public static float Nearest(RomImage image, ParamDef def, int col, float display) =>
        def.Display(Raw(image, def, col, display) * ParamAccess.ColumnFactor(image, def, col));

    /// <summary>
    /// The byte writes that raise (or, with a negative count, lower) every one of
    /// <paramref name="cells"/> by <paramref name="steps"/> of the smallest step it can take.
    /// "Raise" is what the user sees: with a negative scale the stored value goes down.
    /// </summary>
    public static List<(int Address, byte Value)> Step(RomImage image, ParamDef def, IEnumerable<CellRef> cells, int steps) {
        var writes = new List<(int, byte)>();
        var direction = Conversions.Rises(def.Conversion, def.Scale) ? steps : -steps;
        foreach (var cell in cells) {
            writes.AddRange(ParamAccess.CellWrites(def, cell.Row, cell.Col, ParamAccess.Cell(image, def, cell.Row, cell.Col) + direction));
        }
        return writes;
    }

    /// <summary>
    /// The cells as text for the clipboard: the rectangle around them, one line per row, values
    /// separated by tabs, as spreadsheets and the tuning programs exchange them. A cell of the
    /// rectangle that is not among <paramref name="cells"/> is left empty.
    /// </summary>
    public static string CopyText(RomImage image, ParamDef def, IReadOnlyCollection<CellRef> cells) {
        if (cells.Count == 0) return "";
        var chosen = cells.ToHashSet();
        var (top, bottom) = (cells.Min(c => c.Row), cells.Max(c => c.Row));
        var (left, right) = (cells.Min(c => c.Col), cells.Max(c => c.Col));
        var decimals = Decimals(image, def);
        var lines = new List<string>();
        for (var row = top; row <= bottom; row++) {
            var values = new List<string>();
            for (var col = left; col <= right; col++) {
                values.Add(chosen.Contains(new CellRef(row, col)) ? Text(ParamAccess.CellDisplay(image, def, row, col), decimals) : "");
            }
            lines.Add(string.Join('\t', values));
        }
        return string.Join("\r\n", lines);
    }

    /// <summary>
    /// The byte writes that paste clipboard text. A single number goes into every one of
    /// <paramref name="cells"/>. A block of numbers is laid down from <paramref name="cells"/>'
    /// top left corner; what falls outside the table, and what is not a number, is left out.
    /// <c>Count</c> is how many cells were given a value.
    /// </summary>
    public static (List<(int Address, byte Value)> Writes, int Count) Paste(RomImage image, ParamDef def, IReadOnlyCollection<CellRef> cells, string text) {
        var writes = new List<(int, byte)>();
        if (cells.Count == 0) return (writes, 0);
        var table = (ParamKind.Table)def.Kind;
        var block = text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n').Select(line => line.Split('\t').Select(Parse).ToArray()).ToArray();
        if (block is [[{ } single]]) {
            foreach (var cell in cells) AddSet(writes, image, def, cell, single);
            return (writes, cells.Count);
        }
        var (top, left) = (cells.Min(c => c.Row), cells.Min(c => c.Col));
        var count = 0;
        for (var r = 0; r < block.Length && top + r < table.Rows; r++) {
            for (var c = 0; c < block[r].Length && left + c < table.Cols; c++) {
                if (block[r][c] is not { } value) continue;
                AddSet(writes, image, def, new CellRef(top + r, left + c), value);
                count++;
            }
        }
        return (writes, count);
    }

    /// <summary>
    /// What a change asks a cell to show, before it is rounded to what the cell can hold. A
    /// percentage is of the size of the value, so that plus is up for a negative value too.
    /// </summary>
    private static float Target(RomImage image, ParamDef def, CellRef cell, ChangeMode mode, float amount) {
        var shown = ParamAccess.CellDisplay(image, def, cell.Row, cell.Col);
        return mode switch {
            ChangeMode.Set => amount,
            ChangeMode.Add => shown + amount,
            _ => shown + MathF.Abs(shown) * amount / 100f,
        };
    }

    /// <summary>What a cell would have to store to show <paramref name="display"/>, unrounded; null when nothing it stores changes what it shows.</summary>
    private static double? Stored(RomImage image, ParamDef def, int col, float display) {
        var factor = ParamAccess.ColumnFactor(image, def, col);
        return factor == 0f ? null : Conversions.Stored(def.Conversion, def.Scale, def.Bias, display) / factor;
    }

    /// <summary>What a cell stores to show <paramref name="display"/> as nearly as it can; zero when nothing it stores changes what it shows.</summary>
    private static int Raw(RomImage image, ParamDef def, int col, float display) =>
        Stored(image, def, col, display) is { } stored ? (int)Math.Clamp(Math.Round(stored, MidpointRounding.AwayFromZero), 0, ParamAccess.CellMax(def)) : 0;

    private static void AddSet(List<(int, byte)> writes, RomImage image, ParamDef def, CellRef cell, float display) {
        if (Stored(image, def, cell.Col, display) is null) return;
        writes.AddRange(ParamAccess.CellWrites(def, cell.Row, cell.Col, Raw(image, def, cell.Col, display)));
    }
}
