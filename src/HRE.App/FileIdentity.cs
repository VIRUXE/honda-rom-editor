using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace HRE.App;

/// <summary>
/// Whether two paths name the same file. A file is reached by more than one path: in other
/// capitals, by its short 8.3 name, through a drive made with <c>subst</c>, a junction or a
/// symbolic link, or as a share and as the drive it is mapped to. Where the file exists, Windows
/// is asked which file each path opens, by the volume and the number the file has on it; two
/// hard links of one file are the same file there too. Where it cannot be opened, the full paths
/// are compared, capitals aside.
/// </summary>
internal static class FileIdentity {
    public static bool SameFile(string first, string second) {
        string a, b;
        try {
            a = Path.GetFullPath(first);
            b = Path.GetFullPath(second);
        } catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) {
            return false;
        }
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
        return IdOf(a) is { } ida && IdOf(b) is { } idb && ida == idb;
    }

    /// <summary>The volume and the number of the file the path opens; null when it cannot be opened or Windows does not say.</summary>
    private static (ulong Volume, ulong High, ulong Low)? IdOf(string path) {
        // No access asked for: what the file is can be read even while another program holds it.
        using var handle = CreateFile(path, 0, FileShare.ReadWrite | FileShare.Delete, 0, FileMode.Open, BackupSemantics, 0);
        if (handle.IsInvalid) return null;
        if (GetFileInformationByHandleEx(handle, FileIdInfoClass, out var id, Marshal.SizeOf<FileIdInfo>())) return (id.VolumeSerialNumber, id.FileIdHigh, id.FileIdLow);
        // A volume that has no 128-bit numbers, such as FAT: the older, shorter ones.
        if (GetFileInformationByHandle(handle, out var info)) return (info.VolumeSerialNumber, info.FileIndexHigh, info.FileIndexLow);
        return null;
    }

    /// <summary>Opens a folder as well as a file.</summary>
    private const uint BackupSemantics = 0x02000000;

    private const int FileIdInfoClass = 18;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileIdInfo {
        public ulong VolumeSerialNumber;
        public ulong FileIdLow;
        public ulong FileIdHigh;
    }

    /// <summary>Its times are pairs of 32-bit halves, so nothing in it is aligned on 8 bytes.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct ByHandleFileInformation {
        public uint FileAttributes;
        public long CreationTime;
        public long LastAccessTime;
        public long LastWriteTime;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, FileShare share, nint security, FileMode mode, uint flags, nint template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int infoClass, out FileIdInfo info, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out ByHandleFileInformation info);
}
