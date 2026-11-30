using System.Net.Sockets;
using HRE.Comms;

namespace HRE.Tests;

/// <summary>The eCtune-compatible driver against scripts: good exchanges, and each way a reply goes wrong.</summary>
public class EctuneDriverTests {
    private static readonly byte[] Handshake = [0x10];
    private static readonly byte[] Answer = [0xCD];
    private static readonly byte[] AskFull = [0x20];
    private static readonly byte[] AskShort = [0x30];

    /// <summary>A full frame as the eCt-273 base ROM sent it at a warm idle of 800 rpm, with its sum.</summary>
    private static readonly byte[] IdleReply = Hex(
        "23 7D 17 D2 2E 19 27 09 01 00 00 01 00 00 80 00 00 C4 02 3B 5A 80 2D 60 80 93 80 30 80 00 80 10 81 80 80 80 80 80 "
        + "00 00 00 00 00 00 93 80 B7 00 55 2B 82 8A");

    /// <summary>The short frame of the same moment, with its sum.</summary>
    private static readonly byte[] ShortReply = Hex("23 7D 17 2E 19 00 27 09 00 00 01 00 00 00 00 01 BE 02 3B 80 00 93 80 BE");

    private static byte[] Hex(string bytes) => Convert.FromHexString(bytes.Replace(" ", "", StringComparison.Ordinal));

    private static byte[] Damaged(byte[] reply, int at) {
        var copy = (byte[])reply.Clone();
        copy[at] ^= 0x04;
        return copy;
    }

    [Fact]
    public void TheLayoutsAreOfTheLengthsTheRomSends() {
        Assert.Equal(51, EctuneDriver.FullFrame.Length);
        Assert.Equal(23, EctuneDriver.ShortFrame.Length);
        foreach (var layout in new[] { EctuneDriver.FullFrame, EctuneDriver.ShortFrame }) {
            Assert.Equal(layout.Channels.Count, layout.Channels.Select(c => c.Id).Distinct().Count());
            var next = 0;
            foreach (var channel in layout.Channels) {
                Assert.Equal(next, channel.Offset);
                next += channel.Size;
            }
        }
        // Every named value of the short frame is in the full one under the same name.
        Assert.All(EctuneDriver.ShortFrame.Channels.Where(c => !c.Id.StartsWith("ram_", StringComparison.Ordinal)), c => Assert.True(EctuneDriver.FullFrame.Has(c.Id)));
    }

    [Fact]
    public void TheHandshakeFindsTheEcu() {
        using var link = new ScriptedLink().Expect(Handshake, Answer);
        Assert.True(new EctuneDriver(link, EctuneDriver.FullFrame).Connect());
        Assert.True(link.Finished);
    }

    [Fact]
    public void AFrameIsAskedForWithOneByteAndReadWithItsSum() {
        using var link = new ScriptedLink().Expect(Handshake, Answer).Expect(AskFull, IdleReply).Expect(AskFull, IdleReply);
        var driver = new EctuneDriver(link, EctuneDriver.FullFrame);
        var frame = new byte[EctuneDriver.FullFrame.Length];
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.Equal(IdleReply[..^1], frame);

        Assert.Equal(0x0927, EctuneDriver.FullFrame.Value(frame, "rpm_period"));
        Assert.Equal(800, DatalogLayout.Rpm(0x0927), 0.5);
        Assert.Equal(0x2E, EctuneDriver.FullFrame.Value(frame, "map"));
        Assert.Equal(0x19, EctuneDriver.FullFrame.Value(frame, "tps"));
        Assert.Equal(0x02C4, EctuneDriver.FullFrame.Value(frame, "injector"));
        Assert.Equal(0x93, EctuneDriver.FullFrame.Value(frame, "battery"));
        Assert.Equal(0x822B, EctuneDriver.FullFrame.Value(frame, "ram_382"));

        // In step, the next frame costs one byte: no handshake between frames.
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.Equal([0x10, 0x20, 0x20], link.Written);
        Assert.True(link.Finished);
    }

