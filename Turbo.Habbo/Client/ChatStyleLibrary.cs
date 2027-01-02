using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Turbo.Assets;
using Turbo.Assets.Conversion;
using Turbo.Assets.Hab;
using Turbo.Assets.Nitro;

namespace Turbo.Habbo.Client;

/// <summary>
/// The chat bubbles' library: read from a release of Habbo's HTML client or from a built bundle, and
/// built into the bundle the client draws them from. Whose styles they are and which are built is
/// the caller's.
/// </summary>
public static partial class ChatStyleLibrary
{
    /// <summary>The library the client loads its chat bubbles from (<c>asset.bundles.templates</c>).</summary>
    public const string LIBRARY = "habbo-free-flow-chat-com";

    public const string DEFINITIONS_FILE = "chat-style-definitions.json";

    /// <summary>The bitmaps every style the client draws has.</summary>
    public static readonly ImmutableArray<string> REQUIRED_BITMAPS =
    [
        "chat_bubble_base",
        "selector_preview",
    ];

    /// <summary>
    /// The pointer under a bubble. Most styles have one, but the client draws a style without it
    /// (<c>ChatStyleLibrary</c> asks for it by name, for a style that is not anonymous, and
    /// <c>ChatStyle.pointerTexture</c> may be none): Habbo ships such styles, the bubble alone.
    /// </summary>
    public const string POINTER_BITMAP = "chat_bubble_pointer";

    /// <summary>The bitmaps only some styles have, which the definitions list by name.</summary>
    public static readonly ImmutableArray<string> OPTIONAL_BITMAPS =
    [
        "chat_bubble_color",
        "icon",
        "chat_bubble_emblem",
        "chat_bubble_emblem_multiline",
    ];

    /// <summary>Every bitmap a style can have, in the client's order.</summary>
    public static readonly ImmutableArray<string> BITMAPS =
    [
        REQUIRED_BITMAPS[0],
        POINTER_BITMAP,
        .. REQUIRED_BITMAPS[1..],
        .. OPTIONAL_BITMAPS,
    ];

    /// <summary>The library in a release of the client.</summary>
    public const string CLIENT_LIBRARY = "generated/habbo-free-flow-chat-com.hab";

    /// <summary>
    /// What a style's flags can be, as the client's file names them; <c>staffOnly</c> is the
    /// hotel's own, which Habbo's file never has.
    /// </summary>
    public static readonly ImmutableArray<string> FLAGS =
    [
        "systemStyle",
        "purchasable",
        "hcOnly",
        "staffOverrideable",
        "allowHTML",
        "ambassadorOnly",
        "staffOnly",
        "notification",
    ];

    /// <summary>The longest name one of the library's other bitmaps is taken in under.</summary>
    public const int LIBRARY_BITMAP_NAME_LIMIT = 128;

    /// <summary>The normal bubble, which the client falls back to.</summary>
    public const int DEFAULT_STYLE_ID = 0;

    private const string STYLE_PREFIX = LIBRARY + "-style_";

    private static readonly JsonSerializerOptions JSON = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// The files of the bundle the client draws its chat bubbles from: every style's bitmaps and the
    /// library's others on one sheet, and the catalogue of the styles in the order given.
    /// <paramref name="library"/> names its bitmaps as the bundle holds them.
    /// </summary>
    public static Dictionary<string, byte[]> Build(
        IReadOnlyCollection<ChatStyle> styles,
        IEnumerable<(string Name, byte[] Data)> library
    )
    {
        var bitmaps = styles
            .SelectMany(style =>
                style.Bitmaps.Select(x => ($"{STYLE_PREFIX}{style.AssetId}_{x.Key}", x.Value))
            )
            .Concat(library)
            .ToList();
        var files = ClientLibraries.Atlas(LIBRARY, bitmaps);

        files[DEFINITIONS_FILE] = Json(
            new JsonObject
            {
                ["defaultId"] = DEFAULT_STYLE_ID,
                ["styles"] = new JsonArray([.. styles.Select(x => (JsonNode)Definition(x))]),
            }
        );

        return files;
    }

