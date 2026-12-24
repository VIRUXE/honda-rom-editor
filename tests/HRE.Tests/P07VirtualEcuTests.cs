using System.Globalization;
using System.Net.Sockets;
using HRE.Build;
using HRE.Comms;
using HRE.Core;
using HRE.Definitions;

namespace HRE.Tests;

/// <summary>
/// A test that runs the P28-230 base on the virtual ECU's P07 / P1G board; skipped when the
/// assembler, the base or a virtual ECU that models that board (<c>--ecu p07</c>) and answers
/// questions on its control channel is not there.
/// </summary>
public sealed class P07BoardFactAttribute : FactAttribute {
    public P07BoardFactAttribute() {
        if (Tools.Assembler is null) {
            Skip = "the rasm66k assembler was not found (set HRE_RASM66K)";
        } else if (VirtualEcu.Executable is null) {
            Skip = "the virtual ECU, hondaecu-cli, was not found (set HRE_HONDAECU)";
        } else if (!VirtualEcu.Offers("p07", "outputs")) {
            Skip = $"the virtual ECU at {VirtualEcu.Executable} has no P07 board (--ecu p07) or no questions on its control channel";
        } else if (!File.Exists(Path.Combine(Workspace.P28Base, "project.toml"))) {
            Skip = $"the P28 base is not in the repository: {Workspace.P28Base}";
        }
    }
}

/// <summary>
/// The P07 build of an unchanged tune run on the virtual ECU's P07 / P1G board, against the P28
/// build on the P28 board, and each build on the other's board. The board model was written from
/// Honda's own P07 program and the same research note as the build, so this shows that the build
/// reads and drives the pins that note names, not that the note is right about the board.
/// </summary>
[Trait("Category", "Tools")]
public sealed class P07VirtualEcuTests {
    /// <summary>The switch byte the stock code works from: bit 0 starter, 1 VTEC pressure switch, 2 A/C, 4 the brake input.</summary>
    private const string SwitchByte = "211";

    /// <summary>The electrical load detector's reading, one byte, 5 V full scale.</summary>
    private const string LoadCell = "3C6";

    /// <summary>The fault flags, one bit for each check that has just failed, and the stored codes, bit 0 of the first byte code 1.</summary>
    private static readonly string[] FaultBytes = ["99-9D", "212-215"];

    private const int FlagCount = 5;

    private const string Idle = "rpm=800 map=35 tps=0";

    /// <summary>
    /// What the program holds against the engine over a while: every flag that was up at some
    /// moment, every flag that was never down, and the codes stored at the end.
    /// </summary>
    private sealed record FaultState(string Raised, string Standing, string Codes);

    /// <summary>
    /// The faults of a healthy idle: no code, no flag that stays, and one that comes and goes,
    /// <c>9Ch.0</c>. The main loop raises it (37CAh) when it finds a TDC edge that no crank tooth
    /// has taken yet, and clears it on its next pass; the TDC edge falls between two teeth, so that
    /// is part of a good idle. It becomes code 4 only after 45 such passes without a tooth.
    /// </summary>
    private static readonly FaultState HealthyIdle = new("0000000100", "0000000000", "00000000");

    private sealed record Images(string P28, string P07);

    private static readonly Lazy<Task<Images>> Both = new(BuildBothOnce);

