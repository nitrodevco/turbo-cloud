using System.Text.Json;
using System.Text.Json.Serialization;

namespace WiredBlueprints;

/// <summary>A blueprint as the editor and the server exchange it.</summary>
public static class BlueprintJson
{
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string Write(BlueprintGraph graph) => JsonSerializer.Serialize(graph, _options);

    /// <summary>The blueprint in <paramref name="json"/>, or null when it is none.</summary>
    public static BlueprintGraph? Read(string json)
    {
        try
        {
            return
                JsonSerializer.Deserialize<BlueprintGraph>(json, _options) is { } graph
                && !string.IsNullOrWhiteSpace(graph.Id)
                ? graph
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
