using System.Net.Sockets;
using HRE.Comms;

namespace HRE.Tests;

/// <summary>A ROM image with nothing in it but what the tests put there.</summary>
internal static class LoggingRoms {
    /// <summary>
    /// An image whose receive routine, at 01FDh, holds the instructions the single-byte routine
    /// is known by: the handshake's answer, the highest request, and the load of the list.
    /// </summary>
    public static byte[] SingleByte(int highest, params int[] list) {
        var rom = Blank();
        Word(rom, 0x0A, 0x01FD);
        // LB A,#CDh ... CMPB A,#highest / JGT / SUBB A,#10h / JGE / INCB r3 / SJ / L A,ACC / RC / SLL A / MOV DP,#0297h / ADD DP,A / LC A,[DP]
        byte[] code = [0x77, 0xCD, 0xC6, (byte)highest, 0xC8, 0x32, 0xA6, 0x10, 0xCD, 0x03, 0xAB, 0xCB, 0x17, 0xE5, 0x06, 0x95, 0x53, 0x62, 0x97, 0x02, 0x92, 0x81, 0x92, 0xA8];
        code.CopyTo(rom, 0x01FD);
        for (var n = 0; n < list.Length; n++) Word(rom, 0x0297 + 2 * n, list[n]);
        return rom;
    }

    /// <summary>
    /// An image whose receive routine answers the handshake BCh and whose transmit routine, at
    /// 023Ch, loads the list at 0290h and its length.
    /// </summary>
    public static byte[] Framed(params int[] list) {
        var rom = Blank();
        Word(rom, 0x0A, 0x01FD);
        Word(rom, 0x0C, 0x023C);
        new byte[] { 0xC6, 0xAB, 0xCE, 0x0C, 0x77, 0xBC }.CopyTo(rom, 0x01FD);
        // MOV er1,#0290h / LB A,#count
        new byte[] { 0x45, 0x98, 0x90, 0x02, 0x77, (byte)list.Length }.CopyTo(rom, 0x023C + 0x1A);
        for (var n = 0; n < list.Length; n++) Word(rom, 0x0290 + 2 * n, list[n]);
        return rom;
    }

    private static byte[] Blank() {
        var rom = new byte[0x8000];
        Array.Fill(rom, (byte)0xFF);
        return rom;
    }

    private static void Word(byte[] rom, int at, int value) {
        rom[at] = (byte)value;
        rom[at + 1] = (byte)(value >> 8);
    }
}

/// <summary>What a ROM logs, read from its serial routine.</summary>
public class CromeLoggingTests {
    [Fact]
    public void TheSingleByteListIsReadWithItsRequests() {
        // Coolant, intake air, an unknown, MAP, the two halves of the engine speed, two places left unused.
        var plan = CromeLogging.Qd2(LoggingRoms.SingleByte(0x17, 0x3C8, 0x3C0, 0x3C1, 0x0A3, 0x0AC, 0x0AD, 0xFFFF, 0xFFFF));
        Assert.NotNull(plan);
        Assert.Equal(["ect", "iat", "ram_3C1", "map", "rpm_period"], plan.Layout.Channels.Select(c => c.Id));
        Assert.Equal(6, plan.Layout.Length);
        Assert.Equal(new DatalogChannel("rpm_period", 4, 2), plan.Layout.Channels[4]);
        // One request per value: the high half of the engine speed is not asked for by its own.
        Assert.Equal([0x10, 0x11, 0x12, 0x13, 0x14], plan.Requests);
    }

    [Fact]
    public void AnotherPlaceOfTheSameInputTakesTheNameOnlyWhenTheFirstIsNotThere() {
        // 392h follows the throttle as 0B9h does; 3BEh the oxygen sensor as 0C2h does.
        var old = CromeLogging.Qd2(LoggingRoms.SingleByte(0x13, 0x0AC, 0x0AD, 0x392, 0x3BE))!;
        Assert.Equal(["rpm_period", "tps", "o2"], old.Layout.Channels.Select(c => c.Id));
        Assert.Equal([0x10, 0x12, 0x13], old.Requests);

        var both = CromeLogging.Qd2(LoggingRoms.SingleByte(0x14, 0x0AC, 0x0AD, 0x392, 0x0B9, 0x0C2))!;
        Assert.Equal(["rpm_period", "ram_392", "tps", "o2"], both.Layout.Channels.Select(c => c.Id));
    }

