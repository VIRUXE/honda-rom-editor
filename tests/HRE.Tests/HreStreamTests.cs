using System.Net.Sockets;
using HRE.Build;
using HRE.Comms;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>A test that builds the P28-230 project and runs it on the virtual ECU; skipped when either tool or the project is not there.</summary>
public sealed class StreamRomFactAttribute : FactAttribute {
    public StreamRomFactAttribute() {
        if (Tools.Assembler is null) {
            Skip = "the rasm66k assembler was not found (set HRE_RASM66K)";
        } else if (VirtualEcu.Executable is null) {
            Skip = "the virtual ECU, hondaecu-cli, was not found (set HRE_HONDAECU)";
        } else if (!File.Exists(Path.Combine(Workspace.P28Base, "project.toml"))) {
            Skip = $"the P28 base is not in the repository: {Workspace.P28Base}";
        }
    }
}

/// <summary>The HRE stream driver against scripts, and against the ROM the P28-230 project builds with the stream routine.</summary>
public class HreStreamTests {
    private static readonly byte[] AskId = [0xE0];
    private static readonly byte[] AskOnce = [0xD0];

    /// <summary>The list of the P28-230 project's routine as it lies in the image: the mark, the version, two and twelve values, their addresses.</summary>
    internal static readonly byte[] About = Hex(
        "48 52 45 53 01 02 0C AC 00 C6 01 A3 00 B9 00 C8 03 C0 03 C2 00 C3 00 B4 00 5C 03 44 02 D8 01 D9 01 D2 01");

    /// <summary>The ID frame as the ROM sent it on the virtual ECU.</summary>
    internal static readonly byte[] Id = Hex("A5 5A 01 05 01 B9 FE 01 02 0C CA 8E 28 A2");

    /// <summary>Two frames as the ROM sent them at a warm idle of 800 rpm, one after the other.</summary>
    internal static readonly byte[] First = Hex("A5 5A 02 10 02 F2 F5 27 09 E9 02 2E 19 21 7D 17 93 00 5B 5A 03 01 00 63 CC");

    private static readonly byte[] Second = Hex("A5 5A 02 10 03 9B DE 27 09 E4 02 2E 19 21 7D 17 93 00 5B 5A 03 01 00 F0 EC");

    private static byte[] Hex(string bytes) => Convert.FromHexString(bytes.Replace(" ", "", StringComparison.Ordinal));

    private static HreStreamPlan Plan => HreLogging.Plan(Image(About))!;

    /// <summary>An image of 32 KiB with <paramref name="about"/> somewhere in it.</summary>
    internal static byte[] Image(byte[] about) {
        var rom = new byte[0x8000];
        Array.Fill(rom, (byte)0xFF);
        about.CopyTo(rom, 0x0275);
        return rom;
    }

    /// <summary>A frame built here, by the rules of the protocol and not by the driver's code.</summary>
    internal static byte[] Frame(byte type, byte sequence, ushort tick, params byte[] payload) {
        byte[] body = [type, (byte)payload.Length, sequence, (byte)tick, (byte)(tick >> 8), .. payload];
        int first = 0, second = 0;
        foreach (var b in body) {
            first += b;
            if (first > 255) first -= 255;
            second += first;
            if (second > 255) second -= 255;
        }
        return [0xA5, 0x5A, .. body, (byte)(first == 255 ? 0 : first), (byte)(second == 255 ? 0 : second)];
    }

    private static byte[] Damaged(byte[] frame, int at) {
        var copy = (byte[])frame.Clone();
        copy[at] ^= 0x04;
        return copy;
    }

    [Fact]
    public void TheCheckIsFletchers() {
        Assert.Equal(0xC8F0, HreLogging.Fletcher16("abcde"u8));
        Assert.Equal(0x2057, HreLogging.Fletcher16("abcdef"u8));
        Assert.Equal(0x0627, HreLogging.Fletcher16("abcdefgh"u8));
        Assert.Equal(0, HreLogging.Fletcher16([]));
        // The frames the ROM sent carry the same check, low byte first.
        foreach (var frame in new[] { Id, First, Second }) {
            Assert.Equal(frame[^2] | frame[^1] << 8, HreLogging.Fletcher16(frame.AsSpan(2..^2)));
        }
        Assert.Equal(First, Frame(2, 2, 0xF5F2, First[7..^2]));
    }

