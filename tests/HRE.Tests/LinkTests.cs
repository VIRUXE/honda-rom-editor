using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using HRE.Comms;

namespace HRE.Tests;

/// <summary>The scripted link: what a driver's tests are written with.</summary>
public class ScriptedLinkTests {
    private static readonly TimeSpan Soon = TimeSpan.FromMilliseconds(50);

    [Fact]
    public void TheReplyArrivesOnceTheRequestIsWritten() {
        using var link = new ScriptedLink().Expect([0x20, 0x05, 0x10], [0x00, 0x0F]).Expect([0x21], [0x01]);
        var buffer = new byte[8];
        Assert.Equal(0, link.Read(buffer, Soon));

        // A request written in two parts is still the request; nothing arrives before its last byte.
        link.Write([0x20, 0x05]);
        Assert.Equal(0, link.Read(buffer, Soon));
        link.Write([0x10]);
        Assert.Equal(2, link.Read(buffer, Soon));
        Assert.Equal([0x00, 0x0F], buffer[..2]);
        Assert.False(link.Finished);

        link.Write([0x21]);
        Assert.Equal(1, link.Read(buffer.AsSpan(0, 1), Soon));
        Assert.Equal(0x01, buffer[0]);
        Assert.True(link.Finished);
        Assert.Equal([0x20, 0x05, 0x10, 0x21], link.Written);
        Assert.Equal("script", link.Name);
    }

    [Fact]
    public void AReadTakesNoMoreThanTheBufferHolds() {
        using var link = new ScriptedLink().Expect([0x01], [0xA0, 0xA1, 0xA2]);
        link.Write([0x01]);
        var buffer = new byte[2];
        Assert.Equal(2, link.Read(buffer, Soon));
        Assert.Equal([0xA0, 0xA1], buffer);
        Assert.False(link.Finished);
        Assert.Equal(1, link.Read(buffer, Soon));
        Assert.Equal(0xA2, buffer[0]);
        Assert.True(link.Finished);
    }

    [Fact]
    public void AWrongByteIsNamedWithItsStep() {
        using var link = new ScriptedLink().Expect([0x10], [0x00]).Expect([0x20, 0x05], [0x00]);
        link.Write([0x10]);
        var e = Assert.Throws<ScriptException>(() => link.Write([0x20, 0x06]));
        Assert.Equal("step 2 expects 20 05, but byte 2 written was 06", e.Message);
    }

    [Fact]
    public void WritingPastTheEndOfTheScriptIsAnError() {
        using var link = new ScriptedLink().Expect([0x10], []);
        link.Write([0x10]);
        Assert.True(link.Finished);
        var e = Assert.Throws<ScriptException>(() => link.Write([0x11]));
        Assert.Equal("the script has ended, and 11 was written", e.Message);
        Assert.Throws<ArgumentException>(() => new ScriptedLink().Expect([], [0x00]));
    }

    [Fact]
    public void BytesArriveUnasked() {
        // Noise before the first request, and a stream after the reply to it.
        using var link = new ScriptedLink().Arrive([0xFF]).Expect([0x10], [0x01]).Arrive([0x02, 0x03]);
        var buffer = new byte[8];
        Assert.Equal(1, link.Read(buffer, Soon));
        Assert.Equal(0xFF, buffer[0]);
        link.Write([0x10]);
        Assert.Equal(3, link.Read(buffer, Soon));
        Assert.Equal([0x01, 0x02, 0x03], buffer[..3]);
        Assert.True(link.Finished);
    }

    [Fact]
    public void DiscardingDropsWhatHasArrivedAndOnlyThat() {
        // A bad reply is thrown away; the request is made again and answered.
        using var link = new ScriptedLink().Expect([0x10], [0xEE, 0xEE, 0xEE]).Expect([0x10], [0x01]);
        link.Write([0x10]);
        var buffer = new byte[1];
        Assert.Equal(1, link.Read(buffer, Soon));
        link.DiscardInput();
        Assert.Equal(0, link.Read(buffer, Soon));
        link.Write([0x10]);
        Assert.Equal(1, link.Read(buffer, Soon));
        Assert.Equal(0x01, buffer[0]);
        Assert.Equal(1, link.Discards);
        Assert.True(link.Finished);
    }

