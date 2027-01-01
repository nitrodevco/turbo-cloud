using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Turbo.Database.Entities.Furniture;

namespace Turbo.Gamedata.Furniture;

/// <summary>
/// One field of a furnidata item and the definition column that holds it. A value is compared as
/// the column holds it (<see cref="Normalize"/>): Habbo's <c>"1"</c> and the column's <c>1</c>
/// are the same value, and so are a height given to more decimals than its column keeps and the
/// rounded value the column holds.
/// </summary>
internal sealed class FurnitureField
{
    private readonly Func<FurnitureDefinitionEntity, JsonNode?> _read;
    private readonly Action<Utf8JsonWriter, FurnitureDefinitionEntity> _writeTo;
    private readonly Action<FurnitureDefinitionEntity, JsonNode?> _write;
    private readonly Func<JsonNode?, JsonNode?> _normalize;
    private readonly Func<FurnitureDefinitionEntity, JsonNode?, bool> _holds;
    private readonly Func<JsonNode?, string?>? _check;

    private FurnitureField(
        string key,
        bool floorOnly,
        bool clientOnly,
        int? maxLength,
        bool fromFile,
        Func<FurnitureDefinitionEntity, JsonNode?> read,
        Action<Utf8JsonWriter, FurnitureDefinitionEntity> writeTo,
        Action<FurnitureDefinitionEntity, JsonNode?> write,
        Func<JsonNode?, JsonNode?> normalize,
        Func<FurnitureDefinitionEntity, JsonNode?, bool> holds,
        bool serverOnly = false,
        Func<JsonNode?, string?>? check = null
    )
    {
        Key = key;
        FloorOnly = floorOnly;
        ClientOnly = clientOnly;
        MaxLength = maxLength;
        FromFile = fromFile;
        ServerOnly = serverOnly;
        _read = read;
        _writeTo = writeTo;
        _write = write;
        _normalize = normalize;
        _holds = holds;
        _check = check;
    }

    /// <summary>The furnidata key.</summary>
    public string Key { get; }

    /// <summary>Only a floor item has it; Habbo's wall items leave it out.</summary>
    public bool FloorOnly { get; }

    /// <summary>
    /// Only the client's furnidata has it: a column that came with gamedata, which nothing in the
    /// hotel set before. The first import fills it from Habbo even where there is no earlier
    /// Habbo value to compare with.
    /// </summary>
    public bool ClientOnly { get; }

    /// <summary>The longest text the column holds.</summary>
    public int? MaxLength { get; }

    /// <summary>
    /// Furnidata does not have it; the furniture's asset file does (<c>states</c>). A Habbo item
    /// whose file was not read has no value for it, which says nothing - not that it is zero.
    /// </summary>
    public bool FromFile { get; }

    /// <summary>
    /// Neither furnidata nor Habbo's asset files have it: a column of the server's own (the logic,
    /// who may use it, the classname and sprite id it is known by). Only staff set it; an import
    /// never compares or writes it, even where Habbo's item has a key of that name.
    /// </summary>
    public bool ServerOnly { get; }

    /// <summary>Whether this Habbo item says anything of the field.</summary>
    public bool IsIn(JsonObject habbo) => !ServerOnly && (!FromFile || habbo.ContainsKey(Key));

    /// <summary>Why a value (as <see cref="Normalize"/> gives it) can't be the field's; null when it can.</summary>
    public string? Check(JsonNode? value) => _check?.Invoke(value);

    public JsonNode? Read(FurnitureDefinitionEntity definition) => _read(definition);

    /// <summary>
    /// Writes the definition's value as <see cref="Read"/> gives it, without making a node of it:
    /// the furniture data writes every field of every definition.
    /// </summary>
    public void WriteTo(Utf8JsonWriter writer, FurnitureDefinitionEntity definition) =>
        _writeTo(writer, definition);

    public void Write(FurnitureDefinitionEntity definition, JsonNode? value) =>
        _write(definition, value);

    /// <summary>The value as the column would hold it, read back.</summary>
    public JsonNode? Normalize(JsonNode? value) => _normalize(value);

    /// <summary>
    /// Whether the definition already has this value, as the column would hold it. It writes
    /// neither out as JSON, so every definition can be asked of every field.
    /// </summary>
    public bool Holds(FurnitureDefinitionEntity definition, JsonNode? value) =>
        _holds(definition, value);

    public bool AppliesTo(bool isWall) => !(isWall && FloorOnly);

    public static bool Same(JsonNode? a, JsonNode? b) => Text(a) == Text(b);

    public static string Text(JsonNode? value) => value?.ToJsonString() ?? "null";

