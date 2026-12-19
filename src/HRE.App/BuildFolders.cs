namespace HRE.App;

/// <summary>The folders tunes are built in: one for each open tune, deleted when it is closed.</summary>
public static class BuildFolders {
    public static string DefaultRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HondaRomEditor", "builds");

    /// <summary>A folder of its own inside <paramref name="root"/>; it is not created, the builder does that.</summary>
    public static string NewFolder(string root) => Path.Combine(root, Guid.NewGuid().ToString("N"));

    /// <summary>
    /// Marks the folder as in use now, so that <see cref="CleanUp"/> at the start of another copy
    /// of the program leaves it, however long ago it was made. Does nothing when the folder is not
    /// there yet: the builder makes it, new. Never throws.
    /// </summary>
    public static void Touch(string folder) {
        try {
            if (Directory.Exists(folder)) Directory.SetLastWriteTimeUtc(folder, DateTime.UtcNow);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException) {
            // Only a later clean-up could suffer, and only after a day.
        }
    }

    /// <summary>Deletes the folder and everything in it. Never throws; a file held open is left.</summary>
    public static void Delete(string folder) {
        try {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException) {
            // A leftover is cleaned up at a later start.
        }
    }

    /// <summary>Deletes the folders of <paramref name="root"/> last written before <paramref name="olderThanUtc"/>; returns how many went. A blank root has none.</summary>
    public static int CleanUp(string? root, DateTime olderThanUtc) {
        if (string.IsNullOrWhiteSpace(root)) return 0;
        var gone = 0;
        try {
            foreach (var folder in Directory.EnumerateDirectories(root)) {
                try {
                    if (Directory.GetLastWriteTimeUtc(folder) >= olderThanUtc) continue;
                    Delete(folder);
                    if (!Directory.Exists(folder)) gone++;
                } catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException) {
                    // Left for later.
                }
            }
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException) {
            // No root, nothing to clean.
        }
        return gone;
    }
}
