using System.Buffers.Binary;
using PaperDesk.Core;

namespace PaperDesk.Storage;

internal static class BackupPng
{
    private static readonly uint[] CrcTable = BuildCrcTable();

    internal static bool IsIntact(byte[] png)
    {
        if (!NoteImage.IsValid(png)) return false;

        var imageData = false;
        var remaining = png.AsSpan(8);
        while (remaining.Length >= 12)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(remaining);
            if (length < 0 || length > remaining.Length - 12) return false;

            var typeAndData = remaining.Slice(4, length + 4);
            var checksum = BinaryPrimitives.ReadUInt32BigEndian(remaining.Slice(length + 8, 4));
            if (Checksum(typeAndData) != checksum) return false;

            var type = typeAndData[..4];
            remaining = remaining[(length + 12)..];
            if (type.SequenceEqual("IEND"u8))
                return imageData && length == 0 && remaining.IsEmpty;
            if (type.SequenceEqual("IDAT"u8) && length > 0) imageData = true;
        }
        return false;
    }

    private static uint Checksum(ReadOnlySpan<byte> bytes)
    {
        var crc = uint.MaxValue;
        foreach (var value in bytes)
            crc = CrcTable[(byte)(crc ^ value)] ^ (crc >> 8);
        return ~crc;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint index = 0; index < table.Length; index++)
        {
            var crc = index;
            for (var bit = 0; bit < 8; bit++)
                crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320u : 0u);
            table[index] = crc;
        }
        return table;
    }
}
