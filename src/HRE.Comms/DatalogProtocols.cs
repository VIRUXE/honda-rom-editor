using System.Diagnostics;

namespace HRE.Comms;

/// <summary>How the protocol of a datalog was arrived at.</summary>
public enum ProtocolSource {
    /// <summary>The user chose it, and nothing else was looked at.</summary>
    Chosen,

    /// <summary>The ROM's definition pack or source project names it.</summary>
    Declared,

    /// <summary>The ROM image holds the logging routine of that protocol.</summary>
    RomRoutine,

    /// <summary>The ECU on the line answered as that protocol's.</summary>
    Detected,
}

/// <summary>
/// What became of opening a datalog: the driver to read frames with, already in step with the
/// ECU, or in <see cref="Problem"/> why there is none, in words for the user.
/// </summary>
/// <param name="Protocol">The protocol that was settled on, or the one that was tried last; null when none could be named.</param>
/// <param name="Source">Where <paramref name="Protocol"/> came from.</param>
/// <param name="Driver">The driver, when the ECU answered it.</param>
/// <param name="Problem">Why there is no driver.</param>
public sealed record DatalogOpening(string? Protocol, ProtocolSource Source, IDatalogDriver? Driver, string? Problem);

/// <summary>
/// The datalog protocols by the names definition packs and source projects use, and how the one
/// to log with is settled: the user's choice, else what the ROM says, else what the ECU answers.
/// </summary>
public static class DatalogProtocols {
    /// <summary>The factory serial routine, left alone. There is no logging driver for it.</summary>
    public const string Stock = "stock";
    public const string HreStream = "hre-stream";
    public const string Ectune = "ectune";
    public const string CromeQd2 = "crome-qd2";
    public const string CromeQd3 = "crome-qd3";

    /// <summary>The speed to open a serial port at: every protocol with a driver runs at the ECU's 39062 baud.</summary>
    public const int BaudRate = 38400;

    /// <summary>The protocols there is a driver for: what the user can choose among.</summary>
    public static IReadOnlyList<string> WithDriver { get; } = [HreStream, Ectune, CromeQd2, CromeQd3];

    // What tells the protocols apart. E0 asks an HRE stream ROM for its ID frame. 40 is not a
    // request of any of the others, and each has its own answer for a byte it does not know;
    // it starts no command in any of them, so it leaves none waiting for more bytes.
    private const byte HreIdRequest = 0xE0;
    private const byte Unknown = 0x40;
    private const byte EctuneUnknown = 0xEE;
    private const byte Qd2Unknown = 0x55;
    private const byte Qd3Unknown = 0x3F;

    /// <summary>
    /// An ECU that took an earlier byte for the start of a command swallows the next: up to five
    /// in the eCtune routine, and the E0 before is one of them. The seventh is one to spare, as
    /// in <see cref="EctuneDriver"/>.
    /// </summary>
    private const int UnknownTries = 7;

    /// <summary>The ID frame of the HRE stream: start, type 1, length 5, sequence, two of the clock, five of payload, two of the check.</summary>
    private const int HreIdFrame = 14;

    /// <summary>
    /// The protocol whose logging routine <paramref name="rom"/> holds, or null when it holds
    /// none this program can find by the image alone. The eCtune routine is not looked for: a
    /// ROM made with eCtune is known by its definition pack.
    /// </summary>
    public static string? InRom(ReadOnlySpan<byte> rom) =>
        HreLogging.Plan(rom) is not null ? HreStream
        : CromeLogging.Qd2(rom) is not null ? CromeQd2
        : CromeLogging.Qd3(rom) is not null ? CromeQd3
        : null;

    /// <summary>
    /// The driver of <paramref name="protocol"/> for the ROM image at hand, or null when there is
    /// none: the protocol has no driver, or it needs the list of values from the image and the
    /// image holds no such list.
    /// </summary>
    public static IDatalogDriver? Driver(string protocol, IEcuLink link, ReadOnlySpan<byte> rom) => protocol switch {
        HreStream => HreLogging.Plan(rom) is { } plan ? new HreStreamDriver(link, plan) : null,
        Ectune => new EctuneDriver(link, EctuneDriver.FullFrame),
        CromeQd2 => CromeLogging.Qd2(rom) is { } plan ? new CromeQd2Driver(link, plan) : null,
        CromeQd3 => CromeLogging.Qd3(rom) is { } layout ? new CromeQd3Driver(link, layout) : null,
        _ => null,
    };

    /// <summary>
    /// Asks the ECU on <paramref name="link"/> which protocol it speaks, with no ROM image at
    /// hand. Null when it answers as none of them: it is off, not connected, or runs the factory
    /// routine. A stream the ECU was sending is ended.
    /// <para>
    /// Each protocol is named only after its own handshake was answered, so a line that merely
    /// echoes or carries noise is not taken for an ECU. With nothing on the line it takes
    /// <paramref name="timeout"/> eight times over.
    /// </para>
    /// </summary>
    /// <param name="timeout">How long an answer may take; 200 ms when not given.</param>
    /// <param name="quiet">How long the line must be silent to be taken as quiet; 50 ms when not given.</param>
    public static string? Detect(IEcuLink link, TimeSpan? timeout = null, TimeSpan? quiet = null) {
        var line = new DatalogLine(link);
        if (timeout is { } t) line.Timeout = t;
        if (quiet is { } q) line.Quiet = q;

        // The HRE stream first: its request is the one that ends a stream, and to the others it
        // is a byte like any other.
        if (AnswersWithHreId(link, line.Timeout, line.Quiet)) return HreStream;

        for (var attempt = 0; attempt < UnknownTries; attempt++) {
            switch (line.Ask(Unknown)) {
                case EctuneUnknown:
                    return line.Handshake(0x10, 0xCD, 2) ? Ectune : null;
                case Qd2Unknown:
                    return line.Handshake(0xAB, 0xCD, 2) ? CromeQd2 : null;
                case Qd3Unknown:
                    return line.Handshake(0xAB, 0xBC, 2) ? CromeQd3 : null;
            }
        }
        return null;
    }

