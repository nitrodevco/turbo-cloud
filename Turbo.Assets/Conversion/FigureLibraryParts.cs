using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Turbo.Assets.Nitro;

namespace Turbo.Assets.Conversion;

/// <summary>
/// The parts a clothing library draws, as its pictures' names say them:
/// <c>&lt;size&gt;_&lt;action&gt;_&lt;type&gt;_&lt;number&gt;_&lt;direction&gt;_&lt;frame&gt;</c>
/// (<c>h_std_ch_3001_0_0</c>). The client finds a part's picture by building that name from the
/// type and number the figure data gives a piece's part, so the number in a library's names is
/// the number the part is known by - and the one to change when the hotel knows the part by
/// another (<see cref="Renumber"/>).
/// </summary>
public static class FigureLibraryParts
{
    private const string SPRITESHEET_SUFFIX = "_spritesheet.json";
    private const string ASSETS = "assets";
    private const string ALIASES = "aliases";
    private const string FRAMES = "frames";
    private const string NAME = "name";
    private const string SOURCE = "source";
    private const string LINK = "link";
    private const string FILENAME = "filename";

    /// <summary>Where a name's part type and number are, split by <c>_</c>, and the fewest pieces a part's name has.</summary>
    private const int TYPE_PIECE = 2;
    private const int NUMBER_PIECE = 3;
    private const int PIECES = 6;

    private static readonly JsonSerializerOptions JSON = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// Every part the library's pictures are named for, each once, in the order they come: its
    /// assets', then its other names for them (the client finds a picture by either). A name
    /// whose number is not one (<c>h_std_ss_s03_0_0</c>) is no part a piece can name, and is left
    /// out.
    /// </summary>
    public static List<(string Type, int Number)> Read(NitroBundle bundle, string name)
    {
        var parts = new List<(string, int)>();
        var seen = new HashSet<(string, int)>();
        var data = bundle.AssetData(name);

        foreach (var picture in Names(data?[ASSETS]).Concat(Names(data?[ALIASES])))
            if (PartOf(picture) is { } part && seen.Add(part))
                parts.Add(part);

        return parts;
    }

    /// <summary>
    /// The library with the pictures of these parts renamed to the number each is given: in its
    /// assets (their names and the pictures they draw), its other names for them, and its sheet's
    /// frames. The same bundle when it has none of them.
    /// </summary>
    /// <param name="moved">The number each part has now, by its type and the number the library names it by.</param>
    public static NitroBundle Renumber(
        NitroBundle bundle,
        string name,
        IReadOnlyDictionary<(string Type, int Number), int> moved
    )
    {
        if (moved.Count == 0)
            return bundle;

        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var data = DataFile(bundle, name);
        var changed = false;

        // In the order the bundle has them: the same files always zip to the same bytes.
        foreach (var (file, content) in bundle.Files)
        {
            var sheet = file.EndsWith(SPRITESHEET_SUFFIX, StringComparison.Ordinal);

            if (
                (file != data && !sheet)
                || Parse(file, content) is not { } json
                || !(sheet ? RenameFrames(json, name, moved) : RenameAssets(json, name, moved))
            )
            {
                files[file] = content;

                continue;
            }

            files[file] = Encoding.UTF8.GetBytes(json.ToJsonString(JSON));
            changed = true;
        }

        return changed ? NitroBundle.Create(files) : bundle;
    }

    private static bool RenameAssets(
        JsonObject data,
        string library,
        IReadOnlyDictionary<(string Type, int Number), int> moved
    )
    {
        var assets = Rename(data, ASSETS, library, moved, NAME, SOURCE);
        var aliases = Rename(data, ALIASES, library, moved, NAME, LINK);

        return assets || aliases;
    }

    private static bool RenameFrames(
        JsonObject sheet,
        string library,
        IReadOnlyDictionary<(string Type, int Number), int> moved
    ) => Rename(sheet, FRAMES, library, moved, FILENAME);

