using System.Net.Sockets;
using HRE.Build;
using HRE.Comms;
using HRE.Definitions;
using Xunit.Abstractions;

namespace HRE.Tests;

/// <summary>What the Ostrich driver asks before it reads or writes, as steps of a script.</summary>
internal static class OstrichScript {
    /// <summary>The start of every reading and writing: which bank that goes to, and which one the ECU runs from.</summary>
    public static ScriptedLink AsksBanks(this ScriptedLink link, byte selected = 0, byte running = 0) =>
        link.AsksBank(selected).Expect([0x42, 0x45, 0x52, 0xD9], [running]);

    /// <summary>Before each further block: only which bank it goes to.</summary>
    public static ScriptedLink AsksBank(this ScriptedLink link, byte selected = 0) => link.Expect([0x42, 0x52, 0x52, 0xE6], [selected]);
}

/// <summary>The Ostrich driver against scripts: the bytes of every command, and each way an answer goes wrong.</summary>
public class OstrichDriverTests {
    private static readonly byte[] AskVersion = [0x56, 0x56];
    private static readonly byte[] Version1 = [0x0A, 0x0A, 0x4F];
    private static readonly byte[] Version2 = [0x14, 0x04, 0x4F];
    private static readonly byte[] AskSerial = [0x4E, 0x53, 0xA1];
    private static readonly byte[] Serial = [0x00, 0x45, 0x4D, 0x55, 0x4C, 0x41, 0x54, 0x45, 0x44, 0x51];
    private static readonly byte[] AskRunning = [0x42, 0x45, 0x52, 0xD9];
    private static readonly byte[] SelectBank0 = [0x42, 0x52, 0x00, 0x94];
    private static readonly byte[] AskSpeed = [0x53, 0x00, 0x53];
    private static readonly byte[] Yes = [0x4F];
    private static readonly byte[] No = [0x3F];

    /// <summary>The start of every script: an Ostrich 2.0 that runs bank 0.</summary>
    private static ScriptedLink Found(byte[]? version = null) => new ScriptedLink()
        .Expect(AskVersion, version ?? Version2).Expect(AskSerial, Serial).Expect(AskRunning, [0x00]).Expect(SelectBank0, Yes);

    /// <summary>How the driver finds that Ostrich again after an answer that went wrong: by its version, then the bank the ECU runs from, then the bank it was working in.</summary>
    private static ScriptedLink FoundAgain(ScriptedLink link) => link.Expect(AskVersion, Version2).Expect(AskRunning, [0x00]).Expect(SelectBank0, Yes);

    private static OstrichDriver Driver(IEcuLink link) {
        var opening = OstrichDriver.Open(link);
        Assert.Null(opening.Problem);
        return opening.Driver!;
    }

    private static byte Sum(IEnumerable<byte> bytes) => (byte)bytes.Sum(b => b);

    private static byte[] Summed(params byte[] bytes) => [.. bytes, Sum(bytes)];

    /// <summary>Bytes that differ from one page to the next, so that a block in the wrong place shows.</summary>
    private static byte[] Pattern(int length) => [.. Enumerable.Range(0, length).Select(n => (byte)(n * 7 + (n >> 8)))];

    /// <summary>Hands progress on at once; <see cref="Progress{T}"/> does so later, on another thread.</summary>
    private sealed class Told(Action<int> tell) : IProgress<int> {
        public void Report(int value) => tell(value);
    }

    [Fact]
    public void AnOstrich2IsKnownByItsReply() {
        using var link = Found();
        using var driver = Driver(link);
        Assert.Equal("Ostrich 2.0", driver.Identity.Name);
        Assert.Equal("20.04", driver.Identity.Firmware);
        Assert.Equal("45 4D 55 4C 41 54 45 44", driver.Identity.Serial);
        Assert.Equal((byte)0, driver.Identity.Vendor);
        Assert.Equal(0, driver.RunningBank);
        Assert.True(link.Finished);
    }

    [Theory]
    [InlineData(10, 10, "Ostrich 1.0", "10.10")]
    [InlineData(20, 9, "Ostrich 2.0", "20.09")]
    [InlineData(30, 1, "Ostrich", "30.01")]
    public void TheVersionTellsTheOstrichesApart(byte major, byte minor, string name, string firmware) {
        using var link = Found([major, minor, 0x4F]);
        using var driver = Driver(link);
        Assert.Equal((name, firmware), (driver.Identity.Name, driver.Identity.Firmware));
    }

    /// <summary>A device whose vendor and serial number are all zero sends the sum of the request in place of the reply's.</summary>
    [Fact]
    public void ASerialNumberOfZerosHasASumOfItsOwn() {
        using var link = new ScriptedLink().Expect(AskVersion, Version1).Expect(AskSerial, [0, 0, 0, 0, 0, 0, 0, 0, 0, 0xA1])
            .Expect(AskRunning, [0x00]).Expect(SelectBank0, Yes);
        using var driver = Driver(link);
        Assert.Equal("00 00 00 00 00 00 00 00", driver.Identity.Serial);
        Assert.True(link.Finished);
    }

    [Fact]
    public void ADeviceThatDoesNotGiveItsSerialNumberIsUsedWithoutIt() {
        using var link = new ScriptedLink().Expect(AskVersion, Version1).Expect(AskSerial, No)
            .Expect(AskVersion, Version1).Expect(AskRunning, [0x00]).Expect(SelectBank0, Yes);
        using var driver = Driver(link);
        Assert.Null(driver.Identity.Serial);
        Assert.Null(driver.Identity.Vendor);
        Assert.True(link.Finished);
    }

    private static readonly byte[] Vendor1 = [0x01, 0x45, 0x4D, 0x55, 0x4C, 0x41, 0x54, 0x45, 0x44, 0x52];

    /// <summary>The read that is tried on an Ostrich with a vendor: the first page of the ROM, in the plain form.</summary>
    private static readonly byte[] ReadPage = [0x5A, 0x52, 0x01, 0x00, 0x80, 0x2D];

    /// <summary>What a vendor means is not known, so it is tried: an Ostrich that answers a plain read is used as any other.</summary>
    [Fact]
    public void AnOstrichWithAVendorThatAnswersAPlainReadIsUsed() {
        using var link = new ScriptedLink().Expect(AskVersion, Version2).Expect(AskSerial, Vendor1).Expect(ReadPage, Summed(Pattern(256)))
            .Expect(AskRunning, [0x00]).Expect(SelectBank0, Yes);
        using var driver = Driver(link);
        Assert.Equal((byte)1, driver.Identity.Vendor);
        Assert.Equal((0, 0), (driver.RunningBank, driver.SelectedBank));
        Assert.True(link.Finished);
    }

    [Fact]
    public void AnOstrichWithAVendorIsNotGivenUpForOneDamagedAnswer() {
        using var link = new ScriptedLink().Expect(AskVersion, Version2).Expect(AskSerial, Vendor1).Expect(ReadPage, No)
            .Expect(AskVersion, Version2).Expect(ReadPage, Summed(Pattern(256))).Expect(AskRunning, [0x00]).Expect(SelectBank0, Yes);
        using var driver = Driver(link);
        Assert.Equal((byte)1, driver.Identity.Vendor);
        Assert.True(link.Finished);
    }

    private static string VendorProblem(string what) =>
        $"This Ostrich is set to vendor 1, and a small test read without encryption, tried twice, {what}. "
        + "It may take encrypted commands only, which this program cannot send. "
        + "Set it back to vendor 0 with the program that set it, then try again.";

    public static TheoryData<byte[], string> NoPlainRead() => new() {
        { [], "was not answered" },
        { [0x3F], "was refused" },
        { [0x11, 0x22], "was answered in part only" },
        { [.. Summed(Pattern(256))[..^1], 0x00], "was answered with bytes that do not add up" },
    };

