using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;

namespace Turbo.Gamedata.Assets;

/// <summary>
/// The client's figure and effect maps (FigureMap.json, EffectMap.json), built from the hotel's
/// clothing and effect bundles. A clothing bundle is listed with the parts it draws
/// (<c>figure_parts</c>), which Habbo's <c>figuremap.xml</c> and the libraries' own files give
/// rows. An effect bundle is listed as the effect it is (<c>avatar_effects</c>), under that
/// effect's number, and - a dance library, which is no numbered effect - with its entries as
/// Habbo's <c>effectmap.xml</c> lists them (<c>asset_bundles.map_entries</c>).
/// </summary>
internal static class ClientMaps
{
    /// <summary>The effect type of an effect the client wears; a dance is <c>dance</c>.</summary>
    public const string EFFECT_TYPE = "fx";

    private static readonly JsonSerializerOptions JSON = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// A clothing library's parts as <c>figuremap.xml</c> lists them (its <c>&lt;lib&gt;</c>s), each
    /// once, in its order. A part whose id is not a number is left out: a piece names its parts by
    /// number, so none can name it.
    /// </summary>
    public static List<(string Type, int Number)> FigureParts(IEnumerable<XElement> libs) =>
        [
            .. libs.Elements("part")
                .Select(x =>
                    (
                        Type: ((string?)x.Attribute("type"))?.Trim() ?? string.Empty,
                        Id: ((string?)x.Attribute("id"))?.Trim() ?? string.Empty
                    )
                )
                .Where(x =>
                    x.Type.Length > 0
                    && int.TryParse(x.Id, NumberStyles.None, CultureInfo.InvariantCulture, out _)
                )
                .Select(x => (x.Type, int.Parse(x.Id, CultureInfo.InvariantCulture)))
                .Distinct(),
        ];

    /// <summary>
    /// An effect library's entries as <c>effectmap.xml</c> lists them, each once, in its order;
    /// null when there are none.
    /// </summary>
    public static string? EffectEntries(IEnumerable<XElement> effects)
    {
        List<JsonNode> entries =
        [
            .. effects
                .Select(x =>
                    (
                        Id: ((string?)x.Attribute("id"))?.Trim() ?? string.Empty,
                        Type: ((string?)x.Attribute("type"))?.Trim() ?? string.Empty
                    )
                )
                .Where(x => x.Id.Length > 0)
                .DistinctBy(x => x.Id)
                .Select(x => Effect(x.Id, x.Type.Length > 0 ? x.Type : EFFECT_TYPE)),
        ];

        return entries.Count == 0 ? null : Write(entries);
    }

    /// <summary>FigureMap.json: <c>libraries</c>, each with its revision and the parts it is loaded for.</summary>
    public static byte[] WriteFigureMap(
        IEnumerable<(
            string Name,
            string? Revision,
            IEnumerable<(string Type, int Number)> Parts
        )> libraries
    )
    {
        var list = new JsonArray();

        foreach (var (name, revision, parts) in libraries)
        {
            var library = new JsonObject { ["id"] = name };

            if (Revision(revision) is { } number)
                library["revision"] = number;

            library["parts"] = new JsonArray([
                .. parts.Select(x =>
                    (JsonNode)new JsonObject { ["id"] = x.Number, ["type"] = x.Type }
                ),
            ]);
            list.Add(library);
        }

        return JsonSerializer.SerializeToUtf8Bytes(new JsonObject { ["libraries"] = list }, JSON);
    }

    /// <summary>
    /// EffectMap.json: <c>effects</c>, each with the library it is drawn from, its type and
    /// revision. The numbered effects first, each under its number, then what the other
    /// libraries are listed with.
    /// </summary>
    public static byte[] WriteEffectMap(
        IEnumerable<(int Number, string Library, string? Revision)> effects,
        IEnumerable<(string Name, string? Revision, string Entries)> others
    )
    {
        var list = new JsonArray();

        foreach (var (number, library, revision) in effects)
        {
            var effect = new JsonObject
            {
                ["id"] = number.ToString(CultureInfo.InvariantCulture),
                ["lib"] = library,
                ["type"] = EFFECT_TYPE,
            };

            if (Revision(revision) is { } known)
                effect["revision"] = known;

            list.Add(effect);
        }

        foreach (var (name, revision, entries) in others)
        {
            foreach (var entry in Read(entries).OfType<JsonObject>())
            {
                var effect = new JsonObject
                {
                    ["id"] = entry["id"]?.DeepClone(),
                    ["lib"] = name,
                    ["type"] = entry["type"]?.DeepClone() ?? EFFECT_TYPE,
                };

                if (Revision(revision) is { } number)
                    effect["revision"] = number;

                list.Add(effect);
            }
        }

        return JsonSerializer.SerializeToUtf8Bytes(new JsonObject { ["effects"] = list }, JSON);
    }

    /// <summary>How many entries a library's map entries hold.</summary>
    public static int Count(string? entries) => entries is null ? 0 : Read(entries).Count;

    private static JsonObject Effect(string id, string type) =>
        new() { ["id"] = id, ["type"] = type };

    private static int? Revision(string? revision) =>
        int.TryParse(revision, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    private static JsonArray Read(string entries)
    {
        try
        {
            return JsonNode.Parse(entries) as JsonArray ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string Write(List<JsonNode> entries) =>
        JsonSerializer.Serialize(new JsonArray([.. entries]), JSON);
}