    /// <summary>
    /// Settles the protocol for the ROM that is open and finds the ECU with it.
    /// <list type="number">
    /// <item><paramref name="chosen"/>, when the user chose one: nothing else is tried.</item>
    /// <item><paramref name="declared"/>, what the ROM's pack or project names; without it, the
    /// routine found in <paramref name="rom"/>.</item>
    /// <item>When the ROM does not say, or the ECU does not answer what it says: the protocol the
    /// ECU answers to (<see cref="Detect"/>).</item>
    /// </list>
    /// </summary>
    public static DatalogOpening Open(IEcuLink link, ReadOnlySpan<byte> rom, string? declared, string? chosen = null) {
        if (chosen is not null) {
            if (!WithDriver.Contains(chosen)) return new(chosen, ProtocolSource.Chosen, null, $"There is no logging for the protocol \"{chosen}\".");
            if (Driver(chosen, link, rom) is not { } driver) {
                return new(chosen, ProtocolSource.Chosen, null, $"The ROM that is open holds no list of values for \"{chosen}\", so its frames could not be read.");
            }
            if (driver.Connect()) return new(chosen, ProtocolSource.Chosen, driver, null);
            return new(chosen, ProtocolSource.Chosen, null, NoAnswer(chosen, driver, Detect(link)));
        }

        var fromRom = declared is not null && WithDriver.Contains(declared) ? (Name: declared, Source: ProtocolSource.Declared)
            : InRom(rom) is { } found ? (Name: found, Source: ProtocolSource.RomRoutine)
            : ((string Name, ProtocolSource Source)?)null;
        IDatalogDriver? tried = null;
        if (fromRom is { } said) {
            tried = Driver(said.Name, link, rom);
            if (tried is not null && tried.Connect()) return new(said.Name, said.Source, tried, null);
        }

        var detected = Detect(link);
        if (detected is null) {
            var problem = fromRom is { } named ? NoAnswer(named.Name, tried, null)
                : declared == Stock ? "This ROM keeps the factory serial routine, which cannot be logged, and the ECU answers no protocol this program speaks."
                : NothingAnswers;
            return new(fromRom?.Name, fromRom?.Source ?? ProtocolSource.Detected, null, problem);
        }
        if (Driver(detected, link, rom) is not { } answering) {
            return new(detected, ProtocolSource.Detected, null,
                $"The ECU speaks \"{detected}\", but the ROM that is open holds no list of values for that protocol. {OtherRom}");
        }
        if (answering.Connect()) return new(detected, ProtocolSource.Detected, answering, null);
        return new(detected, ProtocolSource.Detected, null, NoAnswer(detected, answering, detected));
    }

    private const string OtherRom = "The ROM in the ECU is not the one that is open.";
    private const string NothingAnswers = "The ECU answers no protocol this program speaks. Check that it is switched on and connected.";

    /// <summary>Why the ECU was not found with <paramref name="protocol"/>, given what it answered to when asked (<paramref name="detected"/>).</summary>
    private static string NoAnswer(string protocol, IDatalogDriver? driver, string? detected) =>
        driver is HreStreamDriver { OtherRom: true } ? $"The ECU speaks \"{protocol}\", but sends other values than the ROM that is open. {OtherRom}"
        : detected is not null && detected != protocol ? $"The ECU does not answer \"{protocol}\"; it speaks \"{detected}\"."
        : $"The ECU does not answer \"{protocol}\". Check that it is switched on and connected.";

    /// <summary>
    /// Sends the request for the ID frame and reads until the line is quiet. True when a whole ID
    /// frame with a right check is among what came, wherever a stream's last frame left it.
    /// </summary>
    private static bool AnswersWithHreId(IEcuLink link, TimeSpan timeout, TimeSpan quiet) {
        link.DiscardInput();
        link.Write([HreIdRequest]);
        // A stream at its fastest sends 3,300 bytes a second, and ends with this request.
        var heard = new byte[2048];
        var count = 0;
        var clock = Stopwatch.StartNew();
        var wait = timeout;
        while (count < heard.Length && clock.Elapsed < timeout + timeout && link.Read(heard.AsSpan(count), wait) is var read and > 0) {
            count += read;
            wait = quiet;
        }
        for (var at = 0; at + HreIdFrame <= count; at++) {
            var frame = heard.AsSpan(at, HreIdFrame);
            if (frame[0] != 0xA5 || frame[1] != 0x5A || frame[2] != 1 || frame[3] != 5) continue;
            if (HreLogging.Fletcher16(frame[2..^2]) == (frame[^2] | frame[^1] << 8)) return true;
        }
        return false;
    }
}
