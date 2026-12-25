namespace HRE.Datalog;

/// <summary>
/// One frame of a datalog as the tuning math needs it: when it was taken, where in the table the
/// engine was, and what the sensors said, in the units a person reads. A frame does not always
/// hold everything; what the ROM does not say is null.
/// </summary>
public readonly record struct Sample {
    /// <summary>
    /// When the frame was taken, in seconds from any start. From the ECU's own clock where the
    /// protocol sends one (<c>HreStreamDriver.EcuTime</c>), else from the PC's clock when the
    /// frame came, which is late by whatever the adapter held it back.
    /// </summary>
    public required double Time { get; init; }

    /// <summary>The row the engine was at, a position between the cells as <c>TableMath.TablePos</c> gives it, or null when the frame does not tell.</summary>
    public required double? Row { get; init; }

    /// <summary>The column the engine was at, as <see cref="Row"/>.</summary>
    public required double? Col { get; init; }

    /// <summary>Engine speed. It says how long the exhaust takes to reach the sensor.</summary>
    public required double Rpm { get; init; }

    /// <summary>
    /// What the oxygen sensor read, as lambda, or null when there is no reading. Infinity and
    /// what is not a number are taken for no reading too.
    /// </summary>
    public required double? Lambda { get; init; }

    /// <summary>Whether there is no reading because the sensor was not measuring: at its end stop, unplugged, warming up or on a fault.</summary>
    public bool NotMeasuring { get; init; }

    /// <summary>How far the throttle is open, in percent.</summary>
    public required double Throttle { get; init; }

    /// <summary>Coolant temperature in degrees Celsius, or null when the ROM does not send it.</summary>
    public required double? Coolant { get; init; }

    /// <summary>Whether the ECU was keeping the injectors shut, or null when the frame does not tell.</summary>
    public required bool? FuelCut { get; init; }

    /// <summary>Whether the ECU was correcting the fuel by the oxygen sensor, or null when the frame does not tell.</summary>
    public required bool? ClosedLoop { get; init; }
}
