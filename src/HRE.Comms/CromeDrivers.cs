namespace HRE.Comms;

/// <summary>
/// CROME's single-byte protocol (QD2): one byte asks for one value, and one byte comes back.
/// There is no check on a reply, so a frame is good when every answer came.
/// <para>
/// A request for a value also has the ECU keep the byte after it, and request 08h hands that one
/// over: so the two halves of a two-byte value are of the same moment. A request below 10h starts
/// a command that takes up to three more bytes and never gives up waiting for them, so after a
/// missing answer the driver repeats the handshake until it is answered.
/// </para>
/// </summary>
public sealed class CromeQd2Driver(IEcuLink link, CromeQd2Plan plan) : IDatalogDriver {
    /// <summary>The speed to open a serial port at. The ECU's own is 39062 baud, close enough to it.</summary>
    public const int BaudRate = 38400;

    private const byte Handshake = 0xAB;
    private const byte HandshakeReply = 0xCD;
    private const byte HighByteRequest = 0x08;

    /// <summary>
    /// A command can swallow three handshakes, the third of them answered with one byte that is
    /// not the handshake's; the fourth is then answered. The fifth is one to spare.
    /// </summary>
    private const int HandshakeTries = 5;

    private readonly DatalogLine line = new(link);

    public DatalogLayout Layout => plan.Layout;

    /// <summary>How long one answer may take.</summary>
    public TimeSpan Timeout { get => line.Timeout; init => line.Timeout = value; }

    /// <summary>How long the line must be silent to be taken as quiet.</summary>
    public TimeSpan Quiet { get => line.Quiet; init => line.Quiet = value; }

    public bool Connect() => line.Handshake(Handshake, HandshakeReply, HandshakeTries);

    public ReadOutcome Read(Span<byte> frame) {
        if (frame.Length != Layout.Length) throw new ArgumentException($"the frame is of {Layout.Length} bytes", nameof(frame));
        if (!line.InStep && !Connect()) return ReadOutcome.NoReply;

        Span<byte> values = stackalloc byte[Layout.Length];
        var got = 0;
        for (var n = 0; n < Layout.Channels.Count; n++) {
            var channel = Layout.Channels[n];
            if (!Ask(plan.Requests[n], values, got) || (channel.Size == 2 && !Ask(HighByteRequest, values, got + 1))) {
                line.Lost();
                return got == 0 ? ReadOutcome.NoReply : ReadOutcome.CutShort;
            }
            got += channel.Size;
        }
        values.CopyTo(frame);
        return ReadOutcome.Good;
    }

    private bool Ask(byte request, Span<byte> values, int at) {
        line.Link.Write([request]);
        return line.ReadExact(values.Slice(at, 1)) == 1;
    }
}

/// <summary>
/// CROME's framed protocol (QD3): one byte asks, and the ECU answers with that byte, the number
/// of values, the values and a last byte that is the sum of all before it.
/// <para>
/// The ECU keeps nothing between requests: a byte that reaches it during a frame ends the frame
/// and is answered by itself. So after a bad reply it is enough to let the line go quiet.
/// </para>
/// </summary>
public sealed class CromeQd3Driver : IDatalogDriver {
    /// <summary>The speed to open a serial port at. The ECU's own is 39062 baud, close enough to it.</summary>
    public const int BaudRate = 38400;

    private const byte Handshake = 0xAB;
    private const byte HandshakeReply = 0xBC;
    private const byte FrameRequest = 0x46;

    private readonly DatalogLine line;
    private readonly byte[] reply;

    public CromeQd3Driver(IEcuLink link, DatalogLayout layout) {
        if (layout.Length > byte.MaxValue) throw new ArgumentException("a frame holds at most 255 values", nameof(layout));
        line = new DatalogLine(link);
        Layout = layout;
        reply = new byte[2 + layout.Length + 1];
    }

    public DatalogLayout Layout { get; }

    /// <summary>How long a whole reply may take. A frame of 38 values is on the line for 12 ms.</summary>
    public TimeSpan Timeout { get => line.Timeout; init => line.Timeout = value; }

    /// <summary>How long the line must be silent to be taken as quiet.</summary>
    public TimeSpan Quiet { get => line.Quiet; init => line.Quiet = value; }

    public bool Connect() => line.Handshake(Handshake, HandshakeReply, 2);

    public ReadOutcome Read(Span<byte> frame) {
        if (frame.Length != Layout.Length) throw new ArgumentException($"the frame is of {Layout.Length} bytes", nameof(frame));
        if (!line.InStep && !Connect()) return ReadOutcome.NoReply;

        line.Link.Write([FrameRequest]);
        var got = line.ReadExact(reply);
        var outcome = got == 0 ? ReadOutcome.NoReply
            : got < reply.Length ? ReadOutcome.CutShort
            : reply[0] != FrameRequest || reply[1] != Layout.Length || DatalogLayout.Sum(reply.AsSpan(..^1)) != reply[^1] ? ReadOutcome.BadCheck
            : ReadOutcome.Good;
        if (outcome == ReadOutcome.Good) {
            reply.AsSpan(2, Layout.Length).CopyTo(frame);
        } else {
            line.Lost();
        }
        return outcome;
    }
}
