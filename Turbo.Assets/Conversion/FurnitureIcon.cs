using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Turbo.Assets.Nitro;
using static Turbo.Assets.Conversion.NitroSheet;

namespace Turbo.Assets.Conversion;

/// <summary>
/// A furniture's icon drawn from its own bundle, as the renderer draws a furniture at its icon size
/// (<c>FurnitureVisualization</c> at size 1) - ported from nitro-studio's <c>shared/furni-icon.ts</c>
/// and <c>server/furni-icon.ts</c> at nitro-next <c>1e0843c3</c>, so the hotel's icons are drawn as
/// the Studio draws them, pixel for pixel:
/// <list type="bullet">
/// <item>its layers are the icon visualization's <c>layerCount</c>; layer <c>n</c> draws the asset
/// <c>&lt;type&gt;_icon_&lt;letter n&gt;</c>, or - a bundle with none of those - the first asset named
/// like an icon for each letter;</item>
/// <item>each layer is placed at its asset's offset (<c>-x, -y</c>; mirrored, <c>x - width</c>) plus
/// its layer's <c>x</c>, <c>y</c>, with its layer's <c>alpha</c> and <c>ink</c>, tinted by the colour's
/// tint for it; a trimmed sheet frame is drawn in its whole box;</item>
/// <item>layers are drawn back to front by <c>z + id</c>, and the icon is the bounds of every layer
/// drawn. A group furniture's colour layers are drawn in a group's default colours, its badge not.</item>
/// </list>
/// </summary>
public static partial class FurnitureIcon
{
    public const int ICON_SIZE = 1;

    /// <summary>The largest icon drawn: Habbo's are some 50 pixels.</summary>
    public const int MAX_ICON = 1024;

    private const string LETTERS = "abcdefghijklmnopqrstuvwxyz";

    private static readonly HashSet<string> GUILD_VISUALIZATIONS =
    [
        with(StringComparer.Ordinal),
        "furniture_guild_customized",
        "furniture_guild_isometric_badge",
    ];

    private static readonly Dictionary<string, int> GUILD_COLORS = new(StringComparer.Ordinal)
    {
        ["COLOR1"] = 0xEEEEEE,
        ["COLOR2"] = 0x4B4B4B,
    };

    private const string GUILD_BADGE_TAG = "BADGE";

    /// <summary>
    /// The icon of <paramref name="name"/> (the bundle's asset name) in colour
    /// <paramref name="colorId"/> (0 the plain one), as straight RGBA; null when the bundle has nothing
    /// to draw it from - no icon visualization, or no icon frame on its sheet.
    /// </summary>
    public static RgbaImage? Draw(NitroBundle bundle, string name, int colorId = 0)
    {
        var data = AssetDataOf(bundle, name);
        var visualization = IconVisualizationOf(data);
        var sheetFile = SheetImageOf(bundle, name);

        if (data is null || visualization is null || sheetFile is null)
            return null;

        var frames = FramesOf(bundle, name);
        var assets = DefinedAssets(data["assets"] as JsonArray, frames);
        var settings = LayerSettings(visualization);
        var iconAsset = IconAssets(Text(data["type"]) ?? name, assets, settings.Count);
        RgbaImage? sheet = null;
        var parts = new List<Part>();
        var tints = Tints(visualization, colorId);
        var guild = GUILD_VISUALIZATIONS.Contains(Text(data["visualizationType"]) ?? "");

        for (var layerId = 0; layerId < settings.Count; layerId++)
        {
            var layer = settings[layerId];

            if (guild && layer.Tag == GUILD_BADGE_TAG)
                continue;

            if (
                iconAsset(layerId) is not { } asset
                || !frames.TryGetValue(asset.Source, out var frame)
            )
                continue;

            sheet ??= RgbaImage.Decode(bundle.Files[sheetFile]);

            if (!frame.IsWithin(sheet, MAX_ICON))
                continue;

            if (new[] { asset.X, asset.Y, layer.X, layer.Y }.Any(x => Math.Abs(x) > MAX_ICON))
                continue;

            // GraphicAsset.offsetX: -x, or x mirrored (the sprite then spans to its left).
            var anchorX = (asset.FlipH ? asset.X : -asset.X) + layer.X;
            var anchorY = (asset.FlipV ? asset.Y : -asset.Y) + layer.Y;

            parts.Add(
                new Part(
                    layer.Z + layerId,
                    asset,
                    frame,
                    asset.FlipH ? anchorX - frame.BoxW : anchorX,
                    asset.FlipV ? anchorY - frame.BoxH : anchorY,
                    layer,
                    guild && GUILD_COLORS.TryGetValue(layer.Tag, out var guildColor)
                        ? guildColor
                        : tints.GetValueOrDefault(layerId, 0xFFFFFF)
                )
            );
        }

        if (parts.Count == 0 || sheet is null)
            return null;

        // Stable: equal depths keep their layer order.
        parts = [.. parts.OrderBy(x => x.Order)];

        var minX = parts.Min(x => x.Left);
        var minY = parts.Min(x => x.Top);
        var width = parts.Max(x => x.Left + x.Frame.BoxW) - minX;
        var height = parts.Max(x => x.Top + x.Frame.BoxH) - minY;

        if (width > MAX_ICON || height > MAX_ICON || width <= 0 || height <= 0)
            return null;

        return Compose(parts, sheet, minX, minY, width, height);
    }