    [Fact]
    public void TheShortFrameHasItsOwnRequest() {
        using var link = new ScriptedLink().Expect(Handshake, Answer).Expect(AskShort, ShortReply);
        var frame = new byte[EctuneDriver.ShortFrame.Length];
        Assert.Equal(ReadOutcome.Good, new EctuneDriver(link, EctuneDriver.ShortFrame).Read(frame));
        Assert.Equal(0x0927, EctuneDriver.ShortFrame.Value(frame, "rpm_period"));
        Assert.Equal(0x2E, EctuneDriver.ShortFrame.Value(frame, "map"));
        Assert.Equal(0x02BE, EctuneDriver.ShortFrame.Value(frame, "injector"));
        Assert.True(link.Finished);
    }

    [Fact]
    public void AFrameWithAWrongSumIsRefusedAndTheEcuFoundAgainBeforeTheNext() {
        using var link = new ScriptedLink()
            .Expect(Handshake, Answer).Expect(AskFull, Damaged(IdleReply, 20))
            .Expect(Handshake, Answer).Expect(AskFull, IdleReply);
        var driver = new EctuneDriver(link, EctuneDriver.FullFrame);
        var frame = new byte[EctuneDriver.FullFrame.Length];
        var discards = link.Discards;
        Assert.Equal(ReadOutcome.BadCheck, driver.Read(frame));
        // Nothing of the bad frame is handed on, and the line was emptied.
        Assert.All(frame, b => Assert.Equal(0, b));
        Assert.True(link.Discards > discards);

        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.Equal(IdleReply[..^1], frame);
        Assert.Equal([0x10, 0x20, 0x10, 0x20], link.Written);
        Assert.True(link.Finished);
    }

    [Fact]
    public void ADamagedSumByteIsABadFrameToo() {
        using var link = new ScriptedLink().Expect(Handshake, Answer).Expect(AskFull, Damaged(IdleReply, IdleReply.Length - 1));
        Assert.Equal(ReadOutcome.BadCheck, new EctuneDriver(link, EctuneDriver.FullFrame).Read(new byte[EctuneDriver.FullFrame.Length]));
    }

    [Fact]
    public void AReplyCutShortIsSaidAndTheNextFrameIsGood() {
        using var link = new ScriptedLink()
            .Expect(Handshake, Answer).Expect(AskFull, IdleReply.AsSpan(0, 30))
            .Expect(Handshake, Answer).Expect(AskFull, IdleReply);
        var driver = new EctuneDriver(link, EctuneDriver.FullFrame);
        var frame = new byte[EctuneDriver.FullFrame.Length];
        Assert.Equal(ReadOutcome.CutShort, driver.Read(frame));
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.True(link.Finished);
    }

    [Fact]
    public void AnEcuThatIsSilentIsAskedSevenTimesAndNoMore() {
        var link = new ScriptedLink();
        for (var n = 0; n < 7; n++) link.Expect(Handshake, []);
        using (link) {
            var driver = new EctuneDriver(link, EctuneDriver.FullFrame);
            Assert.False(driver.Connect());
            Assert.True(link.Finished);
            Assert.Equal(Enumerable.Repeat((byte)0x10, 7), link.Written);
        }

        // A read that cannot find the ECU does not ask for a frame.
        var silent = new ScriptedLink();
        for (var n = 0; n < 7; n++) silent.Expect(Handshake, []);
        using (silent) {
            Assert.Equal(ReadOutcome.NoReply, new EctuneDriver(silent, EctuneDriver.FullFrame).Read(new byte[EctuneDriver.FullFrame.Length]));
            Assert.DoesNotContain((byte)0x20, silent.Written);
        }
    }

    [Fact]
    public void ARequestThatIsNotAnsweredIsNoReply() {
        using var link = new ScriptedLink().Expect(Handshake, Answer).Expect(AskFull, []).Expect(Handshake, Answer).Expect(AskFull, IdleReply);
        var driver = new EctuneDriver(link, EctuneDriver.FullFrame);
        var frame = new byte[EctuneDriver.FullFrame.Length];
        Assert.Equal(ReadOutcome.NoReply, driver.Read(frame));
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.True(link.Finished);
    }

