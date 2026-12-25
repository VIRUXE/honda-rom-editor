namespace HRE.Datalog;

/// <summary>What became of a sample. One that several filters would refuse is given to the first in this order.</summary>
public enum SampleOutcome {
    /// <summary>The reading was counted on the cells the engine was at when the mixture was made.</summary>
    Counted,

    /// <summary>
    /// The sensor gave a voltage that is no mixture: at its end stop, unplugged, warming up or on
    /// a fault. What else the frame says is kept for the readings after it.
    /// </summary>
    NotMeasuring,

    /// <summary>The frame has no lambda reading. What else it says is kept for the readings after it.</summary>
    NoReading,

    /// <summary>The engine was below the temperature it is tuned at.</summary>
    ColdEngine,

    /// <summary>The engine was above the temperature the user set as the highest.</summary>
    HotEngine,

    /// <summary>
    /// It is not known where the engine was one delay earlier: the log has only begun, too many
    /// frames were lost, the table changed, a frame did not tell, or the engine stands still.
    /// </summary>
    NoOperatingPoint,

    /// <summary>The ECU was keeping the injectors shut, or had been until just before.</summary>
    FuelCut,

    /// <summary>The throttle moved too fast between the mixture and its reading.</summary>
    ThrottleMoving,

    /// <summary>The throttle was less open than the user asked for where the mixture was made.</summary>
    ThrottleLow,

    /// <summary>The ECU was in closed loop where open loop was asked for, or the other way round.</summary>
    WrongLoop,

    /// <summary>The ROM does not say whether it was in closed loop, and one of the two was asked for.</summary>
    LoopNotKnown,

    /// <summary>The reading is richer or leaner than is believed, and nothing above explains it.</summary>
    LambdaOutOfRange,
}

/// <summary>A lambda reading and the place in the table its mixture was made at.</summary>
public readonly record struct PairedReading(double Row, double Col, double Lambda);

/// <summary>What became of a sample, and the pairing it gave when it was counted.</summary>
public readonly record struct SampleResult(SampleOutcome Outcome, PairedReading? Pair);

/// <summary>
/// Stands between the frames of a datalog and a <see cref="CellAccumulator"/>. The oxygen sensor
/// reads a mixture some time after the ECU made it, when the engine may be somewhere else in the
/// table; each reading is therefore counted where the engine was one delay earlier. Readings that
/// say nothing about the table are left out, and the pipeline says why and keeps count.
/// <para>
/// A filter acts on what it knows: where the ROM does not tell of a fuel cut or the coolant
/// temperature, nothing is refused for it. Asking for closed or open loop only is the exception:
/// it takes only what is known to be so.
/// </para>
/// </summary>
public sealed class SamplePipeline {
    /// <summary>
    /// The longest time between two frames that is bridged, in seconds. The slowest HRE stream
    /// sends one every 0.1 s, so there one lost frame is bridged and two in a row are not.
    /// </summary>
    private const double LongestGap = 0.25;

    /// <summary>How far back the history reaches, in seconds. A longer delay finds no pairing.</summary>
    private const double HistoryLength = 2;

    /// <summary>
    /// The time the throttle is compared over, in seconds. Between two frames 7 ms apart a
    /// reading that flickers by one count would look like a throttle that is thrown open.
    /// </summary>
    private const double ThrottleSpan = 0.1;

    /// <summary>A sample, and how fast the throttle had been moving when it was taken.</summary>
    private readonly record struct Moment(Sample Sample, double ThrottleRate);

    private readonly SampleSettings settings;
    private readonly List<Moment> history = [];
    private readonly int[] counts = new int[Enum.GetValues<SampleOutcome>().Length];
    private CellAccumulator cells;
    private double lastCut = double.NegativeInfinity;

    /// <summary>The time from which on the places of the history belong together, or null when the next sample is the first of them.</summary>
    private double? placesFrom;