    /// <summary>A style's entry of the catalogue: only the flags that are on, and the bitmaps only some styles have.</summary>
    private static JsonObject Definition(ChatStyle style)
    {
        var flags = new JsonObject();

        foreach (var flag in FLAGS.Where(style.Flag))
            flags[flag] = true;

        return new JsonObject
        {
            ["id"] = style.Id,
            ["assetId"] = style.AssetId,
            ["flags"] = flags,
            ["regPoints"] = JsonNode.Parse(style.RegPoints),
            ["bitmaps"] = new JsonArray([
                .. OPTIONAL_BITMAPS.Where(style.Bitmaps.ContainsKey).Select(x => (JsonNode)x),
            ]),
        };
    }

    /// <summary>Whether a name can be a style's asset id.</summary>
    public static bool IsAssetId(string name) => AssetIdPattern().IsMatch(name);

    /// <summary>The client's chat styles, in <c>chatstyles_xml</c> order, and the library's other bitmaps.</summary>
    public static ChatStyles ReadClient(HabLibrary hab)
    {
        var xml = hab.GetXml("chatstyles_xml")
            ?? throw new ArgumentException("The chat library has no chatstyles_xml.");
        var styles = new List<ChatStyle>();

        foreach (Match match in StyleTagPattern().Matches(CommentPattern().Replace(xml, "")))
        {
            var attributes = match.Groups[1].Value;
            var assetId = Attribute(attributes, "assetId");

            if (assetId is null || Text(hab, $"style_{assetId}_regpoints") is not { } regPoints)
                continue;

            if (
                !int.TryParse(Attribute(attributes, "id"), out var id)
                || id < 0
                || !IsAssetId(assetId)
            )
                continue;

            var bitmaps = new Dictionary<string, byte[]>(StringComparer.Ordinal);

            foreach (var file in BITMAPS)
            {
                if (hab.GetBinary($"style_{assetId}_{file}") is { } png)
                    bitmaps[file] = png;
            }

            var flags = new JsonObject();

            foreach (var flag in FLAGS.Where(x => Attribute(attributes, x) == "true"))
                flags[flag] = true;

            styles.Add(
                new ChatStyle(
                    id,
                    assetId,
                    flags,
                    NormalizeRegPoints(RegPointsOf(regPoints).ToJsonString()),
                    bitmaps
                )
            );
        }

        // The library's own bitmaps: every picture but a style's, named as the bundle holds them.
        var library = new List<(string, byte[])>();

        foreach (
            var entry in hab.Entries.Where(x =>
                x.MimeType.StartsWith("image/", StringComparison.Ordinal)
            )
        )
        {
            var name = BitmapNamePattern().Replace(entry.Name, "");

            if (name.StartsWith("style_", StringComparison.Ordinal))
                continue;

            library.Add(($"{LIBRARY}-{name}", hab.Get(entry)));
        }

        return new ChatStyles(styles, [.. library.DistinctBy(x => x.Item1)]);
    }

    /// <summary>
    /// A style's regpoints file as <c>ChatStyleLibrary</c> reads it - only the keys the file has, in
    /// the order the Studio gives them - with <c>scale9</c> from <c>9sliceXY</c>/<c>9sliceWH</c>.
    /// </summary>
    public static JsonObject RegPointsOf(string text)
    {
        static int? Int(string? value) => value is null ? null : ParseInt(value);

        var xy = ConfigCsv(text, "9sliceXY") ?? ["0", "0"];
        var wh = ConfigCsv(text, "9sliceWH") ?? ["0", "0"];
        var output = new JsonObject
        {
            ["scale9"] = Rect(
                xy.ElementAtOrDefault(0),
                xy.ElementAtOrDefault(1),
                wh.ElementAtOrDefault(0),
                wh.ElementAtOrDefault(1)
            ),
        };

        foreach (var key in new[] { "faceXY", "colorXY", "emblemXY", "emblemMultilineXY" })
        {
            if (
                Values(key) is { } found
                && Int(found.ElementAtOrDefault(0)) is { } x
                && Int(found.ElementAtOrDefault(1)) is { } y
            )
                output[key] = new JsonObject { ["x"] = x, ["y"] = y };
        }

        foreach (var key in new[] { "textFieldMargins", "overlapRect" })
        {
            if (
                Values(key) is { } found
                && Rect(
                    found.ElementAtOrDefault(0),
                    found.ElementAtOrDefault(1),
                    found.ElementAtOrDefault(2),
                    found.ElementAtOrDefault(3)
                )
                    is { } rect
            )
                output[key] = rect;
        }

        foreach (var key in new[] { "pointerY", "fontSize" })
        {
            if (Values(key) is { } found && Int(found[0]) is { } value)
                output[key] = value;
        }

        foreach (
            var key in new[]
            {
                "textColorRGB",
                "linkColorRGB",
                "linkHoverColorRGB",
                "linkActiveColorRGB",
            }
        )
        {
            if (Values(key) is { } found && FlashInt(found[0]) is { } value)
                output[key] = value;
        }

        foreach (var key in new[] { "anonymous", "usePixelPerfectNineSlice" })
        {
            if (Values(key) is { } found)
                output[key] = found[0] == "true";
        }

        if (
            Values("pointerXMargins") is { } margins
            && margins.Select(Int).ToList() is var ints
            && ints.All(x => x is not null)
        )
            output["pointerXMargins"] = new JsonArray([.. ints.Select(x => (JsonNode)x!.Value)]);

        if (Values("fontFace") is { } face)
            output["fontFace"] = face[0];

        return output;

        string[]? Values(string key) =>
            text.Contains(key, StringComparison.Ordinal) ? ConfigCsv(text, key) : null;

        JsonObject? Rect(string? x, string? y, string? width, string? height) =>
            Int(x) is { } rx && Int(y) is { } ry && Int(width) is { } rw && Int(height) is { } rh
                ? new JsonObject
                {
                    ["x"] = rx,
                    ["y"] = ry,
                    ["width"] = rw,
                    ["height"] = rh,
                }
                : null;
    }

