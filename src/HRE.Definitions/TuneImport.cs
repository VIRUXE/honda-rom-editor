using HRE.Core;

namespace HRE.Definitions;

/// <summary>Why a table or setting of a ROM is not carried over into a tune.</summary>
public abstract record ImportRefusal {
    /// <summary>The name occurs more than once, in the ROM or else in the program, so which one is meant is not known.</summary>
    public sealed record TwoOfOneName(bool InRom) : ImportRefusal;

    /// <summary>A table on one side and a single value on the other.</summary>
    public sealed record AnotherKind : ImportRefusal;

    /// <summary>A table of other rows or columns than the program's.</summary>
    public sealed record AnotherSize(int Rows, int Cols, int ProgramRows, int ProgramCols) : ImportRefusal;

    /// <summary>Its numbers are stored another way: another width, scale, unit, cam or multipliers.</summary>
    public sealed record AnotherForm : ImportRefusal;

    /// <summary>A curve on either side.</summary>
    public sealed record Curve : ImportRefusal;

    /// <summary>The steps of its rows or columns are stored another way, or stand for something else.</summary>
    public sealed record AnotherSteps(string Label) : ImportRefusal;

    /// <summary>The steps are not in the ROM on one side, or the program gives its own no symbol, so they cannot be compared or changed.</summary>
    public sealed record StepsNotKept(string Label) : ImportRefusal;

    /// <summary>The program gives the multipliers of the table's columns no symbol, so a tune cannot change them, and the ROM's differ.</summary>
    public sealed record MultipliersNotKept : ImportRefusal;

    /// <summary>
    /// In the program it shares bytes (its steps, as a rule) with <paramref name="Other"/>, which is
    /// not carried over or holds other values there in the ROM.
    /// </summary>
    public sealed record SharedWith(string Other) : ImportRefusal;

    /// <summary>The ROM's value, as shown, and the least and the most the program allows.</summary>
    public sealed record OutOfRange(float Value, float Least, float Most, string Unit) : ImportRefusal;

    /// <summary>The program does not let the value be changed, and the ROM holds another.</summary>
    public sealed record Fixed : ImportRefusal;
}

/// <summary>
/// One table or setting that both the ROM and the program have, by name: carried over, or not and
/// why. <see cref="Values"/> is the cells of a table, 1 for a single value or a switch;
/// <see cref="Changed"/> how many of them differ from the program's (a cell differs when its
/// stored bytes or the multiplier of its column do); <see cref="ChangedSteps"/> how many steps of
/// its rows and columns differ. All three are 0 for one that is not carried over.
/// </summary>
public sealed record ImportItem(string Name, string Category, ImportRefusal? Refusal, int Values, int Changed, int ChangedSteps) {
    public bool Carried => Refusal is null;
}

/// <summary>
/// What of a ROM carries over into a tune on a program: the changed values, one
/// <see cref="ImportItem"/> for each name both have, in the program's order, the ROM's parameters
/// whose name the program lacks and the program's whose name the ROM lacks.
/// </summary>
public sealed record TuneImport(Overlay Overlay, IReadOnlyList<ImportItem> Items, IReadOnlyList<ParamDef> NotInProgram, IReadOnlyList<ParamDef> NotInRom);