    /// <summary>A pipeline that counts on <paramref name="cells"/> the readings <paramref name="settings"/> let through.</summary>
    public SamplePipeline(CellAccumulator cells, SampleSettings settings) {
        if (!(settings.Delay.Seconds is >= 0 and <= HistoryLength)) throw new ArgumentOutOfRangeException(nameof(settings), settings.Delay, $"the fixed part of the delay is 0 to {HistoryLength} seconds");
        if (!(settings.Delay.Turns >= 0) || !double.IsFinite(settings.Delay.Turns)) throw new ArgumentOutOfRangeException(nameof(settings), settings.Delay, "the turns of the delay are a number from zero up");
        if (settings.MaxThrottleRate is { } rate && !(rate >= 0)) throw new ArgumentOutOfRangeException(nameof(settings), rate, "the throttle rate is a number from zero up");
        if (settings.MinCoolant is double.NaN) throw new ArgumentOutOfRangeException(nameof(settings), settings.MinCoolant, "the coolant temperature is a number");
        if (settings.MaxCoolant is double.NaN) throw new ArgumentOutOfRangeException(nameof(settings), settings.MaxCoolant, "the coolant temperature is a number");
        if (settings.MinCoolant > settings.MaxCoolant) throw new ArgumentOutOfRangeException(nameof(settings), settings.MinCoolant, "the lowest coolant temperature is not above the highest");
        if (settings.MinThrottle is double.NaN) throw new ArgumentOutOfRangeException(nameof(settings), settings.MinThrottle, "the throttle is a number of percent");
        if (settings.AfterFuelCut is { } after && !(after >= 0)) throw new ArgumentOutOfRangeException(nameof(settings), after, "the time after a fuel cut is a number from zero up");
        foreach (var limit in new[] { settings.MinLambda, settings.MaxLambda }) {
            if (limit is { } lambda && !(lambda > 0)) throw new ArgumentOutOfRangeException(nameof(settings), lambda, "a limit of lambda is a number above zero");
        }
        if (settings.MinLambda > settings.MaxLambda) throw new ArgumentOutOfRangeException(nameof(settings), settings.MinLambda, "the lower limit of lambda is not above the upper one");
        this.cells = cells;
        this.settings = settings;
    }

    /// <summary>How many samples had this outcome.</summary>
    public int Count(SampleOutcome outcome) => counts[(int)outcome];

    /// <summary>
    /// Takes the next sample: counts its reading on the cells, or says why not. Every frame is
    /// given here in the order it was taken, also those that will be refused, because later
    /// readings are paired with where the engine was in them. Of two frames with the same time,
    /// which a coarse clock gives, the later says where the engine was; the fuel cut and the
    /// throttle of both count. A time that goes backwards is a clock that started again.
    /// </summary>
    public SampleResult Add(Sample sample) {
        Check(sample);
        Remember(sample);
        var (outcome, pair) = Judge(sample);
        counts[(int)outcome]++;
        if (pair is { } p) cells.Add(p.Row, p.Col, p.Lambda);
        return new SampleResult(outcome, pair);
    }

    /// <summary>
    /// The samples from here on are of another table, whose readings go to <paramref name="cells"/>:
    /// to be called before its first sample, as when the engine goes from the low-cam to the
    /// high-cam one. It forgets the places, as <see cref="ForgetPlaces"/> does.
    /// </summary>
    public void SwitchTo(CellAccumulator cells) {
        this.cells = cells;
        ForgetPlaces();
    }

    /// <summary>
    /// Forgets the places the engine has been at, so that no reading is paired with one of them.
    /// To be called where it is not known how much time went by. The last fuel cut and the
    /// throttle are still known: the air of the cut is in the exhaust all the same.
    /// </summary>
    public void ForgetPlaces() => placesFrom = null;

    /// <summary>
    /// Forgets all that came before, the last fuel cut and the throttle too, and keeps the counts.
    /// Only for a clock that started again, as after the ECU was found again: the times before it
    /// cannot be compared with those to come. A time that goes backwards does it by itself; a new
    /// time that is by chance later than the last one does not.
    /// </summary>
    public void RestartClock() {
        ForgetPlaces();
        history.Clear();
        lastCut = double.NegativeInfinity;
    }

    /// <summary>Forgets all that came before, and the counts. What was counted on the cells stays there.</summary>
    public void Clear() {
        RestartClock();
        Array.Clear(counts);
    }

    private void Check(Sample sample) {
        if (!double.IsFinite(sample.Time)) throw new ArgumentOutOfRangeException(nameof(sample), sample.Time, "the time is a number of seconds");
        if (sample.Row is { } row && !(row >= 0 && row <= cells.Rows - 1)) throw new ArgumentOutOfRangeException(nameof(sample), sample.Row, $"the table has rows 0 to {cells.Rows - 1}");
        if (sample.Col is { } col && !(col >= 0 && col <= cells.Cols - 1)) throw new ArgumentOutOfRangeException(nameof(sample), sample.Col, $"the table has columns 0 to {cells.Cols - 1}");
        if (!double.IsFinite(sample.Rpm) || sample.Rpm < 0) throw new ArgumentOutOfRangeException(nameof(sample), sample.Rpm, "engine speed is a number from zero up");
        if (sample.Lambda is { } lambda && double.IsFinite(lambda) && lambda <= 0) throw new ArgumentOutOfRangeException(nameof(sample), sample.Lambda, "lambda is a number above zero, or null when there is no reading");
        if (!double.IsFinite(sample.Throttle)) throw new ArgumentOutOfRangeException(nameof(sample), sample.Throttle, "the throttle is a number of percent");
        if (sample.Coolant is { } coolant && !double.IsFinite(coolant)) throw new ArgumentOutOfRangeException(nameof(sample), coolant, "the coolant temperature is a number, or null when it is not known");
    }