    [Fact]
    public void TheListOfValuesIsReadFromTheImage() {
        var plan = Plan;
        Assert.Equal(2, plan.Words);
        Assert.Equal(12, plan.Bytes);
        Assert.Equal(16, plan.Layout.Length);
        Assert.Equal(
            ["rpm_period", "injector", "map", "tps", "ect", "iat", "o2", "battery", "speed", "ignition", "ignition_table", "row_low_cam", "row_high_cam", "column"],
            plan.Layout.Channels.Select(c => c.Id));
        Assert.Equal([2, 2, 1, 1], plan.Layout.Channels.Take(4).Select(c => c.Size));
        // The ROM reports the check of its list in the ID frame; it is the check of these bytes.
        Assert.Equal(0x8ECA, plan.ListCheck);
        Assert.Equal(Id[10] | Id[11] << 8, plan.ListCheck);
    }

    [Fact]
    public void AnImageWithoutTheRoutineHasNoList() {
        Assert.Null(HreLogging.Plan(new byte[0x8000]));
        Assert.Null(HreLogging.Plan([]));
        // Another version of the protocol, a list that runs off the end, and no values at all.
        Assert.Null(HreLogging.Plan(Image([.. About[..4], 0x02, .. About[5..]])));
        Assert.Null(HreLogging.Plan(About.AsSpan(..^1)));
        Assert.Null(HreLogging.Plan(Image([.. About[..5], 0x00, 0x00])));
        // The letters alone, earlier in the image, do not hide the list.
        var rom = Image(About);
        "HRES"u8.CopyTo(rom.AsSpan(0x0100));
        Assert.Equal(16, HreLogging.Plan(rom)!.Layout.Length);
    }

    [Fact]
    public void ValuesNobodyHasNamedCarryTheirAddress() {
        // A two-byte value at an address known as one byte, an unknown address, and the same address twice.
        var plan = HreLogging.Plan(Image(Hex("48 52 45 53 01 02 03 AC 00 A3 00 B9 00 12 04 B9 00")))!;
        Assert.Equal(["rpm_period", "ram_0A3", "tps", "ram_412", "ram_0B9"], plan.Layout.Channels.Select(c => c.Id));
        Assert.Equal(7, plan.Layout.Length);
    }

    [Fact]
    public void TheEcuIsFoundByItsId() {
        using var link = new ScriptedLink().Expect(AskId, Id);
        var driver = new HreStreamDriver(link, Plan);
        Assert.True(driver.Connect());
        Assert.False(driver.OtherRom);
        Assert.Equal(1, driver.Sequence);
        Assert.True(link.Finished);
    }

    [Fact]
    public void AnEcuThatRunsAnotherRomIsRefused() {
        // The same routine with another list: its check is not the one of the image at hand.
        using var link = new ScriptedLink().Expect(AskId, Frame(1, 1, 0, 1, 2, 12, 0xCB, 0x8E));
        var driver = new HreStreamDriver(link, Plan);
        Assert.False(driver.Connect());
        Assert.True(driver.OtherRom);

        // A later version of the protocol is refused the same way.
        using var later = new ScriptedLink().Expect(AskId, Frame(1, 1, 0, 2, 2, 12, 0xCA, 0x8E));
        var other = new HreStreamDriver(later, Plan);
        Assert.False(other.Connect());
        Assert.True(other.OtherRom);
    }

    [Fact]
    public void AnEcuThatSaysNothingIsNotFound() {
        using var link = new ScriptedLink().Expect(AskId, []);
        var driver = new HreStreamDriver(link, Plan);
        Assert.False(driver.Connect());
        Assert.False(driver.OtherRom);
    }