    [Theory]
    [MemberData(nameof(NoPlainRead))]
    public void AnOstrichWithAVendorThatDoesNotAnswerAPlainReadIsNotUsedAndTheReasonIsSaid(byte[] reply, string what) {
        using var link = new ScriptedLink().Expect(AskVersion, Version2).Expect(AskSerial, Vendor1).Expect(ReadPage, reply)
            .Expect(AskVersion, Version2).Expect(ReadPage, reply);
        var opening = OstrichDriver.Open(link);
        Assert.Null(opening.Driver);
        Assert.Equal(VendorProblem(what), opening.Problem);
        Assert.True(link.Finished);
    }

    [Fact]
    public void AnOstrichThatIsNotUsedForItsVendorIsNotLookedForAtAnotherSpeed() {
        static ScriptedLink Refusing(byte[] version) => new ScriptedLink().Expect(AskVersion, version).Expect(AskSerial, Vendor1).Expect(ReadPage, No)
            .Expect(AskVersion, version).Expect(ReadPage, No);
        using var fast = Refusing(Version2);
        var (open, speeds) = Port(fast);
        Assert.Equal(VendorProblem("was refused"), OstrichDriver.Open(open).Problem);
        Assert.Equal([921600], speeds);

        // Nor after its speed was raised.
        using var slow = new ScriptedLink().Expect(AskVersion, Version1).Expect(AskSpeed, Yes);
        using var raised = Refusing(Version1);
        (open, speeds) = Port(Silent(), slow, raised);
        Assert.Equal(VendorProblem("was refused"), OstrichDriver.Open(open).Problem);
        Assert.Equal([921600, 115200, 921600], speeds);
    }

    [Theory]
    [InlineData(new byte[] { 0x02, 0x01, 0x44 }, "a Moates Demon")]
    [InlineData(new byte[] { 0x0B, 0x01, 0x00 }, "a Moates Demon")]
    [InlineData(new byte[] { 0x05, 0x01, 0x58 }, "a Moates chip burner")]
    public void AnotherMoatesDeviceIsNamedAndSentNothingElse(byte[] reply, string what) {
        using var link = new ScriptedLink().Expect(AskVersion, reply);
        var opening = OstrichDriver.Open(link);
        Assert.Null(opening.Driver);
        Assert.Equal($"What answers on script is {what}, not an Ostrich. Choose the port the Ostrich is on.", opening.Problem);
        Assert.Equal(AskVersion, link.Written);
    }

    [Theory]
    [InlineData(new byte[] { 0x23, 0x7D, 0x17 })]
    [InlineData(new byte[] { 0x56, 0x56 })]
    [InlineData(new byte[] { 0x14, 0x04, 0x4F, 0x00 })]
    public void AnythingElseThatAnswersIsNotTakenForAnOstrich(byte[] reply) {
        using var link = new ScriptedLink().Expect(AskVersion, reply).Expect(AskVersion, reply);
        var opening = OstrichDriver.Open(link);
        Assert.Null(opening.Driver);
        Assert.Equal("Something answers on script, but not as an Ostrich does. Check that the port chosen is the Ostrich's.", opening.Problem);
        Assert.True(link.Finished);
    }

    [Fact]
    public void SilenceIsSaidAfterTwoTries() {
        using var link = new ScriptedLink().Expect(AskVersion, []).Expect(AskVersion, []);
        var opening = OstrichDriver.Open(link);
        Assert.Null(opening.Driver);
        Assert.Equal("No Ostrich answers on script. Check that its USB cable is plugged in and that the port chosen is the Ostrich's.", opening.Problem);
        Assert.True(link.Finished);
    }

    [Fact]
    public void AnOstrichLeftWaitingForTheRestOfACommandIsFoundOnTheSecondTry() {
        using var link = new ScriptedLink().Expect(AskVersion, No).Expect(AskVersion, Version2)
            .Expect(AskSerial, Serial).Expect(AskRunning, [0x00]).Expect(SelectBank0, Yes);
        using var driver = Driver(link);
        Assert.True(link.Finished);
    }

    [Fact]
    public void ReadsAndWritesGoToTheBankTheEcuRunsFrom() {
        using var link = new ScriptedLink().Expect(AskVersion, Version2).Expect(AskSerial, Serial)
            .Expect(AskRunning, [0x03]).Expect([0x42, 0x52, 0x03, 0x97], Yes);
        using var driver = Driver(link);
        Assert.Equal(3, driver.RunningBank);
        Assert.True(link.Finished);

        // All of the memory at once: a 27C256 socket is taken to see the first bank of it.
        using var whole = new ScriptedLink().Expect(AskVersion, Version2).Expect(AskSerial, Serial).Expect(AskRunning, [0x08]).Expect(SelectBank0, Yes);
        using var other = Driver(whole);
        Assert.Equal(8, other.RunningBank);
        Assert.True(whole.Finished);
    }

    /// <summary>The question about the bank has no answer of its own that says "damaged": a sum that is wrong is refused with the byte a device without banks answers.</summary>
    [Theory]
    [InlineData(new byte[] { 0x3F })]
    [InlineData(new byte[] { 0x20 })]
    [InlineData(new byte[] { })]
    public void AQuestionAboutTheBankThatGoesWrongOnceIsAskedAgain(byte[] reply) {
        using var link = new ScriptedLink().Expect(AskVersion, Version2).Expect(AskSerial, Serial).Expect(AskRunning, reply)
            .Expect(AskVersion, Version2).Expect(AskRunning, [0x03]).Expect([0x42, 0x52, 0x03, 0x97], Yes);
        using var driver = Driver(link);
        Assert.Equal((3, 3), (driver.RunningBank, driver.SelectedBank));
        Assert.True(link.Finished);
    }

    /// <summary>The bank is known and the choice of it goes wrong: both are done again, and the device is not taken for one without banks.</summary>
    [Fact]
    public void AFirstChoiceOfTheBankThatGoesWrongIsMadeAgain() {
        using var link = new ScriptedLink().Expect(AskVersion, Version2).Expect(AskSerial, Serial).Expect(AskRunning, [0x03]).Expect([0x42, 0x52, 0x03, 0x97], No)
            .Expect(AskVersion, Version2).Expect(AskRunning, [0x03]).Expect([0x42, 0x52, 0x03, 0x97], Yes);
        using var driver = Driver(link);
        Assert.Equal((3, 3), (driver.RunningBank, driver.SelectedBank));
        Assert.True(link.Finished);
    }

    /// <summary>Only a device that refuses the question each time has no banks. One that also answers something else, or nothing, is one whose bank is not known.</summary>
    [Theory]
    [InlineData(new byte[] { }, new byte[] { }, new byte[] { })]
    [InlineData(new byte[] { 0x20 }, new byte[] { 0x20 }, new byte[] { 0x20 })]
    [InlineData(new byte[] { 0x3F }, new byte[] { 0x20 }, new byte[] { 0x3F })]
    [InlineData(new byte[] { 0x3F }, new byte[] { 0x3F }, new byte[] { })]
    public void AnOstrichWhoseBankIsNotKnownIsNotUsed(byte[] first, byte[] second, byte[] third) {
        using var link = new ScriptedLink().Expect(AskVersion, Version2).Expect(AskSerial, Serial).Expect(AskRunning, first)
            .Expect(AskVersion, Version2).Expect(AskRunning, second).Expect(AskVersion, Version2).Expect(AskRunning, third);
        var opening = OstrichDriver.Open(link);
        Assert.Null(opening.Driver);
        Assert.NotNull(opening.Problem);
        Assert.True(link.Finished);
    }

