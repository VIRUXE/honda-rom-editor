namespace HRE.Datalog;

/// <summary>
/// How long a mixture takes from being metered to being read by the oxygen sensor: a part that
/// is always the same, and a part that is a number of turns of the engine and so gets shorter as
/// the engine turns faster.
/// </summary>
/// <param name="Seconds">The part that does not change: the sensor's own slowness, mostly.</param>
/// <param name="Turns">
/// The turns of the crank from the injector to the sensor: the strokes until the exhaust valve
/// opens, and those it takes to push the gas down the pipe. Zero for a constant delay.
/// </param>
public readonly record struct TransportDelay(double Seconds, double Turns) {
    /// <summary>The delay in seconds at an engine speed. An engine that stands still moves no exhaust: its delay has no end.</summary>
    public double At(double rpm) => rpm > 0 ? Seconds + Turns * 60 / rpm : double.PositiveInfinity;
}

/// <summary>Which readings are taken by whether the ECU was correcting the fuel by the oxygen sensor (closed loop).</summary>
public enum LoopFilter {
    /// <summary>Both, and those of a ROM that does not tell.</summary>
    Off,

    /// <summary>Only those known to be of closed loop.</summary>
    ClosedOnly,

    /// <summary>Only those known to be of open loop.</summary>
    OpenOnly,
}

/// <summary>
/// The delay of the oxygen sensor and what makes a reading worth counting. A filter set to null
/// is off. The values given here are starting points chosen by judgement, not measurements: the
/// delay of a car has to be measured on that car.
/// </summary>
public sealed record SampleSettings {
    /// <summary>From the mixture to its reading. Starts at 0.1 s and four turns: 0.4 s at 800 rpm, 0.14 s at 6000.</summary>
    public TransportDelay Delay { get; init; } = new(0.1, 4);

    /// <summary>The fastest the throttle may move, in percent a second, from where the engine was to when the reading came.</summary>
    public double? MaxThrottleRate { get; init; } = 20;

    /// <summary>The coolant temperature from which an engine counts as warm, in degrees Celsius.</summary>
    public double? MinCoolant { get; init; } = 70;

    /// <summary>The coolant temperature up to which readings are taken, in degrees Celsius; not below <see cref="MinCoolant"/>. Off unless set.</summary>
    public double? MaxCoolant { get; init; }

    /// <summary>
    /// How far open the throttle must have been where the mixture was made, in percent. Off unless
    /// set. The percent are those of the reader's line, which on a car can be off at its ends.
    /// </summary>
    public double? MinThrottle { get; init; }

    /// <summary>
    /// How long after a fuel cut the mixture is still not trusted, in seconds. The delay comes on
    /// top of it. Zero leaves out what is read from the start of the cut to one delay after its
    /// end, which has in it the last mixture made before the cut; null counts all of it.
    /// </summary>
    public double? AfterFuelCut { get; init; } = 0.5;

    /// <summary>Which readings are taken by the state of the closed loop.</summary>
    public LoopFilter Loop { get; init; } = LoopFilter.Off;

    /// <summary>
    /// The richest reading that is believed, in lambda. What lies beyond this or
    /// <see cref="MaxLambda"/> is far more often a sensor at its end stop, a misfire or a fuel cut
    /// nobody was told of than a cell so far off; a cell that is so far off then stays empty.
    /// A reading at a limit is believed, so the two may be the same.
    /// </summary>
    public double? MinLambda { get; init; } = 0.7;

    /// <summary>The leanest reading that is believed, in lambda.</summary>
    public double? MaxLambda { get; init; } = 1.3;
}
