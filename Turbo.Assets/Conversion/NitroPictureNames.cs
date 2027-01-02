using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Turbo.Assets.Nitro;

namespace Turbo.Assets.Conversion;

/// <summary>
/// The names a converted library gives its pictures, in every place it writes them: its assets
/// (each with the picture it is drawn from), its other names for them, and its sheet's frames.
/// The client finds a picture by name, so what renames a library's pictures renames them in all
/// three (<see cref="FigureLibraryParts"/>, <see cref="EffectLibraryNumbers"/>).
/// </summary>
internal static class NitroPictureNames
{
    private const string SPRITESHEET_SUFFIX = "_spritesheet.json";
    private const string ASSETS = "assets";
    private const string ALIASES = "aliases";
    private const string FRAMES = "frames";
    private const string NAME = "name";
    private const string SOURCE = "source";
    private const string LINK = "link";
    private const string FILENAME = "filename";

    private static readonly JsonSerializerOptions JSON = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// Every name the library's asset data has for a picture, in the order they come: its
    /// assets', then its other names for them (the client finds a picture by either).
    /// </summary>
    public static IEnumerable<string> Of(NitroBundle bundle, string name)
    {
        var data = bundle.AssetData(name);

        return Names(data?[ASSETS]).Concat(Names(data?[ALIASES]));
    }

    /// <summary>
    /// The library with each picture's name as <paramref name="rename"/> gives it, and its asset
    /// data as <paramref name="data"/> leaves it. The same bundle when nothing changed; the
    /// files keep their order, so the same files always zip to the same bytes.
    /// </summary>
    /// <param name="rename">A picture's name now; the name it was given to keep it.</param>
    /// <param name="data">What else to change in the asset data; whether it changed anything.</param>
    public static NitroBundle Rename(
        NitroBundle bundle,
        string name,
        Func<string, string> rename,
        Func<JsonObject, bool>? data = null
    )
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var dataFile = DataFile(bundle, name);
        var changed = false;

        foreach (var (file, content) in bundle.Files)
        {
            var sheet = file.EndsWith(SPRITESHEET_SUFFIX, StringComparison.Ordinal);

            if (
                (file != dataFile && !sheet)
                || Parse(file, content) is not { } json
                || !(
                    sheet ? Rename(json, FRAMES, rename, FILENAME) : RenameData(json, rename, data)
                )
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

    private static bool RenameData(
        JsonObject json,
        Func<string, string> rename,
        Func<JsonObject, bool>? data
    )
    {
        var assets = Rename(json, ASSETS, rename, NAME, SOURCE);
        var aliases = Rename(json, ALIASES, rename, NAME, LINK);
        var rest = data?.Invoke(json) ?? false;

        return assets || aliases || rest;
    }

    /// <summary>
    /// Renames one section: a list of named things, or a table keyed by their names (a sheet's
    /// frames, and the asset data of bundles from before assets were a list).
    /// </summary>
    private static bool Rename(
        JsonObject owner,
        string field,
        Func<string, string> rename,
        params string[] names
    )
    {
        var changed = false;

        switch (owner[field])
        {
            case JsonArray list:
                foreach (var item in list.OfType<JsonObject>())
                    changed |= RenameFields(item, rename, names);

                break;
            case JsonObject table:
                var renamed = new JsonObject();

                foreach (var (key, value) in table.ToList())
                {
                    table.Remove(key);

                    if (value is JsonObject item)
                        changed |= RenameFields(item, rename, names);

                    var to = rename(key);

                    changed |= to != key;
                    renamed[to] = value;
                }

                owner[field] = renamed;

                break;
        }

        return changed;
    }

    private static bool RenameFields(JsonObject item, Func<string, string> rename, string[] names)
    {
        var changed = false;

        foreach (var field in names)
        {
            if (
                item[field] is not JsonValue value
                || !value.TryGetValue<string>(out var text)
                || rename(text) is not { } to
                || to == text
            )
                continue;

            item[field] = to;
            changed = true;
        }

        return changed;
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

    /// <summary>The bundle's asset data file: the one named for the library, else its only one.</summary>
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
