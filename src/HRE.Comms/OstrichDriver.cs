using System.Diagnostics;
using System.Globalization;

namespace HRE.Comms;

/// <summary>What became of a command to a ROM emulator.</summary>
public enum EmulatorOutcome {
    /// <summary>It was carried out, and every answer was whole and right.</summary>
    Good,

    /// <summary>No byte came in the time allowed.</summary>
    NoReply,

    /// <summary>An answer began and did not end.</summary>
    CutShort,

    /// <summary>A whole answer came and its sum, or the byte itself, is wrong.</summary>
    Damaged,

    /// <summary>The emulator answered that it will not do it: the command reached it damaged, or it cannot.</summary>
    Refused,
}

/// <summary>How a command to a ROM emulator went.</summary>
/// <param name="Outcome">Good, or the first thing that went wrong. Nothing was sent after that.</param>
/// <param name="Done">How many bytes were read or written and confirmed. In a write that went wrong, the block after them may have arrived all the same.</param>
/// <param name="Problem">What went wrong and what to do, in words for the user; null when nothing did.</param>
public readonly record struct EmulatorResult(EmulatorOutcome Outcome, int Done, string? Problem);

/// <summary>How what an emulator holds compares with what it should.</summary>
/// <param name="Result">How the reading went. When it is not good, only the bytes read before that were compared.</param>
/// <param name="FirstDifference">The ROM address of the first byte that differs; null when none does.</param>
/// <param name="Differing">How many bytes differ.</param>
public readonly record struct EmulatorComparison(EmulatorResult Result, int? FirstDifference, int Differing) {
    /// <summary>True when everything was read and nothing differs.</summary>
    public bool Same => Result.Outcome == EmulatorOutcome.Good && Differing == 0;
}

/// <summary>What an Ostrich says of itself.</summary>
/// <param name="Major">10 for an Ostrich 1.0, 20 for an Ostrich 2.0.</param>
/// <param name="Minor">The revision of its firmware.</param>
/// <param name="Vendor">The vendor it is set to, 0 for none; null when it did not give one.</param>
/// <param name="Serial">Its serial number, eight bytes in hex; null when it did not give one.</param>
public sealed record OstrichIdentity(byte Major, byte Minor, byte? Vendor, string? Serial) {
    /// <summary>The name of the device. One that answers as an Ostrich of another version has the same commands and is called just that.</summary>
    public string Name => Major switch {
        10 => "Ostrich 1.0",
        20 => "Ostrich 2.0",
        _ => "Ostrich",
    };

    /// <summary>The version as the maker writes it: "20.04".</summary>
    public string Firmware => string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor:00}");
}

/// <summary>
/// What became of looking for an Ostrich: the driver, or in <see cref="Problem"/> why there is
/// none, in words for the user.
/// </summary>
public sealed record OstrichOpening(OstrichDriver? Driver, string? Problem);

/// <summary>
/// A Moates Ostrich, or a device that speaks its protocol, in the ROM socket of an ECU: memory
/// that is written over a serial line while the ECU runs from it.
/// <para>
/// <b>Addresses are those of the ROM</b>, 0 to 7FFF, as in a ROM file. The emulator's memory is in
/// banks of 64 KB, and a socket made for a 32 KB chip sees the upper half of one, so ROM address 0
/// is at <see cref="RomStart"/> in the bank. The driver adds that and can reach nothing else.
/// </para>
/// <para>
/// After an answer that is missing or wrong, the driver waits until the emulator must have given
/// up on what it was waiting for, asks it for its version and for the bank the ECU runs from, and
/// selects the bank it was working in again, before it sends anything else: the device may not
/// have had the last choice of a bank, or may have restarted and forgotten it. Nothing else is
/// sent again by itself. The driver holds its link and closes it when disposed.
/// </para>
/// <para>
/// A device can also restart between two commands without any answer going wrong. So before each
/// block that is read or written it is asked which bank that will go to, and when it is another
/// than it should be the bank is selected again first.
/// </para>
/// </summary>
public sealed class OstrichDriver : IDisposable {
    /// <summary>The speed everything is done at when the device allows it.</summary>
    public const int FullBaudRate = 921600;

    /// <summary>The speed an Ostrich 1.0 can start at, until it is told to change.</summary>
    public const int StartBaudRate = 115200;

