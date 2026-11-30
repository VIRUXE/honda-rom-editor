namespace HRE.Comms;

/// <summary>
/// The values of the OBD1 firmware that have a name, by the RAM address the firmware keeps them
/// at. A datalog routine reports RAM addresses; this is what turns them into "map" and "tps".
/// </summary>
internal static class FirmwareValues {
    /// <summary>
    /// The values of the P30-type firmware that follow an engine input when it alone is changed,
    /// by the address the firmware keeps them at. A true second field is a two-byte value.
    /// </summary>
    public static readonly Dictionary<int, (string Id, bool Word)> P30 = new() {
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
    public static readonly Dictionary<int, string> P30Others = new() { [0x3BE] = "o2", [0x392] = "tps", [0x06F] = "tps", [0x3C5] = "battery" };

    /// <summary>The same for the P72-type firmware.</summary>
    public static readonly Dictionary<int, (string Id, bool Word)> P72 = new() {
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
    /// The names for a list of addresses: by the address of the engine speed, which is not the
    /// same in the two types of firmware. The second table holds other places that follow the
    /// same input; one of them takes the name when the first place is not in the list.
    /// </summary>
    public static (IReadOnlyDictionary<int, (string Id, bool Word)> Names, IReadOnlyDictionary<int, string> Others) For(IEnumerable<int> addresses) {
        var all = addresses.ToHashSet();
        if (all.Contains(0x0AC)) return (P30, P30Others);
        if (all.Contains(0x0C4)) return (P72, NoOthers);
        return (NoNames, NoOthers);
    }

    private static readonly Dictionary<int, (string Id, bool Word)> NoNames = [];
    private static readonly Dictionary<int, string> NoOthers = [];
}