public static class TuneImports {
    /// <summary>
    /// Pairs the tables and settings of a ROM with those of a program by name, and copies the
    /// stored bytes of every pair that is kept the same way on both sides. Nothing is converted,
    /// rounded or compared with a tolerance: a pair is carried over, or refused with its reason.
    /// <list type="bullet">
    /// <item><paramref name="romDefs"/> are the parameters the ROM's definition pack resolved on
    /// <paramref name="rom"/>; <paramref name="programDefs"/> those of the program's definitions on
    /// <paramref name="program"/>, the program as assembled with nothing changed. Every parameter
    /// of the program has a symbol.</item>
    /// <item>A name that occurs more than once on either side is refused.</item>
    /// <item>Two tables are carried over when neither is a curve and they have the same rows and
    /// columns, the same cell width, scale, bias, conversion, unit and cam, multipliers of the same
    /// kind or none, and steps that are stored on both sides in the same encoding with the same
    /// label, scale, bias and conversion (or are the same fixed list on both). Steps and
    /// multipliers the program gives no symbol must hold the same bytes: a tune changes a place
    /// only by its symbol.</item>
    /// <item>Two single values are carried over when they have the same width, byte order, scale,
    /// bias, conversion and unit, and the ROM's stored value is inside what the program allows.
    /// A switch takes only the bits of its mask.</item>
    /// <item>Bytes two parameters of the program share: a pair that would change such a byte is
    /// refused when the other parameter is not carried over with the same byte.</item>
    /// <item>Every byte of what is carried over that differs from the program's is one edit, under
    /// the symbol of its part (cells, steps, multipliers), sorted, none twice.</item>
    /// </list>
    /// </summary>
    public static TuneImport Plan(RomImage rom, IReadOnlyList<ParamDef> romDefs, RomImage program, IReadOnlyList<ParamDef> programDefs) {
        foreach (var def in programDefs) {
            if (def.Symbol is null) throw new ArgumentException($"{def.Name} of the program has no symbol", nameof(programDefs));
            if (!ParamAccess.Contains(program, def)) throw new ArgumentException($"{def.Name} of the program does not lie inside its image", nameof(programDefs));
        }
        foreach (var def in romDefs) {
            if (!ParamAccess.Contains(rom, def)) throw new ArgumentException($"{def.Name} of the ROM does not lie inside its image", nameof(romDefs));
        }

        var inRom = romDefs.ToLookup(d => d.Name, StringComparer.Ordinal);
        var inProgram = programDefs.ToLookup(d => d.Name, StringComparer.Ordinal);
        var pairs = new List<Pair>();
        foreach (var name in programDefs.Select(d => d.Name).Distinct(StringComparer.Ordinal)) {
            if (!inRom.Contains(name)) continue;
            var mine = inProgram[name].ToList();
            var theirs = inRom[name].ToList();
            var pair = new Pair(mine[0], theirs[0]);
            pair.Refusal = theirs.Count > 1 ? new ImportRefusal.TwoOfOneName(InRom: true)
                : mine.Count > 1 ? new ImportRefusal.TwoOfOneName(InRom: false)
                : Compare(rom, theirs[0], program, mine[0], pair.Parts);
            pairs.Add(pair);
        }

        RefuseWhatSharesBytes(rom, program, programDefs, pairs);

        // The program with everything carried over written into it; a switch brings only its bits.
        var planned = program.ToArray();
        foreach (var part in pairs.Where(p => p.Carried).SelectMany(p => p.Parts)) {
            for (var i = 0; i < part.Length; i++) {
                planned[part.ProgramAt + i] = (byte)(planned[part.ProgramAt + i] & ~part.Mask | rom[part.RomAt + i] & part.Mask);
            }
        }
        var edits = new List<OverlayEdit>();
        var written = new HashSet<int>();
        foreach (var part in pairs.Where(p => p.Carried).SelectMany(p => p.Parts)) {
            for (var i = 0; i < part.Length; i++) {
                var at = part.ProgramAt + i;
                if (planned[at] == program[at] || part.Symbol is null || !written.Add(at)) continue;
                edits.Add(new OverlayEdit(part.Symbol, (uint)(at - part.SymbolAt), planned[at]));
            }
        }

        return new TuneImport(
            OverlayOps.Sorted(new Overlay(edits)),
            [.. pairs.Select(p => Item(p, program, planned))],
            [.. romDefs.Where(d => !inProgram.Contains(d.Name))],
            [.. programDefs.Where(d => !inRom.Contains(d.Name))]);
    }

    /// <summary>A parameter of the program and the one of the same name in the ROM, the bytes it would bring, and why it brings none.</summary>
    private sealed class Pair(ParamDef program, ParamDef rom) {
        public ParamDef Program { get; } = program;
        public ParamDef Rom { get; } = rom;
        public List<Part> Parts { get; } = [];
        public ImportRefusal? Refusal { get; set; }
        public bool Carried => Refusal is null;
    }

    /// <summary>
    /// A run of bytes of a pair: where it lies in the program and in the ROM, and the symbol an edit
    /// of it is written under, with the address that symbol stands for. A run without a symbol holds
    /// the same bytes on both sides. Of each byte only the bits of <see cref="Mask"/> are the pair's.
    /// </summary>
    private readonly record struct Part(string? Symbol, int SymbolAt, int ProgramAt, int RomAt, int Length, byte Mask = byte.MaxValue);