    /// <summary>An unchanged tune with the HRE stream switched on, built for <c>p28</c> and for <c>p07-lean</c> once per test run.</summary>
    private static async Task<Images> BuildBothOnce() {
        var romBase = RomBase.Open(Workspace.P28Base);
        var tune = new Tune {
            Base = romBase.Id,
            BaseVersion = romBase.Manifest.Version,
            Options = new SortedDictionary<string, string>(StringComparer.Ordinal) { [ProjectManifest.DatalogProtocolKey] = "hre-stream" },
        };
        var folder = Path.Combine(Path.GetTempPath(), "hre_project_tests", $"p07_board_{Environment.ProcessId}");
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        async Task<string> For(string ecu) {
            var result = await TuneBuilder.BuildAsync(romBase, tune, ecu, Tools.Assembler!, Path.Combine(folder, ecu));
            Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Concat<object>(result.Problems)));
            Assert.Empty(result.Problems);
            return Path.Combine(folder, ecu, romBase.Id + ".bin");
        }
        return new Images(await For("p28"), await For("p07-lean"));
    }

    /// <summary>One run of an image on one board, with its serial line, its control channel and the HRE stream on it.</summary>
    private sealed class Bench : IDisposable {
        private readonly VirtualEcu ecu;
        private readonly TcpLink link;
        private readonly TcpClient control;
        private readonly StreamReader answers;
        private readonly HreStreamDriver driver;
        private readonly DatalogLayout layout;

        public Bench(string image, string board) {
            var plan = HreLogging.Plan(File.ReadAllBytes(image));
            Assert.NotNull(plan);
            layout = plan.Layout;
            ecu = new VirtualEcu(image, oneWire: false, seconds: 120, control: true, ecu: board);
            link = TcpLink.Connect("127.0.0.1", ecu.LinePort, TimeSpan.FromSeconds(5));
            control = new TcpClient("127.0.0.1", ecu.ControlPort);
            answers = new StreamReader(control.GetStream());
            driver = new HreStreamDriver(link, plan);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!driver.Connect()) {
                Assert.False(driver.OtherRom);
                Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), $"the ECU on the {board} board did not answer with its ID in 20 s");
            }
            Set(Idle, 3000);
        }

        private string Say(string line) {
            control.GetStream().Write(System.Text.Encoding.ASCII.GetBytes(line + "\n"));
            return answers.ReadLine() ?? "";
        }

        /// <summary>Sets the inputs and lets the program take them in.</summary>
        public void Set(string settings, int settle = 1500) {
            Assert.Equal("ok", Say(settings));
            Thread.Sleep(settle);
        }

        /// <summary>The RAM bytes at <paramref name="addresses"/> (hex, <c>a-b</c> for a range), in order.</summary>
        public byte[] Ram(params string[] addresses) {
            var answer = Say("ram " + string.Join(",", addresses)).Split(' ');
            Assert.True(answer[0] == "ok", string.Join(' ', answer));
            return [.. answer.Skip(1).Select(b => byte.Parse(b, NumberStyles.HexNumber, CultureInfo.InvariantCulture))];
        }

        /// <summary>
        /// The faults over at least a second. One reading says nothing about the flags: the program
        /// clears them on every pass, about 6 ms, and raises again those whose check fails, so
        /// <c>9Ch.0</c> is up in about one reading of thirteen at idle. The watch goes on until it has
        /// seen that one, 10 s at most, so that what it returns does not hang on when it began.
        /// </summary>
        public FaultState Faults() {
            var raised = new byte[FlagCount];
            var standing = Enumerable.Repeat((byte)0xFF, FlagCount).ToArray();
            byte[] now;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            do {
                now = Ram(FaultBytes);
                for (var i = 0; i < FlagCount; i++) {
                    raised[i] |= now[i];
                    standing[i] &= now[i];
                }
            } while (clock.Elapsed < TimeSpan.FromSeconds(1) || (!Bit(raised[3], 0) && clock.Elapsed < TimeSpan.FromSeconds(10)));
            return new FaultState(Convert.ToHexString(raised), Convert.ToHexString(standing), Convert.ToHexString(now[FlagCount..]));
        }

        /// <summary>The outputs as the ECU answers them: <c>port_c</c>, <c>p4_edges</c> and so on.</summary>
        public Dictionary<string, string> Outputs() {
            var answer = Say("outputs").Split(' ');
            Assert.Equal("ok", answer[0]);
            return answer.Skip(1).Select(kv => kv.Split('=')).ToDictionary(kv => kv[0], kv => kv[1]);
        }

        /// <summary>How many times line <paramref name="bit"/> of <paramref name="output"/> has changed.</summary>
        public int Edges(string output, int bit) => int.Parse(Outputs()[output + "_edges"].Split(',')[bit], CultureInfo.InvariantCulture);

        /// <summary>The switch byte with <paramref name="switchName"/> on for <paramref name="hold"/> ms, and with it off again.</summary>
        public (byte On, byte Off) Toggle(string switchName, int hold = 1500) {
            Set($"{Idle} {switchName}", hold);
            var on = Ram(SwitchByte)[0];
            Set(Idle);
            return (on, Ram(SwitchByte)[0]);
        }

        /// <summary>The load cell with <paramref name="volts"/> on the electrical load detector's input.</summary>
        public byte Load(double volts) {
            Set(string.Create(CultureInfo.InvariantCulture, $"{Idle} eld={volts}"));
            return Ram(LoadCell)[0];
        }

        /// <summary>One frame of the HRE stream: engine speed, manifold pressure and throttle as the program has them.</summary>
        public (double Rpm, int Map, int Throttle) Frame() {
            var frame = new byte[layout.Length];
            Assert.Equal(ReadOutcome.Good, driver.Read(frame));
            return (DatalogLayout.Rpm(layout.Value(frame, "rpm_period")), layout.Value(frame, "map"), layout.Value(frame, "tps"));
        }

        public void Dispose() {
            control.Dispose();
            link.Dispose();
            ecu.Dispose();
        }
    }

    /// <summary>The switch byte and the faults of a run through the same steps on every board.</summary>
    private sealed record Seen(FaultState FaultsAtIdle, (byte On, byte Off) Starter, (byte On, byte Off) VtecPressure, (byte On, byte Off) AirCon, (byte On, byte Off) Brake, byte[] Load, FaultState FaultsAfter);

    private static Seen Run(Bench bench) {
        var atIdle = bench.Faults();
        var starter = bench.Toggle("starter");
        // Pressure at idle is stored as code 22 after 1.15 s of the ECU's time, but the hold is on this
        // computer's clock: an ECU that stands still as the switch goes off sees less of it. Held for
        // little more than that, the code would be stored on one board and not on the other.
        var vtec = bench.Toggle("vtec_pressure", 3000);
        var ac = bench.Toggle("ac");
        var brake = bench.Toggle("brake");
        byte[] load = [bench.Load(1.0), bench.Load(4.0)];
        bench.Set(Idle, 2000);
        return new Seen(atIdle, starter, vtec, ac, brake, load, bench.Faults());
    }

    private static bool Bit(byte value, int bit) => (value >> bit & 1) != 0;

    /// <summary>
    /// The P07 build on the P07 board boots, answers on the HRE stream, takes engine speed, load and
    /// throttle from the control channel, reads each P07 input where that board has it, drives the
    /// P28's crank phase line on port C bit 7 and never P4.0, and raises the same fault flags and
    /// stores the same codes as the P28 build on the P28 board through the same steps.
    /// </summary>
    [P07BoardFact]
    public async Task TheP07BuildRunsOnTheP07Board() {
        var images = await Both.Value;
        Seen p28;
        using (var bench = new Bench(images.P28, "p28")) p28 = Run(bench);

        using var p07 = new Bench(images.P07, "p07");
        p07.Set("rpm=3000 map=80 tps=20");
        var (rpm, map, throttle) = p07.Frame();
        Assert.InRange(rpm, 2970, 3030);
        p07.Set("rpm=1500 map=40 tps=5");
        var low = p07.Frame();
        Assert.InRange(low.Rpm, 1485, 1515);
        Assert.True(low.Map < map, $"manifold pressure {low.Map} at 40 kPa, {map} at 80 kPa");
        Assert.True(low.Throttle < throttle, $"throttle {low.Throttle} at 5 %, {throttle} at 20 %");
        p07.Set(Idle);

        // Port C bit 7 carries what the P28 puts on P4.0; P4.0 is the starter input here.
        Assert.True(p07.Edges("port_c", 7) > 0, "port C bit 7 never moved");
        Assert.Equal(0, p07.Edges("p4", 0));

        var seen = Run(p07);
        Assert.Equal((true, false), (Bit(seen.Starter.On, 0), Bit(seen.Starter.Off, 0)));
        Assert.Equal((true, false), (Bit(seen.VtecPressure.On, 1), Bit(seen.VtecPressure.Off, 1)));
        Assert.Equal((true, false), (Bit(seen.AirCon.On, 2), Bit(seen.AirCon.Off, 2)));
        Assert.Equal((true, false), (Bit(seen.Brake.On, 4), Bit(seen.Brake.Off, 4)));
        // 1 V and 4 V on A/D channel 5, a fifth and four fifths of 256.
        Assert.InRange(seen.Load[0], 0x31, 0x35);
        Assert.InRange(seen.Load[1], 0xCA, 0xCE);

        // The same steps on the P28 build and board: the same switch bytes, load and faults.
        Assert.Equal(HealthyIdle, p28.FaultsAtIdle);
        Assert.Equal(p28.FaultsAtIdle, seen.FaultsAtIdle);
        Assert.Equal(p28.FaultsAfter, seen.FaultsAfter);
        Assert.Equal([p28.Starter, p28.VtecPressure, p28.AirCon, p28.Brake], [seen.Starter, seen.VtecPressure, seen.AirCon, seen.Brake]);
        Assert.Equal(p28.Load, seen.Load);
    }

    /// <summary>
    /// The negative control: the P28 build on the P07 board reads the starter, the VTEC pressure
    /// switch, the A/C request and the brake input from 4700h, where that board has nothing, and the
    /// load from the multiplexer: none of them follows, and the open bus reads as the starter held.
    /// </summary>
    [P07BoardFact]
    public async Task TheP28BuildOnTheP07BoardDoesNotSeeItsInputs() {
        var images = await Both.Value;
        using var bench = new Bench(images.P28, "p07");
        var seen = Run(bench);
        foreach (var (on, off) in new[] { seen.Starter, seen.VtecPressure, seen.AirCon, seen.Brake }) Assert.Equal(on, off);
        Assert.True(Bit(seen.Starter.Off, 0), "with nothing at 4700h the starter reads as engaged");
        Assert.Equal(seen.Load[0], seen.Load[1]);
        // And it drives the crank phase line on P4.0, where this board reads the starter.
        Assert.True(bench.Edges("p4", 0) > 0);
    }

    /// <summary>The negative control the other way: the P07 build on the P28 board reads its inputs from pins where that board has none of them.</summary>
    [P07BoardFact]
    public async Task TheP07BuildOnTheP28BoardDoesNotSeeItsInputs() {
        var images = await Both.Value;
        using var bench = new Bench(images.P07, "p28");
        var seen = Run(bench);
        foreach (var (on, off) in new[] { seen.Starter, seen.VtecPressure, seen.AirCon, seen.Brake }) Assert.Equal(on, off);
        Assert.Equal(seen.Load[0], seen.Load[1]);
    }

}
