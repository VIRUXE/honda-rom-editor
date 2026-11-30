using System.Globalization;

namespace HRE.Comms;

/// <summary>
/// What a ROM with CROME's logging routine sends: the routine holds a list of the RAM addresses
/// it reports, and the list is not the same in every version of the routine, so it is read from
/// the ROM image at hand.
/// </summary>
public static class CromeLogging {
    /// <summary>How far into a routine its instructions are looked for.</summary>
    private const int RoutineLength = 0xC0;

    /// <summary>
    /// The values of the P30-type firmware that follow an engine input when it alone is changed,
    /// by the address the firmware keeps them at. A true second field is a two-byte value.
    /// </summary>
    private static readonly Dictionary<int, (string Id, bool Word)> P30 = new() {
        [0x0AC] = ("rpm_period", true),
        [0x1D8] = ("row_low_cam", false),
        [0x1D9] = ("row_high_cam", false),
        [0x1D2] = ("column", false),
        [0x1C6] = ("injector", true),
        [0x35C] = ("ignition", false),
        [0x244] = ("ignition_table", false),
        [0x0C2] = ("o2", false),
        [0x0C3] = ("battery", false),
        [0x0A3] = ("map", false),
        [0x0B9] = ("tps", false),
        [0x3C0] = ("iat", false),
        [0x3C8] = ("ect", false),
        [0x0B4] = ("speed", false),
    };

    /// <summary>Other places of the P30-type firmware that follow the same input; they take the name when the first is not in the list.</summary>
    private static readonly Dictionary<int, string> P30Others = new() { [0x3BE] = "o2", [0x392] = "tps", [0x06F] = "tps", [0x3C5] = "battery" };

    /// <summary>The same for the P72-type firmware.</summary>
    private static readonly Dictionary<int, (string Id, bool Word)> P72 = new() {
        [0x0C4] = ("rpm_period", true),
        [0x1E7] = ("row_low_cam", false),
        [0x1E8] = ("row_high_cam", false),
        [0x1DF] = ("column", false),
        [0x3A6] = ("injector", true),
        [0x35B] = ("ignition", false),
        [0x0DA] = ("o2", false),
        [0x0DB] = ("battery", false),
        [0x0BB] = ("map", false),
        [0x3A4] = ("tps", false),
        [0x0D8] = ("iat", false),
        [0x0D9] = ("ect", false),
        [0x0CC] = ("speed", false),
    };

    /// <summary>
    /// The values a ROM answers single requests for, or null when its serial routine is not the
    /// single-byte one. The routine compares a request with its highest, takes 10h off and looks
    /// the rest up in its list; the handshake is answered CDh.
    /// </summary>
    public static CromeQd2Plan? Qd2(ReadOnlySpan<byte> rom) {
        if (Routine(rom, 0x0A) is not { } start) return null;
        var code = rom.Slice(start, RoutineLength);
        if (code.IndexOf<byte>([0x77, 0xCD]) < 0) return null;
        for (var i = 0; i + 6 < code.Length; i++) {
            if (code[i] != 0xC6 || code[i + 2] != 0xC8 || code[i + 4] != 0xA6 || code[i + 5] != 0x10) continue;
            var load = code.Slice(i + 6, Math.Min(20, code.Length - i - 6));
            var at = load.IndexOf<byte>([0x92, 0x81, 0x92, 0xA8]);
            if (at < 3 || load[at - 3] != 0x62) continue;
            var count = code[i + 1] - 0x10 + 1;
            if (List(rom, load[at - 2] | load[at - 1] << 8, count) is not { } addresses) return null;
            var (layout, first) = Named(addresses);
            return new CromeQd2Plan(layout, [.. first.Select(n => (byte)(0x10 + n))]);
        }
        return null;
    }

    /// <summary>
    /// The values of a ROM's frame, or null when its serial routine is not the framed one. The
    /// transmit routine loads the address of its list and the number of values; the handshake is
    /// answered BCh.
    /// </summary>
    public static DatalogLayout? Qd3(ReadOnlySpan<byte> rom) {
        if (Routine(rom, 0x0A) is not { } receive || Routine(rom, 0x0C) is not { } transmit) return null;
        if (rom.Slice(receive, 0x40).IndexOf<byte>([0x77, 0xBC]) < 0) return null;
        var code = rom.Slice(transmit, 0x40);
        for (var i = 0; i + 5 < code.Length; i++) {
            if (code[i] != 0x45 || code[i + 1] != 0x98 || code[i + 4] != 0x77) continue;
            return List(rom, code[i + 2] | code[i + 3] << 8, code[i + 5]) is { } addresses ? Named(addresses).Layout : null;
        }
        return null;
    }

    /// <summary>Where the routine of the interrupt vector at <paramref name="vector"/> starts, when it lies in the image.</summary>
    private static int? Routine(ReadOnlySpan<byte> rom, int vector) {
        if (rom.Length < 0x40) return null;
        var start = rom[vector] | rom[vector + 1] << 8;
        return start + RoutineLength <= rom.Length ? start : null;
    }

    /// <summary>The list of <paramref name="count"/> addresses at <paramref name="at"/>; an entry of FFFFh is a place left unused.</summary>
    private static int[]? List(ReadOnlySpan<byte> rom, int at, int count) {
        if (count < 1 || at + 2 * count > rom.Length) return null;
        var addresses = new int[count];
        for (var n = 0; n < count; n++) addresses[n] = rom[at + 2 * n] | rom[at + 2 * n + 1] << 8;
        return addresses;
    }

    /// <summary>
    /// The layout of a list of addresses, and for each value its place in the list. Two entries
    /// that are the halves of a two-byte value become one value.
    /// </summary>
    private static (DatalogLayout Layout, List<int> First) Named(int[] addresses) {
        var names = addresses.Contains(0x0AC) ? P30 : addresses.Contains(0x0C4) ? P72 : [];
        var others = ReferenceEquals(names, P30) ? P30Others : [];
        var taken = addresses.Where(names.ContainsKey).Select(a => names[a].Id).ToHashSet();
        var channels = new List<(string, int)>();
        var first = new List<int>();
        for (var n = 0; n < addresses.Length; n++) {
            var address = addresses[n];
            if (address == 0xFFFF) continue;
            first.Add(n);
            if (names.TryGetValue(address, out var known)) {
                var word = known.Word && n + 1 < addresses.Length && addresses[n + 1] == address + 1;
                channels.Add((known.Id, word ? 2 : 1));
                if (word) n++;
            } else if (others.TryGetValue(address, out var other) && taken.Add(other)) {
                channels.Add((other, 1));
            } else {
                channels.Add((string.Create(CultureInfo.InvariantCulture, $"ram_{address:X3}"), 1));
            }
        }
        return (new DatalogLayout(channels), first);
    }
}

/// <summary>What the single-byte protocol asks a ROM for: each value's request, in the order of <see cref="Layout"/>.</summary>
public sealed class CromeQd2Plan {
    internal CromeQd2Plan(DatalogLayout layout, byte[] requests) {
        Layout = layout;
        Requests = requests;
    }

    public DatalogLayout Layout { get; }

    /// <summary>The byte that asks for each value of the layout; for a two-byte value, for its low byte.</summary>
    public IReadOnlyList<byte> Requests { get; }
}