    [Fact]
    public void OneRequestIsAnsweredWithOneFrame() {
        using var link = new ScriptedLink().Expect(AskId, Id).Expect(AskOnce, First).Expect(AskOnce, Second);
        var driver = new HreStreamDriver(link, Plan);
        var layout = driver.Layout;
        var frame = new byte[layout.Length];
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.Equal(First[7..^2], frame);
        Assert.Equal(0x0927, layout.Value(frame, "rpm_period"));
        Assert.Equal(800, DatalogLayout.Rpm(layout.Value(frame, "rpm_period")), 0.5);
        Assert.Equal(0x02E9, layout.Value(frame, "injector"));
        Assert.Equal(0x2E, layout.Value(frame, "map"));
        Assert.Equal(0x19, layout.Value(frame, "tps"));
        Assert.Equal(0x93, layout.Value(frame, "battery"));
        Assert.Equal(2, driver.Sequence);
        Assert.Equal(0xF5F2, driver.Tick);

        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.Equal(0x02E4, layout.Value(frame, "injector"));
        Assert.Equal(3, driver.Sequence);
        Assert.Equal(0, driver.Missed);
        // The ECU's clock went round between the frames; the time is counted on from the ID frame.
        var ticks = (0xF5F2 - 0xFEB9 + 0x10000) + (0xDE9B - 0xF5F2 + 0x10000);
        Assert.Equal(ticks * HreStreamDriver.TickSeconds, driver.EcuTime.TotalSeconds, 6);
        Assert.Equal([0xE0, 0xD0, 0xD0], link.Written);
        Assert.True(link.Finished);
    }

    [Fact]
    public void AStreamIsReadWithoutAsking() {
        using var link = new ScriptedLink().Expect(AskId, Id).Expect([0xC3], [.. First, .. Second]);
        var driver = new HreStreamDriver(link, Plan);
        Assert.True(driver.Connect());
        Assert.False(driver.Streaming);
        driver.Stream(3);
        Assert.True(driver.Streaming);
        var frame = new byte[driver.Layout.Length];
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.Equal(2, driver.Sequence);
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.Equal(3, driver.Sequence);
        Assert.Equal(Second[7..^2], frame);
        Assert.Equal([0xE0, 0xC3], link.Written);

        // Nothing more comes: the next read finds the ECU again and has it stream as before.
        Assert.Equal(ReadOutcome.NoReply, driver.Read(frame));
        Assert.Throws<ArgumentOutOfRangeException>(() => driver.Stream(16));
        Assert.Throws<ArgumentOutOfRangeException>(() => driver.Stream(-1));
    }

    [Fact]
    public void AStreamAskedForBeforeTheEcuIsFoundStartsWithTheFirstRead() {
        using var link = new ScriptedLink().Expect(AskId, Id).Expect([0xC0], First).Expect([0xF0], []);
        var driver = new HreStreamDriver(link, Plan);
        driver.Stream(0);
        Assert.Empty(link.Written);
        Assert.Equal(ReadOutcome.Good, driver.Read(new byte[driver.Layout.Length]));
        driver.Stop();
        Assert.False(driver.Streaming);
        Assert.Equal([0xE0, 0xC0, 0xF0], link.Written);
        Assert.True(link.Finished);
    }

    [Fact]
    public void TheEcuIsFoundWhileItStreams() {
        // The ID ends the stream; the frame that was on its way comes first and is let pass.
        using var link = new ScriptedLink().Arrive(First.AsSpan(..9)).Expect(AskId, [.. Second, .. Id]);
        var driver = new HreStreamDriver(link, Plan);
        Assert.True(driver.Connect());
        Assert.Equal(1, driver.Sequence);
        Assert.True(link.Finished);
    }

    [Fact]
    public void ADamagedFrameOfAStreamCostsOnlyItself() {
        var third = Frame(2, 4, 0xC000, Second[7..^2]);
        foreach (var at in new[] { 0, 1, 2, 3, 4, 6, 12, 23, 24 }) {
            using var link = new ScriptedLink().Expect(AskId, Id).Expect([0xC3], [.. Damaged(First, at), .. Second, .. third]);
            var driver = new HreStreamDriver(link, Plan);
            driver.Stream(3);
            var frame = new byte[driver.Layout.Length];
            Assert.Equal(ReadOutcome.Good, driver.Read(frame));
            Assert.Equal(3, driver.Sequence);
            Assert.Equal(Second[7..^2], frame);
            // The sequence numbers say one frame was lost.
            Assert.Equal(1, driver.Missed);
            Assert.Equal(ReadOutcome.Good, driver.Read(frame));
            Assert.Equal(1, driver.Missed);
        }
    }

