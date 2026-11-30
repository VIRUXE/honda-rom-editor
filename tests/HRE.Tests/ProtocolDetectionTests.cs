using HRE.Comms;

namespace HRE.Tests;

/// <summary>
/// Which protocol an ECU speaks, asked of scripts that answer as each ROM did on the virtual ECU;
/// and how the protocol to log with is settled between the user, the ROM and the ECU.
/// </summary>
public class ProtocolDetectionTests {
    private static readonly byte[] AskId = [0xE0];
    private static readonly byte[] Unknown = [0x40];
    private static readonly byte[] EctuneHandshake = [0x10];
    private static readonly byte[] CromeHandshake = [0xAB];

    /// <summary>An image with no logging routine in it.</summary>
    private static byte[] Blank {
        get {
            var rom = new byte[0x8000];
            Array.Fill(rom, (byte)0xFF);
            return rom;
        }
    }

    private static byte[] StreamRom => HreStreamTests.Image(HreStreamTests.About);

    /// <summary>An ECU that answers nothing to anything detection sends.</summary>
    private static ScriptedLink Silent(ScriptedLink link) {
        link.Expect(AskId, []);
        for (var n = 0; n < 7; n++) link.Expect(Unknown, []);
        return link;
    }

    [Fact]
    public void TheNamesAreThoseOfPacksAndProjects() {
        Assert.Equal(["hre-stream", "ectune", "crome-qd2", "crome-qd3"], DatalogProtocols.WithDriver);
        Assert.Equal("stock", DatalogProtocols.Stock);
        Assert.DoesNotContain(DatalogProtocols.Stock, DatalogProtocols.WithDriver);
        Assert.Equal(DatalogProtocols.BaudRate, EctuneDriver.BaudRate);
        Assert.Equal(DatalogProtocols.BaudRate, CromeQd2Driver.BaudRate);
        Assert.Equal(DatalogProtocols.BaudRate, CromeQd3Driver.BaudRate);
        Assert.Equal(DatalogProtocols.BaudRate, HreStreamDriver.BaudRate);
    }

    [Fact]
    public void AnIdFrameIsTheHreStream() {
        using var link = new ScriptedLink().Expect(AskId, HreStreamTests.Id);
        Assert.Equal(DatalogProtocols.HreStream, DatalogProtocols.Detect(link));
        Assert.True(link.Finished);
    }

    [Fact]
    public void AnIdFrameBehindTheLastFrameOfAStreamIsTheHreStream() {
        using var link = new ScriptedLink().Expect(AskId, [.. HreStreamTests.First.AsSpan(7), .. HreStreamTests.First, .. HreStreamTests.Id]);
        Assert.Equal(DatalogProtocols.HreStream, DatalogProtocols.Detect(link));
        Assert.True(link.Finished);
    }

    [Fact]
    public void ADamagedIdFrameIsNotTakenForOne() {
        var damaged = (byte[])HreStreamTests.Id.Clone();
        damaged[9] ^= 0x04;
        using var link = new ScriptedLink().Expect(AskId, damaged);
        for (var n = 0; n < 7; n++) link.Expect(Unknown, []);
        Assert.Null(DatalogProtocols.Detect(link));
        Assert.True(link.Finished);
    }

    [Theory]
    [InlineData(0x80, 0xEE, 0x10, 0xCD, "ectune")]
    [InlineData(0x55, 0x55, 0xAB, 0xCD, "crome-qd2")]
    [InlineData(0x3F, 0x3F, 0xAB, 0xBC, "crome-qd3")]
    public void TheAnswerToAByteItDoesNotKnowTellsTheRoutine(byte toId, byte toUnknown, byte handshake, byte reply, string protocol) {
        using var link = new ScriptedLink().Expect(AskId, [toId]).Expect(Unknown, [toUnknown]).Expect([handshake], [reply]);
        Assert.Equal(protocol, DatalogProtocols.Detect(link));
        Assert.True(link.Finished);
    }

