using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Turbo.Gamedata;

/// <summary>Gamedata content as it is kept and named: gzipped, and by its SHA-1, as Habbo names its files.</summary>
internal static class GamedataBytes
{
    // What deflate can make of a byte at most.
    private const long MAX_RATIO = 1032;

    public static string Hash(ReadOnlySpan<byte> content) =>
        Convert.ToHexStringLower(SHA1.HashData(content));

    public static byte[] Compress(ReadOnlySpan<byte> content)
    {
        using var output = new MemoryStream();

        using (var gzip = new GZipStream(output, CompressionLevel.Optimal))
            gzip.Write(content);

        return output.ToArray();
    }

    public static byte[] Decompress(byte[] gzipped)
    {
        using var input = new MemoryStream(gzipped);
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream(LengthOf(gzipped));

        gzip.CopyTo(output);

        return output.Length == output.Capacity ? output.GetBuffer() : output.ToArray();
    }

    /// <summary>
    /// The content's length as its gzip ends with it, so a file of megabytes is written once and
    /// not copied as it grows; never more than so many bytes can hold.
    /// </summary>
    private static int LengthOf(byte[] gzipped) =>
        gzipped.Length < sizeof(uint)
            ? 0
            : (int)
                Math.Min(
                    BinaryPrimitives.ReadUInt32LittleEndian(gzipped.AsSpan(^sizeof(uint)..)),
                    Math.Min(gzipped.Length * MAX_RATIO, Array.MaxLength)
                );
}
