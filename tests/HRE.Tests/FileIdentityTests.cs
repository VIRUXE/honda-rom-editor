using System.Diagnostics;
using System.Runtime.InteropServices;
using HRE.App;

namespace HRE.Tests;

/// <summary>The other paths a file can be reached by, that a test can make without being an administrator.</summary>
public enum OtherPath {
    /// <summary>The short 8.3 name Windows gives a long name, on a volume that keeps them.</summary>
    ShortName,

    /// <summary>A folder reached through a junction, as <c>mklink /J</c> makes one.</summary>
    Junction,

    /// <summary>A second name of the same file, as <c>mklink /H</c> makes one.</summary>
    HardLink,

    /// <summary>A symbolic link to the file, which Windows lets only an administrator or developer mode make.</summary>
    SymbolicLink,
}

/// <summary>A test of a path made in one of the ways of <see cref="OtherPath"/>; skipped when this computer cannot make it.</summary>
public sealed class OtherPathFactAttribute : FactAttribute {
    public OtherPathFactAttribute(OtherPath kind) {
        var folder = Directory.CreateTempSubdirectory("hre_canlink_").FullName;
        try {
            var file = Path.Combine(folder, "a file with a long name.bin");
            File.WriteAllBytes(file, [1]);
            if (FileIdentityTests.Make(kind, file) is null) Skip = $"this computer cannot make a {kind} here without being an administrator";
        } finally {
            FileIdentityTests.DeleteJunction(folder);
            TempFolders.Delete(folder);
        }
    }
}

/// <summary>Whether two paths are the same file, by what Windows says of the file and not by how the paths are written.</summary>
public sealed class FileIdentityTests : IDisposable {
    private readonly List<string> made = [];

    private string NewFolder() {
        var root = Directory.CreateTempSubdirectory("hre_fileidentity_");
        made.Add(root.FullName);
        return root.FullName;
    }

    public void Dispose() {
        foreach (var folder in made) {
            DeleteJunction(folder);
            TempFolders.Delete(folder);
        }
    }

    /// <summary>Deletes the junction <see cref="Make"/> makes for the folder, when there is one: the junction alone, not what it leads to.</summary>
    internal static void DeleteJunction(string folder) {
        try {
            if (Directory.Exists(folder + "-junction")) Directory.Delete(folder + "-junction");
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            // A leftover in the temporary folder is not a failed test.
        }
    }

    /// <summary>
    /// Another path to the file, made in that way; null when it cannot be made. A junction is made
    /// beside the file's folder, and leads to it.
    /// </summary>
    internal static string? Make(OtherPath kind, string file) {
        var folder = Path.GetDirectoryName(file)!;
        switch (kind) {
            case OtherPath.ShortName:
                var buffer = new char[1024];
                var length = GetShortPathName(file, buffer, buffer.Length);
                var shortName = length > 0 && length < buffer.Length ? new string(buffer, 0, length) : null;
                return shortName is not null && !string.Equals(shortName, file, StringComparison.OrdinalIgnoreCase) ? shortName : null;
            case OtherPath.Junction:
                var junction = folder + "-junction";
                return Cmd($"mklink /J \"{junction}\" \"{folder}\"") && Directory.Exists(junction) ? Path.Combine(junction, Path.GetFileName(file)) : null;
            case OtherPath.HardLink:
                var hard = Path.Combine(folder, "second name.bin");
                return CreateHardLink(hard, file, 0) ? hard : null;
            case OtherPath.SymbolicLink:
                var link = Path.Combine(folder, "link.bin");
                try {
                    File.CreateSymbolicLink(link, file);
                    return link;
                } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
                    return null;
                }
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    private static bool Cmd(string command) {
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c {command}") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0;
    }

    /// <summary>A file in a folder of its own, with a long name, and the other path to it.</summary>
    private (string File, string Other) FileAnd(OtherPath kind) {
        var folder = NewFolder();
        var file = Path.Combine(folder, "a file with a long name.bin");
        File.WriteAllBytes(file, [1, 2, 3]);
        var other = Make(kind, file) ?? throw new InvalidOperationException($"the {kind} could not be made");
        return (file, other);
    }

    [OtherPathFact(OtherPath.ShortName)]
    public void AFileByItsShortNameIsTheSameFile() {
        var (file, other) = FileAnd(OtherPath.ShortName);
        Assert.True(FileIdentity.SameFile(file, other));
    }

    [OtherPathFact(OtherPath.Junction)]
    public void AFileThroughAJunctionIsTheSameFile() {
        var (file, other) = FileAnd(OtherPath.Junction);
        Assert.True(FileIdentity.SameFile(other, file));
    }

    [OtherPathFact(OtherPath.SymbolicLink)]
    public void AFileThroughASymbolicLinkIsTheSameFile() {
        var (file, other) = FileAnd(OtherPath.SymbolicLink);
        Assert.True(FileIdentity.SameFile(other, file));
    }

    /// <summary>
    /// Two names of one file are one file: opening one while the other has changes asks about them
    /// before the file is read, which is never worse than reading it first.
    /// </summary>
    [OtherPathFact(OtherPath.HardLink)]
    public void TwoHardLinksOfAFileAreTheSameFile() {
        var (file, other) = FileAnd(OtherPath.HardLink);
        Assert.True(FileIdentity.SameFile(file, other));
    }

    [Fact]
    public void OtherFilesAreNotTheSameAndAMissingFileIsComparedByItsPath() {
        var folder = NewFolder();
        var first = Path.Combine(folder, "first.bin");
        var second = Path.Combine(folder, "second.bin");
        File.WriteAllBytes(first, [1]);
        File.WriteAllBytes(second, [1]);
        Assert.False(FileIdentity.SameFile(first, second));
        Assert.True(FileIdentity.SameFile(first, first.ToUpperInvariant()));
        Assert.True(FileIdentity.SameFile(Path.Combine(folder, "gone.bin"), Path.Combine(folder, ".", "GONE.bin")));
        Assert.False(FileIdentity.SameFile(Path.Combine(folder, "gone.bin"), first));
        Assert.False(FileIdentity.SameFile(first, "\0"));
    }

    [DllImport("kernel32.dll", EntryPoint = "GetShortPathNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetShortPathName(string longPath, [Out] char[] shortPath, int size);

    [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string name, string existing, nint security);
}
