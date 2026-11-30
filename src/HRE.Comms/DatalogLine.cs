namespace HRE.Comms;

/// <summary>
/// What the request-and-reply drivers share: the two waits, the handshake that finds an ECU, and
/// what is done with the line after a bad reply.
/// </summary>
internal sealed class DatalogLine(IEcuLink link) {
    private readonly byte[] scratch = new byte[256];

    public IEcuLink Link => link;

    /// <summary>How long a whole reply may take.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// How long the line must be silent to be taken as quiet. An ECU sends a reply's bytes back to
    /// back, a quarter of a millisecond each at 38400 baud; the rest is for the USB adapter, which
    /// hands bytes over in lumps.
    /// </summary>
    public TimeSpan Quiet { get; set; } = TimeSpan.FromMilliseconds(50);

    /// <summary>True from an answered handshake until a reply goes wrong.</summary>
    public bool InStep { get; private set; }

    /// <summary>
    /// Empties the line and sends <paramref name="request"/> until it is answered with
    /// <paramref name="reply"/> and nothing else, <paramref name="tries"/> times at most. An ECU
    /// that took an earlier byte for the start of a command swallows the first of them, and may
    /// answer that command instead; whatever comes is let pass before the next is sent.
    /// </summary>
    public bool Handshake(byte request, byte reply, int tries) {
        Flush(TimeSpan.Zero);
        for (var attempt = 0; attempt < tries; attempt++) {
            if (Ask(request) == reply) return InStep = true;
        }
        return false;
    }

    /// <summary>
    /// Sends <paramref name="request"/> and lets pass whatever it sets off. Returns the answer
    /// when it was one byte and nothing else, and null otherwise.
    /// </summary>
    public byte? Ask(byte request) {
        link.Write([request]);
        var (count, first) = Drain(Timeout);
        return count == 1 ? first : null;
    }

    /// <summary>Fills <paramref name="buffer"/> within <see cref="Timeout"/>; returns how many bytes came.</summary>
    public int ReadExact(Span<byte> buffer) => link.ReadExact(buffer, Timeout);

    /// <summary>After a bad reply: waits for the line to go quiet, throws away what came, and marks the two sides out of step.</summary>
    public void Lost() => Flush(Quiet);

    private void Flush(TimeSpan firstWait) {
        InStep = false;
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
