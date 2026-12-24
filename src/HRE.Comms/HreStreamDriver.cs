using System.Diagnostics;
using System.Globalization;

namespace HRE.Comms;

/// <summary>
/// What a ROM built with the HRE stream routine sends: the routine holds the list of the RAM
/// addresses it copies into a frame, the two-byte values first, behind the letters "HRES".
/// </summary>
public sealed class HreStreamPlan {
    internal HreStreamPlan(DatalogLayout layout, int words, int bytes, ushort listCheck) {
        Layout = layout;
        Words = words;
        Bytes = bytes;
        ListCheck = listCheck;
    }

    public DatalogLayout Layout { get; }

    /// <summary>How many two-byte values a frame starts with.</summary>
    public int Words { get; }

    /// <summary>How many one-byte values follow them.</summary>
    public int Bytes { get; }

    /// <summary>The check of the list, which the ECU reports too: the two agree when the ECU runs this image's routine.</summary>
    public ushort ListCheck { get; }
}

/// <summary>The HRE stream protocol, version 1: what both ends agree on.</summary>
public static class HreLogging {
    /// <summary>The version this program speaks.</summary>
    public const int Version = 1;

    /// <summary>The length of a frame's payload cannot pass this: the length is one byte.</summary>
    private const int LongestPayload = 255;

    private static ReadOnlySpan<byte> Mark => "HRES"u8;

    /// <summary>
    /// The values a ROM streams, or null when the image has no HRE stream routine of this version.
    /// The mark is followed by the version, the number of two-byte values, the number of one-byte
    /// values, and the address of each, two bytes with the low one first.
    /// </summary>
    public static HreStreamPlan? Plan(ReadOnlySpan<byte> rom) {
        for (var from = 0; rom[from..].IndexOf(Mark) is var found and >= 0; from += found + 1) {
            var head = from + found + Mark.Length;
            if (head + 3 > rom.Length || rom[head] != Version) continue;
            int words = rom[head + 1], bytes = rom[head + 2];
            var list = rom[(head + 3)..];
            if (words + bytes == 0 || 2 * words + bytes > LongestPayload || list.Length < 2 * (words + bytes)) continue;
            list = list[..(2 * (words + bytes))];
            var addresses = new int[words + bytes];
            for (var n = 0; n < addresses.Length; n++) addresses[n] = list[2 * n] | list[2 * n + 1] << 8;
            return new HreStreamPlan(Named(addresses, words), words, bytes, Fletcher16(list));
        }
        return null;
    }

    /// <summary>
    /// Fletcher's check of 16 bits: two sums modulo 255, the second the sum of the first after
    /// each byte. The low byte of the result is the first sum, and it is sent first.
    /// </summary>
    public static ushort Fletcher16(ReadOnlySpan<byte> bytes) {
        int first = 0, second = 0;
        foreach (var b in bytes) {
            first = (first + b) % 255;
            second = (second + first) % 255;
        }
        return (ushort)(second << 8 | first);
    }

    /// <summary>The layout of a list of addresses of which the first <paramref name="words"/> are two-byte values.</summary>
    private static DatalogLayout Named(int[] addresses, int words) {
        var (names, others) = FirmwareValues.For(addresses);
        var named = addresses.Where(names.ContainsKey).Select(a => names[a].Id).ToHashSet();
        var used = new HashSet<string>();
        var channels = new List<(string, int)>();
        for (var n = 0; n < addresses.Length; n++) {
            var address = addresses[n];
            var word = n < words;
            string? id = null;
            if (names.TryGetValue(address, out var known)) {
                if (known.Word == word) id = known.Id;
            } else if (!word && others.TryGetValue(address, out var other) && !named.Contains(other)) {
                id = other;
            }
            if (id is null || !used.Add(id)) id = string.Create(CultureInfo.InvariantCulture, $"ram_{address:X3}");
            channels.Add((id, word ? 2 : 1));
        }
        return new DatalogLayout(channels);
    }
}

/// <summary>
/// The HRE stream protocol: the ECU sends frames that start with A5 5A and carry a type, a
/// length, a sequence number, the ECU's clock and a check, either one for each request or by
/// itself at a set rate. All values of a frame were copied in one go.
/// <para>
/// A request is one byte and the ECU never waits for more, so nothing has to be undone after a
/// bad frame: the driver looks for the next start of a frame. A byte lost on the way costs the
/// frame it was in and no other.
/// </para>
/// </summary>
public sealed class HreStreamDriver(IEcuLink link, HreStreamPlan plan) : IDatalogDriver {
    /// <summary>The speed to open a serial port at. The ECU's own is 39062 baud, close enough to it.</summary>
    public const int BaudRate = 38400;

