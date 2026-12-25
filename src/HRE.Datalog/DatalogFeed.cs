using HRE.Comms;
using HRE.Core;

namespace HRE.Datalog;

/// <summary>What became of one request to the ECU.</summary>
/// <param name="Read">Whether a frame came. Nothing else is said when none did.</param>
/// <param name="Time">When the frame was taken, in seconds: by the ECU's clock on the HRE stream, by the PC's from the start of the feed on the others.</param>
/// <param name="Reading">What the frame says of the engine, and of its place in which fuel table.</param>
/// <param name="Sample">What became of its lambda reading; null when the frame cannot make a sample.</param>
public readonly record struct FeedResult(ReadOutcome Read, double Time, FrameReading? Reading, SampleResult? Sample);

/// <summary>
/// Reads a driver frame by frame and feeds the sample pipeline, with a cell accumulator for each
/// fuel table. Each call of <see cref="Read"/> asks for one frame and says what became of it. It
/// waits as long as the driver does and starts no thread: whoever calls it from one of their own
/// reads the counts and the cells from there too. A lost adapter throws a <see cref="LinkException"/>.
/// </summary>
public sealed class DatalogFeed {
    /// <summary>
    /// How much longer than the ECU's clock says a hole may be by the PC's clock, or by the frames
    /// that were lost in it, in seconds. The ECU's clock comes round every 0.21 s; more than half
    /// of that is a round that was missed.
    /// </summary>
    private const double MostLate = 0.1;

    /// <summary>
    /// How long after the valve moved the table is not taken from it, in seconds. The program
    /// changes the table a tenth of a second after the oil pressure has followed the valve; how
    /// long the oil takes in a car is not known.
    /// </summary>
    private const double ValveSettles = 0.5;

    private readonly IDatalogDriver driver;
    private readonly FrameReader reader;
    private readonly TimeProvider clock;
    private readonly long start;
    private readonly byte[] frame;
    private readonly List<(ParamDef Table, CellAccumulator Cells)> tables = [];
    private readonly SamplePipeline? pipeline;
    private readonly int[] reads = new int[Enum.GetValues<ReadOutcome>().Length];
    private readonly int[] places = new int[Enum.GetValues<FramePlace>().Length];

    /// <summary>The table the last sample with a place was in.</summary>
    private ParamDef? table;

    /// <summary>The valve as the last frame had it, the time it has been so from, and the time of that frame.</summary>
    private (bool Open, double Since, double Seen)? valve;

    /// <summary>The last good frame of an HRE stream by both clocks, which finding of the ECU it was of, and how many frames had been lost by then.</summary>
    private (double Pc, double Ecu, int Found, int Missed)? last;

    /// <summary>
    /// A feed of the frames of <paramref name="driver"/>, read by <paramref name="reader"/>.
    /// <paramref name="clock"/> is the PC's clock, of which only the count that never goes back is
    /// used; null is the system's.
    /// </summary>
    public DatalogFeed(IDatalogDriver driver, FrameReader reader, SampleSettings settings, TimeProvider? clock = null) {
        if (!ReferenceEquals(reader.Layout, driver.Layout)) throw new ArgumentException("the reader is of another layout than the driver's frames", nameof(reader));
        this.driver = driver;
        this.reader = reader;
        this.clock = clock ?? TimeProvider.System;
        start = this.clock.GetTimestamp();
        frame = new byte[driver.Layout.Length];
        foreach (var def in reader.Tables?.All ?? []) {
            var size = (ParamKind.Table)def.Kind;
            tables.Add((def, new CellAccumulator(size.Rows, size.Cols)));
        }
        if (tables.Count > 0) pipeline = new SamplePipeline(tables[0].Cells, settings);
    }

    /// <summary>The last good frame, as the ECU sent it.</summary>
    public ReadOnlySpan<byte> Frame => frame;

    /// <summary>What was counted on the cells of one of the fuel tables.</summary>
    public CellAccumulator Cells(ParamDef table) =>
        tables.FirstOrDefault(t => t.Table == table).Cells ?? throw new ArgumentException("the table is not one of this ROM's fuel tables", nameof(table));

    /// <summary>How many requests ended so.</summary>
    public int Count(ReadOutcome outcome) => reads[(int)outcome];

    /// <summary>How many good frames could be placed, or not for this reason.</summary>
    public int Count(FramePlace place) => places[(int)place];

    /// <summary>How many samples had this outcome, over all the tables.</summary>
    public int Count(SampleOutcome outcome) => pipeline?.Count(outcome) ?? 0;

    /// <summary>
    /// Asks for one frame and hands it on. After anything but a good frame the driver finds the
    /// ECU again by itself, so the caller has only to call again.
    /// </summary>
    public FeedResult Read() {
        var outcome = driver.Read(frame);
        reads[(int)outcome]++;
        if (outcome != ReadOutcome.Good) return new FeedResult(outcome, 0, null, null);

        var time = Time();
        var reading = Settled(reader.Read(frame), time);
        places[(int)reading.Place]++;
        if (pipeline is null || reading.At(time) is not { } sample) return new FeedResult(outcome, time, reading, null);
        if (reading.Place == FramePlace.InTable && reading.Table != table) {
            table = reading.Table;
            pipeline.SwitchTo(Cells(table!));
        }
        return new FeedResult(outcome, time, reading, pipeline.Add(sample));
    }

    /// <summary>
    /// The time of the frame that has just come, by the clock its protocol has. On the HRE stream
    /// the pipeline is told when the ECU's clock started again, and when it says less than went by.
    /// The PC's clock does not see every such hole: where the caller stalled until the adapter's
    /// buffer was full, the frames lost come after those that waited, and all are read at once.
    /// The sequence numbers see it.
    /// </summary>
    private double Time() {
        var pc = clock.GetElapsedTime(start, clock.GetTimestamp()).TotalSeconds;
        if (driver is not HreStreamDriver stream) return pc;
        var now = (Pc: pc, Ecu: stream.EcuTime.TotalSeconds, Found: stream.TimesFound, stream.Missed);
        if (last is { } before) {
            if (now.Found != before.Found) pipeline?.RestartClock();
            else {
                var hole = Math.Max(now.Pc - before.Pc, (now.Missed - before.Missed + 1) * stream.FrameSeconds);
                if (hole - (now.Ecu - before.Ecu) > MostLate) pipeline?.ForgetPlaces();
            }
        }
        last = now;
        return now.Ecu;
    }

    /// <summary>
    /// The reading without its table where that goes by the valve and the valve has only just
    /// moved. What the frames do not show may have been a move: before the first, and in a hole as
    /// long as the wait.
    /// </summary>
    private FrameReading Settled(FrameReading reading, double time) {
        if (reading.Valve is not { } open) return reading;
        var since = valve is { } before && before.Open == open && time - before.Seen is >= 0 and <= ValveSettles ? before.Since : time;
        valve = (open, since, time);
        return time - since >= ValveSettles ? reading : reading with { Place = FramePlace.TableNotKnown, Problem = null, Table = null, Row = null, Col = null };
    }

    /// <summary>
    /// Forgets every reading and every count. The driver goes on where it is, and when the valve
    /// last moved is still known: that is of the engine and not of the readings. So the table
    /// stays known where the valve has been still, and stays unknown for the rest of the half
    /// second where it has just moved.
    /// </summary>
    public void Clear() {
        foreach (var (_, cells) in tables) cells.Clear();
        pipeline?.Clear();
        Array.Clear(reads);
        Array.Clear(places);
    }
}