    [Fact]
    public void BanksAreSelectedRunAndKept() {
        using var link = Found()
            .Expect([0x42, 0x52, 0x02, 0x96], Yes)
            .Expect(Run2, Yes).Expect(AskRunning, [0x02]).Expect(Select2, Yes)
            .Expect(Keep5, Yes).Expect(AskRunning, [0x02]).Expect(Select2, Yes);
        using var driver = Driver(link);
        Assert.Null(driver.SelectBank(2).Problem);
        Assert.Equal((0, 2), (driver.RunningBank, driver.SelectedBank));
        Assert.Null(driver.RunBank(2).Problem);
        Assert.Equal((2, 2), (driver.RunningBank, driver.SelectedBank));
        Assert.Null(driver.StartWithBank(5).Problem);
        Assert.Equal((2, 2), (driver.RunningBank, driver.SelectedBank));
        Assert.True(link.Finished);
        Assert.Throws<ArgumentOutOfRangeException>(() => driver.SelectBank(8));
        Assert.Throws<ArgumentOutOfRangeException>(() => driver.RunBank(-1));
    }

    private static readonly byte[] Run2 = [0x42, 0x45, 0x02, 0x89];
    private static readonly byte[] Select1 = [0x42, 0x52, 0x01, 0x95];
    private static readonly byte[] Select2 = [0x42, 0x52, 0x02, 0x96];
    private static readonly byte[] Keep5 = [0x42, 0x53, 0x05, 0x9A];
    private static readonly byte[] WriteOne = [0x57, 0x01, 0xF0, 0x51, 0xA7, 0x40];

    /// <summary>The ECU runs from bank 2 and the command that has writes go there too is lost: the next write must not go to bank 0 and be called good.</summary>
    [Fact]
    public void ALostSelectionIsMadeAgainBeforeTheNextWrite() {
        using var link = Found().Expect(Run2, Yes).Expect(AskRunning, [0x02]).Expect(Select2, [])
            .Expect(AskVersion, Version2).Expect(AskRunning, [0x02]).Expect(Select2, Yes).Expect(WriteOne, Yes);
        using var driver = Driver(link);
        Assert.Equal(EmulatorOutcome.NoReply, driver.RunBank(2).Outcome);
        Assert.Equal((2, 2), (driver.RunningBank, driver.SelectedBank));
        Assert.Null(driver.Write(0x7051, [0xA7]).Problem);
        Assert.True(link.Finished);
    }

    /// <summary>With no answer to the command, the ECU may run from either bank; the emulator is asked which, and writes go where it says.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(2, 2)]
    public void AnUnansweredChangeOfBankIsAskedAbout(byte runs, int bank) {
        using var link = Found().Expect(Run2, []).Expect(AskVersion, Version2).Expect(AskRunning, [runs])
            .Expect(Summed(0x42, 0x52, (byte)bank), Yes).Expect(WriteOne, Yes);
        using var driver = Driver(link);
        Assert.Equal(EmulatorOutcome.NoReply, driver.RunBank(2).Outcome);
        Assert.Null(driver.RunningBank);
        Assert.Null(driver.Write(0x7051, [0xA7]).Problem);
        Assert.Equal((bank, bank), (driver.RunningBank, driver.SelectedBank));
        Assert.True(link.Finished);
    }

    /// <summary>The emulator says it has done it, and that the ECU runs from the bank it had: it is believed on the second.</summary>
    [Fact]
    public void ABankThatIsNotRunAfterAllIsSaid() {
        using var link = Found().Expect(Run2, Yes).Expect(AskRunning, [0x00]).Expect(SelectBank0, Yes);
        using var driver = Driver(link);
        Assert.Equal(EmulatorOutcome.Refused, driver.RunBank(2).Outcome);
        Assert.Equal((0, 0), (driver.RunningBank, driver.SelectedBank));
        Assert.True(link.Finished);
    }

    /// <summary>A write meant for a bank the ECU does not run from must not end in the running one because another command went wrong.</summary>
    [Fact]
    public void ABankThatIsNotTakenLeavesTheSelectionAsItWas() {
        byte[] run6 = [0x42, 0x45, 0x06, 0x8D];
        byte[] select6 = [0x42, 0x52, 0x06, 0x9A];
        using var link = Found().Expect(Select1, Yes)
            .Expect(run6, No).Expect(AskVersion, Version2).Expect(AskRunning, [0x00]).Expect(Select1, Yes)
            .Expect(select6, No).Expect(AskVersion, Version2).Expect(AskRunning, [0x00]).Expect(Select1, Yes)
            .Expect(WriteOne, Yes);
        using var driver = Driver(link);
        Assert.Null(driver.SelectBank(1).Problem);
        Assert.Equal(EmulatorOutcome.Refused, driver.RunBank(6).Outcome);
        Assert.Equal((0, 1), (driver.RunningBank, driver.SelectedBank));
        Assert.Equal(EmulatorOutcome.Refused, driver.SelectBank(6).Outcome);
        Assert.Equal((0, 1), (driver.RunningBank, driver.SelectedBank));
        Assert.Null(driver.Write(0x7051, [0xA7]).Problem);
        Assert.True(link.Finished);
    }

    /// <summary>A device that lost its power with the port still open is back at its start bank and writes to bank 0.</summary>
    [Fact]
    public void AfterARestartWritesStillGoToTheBankWorkedIn() {
        using var link = Found().Expect(Run2, Yes).Expect(AskRunning, [0x02]).Expect(Select2, Yes)
            .AsksBanks(2, 2).Expect(WriteOne, []).Expect(AskVersion, Version2).Expect(AskRunning, [0x00]).Expect(Select2, Yes).Expect(WriteOne, Yes);
        using var driver = Driver(link);
        Assert.Null(driver.RunBank(2).Problem);
        Assert.Equal(EmulatorOutcome.NoReply, driver.Write(0x7051, [0xA7]).Outcome);
        Assert.Null(driver.Write(0x7051, [0xA7]).Problem);
        // The ECU does not run from that bank any more, and the driver says so.
        Assert.Equal((0, 2), (driver.RunningBank, driver.SelectedBank));
        Assert.True(link.Finished);
    }

    /// <summary>
    /// The device restarts between two commands with the port open, and no answer goes wrong: the
    /// bank it reads and writes is 0 again, and the ECU runs from its start bank. The next write
    /// must not go to bank 0 and be called good.
    /// </summary>
    [Fact]
    public void ARestartNobodyNoticedIsFoundBeforeTheNextWrite() {
        using var link = Found().Expect(Run2, Yes).Expect(AskRunning, [0x02]).Expect(Select2, Yes)
            .AsksBanks(2, 2).Expect(WriteOne, Yes)
            .AsksBank(0).Expect(AskRunning, [0x01]).Expect(Select2, Yes).Expect(WriteOne, Yes);
        using var driver = Driver(link);
        Assert.Null(driver.RunBank(2).Problem);
        Assert.Null(driver.Write(0x7051, [0xA7]).Problem);
        Assert.Null(driver.Write(0x7051, [0xA7]).Problem);
        // The write is where it was meant to go, and the driver says that the ECU does not run from there any more.
        Assert.Equal((1, 2), (driver.RunningBank, driver.SelectedBank));
        Assert.True(link.Finished);
    }

    /// <summary>In bank 0 a restart does not move reads and writes, but it can move the ECU: that is said too.</summary>
    [Fact]
    public void ARestartWhileInBank0ShowsInTheRunningBank() {
        using var link = Found().AsksBanks(0, 1).Expect(WriteOne, Yes);
        using var driver = Driver(link);
        Assert.Null(driver.Write(0x7051, [0xA7]).Problem);
        Assert.Equal((1, 0), (driver.RunningBank, driver.SelectedBank));
        Assert.True(link.Finished);
    }

