using System.Collections.Generic;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Wired;

/// <summary>
/// Decodes the painted neighbourhood of the "in neighbourhood" selectors: the client stores a
/// bit per tile of a (2r+1)² square, ordered along a spiral from the centre, packed into ints.
/// </summary>
public static class WiredNeighborhood
{
    /// <summary>
    /// The drawing's radius: the editor's 21x21 grid (AS3 <c>NeighborhoodFloor.RADIUS</c>), the
    /// one the spiral is encoded over whether it shows big or small.
    /// </summary>
    public const int RADIUS = 10;

    /// <summary>The drawing's tiles: the (2r+1)² square, 441.</summary>
    public const int TILES = ((RADIUS * 2) + 1) * ((RADIUS * 2) + 1);

    /// <summary>The ints the drawing packs into: a bit per tile, 32 to an int (<c>SpiralUtils.boolMaskToIntParams</c>).</summary>
    public const int MASK_INTS = (TILES + 31) / 32;

    /// <summary>
    /// A mask int with the bits past the drawing's last tile cleared: Habbo stored a save with
    /// every bit set as -1 up to the int holding tile 441, 33554431 (its 25 tiles) there and 0
    /// after (official client capture 2026-12-21, qlab-ctx29 s1).
    /// </summary>
    public static int CutToTiles(int maskIndex, int mask)
    {
        var tiles = TILES - (maskIndex * 32);

        return tiles >= 32 ? mask
            : tiles <= 0 ? 0
            : mask & (int)((1u << tiles) - 1);
    }

    // The drawing's tiles in spiral order. The radius never changes, so neither does the walk;
    // it was walked again for every furni and user a selector started from, on every firing.
    private static readonly SpiralEntry[] Spiral = [.. WalkSpiral(RADIUS)];

    /// <summary>
    /// The drawing a box's mask ints describe, a flag per tile in spiral order. Decoded once per
    /// selection and handed to <see cref="Tiles"/> for every start tile.
    /// </summary>
    public static bool[] DecodeMask(IReadOnlyList<int> masks) =>
        IntParamsToBoolMask(masks, Spiral.Length);

    /// <summary>
    /// The room tile ids the drawing (<see cref="DecodeMask"/>) covers around a start tile,
    /// offset by the root tile.
    /// </summary>
    public static IEnumerable<int> Tiles(
        RoomGrain roomGrain,
        int startX,
        int startY,
        int rootX,
        int rootY,
        bool[] mask
    )
    {
        var width = roomGrain.MapModule.Width;
        var height = roomGrain.MapModule.Height;

        foreach (var entry in Spiral)
        {
            if (!mask[entry.Rank])
                continue;

            var x = startX + entry.Dx - rootX;
            var y = startY - entry.Dy - rootY;

            if ((uint)x >= (uint)width || (uint)y >= (uint)height)
                continue;

            yield return (y * width) + x;
        }
    }

    private readonly record struct SpiralEntry(short Dx, short Dy, int Rank);

    private static List<SpiralEntry> WalkSpiral(int radius)
    {
        var size = radius * 2 + 1;
        var total = size * size;
        var result = new List<SpiralEntry>(total);
        var x = 0;
        var y = 0;
        var rank = 0;

        result.Add(new SpiralEntry(0, 0, rank++));

        if (total <= 1)
            return result;

        var stepLen = 1;

        while (rank < total)
        {
            for (var i = 0; i < stepLen && rank < total; i++)
            {
                x++;
                result.Add(new((short)x, (short)y, rank++));
            }

            for (var i = 0; i < stepLen && rank < total; i++)
            {
                y++;
                result.Add(new((short)x, (short)y, rank++));
            }

            stepLen++;

            for (var i = 0; i < stepLen && rank < total; i++)
            {
                x--;
                result.Add(new((short)x, (short)y, rank++));
            }

            for (var i = 0; i < stepLen && rank < total; i++)
            {
                y--;
                result.Add(new((short)x, (short)y, rank++));
            }

            stepLen++;
        }

        return result;
    }

    private static bool[] IntParamsToBoolMask(IReadOnlyList<int> intParams, int totalBits)
    {
        var mask = new bool[totalBits];
        var bitIndex = 0;

        for (var i = 0; i < intParams.Count && bitIndex < totalBits; i++)
        {
            var v = unchecked((uint)intParams[i]);

            for (var shift = 0; shift < 32 && bitIndex < totalBits; shift += 8)
                bitIndex = UnpackByte((byte)((v >> shift) & 0xFF), mask, bitIndex, totalBits);
        }

        return mask;
    }

    private static int UnpackByte(byte b, bool[] mask, int bitIndex, int totalBits)
    {
        for (var bit = 0; bit < 8 && bitIndex < totalBits; bit++)
            mask[bitIndex++] = ((b >> bit) & 1) != 0;

        return bitIndex;
    }
}