    /// <summary>Where a bank holds the first byte of the ROM.</summary>
    public const int RomStart = 0x8000;

    /// <summary>The length of the ROM: a 27C256.</summary>
    public const int RomLength = 0x8000;

    /// <summary>The value for "all banks as one": the bank an ECU runs from can be this when another program chose it.</summary>
    private const int AllBanks = 8;

    private const int PageLength = 256;

    /// <summary>The most pages in one command: 4 KB. The maker's sheet sees no gain in speed beyond it.</summary>
    private const int BlockPages = 16;

    private const byte Yes = (byte)'O';
    private const byte No = (byte)'?';
    private const int VersionTries = 2;

    /// <summary>How often a plain read is tried on a device set to a vendor: once more than one damaged answer can spoil.</summary>
    private const int VendorTries = 2;

    /// <summary>How often a device that is being opened is asked for its bank before it is taken to have none, or to be out of order.</summary>
    private const int BankTries = 3;

    /// <summary>How long the version may take. It is what tells whether anything is there, so it is short.</summary>
    private static readonly TimeSpan VersionTimeout = TimeSpan.FromMilliseconds(400);

    /// <summary>How long any other answer may take. 4 KB is on the line for 45 ms at full speed and 360 ms at the start speed; a device that saves to flash can be a second late.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    /// <summary>How long after a first byte that can be a refusal the rest of a block may take to follow. A USB adapter hands bytes over in lumps some 16 ms apart.</summary>
    private static readonly TimeSpan RefusalWait = TimeSpan.FromMilliseconds(200);

    /// <summary>How long the line must be silent for the device to have dropped a command it did not get all of.</summary>
    private static readonly TimeSpan GivenUp = TimeSpan.FromMilliseconds(600);

    /// <summary>How long after the version a byte too many would show.</summary>
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(50);

    /// <summary>The most time spent waiting for a line to go silent: a line that never does is not an Ostrich's.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    /// <summary>How often a port that was closed for another speed is tried before it is given up, and the pause between: Windows can take a moment to release it.</summary>
    private const int ReopenTries = 5;
    private static readonly TimeSpan ReopenPause = TimeSpan.FromMilliseconds(100);

    private readonly IEcuLink link;
    private readonly byte[] version = new byte[3];
    private bool inStep;

    /// <summary>A bank the ECU was told to run from that the device has not yet said it runs from. Reads and writes go there once it does.</summary>
    private int? awaitedBank;

    private OstrichDriver(IEcuLink link) => this.link = link;

    /// <summary>What the device said of itself when it was found.</summary>
    public OstrichIdentity Identity { get; private set; } = new(0, 0, null, null);

    /// <summary>
    /// The bank the ECU runs from, 0 to 7, or 8 when the device presents all of them as one, as
    /// the device last said. It is asked at the start of every reading and writing. Null when the
    /// device has no banks, and when a change of it was not answered: the device is asked before
    /// the next command.
    /// </summary>
    public int? RunningBank { get; private set; }

    /// <summary>
    /// The bank reads and writes go to, 0 to 7; null when the device has no banks. It is another
    /// than <see cref="RunningBank"/> when it was chosen so, or when the device restarted by
    /// itself: what is written then does not reach the engine.
    /// </summary>
    public int? SelectedBank { get; private set; }

    /// <summary>
    /// Looks for an Ostrich on a line whose speed is not this program's to set: a TCP connection.
    /// The driver takes the link over; when there is no driver the link is still the caller's.
    /// Reads and writes go to the bank the ECU runs from, whatever another program left selected.
    /// </summary>
    public static OstrichOpening Open(IEcuLink link) => Open(link, out _);

    /// <summary>
    /// Looks for an Ostrich on a serial port, which <paramref name="open"/> opens at the speed it
    /// is given: at full speed first, then at the start speed, where it is asked to change to full
    /// speed. A device that does not change is used at the speed it has. A port that is not used
    /// is closed again. A port that cannot be opened at all is the <see cref="LinkException"/> of
    /// <paramref name="open"/>; one that does not open again for another speed is a problem.
    /// </summary>
    public static OstrichOpening Open(Func<int, IEcuLink> open) {
        var atFullSpeed = OpenOrClose(open(FullBaudRate), out var known);
        if (known) return atFullSpeed;

        if (Reopen(open, StartBaudRate) is not { } link) return NotReopened;
        OstrichDriver? used = null;
        try {
            var driver = new OstrichDriver(link);
            if (driver.Recognise(out _) is { } problem) return new(null, problem);
            if (driver.Command("S\0"u8) != EmulatorOutcome.Good) {
                var opening = Open(link);
                used = opening.Driver;
                return opening;
            }
        } finally {
            if (used is null) link.Dispose();
        }

        if (Reopen(open, FullBaudRate) is not { } fast) return NotReopened;
        var raised = OpenOrClose(fast, out known);
        if (known) return raised;
        return Reopen(open, StartBaudRate) is { } slow ? OpenOrClose(slow, out _) : NotReopened;
    }