    /// <summary>
    /// The ECU took a damaged byte for a command with two more bytes to come. It swallows two
    /// handshakes, answers the command they completed with one byte, and only then the handshake.
    /// </summary>
    [Fact]
    public void AnEcuInTheMiddleOfACommandIsBroughtBackInStep() {
        using var link = new ScriptedLink()
            .Expect(Handshake, []).Expect(Handshake, [0xC8]).Expect(Handshake, Answer).Expect(AskFull, IdleReply);
        var driver = new EctuneDriver(link, EctuneDriver.FullFrame);
        Assert.Equal(ReadOutcome.Good, driver.Read(new byte[EctuneDriver.FullFrame.Length]));
        Assert.Equal([0x10, 0x10, 0x10, 0x20], link.Written);
        Assert.True(link.Finished);
    }

    /// <summary>
    /// The longest case: a command waiting for five bytes, which then sends a whole frame. The
    /// frame nobody asked for is let pass, and the handshake after it is the one that counts.
    /// </summary>
    [Fact]
    public void AFrameSetOffByTheHandshakesIsNotTakenForAnAnswer() {
        using var link = new ScriptedLink()
            .Expect(Handshake, []).Expect(Handshake, []).Expect(Handshake, []).Expect(Handshake, [])
            .Expect(Handshake, IdleReply).Expect(Handshake, Answer);
        Assert.True(new EctuneDriver(link, EctuneDriver.FullFrame).Connect());
        Assert.True(link.Finished);
    }

    [Fact]
    public void WhatWasOnTheLineBeforeIsThrownAway() {
        // The tail of something else, then the handshake byte itself as its last byte.
        using var link = new ScriptedLink().Arrive([0x55, 0xAA, 0xCD]).Expect(Handshake, Answer);
        Assert.True(new EctuneDriver(link, EctuneDriver.FullFrame).Connect());
        Assert.True(link.Finished);

        // The right byte with another behind it is not the handshake's answer.
        using var chatty = new ScriptedLink().Expect(Handshake, [0xCD, 0x00]).Expect(Handshake, Answer);
        Assert.True(new EctuneDriver(chatty, EctuneDriver.FullFrame).Connect());
        Assert.Equal([0x10, 0x10], chatty.Written);
    }

    [Fact]
    public void ClearingTheCodesIsAnsweredWithTheRequestByte() {
        using var link = new ScriptedLink().Expect(Handshake, Answer).Expect([0x50], [0x50]).Expect([0x50], [0xEE]).Expect(Handshake, Answer).Expect([0x50], [0x50]);
        var driver = new EctuneDriver(link, EctuneDriver.FullFrame);
        Assert.True(driver.ClearCodes());
        // Another answer is a failure, and the ECU is found again before the next request.
        Assert.False(driver.ClearCodes());
        Assert.True(driver.ClearCodes());
        Assert.True(link.Finished);
    }

    [Fact]
    public void OnlyThisProtocolsLayoutsAreAskedFor() {
        using var link = new ScriptedLink();
        var driver = new EctuneDriver(link, EctuneDriver.FullFrame);
        var other = new DatalogLayout([("map", 1)]);
        Assert.Throws<ArgumentException>(() => new EctuneDriver(link, other));
        Assert.Throws<ArgumentException>(() => driver.Read(new byte[10]));
        Assert.Same(EctuneDriver.FullFrame, driver.Layout);
        Assert.Empty(link.Written);
    }

    [Fact]
    public void ALayoutReadsBytesAndWordsLowByteFirst() {
        var layout = new DatalogLayout([("a", 1), ("w", 2), ("b", 1)]);
        Assert.Equal(4, layout.Length);
        Assert.Equal(new DatalogChannel("w", 1, 2), layout.Channels[1]);
        byte[] frame = [0x01, 0x34, 0x12, 0xFF];
        Assert.Equal(0x01, layout.Value(frame, "a"));
        Assert.Equal(0x1234, layout.Value(frame, "w"));
        Assert.Equal(0xFF, layout.Value(frame, "b"));
        Assert.Throws<ArgumentException>(() => layout.Value(frame, "c"));
        Assert.Throws<ArgumentException>(() => layout.Value(frame.AsSpan(0, 3), "a"));
        Assert.Throws<ArgumentException>(() => new DatalogLayout([("x", 3)]));
    }
}