    /// <summary>
    /// <c>getConfigCSV</c>: the first occurrence of the key anywhere in the text, and what follows its
    /// <c>=</c> (one space skipped) to the end of the line, split at commas.
    /// </summary>
    private static string[]? ConfigCsv(string text, string key)
    {
        var at = text.IndexOf(key, StringComparison.Ordinal);

        if (at < 0)
            return null;

        var equals = text.IndexOf('=', at);

        if (equals < 0)
            return null;

        var end = text.IndexOf("\r\n", equals, StringComparison.Ordinal);

        if (end < 0)
            end = text.IndexOf('\n', equals);

        if (end < 0)
            end = text.Length;

        var start = equals + (equals + 1 < text.Length && text[equals + 1] == ' ' ? 2 : 1);

        return start > end ? [""] : text[start..end].Split(',');
    }

    /// <summary>A Flash colour: hexadecimal after <c>0x</c>, else decimal.</summary>
    private static int? FlashInt(string value)
    {
        var trimmed = value.Trim();

        return trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? ParseInt(trimmed[2..], 16)
            : ParseInt(trimmed);
    }

    /// <summary>JavaScript's <c>parseInt</c>: leading space and a sign, then the digits there are; null for none.</summary>
    private static int? ParseInt(string text, int radix = 10)
    {
        var span = text.AsSpan().TrimStart();
        var negative = span.Length > 0 && span[0] == '-';

        if (span.Length > 0 && span[0] is '-' or '+')
            span = span[1..];

        if (radix == 10 && span.Length > 1 && span[0] == '0' && span[1] is 'x' or 'X')
        {
            radix = 16;
            span = span[2..];
        }

        long value = 0;
        var digits = 0;

        foreach (var c in span)
        {
            var digit = c switch
            {
                >= '0' and <= '9' => c - '0',
                >= 'a' and <= 'z' => c - 'a' + 10,
                >= 'A' and <= 'Z' => c - 'A' + 10,
                _ => 99,
            };

            if (digit >= radix || value > int.MaxValue)
                break;

            value = (value * radix) + digit;
            digits++;
        }

        return digits == 0 ? null : (int)(negative ? -value : value);
    }

    private static string? Text(HabLibrary hab, string name) =>
        hab.GetBinary(name) is { } data ? Encoding.UTF8.GetString(data) : null;

    private static string? Attribute(string attributes, string name)
    {
        var match = Regex.Match(attributes, $@"(?:^|\s){Regex.Escape(name)}\s*=\s*""([^""]*)""");

        return match.Success ? match.Groups[1].Value : null;
    }

    [GeneratedRegex(@"<style\s([^>]*?)/>")]
    private static partial Regex StyleTagPattern();

    [GeneratedRegex("<!--[\\s\\S]*?-->")]
    private static partial Regex CommentPattern();

    [GeneratedRegex("_(png|gif|jpe?g)$")]
    private static partial Regex BitmapNamePattern();