    [Fact]
    public void TheP72TypeHasItsOwnPlaces() {
        var plan = CromeLogging.Qd2(LoggingRoms.SingleByte(0x16, 0x0C4, 0x0C5, 0x0BB, 0x3A4, 0x3A6, 0x3A7, 0x0D9))!;
        Assert.Equal(["rpm_period", "map", "tps", "injector", "ect"], plan.Layout.Channels.Select(c => c.Id));
        Assert.Equal([0x10, 0x12, 0x13, 0x14, 0x16], plan.Requests);
        // A list of neither type is handed on by address alone.
        var unknown = CromeLogging.Qd2(LoggingRoms.SingleByte(0x11, 0x123, 0x124))!;
        Assert.Equal(["ram_123", "ram_124"], unknown.Layout.Channels.Select(c => c.Id));
    }

    [Fact]
    public void TheFramedListIsRead() {
        var layout = CromeLogging.Qd3(LoggingRoms.Framed(0x0AC, 0x0AD, 0x1D8, 0x1C6, 0x1C7, 0x0A3, 0x06F, 0x0B9));
        Assert.NotNull(layout);
        Assert.Equal(["rpm_period", "row_low_cam", "injector", "map", "ram_06F", "tps"], layout.Channels.Select(c => c.Id));
        Assert.Equal(8, layout.Length);
    }

    [Fact]
    public void ARomWithoutTheRoutineHasNoList() {
        var blank = new byte[0x8000];
        Assert.Null(CromeLogging.Qd2(blank));
        Assert.Null(CromeLogging.Qd3(blank));
        Assert.Null(CromeLogging.Qd2([]));
        // Each routine is only itself.
        Assert.Null(CromeLogging.Qd3(LoggingRoms.SingleByte(0x11, 0x0AC, 0x0AD)));
        Assert.Null(CromeLogging.Qd2(LoggingRoms.Framed(0x0AC, 0x0AD)));
        // A vector that points past the end of the image.
        var wild = LoggingRoms.SingleByte(0x11, 0x0AC, 0x0AD);
        wild[0x0A] = 0xF0;
        wild[0x0B] = 0x7F;
        Assert.Null(CromeLogging.Qd2(wild));
    }
}

/// <summary>The single-byte driver against scripts.</summary>
public class CromeQd2DriverTests {
    private static readonly byte[] Handshake = [0xAB];
    private static readonly byte[] Answer = [0xCD];

    /// <summary>Coolant, MAP, engine speed in two halves, throttle.</summary>
    private static CromeQd2Plan Plan() => CromeLogging.Qd2(LoggingRoms.SingleByte(0x14, 0x3C8, 0x0A3, 0x0AC, 0x0AD, 0x0B9))!;

    [Fact]
    public void EachValueIsAskedForAndTheHighByteWithItsOwnRequest() {
        using var link = new ScriptedLink().Expect(Handshake, Answer)
            .Expect([0x10], [0x21]).Expect([0x11], [0x3B]).Expect([0x12], [0xA9]).Expect([0x08], [0x03]).Expect([0x14], [0x2D]);
        var driver = new CromeQd2Driver(link, Plan());
        var frame = new byte[driver.Layout.Length];
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.Equal([0x21, 0x3B, 0xA9, 0x03, 0x2D], frame);
        Assert.Equal(0x03A9, driver.Layout.Value(frame, "rpm_period"));
        Assert.Equal(2001, DatalogLayout.Rpm(0x03A9), 0.5);
        Assert.Equal(0x2D, driver.Layout.Value(frame, "tps"));
        Assert.True(link.Finished);
    }

    [Fact]
    public void AMissingAnswerEndsTheFrameAndTheEcuIsFoundAgain() {
        using var link = new ScriptedLink().Expect(Handshake, Answer)
            .Expect([0x10], [0x21]).Expect([0x11], [])
            .Expect(Handshake, Answer)
            .Expect([0x10], [0x21]).Expect([0x11], [0x3B]).Expect([0x12], [0xA9]).Expect([0x08], [0x03]).Expect([0x14], [0x2D]);
        var driver = new CromeQd2Driver(link, Plan());
        var frame = new byte[driver.Layout.Length];
        Assert.Equal(ReadOutcome.CutShort, driver.Read(frame));
        // Nothing of the half frame is handed on.
        Assert.All(frame, b => Assert.Equal(0, b));
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.True(link.Finished);
    }

