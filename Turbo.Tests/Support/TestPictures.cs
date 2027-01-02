using System.Buffers.Binary;
using System.Text;

namespace Turbo.Tests.Support;

/// <summary>Pictures as far as the hotel reads an upload: what type each is, and how large.</summary>
internal static class TestPictures
{
    /// <summary>The start of a PNG: its signature and the header saying its size.</summary>
    public static byte[] Png(int width = 16, int height = 16)
    {
        var png = new byte[33];

        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13 }.CopyTo(png, 0);
        "IHDR"u8.CopyTo(png.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20), height);

        return png;
    }

    /// <summary>The start of a GIF, told from any other by what it is of.</summary>
    public static byte[] Gif(string of = "picture") => Encoding.ASCII.GetBytes($"GIF89a-{of}");
}