    private void Remember(Sample sample) {
        if (history.Count > 0) {
            var since = sample.Time - history[^1].Sample.Time;
            if (since < 0) RestartClock();
            else if (since > LongestGap) ForgetPlaces();
        }
        // Across a sample that does not say where the engine was nothing is paired.
        if (sample.Row is null || sample.Col is null) ForgetPlaces();
        else placesFrom ??= sample.Time;
        history.Add(new Moment(sample, ThrottleRate(sample)));
        // The last sample older than the history reaches is kept: the one after it may be needed with it.
        var old = 0;
        while (old + 1 < history.Count && history[old + 1].Sample.Time <= sample.Time - HistoryLength) old++;
        history.RemoveRange(0, old);
        if (sample.FuelCut == true) lastCut = sample.Time;
    }

    /// <summary>
    /// How fast the throttle got to where it is, in percent a second: the fastest it moved from any
    /// sample of the last tenth of a second, or from the one before those. The last one makes a
    /// steady push read the same however far apart the frames are.
    /// </summary>
    private double ThrottleRate(Sample sample) {
        var fastest = 0.0;
        for (var i = history.Count - 1; i >= 0; i--) {
            var before = history[i].Sample;
            var since = sample.Time - before.Time;
            fastest = Math.Max(fastest, Math.Abs(sample.Throttle - before.Throttle) / Math.Max(since, ThrottleSpan));
            if (since > ThrottleSpan) break;
        }
        return fastest;
    }

    private SampleResult Judge(Sample sample) {
        if (sample.NotMeasuring) return new(SampleOutcome.NotMeasuring, null);
        if (sample.Lambda is not { } lambda || !double.IsFinite(lambda)) return new(SampleOutcome.NoReading, null);
        if (sample.Coolant < settings.MinCoolant) return new(SampleOutcome.ColdEngine, null);
        if (sample.Coolant > settings.MaxCoolant) return new(SampleOutcome.HotEngine, null);

        // The two samples around the moment the mixture was made.
        var made = sample.Time - settings.Delay.At(sample.Rpm);
        var at = history.FindLastIndex(m => m.Sample.Time <= made);
        if (at < 0 || placesFrom is not { } from || made < from) return new(SampleOutcome.NoOperatingPoint, null);
        var before = history[at].Sample;
        // Of several samples with the same time the last one counts, on this side as on the other.
        var next = history[Math.Min(at + 1, history.Count - 1)].Sample.Time;
        var after = history.FindLast(m => m.Sample.Time == next).Sample;

        if (settings.AfterFuelCut is { } wait && lastCut >= Math.Min(before.Time, made - wait)) return new(SampleOutcome.FuelCut, null);
        if (settings.MaxThrottleRate is { } most) {
            for (var i = at; i < history.Count; i++) {
                if (history[i].ThrottleRate > most) return new(SampleOutcome.ThrottleMoving, null);
            }
        }
        if (Math.Min(before.Throttle, after.Throttle) < settings.MinThrottle) return new(SampleOutcome.ThrottleLow, null);
        if (settings.Loop != LoopFilter.Off) {
            var closed = settings.Loop == LoopFilter.ClosedOnly;
            if (before.ClosedLoop == !closed || after.ClosedLoop == !closed) return new(SampleOutcome.WrongLoop, null);
            if (before.ClosedLoop is null || after.ClosedLoop is null) return new(SampleOutcome.LoopNotKnown, null);
        }
        if (lambda < settings.MinLambda || lambda > settings.MaxLambda) return new(SampleOutcome.LambdaOutOfRange, null);

        var share = after.Time > before.Time ? (made - before.Time) / (after.Time - before.Time) : 0;
        // Every sample since the places start has one.
        double row = Between(before.Row!.Value, after.Row!.Value, share), col = Between(before.Col!.Value, after.Col!.Value, share);
        return new(SampleOutcome.Counted, new PairedReading(row, col, lambda));
    }

    /// <summary>A share of the way from one number to another, never beyond either: rounding must not take the engine off the table.</summary>
    private static double Between(double from, double to, double share) => Math.Clamp(from + (to - from) * share, Math.Min(from, to), Math.Max(from, to));
}
