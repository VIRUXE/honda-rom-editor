namespace HRE.Core;

/// <summary>
/// A setting, which is a single value, as the user reads and writes it: its text, the range it
/// may take, and the byte writes that set it or move it a step. Values are in display units;
/// what is stored is the nearest value that can be stored, inside what the definition allows.
/// A setting is a word or a byte; what it shows rises or falls with what is stored, never both.
/// </summary>
public static class ValueEdit {
    /// <summary>The smallest and the largest stored value the definition allows.</summary>
    public static (int Min, int Max) Limits(ParamDef def) => def.Kind switch {
        ParamKind.Word word => (word.Min, word.Max),
        ParamKind.ByteValue one => (one.Min, one.Max),
        _ => throw new ArgumentOutOfRangeException(nameof(def), "not a single value"),
    };

    /// <summary>Whether the definition lets the value be changed: a setting whose smallest and largest value are the same is fixed.</summary>
    public static bool CanChange(ParamDef def) {
        if (def.Kind is not (ParamKind.Word or ParamKind.ByteValue) || def.Scale == 0f) return false;
        var (min, max) = Limits(def);
        return min != max;
    }

    /// <summary>The value as it is shown.</summary>
    public static float Value(RomImage image, ParamDef def) => def.Display(ParamAccess.Value(image, def));

    /// <summary>The smallest and the largest value the setting can show.</summary>
    public static (float Min, float Max) Range(ParamDef def) {
        var (min, max) = Limits(def);
        var (a, b) = (def.Display(min), def.Display(max));
        return (MathF.Min(a, b), MathF.Max(a, b));
    }

    /// <summary>
    /// The smallest change the setting can take where it stands at <paramref name="raw"/>, as it
    /// is shown. The same everywhere for a linear setting; a speed stored as a period moves in
    /// larger steps the higher it is.
    /// </summary>
    public static float Step(ParamDef def, int raw) {
        if (def.Conversion == Conversion.Linear) return MathF.Abs(def.Scale);
        var (min, max) = Limits(def);
        var next = raw < max ? raw + 1 : raw - 1;
        return next < min ? 0f : MathF.Abs(def.Display(next) - def.Display(raw));
    }

    /// <summary>The smallest change a linear setting can take; for the others, the step at the middle of what they can store.</summary>
    public static float Step(ParamDef def) {
        var (min, max) = Limits(def);
        return Step(def, (min + max) / 2);
    }

    /// <summary>
    /// How many decimals the value is written with: what the definition says, else as few as tell
    /// one step from the next for a linear setting, and none for the others.
    /// </summary>
    public static int Decimals(ParamDef def) =>
        def.Decimals ?? (def.Conversion == Conversion.Linear && Step(def) > 0f ? TableEdit.DecimalsFor(Step(def)) : 0);

    /// <summary>What the setting shows, without its unit.</summary>
    public static string Text(RomImage image, ParamDef def) => TableEdit.Text(Value(image, def), Decimals(def));

    /// <summary>Whether the setting can hold <paramref name="display"/>, give or take half a step.</summary>
    public static bool Fits(ParamDef def, float display) {
        var (min, max) = Limits(def);
        if (def.Conversion == Conversion.Linear) {
            var raw = (display - def.Bias) / (double)def.Scale;
            return raw >= min - 0.5 && raw <= max + 0.5;
        }
        var (least, most) = Range(def);
        var (atLeast, atMost) = def.Display(min) <= def.Display(max) ? (min, max) : (max, min);
        return display >= least - Step(def, atLeast) / 2 && display <= most + Step(def, atMost) / 2;
    }

    /// <summary>What is stored to show <paramref name="display"/>: the nearest value that can be stored, inside what the definition allows.</summary>
    public static int Stored(ParamDef def, float display) {
        var (min, max) = Limits(def);
        if (def.Conversion == Conversion.Linear) {
            return (int)Math.Clamp(Math.Round((display - def.Bias) / (double)def.Scale, MidpointRounding.AwayFromZero), min, max);
        }
        // What is shown rises or falls all the way with what is stored: halve the range down to
        // the two stored values around the wanted one, and take the nearer.
        var rising = def.Display(max) >= def.Display(min);
        var (lo, hi) = (min, max);
        while (hi - lo > 1) {
            var mid = (lo + hi) / 2;
            if (def.Display(mid) <= display == rising) lo = mid;
            else hi = mid;
        }
        return MathF.Abs(def.Display(lo) - display) <= MathF.Abs(def.Display(hi) - display) ? lo : hi;
    }

    /// <summary>The byte writes that set the value to <paramref name="display"/>. None for a fixed value.</summary>
    public static (int Address, byte Value)[] Set(ParamDef def, float display) =>
        CanChange(def) ? ParamAccess.ValueWrites(def, Stored(def, display)) : [];

    /// <summary>
    /// The byte writes that raise (or, with a negative count, lower) the value by
    /// <paramref name="steps"/> of its smallest step. "Raise" is what the user sees: where a
    /// larger stored value shows as a smaller one, the stored value goes down.
    /// </summary>
    public static (int Address, byte Value)[] Move(RomImage image, ParamDef def, int steps) {
        if (!CanChange(def)) return [];
        var (min, max) = Limits(def);
        var falling = def.Display(max) < def.Display(min);
        var raw = ParamAccess.Value(image, def) + (falling ? -steps : steps);
        return ParamAccess.ValueWrites(def, Math.Clamp(raw, min, max));
    }
}
