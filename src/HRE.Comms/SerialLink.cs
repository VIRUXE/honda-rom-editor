using System.Globalization;
using System.IO.Ports;

namespace HRE.Comms;

/// <summary>
/// A serial port: eight data bits, no parity, one stop bit, no flow control, which is what the
/// ECUs and the ROM emulators all use. Only the speed differs between them.
/// </summary>
public sealed class SerialLink : IEcuLink {
    /// <summary>How long a write may take before the port is given up as stuck.</summary>
    private const int WriteTimeoutMs = 2000;

    private readonly SerialPort port;
    private readonly byte[] incoming = new byte[4096];

    private SerialLink(SerialPort port) {
        this.port = port;
        Name = string.Create(CultureInfo.InvariantCulture, $"{port.PortName} at {port.BaudRate} baud");
    }

    public string Name { get; }

    /// <summary>Opens <paramref name="portName"/> ("COM3") at <paramref name="baudRate"/>.</summary>
    public static SerialLink Open(string portName, int baudRate) {
        SerialPort? port = null;
        try {
            port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One) {
                Handshake = Handshake.None,
                WriteTimeout = WriteTimeoutMs,
            };
            port.Open();
            return new SerialLink(port);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) {
            port?.Dispose();
            throw new LinkException($"could not open {portName}: {WhyNot(e)}", e);
        }
    }

    private static string WhyNot(Exception e) => e switch {
        UnauthorizedAccessException => "another program is using it",
        FileNotFoundException => "there is no such serial port",
        _ => e.Message,
    };

    public void Write(ReadOnlySpan<byte> data) {
        try {
            port.BaseStream.Write(data);
        } catch (Exception e) when (e is TimeoutException || IsLoss(e)) {
            throw Lost(e);
        }
    }

    public int Read(Span<byte> buffer, TimeSpan timeout) {
        if (buffer.IsEmpty) return 0;
        try {
            // With a read timeout set, the port hands over what it has as soon as one byte is
            // there, and says so with an exception when the time passes with none.
            port.ReadTimeout = (int)Math.Clamp(Math.Ceiling(timeout.TotalMilliseconds), 0, int.MaxValue);
            var read = port.Read(incoming, 0, Math.Min(buffer.Length, incoming.Length));
            incoming.AsSpan(0, read).CopyTo(buffer);
            return read;
        } catch (TimeoutException) {
            return 0;
        } catch (Exception e) when (IsLoss(e)) {
            throw Lost(e);
        }
    }

    public void DiscardInput() {
        try {
            port.DiscardInBuffer();
        } catch (Exception e) when (IsLoss(e)) {
            throw Lost(e);
        }
    }

    public void Dispose() => port.Dispose();

    /// <summary>What the port throws once its device is gone: a USB adapter pulled out, mostly.</summary>
    private static bool IsLoss(Exception e) => e is IOException or UnauthorizedAccessException or InvalidOperationException;

    private LinkException Lost(Exception e) => new($"the connection on {port.PortName} was lost: {e.Message}", e);
}