    [Fact]
    public void AByteLostFromAStreamCostsOnlyItsFrame() {
        foreach (var lost in new[] { 0, 1, 3, 10, 24 }) {
            byte[] shorter = [.. First[..lost], .. First[(lost + 1)..]];
            using var link = new ScriptedLink().Expect(AskId, Id).Expect([0xC3], [.. shorter, .. Second]);
            var driver = new HreStreamDriver(link, Plan);
            driver.Stream(3);
            var frame = new byte[driver.Layout.Length];
            Assert.Equal(ReadOutcome.Good, driver.Read(frame));
            Assert.Equal(Second[7..^2], frame);
            Assert.Equal(1, driver.Missed);
        }
    }

    [Fact]
    public void WhatIsNotAFrameIsLetPass() {
        // Noise, and two bytes that look like a start and are followed by what no frame has.
        using var link = new ScriptedLink().Expect(AskId, Id).Expect(AskOnce, [0x00, 0x37, 0xA5, 0xA5, 0x5A, 0x07, 0xFF, .. First]);
        var driver = new HreStreamDriver(link, Plan);
        var frame = new byte[driver.Layout.Length];
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.Equal(First[7..^2], frame);
    }

    [Fact]
    public void ABadAnswerToARequestIsToldApart() {
        using var link = new ScriptedLink()
            .Expect(AskId, Id)
            .Expect(AskOnce, Damaged(First, 12))
            .Expect(AskOnce, First.AsSpan(..10))
            .Expect(AskOnce, First)
            .Expect(AskOnce, [])
            .Expect(AskId, Id)
            .Expect(AskOnce, Second);
        var driver = new HreStreamDriver(link, Plan);
        var frame = new byte[driver.Layout.Length];
        Assert.Equal(ReadOutcome.BadCheck, driver.Read(frame));
        Assert.Equal(ReadOutcome.CutShort, driver.Read(frame));
        // Nothing of the two bad answers is left for the next.
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.Equal(First[7..^2], frame);
        // An ECU that does not answer is asked what it is before the next frame.
        Assert.Equal(ReadOutcome.NoReply, driver.Read(frame));
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.Equal(Second[7..^2], frame);
        Assert.True(link.Finished);
    }

    [Fact]
    public void AFrameOfAnotherLengthThanTheLayoutIsRefused() {
        using var link = new ScriptedLink().Expect(AskId, Id).Expect(AskOnce, Frame(2, 2, 0, 1, 2, 3));
        var driver = new HreStreamDriver(link, Plan);
        Assert.Equal(ReadOutcome.BadCheck, driver.Read(new byte[driver.Layout.Length]));
        Assert.Throws<ArgumentException>(() => driver.Read(new byte[3]));
    }

    /// <summary>
    /// The P28-230 project built with the stream routine runs on the virtual ECU: the driver
    /// finds it by its ID, the values follow the engine, the other protocols' requests are not
    /// answered, and a stream of 50 frames a second comes whole, in order and on the ECU's clock.
    /// </summary>
    [Trait("Category", "Tools")]
    [StreamRomFact]
    public async Task TheStreamRomIsLogged() {
        var copy = Path.Combine(Path.GetTempPath(), "hre_project_tests", $"p28_stream_{Environment.ProcessId}");
        if (Directory.Exists(copy)) Directory.Delete(copy, recursive: true);
        BuildTests.CopyDirectory(Workspace.P28Base, copy);
        var project = Project.Open(copy);
        project.SetChoice(ProjectManifest.DatalogProtocolKey, "hre-stream");
        var built = await ProjectBuilder.BuildAsync(project, Tools.Assembler!);
        Assert.True(built.Succeeded, string.Join("\n", built.Diagnostics.Concat<object>(built.Problems)));
        var plan = HreLogging.Plan(built.Image!.Bytes);
        Assert.NotNull(plan);
        VirtualEcu.OnLine(() => new VirtualEcu(project.OutputPath, oneWire: false, seconds: 90, control: true), (ecu, link) => Logged(ecu, link, plan, built.Image.Bytes));
    }