    [Fact]
    public void NoAnswerAtAllIsNoReply() {
        using var link = new ScriptedLink().Expect(Handshake, Answer).Expect([0x10], []);
        var driver = new CromeQd2Driver(link, Plan());
        Assert.Equal(ReadOutcome.NoReply, driver.Read(new byte[driver.Layout.Length]));

        var silent = new ScriptedLink();
        for (var n = 0; n < 5; n++) silent.Expect(Handshake, []);
        using (silent) {
            var deaf = new CromeQd2Driver(silent, Plan());
            Assert.False(deaf.Connect());
            Assert.True(silent.Finished);
        }
    }

    /// <summary>
    /// The ECU took a damaged byte for a command: it swallows two handshakes, answers the third
    /// with a byte of its own, and the fourth as a handshake.
    /// </summary>
    [Fact]
    public void AnEcuWaitingForACommandsBytesIsBroughtBackInStep() {
        using var link = new ScriptedLink().Expect(Handshake, []).Expect(Handshake, []).Expect(Handshake, [0x55]).Expect(Handshake, Answer);
        Assert.True(new CromeQd2Driver(link, Plan()).Connect());
        Assert.True(link.Finished);
    }

    [Fact]
    public void TheFrameIsOfThePlansLength() {
        using var link = new ScriptedLink();
        var driver = new CromeQd2Driver(link, Plan());
        Assert.Throws<ArgumentException>(() => driver.Read(new byte[3]));
        Assert.Empty(link.Written);
    }
}

/// <summary>The framed driver against scripts.</summary>
public class CromeQd3DriverTests {
    private static readonly byte[] Handshake = [0xAB];
    private static readonly byte[] Answer = [0xBC];
    private static readonly byte[] Ask = [0x46];

    /// <summary>Engine speed in two halves, the row, MAP.</summary>
    private static DatalogLayout Layout() => CromeLogging.Qd3(LoggingRoms.Framed(0x0AC, 0x0AD, 0x1D8, 0x0A3))!;

    /// <summary>The request back, four values, the four, and the sum of all six.</summary>
    private static readonly byte[] Reply = [0x46, 0x04, 0xA9, 0x03, 0x08, 0x3B, 0x39];

    [Fact]
    public void AFrameComesWithItsRequestItsLengthAndItsSum() {
        using var link = new ScriptedLink().Expect(Handshake, Answer).Expect(Ask, Reply).Expect(Ask, Reply);
        var driver = new CromeQd3Driver(link, Layout());
        var frame = new byte[4];
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.Equal([0xA9, 0x03, 0x08, 0x3B], frame);
        Assert.Equal(0x03A9, driver.Layout.Value(frame, "rpm_period"));
        Assert.Equal(0x3B, driver.Layout.Value(frame, "map"));
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.Equal([0xAB, 0x46, 0x46], link.Written);
        Assert.True(link.Finished);
    }

    [Theory]
    [InlineData(0, ReadOutcome.BadCheck)] // not the request back
    [InlineData(1, ReadOutcome.BadCheck)] // another number of values
    [InlineData(3, ReadOutcome.BadCheck)] // a damaged value
    [InlineData(6, ReadOutcome.BadCheck)] // a damaged sum
    public void ADamagedFrameIsRefused(int at, ReadOutcome expected) {
        var damaged = (byte[])Reply.Clone();
        damaged[at] ^= 0x10;
        using var link = new ScriptedLink().Expect(Handshake, Answer).Expect(Ask, damaged).Expect(Handshake, Answer).Expect(Ask, Reply);
        var driver = new CromeQd3Driver(link, Layout());
        var frame = new byte[4];
        Assert.Equal(expected, driver.Read(frame));
        Assert.All(frame, b => Assert.Equal(0, b));
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.True(link.Finished);
    }