    private static OstrichOpening NotReopened =>
        new(null, "The port did not open again for a change of speed. Close any other program that uses it, then try again.");

    /// <summary>Opens the port that was just closed, at another speed; null when it does not open in the time allowed.</summary>
    private static IEcuLink? Reopen(Func<int, IEcuLink> open, int baudRate) {
        for (var attempt = 0; attempt < ReopenTries; attempt++) {
            if (attempt > 0) Thread.Sleep(ReopenPause);
            try {
                return open(baudRate);
            } catch (LinkException) {
                // Not released yet, or taken by another program: the next try tells.
            }
        }
        return null;
    }

    private static OstrichOpening OpenOrClose(IEcuLink link, out bool known) {
        OstrichOpening? opening = null;
        try {
            return opening = Open(link, out known);
        } finally {
            if (opening?.Driver is null) link.Dispose();
        }
    }

    /// <param name="known">Whether what answered is a device this program knows, to be used or not: there is nothing to look for at another speed.</param>
    private static OstrichOpening Open(IEcuLink link, out bool known) {
        var driver = new OstrichDriver(link);
        var problem = driver.Recognise(out known);
        if (problem is null) {
            var (vendor, serial) = driver.ReadSerial();
            driver.Identity = new OstrichIdentity(driver.version[0], driver.version[1], vendor, serial);
            problem = (vendor is null or 0 ? null : driver.TryVendor(vendor.Value)) ?? driver.FindBank();
        }
        return problem is null ? new(driver, null) : new(null, problem);
    }

    /// <summary>
    /// Reads the ROM from <paramref name="address"/> on, until <paramref name="buffer"/> is full.
    /// A block that arrived damaged is not put in it. The maker's sheet says of the command for
    /// fewer than 256 bytes that it usually disturbs what the ECU reads at that moment, and does
    /// not say it of the one for whole pages, which most of a ROM is read with. Until a real unit
    /// shows otherwise, read with the engine off.
    /// </summary>
    /// <param name="progress">Told after each block, of 4 KB at most, how many bytes are done.</param>
    /// <param name="cancel">Looked at before each block; stopping there leaves the emulator ready for the next command.</param>
    public EmulatorResult Read(int address, Span<byte> buffer, IProgress<int>? progress = null, CancellationToken cancel = default) {
        CheckRange(address, buffer.Length);
        var done = 0;
        while (done < buffer.Length) {
            cancel.ThrowIfCancellationRequested();
            var block = Block(address + done, buffer.Length - done, 'R', out var length);
            var reply = new byte[length + 1];
            var outcome = KeepBank(start: done == 0);
            if (outcome == EmulatorOutcome.Good) outcome = Ask(Summed(block), reply);
            if (outcome == EmulatorOutcome.Good && DatalogLayout.Sum(reply.AsSpan(..^1)) != reply[^1]) outcome = Lost(EmulatorOutcome.Damaged);
            if (outcome != EmulatorOutcome.Good) return new(outcome, done, ReadProblem(outcome));
            reply.AsSpan(..^1).CopyTo(buffer[done..]);
            done += length;
            progress?.Report(done);
        }
        return new(EmulatorOutcome.Good, done, null);
    }