    [Fact]
    public void ReadExactStopsWhenNothingMoreComes() {
        using var link = new ScriptedLink().Expect([0x10], [0x01, 0x02, 0x03]);
        link.Write([0x10]);
        var buffer = new byte[5];
        var clock = Stopwatch.StartNew();
        // Three of the five came. The script has no time, so the ten seconds are not waited.
        Assert.Equal(3, link.ReadExact(buffer, TimeSpan.FromSeconds(10)));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5));
        Assert.Equal([0x01, 0x02, 0x03, 0x00, 0x00], buffer);
    }
}

/// <summary>The TCP link, against a socket on this computer.</summary>
public sealed class TcpLinkTests : IDisposable {
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly TcpLink link;
    private readonly Socket far;

    public TcpLinkTests() {
        listener.Start();
        link = TcpLink.Connect("127.0.0.1", Port, Long);
        far = listener.AcceptSocket();
    }

    private int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    public void Dispose() {
        link.Dispose();
        far.Dispose();
        listener.Dispose();
    }

    [Fact]
    public void BytesGoBothWays() {
        Assert.Equal($"127.0.0.1:{Port}", link.Name);
        link.Write([0x20, 0x05, 0x10, 0x0C, 0xBF]);
        var got = new byte[5];
        far.ReceiveTimeout = 5000;
        var n = 0;
        while (n < got.Length) n += far.Receive(got, n, got.Length - n, SocketFlags.None);
        Assert.Equal([0x20, 0x05, 0x10, 0x0C, 0xBF], got);

        far.Send([0x00, 0x0F, 0x21]);
        var buffer = new byte[16];
        Assert.Equal(3, link.ReadExact(buffer.AsSpan(0, 3), Long));
        Assert.Equal([0x00, 0x0F, 0x21], buffer[..3]);
    }

    [Fact]
    public void AReadWithNothingToReadWaitsItsTimeAndNoLonger() {
        var buffer = new byte[4];
        var clock = Stopwatch.StartNew();
        Assert.Equal(0, link.Read(buffer, TimeSpan.FromMilliseconds(150)));
        Assert.InRange(clock.ElapsedMilliseconds, 120, 2000);

        clock.Restart();
        Assert.Equal(0, link.Read(buffer, TimeSpan.Zero));
        Assert.True(clock.ElapsedMilliseconds < 100);

        // The link is as good as before: a timeout is not an error.
        far.Send([0x42]);
        Assert.Equal(1, link.Read(buffer, Long));
        Assert.Equal(0x42, buffer[0]);
    }

    [Fact]
    public async Task ReadExactGathersAReplyThatComesInParts() {
        var sender = Task.Run(async () => {
            far.Send([0x01, 0x02]);
            await Task.Delay(100);
            far.Send([0x03]);
            await Task.Delay(100);
            far.Send([0x04, 0x05]);
        });
        var buffer = new byte[5];
        Assert.Equal(5, link.ReadExact(buffer, Long));
        Assert.Equal([0x01, 0x02, 0x03, 0x04, 0x05], buffer);
        await sender;
    }

    [Fact]
    public void ReadExactGivesWhatCameWhenTheTimeRunsOut() {
        far.Send([0x01, 0x02]);
        var buffer = new byte[5];
        var clock = Stopwatch.StartNew();
        Assert.Equal(2, link.ReadExact(buffer, TimeSpan.FromMilliseconds(200)));
        Assert.InRange(clock.ElapsedMilliseconds, 170, 2000);
        Assert.Equal([0x01, 0x02], buffer[..2]);
    }

