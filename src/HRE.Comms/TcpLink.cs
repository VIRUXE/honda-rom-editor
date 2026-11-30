using System.Globalization;
using System.Net.Sockets;

namespace HRE.Comms;

/// <summary>
/// A TCP connection that carries the bytes of a serial line and nothing else: the virtual ECU's
/// serial socket, or a serial port shared over a network.
/// </summary>
public sealed class TcpLink : IEcuLink {
    private readonly Socket socket;

    private TcpLink(Socket socket, string name) {
        this.socket = socket;
        Name = name;
    }

    public string Name { get; }

    /// <summary>Connects to <paramref name="host"/>, giving up after <paramref name="timeout"/>.</summary>
    public static TcpLink Connect(string host, int port, TimeSpan timeout) {
        var name = string.Create(CultureInfo.InvariantCulture, $"{host}:{port}");
        // No delay: a request is a few bytes and must leave at once, not wait for more to send.
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try {
            using var limit = new CancellationTokenSource(timeout);
            socket.ConnectAsync(host, port, limit.Token).AsTask().GetAwaiter().GetResult();
            return new TcpLink(socket, name);
        } catch (Exception e) when (e is SocketException or OperationCanceledException or ArgumentException) {
            socket.Dispose();
            throw new LinkException($"could not connect to {name}: {(e is OperationCanceledException ? "nothing answered in time" : e.Message)}", e);
        }
    }

    public void Write(ReadOnlySpan<byte> data) {
        try {
            while (!data.IsEmpty) data = data[socket.Send(data)..];
        } catch (Exception e) when (IsLoss(e)) {
            throw Lost(e);
        }
    }

    public int Read(Span<byte> buffer, TimeSpan timeout) {
        if (buffer.IsEmpty) return 0;
        int read;
        try {
            // Waiting for the socket to be readable, not a receive with a timeout: a receive
            // that times out leaves a socket in a state it cannot be used in.
            if (!socket.Poll(timeout > TimeSpan.Zero ? timeout : TimeSpan.Zero, SelectMode.SelectRead)) return 0;
            read = socket.Receive(buffer);
        } catch (Exception e) when (IsLoss(e)) {
            throw Lost(e);
        }
        // Readable with nothing to read is how a socket says the other end has closed.
        return read > 0 ? read : throw new LinkException($"{Name} closed the connection");
    }

    public void DiscardInput() {
        Span<byte> scratch = stackalloc byte[256];
        try {
            while (socket.Available > 0 && socket.Receive(scratch) > 0) { }
        } catch (Exception e) when (IsLoss(e)) {
            throw Lost(e);
        }
    }

    public void Dispose() => socket.Dispose();

    private static bool IsLoss(Exception e) => e is SocketException or ObjectDisposedException;

    private LinkException Lost(Exception e) => new($"the connection to {Name} was lost: {e.Message}", e);
}