    [Fact]
    public void AFrameCutShortAndNoFrameAtAllAreToldApart() {
        using var link = new ScriptedLink().Expect(Handshake, Answer).Expect(Ask, Reply.AsSpan(0, 5)).Expect(Handshake, Answer).Expect(Ask, []);
        var driver = new CromeQd3Driver(link, Layout());
        var frame = new byte[4];
        Assert.Equal(ReadOutcome.CutShort, driver.Read(frame));
        Assert.Equal(ReadOutcome.NoReply, driver.Read(frame));
        Assert.True(link.Finished);
    }

    [Fact]
    public void TheHandshakeIsNotTheSingleByteProtocols() {
        // A ROM that speaks the single-byte protocol answers CDh: not this protocol's ECU.
        using var link = new ScriptedLink().Expect(Handshake, [0xCD]).Expect(Handshake, [0xCD]);
        Assert.False(new CromeQd3Driver(link, Layout()).Connect());
        Assert.True(link.Finished);
    }
}

/// <summary>The lists of the corpus ROMs, and the drivers against the virtual ECU running them.</summary>
public class CromeCorpusTests {
    private const string Corpus = "hondaecu/test-roms/";
    private const string CommonList = Corpus + "hondabase/ecu-roms/P30USDMCivicD16Y8203.BIN";
    private const string GoldBase = Corpus + "editors/crome/CROME GOLD BASE v0.94.NEW";
    private const string P72Type = Corpus + "hondabase/ecu-roms/p2p_p75-rom.bin";
    private const string Framed = Corpus + "hondabase/ecu-roms/crome gold.bin";
    private const string Factory = "hondaecu/P28-230.bin";

    private static byte[] Rom(string relative) => File.ReadAllBytes(Path.Combine(Workspace.Root, relative));

    [Trait("Category", "Corpus")]
    [WorkspaceFact(CommonList, GoldBase, P72Type, Framed, Factory)]
    public void TheListsOfTheCorpusRomsAreRead() {
        var common = CromeLogging.Qd2(Rom(CommonList))!;
        Assert.Equal(
            ["ect", "iat", "o2", "ram_3C1", "map", "tps", "rpm_period", "ram_11F", "row_low_cam", "row_high_cam", "column",
             "ram_112", "ram_113", "ram_114", "ram_115", "speed", "ram_3D4", "ram_3D5", "ignition_table", "ram_243"],
            common.Layout.Channels.Select(c => c.Id));
        Assert.Equal(0x16, common.Requests[6]);

        var gold = CromeLogging.Qd2(Rom(GoldBase))!;
        Assert.Equal(
            ["rpm_period", "row_low_cam", "row_high_cam", "map", "tps", "column", "injector", "ignition", "ram_243", "iat", "speed", "ect",
             "ram_3C1", "battery", "o2", "ram_020", "ram_022", "ram_210", "ram_211", "ram_112", "ram_113", "ram_114", "ram_115"],
            gold.Layout.Channels.Select(c => c.Id));

        var p72 = CromeLogging.Qd2(Rom(P72Type))!;
        Assert.Equal(
            ["rpm_period", "row_low_cam", "row_high_cam", "map", "tps", "column", "injector", "ignition", "ram_244", "speed", "iat", "ect",
             "ram_0BC", "battery", "o2", "ram_020", "ram_022", "ram_210", "ram_211", "ram_11A", "ram_11B", "ram_11C", "ram_11D"],
            p72.Layout.Channels.Select(c => c.Id));

        var framed = CromeLogging.Qd3(Rom(Framed))!;
        Assert.Equal(38, framed.Length);
        Assert.Equal(["rpm_period", "row_low_cam", "row_high_cam", "column", "injector", "ignition"], framed.Channels.Take(6).Select(c => c.Id));
        foreach (var id in new[] { "o2", "map", "tps", "iat", "ect", "battery", "speed" }) Assert.True(framed.Has(id), id);

        // Each image speaks one of the two, and the factory ROM neither.
        Assert.Null(CromeLogging.Qd3(Rom(CommonList)));
        Assert.Null(CromeLogging.Qd2(Rom(Framed)));
        Assert.Null(CromeLogging.Qd2(Rom(Factory)));
        Assert.Null(CromeLogging.Qd3(Rom(Factory)));
    }