    private static void Logged(VirtualEcu ecu, TcpLink link, HreStreamPlan plan, ReadOnlySpan<byte> image) {
        var layout = plan.Layout;
        using var control = new TcpClient("127.0.0.1", ecu.ControlPort);
        using var answers = new StreamReader(control.GetStream());
        var driver = new HreStreamDriver(link, plan);

        void Engine(string settings) {
            control.GetStream().Write(System.Text.Encoding.ASCII.GetBytes(settings + "\n"));
            Assert.Equal("ok", answers.ReadLine());
            Thread.Sleep(1500);
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!driver.Connect()) {
            Assert.False(driver.OtherRom);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "the ECU did not answer with its ID in 20 s");
        }

        var frame = new byte[layout.Length];
        Engine("rpm=3000 map=80 tps=20");
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.InRange(DatalogLayout.Rpm(layout.Value(frame, "rpm_period")), 2970, 3030);
        var mapAt80 = layout.Value(frame, "map");
        var throttleAt20 = layout.Value(frame, "tps");
        var injectorAt80 = layout.Value(frame, "injector");
        var columnAt80 = layout.Value(frame, "column");

        Engine("rpm=1500 map=40 tps=5 speed=50");
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.InRange(DatalogLayout.Rpm(layout.Value(frame, "rpm_period")), 1485, 1515);
        Assert.True(layout.Value(frame, "map") < mapAt80);
        Assert.True(layout.Value(frame, "tps") < throttleAt20);
        Assert.True(layout.Value(frame, "injector") < injectorAt80);
        Assert.True(layout.Value(frame, "column") < columnAt80);
        Assert.InRange(layout.Value(frame, "speed"), 49, 51);

        // The requests of the other protocols are bytes this routine does not know: no answer.
        var silence = new byte[8];
        foreach (var request in new byte[] { 0x10, 0xAB, 0x20, 0x46, 0x08 }) {
            link.Write([request]);
            Assert.Equal(0, link.Read(silence, TimeSpan.FromMilliseconds(60)));
        }
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));

        // One frame for each request, back to back.
        clock.Restart();
        for (var n = 0; n < 100; n++) Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"100 frames took {clock.Elapsed.TotalSeconds:F1} s");
        Assert.Equal(0, driver.Missed);

        // The stream: 150 frames at 50 a second, none lost, three seconds on the ECU's clock and on this one.
        driver.Stream(3);
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        var from = driver.EcuTime;
        clock.Restart();
        for (var n = 0; n < 150; n++) Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        var took = clock.Elapsed;
        Assert.Equal(0, driver.Missed);
        Assert.InRange((driver.EcuTime - from).TotalSeconds, 2.9, 3.2);
        Assert.InRange(took.TotalSeconds, 2.6, 3.6);
        Assert.InRange(DatalogLayout.Rpm(layout.Value(frame, "rpm_period")), 1485, 1515);

        // Stopped, the line is silent; and the ECU is found again.
        driver.Stop();
        Assert.Equal(0, link.Read(silence, TimeSpan.FromMilliseconds(100)));
        Assert.True(driver.Connect());
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));

        // Asked with no ROM at hand while it streams, the ECU is known for what it is, and the
        // stream is ended. Opened with the image and nothing else said, it is logged.
        driver.Stream(0);
        Assert.Equal(ReadOutcome.Good, driver.Read(frame));
        Assert.Equal(DatalogProtocols.HreStream, DatalogProtocols.Detect(link));
        Assert.Equal(0, link.Read(silence, TimeSpan.FromMilliseconds(100)));
        var opening = DatalogProtocols.Open(link, image, declared: null);
        Assert.Equal((DatalogProtocols.HreStream, ProtocolSource.RomRoutine, null), (opening.Protocol, opening.Source, opening.Problem));
        Assert.Equal(ReadOutcome.Good, opening.Driver!.Read(frame));
        // The factory ROM is not the one in the ECU: its pack names no protocol and it holds no list.
        var other = DatalogProtocols.Open(link, File.ReadAllBytes(Workspace.P28Stock), declared: null);
        Assert.Equal((DatalogProtocols.HreStream, ProtocolSource.Detected), (other.Protocol, other.Source));
        Assert.Null(other.Driver);
        Assert.Contains("not the one that is open", other.Problem, StringComparison.Ordinal);
    }
}