    /// <summary>Why the pair is not carried over, or null with its bytes added to <paramref name="parts"/>.</summary>
    private static ImportRefusal? Compare(RomImage rom, ParamDef theirs, RomImage program, ParamDef mine, List<Part> parts) {
        if (mine.Kind is ParamKind.Table table) {
            if (theirs.Kind is not ParamKind.Table theirTable) return new ImportRefusal.AnotherKind();
            if (IsCurve(mine) || IsCurve(theirs)) return new ImportRefusal.Curve();
            if (theirTable != table) return new ImportRefusal.AnotherSize(theirTable.Rows, theirTable.Cols, table.Rows, table.Cols);
            if (mine.Cell != theirs.Cell || !ShownAlike(mine, theirs) || mine.Vtec != theirs.Vtec || mine.Multiplier?.Kind != theirs.Multiplier?.Kind) return new ImportRefusal.AnotherForm();

            var found = new List<Part> { new(mine.Symbol, mine.Offset, mine.Offset, theirs.Offset, mine.Length) };
            if (Steps(rom, theirs.RowAxis, program, mine.RowAxis, table.Rows, found) is { } rows) return rows;
            if (Steps(rom, theirs.ColAxis, program, mine.ColAxis, table.Cols, found) is { } cols) return cols;
            if (mine.Multiplier is { } multiplier) {
                // Multipliers without a symbol of their own cannot be changed by a tune: the build tracks no change of them.
                if (multiplier.Symbol is null && !rom.Bytes.Slice(theirs.Multiplier!.Offset, table.Cols).SequenceEqual(program.Bytes.Slice(multiplier.Offset, table.Cols))) {
                    return new ImportRefusal.MultipliersNotKept();
                }
                found.Add(new Part(multiplier.Symbol, multiplier.Offset, multiplier.Offset, theirs.Multiplier!.Offset, table.Cols));
            }
            parts.AddRange(found);
            return null;
        }
        if (theirs.Kind is ParamKind.Table) return new ImportRefusal.AnotherKind();

        switch (mine.Kind, theirs.Kind) {
            case (ParamKind.Switch mask, ParamKind.Switch theirMask) when mask.Mask == theirMask.Mask:
                parts.Add(new Part(mine.Symbol, mine.Offset, mine.Offset, theirs.Offset, 1, mask.Mask));
                return null;
            case (ParamKind.Word word, ParamKind.Word) when mine.LittleEndian == theirs.LittleEndian && ShownAlike(mine, theirs):
                return Value(word.Min, word.Max);
            case (ParamKind.ByteValue one, ParamKind.ByteValue) when ShownAlike(mine, theirs):
                return Value(one.Min, one.Max);
            default:
                return new ImportRefusal.AnotherForm();
        }

        ImportRefusal? Value(int least, int most) {
            var stored = ParamAccess.Value(rom, theirs);
            if (stored < least || stored > most) {
                if (least == most) return new ImportRefusal.Fixed();
                var (a, b) = (mine.Display(least), mine.Display(most));
                return new ImportRefusal.OutOfRange(mine.Display(stored), MathF.Min(a, b), MathF.Max(a, b), mine.Unit);
            }
            parts.Add(new Part(mine.Symbol, mine.Offset, mine.Offset, theirs.Offset, mine.Length));
            return null;
        }
    }

    private static bool IsCurve(ParamDef def) => def.CellStride != 0 || def.RowAxis.Stride != 0 || def.ColAxis.Stride != 0;

    /// <summary>Whether what is stored is shown the same way: the same scale, bias, conversion and unit, to the last digit.</summary>
    private static bool ShownAlike(ParamDef a, ParamDef b) =>
        a.Scale == b.Scale && a.Bias == b.Bias && a.Conversion == b.Conversion && a.Unit == b.Unit;

    /// <summary>Why the steps of one side of a table keep it from being carried over, or null with their bytes added to <paramref name="parts"/>.</summary>
    private static ImportRefusal? Steps(RomImage rom, Axis theirs, RomImage program, Axis mine, int count, List<Part> parts) {
        if (mine.IsFixed || theirs.IsFixed) {
            // Steps that are not in the ROM can only be the same list.
            return mine.Label == theirs.Label && mine.Values is { } a && theirs.Values is { } b && a.SequenceEqual(b) ? null : new ImportRefusal.StepsNotKept(mine.Label);
        }
        if (mine.Label != theirs.Label || mine.Encoding != theirs.Encoding || mine.Scale != theirs.Scale || mine.Bias != theirs.Bias || mine.Conversion != theirs.Conversion) {
            return new ImportRefusal.AnotherSteps(mine.Label);
        }
        var length = mine.StoredLength(count);
        if (mine.Symbol is null && !rom.Bytes.Slice(theirs.Offset, length).SequenceEqual(program.Bytes.Slice(mine.Offset, length))) {
            return new ImportRefusal.StepsNotKept(mine.Label);
        }
        parts.Add(new Part(mine.Symbol, mine.Offset, mine.Offset, theirs.Offset, length));
        return null;
    }

