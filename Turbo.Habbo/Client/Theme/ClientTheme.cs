using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Turbo.Assets;
using Turbo.Assets.Conversion;
using Turbo.Assets.Hab;

namespace Turbo.Habbo.Client.Theme;

/// <summary>
/// What the UI theme adds to the window manager library's bundle: <see cref="ClientTheme.SHEET"/>,
/// <see cref="ClientTheme.SPRITESHEET"/> and <see cref="ClientTheme.VARIANTS"/> by file name, and the
/// sprites' asset names (<c>theme-...</c>), sorted, which go into the bundle's
/// <c>habbo-window-manager-com.json</c> <c>assets</c> after the library's own. <c>LeftOut</c> names
/// the library's rows the theme has no variant for, each with why.
/// </summary>
public sealed record ClientThemeFiles(
    IReadOnlyDictionary<string, byte[]> Files,
    IReadOnlyList<string> AssetNames,
    IReadOnlyList<string> LeftOut
);

/// <summary>
/// A UI theme before it is packed: what <c>theme-variants.json</c> holds, its sprites by asset name
/// (<c>theme-...</c>), and the library's rows it has no variant for, each with why.
/// </summary>
public sealed record ClientThemeSource(
    JsonObject Variants,
    IReadOnlyDictionary<string, RgbaImage> Sprites,
    IReadOnlyList<string> LeftOut
);

/// <summary>
/// The UI theme nitro-react draws its chrome with, built from a release of Habbo's HTML client: from
/// its window manager library alone.
/// <para>
/// Every row of the library's element description that a theme component draws is a variant, built
/// from the row, its window layout and its skin (<see cref="ThemeVariants"/>, <see cref="SkinArt"/>),
/// and the icon set is added; a
/// bitmap cut in several places is kept once, under the first name in order, and every texture key
/// naming a copy renamed to it. The sprites are packed into <c>theme.png</c> with each edge extruded
/// into a gutter (<see cref="ThemeSheetPacker"/>), <c>theme_spritesheet.json</c> names their rects,
/// and <c>theme-variants.json</c> holds the variants, what each cascades to its children and the
/// icon set's rects. nitro-react's <c>preloadThemeAssets</c> reads them out of the bundle, a sprite
/// <c>theme-&lt;x&gt;</c> being the texture key <c>&lt;x&gt;-src</c>.
/// </para>
/// </summary>
public static class ClientTheme
{
    public const string SHEET = "theme.png";
    public const string SPRITESHEET = "theme_spritesheet.json";
    public const string VARIANTS = "theme-variants.json";

    /// <summary>What every sprite's asset name starts with.</summary>
    public const string ASSET_PREFIX = "theme-";

    /// <summary>What the sheet and its manifest are named after.</summary>
    private const string SHEET_NAME = "theme";

    private static readonly JsonSerializerOptions JSON = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// The theme a window manager library draws, as the files its bundle holds; null when it yields no
    /// sprite. Throws a <see cref="FormatException"/> for a library it cannot read (no element
    /// description, a bitmap that is not an image).
    /// </summary>
    public static ClientThemeFiles? Build(HabLibrary windowManager) =>
        Read(windowManager) is { } theme ? Pack(theme) : null;

    /// <summary>
    /// The theme a window manager library draws, before it is packed: its variants, and its sprites
    /// each once. What changes a theme - a sprite, a variant - changes it here, and packs it. Null
    /// when the library yields no sprite. Throws as <see cref="Build"/> does.
    /// </summary>
    public static ClientThemeSource? Read(HabLibrary windowManager)
    {
        try
        {
            var library = new ThemeLibrary(windowManager);
            var (file, sprites, leftOut) = ThemeVariants.Build(library);

            if (ThemeVariants.IconSet(library) is { } iconSet)
            {
                sprites[ThemeVariants.ICON_SET_ASSET] = iconSet.Image;
                file["icons"] = iconSet.Icons;
            }

            var (variants, unique) = Dedupe(file, sprites);

            if (unique.Count == 0)
                return null;

            // The texture keys drawn from another sprite: the client's theme names none.
            variants["textures"] = new JsonObject();

            return new ClientThemeSource(variants, unique, leftOut);
        }
        catch (AssetFormatException ex)
        {
            throw new FormatException(
                $"The window manager library's theme could not be built: {ex.Message}",
                ex
            );
        }
    }