    /// <summary>
    /// Writes <paramref name="data"/> to the ROM from <paramref name="address"/> on. This is both
    /// the upload of a whole ROM and the change of a cell while the engine runs: fewer than 256
    /// bytes go in one command, so the emulator gets a small change whole or not at all.
    /// <para>
    /// The ROM's own sum is the caller's to keep right. A factory program adds itself up all the
    /// time and restarts on a wrong sum, so in a running ECU it is not enough to mend the checksum
    /// afterwards: a byte that makes up for the change has to go in the same command, close to it.
    /// </para>
    /// </summary>
    /// <param name="progress">Told after each block, of 4 KB at most, how many bytes are done.</param>
    /// <param name="cancel">Looked at before each block; stopping there leaves the ROM part old and part new.</param>
    public EmulatorResult Write(int address, ReadOnlySpan<byte> data, IProgress<int>? progress = null, CancellationToken cancel = default) {
        CheckRange(address, data.Length);
        var done = 0;
        while (done < data.Length) {
            cancel.ThrowIfCancellationRequested();
            var block = Block(address + done, data.Length - done, 'W', out var length);
            var outcome = KeepBank(start: done == 0);
            if (outcome == EmulatorOutcome.Good) outcome = Command([.. block, .. data.Slice(done, length)]);
            if (outcome != EmulatorOutcome.Good) {
                return new(outcome, done, $"{What(outcome, "what was sent")} What it holds may now be part old and part new, so send it again.");
            }
            done += length;
            progress?.Report(done);
        }
        return new(EmulatorOutcome.Good, done, null);
    }

    /// <summary>Reads the ROM back from <paramref name="address"/> on and compares it with <paramref name="expected"/>. It reads, so what is said of <see cref="Read"/> holds.</summary>
    public EmulatorComparison Verify(int address, ReadOnlySpan<byte> expected, IProgress<int>? progress = null, CancellationToken cancel = default) {
        var held = new byte[expected.Length];
        var result = Read(address, held, progress, cancel);
        int? first = null;
        var differing = 0;
        for (var n = 0; n < result.Done; n++) {
            if (held[n] == expected[n]) continue;
            first ??= address + n;
            differing++;
        }
        return new(result, first, differing);
    }

    /// <summary>Has reads and writes go to <paramref name="bank"/>, 0 to 7, while the ECU goes on running from the one it has.</summary>
    public EmulatorResult SelectBank(int bank) {
        if (CheckBank(bank) is { } none) return none;
        var outcome = Command([(byte)'B', (byte)'R', (byte)bank]);
        if (outcome == EmulatorOutcome.Good) SelectedBank = bank;
        return BankResult(outcome, bank);
    }

    /// <summary>
    /// Has the ECU run from <paramref name="bank"/>, 0 to 7, at once, and reads and writes go there
    /// too, so that a change made next is one the engine feels. It lasts until the emulator loses power.
    /// When it goes wrong the ECU may run from the new bank all the same: <see cref="RunningBank"/> says
    /// what is known.
    /// </summary>
    public EmulatorResult RunBank(int bank) {
        if (CheckBank(bank) is { } none) return none;
        var outcome = ChangeBank('E', bank);
        return BankResult(outcome == EmulatorOutcome.Good && RunningBank != bank ? EmulatorOutcome.Refused : outcome, bank);
    }

    /// <summary>
    /// Has the emulator start with <paramref name="bank"/>, 0 to 7, each time it gets power. It is
    /// kept in a memory that wears out with writing, so this is not for switching back and forth.
    /// The maker's sheet can be read as saying that the ECU runs from that bank at once, too. The
    /// emulator is asked, and when it is so <see cref="RunningBank"/> says it, and reads and
    /// writes that went to the running bank go to the new one.
    /// </summary>
    public EmulatorResult StartWithBank(int bank) => CheckBank(bank) ?? BankResult(ChangeBank('S', bank), bank);

    public void Dispose() => link.Dispose();

    /// <summary>Throws when there can be no such bank; returns what to answer when the device has none to choose from.</summary>
    private EmulatorResult? CheckBank(int bank) {
        ArgumentOutOfRangeException.ThrowIfNegative(bank);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(bank, AllBanks);
        return SelectedBank is null ? new(EmulatorOutcome.Refused, 0, "This emulator holds one ROM only, so there is no other bank to choose.") : null;
    }

    private static EmulatorResult BankResult(EmulatorOutcome outcome, int bank) => new(outcome, 0, outcome switch {
        EmulatorOutcome.Good => null,
        EmulatorOutcome.Refused => string.Create(CultureInfo.InvariantCulture, $"The emulator did not take bank {bank}. It may not have that bank."),
        _ => ReadProblem(outcome),
    });