    /// <summary>A comparison with the wrong bank would call a good write bad, or a bad one good.</summary>
    [Fact]
    public void ARestartNobodyNoticedIsFoundBeforeAComparison() {
        using var link = Found().Expect(Select2, Yes)
            .AsksBank(0).Expect(AskRunning, [0x00]).Expect(Select2, Yes).Expect([0x52, 0x01, 0xF0, 0x51, 0x94], [0xA7, 0xA7]);
        using var driver = Driver(link);
        Assert.Null(driver.SelectBank(2).Problem);
        Assert.True(driver.Verify(0x7051, [0xA7]).Same);
        Assert.True(link.Finished);
    }

    /// <summary>A restart between two blocks of one long write or read costs no block.</summary>
    [Fact]
    public void ARestartInTheMiddleOfAWriteOrAReadIsFoundBeforeTheNextBlock() {
        var bytes = Pattern(8192);
        byte[] first = Summed([0x5A, 0x57, 0x10, 0x00, 0x80, .. bytes[..4096]]), second = Summed([0x5A, 0x57, 0x10, 0x00, 0x90, .. bytes[4096..]]);
        using var link = Found().Expect(Select2, Yes)
            .AsksBanks(2).Expect(first, Yes)
            .AsksBank(0).Expect(AskRunning, [0x00]).Expect(Select2, Yes).Expect(second, Yes)
            .AsksBanks(2).Expect(Summed(0x5A, 0x52, 0x10, 0x00, 0x80), Summed(bytes[..4096]))
            .AsksBank(0).Expect(AskRunning, [0x00]).Expect(Select2, Yes).Expect(Summed(0x5A, 0x52, 0x10, 0x00, 0x90), Summed(bytes[4096..]));
        using var driver = Driver(link);
        Assert.Null(driver.SelectBank(2).Problem);
        Assert.Equal(new EmulatorResult(EmulatorOutcome.Good, 8192, null), driver.Write(0, bytes));
        Assert.True(driver.Verify(0, bytes).Same);
        Assert.True(link.Finished);
    }

    /// <summary>The question itself goes wrong, or the device does not know it: it is found again, its bank selected, and the write made all the same.</summary>
    [Theory]
    [InlineData(new byte[] { })]
    [InlineData(new byte[] { 0x3F })]
    [InlineData(new byte[] { 0x20 })]
    public void AWriteWhoseQuestionAboutTheBankGoesWrongIsMadeAllTheSame(byte[] reply) {
        byte[] askSelected = [0x42, 0x52, 0x52, 0xE6];
        using var link = FoundAgain(Found().Expect(askSelected, reply)).Expect(WriteOne, Yes);
        FoundAgain(link.AsksBank().Expect(AskRunning, reply)).Expect(WriteOne, Yes);
        using var driver = Driver(link);
        Assert.Null(driver.Write(0x7051, [0xA7]).Problem);
        Assert.Null(driver.Write(0x7051, [0xA7]).Problem);
        Assert.True(link.Finished);
    }

    [Theory]
    [InlineData(new byte[] { 0x3F }, new byte[] { }, EmulatorOutcome.Refused)]
    [InlineData(new byte[] { 0x20 }, new byte[] { }, EmulatorOutcome.Damaged)]
    [InlineData(new byte[] { 0x00 }, new byte[] { 0x3F }, EmulatorOutcome.Refused)]
    public void NothingIsWrittenUntilTheBankIsKnownAndSelected(byte[] running, byte[] selected, EmulatorOutcome outcome) {
        using var link = Found().AsksBanks().Expect(WriteOne, []).Expect(AskVersion, Version2).Expect(AskRunning, running);
        if (selected.Length > 0) link.Expect(SelectBank0, selected);
        FoundAgain(link).Expect(WriteOne, Yes);
        using var driver = Driver(link);
        Assert.Equal(EmulatorOutcome.NoReply, driver.Write(0x7051, [0xA7]).Outcome);
        Assert.Equal(outcome, driver.Write(0x7051, [0xA7]).Outcome);
        Assert.Null(driver.Write(0x7051, [0xA7]).Problem);
        Assert.True(link.Finished);
    }

    /// <summary>By the maker's sheet the command for the start bank may switch the running one too: the emulator is asked.</summary>
    [Fact]
    public void AStartBankThatIsRunAtOnceIsNoticed() {
        using var link = Found().Expect(Keep5, Yes).Expect(AskRunning, [0x05]).Expect([0x42, 0x52, 0x05, 0x99], Yes)
            .Expect(Select1, Yes).Expect([0x42, 0x53, 0x02, 0x97], Yes).Expect(AskRunning, [0x02]).Expect(Select1, Yes);
        using var driver = Driver(link);
        Assert.Null(driver.StartWithBank(5).Problem);
        // Writes went to the bank the ECU ran from, and still do.
        Assert.Equal((5, 5), (driver.RunningBank, driver.SelectedBank));

        // A bank that was chosen apart from it stays chosen.
        Assert.Null(driver.SelectBank(1).Problem);
        Assert.Null(driver.StartWithBank(2).Problem);
        Assert.Equal((2, 1), (driver.RunningBank, driver.SelectedBank));
        Assert.True(link.Finished);
    }

    [Fact]
    public void ADeviceWithNoBanksSaysSoAndIsSentNothing() {
        using var link = new ScriptedLink().Expect(AskVersion, Version1).Expect(AskSerial, Serial).Expect(AskRunning, No)
            .Expect(AskVersion, Version1).Expect(AskRunning, No).Expect(AskVersion, Version1).Expect(AskRunning, No);
        using var driver = Driver(link);
        Assert.Null(driver.RunningBank);
        Assert.Null(driver.SelectedBank);
        Assert.True(link.Finished);
        var written = link.Written.Count;
        foreach (var result in new[] { driver.SelectBank(1), driver.RunBank(1), driver.StartWithBank(0) }) {
            Assert.Equal(EmulatorOutcome.Refused, result.Outcome);
            Assert.Equal("This emulator holds one ROM only, so there is no other bank to choose.", result.Problem);
        }
        Assert.Equal(written, link.Written.Count);

        // Nor is it asked about them before a write: the first one only finds it again after its last refusal.
        link.Expect(AskVersion, Version1).Expect(WriteOne, Yes).Expect(WriteOne, Yes).Expect([0x52, 0x01, 0xF0, 0x51, 0x94], [0xA7, 0xA7]);
        Assert.Null(driver.Write(0x7051, [0xA7]).Problem);
        Assert.Null(driver.Write(0x7051, [0xA7]).Problem);
        Assert.True(driver.Verify(0x7051, [0xA7]).Same);
        Assert.True(link.Finished);
    }

    [Fact]
    public void ABankTheDeviceDoesNotHaveIsSaid() {
        using var link = Found().Expect([0x42, 0x45, 0x01, 0x88], No);
        using var driver = Driver(link);
        var result = driver.RunBank(1);
        Assert.Equal((EmulatorOutcome.Refused, "The emulator did not take bank 1. It may not have that bank."), (result.Outcome, result.Problem));
        Assert.Equal(0, driver.RunningBank);
    }

    [Fact]
    public void AWholeRomIsReadInEightBlocksFromTheUpperHalfOfTheBank() {
        var rom = Pattern(OstrichDriver.RomLength);
        var link = Found();
        for (var block = 0; block < 8; block++) {
            if (block == 0) link.AsksBanks(); else link.AsksBank();
            link.Expect(Summed(0x5A, 0x52, 0x10, 0x00, (byte)(0x80 + block * 0x10)), Summed(rom[(block * 4096)..((block + 1) * 4096)]));
        }
        using var driver = Driver(link);
        var read = new byte[rom.Length];
        var told = new List<int>();
        var result = driver.Read(0, read, new Told(told.Add));
        Assert.Equal(new EmulatorResult(EmulatorOutcome.Good, 32768, null), result);
        Assert.Equal(rom, read);
        Assert.Equal(Enumerable.Range(1, 8).Select(n => n * 4096), told);
        Assert.True(link.Finished);
    }