    /// <summary>
    /// Refuses every pair that would change a byte another parameter of the program reads too,
    /// unless that parameter is carried over as well and brings the same byte. A refusal can make
    /// another, so this is repeated until a round refuses nothing. Within a round every pair is
    /// judged against the pairs that stood at its start, so two that disagree are both refused.
    /// </summary>
    private static void RefuseWhatSharesBytes(RomImage rom, RomImage program, IReadOnlyList<ParamDef> programDefs, List<Pair> pairs) {
        var readers = programDefs.Select(d => (Def: d, Spans: d.Spans(), Mask: d.Kind is ParamKind.Switch s ? s.Mask : byte.MaxValue)).ToList();
        while (true) {
            var standing = pairs.Where(p => p.Carried).ToList();
            var carried = standing.Select(p => p.Program).ToHashSet(ReferenceEqualityComparer.Instance);
            var wanted = new Dictionary<int, List<(Pair Pair, byte Value, byte Mask)>>();
            foreach (var pair in standing) {
                foreach (var part in pair.Parts) {
                    for (var i = 0; i < part.Length; i++) {
                        if (!wanted.TryGetValue(part.ProgramAt + i, out var list)) wanted[part.ProgramAt + i] = list = [];
                        list.Add((pair, rom[part.RomAt + i], part.Mask));
                    }
                }
            }

            var refused = new List<(Pair Pair, string Other)>();
            foreach (var pair in standing) {
                if (Other(pair) is { } other) refused.Add((pair, other));
            }
            if (refused.Count == 0) return;
            foreach (var (pair, other) in refused) pair.Refusal = new ImportRefusal.SharedWith(other);

            string? Other(Pair pair) {
                foreach (var part in pair.Parts) {
                    for (var i = 0; i < part.Length; i++) {
                        var at = part.ProgramAt + i;
                        var value = rom[part.RomAt + i];
                        foreach (var (theirs, theirValue, theirMask) in wanted[at]) {
                            if (!ReferenceEquals(theirs, pair) && ((value ^ theirValue) & part.Mask & theirMask) != 0) return theirs.Program.Name;
                        }
                        var changed = (value ^ program[at]) & part.Mask;
                        if (changed == 0) continue;
                        foreach (var (def, spans, mask) in readers) {
                            if (ReferenceEquals(def, pair.Program) || (changed & mask) == 0 || carried.Contains(def)) continue;
                            if (spans.Any(s => s.Contains(at))) return def.Name;
                        }
                    }
                }
                return null;
            }
        }
    }

    private static ImportItem Item(Pair pair, RomImage program, byte[] planned) {
        var def = pair.Program;
        if (pair.Refusal is { } refusal) return new ImportItem(def.Name, def.Category, refusal, 0, 0, 0);
        if (def.Kind is not ParamKind.Table table) {
            var mask = def.Kind is ParamKind.Switch s ? s.Mask : byte.MaxValue;
            var differs = Enumerable.Range(def.Offset, def.Length).Any(at => ((planned[at] ^ program[at]) & mask) != 0);
            return new ImportItem(def.Name, def.Category, null, 1, differs ? 1 : 0, 0);
        }

        var changed = 0;
        for (var cell = 0; cell < table.Rows * table.Cols; cell++) {
            var column = cell % table.Cols;
            if (Differs(def.Offset + cell * def.CellBytes, def.CellBytes) || (def.Multiplier is { } m && Differs(m.Offset + column, 1))) changed++;
        }
        return new ImportItem(def.Name, def.Category, null, table.Rows * table.Cols, changed, ChangedSteps(def.RowAxis, table.Rows) + ChangedSteps(def.ColAxis, table.Cols));

        bool Differs(int at, int length) => !planned.AsSpan(at, length).SequenceEqual(program.Bytes.Slice(at, length));

        int ChangedSteps(Axis axis, int count) => axis.IsFixed ? 0 : Enumerable.Range(0, count).Count(i => Differs(axis.Offset + i * axis.Width, axis.Width));
    }
}
