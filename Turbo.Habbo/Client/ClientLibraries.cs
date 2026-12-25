using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Turbo.Assets;
using Turbo.Assets.Conversion;
using Turbo.Assets.Hab;
using Turbo.Habbo.Files;

namespace Turbo.Habbo.Client;

/// <summary>
/// The files of the bundles made from the libraries of Habbo's HTML client that are not converted
/// as they are: the avatar renderer's additions and tables, the client's embedded texts and the
/// Variable FX. Nothing here is kept: what holds the bundles writes them.
/// </summary>
public static partial class ClientLibraries
{
    public const string AVATAR = "habbo-avatar-render-lib";
    public const string VISUALIZATION = "habbo-room-object-visualization-lib";
    public const string LOCALIZATION = "habbo-localization-com";
    public const string CHAT = "habbo-free-flow-chat-com";
    public const string VARIABLE_FX_TABLES = "variable-fx-tables.json";

    private const string VARIABLE_FX_PREFIX = "variablefx_";

    /// <summary>The built-in animations, by their asset in the avatar render library.</summary>
    private static readonly string[] BUILT_IN_ANIMATIONS = ["dance_sixseven_animation"];

    /// <summary>The action offsets, by action and their asset in the avatar render library.</summary>
    private static readonly (string Action, string Asset)[] ACTION_OFFSETS =
    [
        ("lay", "action_offset_lay"),
        ("swim", "action_offset_swim"),
    ];

    private static readonly JsonSerializerOptions JSON = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// The avatar render library's bundle: its avatar additions (<c>user_typing_png</c> as
    /// <c>avatar_addition_user_typing</c>) and the tables. Its <c>h_std_*</c> bitmaps are a default
    /// figure's parts, which the figure libraries carry.
    /// </summary>
    public static Dictionary<string, byte[]> AvatarRender(HabLibrary hab, string? actions)
    {
        var additions = hab
            .Entries.Where(x =>
                x.MimeType == "image/png" && x.Name.EndsWith("_png", StringComparison.Ordinal)
            )
            .Select(x => ($"avatar_addition_{x.Name[..^4]}", hab.Get(x)))
            .ToList();
        var files =
            additions.Count > 0
                ? Atlas(AVATAR, additions)
                : new Dictionary<string, byte[]>(StringComparer.Ordinal)
                {
                    [$"{AVATAR}.json"] = Json(new JsonObject { ["type"] = AVATAR }),
                };

        string Xml(string name) =>
            hab.GetXml(name)
            ?? throw new FormatException($"The avatar render library has no {name}.");

        files["geometry.json"] = Json(AvatarTablesMapper.Geometry(Xml("HabboAvatarGeometry")));
        files["part-sets.json"] = Json(AvatarTablesMapper.PartSets(Xml("HabboAvatarPartSets")));
        files["figure-data.json"] = FigureDataFile.Write(
            FigureDataFile.Parse(Encoding.UTF8.GetBytes(Xml("HabboAvatarFigure")))
        );
        files["built-in-animations.json"] = Json(
            new JsonArray([
                .. BUILT_IN_ANIMATIONS.Select(x =>
                    (JsonNode)AvatarTablesMapper.BuiltInAnimation(Xml(x))
                ),
            ])
        );
        files["action-offsets.json"] = Json(
            new JsonArray([
                .. ACTION_OFFSETS.Select(x =>
                    (JsonNode)AvatarTablesMapper.ActionOffsets(x.Action, Xml(x.Asset))
                ),
            ])
        );

        if (actions is not null)
            files["actions.json"] = Json(AvatarTablesMapper.Actions(actions));

        if (hab.GetXml("HabboAvatarAnimation") is { } animations)
            files["animations.json"] = Json(AvatarTablesMapper.Animations(animations));

        return files;
    }

    /// <summary>
    /// The localization library's bundle: the client's embedded texts as nitro-studio reads them
    /// (<c>clientLocalizations</c>) - <c>default_localizations</c> with each language's
    /// <c>default_localizations_&lt;lang&gt;</c> over it - one <c>DefaultLocalizations_&lt;lang&gt;.json</c>
    /// per language. <c>development_localizations</c> is there too, but Flash never loads it.
    /// </summary>
    public static Dictionary<string, byte[]> Localization(HabLibrary hab)
    {
        var texts = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

        foreach (var entry in hab.Entries)
        {
            var match = LocalizationEntryPattern().Match(entry.Name);

            if (match.Success)
                texts[match.Groups[1].Value] = LocalizationTexts(
                    Encoding.UTF8.GetString(hab.Get(entry))
                );
        }

        if (!texts.TryGetValue(string.Empty, out var @base))
            throw new FormatException("The localization library has no default_localizations.");

        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [$"{LOCALIZATION}.json"] = Json(
                new JsonObject { ["type"] = LOCALIZATION, ["assets"] = new JsonArray() }
            ),
        };

