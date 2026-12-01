using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Turbo.Primitives.Rooms.Wired.Variable;

namespace Turbo.Rooms.Wired.Storage;

/// <summary>
/// Saves a <see cref="KeyValueStore"/> dictionary under the text keys stores have always been
/// saved with (<see cref="WiredVariableKey.ToStorageKey"/>), so a store in memory is looked up by
/// the key itself and the text is built only when the store is written. A saved key that does
/// not parse is dropped on reading (<see cref="WiredVariableKey.TryFromStorageKey"/>): nothing
/// could ever look it up.
/// </summary>
internal sealed class StorageKeyDictionaryConverter<TValue>
    : JsonConverter<Dictionary<WiredVariableKey, TValue>>
{
    public override Dictionary<WiredVariableKey, TValue> Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options
    )
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException(
                $"A wired variable store expected an object, not {reader.TokenType}"
            );

        var entries = new Dictionary<WiredVariableKey, TValue>();

        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            var storageKey = reader.GetString();

            reader.Read();

            var value = JsonSerializer.Deserialize<TValue>(ref reader, options);

            if (
                value is not null
                && storageKey is not null
                && WiredVariableKey.TryFromStorageKey(storageKey, out var key)
            )
                entries[key] = value;
        }

        return entries;
    }

    public override void Write(
        Utf8JsonWriter writer,
        Dictionary<WiredVariableKey, TValue> value,
        JsonSerializerOptions options
    )
    {
        writer.WriteStartObject();

        foreach (var (key, entry) in value)
        {
            writer.WritePropertyName(key.ToStorageKey());
            JsonSerializer.Serialize(writer, entry, options);
        }

        writer.WriteEndObject();
    }
}