    [Trait("Category", "Tools")]
    [VirtualEcuFact(CommonList)]
    public void TheSingleByteRomIsLogged() => Logged(CommonList, (link, rom) => new CromeQd2Driver(link, CromeLogging.Qd2(rom)!), 0x05, DatalogProtocols.CromeQd2);

    [Trait("Category", "Tools")]
    [VirtualEcuFact(P72Type)]
    public void TheSingleByteRomOfTheP72TypeIsLogged() => Logged(P72Type, (link, rom) => new CromeQd2Driver(link, CromeLogging.Qd2(rom)!), 0x05, DatalogProtocols.CromeQd2);

    [Trait("Category", "Tools")]
    [VirtualEcuFact(Framed)]
    public void TheFramedRomIsLogged() => Logged(Framed, (link, rom) => new CromeQd3Driver(link, CromeLogging.Qd3(rom)!), 0x00, DatalogProtocols.CromeQd3);

    /// <summary>
    /// The ROM runs on the virtual ECU; the driver finds it, its values follow the engine, a
    /// stray byte on the line is recovered from, and frames come one after the other. Asked
    /// with no ROM at hand, the ECU is known for <paramref name="protocol"/>.
    /// </summary>
    private static void Logged(string relative, Func<IEcuLink, byte[], IDatalogDriver> make, byte stray, string protocol) {
        var path = Path.Combine(Workspace.Root, relative);
        VirtualEcu.OnLine(() => new VirtualEcu(path, oneWire: false, seconds: 60, control: true), (ecu, link) => Logged(ecu, link, path, make, stray, protocol));
    }

    private static void Logged(VirtualEcu ecu, TcpLink link, string path, Func<IEcuLink, byte[], IDatalogDriver> make, byte stray, string protocol) {
        using var control = new TcpClient("127.0.0.1", ecu.ControlPort);
        using var answers = new StreamReader(control.GetStream());
        var driver = make(link, File.ReadAllBytes(path));
        var layout = driver.Layout;

        void Engine(string settings) {
            control.GetStream().Write(System.Text.Encoding.ASCII.GetBytes(settings + "\n"));
            Assert.Equal("ok", answers.ReadLine());
            Thread.Sleep(1500);
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!driver.Connect()) Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "the ECU did not answer the handshake in 20 s");

        var frame = new byte[layout.Length];
        Engine("rpm=3000 map=60 tps=20");
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.InRange(DatalogLayout.Rpm(layout.Value(frame, "rpm_period")), 2970, 3030);
        var mapAt60 = layout.Value(frame, "map");
        var throttleAt20 = layout.Value(frame, "tps");

        Engine("rpm=1500 map=40 tps=5 speed=50");
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.InRange(DatalogLayout.Rpm(layout.Value(frame, "rpm_period")), 1485, 1515);
        Assert.True(layout.Value(frame, "map") < mapAt60);
        Assert.True(layout.Value(frame, "tps") < throttleAt20);
        Assert.InRange(layout.Value(frame, "speed"), 49, 51);

        // A stray byte: to the single-byte routine the start of a command, to the framed one nothing.
        link.Write([stray]);
        var after = driver.Read(frame);
        if (after != ReadOutcome.Good) Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.InRange(DatalogLayout.Rpm(layout.Value(frame, "rpm_period")), 1485, 1515);

        clock.Restart();
        for (var n = 0; n < 100; n++) Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), $"100 frames took {clock.Elapsed.TotalSeconds:F1} s");

        // The protocol is told by the ECU's answers, in step and out of it, and by the image.
        Assert.Equal(protocol, DatalogProtocols.Detect(link));
        link.Write([stray]);
        Assert.Equal(protocol, DatalogProtocols.Detect(link));
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        var opening = DatalogProtocols.Open(link, File.ReadAllBytes(path), declared: null);
        Assert.Equal((protocol, ProtocolSource.RomRoutine, null), (opening.Protocol, opening.Source, opening.Problem));
        Assert.Equal(ReadOutcome.Good, opening.Driver!.Read(frame));
        Assert.InRange(DatalogLayout.Rpm(layout.Value(frame, "rpm_period")), 1485, 1515);
    }
}