    /// <summary>
    /// Reg points as the client reads them (<c>ChatStyleRegPoints</c>), written compactly: the
    /// nine-slice and the text's margins, and any of the others by their kind. A key the client
    /// doesn't read, or a value of the wrong kind, is refused.
    /// </summary>
    public static string NormalizeRegPoints(string json)
    {
        JsonObject points;

        try
        {
            points =
                JsonNode.Parse(json) as JsonObject
                ?? throw new ArgumentException("Reg points are a JSON object.");
        }
        catch (JsonException ex)
        {
            throw new ArgumentException($"The reg points are not JSON: {ex.Message}", ex);
        }

        var normalized = new JsonObject();

        foreach (var (key, value) in points)
        {
            if (value is null)
                continue;

            normalized[key] = RegPointKinds.TryGetValue(key, out var kind)
                ? kind switch
                {
                    RegPointKind.Rect => Rect(key, value),
                    RegPointKind.Point => Point(key, value),
                    RegPointKind.Int => Int(key, value),
                    RegPointKind.Ints => new JsonArray([
                        .. (value as JsonArray ?? throw Wrong(key, "a list of numbers")).Select(x =>
                            (JsonNode)Int(key, x!)
                        ),
                    ]),
                    RegPointKind.Bool => value is JsonValue flag
                    && flag.TryGetValue<bool>(out var on)
                        ? JsonValue.Create(on)
                        : throw Wrong(key, "true or false"),
                    _ => value is JsonValue text
                    && text.TryGetValue<string>(out var words)
                    && words.Length <= 64
                        ? JsonValue.Create(words)
                        : throw Wrong(key, "a text of 64 at most"),
                }
                : throw new ArgumentException($"{key} is not a reg point the client reads.");
        }

        foreach (var required in (string[])["scale9", "textFieldMargins"])
            if (!normalized.ContainsKey(required))
                throw new ArgumentException($"A chat style's reg points need {required}.");

        return normalized.ToJsonString(JSON);
    }

    private static JsonObject Rect(string key, JsonNode value) =>
        value is JsonObject rect
            ? new JsonObject
            {
                ["x"] = Int(key, rect["x"]),
                ["y"] = Int(key, rect["y"]),
                ["width"] = Int(key, rect["width"]),
                ["height"] = Int(key, rect["height"]),
            }
            : throw Wrong(key, "a rectangle (x, y, width, height)");

    private static JsonObject Point(string key, JsonNode value) =>
        value is JsonObject point
            ? new JsonObject { ["x"] = Int(key, point["x"]), ["y"] = Int(key, point["y"]) }
            : throw Wrong(key, "a point (x, y)");

    private static JsonValue Int(string key, JsonNode? value) =>
        value is JsonValue number && number.TryGetValue<double>(out var x) && x == Math.Floor(x)
            ? JsonValue.Create((long)x)
            : throw Wrong(key, "whole numbers");

    private static ArgumentException Wrong(string key, string what) =>
        new($"{key} must be {what}.");

    private enum RegPointKind
    {
        Rect,
        Point,
        Int,
        Ints,
        Bool,
        Text,
    }

    private static readonly Dictionary<string, RegPointKind> RegPointKinds = new(
        StringComparer.Ordinal
    )
    {
        ["scale9"] = RegPointKind.Rect,
        ["textFieldMargins"] = RegPointKind.Rect,
        ["overlapRect"] = RegPointKind.Rect,
        ["faceXY"] = RegPointKind.Point,
        ["colorXY"] = RegPointKind.Point,
        ["emblemXY"] = RegPointKind.Point,
        ["emblemMultilineXY"] = RegPointKind.Point,
        ["pointerY"] = RegPointKind.Int,
        ["textColorRGB"] = RegPointKind.Int,
        ["fontSize"] = RegPointKind.Int,
        ["linkColorRGB"] = RegPointKind.Int,
        ["linkHoverColorRGB"] = RegPointKind.Int,
        ["linkActiveColorRGB"] = RegPointKind.Int,
        ["pointerXMargins"] = RegPointKind.Ints,
        ["anonymous"] = RegPointKind.Bool,
        ["usePixelPerfectNineSlice"] = RegPointKind.Bool,
        ["fontFace"] = RegPointKind.Text,
    };