    [Fact]
    public void AWholeRomIsWrittenInEightBlocks() {
        var rom = Pattern(OstrichDriver.RomLength);
        var link = Found();
        for (var block = 0; block < 8; block++) {
            if (block == 0) link.AsksBanks(); else link.AsksBank();
            link.Expect(Summed([0x5A, 0x57, 0x10, 0x00, (byte)(0x80 + block * 0x10), .. rom[(block * 4096)..((block + 1) * 4096)]]), Yes);
        }
        using var driver = Driver(link);
        var told = new List<int>();
        Assert.Equal(new EmulatorResult(EmulatorOutcome.Good, 32768, null), driver.Write(0, rom, new Told(told.Add)));
        Assert.Equal(32768, told[^1]);
        Assert.True(link.Finished);
    }

    [Fact]
    public void OneByteIsWrittenLiveInOneSmallCommand() {
        // ROM address 7051 is F051 in the bank.
        using var link = Found().AsksBanks().Expect([0x57, 0x01, 0xF0, 0x51, 0xA7, 0x40], Yes);
        using var driver = Driver(link);
        Assert.Null(driver.Write(0x7051, [0xA7]).Problem);
        Assert.True(link.Finished);
    }

    [Fact]
    public void AChangeShorterThanAPageIsOneCommandEvenAcrossPages() {
        var bytes = Pattern(10);
        using var link = Found().AsksBanks().Expect(Summed([0x57, 0x0A, 0x80, 0xFA, .. bytes]), Yes).AsksBanks().Expect([0x52, 0x0A, 0x80, 0xFA, 0xD6], Summed(bytes));
        using var driver = Driver(link);
        Assert.Null(driver.Write(0xFA, bytes).Problem);
        var read = new byte[10];
        Assert.Null(driver.Read(0xFA, read).Problem);
        Assert.Equal(bytes, read);
        Assert.True(link.Finished);
    }

    [Fact]
    public void ARangeThatStartsAndEndsInsidePagesHasWholePagesBetween() {
        // F0 to 1310: 16 bytes to the page's end, 4096 and 512 in whole pages, 16 left.
        var bytes = Pattern(0x1310 - 0xF0);
        using var link = Found()
            .AsksBanks().Expect(Summed([0x57, 0x10, 0x80, 0xF0, .. bytes[..0x10]]), Yes)
            .AsksBank().Expect(Summed([0x5A, 0x57, 0x10, 0x00, 0x81, .. bytes[0x10..0x1010]]), Yes)
            .AsksBank().Expect(Summed([0x5A, 0x57, 0x02, 0x00, 0x91, .. bytes[0x1010..0x1210]]), Yes)
            .AsksBank().Expect(Summed([0x57, 0x10, 0x93, 0x00, .. bytes[0x1210..]]), Yes);
        using var driver = Driver(link);
        Assert.Equal(bytes.Length, driver.Write(0xF0, bytes).Done);
        Assert.True(link.Finished);
    }

    [Fact]
    public void OnlyTheRomCanBeReached() {
        using var link = Found();
        using var driver = Driver(link);
        var written = link.Written.Count;
        Assert.Throws<ArgumentOutOfRangeException>(() => driver.Write(-1, [0]));
        Assert.Throws<ArgumentOutOfRangeException>(() => driver.Write(0x8000, [0]));
        Assert.Throws<ArgumentOutOfRangeException>(() => driver.Read(0x7FFF, new byte[2]));
        Assert.Throws<ArgumentOutOfRangeException>(() => driver.Verify(1, new byte[0x8000]));
        Assert.Equal(written, link.Written.Count);
    }

    public static TheoryData<byte[], EmulatorOutcome, string> BadReplies() => new() {
        { [], EmulatorOutcome.NoReply, "The emulator does not answer. Check its USB cable, then try again." },
        { [0x11], EmulatorOutcome.CutShort, "The emulator's answer broke off before its end. Try again; if it happens often, try another USB cable." },
        { [0x11, 0x22, 0x34], EmulatorOutcome.Damaged, "The emulator's answer was damaged on the way. Try again; if it happens often, try another USB cable." },
        { [0x3F], EmulatorOutcome.Refused, "The emulator did not take the command. Try again; if it happens often, try another USB cable." },
    };

    [Theory]
    [MemberData(nameof(BadReplies))]
    public void ABadAnswerIsSaidAndTheEmulatorFoundAgainBeforeTheNext(byte[] reply, EmulatorOutcome outcome, string problem) {
        byte[] ask = [0x52, 0x02, 0x80, 0x10, 0xE4];
        using var link = FoundAgain(Found().AsksBanks().Expect(ask, reply)).Expect(ask, [0x11, 0x22, 0x33]);
        using var driver = Driver(link);
        var read = new byte[2];
        var result = driver.Read(0x10, read);
        Assert.Equal(new EmulatorResult(outcome, 0, problem), result);
        // Nothing of the bad answer is handed on.
        Assert.Equal([0, 0], read);

        Assert.Null(driver.Read(0x10, read).Problem);
        Assert.Equal([0x11, 0x22], read);
        Assert.True(link.Finished);
    }

    [Fact]
    public void WhatStillComesAfterABadAnswerIsLetPass() {
        byte[] ask = [0x52, 0x01, 0x80, 0x10, 0xE3];
        using var link = FoundAgain(Found().AsksBanks().Expect(ask, [0x11, 0x12, 0x99, 0x98])).Expect(ask, [0x11, 0x11]);
        using var driver = Driver(link);
        var read = new byte[1];
        Assert.Equal(EmulatorOutcome.Damaged, driver.Read(0x10, read).Outcome);
        Assert.Equal(EmulatorOutcome.Good, driver.Read(0x10, read).Outcome);
        Assert.True(link.Finished);
    }

    /// <summary>
    /// A line on which the first byte of an answer arrives by itself and the rest after
    /// <paramref name="gap"/>. No time passes: what a read would have waited in vain is added up.
    /// </summary>
    private sealed class Halting(ScriptedLink link, TimeSpan gap) : IEcuLink {
        private bool started;

        public TimeSpan Waited { get; private set; }

        public string Name => link.Name;

        public void Write(ReadOnlySpan<byte> data) {
            started = false;
            link.Write(data);
        }

        public int Read(Span<byte> buffer, TimeSpan timeout) {
            var read = !started ? link.Read(buffer[..1], timeout) : timeout < gap ? 0 : link.Read(buffer, timeout);
            started |= read > 0;
            if (read == 0) Waited += timeout;
            return read;
        }

        public void DiscardInput() => link.DiscardInput();

        public void Dispose() => link.Dispose();
    }

    [Fact]
    public void ARefusedReadIsKnownAtOnce() {
        using var script = Found().AsksBanks().Expect(Summed(0x5A, 0x52, 0x10, 0x00, 0x80), No);
        using var link = new Halting(script, TimeSpan.Zero);
        using var driver = Driver(link);
        var before = link.Waited;
        Assert.Equal(EmulatorOutcome.Refused, driver.Read(0, new byte[4096]).Outcome);
        Assert.InRange(link.Waited - before, TimeSpan.Zero, TimeSpan.FromMilliseconds(500));
    }

    /// <summary>The byte of a refusal is also a byte like any other, and a USB adapter can hand on the start of a block before the rest.</summary>
    [Fact]
    public void ABlockThatStartsWithTheByteOfARefusalIsRead() {
        byte[] bytes = [0x3F, .. Pattern(4095)];
        using var script = Found().AsksBanks().Expect(Summed(0x5A, 0x52, 0x10, 0x00, 0x80), Summed(bytes))
            .AsksBanks().Expect([0x52, 0x01, 0x80, 0x00, 0xD3], [0x3F, 0x3F]);
        using var driver = Driver(new Halting(script, TimeSpan.FromMilliseconds(50)));
        var read = new byte[4096];
        Assert.Null(driver.Read(0, read).Problem);
        Assert.Equal(bytes, read);
        Assert.Null(driver.Read(0, read.AsSpan(..1)).Problem);
        Assert.Equal(0x3F, read[0]);
        Assert.True(script.Finished);
    }