    /// <summary>A theme's variants and sprites as the files its bundle holds; it has at least one sprite.</summary>
    public static ClientThemeFiles Pack(ClientThemeSource theme)
    {
        var (sheet, spritesheet) = ThemeSheetPacker.Pack(SHEET_NAME, theme.Sprites);

        return new ClientThemeFiles(
            new Dictionary<string, byte[]>
            {
                [SHEET] = sheet.EncodePng(),
                [SPRITESHEET] = Encode(spritesheet),
                [VARIANTS] = Encode(theme.Variants),
            },
            theme.Sprites.Keys.Order(StringComparer.Ordinal).ToList(),
            theme.LeftOut
        );
    }

    /// <summary>
    /// A theme put into the files of the window manager's bundle, in place of the one they held: its
    /// sheet, the sheet's frames and the variants beside the templates, and its sprites named in the
    /// asset data after the library's own. Null takes the one they held out.
    /// </summary>
    public static void Put(Dictionary<string, byte[]> files, ClientThemeFiles? theme)
    {
        var assetFile = $"{ClientTemplates.WINDOW_MANAGER}.json";
        var assetData = files.TryGetValue(assetFile, out var held)
            ? JsonNode.Parse(held)!.AsObject()
            : new JsonObject { ["type"] = ClientTemplates.WINDOW_MANAGER };

        assetData["assets"] = new JsonArray([
            .. (assetData["assets"] as JsonArray ?? [])
                .Where(x =>
                    x?["name"]?.GetValue<string>()
                        .StartsWith(ASSET_PREFIX, StringComparison.Ordinal) == false
                )
                .Select(x => x!.DeepClone()),
            .. (theme?.AssetNames ?? []).Select(x => (JsonNode)new JsonObject { ["name"] = x }),
        ]);
        files[assetFile] = Encode(assetData);

        // Each in its place: the same theme put in again leaves the bundle's bytes as they are.
        foreach (var name in (string[])[SHEET, SPRITESHEET, VARIANTS])
        {
            if (theme?.Files.GetValueOrDefault(name) is { } data)
                files[name] = data;
            else
                files.Remove(name);
        }
    }

    /// <summary>
    /// One sprite per bitmap: a piece every state shares, or a corner two groups cut alike, is cut
    /// once per place that names it; it is kept once, under the first name in order, and every field
    /// naming a copy's texture key renamed to the kept one's.
    /// </summary>
    private static (JsonObject File, Dictionary<string, RgbaImage> Sprites) Dedupe(
        JsonObject file,
        Dictionary<string, RgbaImage> sprites
    )
    {
        var kept = new Dictionary<string, List<(string Name, RgbaImage Image)>>();
        var renamed = new Dictionary<string, string>();
        var unique = new Dictionary<string, RgbaImage>();

        foreach (var name in sprites.Keys.Order(StringComparer.Ordinal))
        {
            var image = sprites[name];
            var hash =
                Convert.ToHexString(SHA1.HashData(image.Pixels)) + $"{image.Width}x{image.Height}";
            var candidates = kept.TryGetValue(hash, out var list) ? list : kept[hash] = [];
            var first = candidates.FirstOrDefault(x => x.Image.SameAs(image));

            if (first.Name is not null)
            {
                renamed[SkinArt.TextureKeyOf(name)] = SkinArt.TextureKeyOf(first.Name);

                continue;
            }

            candidates.Add((name, image));
            unique[name] = image;
        }

        JsonNode? Rename(JsonNode? value)
        {
            switch (value)
            {
                case JsonArray array:
                    return new JsonArray([.. array.Select(Rename)]);
                case JsonObject obj:
                {
                    var result = new JsonObject();

                    foreach (var (field, entry) in obj)
                    {
                        result[field] =
                            entry is JsonValue leaf
                            && leaf.TryGetValue<string>(out var text)
                            && renamed.TryGetValue(text, out var to)
                                ? to
                                : Rename(entry);
                    }

                    return result;
                }
                default:
                    // A string in an array is left as it is.
                    return value?.DeepClone();
            }
        }

        return (Rename(file)!.AsObject(), unique);
    }

    private static byte[] Encode(JsonNode node) => Encoding.UTF8.GetBytes(node.ToJsonString(JSON));
}
