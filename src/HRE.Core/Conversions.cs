namespace HRE.Core;

/// <summary>How a stored number becomes the one that is shown.</summary>
public enum Conversion {
    /// <summary>stored x scale + bias.</summary>
    Linear,

    /// <summary>scale / stored + bias: a period shown as a speed. A stored zero has no meaning and shows as the bias.</summary>
    Reciprocal,

    /// <summary>
    /// scale x 2^(stored / 64) x (1 + (stored % 64) / 64) + bias: the scale that doubles every 64
    /// steps and is linear in between, as <see cref="AxisEncoding.LogBytes"/>.
    /// </summary>
    Log,

    /// <summary>
    /// The reading of a coolant or intake-air temperature sensor as degrees Celsius, x scale + bias.
    /// A higher reading is a colder sensor.
    /// </summary>
    Temperature,
}

/// <summary>The arithmetic of each <see cref="Conversion"/>, both ways.</summary>
public static class Conversions {
    /// <summary>Steps of the <see cref="Conversion.Log"/> scale per doubling.</summary>
    private const int StepsPerOctave = 64;

    /// <summary>The largest reading the temperature sensor curve is meant for: one byte.</summary>
    private const double LargestReading = byte.MaxValue;

    /// <summary>
    /// The sensor curve of <see cref="Conversion.Temperature"/>: a polynomial in reading / 100,
    /// highest power first, as published in the honda-obd1-rom-research repository. It falls all
    /// the way from reading 0 to reading 255.
    /// </summary>
    private static readonly double[] TemperatureCurve = [2.5474417, -23.508627, 91.6174199, -200.752967, 262.461268, -229.269735, 140.961092];

    /// <summary>What a stored value stands for. Values between two stored ones are meaningful too.</summary>
    public static float Display(Conversion conversion, float scale, float bias, float stored) {
        switch (conversion) {
            case Conversion.Reciprocal:
                return stored == 0f ? bias : scale / stored + bias;
            case Conversion.Log:
                var octave = MathF.Floor(stored / StepsPerOctave);
                return MathF.Pow(2f, octave) * (1f + (stored - octave * StepsPerOctave) / StepsPerOctave) * scale + bias;
            case Conversion.Temperature:
                return (float)Celsius(stored) * scale + bias;
            default:
                return stored * scale + bias;
        }
    }

    /// <summary>
    /// The stored value that stands for a displayed one, unrounded: the inverse of
    /// <see cref="Display"/>. Null when nothing that is stored shows as it (a scale of zero).
    /// </summary>
    public static double? Stored(Conversion conversion, float scale, float bias, float display) {
        if (scale == 0f) return null;
        var value = (display - bias) / (double)scale;
        switch (conversion) {
            case Conversion.Reciprocal:
                // A speed of nothing is a period without end.
                return value == 0.0 ? double.MaxValue : 1.0 / value;
            case Conversion.Log:
                // Below the first octave the scale carries on as the first octave's line.
                var octave = value > 1.0 ? Math.Floor(Math.Log2(value)) : 0.0;
                return StepsPerOctave * (octave + value / Math.Pow(2.0, octave) - 1.0);
            case Conversion.Temperature:
                // The curve falls all the way: halve the readings down to the one that gives the temperature.
                if (value >= Celsius(0.0)) return 0.0;
                if (value <= Celsius(LargestReading)) return LargestReading;
                var (lo, hi) = (0.0, LargestReading);
                for (var i = 0; i < 40; i++) {
                    var mid = (lo + hi) / 2.0;
                    if (Celsius(mid) > value) lo = mid;
                    else hi = mid;
                }
                return (lo + hi) / 2.0;
            default:
                return value;
        }
    }

    /// <summary>Whether what is shown rises when what is stored rises.</summary>
    public static bool Rises(Conversion conversion, float scale) =>
        conversion is Conversion.Reciprocal or Conversion.Temperature ? scale < 0f : scale > 0f;

    private static double Celsius(double reading) {
        var celsius = 0.0;
        foreach (var c in TemperatureCurve) celsius = celsius * (reading / 100.0) + c;
        return celsius;
    }
}
