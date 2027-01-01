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
/// as they are: the avatar renderer's additions and tables, the client's embedded texts, its own
/// sounds and the Variable FX. Nothing here is kept: what holds the bundles writes them.
/// </summary>
public static partial class ClientLibraries
{
    public const string AVATAR = "habbo-avatar-render-lib";
    public const string VISUALIZATION = "habbo-room-object-visualization-lib";
    public const string LOCALIZATION = "habbo-localization-com";
    public const string SOUNDS = "habbo-sound-manager-flash10-com";
    public const string CHAT = "habbo-free-flow-chat-com";
    public const string VARIABLE_FX_TABLES = "variable-fx-tables.json";

    private const string VARIABLE_FX_PREFIX = "variablefx_";
    private const string SOUND_TYPE = "sound/mp3";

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
    /// The avatar render library's bundle: its avatar additions and the tables, with the
    /// <paramref name="actions"/> of Habbo's <c>HabboAvatarActions.xml</c> when they are given.
    /// <paramref name="movedEffects"/> is the hotel's number for each of Habbo's effects that has
    /// another than Habbo's, and <paramref name="movedCarried"/> the same for the parts hand items
    /// are drawn from: the actions table is written in the hotel's numbers.
    /// </summary>
    public static Dictionary<string, byte[]> AvatarRender(
        HabLibrary hab,
        string? actions,
        IReadOnlyDictionary<int, int>? movedEffects = null,
        IReadOnlyDictionary<int, int>? movedCarried = null
    )
    {
        var tables = AvatarTables(hab);

        if (actions is not null)
            tables["actions.json"] = AvatarTablesMapper.Actions(
                actions,
                movedEffects,
                movedCarried
            );

        if (hab.GetXml("HabboAvatarAnimation") is { } animations)
            tables["animations.json"] = AvatarTablesMapper.Animations(animations);

        return AvatarRender(AvatarAdditions(hab), tables);
    }

    /// <summary>
    /// The avatar render library's bundle of these additions, on one sheet, and these tables, by file
    /// name (<c>geometry.json</c>).
    /// </summary>
    public static Dictionary<string, byte[]> AvatarRender(
        List<(string Name, byte[] Png)> additions,
        IReadOnlyDictionary<string, JsonNode> tables
    )
    {
        var files =
            additions.Count > 0
                ? Atlas(AVATAR, additions)
                : new Dictionary<string, byte[]>(StringComparer.Ordinal)
                {
                    [$"{AVATAR}.json"] = Json(new JsonObject { ["type"] = AVATAR }),
                };

        foreach (var (file, table) in tables)
            files[file] = Json(table);

        return files;
    }

    /// <summary>
    /// The avatar additions of the avatar render library, as the renderer names them
    /// (<c>user_typing_png</c> as <c>avatar_addition_user_typing</c>). Its <c>h_std_*</c> bitmaps are a
    /// default figure's parts, which the figure libraries carry.
    /// </summary>
    public static List<(string Name, byte[] Png)> AvatarAdditions(HabLibrary hab) =>
        [
            .. hab
                .Entries.Where(x =>
                    x.MimeType == "image/png" && x.Name.EndsWith("_png", StringComparison.Ordinal)
                )
                .Select(x => ($"avatar_addition_{x.Name[..^4]}", hab.Get(x))),
        ];

    /// <summary>
    /// The tables the avatar renderer starts from, by the file each is in the bundle:
    /// <c>geometry.json</c>, <c>part-sets.json</c>, <c>figure-data.json</c> (the placeholder figure),
    /// <c>built-in-animations.json</c> and <c>action-offsets.json</c>.
    /// </summary>
    public static Dictionary<string, JsonNode> AvatarTables(HabLibrary hab)
    {
        string Xml(string name) =>
            hab.GetXml(name)
            ?? throw new FormatException($"The avatar render library has no {name}.");

        return new Dictionary<string, JsonNode>(StringComparer.Ordinal)
        {
            ["geometry.json"] = AvatarTablesMapper.Geometry(Xml("HabboAvatarGeometry")),
            ["part-sets.json"] = AvatarTablesMapper.PartSets(Xml("HabboAvatarPartSets")),
            ["figure-data.json"] = JsonNode.Parse(
                FigureDataFile.Write(
                    FigureDataFile.Parse(Encoding.UTF8.GetBytes(Xml("HabboAvatarFigure")))
                )
            )!,
            ["built-in-animations.json"] = new JsonArray([
                .. BUILT_IN_ANIMATIONS.Select(x =>
                    (JsonNode)AvatarTablesMapper.BuiltInAnimation(Xml(x))
                ),
            ]),
            ["action-offsets.json"] = new JsonArray([
                .. ACTION_OFFSETS.Select(x =>
                    (JsonNode)AvatarTablesMapper.ActionOffsets(x.Action, Xml(x.Asset))
                ),
            ]),
        };
    }