    [Fact]
    public void DiscardingDropsWhatHasArrived() {
        far.Send(new byte[1000]);
        var buffer = new byte[4];
        // Wait until the bytes are here: reading one says so.
        Assert.Equal(1, link.Read(buffer.AsSpan(0, 1), Long));
        Thread.Sleep(100);
        link.DiscardInput();
        Assert.Equal(0, link.Read(buffer, TimeSpan.FromMilliseconds(100)));
        far.Send([0x07]);
        Assert.Equal(1, link.Read(buffer, Long));
        Assert.Equal(0x07, buffer[0]);
    }

    [Fact]
    public void TheOtherEndClosingIsALostLink() {
        far.Send([0x09]);
        far.Shutdown(SocketShutdown.Both);
        far.Close();
        var buffer = new byte[4];
        // What was sent before the close is still read.
        Assert.Equal(1, link.Read(buffer, Long));
        var e = Assert.Throws<LinkException>(() => link.Read(buffer, Long));
        Assert.Equal($"127.0.0.1:{Port} closed the connection", e.Message);
    }

    [Fact]
    public void NothingListeningIsSaidPlainly() {
        int free;
        using (var probe = new TcpListener(IPAddress.Loopback, 0)) {
            probe.Start();
            free = ((IPEndPoint)probe.LocalEndpoint).Port;
        }
        var e = Assert.Throws<LinkException>(() => TcpLink.Connect("127.0.0.1", free, Long));
        Assert.StartsWith($"could not connect to 127.0.0.1:{free}: ", e.Message);
        Assert.IsType<SocketException>(e.InnerException);
    }
}

/// <summary>The serial link, as far as it goes with no serial port: what it says when the port is not there.</summary>
public class SerialLinkTests {
    [Fact]
    public void APortThatDoesNotExistIsSaidPlainly() {
        var taken = SerialPort.GetPortNames();
        var name = Enumerable.Range(200, 56).Select(n => $"COM{n}").First(n => !taken.Contains(n, StringComparer.OrdinalIgnoreCase));
        var e = Assert.Throws<LinkException>(() => SerialLink.Open(name, 38400));
        Assert.Equal($"could not open {name}: there is no such serial port", e.Message);
    }
}

/// <summary>
/// The virtual ECU: hondaecu-cli running a ROM in real time, with its serial line on a TCP socket
/// of this computer. Found in <c>HRE_HONDAECU</c>, or as its build output in the workspace.
/// </summary>
internal sealed partial class VirtualEcu : IDisposable {
    private readonly Process process;

    /// <summary>What it has printed since it said where its sockets are.</summary>
    private readonly ConcurrentQueue<string> printed = new();

    public static string? Executable { get; } = Locate();

    /// <summary>The port the ECU's serial line is on.</summary>
    public int LinePort { get; }

    /// <summary>The port that takes the engine's settings as lines of text; zero when it was not asked for.</summary>
    public int ControlPort { get; }

    /// <summary>The port of the Ostrich in the ECU's ROM socket; zero when it was not asked for.</summary>
    public int OstrichPort { get; }

    private static string? Locate() {
        var name = OperatingSystem.IsWindows() ? "hondaecu-cli.exe" : "hondaecu-cli";
        string?[] candidates = [Environment.GetEnvironmentVariable("HRE_HONDAECU"), Path.Combine(Workspace.Root, "hondaecu", "hondaecu-cli", "target", "release", name)];
        return candidates.FirstOrDefault(File.Exists);
    }

    private static readonly Lazy<string> Usage = new(ReadUsage);

    /// <summary>Whether the <c>serve</c> command of the ECU found says every one of <paramref name="words"/> in its usage, as a board it can model.</summary>
    public static bool Offers(params string[] words) => Executable is not null && words.All(w => Usage.Value.Contains(w, StringComparison.Ordinal));