    /// <summary>As the eCtune ROM answered after 62h, a command with two bytes to come: the ID request and one 40h were swallowed.</summary>
    [Fact]
    public void AnEctuneRomThatWaitsForACommandsBytesIsFound() {
        using var link = new ScriptedLink().Expect(AskId, []).Expect(Unknown, [0x00]).Expect(Unknown, [0xEE]).Expect(EctuneHandshake, [0xCD]);
        Assert.Equal(DatalogProtocols.Ectune, DatalogProtocols.Detect(link));
        Assert.True(link.Finished);
    }

    /// <summary>The longest wait of the eCtune routine, five bytes, the last of which sets off a whole frame.</summary>
    [Fact]
    public void AnEctuneRomThatSwallowsFiveBytesIsFound() {
        var link = new ScriptedLink().Expect(AskId, []);
        for (var n = 0; n < 3; n++) link.Expect(Unknown, []);
        link.Expect(Unknown, new byte[52]).Expect(Unknown, [0xEE]).Expect(EctuneHandshake, [0xCD]);
        Assert.Equal(DatalogProtocols.Ectune, DatalogProtocols.Detect(link));
        Assert.True(link.Finished);
    }

    /// <summary>As the single-byte ROM answered after 05h, a command with three bytes to come.</summary>
    [Fact]
    public void ASingleByteRomThatWaitsForACommandsBytesIsFound() {
        using var link = new ScriptedLink().Expect(AskId, []).Expect(Unknown, []).Expect(Unknown, [0x55]).Expect(CromeHandshake, [0xCD]);
        Assert.Equal(DatalogProtocols.CromeQd2, DatalogProtocols.Detect(link));
        Assert.True(link.Finished);
    }

    [Fact]
    public void AnEcuThatSaysNothingIsNone() {
        using var link = Silent(new ScriptedLink());
        Assert.Null(DatalogProtocols.Detect(link));
        Assert.True(link.Finished);
        Assert.Equal(8, link.Written.Count);
    }

    /// <summary>One wire, as the factory ROMs are connected: every byte written comes back.</summary>
    [Fact]
    public void ALineThatEchoesIsNone() {
        var link = new ScriptedLink().Expect(AskId, AskId);
        for (var n = 0; n < 7; n++) link.Expect(Unknown, Unknown);
        Assert.Null(DatalogProtocols.Detect(link));
        Assert.True(link.Finished);
    }

    /// <summary>A byte that happens to be 55h, from something that does not answer the handshake after it.</summary>
    [Fact]
    public void AnAnswerWithoutItsHandshakeIsNone() {
        using var link = new ScriptedLink().Expect(AskId, [0x55]).Expect(Unknown, [0x55]).Expect(CromeHandshake, []).Expect(CromeHandshake, [0x3F]);
        Assert.Null(DatalogProtocols.Detect(link));
        Assert.True(link.Finished);
    }

    [Fact]
    public void TheImageTellsTheRoutineItHolds() {
        Assert.Equal(DatalogProtocols.HreStream, DatalogProtocols.InRom(StreamRom));
        Assert.Null(DatalogProtocols.InRom(Blank));
        Assert.IsType<HreStreamDriver>(DatalogProtocols.Driver("hre-stream", new ScriptedLink(), StreamRom));
        Assert.IsType<EctuneDriver>(DatalogProtocols.Driver("ectune", new ScriptedLink(), Blank));
        // No list in the image, no driver; and none for the factory routine or a name not known.
        Assert.Null(DatalogProtocols.Driver("hre-stream", new ScriptedLink(), Blank));
        Assert.Null(DatalogProtocols.Driver("crome-qd2", new ScriptedLink(), Blank));
        Assert.Null(DatalogProtocols.Driver("crome-qd3", new ScriptedLink(), Blank));
        Assert.Null(DatalogProtocols.Driver("stock", new ScriptedLink(), Blank));
        Assert.Null(DatalogProtocols.Driver("obd2", new ScriptedLink(), Blank));
    }