    /// <summary>
    /// Sends a command that changes, or may change, the bank the ECU runs from, and asks what came
    /// of it. When the answer is lost the running bank is not known until the device is found again.
    /// </summary>
    private EmulatorOutcome ChangeBank(char which, int bank) {
        var outcome = FindAgain();
        if (outcome != EmulatorOutcome.Good) return outcome;
        var follow = which == 'E' || SelectedBank == RunningBank % AllBanks;
        outcome = Command([(byte)'B', (byte)which, (byte)bank]);
        if (outcome == EmulatorOutcome.Refused) return outcome;
        RunningBank = null;
        awaitedBank = follow ? bank : null;
        return outcome == EmulatorOutcome.Good ? SettleBanks() : outcome;
    }

    /// <summary>
    /// Makes sure that the block sent next goes to the bank it should. A device that restarted
    /// with its port open reads and writes bank 0 again, and nothing it answered shows it. At the
    /// <paramref name="start"/> of a transfer it is asked for the running bank too: a restart can
    /// have moved that, and does not show in the other when bank 0 is the one selected. A question
    /// that goes wrong changes nothing, so the device is found again and its bank selected, and
    /// the transfer goes on. A device with no banks is asked nothing.
    /// </summary>
    private EmulatorOutcome KeepBank(bool start) {
        if (!inStep || SelectedBank is null) return FindAgain();
        if (AskBank('R', out var selected) != EmulatorOutcome.Good) return FindAgain();
        if (selected != SelectedBank) return SettleBanks();
        if (!start) return EmulatorOutcome.Good;
        if (AskBank('E', out var running) != EmulatorOutcome.Good) return FindAgain();
        RunningBank = running;
        return EmulatorOutcome.Good;
    }

    /// <summary>Asks for a bank: the one that is read and written (<c>R</c>) or the one the ECU runs from (<c>E</c>).</summary>
    private EmulatorOutcome AskBank(char which, out int bank) {
        var reply = new byte[1];
        var outcome = Exchange(Summed([(byte)'B', (byte)which, (byte)'R']), reply);
        bank = reply[0];
        return outcome == EmulatorOutcome.Good && bank > AllBanks ? Lost(EmulatorOutcome.Damaged) : outcome;
    }

    /// <summary>
    /// Learns the bank the ECU runs from and has reads and writes go to the one they should: the
    /// bank the ECU was just told to run from, if it does; else the one they went to before; and
    /// at the start the one the ECU runs from.
    /// </summary>
    private EmulatorOutcome SettleBanks() {
        var outcome = AskBank('E', out var running);
        if (outcome != EmulatorOutcome.Good) return outcome;
        RunningBank = running;
        if (awaitedBank == RunningBank) SelectedBank = awaitedBank;
        awaitedBank = null;
        // With all banks as one, the address lines a 28-pin socket lacks are taken to be low: the first bank.
        SelectedBank ??= running % AllBanks;
        return Command([(byte)'B', (byte)'R', (byte)SelectedBank], findFirst: false);
    }

    /// <summary>
    /// Has reads and writes go to the bank the ECU runs from. A question damaged on the way is
    /// refused with the same byte as one the device does not know, so it is asked again, and only
    /// a device that refuses it every time is taken to have no banks. Anything else that goes on
    /// going wrong is a problem: without the bank, a change could go where the ECU does not read.
    /// Returns it, or null.
    /// </summary>
    private string? FindBank() {
        var outcome = EmulatorOutcome.NoReply;
        var refusals = 0;
        for (var attempt = 0; attempt < BankTries; attempt++) {
            outcome = FindAgain();
            // Once the bank is known, finding the device again has selected it too.
            if (outcome == EmulatorOutcome.Good && SelectedBank is null) outcome = SettleBanks();
            if (outcome == EmulatorOutcome.Good) return null;
            if (outcome == EmulatorOutcome.Refused && RunningBank is null) refusals++;
        }
        return refusals == BankTries ? null : ReadProblem(outcome);
    }