    private static string ReadUsage() {
        var start = new ProcessStartInfo(Executable!, ["serve", "--help"]) {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var help = Process.Start(start)!;
        var said = help.StandardError.ReadToEndAsync();
        var usage = help.StandardOutput.ReadToEnd() + said.Result;
        help.WaitForExit();
        return usage;
    }

    /// <summary>
    /// Starts the ECU on <paramref name="romPath"/>, on a free port, for at most <paramref name="seconds"/>,
    /// on the board of <paramref name="ecu"/> (its <c>--ecu</c> answer) or, without one, on a P28.
    /// </summary>
    public VirtualEcu(string romPath, bool oneWire, int seconds, bool control = false, string? ecu = null, bool ostrich = false) {
        var start = new ProcessStartInfo(Executable!) {
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        string[] args = [
            "serve", romPath, "--line", "0", "--seconds", $"{seconds}",
            .. oneWire ? ["--one-wire"] : Array.Empty<string>(), .. control ? ["--control", "0"] : Array.Empty<string>(),
            .. ostrich ? ["--ostrich-tcp", "0"] : Array.Empty<string>(),
            .. ecu is null ? Array.Empty<string>() : ["--ecu", ecu],
        ];
        foreach (var arg in args) start.ArgumentList.Add(arg);
        process = Process.Start(start)!;
        // Its first lines, on the error stream, say which ports it took.
        var said = new List<string>();
        while (process.StandardError.ReadLine() is { } line) {
            said.Add(line);
            if (LineIsOn().Match(line) is { Success: true } onLine) LinePort = Port(onLine);
            if (ControlIsOn().Match(line) is { Success: true } onControl) ControlPort = Port(onControl);
            if (OstrichIsOn().Match(line) is { Success: true } onOstrich) OstrichPort = Port(onOstrich);
            if (LinePort != 0 && (ControlPort != 0 || !control) && (OstrichPort != 0 || !ostrich)) {
                // A real ECU, or emulator, has a processor of its own, and no other program on this
                // computer slows it down. With every core taken this one would stand still for longer
                // than the time a driver waits, and a test would fail for what no device does.
                process.PriorityClass = ProcessPriorityClass.AboveNormal;
                // Read on: a full pipe would stop it, and what it prints says why it let go of a line.
                _ = Listen(process.StandardError);
                return;
            }
        }
        Dispose();
        throw new InvalidOperationException($"the virtual ECU did not say where its sockets are: {string.Join(" | ", said)}");
    }

    private async Task Listen(StreamReader from) {
        try {
            while (await from.ReadLineAsync().ConfigureAwait(false) is { } line) printed.Enqueue(line);
        } catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) {
            // It was disposed of while this was reading.
        }
    }

    /// <summary>
    /// Runs <paramref name="test"/> on the serial line of an ECU that <paramref name="start"/> starts,
    /// and once more, twice at most, on a new one when the emulator hung up on a line that was good.
    /// <para>
    /// On Windows it takes a byte that comes just as its 50 ms wait for one runs out for a lost
    /// connection (error 997 of a receive with a timeout), and a driver that lets the line be quiet
    /// for 50 ms before it writes meets that moment. The byte is lost with the connection, so there
    /// is nothing to go on with. No other loss is tried again: an ECU whose program has stopped ends
    /// its process, and what it printed is in the failure.
    /// </para>
    /// </summary>
    public static void OnLine(Func<VirtualEcu> start, Action<VirtualEcu, TcpLink> test) {
        for (var again = 2; ; again--) {
            using var ecu = start();
            using var link = TcpLink.Connect("127.0.0.1", ecu.LinePort, TimeSpan.FromSeconds(5));
            try {
                test(ecu, link);
                return;
            } catch (LinkException e) {
                if (again > 0 && ecu.HungUp()) continue;
                throw new LinkException($"{e.Message}; the last the virtual ECU printed: {string.Join(" | ", ecu.printed.TakeLast(5))}", e);
            }
        }
    }

    /// <summary>
    /// Whether the emulator has let go of the serial line and runs on. Only for a line this side
    /// still holds open: it prints the same when the program on the line goes away.
    /// </summary>
    private bool HungUp() {
        // When the ECU's program stops, the line goes first and the process right after it.
        if (process.WaitForExit(TimeSpan.FromSeconds(1))) return false;
        return printed.Any(line => LineIsGone().IsMatch(line));
    }

    private static int Port(Match match) => int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);