        foreach (
            var (language, own) in texts
                .Where(x => x.Key.Length > 0)
                .OrderBy(x => x.Key, StringComparer.Ordinal)
        )
        {
            var merged = new JsonObject();

            foreach (var (key, value) in @base)
                merged[key] = value;

            foreach (var (key, value) in own)
                merged[key] = value;

            files[$"DefaultLocalizations_{language}.json"] = Json(merged);
        }

        return files;
    }

    /// <summary>
    /// Flash's <c>CoreLocalizationManager.parseLocalizationData</c>: one <c>key=value</c> a line, a
    /// <c>#</c> line a comment, the key ending at the first <c>=</c>, both sides trimmed, a literal
    /// <c>\n</c> a line break, and an empty value not kept.
    /// </summary>
    public static Dictionary<string, string> LocalizationTexts(string data)
    {
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var line in LineSeparatorPattern().Split(data))
        {
            if (line.StartsWith('#'))
                continue;

            var separator = line.IndexOf('=');

            if (separator <= 0)
                continue;

            var key = line[..separator].Trim();
            var value = line[(separator + 1)..]
                .Trim()
                .Replace("\\n", "\n", StringComparison.Ordinal);

            if (key.Length > 0 && value.Length > 0)
                texts[key] = value;
        }

        return texts;
    }

    /// <summary>The room object visualization library's bundle: its Variable FX bitmaps and their tables.</summary>
    public static Dictionary<string, byte[]> Visualization(HabLibrary hab)
    {
        var bitmaps = hab
            .Entries.Where(x =>
                x.MimeType == "image/png"
                && x.Name.StartsWith(VARIABLE_FX_PREFIX, StringComparison.Ordinal)
            )
            .Select(x => (x.Name, hab.Get(x)))
            .ToList();

        if (bitmaps.Count == 0)
            throw new FormatException(
                "The room object visualization library has no Variable FX bitmaps."
            );

        var icons = new JsonObject();

        foreach (
            Match match in IconPattern()
                .Matches(Uncommented(hab.GetXml("variablefx_icon_metadata")))
        )
            icons[match.Groups[1].Value] = new JsonObject
            {
                ["x"] = int.Parse(match.Groups[2].Value),
                ["y"] = int.Parse(match.Groups[3].Value),
            };

        var renderers = new JsonArray([
            .. RendererPattern()
                .Matches(Uncommented(hab.GetXml("variablefx_renderer_mapping")))
                .Select(match =>
                    (JsonNode)
                        new JsonObject
                        {
                            ["id"] = int.Parse(match.Groups[1].Value),
                            ["name"] = match.Groups[2].Value,
                            ["rendererClass"] = match.Groups[3].Value,
                        }
                ),
        ]);
        var files = Atlas(VISUALIZATION, bitmaps);

        files[VARIABLE_FX_TABLES] = Json(
            new JsonObject { ["icons"] = icons, ["renderers"] = renderers }
        );

        return files;
    }

    /// <summary>
    /// One atlas bundle, as the Studio's <c>atlasBundle</c> writes it: the bitmaps on one sheet named
    /// after the library, untrimmed - the renderer places each by its own edges - and the asset data
    /// naming each.
    /// </summary>
    public static Dictionary<string, byte[]> Atlas(
        string library,
        List<(string Name, byte[] Png)> bitmaps
    )
    {
        var images = new ImageBundle();

        foreach (var (name, png) in bitmaps)
        {
            images.Images[name] = RgbaImage.Decode(png);
            images.Reference(name);
        }

        var sheet = SpriteSheetPacker.Pack(images, library, trim: false)
            ?? throw new FormatException($"The bitmaps of {library} could not be packed.");

        return new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [$"{library}.json"] = Json(
                new JsonObject
                {
                    ["type"] = library,
                    ["assets"] = new JsonArray([
                        .. images
                            .Referenced.Order(StringComparer.Ordinal)
                            .Select(name => (JsonNode)new JsonObject { ["name"] = name }),
                    ]),
                }
            ),
            [$"{library}_spritesheet.json"] = Json(sheet.Frames),
            [$"{library}.png"] = sheet.Sheet.EncodePng(),
        };
    }

    private static string Uncommented(string? xml) =>
        CommentPattern().Replace(xml ?? string.Empty, "");

    internal static byte[] Json(JsonNode node) => JsonSerializer.SerializeToUtf8Bytes(node, JSON);

    [GeneratedRegex(@"<icon\s+name=""([^""]+)""\s+x=""(-?\d+)""\s+y=""(-?\d+)""")]
    private static partial Regex IconPattern();

    [GeneratedRegex(@"<renderer\s+id=""(\d+)""\s+name=""([^""]+)""\s+rendererClass=""([^""]+)""")]
    private static partial Regex RendererPattern();

    [GeneratedRegex("<!--[\\s\\S]*?-->")]
    private static partial Regex CommentPattern();

    [GeneratedRegex("^default_localizations(?:_([a-z]{2}))?$")]
    private static partial Regex LocalizationEntryPattern();

    [GeneratedRegex(@"\n\r+|\n+|\r+")]
    private static partial Regex LineSeparatorPattern();
}
