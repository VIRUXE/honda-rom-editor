using System.Diagnostics;

namespace HRE.Comms;

/// <summary>The link could not be opened, or was lost while in use.</summary>
public sealed class LinkException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// A line that carries bytes to an ECU or a device and back, and knows nothing of what they mean:
/// a serial port, a TCP socket, or a script in a test. The protocol drivers are written against
/// this and so run unchanged on all three.
/// <para>
/// A link is used by one thread at a time. No read waits for ever: each takes the time it may
/// wait, so the loop that drives a link can look between reads whether it has been told to stop.
/// A link that is lost (the cable pulled, the other end gone) throws <see cref="LinkException"/>.
/// </para>
/// </summary>
public interface IEcuLink : IDisposable {
    /// <summary>What the link is, for a message: "COM3 at 38400 baud", "127.0.0.1:47811".</summary>
    string Name { get; }

    /// <summary>Sends every byte of <paramref name="data"/>.</summary>
    void Write(ReadOnlySpan<byte> data);

    /// <summary>
    /// Reads what has arrived, at most <paramref name="buffer"/> full, waiting up to
    /// <paramref name="timeout"/> for the first byte. Returns the number of bytes read: zero when
    /// none came in that time. A timeout of zero takes only what is already there.
    /// </summary>
    int Read(Span<byte> buffer, TimeSpan timeout);

    /// <summary>
    /// Throws away what has arrived and has not been read. A driver does this after a bad frame,
    /// so that the next request is not answered by the tail of the last reply.
    /// </summary>
    void DiscardInput();
}

/// <summary>Reads built on <see cref="IEcuLink.Read"/> that every driver needs.</summary>
public static class EcuLink {
    /// <summary>
    /// Fills <paramref name="buffer"/>, waiting up to <paramref name="timeout"/> for all of it.
    /// Returns the number of bytes read, which is less than the buffer's length when the time ran
    /// out first; the bytes that did come are at the start of the buffer.
    /// </summary>
    public static int ReadExact(this IEcuLink link, Span<byte> buffer, TimeSpan timeout) {
        var clock = Stopwatch.StartNew();
        var got = 0;
        while (got < buffer.Length) {
            var left = timeout - clock.Elapsed;
            var read = link.Read(buffer[got..], left > TimeSpan.Zero ? left : TimeSpan.Zero);
            if (read == 0) break;
            got += read;
        }
        return got;
    }
}