    [Fact]
    public void AnEmulatorThatIsGoneIsNotSentTheNextCommand() {
        byte[] ask = [0x52, 0x01, 0x80, 0x10, 0xE3];
        using var link = Found().AsksBanks().Expect(ask, []).Expect(AskVersion, []).Expect(AskVersion, []);
        using var driver = Driver(link);
        Assert.Equal(EmulatorOutcome.NoReply, driver.Read(0x10, new byte[1]).Outcome);
        Assert.Equal(EmulatorOutcome.NoReply, driver.Read(0x10, new byte[1]).Outcome);
        Assert.True(link.Finished);
    }

    [Fact]
    public void AWriteThatStopsPartWaySaysHowFarItCame() {
        var bytes = Pattern(8192);
        using var link = Found()
            .AsksBanks().Expect(Summed([0x5A, 0x57, 0x10, 0x00, 0x80, .. bytes[..4096]]), Yes)
            .AsksBank().Expect(Summed([0x5A, 0x57, 0x10, 0x00, 0x90, .. bytes[4096..]]), No);
        using var driver = Driver(link);
        var result = driver.Write(0, bytes);
        Assert.Equal((EmulatorOutcome.Refused, 4096), (result.Outcome, result.Done));
        Assert.Equal("The emulator did not take what was sent. What it holds may now be part old and part new, so send it again.", result.Problem);
        Assert.True(link.Finished);
    }

    [Fact]
    public void VerifyFindsWhereTheEmulatorDiffers() {
        var expected = Pattern(4096 + 256);
        var held = (byte[])expected.Clone();
        held[0x123] ^= 0x10;
        held[0x124] ^= 0x01;
        held[0x1080] ^= 0x80;
        using var link = Found()
            .AsksBanks().Expect(Summed(0x5A, 0x52, 0x10, 0x00, 0xE0), Summed(held[..4096])).AsksBank().Expect(Summed(0x5A, 0x52, 0x01, 0x00, 0xF0), Summed(held[4096..]))
            .AsksBanks().Expect(Summed(0x5A, 0x52, 0x10, 0x00, 0xE0), Summed(expected[..4096])).AsksBank().Expect(Summed(0x5A, 0x52, 0x01, 0x00, 0xF0), Summed(expected[4096..]));
        using var driver = Driver(link);
        var found = driver.Verify(0x6000, expected);
        Assert.Null(found.Result.Problem);
        Assert.Equal((0x6123, 3, false), (found.FirstDifference, found.Differing, found.Same));

        var same = driver.Verify(0x6000, expected);
        Assert.Equal((null, 0, true), (same.FirstDifference, same.Differing, same.Same));
        Assert.True(link.Finished);
    }

    [Fact]
    public void AVerifyThatCouldNotReadIsNotTheSame() {
        using var link = Found().AsksBanks().Expect(Summed(0x52, 0x01, 0x80, 0x00), []);
        using var driver = Driver(link);
        var found = driver.Verify(0, [0x00]);
        Assert.Equal(EmulatorOutcome.NoReply, found.Result.Outcome);
        Assert.False(found.Same);
    }

    [Fact]
    public void AWriteIsStoppedBetweenBlocksAndTheNextCommandNeedsNoRecovery() {
        var rom = Pattern(OstrichDriver.RomLength);
        using var link = Found().AsksBanks().Expect(Summed([0x5A, 0x57, 0x10, 0x00, 0x80, .. rom[..4096]]), Yes).AsksBanks().Expect([0x57, 0x01, 0x80, 0x00, 0x01, 0xD9], Yes);
        using var driver = Driver(link);
        using var stop = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => driver.Write(0, rom, new Told(_ => stop.Cancel()), stop.Token));
        Assert.Null(driver.Write(0, [0x01]).Problem);
        Assert.True(link.Finished);
    }

    /// <summary>Hands out one script for each time a port is opened, and notes the speeds.</summary>
    private static (Func<int, IEcuLink> Open, List<int> Speeds) Port(params ScriptedLink[] links) {
        var speeds = new List<int>();
        return (speed => {
            speeds.Add(speed);
            return links[speeds.Count - 1];
        }, speeds);
    }

    private static ScriptedLink Silent() => new ScriptedLink().Expect(AskVersion, []).Expect(AskVersion, []);

    [Fact]
    public void AnOstrichAtFullSpeedIsNotAskedToChange() {
        using var link = Found();
        var (open, speeds) = Port(link);
        using var driver = OstrichDriver.Open(open).Driver;
        Assert.NotNull(driver);
        Assert.Equal([921600], speeds);
        Assert.True(link.Finished);
    }

    [Fact]
    public void AnOstrichAtItsStartSpeedIsRaisedToFullSpeed() {
        using var silent = Silent();
        using var slow = new ScriptedLink().Expect(AskVersion, Version1).Expect(AskSpeed, Yes);
        using var fast = Found(Version1);
        var (open, speeds) = Port(silent, slow, fast);
        using var driver = OstrichDriver.Open(open).Driver;
        Assert.Equal("Ostrich 1.0", driver?.Identity.Name);
        Assert.Equal([921600, 115200, 921600], speeds);
        Assert.True(silent.Finished && slow.Finished && fast.Finished);
    }

    [Fact]
    public void AnOstrichThatDoesNotChangeItsSpeedIsUsedAtTheOneItHas() {
        using var silent = Silent();
        using var slow = new ScriptedLink().Expect(AskVersion, Version1).Expect(AskSpeed, No)
            .Expect(AskVersion, Version1).Expect(AskSerial, Serial).Expect(AskRunning, [0x00]).Expect(SelectBank0, Yes);
        var (open, speeds) = Port(silent, slow);
        using var driver = OstrichDriver.Open(open).Driver;
        Assert.NotNull(driver);
        Assert.Equal([921600, 115200], speeds);
        Assert.True(slow.Finished);
    }

    [Fact]
    public void AnOstrichThatIsNotHeardAtFullSpeedIsLookedForAtTheOneItHad() {
        using var silent = Silent();
        using var slow = new ScriptedLink().Expect(AskVersion, Version1).Expect(AskSpeed, Yes);
        using var stillSilent = Silent();
        using var stays = Found(Version1);
        var (open, speeds) = Port(silent, slow, stillSilent, stays);
        using var driver = OstrichDriver.Open(open).Driver;
        Assert.NotNull(driver);
        Assert.Equal([921600, 115200, 921600, 115200], speeds);
        Assert.True(stays.Finished);
    }

    /// <summary>Hands out the scripts as <see cref="Port"/> does, but the port is still taken the given number of times before each opening after the first.</summary>
    private static (Func<int, IEcuLink> Open, List<int> Speeds) SlowPort(int taken, params ScriptedLink[] links) {
        var speeds = new List<int>();
        var left = 0;
        return (speed => {
            if (left-- > 0) throw new LinkException("could not open COM3: another program is using it");
            left = taken;
            speeds.Add(speed);
            return links[speeds.Count - 1];
        }, speeds);
    }

    [Fact]
    public void APortThatIsNotReleasedAtOnceIsOpenedALittleLater() {
        using var slow = new ScriptedLink().Expect(AskVersion, Version1).Expect(AskSpeed, Yes);
        using var fast = Found(Version1);
        var (open, speeds) = SlowPort(2, Silent(), slow, fast);
        using var driver = OstrichDriver.Open(open).Driver;
        Assert.NotNull(driver);
        Assert.Equal([921600, 115200, 921600], speeds);
        Assert.True(slow.Finished && fast.Finished);
    }

    /// <summary>The port closed for a change of speed does not open again, before or after the Ostrich was told to change.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APortThatDoesNotOpenAgainIsAProblemAndNotAnException(bool afterTheChange) {
        using var slow = new ScriptedLink().Expect(AskVersion, Version1).Expect(AskSpeed, Yes);
        ScriptedLink[] links = afterTheChange ? [Silent(), slow] : [Silent()];
        var opened = 0;
        var opening = OstrichDriver.Open(_ => opened < links.Length ? links[opened++] : throw new LinkException("could not open COM3: another program is using it"));
        Assert.Null(opening.Driver);
        Assert.Equal("The port did not open again for a change of speed. Close any other program that uses it, then try again.", opening.Problem);
        Assert.Equal(links.Length, opened);
        Assert.Equal(afterTheChange, slow.Finished);
    }

    /// <summary>A port that cannot be opened in the first place is the caller's to know, as with every link.</summary>
    [Fact]
    public void APortThatNeverOpensIsALinkThatCouldNotBeOpened() {
        var tries = 0;
        Assert.Throws<LinkException>(() => OstrichDriver.Open(_ => {
            tries++;
            throw new LinkException("could not open COM3: there is no such serial port");
        }));
        Assert.Equal(1, tries);
    }

    [Fact]
    public void NothingAtEitherSpeedIsSaidOnce() {
        using var first = Silent();
        using var second = Silent();
        var (open, speeds) = Port(first, second);
        var opening = OstrichDriver.Open(open);
        Assert.Null(opening.Driver);
        Assert.StartsWith("No Ostrich answers on script.", opening.Problem, StringComparison.Ordinal);
        Assert.Equal([921600, 115200], speeds);
    }

    [Fact]
    public void AnotherDeviceIsNotAskedToChangeItsSpeed() {
        using var link = new ScriptedLink().Expect(AskVersion, [0x05, 0x01, 0x58]);
        var (open, speeds) = Port(link);
        Assert.Contains("chip burner", OstrichDriver.Open(open).Problem, StringComparison.Ordinal);
        Assert.Equal([921600], speeds);
    }
}

