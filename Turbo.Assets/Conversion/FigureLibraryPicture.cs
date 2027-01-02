using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Turbo.Assets.Nitro;
using static Turbo.Assets.Conversion.NitroSheet;

namespace Turbo.Assets.Conversion;

/// <summary>
/// A clothing library's own pictures, put together as an avatar that faces the viewer would wear
/// them and left in the greys they are kept in: what staff see of a piece before the hotel has it,
/// when no imager can draw it yet.
/// </summary>
public static class FigureLibraryPicture
{
    /// <summary>The largest side of a picture drawn: an avatar is some 130 pixels tall.</summary>
    public const int MAX_SIDE = 512;

    /// <summary>The ways an avatar faces, the one towards the viewer first and those turned away last.</summary>
    private static readonly int[] DIRECTIONS = [3, 2, 4, 1, 5, 0, 6, 7];

    /// <summary>
    /// These parts of the library standing still, the first drawn behind the rest; null when none of
    /// them has a picture that can be read.
    /// </summary>
    public static RgbaImage? Draw(
        NitroBundle bundle,
        string name,
        IReadOnlyCollection<(string Type, int Number)> parts
    )
    {
        if (
            AssetDataOf(bundle, name) is not { } data
            || SheetImageOf(bundle, name) is not { } sheetFile
        )
            return null;

        var frames = FramesOf(bundle, name);
        var assets = DefinedAssets(data["assets"] as JsonArray, frames);
        RgbaImage? sheet = null;
        var layers = new List<(RgbaImage Image, int Left, int Top)>();

        foreach (var part in parts)
        {
            if (Standing(assets, part) is not { } asset)
                continue;

            var frame = frames[asset.Source];

            sheet ??= RgbaImage.Decode(bundle.Files[sheetFile]);

            if (
                !frame.IsWithin(sheet, MAX_SIDE)
                || Math.Abs(asset.X) > MAX_SIDE
                || Math.Abs(asset.Y) > MAX_SIDE
            )
                continue;

            var image = sheet.Crop(
                frame.X,
                frame.Y,
                frame.W,
                frame.H,
                frame.BoxW,
                frame.BoxH,
                frame.TrimX,
                frame.TrimY
            );

            layers.Add(
                asset.FlipH
                    ? (Mirrored(image), asset.X - frame.BoxW, -asset.Y)
                    : (image, -asset.X, -asset.Y)
            );
        }

        return layers.Count == 0 ? null : Compose(layers);
    }

    /// <summary>The part's picture that faces the viewer most; any of its when it has none standing.</summary>
    private static Asset? Standing(Dictionary<string, Asset> assets, (string Type, int Number) part)
    {
        foreach (var size in new[] { "h", "sh" })
        foreach (var direction in DIRECTIONS)
            if (
                assets.TryGetValue(
                    $"{size}_std_{part.Type}_{part.Number}_{direction}_0",
                    out var standing
                )
            )
                return standing;

        return assets.Values.FirstOrDefault(x => FigureLibraryParts.PartOf(x.Name) == part);
    }

    private static RgbaImage Mirrored(RgbaImage image)
    {
        var pixels = new byte[image.Pixels.Length];

        for (var y = 0; y < image.Height; y++)
        for (var x = 0; x < image.Width; x++)
            Array.Copy(
                image.Pixels,
                ((y * image.Width) + x) * 4,
                pixels,
                ((y * image.Width) + image.Width - 1 - x) * 4,
                4
            );

        return new RgbaImage(image.Width, image.Height, pixels);
    }

    private static RgbaImage? Compose(List<(RgbaImage Image, int Left, int Top)> layers)
    {
        var left = layers.Min(x => x.Left);
        var top = layers.Min(x => x.Top);
        var width = layers.Max(x => x.Left + x.Image.Width) - left;
        var height = layers.Max(x => x.Top + x.Image.Height) - top;

        if (width > MAX_SIDE || height > MAX_SIDE)
            return null;

        var pixels = new byte[width * height * 4];

        foreach (var (image, x, y) in layers)
            for (var row = 0; row < image.Height; row++)
            for (var column = 0; column < image.Width; column++)
                Over(
                    image.Pixels.AsSpan(((row * image.Width) + column) * 4, 4),
                    pixels.AsSpan((((y - top + row) * width) + x - left + column) * 4, 4)
                );

        return new RgbaImage(width, height, pixels);
    }

    /// <summary>One pixel drawn over another, neither premultiplied.</summary>
    private static void Over(ReadOnlySpan<byte> source, Span<byte> target)
    {
        var alpha = source[3] / 255.0;
        var behind = target[3] / 255.0 * (1 - alpha);
        var total = alpha + behind;

        if (total <= 0)
            return;

        for (var channel = 0; channel < 3; channel++)
            target[channel] = (byte)
                Math.Round(((source[channel] * alpha) + (target[channel] * behind)) / total);

        target[3] = (byte)Math.Round(total * 255);
    }
}
