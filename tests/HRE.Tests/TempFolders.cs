namespace HRE.Tests;

/// <summary>Deleting the folders a test class made in the temporary folder.</summary>
internal static class TempFolders {
    /// <summary>Deletes the folder and everything in it, read-only files included. A file that cannot be deleted is left.</summary>
    public static void Delete(string folder) {
        if (!Directory.Exists(folder)) return;
        try {
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(folder, recursive: true);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            // A leftover in the temporary folder is not a failed test.
        }
    }
}
