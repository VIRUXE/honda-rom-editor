using System.Text.Json;
using System.Text.Json.Serialization;

namespace HRE.App;

/// <summary>Where the window was, in device pixels.</summary>
public sealed record WindowPlace(int X, int Y, int Width, int Height, bool Maximised);

/// <summary>The ECU last used with a tune file.</summary>
public sealed record TuneEcu(string Path, string Ecu);

/// <summary>What the program remembers between runs.</summary>
public sealed class AppSettings {
    public const int MostRecentFiles = 8;
    public const int MostTuneEcus = 200;
    public const double SmallestZoom = 1.0;
    public const double LargestZoom = 2.0;

    public WindowPlace? Window { get; set; }

    /// <summary>Width of the list of tables, in pixels at 100 % scaling.</summary>
    public int ListWidth { get; set; } = 300;

    /// <summary>Text size as a factor of the normal size: 1 to 2.</summary>
    public double TextZoom { get; set; } = 1.0;

    public bool ShowTechnical { get; set; }

    /// <summary>Whether the notes of a ROM are saved in a text file beside it, not at the end of the ROM file.</summary>
    public bool NotesBesideRom { get; set; }

    /// <summary>How the cells were last smoothed.</summary>
    public SmoothingChoice Smoothing { get; set; } = new();

    /// <summary>Files opened lately, the latest first.</summary>
    public List<string> RecentFiles { get; set; } = [];

    /// <summary>How many times a ROM was saved, for the occasional reminder that the program is free.</summary>
    public int Saves { get; set; }

    /// <summary>Whether the program reminds, now and then after a save, that a tip on Ko-fi is welcome.</summary>
    public bool SupportReminders { get; set; } = true;

    /// <summary>The id of the ECU last picked for any tune.</summary>
    public string? LastEcu { get; set; }

    /// <summary>The ECU last used with each tune file, the latest first.</summary>
    public List<TuneEcu> TuneEcus { get; set; } = [];

    /// <summary>The ECU remembered for a tune file (path compared ignoring case); null when none.</summary>
    public string? EcuFor(string path) => TuneEcus.FirstOrDefault(e => string.Equals(e.Path, path, StringComparison.OrdinalIgnoreCase))?.Ecu;

    /// <summary>Remembers the ECU picked, and, when the tune has a file, the ECU used with it.</summary>
    public void RememberEcu(string? path, string ecuId) {
        LastEcu = ecuId;
        if (path is null) return;
        TuneEcus.RemoveAll(e => string.Equals(e.Path, path, StringComparison.OrdinalIgnoreCase));
        TuneEcus.Insert(0, new TuneEcu(path, ecuId));
        if (TuneEcus.Count > MostTuneEcus) TuneEcus.RemoveRange(MostTuneEcus, TuneEcus.Count - MostTuneEcus);
    }

    /// <summary>Puts a file at the head of the recent files.</summary>
    public void Remember(string path) {
        Forget(path);
        RecentFiles.Insert(0, path);
        if (RecentFiles.Count > MostRecentFiles) RecentFiles.RemoveRange(MostRecentFiles, RecentFiles.Count - MostRecentFiles);
    }

    public void Forget(string path) => RecentFiles.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));

    /// <summary>Brings values read from a file back into what the program can work with.</summary>
    internal void Repair() {
        TextZoom = double.IsFinite(TextZoom) ? Math.Clamp(TextZoom, SmallestZoom, LargestZoom) : 1.0;
        ListWidth = Math.Clamp(ListWidth, 160, 2000);
        Saves = Math.Max(0, Saves);
        RecentFiles = [.. (RecentFiles ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).Take(MostRecentFiles)];
        TuneEcus = [.. (TuneEcus ?? []).Where(e => e is not null && !string.IsNullOrWhiteSpace(e.Path) && !string.IsNullOrWhiteSpace(e.Ecu)).DistinctBy(e => e.Path, StringComparer.OrdinalIgnoreCase).Take(MostTuneEcus)];
        if (string.IsNullOrWhiteSpace(LastEcu)) LastEcu = null;
        Smoothing ??= new SmoothingChoice();
        Smoothing.Repair();
    }
}

/// <summary>
/// How the cells were last smoothed, which the smooth window opens on: the neighbours, and the
/// threshold under which a cell is left alone. A threshold is kept for each unit it is typed in
/// ("percent" for fuel, "degrees" for ignition, "lambda"), as 2 percent is not 2 degrees.
/// </summary>
public sealed class SmoothingChoice {
    public bool AlongRows { get; set; }

    public Dictionary<string, float> Thresholds { get; set; } = [];

    /// <summary>The threshold kept for <paramref name="unit"/>; none at first.</summary>
    public float ThresholdIn(string unit) => Thresholds.TryGetValue(unit, out var kept) ? kept : 0f;

    internal void Repair() {
        Thresholds = (Thresholds ?? []).Where(t => t.Key is not null && float.IsFinite(t.Value) && t.Value >= 0f).ToDictionary(t => t.Key, t => t.Value);
    }
}

/// <summary>Reads and writes the settings file. A missing or damaged file means the defaults, without a word.</summary>
public static partial class SettingsFile {
    /// <summary>The settings file of this user.</summary>
    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HondaRomEditor", "settings.json");

    public static AppSettings Load(string path) {
        AppSettings? settings = null;
        try {
            if (File.Exists(path)) settings = JsonSerializer.Deserialize(File.ReadAllText(path), Json.Default.AppSettings);
        } catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException) {
            // Settings are a convenience: start afresh.
        }
        settings ??= new AppSettings();
        settings.Repair();
        return settings;
    }

    /// <summary>Writes the file through a temporary one, so a crash cannot leave half a file. Returns false when it could not be written.</summary>
    public static bool Save(string path, AppSettings settings) {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Json.Default.AppSettings));
            File.Move(temporary, path, overwrite: true);
            return true;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException) {
            return false;
        }
    }

    [JsonSourceGenerationOptions(WriteIndented = true)]
    [JsonSerializable(typeof(AppSettings))]
    private sealed partial class Json : JsonSerializerContext;
}