    /// <summary>Whether a file is the library as a built bundle: one with the catalogue of its styles.</summary>
    public static bool IsBundle(byte[] data)
    {
        try
        {
            return NitroBundle.IsNitro(data)
                && NitroBundle.Read(data).Files.ContainsKey(DEFINITIONS_FILE);
        }
        catch (AssetFormatException)
        {
            // Not a bundle at all: whoever reads it as one says what is wrong with it.
            return false;
        }
    }

    /// <summary>
    /// A habbo-free-flow-chat-com bundle read back: each style its definitions name, with its reg
    /// points and its bitmaps cut from the sheet (put back to their own size where the packer
    /// trimmed them), and the library's other bitmaps.
    /// </summary>
    public static ChatStyles ReadBundle(byte[] data)
    {
        NitroBundle bundle;

        try
        {
            bundle = NitroBundle.Read(data);
        }
        catch (AssetFormatException ex)
        {
            throw new ArgumentException($"The file is not a .nitro bundle: {ex.Message}", ex);
        }

        JsonNode? Read(string name) =>
            bundle.Files.TryGetValue(name, out var file) ? JsonNode.Parse(file) : null;

        var definitions =
            Read(DEFINITIONS_FILE)?["styles"] as JsonArray
            ?? throw new ArgumentException(
                $"The bundle has no {DEFINITIONS_FILE}: it is not the chat styles' {LIBRARY}."
            );
        var sheetName = bundle.Files.Keys.FirstOrDefault(x =>
            x.EndsWith("_spritesheet.json", StringComparison.Ordinal)
        );
        var frames = (sheetName is null ? null : Read(sheetName)?["frames"] as JsonObject)
            ?? throw new ArgumentException("The bundle has no spritesheet.");
        var imageName = Read(sheetName!)?["meta"]?["image"]?.GetValue<string>()
            ?? sheetName![..^"_spritesheet.json".Length] + ".png";
        var sheet = bundle.Files.TryGetValue(imageName, out var png)
            ? RgbaImage.Decode(png)
            : throw new ArgumentException($"The bundle has no {imageName}.");
        var cut = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        foreach (var (name, node) in frames)
        {
            if (node is not JsonObject frame || frame["rotated"]?.GetValue<bool>() == true)
                continue;

            var rect = frame["frame"]!;
            var source = frame["spriteSourceSize"];
            var size = frame["sourceSize"];
            var w = rect["w"]!.GetValue<int>();
            var h = rect["h"]!.GetValue<int>();

            cut[name] = sheet
                .Crop(
                    rect["x"]!.GetValue<int>(),
                    rect["y"]!.GetValue<int>(),
                    w,
                    h,
                    size?["w"]?.GetValue<int>() ?? w,
                    size?["h"]?.GetValue<int>() ?? h,
                    source?["x"]?.GetValue<int>() ?? 0,
                    source?["y"]?.GetValue<int>() ?? 0
                )
                .EncodePng();
        }

        var styles = new List<ChatStyle>();
        var claimed = new HashSet<string>(StringComparer.Ordinal);

        foreach (var node in definitions.OfType<JsonObject>())
        {
            var id = node["id"]?.GetValue<int>();
            var assetId = node["assetId"]?.GetValue<string>();

            if (id is not >= 0 || assetId is null || !IsAssetId(assetId))
                continue;

            var bitmaps = new Dictionary<string, byte[]>(StringComparer.Ordinal);

            foreach (var file in BITMAPS)
            {
                var name = $"{STYLE_PREFIX}{assetId}_{file}";

                if (cut.TryGetValue(name, out var bitmap))
                {
                    bitmaps[file] = bitmap;
                    claimed.Add(name);
                }
            }

            styles.Add(
                new ChatStyle(
                    id.Value,
                    assetId,
                    node["flags"] as JsonObject ?? [],
                    NormalizeRegPoints(node["regPoints"]?.ToJsonString() ?? "{}"),
                    bitmaps
                )
            );
        }

        return new ChatStyles(
            styles,
            [
                .. cut.Where(x =>
                        !claimed.Contains(x.Key)
                        && !x.Key.StartsWith(STYLE_PREFIX, StringComparison.Ordinal)
                        && x.Key.Length <= LIBRARY_BITMAP_NAME_LIMIT
                    )
                    .Select(x => (x.Key, x.Value)),
            ]
        );
    }

    private static byte[] Json(JsonNode node) => Encoding.UTF8.GetBytes(node.ToJsonString(JSON));

    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}$")]
    private static partial Regex AssetIdPattern();
}