    private (byte? Vendor, string? Serial) ReadSerial() {
        // The vendor, the eight bytes of the serial number, their sum.
        var reply = new byte[10];
        if (Ask(Summed("NS"u8), reply) != EmulatorOutcome.Good) return (null, null);
        // With all nine zero, the last byte is the request's own sum.
        var sum = reply.AsSpan(..^1).ContainsAnyExcept((byte)0) ? DatalogLayout.Sum(reply.AsSpan(..^1)) : reply[^1] == 0 ? (byte)0 : DatalogLayout.Sum("NS"u8);
        if (reply[^1] != sum) {
            Lost(EmulatorOutcome.Damaged);
            return (null, null);
        }
        return (reply[0], string.Join(' ', reply[1..^1].Select(b => b.ToString("X2", CultureInfo.InvariantCulture))));
    }

    /// <summary>
    /// Whether an Ostrich set to a vendor answers plain commands. By the maker's sheet another
    /// vendor than 0 can mean encrypted commands, and it does not say so of the Ostrich, so it is
    /// tried: one page is read, which changes nothing in the device, and with the command the
    /// sheet does not say disturbs a running ECU. Returns the problem when no whole and right
    /// answer comes, or null.
    /// </summary>
    private string? TryVendor(byte vendor) {
        var outcome = EmulatorOutcome.NoReply;
        for (var attempt = 0; attempt < VendorTries; attempt++) {
            outcome = Read(0, new byte[PageLength]).Outcome;
            if (outcome == EmulatorOutcome.Good) return null;
        }
        var what = outcome switch {
            EmulatorOutcome.NoReply => "was not answered",
            EmulatorOutcome.CutShort => "was answered in part only",
            EmulatorOutcome.Damaged => "was answered with bytes that do not add up",
            _ => "was refused",
        };
        return string.Create(CultureInfo.InvariantCulture, $"This Ostrich is set to vendor {vendor}, and a small test read without encryption, tried twice, {what}. ")
            + "It may take encrypted commands only, which this program cannot send. Set it back to vendor 0 with the program that set it, then try again.";
    }

    /// <summary>
    /// The head of the next block of a transfer that has <paramref name="left"/> bytes to go.
    /// Whole pages go in the bulk command. What is shorter than a page, or leads up to the start
    /// of one, goes in the command that counts bytes.
    /// </summary>
    private static byte[] Block(int address, int left, char direction, out int length) {
        var at = RomStart + address;
        var intoPage = at % PageLength;
        if (left < PageLength || intoPage != 0) {
            length = left < PageLength ? left : PageLength - intoPage;
            return [(byte)direction, (byte)length, (byte)(at >> 8), (byte)at];
        }
        var pages = Math.Min(left / PageLength, BlockPages);
        length = pages * PageLength;
        // The byte before the address counts only when all banks are read as one, which is never selected here.
        return [(byte)'Z', (byte)direction, (byte)pages, 0, (byte)(at >> 8)];
    }

    private static void CheckRange(int address, int length) {
        ArgumentOutOfRangeException.ThrowIfNegative(address);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(address, RomLength - length);
    }

    private static byte[] Summed(ReadOnlySpan<byte> bytes) => [.. bytes, DatalogLayout.Sum(bytes)];

    /// <summary>
    /// Sends <paramref name="command"/> with its sum; it is answered with one byte that says it was
    /// done. The device is found again first if need be, unless this is part of finding it.
    /// </summary>
    private EmulatorOutcome Command(ReadOnlySpan<byte> command, bool findFirst = true) {
        var reply = new byte[1];
        var outcome = findFirst ? Ask(Summed(command), reply) : Exchange(Summed(command), reply);
        return outcome == EmulatorOutcome.Good && reply[0] != Yes ? Lost(EmulatorOutcome.Damaged) : outcome;
    }

    /// <summary>Sends <paramref name="request"/>, after finding the device again if the last answer went wrong, and fills <paramref name="reply"/>.</summary>
    private EmulatorOutcome Ask(ReadOnlySpan<byte> request, Span<byte> reply) {
        var found = FindAgain();
        return found == EmulatorOutcome.Good ? Exchange(request, reply) : found;
    }

    /// <summary>
    /// After an answer that went wrong, finds the device by its version and has reads and writes
    /// go to the right bank again. Does nothing when nothing went wrong.
    /// </summary>
    private EmulatorOutcome FindAgain() {
        if (inStep) return EmulatorOutcome.Good;
        var found = FindVersion(settleFirst: true);
        if (found != EmulatorOutcome.Good) return found;
        if (!IsOstrich) return Lost(EmulatorOutcome.Damaged);
        return SelectedBank is null ? EmulatorOutcome.Good : SettleBanks();
    }