    public void Dispose() {
        try {
            if (!process.HasExited) process.Kill();
        } catch (InvalidOperationException) {
            // It ended by itself in the meantime.
        }
        process.Dispose();
    }

    [GeneratedRegex(@"serial line .* on TCP 127\.0\.0\.1:(\d+)")]
    private static partial Regex LineIsOn();

    [GeneratedRegex(@"serial line: \S+ gone")]
    private static partial Regex LineIsGone();

    [GeneratedRegex(@"control channel is on TCP 127\.0\.0\.1:(\d+)")]
    private static partial Regex ControlIsOn();

    [GeneratedRegex(@"Ostrich .* is on TCP 127\.0\.0\.1:(\d+)")]
    private static partial Regex OstrichIsOn();
}

/// <summary>A test that talks to the virtual ECU; skipped when it or the ROM image is not there.</summary>
public sealed class VirtualEcuFactAttribute : FactAttribute {
    public VirtualEcuFactAttribute(params string[] requiredInWorkspace) {
        if (VirtualEcu.Executable is null) {
            Skip = "the virtual ECU, hondaecu-cli, was not found (set HRE_HONDAECU)";
            return;
        }
        var missing = requiredInWorkspace.Select(r => Path.Combine(Workspace.Root, r)).FirstOrDefault(p => !File.Exists(p));
        if (missing is not null) Skip = $"not in the workspace: {missing}";
    }
}

[Trait("Category", "Tools")]
public class VirtualEcuLinkTests {
    /// <summary>
    /// The factory ROM answers its tester over the TCP link: a request for twelve entries of its
    /// RAM list comes back as fifteen bytes that sum to zero, after the request's own five, the
    /// line being one wire.
    /// </summary>
    [VirtualEcuFact("hondaecu/test-roms/hondabase/ecu-roms/37820-P28-L50.bin")]
    public void TheFactoryRomAnswersItsTester() {
        using var ecu = new VirtualEcu(Workspace.P28Stock, oneWire: true, seconds: 30);
        using var link = TcpLink.Connect("127.0.0.1", ecu.LinePort, TimeSpan.FromSeconds(5));
        byte[] request = [0x20, 0x05, 0x10, 0x0C, 0xBF];
        var heard = new byte[request.Length + 15];
        var tries = 0;
        var clock = Stopwatch.StartNew();
        while (true) {
            tries++;
            link.DiscardInput();
            link.Write(request);
            // Twenty bytes at 1.056 ms each, and the ECU's own time to get to them.
            var got = link.ReadExact(heard, TimeSpan.FromMilliseconds(250));
            if (got == heard.Length) break;
            // The ECU is still starting: it does not hear the line yet.
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), $"no whole reply in 15 s and {tries} tries; the last was {got} bytes");
            Thread.Sleep(100);
        }
        Assert.Equal(request, heard[..request.Length]);
        var reply = heard[request.Length..];
        Assert.Equal(0x00, reply[0]);
        Assert.Equal(0x0F, reply[1]);
        Assert.Equal(0, reply.Sum(b => b) & 0xFF);
        // Nothing follows the reply.
        Assert.Equal(0, link.Read(new byte[1], TimeSpan.FromMilliseconds(100)));

        // The factory routine is none of the logging protocols, and the one wire hands every
        // byte written back: an echo is not taken for an answer.
        Assert.Null(DatalogProtocols.Detect(link));
    }
}
