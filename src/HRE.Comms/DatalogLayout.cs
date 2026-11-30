namespace HRE.Comms;

/// <summary>
/// One value of a datalog frame: where it is and how long. The value is as the ECU stores it;
/// what it means in degrees or kilopascals is not the driver's business.
/// </summary>
/// <param name="Id">A short name, the same for the same value in every protocol: "map", "rpm_period".
/// A value nobody has identified is named after where the ECU keeps it: "ram_3B1".</param>
/// <param name="Offset">The first byte, counted from the start of the frame.</param>
/// <param name="Size">One byte, or two with the low byte first.</param>
public readonly record struct DatalogChannel(string Id, int Offset, int Size);

/// <summary>The values a frame holds, in the order they are sent.</summary>
public sealed class DatalogLayout {
    private readonly Dictionary<string, DatalogChannel> byId;

    public DatalogLayout(IEnumerable<(string Id, int Size)> channels) {
        var list = new List<DatalogChannel>();
        foreach (var (id, size) in channels) {
            if (size is not (1 or 2)) throw new ArgumentException($"{id} is {size} bytes; a value is one byte or two", nameof(channels));
            list.Add(new DatalogChannel(id, Length, size));
            Length += size;
        }
        Channels = list;
        byId = list.ToDictionary(c => c.Id);
    }

    public IReadOnlyList<DatalogChannel> Channels { get; }

    /// <summary>The bytes of a frame, without what the protocol puts around them.</summary>
    public int Length { get; }

    public bool Has(string id) => byId.ContainsKey(id);

    /// <summary>The value <paramref name="id"/> of <paramref name="frame"/>, as the ECU stores it.</summary>
    public int Value(ReadOnlySpan<byte> frame, string id) {
        if (frame.Length != Length) throw new ArgumentException($"the frame is {frame.Length} bytes; this layout is of {Length}", nameof(frame));
        if (!byId.TryGetValue(id, out var channel)) throw new ArgumentException($"this layout has no value \"{id}\"", nameof(id));
        return channel.Size == 1 ? frame[channel.Offset] : frame[channel.Offset] | frame[channel.Offset + 1] << 8;
    }
}

/// <summary>What became of one request to the ECU.</summary>
public enum ReadOutcome {
    /// <summary>A whole reply came and its check was right.</summary>
    Good,

    /// <summary>Nothing came: the ECU is off, not connected, or does not speak this protocol.</summary>
    NoReply,

    /// <summary>The reply stopped before its end.</summary>
    CutShort,

    /// <summary>A whole reply came and its check was wrong: a byte was damaged on the way.</summary>
    BadCheck,
}