    private EmulatorOutcome Exchange(ReadOnlySpan<byte> request, Span<byte> reply) {
        link.Write(request);
        var clock = Stopwatch.StartNew();
        var got = link.ReadExact(reply[..1], Timeout);
        // A refusal is one byte in place of the answer. The same byte can be the first of a block:
        // then the rest is right behind it.
        if (got == 1 && reply[0] == No) got += link.Read(reply[1..], RefusalWait);
        if (got == 1 && reply[0] == No) return Lost(EmulatorOutcome.Refused);
        if (got > 0) got += link.ReadExact(reply[got..], Timeout - clock.Elapsed);
        if (got < reply.Length) return Lost(got == 0 ? EmulatorOutcome.NoReply : EmulatorOutcome.CutShort);
        return EmulatorOutcome.Good;
    }

    /// <summary>Marks the two sides out of step: the next command finds the device again first.</summary>
    private EmulatorOutcome Lost(EmulatorOutcome outcome) {
        inStep = false;
        return outcome;
    }

    private bool IsOstrich => version[2] == (byte)'O';

    /// <summary>What the last version was the reply of, when it was another of the maker's devices and not an Ostrich.</summary>
    private string? OtherDevice =>
        IsOstrich ? null
        : version[2] == (byte)'D' || version[0] == 11 ? "a Moates Demon"
        : version[0] == 5 ? "a Moates chip burner"
        : null;

    /// <summary>
    /// Asks for the version, two bytes with no sum, until a reply this program knows, and nothing after it, comes back.
    /// A device still waiting for the rest of an earlier command swallows the question, so the
    /// line is left silent before it is put again, and before the first time too when
    /// <paramref name="settleFirst"/> says that something went wrong.
    /// </summary>
    private EmulatorOutcome FindVersion(bool settleFirst) {
        inStep = false;
        var outcome = EmulatorOutcome.NoReply;
        for (var attempt = 0; attempt < VersionTries; attempt++) {
            if (settleFirst || attempt > 0) Settle();
            link.DiscardInput();
            link.Write("VV"u8);
            var got = link.ReadExact(version, VersionTimeout);
            outcome = got == 0 ? EmulatorOutcome.NoReply
                : got < version.Length ? EmulatorOutcome.CutShort
                : link.Read(new byte[1], Quiet) > 0 || (!IsOstrich && OtherDevice is null) ? EmulatorOutcome.Damaged
                : EmulatorOutcome.Good;
            if (outcome != EmulatorOutcome.Good) continue;
            inStep = true;
            break;
        }
        return outcome;
    }

    /// <summary>Lets pass whatever still comes, until the line has been silent for long enough.</summary>
    private void Settle() {
        var scratch = new byte[256];
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < Patience && link.Read(scratch, GivenUp) > 0) { }
    }

    /// <summary>
    /// Asks what is there. Null when it is an Ostrich; otherwise the problem, and in
    /// <paramref name="known"/> whether it is a device this program knows, an Ostrich or another.
    /// </summary>
    private string? Recognise(out bool known) {
        var found = FindVersion(settleFirst: false);
        known = found == EmulatorOutcome.Good;
        if (found == EmulatorOutcome.NoReply) {
            return $"No Ostrich answers on {link.Name}. Check that its USB cable is plugged in and that the port chosen is the Ostrich's.";
        }
        if (found == EmulatorOutcome.Good) {
            if (IsOstrich) return null;
            return $"What answers on {link.Name} is {OtherDevice}, not an Ostrich. Choose the port the Ostrich is on.";
        }
        return $"Something answers on {link.Name}, but not as an Ostrich does. Check that the port chosen is the Ostrich's.";
    }

    private static string What(EmulatorOutcome outcome, string sent) => outcome switch {
        EmulatorOutcome.NoReply => "The emulator does not answer.",
        EmulatorOutcome.CutShort => "The emulator's answer broke off before its end.",
        EmulatorOutcome.Damaged => "The emulator's answer was damaged on the way.",
        _ => $"The emulator did not take {sent}.",
    };

    private static string ReadProblem(EmulatorOutcome outcome) => What(outcome, "the command")
        + (outcome == EmulatorOutcome.NoReply ? " Check its USB cable, then try again." : " Try again; if it happens often, try another USB cable.");
}