    [Fact]
    public void TheUsersChoiceIsTriedAndNothingElse() {
        // The ROM says the HRE stream; the user says eCtune, and only eCtune's handshake is sent.
        using var link = new ScriptedLink().Expect(EctuneHandshake, [0xCD]);
        var opening = DatalogProtocols.Open(link, StreamRom, declared: "hre-stream", chosen: "ectune");
        Assert.Equal(("ectune", ProtocolSource.Chosen, null), (opening.Protocol, opening.Source, opening.Problem));
        Assert.IsType<EctuneDriver>(opening.Driver);
        Assert.True(link.Finished);
    }

    [Fact]
    public void AChoiceTheEcuDoesNotAnswerIsNotReplacedByAnother() {
        // The ECU is a framed CROME one: it is named in the message, and not logged against the choice.
        var link = new ScriptedLink();
        for (var n = 0; n < 7; n++) link.Expect(EctuneHandshake, [0x3F]);
        link.Expect(AskId, [0x3F]).Expect(Unknown, [0x3F]).Expect(CromeHandshake, [0xBC]);
        var opening = DatalogProtocols.Open(link, Blank, declared: null, chosen: "ectune");
        Assert.Equal(("ectune", ProtocolSource.Chosen), (opening.Protocol, opening.Source));
        Assert.Null(opening.Driver);
        Assert.Equal("The ECU does not answer \"ectune\"; it speaks \"crome-qd3\".", opening.Problem);
        Assert.True(link.Finished);
    }

    [Theory]
    [InlineData("stock", "There is no logging for the protocol \"stock\".")]
    [InlineData("obd2", "There is no logging for the protocol \"obd2\".")]
    [InlineData("crome-qd2", "The ROM that is open holds no list of values for \"crome-qd2\", so its frames could not be read.")]
    public void AChoiceThatCannotBeLoggedSaysWhy(string chosen, string problem) {
        using var link = new ScriptedLink();
        var opening = DatalogProtocols.Open(link, Blank, declared: "ectune", chosen);
        Assert.Null(opening.Driver);
        Assert.Equal(problem, opening.Problem);
        Assert.Empty(link.Written);
    }

    [Fact]
    public void WhatTheRomDeclaresIsTheDefault() {
        using var link = new ScriptedLink().Expect(EctuneHandshake, [0xCD]);
        var opening = DatalogProtocols.Open(link, Blank, declared: "ectune");
        Assert.Equal(("ectune", ProtocolSource.Declared, null), (opening.Protocol, opening.Source, opening.Problem));
        Assert.IsType<EctuneDriver>(opening.Driver);
        Assert.True(link.Finished);
    }

    [Fact]
    public void ARomThatDeclaresNothingIsLoggedByTheRoutineItHolds() {
        using var link = new ScriptedLink().Expect(AskId, HreStreamTests.Id);
        var opening = DatalogProtocols.Open(link, StreamRom, declared: null);
        Assert.Equal(("hre-stream", ProtocolSource.RomRoutine, null), (opening.Protocol, opening.Source, opening.Problem));
        Assert.IsType<HreStreamDriver>(opening.Driver);
        Assert.True(link.Finished);
    }

    /// <summary>A source project built with the factory routine, flashed with the stream routine all the same: the image at hand still has to hold the list.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("stock")]
    [InlineData("obd2")]
    public void ARomThatDoesNotSayIsLoggedByWhatTheEcuAnswers(string? declared) {
        using var link = new ScriptedLink().Expect(AskId, [0x80]).Expect(Unknown, [0xEE]).Expect(EctuneHandshake, [0xCD]).Expect(EctuneHandshake, [0xCD]);
        var opening = DatalogProtocols.Open(link, Blank, declared);
        Assert.Equal(("ectune", ProtocolSource.Detected, null), (opening.Protocol, opening.Source, opening.Problem));
        Assert.IsType<EctuneDriver>(opening.Driver);
        Assert.True(link.Finished);
    }

