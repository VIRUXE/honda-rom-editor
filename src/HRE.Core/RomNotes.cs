using System.Buffers.Binary;
using System.Text;

namespace HRE.Core;

/// <summary>
/// Notes kept in a ROM file after the ROM image. A chip programmer writes the first bytes of the
/// file, as many as the chip holds, so the notes never reach the chip; an emulator is sent the
/// image alone. The block at the end of the file is the text in UTF-8, its length in bytes as a
/// 32-bit number with the low byte first, and the eight letters <c>HRENOTES</c>. A file that does
/// not end that way has no notes, and all of it is the image.
/// </summary>
public static class RomNotes {
    /// <summary>What is put after the name of a ROM file to name the file its notes are kept in, when they are kept beside it.</summary>
    public const string SideSuffix = ".notes.txt";

    /// <summary>The most text the notes can hold, in characters.</summary>
    public const int Longest = 32_000;

    private static ReadOnlySpan<byte> Mark => "HRENOTES"u8;

    private const int FooterLength = sizeof(uint) + 8;

    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>The file of notes kept beside the ROM file at <paramref name="romPath"/>.</summary>
    public static string SidePath(string romPath) => romPath + SideSuffix;

    /// <summary>
    /// Takes the notes off the end of a file. Returns the file as it is, with no notes, when it
    /// does not end in a notes block, or when the block is not whole or not text.
    /// </summary>
    public static (byte[] Image, string? Notes) Split(byte[] file) {
        if (file.Length < FooterLength + 1 || !file.AsSpan(file.Length - 8).SequenceEqual(Mark)) return (file, null);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(file.Length - FooterLength, sizeof(uint)));
        // There is always an image before the notes.
        if (length >= (uint)(file.Length - FooterLength)) return (file, null);
        var imageLength = file.Length - FooterLength - (int)length;
        string text;
        try {
            text = Strict.GetString(file, imageLength, (int)length);
        } catch (ArgumentException) {
            return (file, null);
        }
        return (file[..imageLength], text);
    }

    /// <summary>The image with the notes after it; the image alone when there are no notes.</summary>
    public static byte[] Join(ReadOnlySpan<byte> image, string notes) {
        if (notes.Length == 0) return image.ToArray();
        // A broken character in the text is written as the replacement character, never refused.
        var text = Encoding.UTF8.GetBytes(notes);
        var file = new byte[image.Length + text.Length + FooterLength];
        image.CopyTo(file);
        text.CopyTo(file.AsSpan(image.Length));
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(image.Length + text.Length), (uint)text.Length);
        Mark.CopyTo(file.AsSpan(file.Length - 8));
        return file;
    }
}