    /// <summary>One count of the ECU's clock: 3.2 microseconds. The clock is 16 bits and comes round every 0.21 s.</summary>
    public const double TickSeconds = 3.2e-6;

    /// <summary>The slowest stream: a frame every 15 * 6.55 ms, ten a second.</summary>
    public const int SlowestStream = 15;

    private const byte StreamRequest = 0xC0;
    private const byte OnceRequest = 0xD0;
    private const byte IdRequest = 0xE0;
    private const byte StopRequest = 0xF0;
    private const byte IdType = 1;
    private const byte ValuesType = 2;
    private const int IdLength = 5;

    /// <summary>What a frame has around its payload: the two bytes of the start, type, length, sequence, two of the clock, two of the check.</summary>
    private const int Around = 9;

    /// <summary>The time of one byte on the line, ten bits at the ECU's 39062 baud.</summary>
    private const double ByteSeconds = 10 / 39062.0;

    /// <summary>
    /// What lies between two frames that are sent as fast as they go, beside the time on the line.
    /// With frames of 25 bytes they came 7.1 to 10.0 ms apart on average, by engine speed: 8.5 is the middle.
    /// </summary>
    private const double BetweenFrames = 0.0021;

    private readonly byte[] heard = new byte[1024];
    private int count;
    private bool connected;
    private int? streamEvery;
    private bool counting;
    private long ticks;

    public DatalogLayout Layout => plan.Layout;

    /// <summary>How long a frame may take to come. A frame of 16 bytes of values is on the line for 6.4 ms.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMilliseconds(200);

    /// <summary>How long the line must be silent to be taken as quiet.</summary>
    public TimeSpan Quiet { get; init; } = TimeSpan.FromMilliseconds(50);

    /// <summary>True while the ECU has been told to send frames by itself.</summary>
    public bool Streaming => streamEvery is not null;

    /// <summary>
    /// True when an ECU answered with another list of values than the image at hand has: the ROM
    /// in the ECU is not the one that was opened, and its frames would be read wrongly.
    /// </summary>
    public bool OtherRom { get; private set; }

    /// <summary>The sequence number of the last good frame. The ECU counts every frame it sends, round at 256.</summary>
    public byte Sequence { get; private set; }

    /// <summary>The ECU's clock when the values of the last good frame were copied.</summary>
    public ushort Tick { get; private set; }

    /// <summary>How many frames the sequence numbers say were lost since the ECU was found.</summary>
    public int Missed { get; private set; }

    /// <summary>
    /// About how far apart the frames are that the ECU sends now, in seconds: what was asked for,
    /// or how fast they go when that is slower. With <see cref="Missed"/> it says how long a hole was.
    /// </summary>
    public double FrameSeconds => Math.Max((streamEvery ?? 0) * 2048 * TickSeconds, (Around + Layout.Length) * ByteSeconds + BetweenFrames);

    /// <summary>How many times the ECU was found. <see cref="EcuTime"/> starts from zero each time, also where <see cref="Read"/> finds it again by itself.</summary>
    public int TimesFound { get; private set; }

    /// <summary>
    /// The ECU's time at the last good frame, counted from when the ECU was found. It is right
    /// while frames come more often than the clock comes round, five a second.
    /// </summary>
    public TimeSpan EcuTime => TimeSpan.FromSeconds(ticks * TickSeconds);

    /// <summary>
    /// Asks the ECU what it is. True when it answers with this version and the list of values of
    /// the image at hand. It ends a stream; <see cref="Read"/> starts it again.
    /// </summary>
    public bool Connect() {
        link.DiscardInput();
        count = 0;
        counting = false;
        link.Write([IdRequest]);
        Span<byte> id = stackalloc byte[IdLength];
        var found = Receive(IdType, id) == ReadOutcome.Good;
        // Counting starts at the ID frame: what a stream still sent before it does not count.
        ticks = 0;
        Missed = 0;
        if (!found) {
            OtherRom = false;
            return connected = false;
        }
        OtherRom = id[0] != HreLogging.Version || id[1] != plan.Words || id[2] != plan.Bytes || (id[3] | id[4] << 8) != plan.ListCheck;
        if (!OtherRom) TimesFound++;
        return connected = !OtherRom;
    }