/// <summary>The driver against the virtual ECU running the base ROM eCtune starts every tune from.</summary>
[Trait("Category", "Tools")]
public class EctuneVirtualEcuTests {
    private const string BaseRom = "hondaecu/test-roms/editors/ectune/eCt-273-v0.0.65.bin";

    [VirtualEcuFact(BaseRom)]
    public void TheRomIsLoggedFollowsTheEngineAndIsFoundAgainWhenOutOfStep() {
        using var ecu = new VirtualEcu(Path.Combine(Workspace.Root, BaseRom), oneWire: false, seconds: 60, control: true);
        using var link = TcpLink.Connect("127.0.0.1", ecu.LinePort, TimeSpan.FromSeconds(5));
        using var control = new TcpClient("127.0.0.1", ecu.ControlPort);
        using var answers = new StreamReader(control.GetStream());
        var driver = new EctuneDriver(link, EctuneDriver.FullFrame);

        void Engine(string settings) {
            control.GetStream().Write(System.Text.Encoding.ASCII.GetBytes(settings + "\n"));
            Assert.Equal("ok", answers.ReadLine());
            Thread.Sleep(1500);
        }

        // The ECU takes a moment from power-on before it hears the line.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!driver.Connect()) Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "the ECU did not answer the handshake in 20 s");

        var full = EctuneDriver.FullFrame;
        var frame = new byte[full.Length];
        Engine("rpm=3000 map=60 tps=20");
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.InRange(DatalogLayout.Rpm(full.Value(frame, "rpm_period")), 2970, 3030);
        var mapAt60 = full.Value(frame, "map");
        var throttleAt20 = full.Value(frame, "tps");

        Engine("rpm=1500 map=40 tps=5 speed=50");
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.InRange(DatalogLayout.Rpm(full.Value(frame, "rpm_period")), 1485, 1515);
        Assert.True(full.Value(frame, "map") < mapAt60);
        Assert.True(full.Value(frame, "tps") < throttleAt20);
        Assert.InRange(full.Value(frame, "speed"), 49, 51);

        // The short frame is of the same engine.
        var brief = new byte[EctuneDriver.ShortFrame.Length];
        Assert.Equal(ReadOutcome.Good, new EctuneDriver(link, EctuneDriver.ShortFrame).Read(brief));
        Assert.Equal(full.Value(frame, "map"), EctuneDriver.ShortFrame.Value(brief, "map"));
        Assert.InRange(DatalogLayout.Rpm(EctuneDriver.ShortFrame.Value(brief, "rpm_period")), 1485, 1515);
        Assert.InRange(EctuneDriver.ShortFrame.Value(brief, "speed"), 49, 51);

        Assert.True(driver.ClearCodes());

        // A stray byte that the ECU takes for a command with two more bytes to come: the request
        // after it is swallowed, and the read after that finds the ECU again.
        link.Write([0x62]);
        Assert.Equal(ReadOutcome.NoReply, driver.Read(frame));
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));

        // Frame after frame with nothing between them.
        clock.Restart();
        for (var n = 0; n < 200; n++) Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"200 frames took {clock.Elapsed.TotalSeconds:F1} s");

        // Asked with no ROM at hand, the ECU is known for what it is, in step and out of it,
        // and is left in step: the frame after it is good.
        Assert.Equal(DatalogProtocols.Ectune, DatalogProtocols.Detect(link));
        link.Write([0x62]);
        Assert.Equal(DatalogProtocols.Ectune, DatalogProtocols.Detect(link));
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        // A ROM that says nothing of its protocol is logged all the same.
        var opening = DatalogProtocols.Open(link, File.ReadAllBytes(Path.Combine(Workspace.Root, BaseRom)), declared: null);
        Assert.Equal((DatalogProtocols.Ectune, ProtocolSource.Detected, null), (opening.Protocol, opening.Source, opening.Problem));
        Assert.Equal(ReadOutcome.Good, opening.Driver!.Read(frame));
        Assert.InRange(DatalogLayout.Rpm(full.Value(frame, "rpm_period")), 1485, 1515);
    }
}