    public static FurnitureField Int(
        string key,
        Func<FurnitureDefinitionEntity, int> get,
        Action<FurnitureDefinitionEntity, int> set,
        bool floorOnly = false,
        bool clientOnly = false,
        bool fromFile = false,
        bool serverOnly = false,
        Func<JsonNode?, string?>? check = null
    ) =>
        new(
            key,
            floorOnly,
            clientOnly,
            null,
            fromFile,
            e => JsonValue.Create(get(e)),
            (writer, e) => writer.WriteNumberValue(get(e)),
            (e, v) => set(e, FurnitureValues.ToInt(v, key)),
            v => JsonValue.Create(FurnitureValues.ToInt(v, key)),
            (e, v) => get(e) == FurnitureValues.ToInt(v, key),
            serverOnly,
            check
        );

    public static FurnitureField Bool(
        string key,
        Func<FurnitureDefinitionEntity, bool> get,
        Action<FurnitureDefinitionEntity, bool> set,
        bool floorOnly = false,
        bool clientOnly = false,
        bool serverOnly = false
    ) =>
        new(
            key,
            floorOnly,
            clientOnly,
            null,
            false,
            e => JsonValue.Create(get(e)),
            (writer, e) => writer.WriteBooleanValue(get(e)),
            (e, v) => set(e, FurnitureValues.ToBool(v, key)),
            v => JsonValue.Create(FurnitureValues.ToBool(v, key)),
            (e, v) => get(e) == FurnitureValues.ToBool(v, key),
            serverOnly
        );

    /// <summary>A number the column keeps to <paramref name="decimals"/> places.</summary>
    public static FurnitureField Double(
        string key,
        int decimals,
        Func<FurnitureDefinitionEntity, double> get,
        Action<FurnitureDefinitionEntity, double> set,
        bool floorOnly = false
    ) =>
        new(
            key,
            floorOnly,
            false,
            null,
            false,
            e => JsonValue.Create(Math.Round(get(e), decimals)),
            (writer, e) => writer.WriteNumberValue(Math.Round(get(e), decimals)),
            (e, v) => set(e, Math.Round(FurnitureValues.ToDouble(v, key), decimals)),
            v => JsonValue.Create(Math.Round(FurnitureValues.ToDouble(v, key), decimals)),
            (e, v) =>
                Math.Round(get(e), decimals)
                    .Equals(Math.Round(FurnitureValues.ToDouble(v, key), decimals))
        );

    public static FurnitureField Text(
        string key,
        int? maxLength,
        Func<FurnitureDefinitionEntity, string?> get,
        Action<FurnitureDefinitionEntity, string?> set,
        bool floorOnly = false,
        bool serverOnly = false,
        Func<JsonNode?, string?>? check = null
    ) =>
        new(
            key,
            floorOnly,
            true,
            maxLength,
            false,
            e => get(e) is { } text ? JsonValue.Create(text) : null,
            (writer, e) => writer.WriteStringValue(get(e)),
            (e, v) => set(e, FurnitureValues.ToText(v, key)),
            v => FurnitureValues.ToText(v, key) is { } text ? JsonValue.Create(text) : null,
            (e, v) => get(e) == FurnitureValues.ToText(v, key),
            serverOnly,
            check
        );

    /// <summary>
    /// The directions a floor item can face, from its asset file (<see cref="FromFile"/>): room
    /// directions, 0 to 7.
    /// </summary>
    public static FurnitureField Directions(
        string key,
        Func<FurnitureDefinitionEntity, List<int>?> get,
        Action<FurnitureDefinitionEntity, List<int>?> set
    ) =>
        new(
            key,
            true,
            false,
            null,
            true,
            e => FurnitureValues.FromDirections(get(e)),
            (writer, e) => WriteNode(writer, FurnitureValues.FromDirections(get(e))),
            (e, v) => set(e, FurnitureValues.ToDirections(v, key)),
            v => FurnitureValues.FromDirections(FurnitureValues.ToDirections(v, key)),
            (e, v) => SameList(get(e), FurnitureValues.ToDirections(v, key)),
            check: v =>
                v is JsonArray list && list.Any(x => x!.GetValue<int>() is < 0 or > 7)
                    ? $"{key} are room directions, 0 to 7."
                    : null
        );

    public static FurnitureField Colors(
        string key,
        Func<FurnitureDefinitionEntity, List<string>?> get,
        Action<FurnitureDefinitionEntity, List<string>?> set
    ) =>
        new(
            key,
            true,
            true,
            null,
            false,
            e => FurnitureValues.FromColors(get(e)),
            (writer, e) => WriteNode(writer, FurnitureValues.FromColors(get(e))),
            (e, v) => set(e, FurnitureValues.ToColors(v, key)),
            v => FurnitureValues.FromColors(FurnitureValues.ToColors(v, key)),
            (e, v) => SameList(get(e), FurnitureValues.ToColors(v, key))
        );

    private static void WriteNode(Utf8JsonWriter writer, JsonNode? value)
    {
        if (value is null)
            writer.WriteNullValue();
        else
            value.WriteTo(writer);
    }

    // A list with nothing in it is the same as none, as neither is written.
    private static bool SameList<T>(List<T>? a, List<T>? b) =>
        a is null or { Count: 0 } ? b is null or { Count: 0 } : b is not null && a.SequenceEqual(b);
}