    /// <summary>
    /// The names under one field made the parts' new ones: a list's items by the fields that hold
    /// a name, a table's by its keys and those fields. Whether any changed.
    /// </summary>
    private static bool Rename(
        JsonObject owner,
        string field,
        string library,
        IReadOnlyDictionary<(string Type, int Number), int> moved,
        params string[] names
    )
    {
        var changed = false;

        switch (owner[field])
        {
            case JsonArray list:
                foreach (var item in list.OfType<JsonObject>())
                    changed |= RenameFields(item, library, moved, names);

                break;
            case JsonObject table:
                var renamed = new JsonObject();

                foreach (var (key, value) in table.ToList())
                {
                    table.Remove(key);

                    if (value is JsonObject item)
                        changed |= RenameFields(item, library, moved, names);

                    var to = Renamed(key, library, moved);

                    changed |= to != key;
                    renamed[to] = value;
                }

                owner[field] = renamed;

                break;
        }

        return changed;
    }

    private static bool RenameFields(
        JsonObject item,
        string library,
        IReadOnlyDictionary<(string Type, int Number), int> moved,
        string[] names
    )
    {
        var changed = false;

        foreach (var field in names)
        {
            if (
                item[field] is not JsonValue value
                || !value.TryGetValue<string>(out var text)
                || Renamed(text, library, moved) is not { } to
                || to == text
            )
                continue;

            item[field] = to;
            changed = true;
        }

        return changed;
    }

    /// <summary>
    /// A picture's name with its part's new number; the name as it is when it names no part that
    /// moved. A sheet made by another tool may put the library's name before a frame's
    /// (<c>shirt_h_std_ch_3001_0_0</c>), which stays before it.
    /// </summary>
    private static string Renamed(
        string name,
        string library,
        IReadOnlyDictionary<(string Type, int Number), int> moved
    )
    {
        var prefix = $"{library}_";
        var bare =
            PartOf(name) is null && name.StartsWith(prefix, StringComparison.Ordinal)
                ? name[prefix.Length..]
                : name;

        if (PartOf(bare) is not { } part || !moved.TryGetValue(part, out var number))
            return name;

        var pieces = bare.Split('_');

        pieces[NUMBER_PIECE] = number.ToString(CultureInfo.InvariantCulture);

        return name[..^bare.Length] + string.Join('_', pieces);
    }

    /// <summary>The part a picture's name is for; null for a name that is no part's.</summary>
    private static (string Type, int Number)? PartOf(string name)
    {
        var pieces = name.Split('_');

        return
            pieces.Length >= PIECES
            && pieces[0] is "h" or "sh"
            && pieces[TYPE_PIECE].Length > 0
            && int.TryParse(
                pieces[NUMBER_PIECE],
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var number
            )
            ? (pieces[TYPE_PIECE], number)
            : null;
    }

    /// <summary>The names in a list of assets or of other names for them: a list's items', or a table's keys.</summary>
    private static IEnumerable<string> Names(JsonNode? named) =>
        named switch
        {
            JsonObject byName => byName.Select(x => x.Key),
            JsonArray list => list.Select(x =>
                x?[NAME] is JsonValue value && value.TryGetValue<string>(out var text)
                    ? text
                    : string.Empty
            ),
            _ => [],
        };

    /// <summary>The file <see cref="NitroBundle.AssetData"/> reads: the <c>.json</c> that is no sheet, the one named after the bundle when there are several.</summary>
    private static string? DataFile(NitroBundle bundle, string name)
    {
        var candidates = bundle
            .Files.Keys.Where(x =>
                x.EndsWith(".json", StringComparison.Ordinal)
                && !x.EndsWith(SPRITESHEET_SUFFIX, StringComparison.Ordinal)
            )
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

        return candidates.FirstOrDefault(x => x == $"{name}.json") ?? candidates.FirstOrDefault();
    }

    private static JsonObject? Parse(string file, byte[] content)
    {
        try
        {
            return JsonNode.Parse(content) as JsonObject;
        }
        catch (JsonException ex)
        {
            throw new AssetFormatException($"The bundle's {file} is not JSON.", ex);
        }
    }
}