    [Fact]
    public void AnEcuThatSpeaksAnotherProtocolThanDeclaredIsLoggedWithItsOwn() {
        // Declared as the HRE stream, and the image holds its list; the ECU is an eCtune one.
        using var link = new ScriptedLink().Expect(AskId, [0x80])
            .Expect(AskId, [0x80]).Expect(Unknown, [0xEE]).Expect(EctuneHandshake, [0xCD]).Expect(EctuneHandshake, [0xCD]);
        var opening = DatalogProtocols.Open(link, StreamRom, declared: "hre-stream");
        Assert.Equal(("ectune", ProtocolSource.Detected, null), (opening.Protocol, opening.Source, opening.Problem));
        Assert.IsType<EctuneDriver>(opening.Driver);
        Assert.True(link.Finished);
    }

    [Fact]
    public void AnEcuWhoseProtocolNeedsAListTheRomLacksHasAnotherRom() {
        var link = new ScriptedLink();
        for (var n = 0; n < 7; n++) link.Expect(EctuneHandshake, [0x21]);
        link.Expect(AskId, [0x55]).Expect(Unknown, [0x55]).Expect(CromeHandshake, [0xCD]);
        var opening = DatalogProtocols.Open(link, Blank, declared: "ectune");
        Assert.Equal(("crome-qd2", ProtocolSource.Detected), (opening.Protocol, opening.Source));
        Assert.Null(opening.Driver);
        Assert.Equal(
            "The ECU speaks \"crome-qd2\", but the ROM that is open holds no list of values for that protocol. The ROM in the ECU is not the one that is open.",
            opening.Problem);
        Assert.True(link.Finished);
    }

    [Fact]
    public void AStreamRomWithAnotherListThanTheImageHasAnotherRom() {
        // The ID frame of a ROM that sends three two-byte values, where the image's list has two.
        var id = HreStreamTests.Frame(1, 0, 0, 1, 3, 12, 0xCA, 0x8E);
        using var link = new ScriptedLink().Expect(AskId, id).Expect(AskId, id).Expect(AskId, id);
        var opening = DatalogProtocols.Open(link, StreamRom, declared: "hre-stream");
        Assert.Equal(("hre-stream", ProtocolSource.Detected), (opening.Protocol, opening.Source));
        Assert.Null(opening.Driver);
        Assert.Equal(
            "The ECU speaks \"hre-stream\", but sends other values than the ROM that is open. The ROM in the ECU is not the one that is open.",
            opening.Problem);
        Assert.True(link.Finished);
    }

    [Fact]
    public void AnEcuThatSaysNothingIsToldSo() {
        var link = new ScriptedLink();
        for (var n = 0; n < 7; n++) link.Expect(EctuneHandshake, []);
        var declared = DatalogProtocols.Open(Silent(link), Blank, declared: "ectune");
        Assert.Equal(("ectune", ProtocolSource.Declared), (declared.Protocol, declared.Source));
        Assert.Null(declared.Driver);
        Assert.Equal("The ECU does not answer \"ectune\". Check that it is switched on and connected.", declared.Problem);
        Assert.True(link.Finished);

        var unsaid = DatalogProtocols.Open(Silent(new ScriptedLink()), Blank, declared: null);
        Assert.Null(unsaid.Protocol);
        Assert.Equal("The ECU answers no protocol this program speaks. Check that it is switched on and connected.", unsaid.Problem);

        var factory = DatalogProtocols.Open(Silent(new ScriptedLink()), Blank, declared: "stock");
        Assert.Null(factory.Protocol);
        Assert.Equal("This ROM keeps the factory serial routine, which cannot be logged, and the ECU answers no protocol this program speaks.", factory.Problem);
    }
}