/// <summary>The driver against the Ostrich in the virtual ECU's ROM socket.</summary>
[Trait("Category", "Tools")]
public class OstrichVirtualEcuTests(ITestOutputHelper output) {
    private const string Stock = "hondaecu/test-roms/hondabase/ecu-roms/37820-P28-L50.bin";

    [VirtualEcuFact(Stock)]
    public void TheRomIsReadWrittenAndVerified() {
        var rom = File.ReadAllBytes(Workspace.P28Stock)[..OstrichDriver.RomLength];
        using var ecu = new VirtualEcu(Workspace.P28Stock, oneWire: true, seconds: 60, ostrich: true);
        using var driver = Opened(OstrichDriver.Open(TcpLink.Connect("127.0.0.1", ecu.OstrichPort, TimeSpan.FromSeconds(5))));
        Assert.Equal(("Ostrich 2.0", "20.04", "45 4D 55 4C 41 54 45 44"), (driver.Identity.Name, driver.Identity.Firmware, driver.Identity.Serial));

        // ROM address 0 of the driver is the first byte of the ROM file: the whole file is there.
        var read = new byte[rom.Length];
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Null(driver.Read(0, read).Problem);
        var reading = clock.Elapsed.TotalMilliseconds;
        Assert.Equal(rom, read);

        // A bank the ECU does not run from is filled with something else and read back.
        Assert.Null(driver.SelectBank(1).Problem);
        var other = rom.Select(b => (byte)~b).ToArray();
        clock.Restart();
        Assert.Null(driver.Write(0, other).Problem);
        output.WriteLine($"the ROM read in {reading:F1} ms, written in {clock.Elapsed.TotalMilliseconds:F1} ms");
        Assert.True(driver.Verify(0, other).Same);
        Assert.Null(driver.Write(0xF3, [1, 2, 3]).Problem);
        var changed = driver.Verify(0, other);
        Assert.Equal((0xF3, 3), (changed.FirstDifference, changed.Differing));

        // The bank the ECU runs from is as it was.
        Assert.Null(driver.SelectBank(0).Problem);
        Assert.True(driver.Verify(0, rom).Same);
    }

    [VirtualEcuFact(Stock)]
    public void ACommandCutShortIsRecoveredFrom() {
        using var ecu = new VirtualEcu(Workspace.P28Stock, oneWire: true, seconds: 60, ostrich: true);
        using var link = TcpLink.Connect("127.0.0.1", ecu.OstrichPort, TimeSpan.FromSeconds(5));
        // The start of a write of 16 bytes: what is sent next is swallowed as part of it. Another
        // program can leave the emulator so, and it is found all the same.
        byte[] begun = [0x57, 0x10, 0x80, 0x00];
        link.Write(begun);
        using var driver = Opened(OstrichDriver.Open(link));
        // In the middle of a session it swallows the question before the read, which changes
        // nothing: the emulator is found again and the read made all the same.
        link.Write(begun);
        var read = new byte[4];
        Assert.Null(driver.Read(0, read).Problem);
        Assert.Equal(File.ReadAllBytes(Workspace.P28Stock)[..4], read);
    }

    /// <summary>The virtual ECU's Ostrich takes a vendor and goes on answering plain commands. Whether a real one does is not known.</summary>
    [VirtualEcuFact(Stock)]
    public void AnOstrichWithAVendorThatAnswersPlainCommandsIsUsed() {
        using var ecu = new VirtualEcu(Workspace.P28Stock, oneWire: true, seconds: 60, ostrich: true);
        using var link = TcpLink.Connect("127.0.0.1", ecu.OstrichPort, TimeSpan.FromSeconds(5));
        // Vendor 1, by the serial number the device has.
        link.Write([0x4E, 0x01, 0x45, 0x4D, 0x55, 0x4C, 0x41, 0x54, 0x45, 0x44, 0xA0]);
        var answer = new byte[1];
        Assert.Equal(1, link.ReadExact(answer, TimeSpan.FromSeconds(5)));
        Assert.Equal((byte)'O', answer[0]);

        using var driver = Opened(OstrichDriver.Open(link));
        Assert.Equal((byte)1, driver.Identity.Vendor);
        Assert.Null(driver.Write(0x7051, [0xA7]).Problem);
        var held = new byte[1];
        Assert.Null(driver.Read(0x7051, held).Problem);
        Assert.Equal(0xA7, held[0]);
    }

    /// <summary>A line on which one command is changed on its way, or lost when nothing is left of it.</summary>
    private sealed class Meddled(IEcuLink link) : IEcuLink {
        public byte[]? Command { get; set; }

        public byte[] Instead { get; set; } = [];

        public string Name => link.Name;

        public void Write(ReadOnlySpan<byte> data) {
            if (Command is null || !data.SequenceEqual(Command)) {
                link.Write(data);
                return;
            }
            Command = null;
            link.Write(Instead);
        }

        public int Read(Span<byte> buffer, TimeSpan timeout) => link.Read(buffer, timeout);

        public void DiscardInput() => link.DiscardInput();

        public void Dispose() => link.Dispose();
    }

