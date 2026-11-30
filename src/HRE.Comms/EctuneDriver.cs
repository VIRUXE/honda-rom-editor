namespace HRE.Comms;

/// <summary>
/// The datalog protocol of ROMs made with eCtune: one byte asks, and the ECU answers with a whole
/// frame of values and a last byte that is their sum.
/// <para>
/// The ECU's side has two properties the driver is built around. A byte that reaches the ECU
/// while it is answering stops the answer, and can send the ECU's program astray, so nothing is
/// written until the line has been quiet. And a command the ECU takes for unfinished is never
/// given up: it swallows the next bytes as that command's, so after any bad reply the driver
/// repeats the handshake until it is answered, and only then asks again.
/// </para>
/// </summary>
public sealed class EctuneDriver(IEcuLink link) {
    /// <summary>The speed to open a serial port at. The ECU's own is 39062 baud, close enough to it.</summary>
    public const int BaudRate = 38400;

    private const byte Handshake = 0x10;
    private const byte HandshakeReply = 0xCD;
    private const byte FullRequest = 0x20;
    private const byte ShortRequest = 0x30;
    private const byte ClearCodesRequest = 0x50;

    /// <summary>
    /// A command of the ECU can wait for five more bytes, so five handshakes can be swallowed
    /// before one is answered. The seventh is one to spare: the last of the five can set off a
    /// reply of its own, which has to pass first.
    /// </summary>
    private const int HandshakeTries = 7;

    /// <summary>
    /// The frame with everything: request 20h, 51 bytes and their sum. The names are of the values
    /// that follow an engine input when it alone is changed; the others carry the address the ECU
    /// keeps them at.
    /// </summary>
    public static DatalogLayout FullFrame { get; } = new([
        ("ect", 1), ("iat", 1), ("o2", 1), ("ram_0BC", 1), ("map", 1), ("tps", 1), ("rpm_period", 2), ("ram_3B1", 1),
        ("row_low_cam", 1), ("row_high_cam", 1), ("column", 1), ("ram_11A", 1), ("ram_11B", 1), ("ram_11C", 1), ("ram_11D", 1),
        ("speed", 1), ("injector", 2), ("ignition", 1), ("ignition_table", 1), ("ram_3B0", 1), ("ram_3B2", 1), ("ram_3B3", 1),
        ("ram_3D2", 1), ("battery", 1), ("ram_168", 1), ("ram_158", 2), ("ram_304", 2), ("ram_15C", 2), ("ram_162", 1),
        ("ram_412", 1), ("ram_252", 1), ("ram_253", 1), ("ram_23B", 1), ("ram_408", 1), ("ram_409", 1), ("ram_41B", 1),
        ("ram_41C", 1), ("ram_41A", 1), ("ram_410", 1), ("ram_067", 1), ("ram_3D5", 1), ("ram_1EA", 1), ("ram_1EC", 1),
        ("ram_1E2", 1), ("ram_382", 2),
    ]);

    /// <summary>The short frame, for a higher rate: request 30h, 23 bytes and their sum.</summary>
    public static DatalogLayout ShortFrame { get; } = new([
        ("ect", 1), ("iat", 1), ("o2", 1), ("map", 1), ("tps", 1), ("speed", 1), ("rpm_period", 2), ("ram_0C6", 2), ("ram_0C8", 2),
        ("ram_0CD", 1), ("row_low_cam", 1), ("row_high_cam", 1), ("column", 1), ("injector", 2), ("ignition", 1), ("ram_3D2", 1),
        ("ram_41C", 1), ("ram_067", 1), ("ram_3D5", 1),
    ]);

    private readonly byte[] scratch = new byte[256];
    private bool inStep;

    /// <summary>How long a whole reply may take. A full frame is on the line for 14 ms.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// How long the line must be silent to be taken as quiet. The ECU sends a reply's bytes back
    /// to back, a quarter of a millisecond each; the rest is for the USB adapter, which hands
    /// bytes over in lumps.
    /// </summary>
    public TimeSpan Quiet { get; init; } = TimeSpan.FromMilliseconds(50);

    /// <summary>Engine speed from the time between ignition pulses the ECU reports as "rpm_period".</summary>
    public static double Rpm(int period) => period == 0 ? 0 : 1_875_000.0 / period;

    /// <summary>
    /// Finds the ECU: true when it answers the handshake. It is also what brings the two sides
    /// back in step, whatever was on the line before.
    /// </summary>
    public bool Connect() {
        Flush(TimeSpan.Zero);
        for (var attempt = 0; attempt < HandshakeTries; attempt++) {
            link.Write([Handshake]);
            var (count, first) = Drain(Timeout);
            if (count == 1 && first == HandshakeReply) return inStep = true;
        }
        return false;
    }

    /// <summary>
    /// Asks for one frame of <paramref name="layout"/>, <see cref="FullFrame"/> or <see cref="ShortFrame"/>,
    /// into <paramref name="frame"/>. After anything but a good frame the line is left quiet and
    /// empty, and the next call finds the ECU again before it asks.
    /// </summary>
    public ReadOutcome Read(DatalogLayout layout, Span<byte> frame) {
        var request = ReferenceEquals(layout, FullFrame) ? FullRequest
            : ReferenceEquals(layout, ShortFrame) ? ShortRequest
            : throw new ArgumentException("the layout is not one of this protocol's", nameof(layout));
        if (frame.Length != layout.Length) throw new ArgumentException($"the frame is of {layout.Length} bytes", nameof(frame));
        if (!inStep && !Connect()) return ReadOutcome.NoReply;

        var reply = scratch.AsSpan(0, layout.Length + 1);
        link.Write([request]);
        var got = link.ReadExact(reply, Timeout);
        var outcome = got == 0 ? ReadOutcome.NoReply
            : got < reply.Length ? ReadOutcome.CutShort
            : Sum(reply[..^1]) != reply[^1] ? ReadOutcome.BadCheck
            : ReadOutcome.Good;
        if (outcome == ReadOutcome.Good) {
            reply[..^1].CopyTo(frame);
        } else {
            Flush(Quiet);
        }
        return outcome;
    }

    /// <summary>Has the ECU forget its stored fault codes. A fault that is still there is stored again within seconds.</summary>
    public bool ClearCodes() {
        if (!inStep && !Connect()) return false;
        link.Write([ClearCodesRequest]);
        var reply = scratch.AsSpan(0, 1);
        if (link.ReadExact(reply, Timeout) == 1 && reply[0] == ClearCodesRequest) return true;
        Flush(Quiet);
        return false;
    }

    /// <summary>The check at the end of a frame: the sum of its bytes, the carries dropped.</summary>
    public static byte Sum(ReadOnlySpan<byte> bytes) {
        byte sum = 0;
        foreach (var b in bytes) sum += b;
        return sum;
    }

    /// <summary>Waits for the line to go quiet, throws away what came, and marks the two sides out of step.</summary>
    private void Flush(TimeSpan firstWait) {
        inStep = false;
        Drain(firstWait);
        link.DiscardInput();
    }

    /// <summary>
    /// Reads until nothing comes: up to <paramref name="firstWait"/> for the first byte, then for
    /// as long as bytes keep coming. Returns how many came, and the first of them.
    /// </summary>
    private (int Count, byte First) Drain(TimeSpan firstWait) {
        var count = 0;
        byte first = 0;
        var wait = firstWait;
        while (link.Read(scratch, wait) is var read and > 0) {
            if (count == 0) first = scratch[0];
            count += read;
            wait = Quiet;
        }
        return (count, first);
    }
}
