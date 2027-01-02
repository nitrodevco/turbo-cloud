using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Turbo.Assets.Nitro;

namespace Turbo.Assets.Conversion;

/// <summary>
/// A bundle's pictures as the renderer finds them: its asset data, the frames of its sheet, and the
/// assets that place one each. What draws a picture out of a bundle (<see cref="FurnitureIcon"/>,
/// <see cref="FigureLibraryPicture"/>) reads them here.
/// </summary>
internal static class NitroSheet
{
    /// <summary>The bundle's asset data: <c>&lt;name&gt;.json</c>, else its one that is not a sheet's.</summary>
    public static JsonObject? AssetDataOf(NitroBundle bundle, string name)
    {
        var file = bundle.Files.ContainsKey($"{name}.json")
            ? $"{name}.json"
            : bundle.Files.Keys.FirstOrDefault(x =>
                x.EndsWith(".json", StringComparison.Ordinal)
                && !x.EndsWith("_spritesheet.json", StringComparison.Ordinal)
            );

        if (file is null)
            return null;

        try
        {
            return JsonNode.Parse(bundle.Files[file]) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonObject? SheetOf(NitroBundle bundle, string name)
    {
        var file = bundle.Files.ContainsKey($"{name}_spritesheet.json")
            ? $"{name}_spritesheet.json"
            : bundle.Files.Keys.FirstOrDefault(x =>
                x.EndsWith("_spritesheet.json", StringComparison.Ordinal)
            );

        if (file is null)
            return null;

        try
        {
            return JsonNode.Parse(bundle.Files[file]) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string? SheetImageOf(NitroBundle bundle, string name)
    {
        var meta = Text(SheetOf(bundle, name)?["meta"]?["image"]);

        if (meta is not null && bundle.Files.ContainsKey(meta))
            return meta;

        return bundle.Files.ContainsKey($"{name}.png")
            ? $"{name}.png"
            : bundle.Files.Keys.FirstOrDefault(x => x.EndsWith(".png", StringComparison.Ordinal));
    }

    /// <summary>The sheet's frames by name, and by name without its extension, trimmed ones with their box.</summary>
    public static Dictionary<string, Frame> FramesOf(NitroBundle bundle, string name)
    {
        var frames = new Dictionary<string, Frame>(StringComparer.Ordinal);

        if (SheetOf(bundle, name)?["frames"] is not JsonObject raw)
            return frames;

        foreach (var (key, value) in raw)
        {
            if (value is not JsonObject entry || entry["frame"] is not JsonObject box)
                continue;

            var trimmed =
                entry["trimmed"]?.GetValueKind() == JsonValueKind.True
                && entry["sourceSize"] is JsonObject
                && entry["spriteSourceSize"] is JsonObject;
            var frame = new Frame(
                Int(box["x"]) ?? 0,
                Int(box["y"]) ?? 0,
                Int(box["w"]) ?? 0,
                Int(box["h"]) ?? 0,
                trimmed ? Int(entry["spriteSourceSize"]!["x"]) ?? 0 : 0,
                trimmed ? Int(entry["spriteSourceSize"]!["y"]) ?? 0 : 0,
                trimmed ? Int(entry["sourceSize"]!["w"]) ?? 0 : Int(box["w"]) ?? 0,
                trimmed ? Int(entry["sourceSize"]!["h"]) ?? 0 : Int(box["h"]) ?? 0
            );

            frames[key] = frame;

            var dot = key.LastIndexOf('.');

            frames[dot < 0 ? key : key[..dot]] = frame;
        }

        return frames;
    }

    /// <summary>The assets by name as the renderer defines them: the first wins, unless it is an alias of another.</summary>
    public static Dictionary<string, Asset> DefinedAssets(
        JsonArray? assets,
        Dictionary<string, Frame> frames
    )
    {
        var defined = new Dictionary<string, Asset>(StringComparer.Ordinal);

        foreach (var item in assets?.OfType<JsonObject>() ?? [])
        {
            if (Text(item["name"]) is not { Length: > 0 } name)
                continue;

            var source = Text(item["source"]) ?? name;

            if (!frames.ContainsKey(source))
                continue;

            if (defined.TryGetValue(name, out var existing) && existing.Source == existing.Name)
                continue;

            defined[name] = new Asset(
                name,
                source,
                Int(item["x"]) ?? 0,
                Int(item["y"]) ?? 0,
                item["flipH"]?.GetValueKind() == JsonValueKind.True,
                item["flipV"]?.GetValueKind() == JsonValueKind.True
            );
        }

        return defined;
    }

    public static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    public static double? Number(JsonNode? node) =>
        node is JsonValue value
            ? value.TryGetValue<double>(out var number)
                ? number
                : value.TryGetValue<string>(out var text)
                && double.TryParse(
                    text,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out number
                )
                    ? number
                    : null
            : null;

    public static int? Int(JsonNode? node) =>
        Number(node) is { } number && double.IsFinite(number) ? (int)Math.Truncate(number) : null;

    /// <summary>A picture on the sheet, and the box it was trimmed out of.</summary>
    public sealed record Frame(int X, int Y, int W, int H, int TrimX, int TrimY, int BoxW, int BoxH)
    {
        /// <summary>
        /// Whether the frame is inside the sheet's pixels and its box no larger than
        /// <paramref name="maxSide"/> a side: a bundle's numbers are the uploader's.
        /// </summary>
        public bool IsWithin(RgbaImage sheet, int maxSide) =>
            X >= 0
            && Y >= 0
            && W > 0
            && H > 0
            && X + W <= sheet.Width
            && Y + H <= sheet.Height
            && TrimX >= 0
            && TrimY >= 0
            && TrimX + W <= BoxW
            && TrimY + H <= BoxH
            && BoxW <= maxSide
            && BoxH <= maxSide;
    }

    /// <summary>A named use of a frame: where it stands from the origin, and whether it is mirrored.</summary>
    public sealed record Asset(string Name, string Source, int X, int Y, bool FlipH, bool FlipV);
}