    /// <summary>Whether a bundle has an icon to draw: an icon visualization and a layer whose asset is on its sheet.</summary>
    public static bool Draws(NitroBundle bundle, string name)
    {
        var data = AssetDataOf(bundle, name);
        var visualization = IconVisualizationOf(data);

        if (data is null || visualization is null)
            return false;

        var frames = FramesOf(bundle, name);
        var settings = LayerSettings(visualization);
        var iconAsset = IconAssets(
            Text(data["type"]) ?? name,
            DefinedAssets(data["assets"] as JsonArray, frames),
            settings.Count
        );

        return Enumerable.Range(0, settings.Count).Any(x => iconAsset(x) is not null);
    }

    /// <summary>The colour ids the icon visualization tints, besides the plain icon.</summary>
    public static IReadOnlyList<int> ColorsOf(NitroBundle bundle, string name) =>
        IconVisualizationOf(AssetDataOf(bundle, name))?["colors"] is JsonArray colors
            ? [.. colors.OfType<JsonObject>().Select(x => Int(x["id"])).OfType<int>()]
            : [];

    /// <summary>
    /// The icon's layers as they are drawn, back to front - each with the sheet frame it draws, and its
    /// tint for each colour that has one: none when the bundle has no icon visualization. Its JSON files
    /// are enough.
    /// </summary>
    public static IReadOnlyList<FurnitureIconLayer> LayersOf(NitroBundle bundle, string name)
    {
        var data = AssetDataOf(bundle, name);
        var visualization = IconVisualizationOf(data);

        if (data is null || visualization is null)
            return [];

        var settings = LayerSettings(visualization);
        var iconAsset = IconAssets(
            Text(data["type"]) ?? name,
            DefinedAssets(data["assets"] as JsonArray, FramesOf(bundle, name)),
            settings.Count
        );
        var tints = ColorsOf(bundle, name)
            .Distinct()
            .Select(x => (Color: x, Tints: Tints(visualization, x)))
            .ToList();

        return
        [
            .. settings
                .Select(
                    (layer, id) =>
                        new FurnitureIconLayer(
                            id,
                            LETTERS[id],
                            iconAsset(id)?.Source,
                            layer.Ink,
                            layer.Alpha,
                            layer.Z,
                            layer.Tag,
                            tints
                                .Where(x => x.Tints.ContainsKey(id))
                                .ToDictionary(x => x.Color, x => x.Tints[id])
                        )
                )
                .OrderBy(x => x.Z + x.Id),
        ];
    }