    /// <summary>The localization library's bundle: the client's embedded texts (<see cref="Texts"/>).</summary>
    public static Dictionary<string, byte[]> Localization(HabLibrary hab) =>
        Localization(Texts(hab));

    /// <summary>The localization library's bundle of these texts, by language: one <c>DefaultLocalizations_&lt;lang&gt;.json</c> each.</summary>
    public static Dictionary<string, byte[]> Localization(
        IReadOnlyDictionary<string, JsonObject> languages
    )
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [$"{LOCALIZATION}.json"] = Json(
                new JsonObject { ["type"] = LOCALIZATION, ["assets"] = new JsonArray() }
            ),
        };

        foreach (var (language, texts) in languages.OrderBy(x => x.Key, StringComparer.Ordinal))
            files[$"DefaultLocalizations_{language}.json"] = Json(texts);

        return files;
    }

    /// <summary>
    /// The sound library's bundle: the client's own sounds (the UI's, the games' and the cuckoo
    /// clock's) as the library has them, each <c>&lt;asset&gt;.mp3</c>, the name the client plays it by.
    /// </summary>
    public static Dictionary<string, byte[]> Sounds(HabLibrary hab)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [$"{SOUNDS}.json"] = Json(
                new JsonObject { ["type"] = SOUNDS, ["assets"] = new JsonArray() }
            ),
        };
        var sounds = hab
            .Entries.Where(x => x.MimeType == SOUND_TYPE)
            .OrderBy(x => x.Name, StringComparer.Ordinal)
            .ToList();

        if (sounds.Count == 0)
            throw new FormatException("The sound library has no sounds.");

        foreach (var sound in sounds)
            files[$"{sound.Name}.mp3"] = hab.Get(sound);

        return files;
    }

    /// <summary>
    /// The client's embedded texts by language: <c>default_localizations</c> with the language's
    /// <c>default_localizations_&lt;lang&gt;</c> over it. <c>development_localizations</c> is there
    /// too, but Flash never loads it.
    /// </summary>
    public static Dictionary<string, JsonObject> Texts(HabLibrary hab)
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

        var languages = new Dictionary<string, JsonObject>(StringComparer.Ordinal);

        foreach (var (language, own) in texts.Where(x => x.Key.Length > 0))
        {
            var merged = new JsonObject();

            foreach (var (key, value) in @base)
                merged[key] = value;

            foreach (var (key, value) in own)
                merged[key] = value;

            languages[language] = merged;
        }

        return languages;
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

    /// <summary>The room object visualization library's bundle: its bitmaps and the Variable FX tables.</summary>
    public static Dictionary<string, byte[]> Visualization(HabLibrary hab)
    {
        var bitmaps = VisualizationBitmaps(hab);

        if (!bitmaps.Exists(x => IsVariableFx(x.Name)))
            throw new FormatException(
                "The room object visualization library has no Variable FX bitmaps."
            );

        return Visualization(bitmaps, VariableFxTables(hab));
    }

    /// <summary>The room object visualization library's bundle of these bitmaps, on one sheet, and these tables. There is at least one bitmap.</summary>
    public static Dictionary<string, byte[]> Visualization(
        List<(string Name, byte[] Png)> bitmaps,
        JsonObject tables
    )
    {
        var files = Atlas(VISUALIZATION, bitmaps);

        files[VARIABLE_FX_TABLES] = Json(tables);

        return files;
    }

    /// <summary>
    /// Every bitmap of the room object visualization library: the Variable FX's under its own names,
    /// which the renderer asks for them by, and the others (the snowballs, the pet's experience
    /// bubble) named as any other library's (<see cref="ClientTemplates.AssetName"/>).
    /// </summary>
    public static List<(string Name, byte[] Png)> VisualizationBitmaps(HabLibrary hab) =>
        [
            .. hab
                .Entries.Where(x => x.MimeType == "image/png")
                .Select(x =>
                    (
                        IsVariableFx(x.Name)
                            ? x.Name
                            : ClientTemplates.AssetName(VISUALIZATION, x.Name),
                        hab.Get(x)
                    )
                ),
        ];

    private static bool IsVariableFx(string name) =>
        name.StartsWith(VARIABLE_FX_PREFIX, StringComparison.Ordinal);

    /// <summary>The Variable FX tables of the room object visualization library: each icon's offset (<c>icons</c>) and the renderer mapping (<c>renderers</c>).</summary>
    public static JsonObject VariableFxTables(HabLibrary hab)
    {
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

        return new JsonObject { ["icons"] = icons, ["renderers"] = renderers };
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
