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
public sealed class EctuneDriver : IDatalogDriver {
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

    private readonly DatalogLine line;
    private readonly byte request;
    private readonly byte[] reply;

    /// <summary>A driver that asks for frames of <paramref name="layout"/>: <see cref="FullFrame"/> or <see cref="ShortFrame"/>.</summary>
    public EctuneDriver(IEcuLink link, DatalogLayout layout) {
        request = ReferenceEquals(layout, FullFrame) ? FullRequest
            : ReferenceEquals(layout, ShortFrame) ? ShortRequest
            : throw new ArgumentException("the layout is not one of this protocol's", nameof(layout));
        line = new DatalogLine(link);
        Layout = layout;
        reply = new byte[layout.Length + 1];
    }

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

    public DatalogLayout Layout { get; }

    /// <summary>How long a whole reply may take. A full frame is on the line for 14 ms.</summary>
    public TimeSpan Timeout { get => line.Timeout; init => line.Timeout = value; }

    /// <summary>How long the line must be silent to be taken as quiet.</summary>
    public TimeSpan Quiet { get => line.Quiet; init => line.Quiet = value; }

    public bool Connect() => line.Handshake(Handshake, HandshakeReply, HandshakeTries);

    public ReadOutcome Read(Span<byte> frame) {
        if (frame.Length != Layout.Length) throw new ArgumentException($"the frame is of {Layout.Length} bytes", nameof(frame));
        if (!line.InStep && !Connect()) return ReadOutcome.NoReply;

        line.Link.Write([request]);
        var got = line.ReadExact(reply);
        var outcome = got == 0 ? ReadOutcome.NoReply
            : got < reply.Length ? ReadOutcome.CutShort
            : DatalogLayout.Sum(reply.AsSpan(..^1)) != reply[^1] ? ReadOutcome.BadCheck
            : ReadOutcome.Good;
        if (outcome == ReadOutcome.Good) {
            reply.AsSpan(..^1).CopyTo(frame);
        } else {
            line.Lost();
        }
        return outcome;
    }

    /// <summary>Has the ECU forget its stored fault codes. A fault that is still there is stored again within seconds.</summary>
    public bool ClearCodes() {
        if (!line.InStep && !Connect()) return false;
        line.Link.Write([ClearCodesRequest]);
        Span<byte> answer = stackalloc byte[1];
        if (line.ReadExact(answer) == 1 && answer[0] == ClearCodesRequest) return true;
        line.Lost();
        return false;
    }
}