    private static RgbaImage Compose(
        List<Part> parts,
        RgbaImage sheet,
        int minX,
        int minY,
        int width,
        int height
    )
    {
        // Premultiplied, as the GPU blends: worked in doubles and kept in floats, as the Studio's
        // Float32Array keeps them, so the icons come out alike to the pixel; written out straight.
        var canvas = new float[width * height * 4];
        var data = sheet.Pixels;

        foreach (var part in parts)
        {
            var alpha = Clamp(part.Layer.Alpha / 255);

            if (alpha == 0)
                continue;

            double[] tint =
            [
                ((part.Tint >> 16) & 0xFF) / 255.0,
                ((part.Tint >> 8) & 0xFF) / 255.0,
                (part.Tint & 0xFF) / 255.0,
            ];
            var ink = part.Layer.Ink;
            var frame = part.Frame;

            for (var row = 0; row < frame.H; row++)
            {
                var boxY = part.Asset.FlipV
                    ? frame.BoxH - 1 - (frame.TrimY + row)
                    : frame.TrimY + row;

                for (var column = 0; column < frame.W; column++)
                {
                    var source = (((frame.Y + row) * sheet.Width) + frame.X + column) * 4;
                    var sa = (data[source + 3] / 255.0) * alpha;

                    if (sa == 0)
                        continue;

                    var boxX = part.Asset.FlipH
                        ? frame.BoxW - 1 - (frame.TrimX + column)
                        : frame.TrimX + column;
                    var target =
                        (((part.Top - minY + boxY) * width) + (part.Left - minX + boxX)) * 4;
                    double da = canvas[target + 3];

                    for (var channel = 0; channel < 3; channel++)
                    {
                        var s = (data[source + channel] / 255.0) * tint[channel] * sa;

                        canvas[target + channel] = (float)Clamp(
                            Blend(ink, s, sa, canvas[target + channel], da)
                        );
                    }

                    canvas[target + 3] = (float)(
                        ink switch
                        {
                            "add" => Math.Min(1, sa + da),
                            "subtract" => da,
                            _ => sa + (da * (1 - sa)),
                        }
                    );
                }
            }
        }

        var pixels = new byte[width * height * 4];

        for (var index = 0; index < canvas.Length; index += 4)
        {
            double a = canvas[index + 3];

            if (a <= 0)
                continue;

            for (var channel = 0; channel < 3; channel++)
                pixels[index + channel] = Round(Clamp(canvas[index + channel] / a) * 255);

            pixels[index + 3] = Round(a * 255);
        }

        return new RgbaImage(width, height, pixels);
    }

    /// <summary>One channel blended in premultiplied terms: <c>s</c>/<c>d</c> the colour times its alpha, <c>sa</c>/<c>da</c> the alphas.</summary>
    private static double Blend(string ink, double s, double sa, double d, double da) =>
        ink switch
        {
            "add" => Math.Min(1, s + d),
            "subtract" => Math.Max(0, d - s),
            "multiply" => (s * d) + (s * (1 - da)) + (d * (1 - sa)),
            "screen" => s + d - (s * d),
            "darken" => Math.Min(s * da, d * sa) + (s * (1 - da)) + (d * (1 - sa)),
            "lighten" => Math.Max(s * da, d * sa) + (s * (1 - da)) + (d * (1 - sa)),
            "difference" => s + d - (2 * Math.Min(s * da, d * sa)),
            _ => s + (d * (1 - sa)),
        };

    private static double Clamp(double value) =>
        value < 0 ? 0
        : value > 1 ? 1
        : value;

    // JavaScript's Math.round, for the values here (never negative).
    private static byte Round(double value) => (byte)Math.Floor(value + 0.5);

    /// <summary>The size-1 visualization, when the bundle has one.</summary>
    private static JsonObject? IconVisualizationOf(JsonObject? data) =>
        (data?["visualizations"] as JsonArray)
            ?.OfType<JsonObject>()
            .FirstOrDefault(x => Int(x["size"]) == ICON_SIZE);

    /// <summary>
    /// Each layer's icon asset: <c>&lt;type&gt;_icon_&lt;letter&gt;</c>; a bundle with none of those has
    /// it from the assets named like icons all the same, the first for each letter.
    /// </summary>
    private static Func<int, Asset?> IconAssets(
        string type,
        Dictionary<string, Asset> assets,
        int layerCount
    )
    {
        Asset? Exact(int layerId) => assets.GetValueOrDefault($"{type}_icon_{LETTERS[layerId]}");

        if (Enumerable.Range(0, layerCount).Any(x => Exact(x) is not null))
            return Exact;

        var loose = new Dictionary<char, Asset>();

        foreach (var (name, asset) in assets)
        {
            var match = LooseIconPattern().Match(name);

            if (match.Success)
                loose.TryAdd(match.Groups[1].Value[0], asset);
        }

        return layerId => loose.GetValueOrDefault(LETTERS[layerId]);
    }

