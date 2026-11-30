using System.Globalization;

namespace HRE.Comms;

/// <summary>A driver wrote something its script did not expect.</summary>
public sealed class ScriptException(string message) : Exception(message);

/// <summary>
/// A link that plays a script: the bytes a driver is expected to write, each followed by the
/// bytes the other end then sends. It is how the protocol drivers are tested with no ECU: a good
/// exchange, a reply with a bad checksum, a reply cut short, no reply at all.
/// <para>
/// Time does not pass here. A read with nothing to give returns zero at once, as a read on a real
/// link does when its time is up, so a test of a timeout takes no time.
/// </para>
/// </summary>
public sealed class ScriptedLink : IEcuLink {
    private readonly Queue<(byte[] Request, byte[] Reply)> steps = new();
    private readonly Queue<byte> arrived = new();
    private readonly List<byte> written = [];
    private int matched;
    private int stepNumber = 1;

    public string Name => "script";

    /// <summary>Every byte written to the link, in order.</summary>
    public IReadOnlyList<byte> Written => written;

    /// <summary>How many times the input was discarded.</summary>
    public int Discards { get; private set; }

    /// <summary>True when every step of the script has been played and every byte sent has been read or discarded.</summary>
    public bool Finished {
        get {
            Advance();
            return steps.Count == 0 && arrived.Count == 0;
        }
    }

    /// <summary>
    /// The next step: when exactly <paramref name="request"/> has been written, in one write or
    /// several, <paramref name="reply"/> arrives. An empty reply is an ECU that does not answer.
    /// </summary>
    public ScriptedLink Expect(ReadOnlySpan<byte> request, ReadOnlySpan<byte> reply) {
        if (request.IsEmpty) throw new ArgumentException("a request has at least one byte", nameof(request));
        steps.Enqueue((request.ToArray(), reply.ToArray()));
        return this;
    }

    /// <summary>
    /// The next step: <paramref name="bytes"/> arrive without being asked for, as soon as the
    /// step before is done. For an ECU that streams, or for noise on the line.
    /// </summary>
    public ScriptedLink Arrive(ReadOnlySpan<byte> bytes) {
        steps.Enqueue(([], bytes.ToArray()));
        return this;
    }

    public void Write(ReadOnlySpan<byte> data) {
        written.AddRange(data);
        foreach (var b in data) {
            Advance();
            if (!steps.TryPeek(out var step)) throw new ScriptException($"the script has ended, and {Hex([b])} was written");
            if (step.Request[matched] != b) {
                throw new ScriptException($"step {stepNumber} expects {Hex(step.Request)}, but byte {matched + 1} written was {Hex([b])}");
            }
            if (++matched == step.Request.Length) Complete();
        }
    }

    public int Read(Span<byte> buffer, TimeSpan timeout) {
        Advance();
        var read = 0;
        while (read < buffer.Length && arrived.TryDequeue(out var b)) buffer[read++] = b;
        return read;
    }

    public void DiscardInput() {
        Advance();
        arrived.Clear();
        Discards++;
    }

    public void Dispose() { }

    /// <summary>Plays the steps at the head of the script that wait for nothing to be written.</summary>
    private void Advance() {
        while (matched == 0 && steps.TryPeek(out var step) && step.Request.Length == 0) Complete();
    }

    private void Complete() {
        foreach (var b in steps.Dequeue().Reply) arrived.Enqueue(b);
        matched = 0;
        stepNumber++;
    }

    private static string Hex(ReadOnlySpan<byte> bytes) => string.Join(' ', bytes.ToArray().Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));
}