    /// <summary>
    /// The ECU is put on bank 2 and the command that has writes go there too is lost. The next
    /// write is called good, so it must be in bank 2, and bank 0 must be as it was.
    /// </summary>
    [VirtualEcuFact(Stock)]
    public void AWriteAfterALostSelectionReachesTheBankTheEcuRunsFrom() {
        var rom = File.ReadAllBytes(Workspace.P28Stock)[..OstrichDriver.RomLength];
        using var ecu = new VirtualEcu(Workspace.P28Stock, oneWire: true, seconds: 60, ostrich: true);
        using var link = new Meddled(TcpLink.Connect("127.0.0.1", ecu.OstrichPort, TimeSpan.FromSeconds(5)));
        using var driver = Opened(OstrichDriver.Open(link));
        Assert.Null(driver.SelectBank(2).Problem);
        Assert.Null(driver.Write(0, rom).Problem);
        Assert.Null(driver.SelectBank(0).Problem);

        link.Command = [0x42, 0x52, 0x02, 0x96];
        Assert.Equal(EmulatorOutcome.NoReply, driver.RunBank(2).Outcome);
        Assert.Null(link.Command);
        byte[] change = [(byte)~rom[0x7051]];
        Assert.Null(driver.Write(0x7051, change).Problem);

        var held = new byte[1];
        Assert.Null(driver.SelectBank(0).Problem);
        Assert.True(driver.Verify(0, rom).Same);
        Assert.Null(driver.SelectBank(2).Problem);
        Assert.Null(driver.Read(0x7051, held).Problem);
        Assert.Equal(change, held);
        Assert.Equal((2, 2), (driver.RunningBank, driver.SelectedBank));
    }

    /// <summary>
    /// The emulator's banks are set back as a restart does it, by commands the driver does not see:
    /// the virtual ECU has no restart of its own. The next write is called good, so it must be in
    /// the bank that was chosen, and the comparison after another such restart must be of that bank.
    /// </summary>
    [VirtualEcuFact(Stock)]
    public void AWriteAfterARestartNobodyNoticedReachesTheBankWorkedIn() {
        var rom = File.ReadAllBytes(Workspace.P28Stock)[..OstrichDriver.RomLength];
        using var ecu = new VirtualEcu(Workspace.P28Stock, oneWire: true, seconds: 60, ostrich: true);
        using var link = TcpLink.Connect("127.0.0.1", ecu.OstrichPort, TimeSpan.FromSeconds(5));
        using var driver = Opened(OstrichDriver.Open(link));
        void Restart() {
            var answers = new byte[2];
            link.Write([0x42, 0x52, 0x00, 0x94, 0x42, 0x45, 0x00, 0x87]);
            Assert.Equal(2, link.ReadExact(answers, TimeSpan.FromSeconds(5)));
            Assert.Equal("OO"u8, answers);
        }

        Assert.Null(driver.SelectBank(2).Problem);
        Assert.Null(driver.Write(0, rom).Problem);
        Assert.Null(driver.RunBank(2).Problem);
        Restart();
        byte[] change = [(byte)~rom[0x7051]];
        Assert.Null(driver.Write(0x7051, change).Problem);
        Assert.Equal((0, 2), (driver.RunningBank, driver.SelectedBank));
        Restart();
        Assert.True(driver.Verify(0x7051, change).Same);

        Assert.Null(driver.SelectBank(0).Problem);
        Assert.True(driver.Verify(0, rom).Same);
    }

    /// <summary>The question about the bank reaches the emulator damaged while it is opened, and is refused: the emulator is still known to have banks.</summary>
    [VirtualEcuFact(Stock)]
    public void ADamagedQuestionOnOpeningDoesNotHideTheBanks() {
        using var ecu = new VirtualEcu(Workspace.P28Stock, oneWire: true, seconds: 60, ostrich: true);
        using var link = new Meddled(TcpLink.Connect("127.0.0.1", ecu.OstrichPort, TimeSpan.FromSeconds(5))) {
            Command = [0x42, 0x45, 0x52, 0xD9],
            Instead = [0x42, 0x45, 0x52, 0xD8],
        };
        using var driver = Opened(OstrichDriver.Open(link));
        Assert.Null(link.Command);
        Assert.Equal((0, 0), (driver.RunningBank, driver.SelectedBank));
        Assert.Null(driver.RunBank(2).Problem);
        Assert.Equal((2, 2), (driver.RunningBank, driver.SelectedBank));
    }

    /// <summary>A read whose sum is damaged on the way is refused with one byte, and that is not waited for as for a block.</summary>
    [VirtualEcuFact(Stock)]
    public void ARefusedReadTakesNoLongTime() {
        using var ecu = new VirtualEcu(Workspace.P28Stock, oneWire: true, seconds: 60, ostrich: true);
        using var link = new Meddled(TcpLink.Connect("127.0.0.1", ecu.OstrichPort, TimeSpan.FromSeconds(5)));
        using var driver = Opened(OstrichDriver.Open(link));
        link.Command = [0x5A, 0x52, 0x10, 0x00, 0x80, 0x3C];
        link.Instead = [0x5A, 0x52, 0x10, 0x00, 0x80, 0x3D];
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(EmulatorOutcome.Refused, driver.Read(0, new byte[4096]).Outcome);
        output.WriteLine($"refused after {clock.Elapsed.TotalMilliseconds:F0} ms");
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1.5), $"it took {clock.Elapsed.TotalSeconds:F1} s");
        Assert.Null(driver.Read(0, new byte[4096]).Problem);
    }

    /// <summary>
    /// The fuel cell read at a warm idle, raised while the engine runs, makes the injectors open
    /// for longer. The injector time is logged from the same ECU, so the ROM is the one the
    /// P28-230 project builds with the stream routine; its tables are where the factory's are.
    /// </summary>
    [StreamRomFact]
    public async Task AFuelCellRaisedLiveLengthensTheInjectorTime() {
        var copy = Path.Combine(Path.GetTempPath(), "hre_project_tests", $"p28_ostrich_{Environment.ProcessId}");
        if (Directory.Exists(copy)) Directory.Delete(copy, recursive: true);
        BuildTests.CopyDirectory(Workspace.P28Base, copy);
        var project = Project.Open(copy);
        project.SetChoice(ProjectManifest.DatalogProtocolKey, "hre-stream");
        var built = await ProjectBuilder.BuildAsync(project, Tools.Assembler!);
        Assert.True(built.Succeeded, string.Join("\n", built.Diagnostics.Concat<object>(built.Problems)));
        var plan = HreLogging.Plan(built.Image!.Bytes)!;

        const int cell = 0x7051;
        using var ecu = new VirtualEcu(project.OutputPath, oneWire: false, seconds: 90, control: true, ostrich: true);
        using var line = TcpLink.Connect("127.0.0.1", ecu.LinePort, TimeSpan.FromSeconds(5));
        using var control = new TcpClient("127.0.0.1", ecu.ControlPort);
        using var answers = new StreamReader(control.GetStream());
        using var ostrich = Opened(OstrichDriver.Open(TcpLink.Connect("127.0.0.1", ecu.OstrichPort, TimeSpan.FromSeconds(5))));
        var log = new HreStreamDriver(line, plan);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!log.Connect()) Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "the ECU did not answer in 20 s");
        control.GetStream().Write("rpm=800 map=35 tps=0\n"u8);
        Assert.Equal("ok", await answers.ReadLineAsync());
        await Task.Delay(4000);

        double Injector() {
            var frame = new byte[plan.Layout.Length];
            var sum = 0.0;
            for (var n = 0; n < 50; n++) {
                Assert.Equal(ReadOutcome.Good, log.Read(frame));
                sum += plan.Layout.Value(frame, "injector");
            }
            return sum / 50;
        }

        var before = Injector();
        var row = new byte[8];
        Assert.Null(ostrich.Read(cell, row).Problem);
        Assert.Equal(built.Image.Bytes.Slice(cell, row.Length).ToArray(), row);
        // The cell up by 20h, and one at the other end of the row, which idle does not read, down
        // by as much. The ROM adds itself up all the time and restarts on a wrong sum: the two
        // bytes change in one command, close together, so that the sum stays right throughout.
        row[0] += 0x20;
        row[7] -= 0x20;
        Assert.Null(ostrich.Write(cell, row).Problem);
        await Task.Delay(500);
        var after = Injector();
        output.WriteLine($"injector {before:F0} before, {after:F0} after");
        Assert.InRange(after / before, 1.08, 1.6);
    }

    private static OstrichDriver Opened(OstrichOpening opening) {
        Assert.Null(opening.Problem);
        return opening.Driver!;
    }
}