    /// <summary>Each layer's settings as the icon is drawn: the size's layers, then those of the direction it is drawn in.</summary>
    private static List<Layer> LayerSettings(JsonObject visualization)
    {
        var count = Math.Clamp(Int(visualization["layerCount"]) ?? 0, 0, LETTERS.Length);
        var layers = Enumerable.Range(0, count).Select(_ => new Layer()).ToList();

        Apply(layers, visualization["layers"] as JsonArray);
        Apply(layers, IconDirection(visualization)?["layers"] as JsonArray);

        return layers;
    }

    /// <summary><c>SizeData.setDirectionLayers</c>: settings over the ones there, stopping at the first layer out of range.</summary>
    private static void Apply(List<Layer> into, JsonArray? layers)
    {
        foreach (var layer in layers?.OfType<JsonObject>() ?? [])
        {
            var id = Int(layer["id"]) ?? -1;

            if (id < 0 || id >= into.Count)
                return;

            var target = into[id];

            if (layer["tag"] is JsonValue tag)
                target.Tag = Text(tag) ?? tag.ToJsonString();

            if (Text(layer["ink"]) is { } ink)
                target.Ink = ink.ToLowerInvariant();

            if (Number(layer["alpha"]) is { } alpha)
                target.Alpha = alpha;

            if (Int(layer["x"]) is { } x)
                target.X = x;

            if (Int(layer["y"]) is { } y)
                target.Y = y;

            if (Int(layer["z"]) is { } z)
                target.Z = z;
        }
    }

    /// <summary><c>SizeData.getValidDirection(0)</c>: direction 0, else the one whose angle is nearest it.</summary>
    private static JsonObject? IconDirection(JsonObject visualization)
    {
        var directions = (visualization["directions"] as JsonArray)?.OfType<JsonObject>().ToList()
            ?? [];

        if (directions.FirstOrDefault(x => Int(x["id"]) == 0) is { } straight)
            return straight;

        var angle = Int(visualization["angle"]) ?? 360;
        JsonObject? best = null;
        var bestAngle = -1;

        foreach (var direction in directions)
        {
            var difference = (((Int(direction["id"]) ?? 0) * angle % 360) + 360) % 360;

            if (difference > 180)
                difference = 360 - difference;

            if (bestAngle < 0 || difference < bestAngle)
            {
                bestAngle = difference;
                best = direction;
            }
        }

        return best;
    }

    /// <summary>The tint of each layer for a colour of the icon size: none where it has none.</summary>
    private static Dictionary<int, int> Tints(JsonObject visualization, int colorId)
    {
        var tints = new Dictionary<int, int>();
        var color = (visualization["colors"] as JsonArray)
            ?.OfType<JsonObject>()
            .FirstOrDefault(x => Int(x["id"]) == colorId);

        foreach (var layer in (color?["layers"] as JsonArray)?.OfType<JsonObject>() ?? [])
        {
            if (Int(layer["id"]) is { } id && Number(layer["color"]) is { } tint)
                tints[id] = (int)tint;
        }

        return tints;
    }

    private sealed class Layer
    {
        public string Tag { get; set; } = "";
        public int X { get; set; }
        public int Y { get; set; }
        public int Z { get; set; }
        public double Alpha { get; set; } = 255;
        public string Ink { get; set; } = "normal";
    }

    private sealed record Part(
        int Order,
        Asset Asset,
        Frame Frame,
        int Left,
        int Top,
        Layer Layer,
        int Tint
    );

    /// <summary>An icon asset's name as a converter may have left it: <c>&lt;anything&gt;_icon_&lt;letter&gt;</c>, perhaps with a direction and frame.</summary>
    [GeneratedRegex(@"_icon_([a-z])(?:_\d{1,3}){0,2}$")]
    private static partial Regex LooseIconPattern();
}