    /// <summary>
    /// Has the ECU send frames by itself, one every <paramref name="every"/> times 6.55 ms at the
    /// least: 3 is 50 a second, 0 is as fast as they go. <see cref="Read"/> then waits for the next.
    /// </summary>
    public void Stream(int every) {
        ArgumentOutOfRangeException.ThrowIfNegative(every);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(every, SlowestStream);
        streamEvery = every;
        if (connected) link.Write([(byte)(StreamRequest | every)]);
    }

    /// <summary>Ends the stream, and waits for the frame that was on its way to pass.</summary>
    public void Stop() {
        streamEvery = null;
        link.Write([StopRequest]);
        Settle();
    }

    public ReadOutcome Read(Span<byte> frame) {
        if (frame.Length != Layout.Length) throw new ArgumentException($"the frame is of {Layout.Length} bytes", nameof(frame));
        if (!connected) {
            if (!Connect()) return ReadOutcome.NoReply;
            if (streamEvery is { } every) link.Write([(byte)(StreamRequest | every)]);
        }
        if (!Streaming) link.Write([OnceRequest]);
        var outcome = Receive(ValuesType, frame);
        // An ECU that says nothing may have been switched off and on: it is asked what it is again.
        if (outcome == ReadOutcome.NoReply) connected = false;
        if (outcome != ReadOutcome.Good && !Streaming) Settle();
        return outcome;
    }

    /// <summary>
    /// Reads until a good frame of <paramref name="type"/> has come, and hands on its payload.
    /// Good frames of another type are let pass.
    /// </summary>
    private ReadOutcome Receive(byte type, Span<byte> payload) {
        var clock = Stopwatch.StartNew();
        var bad = false;
        var any = count > 0;
        while (true) {
            var taken = Take(type, payload);
            if (taken == Taken.Wanted) return ReadOutcome.Good;
            if (taken == Taken.Bad) bad = true;
            if (taken != Taken.NeedsMore) continue;
            var left = Timeout - clock.Elapsed;
            var read = link.Read(heard.AsSpan(count), left > TimeSpan.Zero ? left : TimeSpan.Zero);
            if (read == 0) break;
            count += read;
            any = true;
        }
        return bad ? ReadOutcome.BadCheck : any ? ReadOutcome.CutShort : ReadOutcome.NoReply;
    }

    private enum Taken { NeedsMore, Wanted, Other, Bad }

    /// <summary>Takes the first frame out of what has been heard, when a whole one is there.</summary>
    private Taken Take(byte type, Span<byte> payload) {
        // What comes before the start of a frame is not part of one.
        var start = 0;
        while (start < count && !(heard[start] == 0xA5 && (start + 1 == count || heard[start + 1] == 0x5A))) start++;
        Drop(start);
        if (count < 4) return Taken.NeedsMore;

        int frameType = heard[2], length = heard[3];
        if (!(frameType == IdType && length == IdLength) && !(frameType == ValuesType && length == Layout.Length)) {
            // Not a frame this ECU sends: the two bytes only looked like a start.
            Drop(1);
            return Taken.Bad;
        }
        var whole = Around + length;
        if (count < whole) return Taken.NeedsMore;
        if (HreLogging.Fletcher16(heard.AsSpan(2, whole - 4)) != (heard[whole - 2] | heard[whole - 1] << 8)) {
            Drop(1);
            return Taken.Bad;
        }

        var tick = (ushort)(heard[5] | heard[6] << 8);
        if (counting) {
            Missed += (byte)(heard[4] - Sequence - 1);
            ticks += (ushort)(tick - Tick);
        }
        counting = true;
        Sequence = heard[4];
        Tick = tick;
        var wanted = frameType == type;
        if (wanted) heard.AsSpan(7, length).CopyTo(payload);
        Drop(whole);
        return wanted ? Taken.Wanted : Taken.Other;
    }

    private void Drop(int bytes) {
        heard.AsSpan(bytes, count - bytes).CopyTo(heard);
        count -= bytes;
    }

    /// <summary>Waits for the line to go quiet and throws away what came.</summary>
    private void Settle() {
        Span<byte> scratch = stackalloc byte[64];
        while (link.Read(scratch, Quiet) > 0) { }
        link.DiscardInput();
        count = 0;
    }
}
