using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Turbo.Gamedata.Furniture;
using Turbo.Primitives.Furniture.Enums;

namespace Turbo.Gamedata.Habbo;

/// <summary>
/// The furniture one of Habbo's releases lists, by kind and classname: its file as Habbo wrote it,
/// and where in it each item is. An item is parsed for whoever asks for it and is theirs to change;
/// the parsed file is never held, as JSON nodes take some ten times what the file does (100 MB for
/// a full release). What an item names by Habbo's numbers is in the hotel's
/// (<see cref="HabboItemNumbers"/>) when it is handed out.
/// </summary>
internal sealed class HabboFurnitureList
{
    private readonly byte[] _file;
    private readonly Dictionary<(ProductType Type, string ClassName), Place> _places;

    private readonly HabboItemNumbers? _numbers;

    private HabboFurnitureList(
        byte[] file,
        Dictionary<(ProductType Type, string ClassName), Place> places,
        HabboItemNumbers? numbers
    )
    {
        _file = file;
        _places = places;
        _numbers = numbers;
    }

    /// <summary>Each item's classname and revision, without parsing the item.</summary>
    public IEnumerable<(string ClassName, int Revision)> Revisions =>
        _places.Select(x => (x.Key.ClassName, x.Value.Revision));

    /// <summary>Every item, each parsed as it is reached.</summary>
    public IEnumerable<(ProductType Type, string ClassName, JsonObject Item)> Items =>
        _places.Select(x => (x.Key.Type, x.Key.ClassName, Parse(x.Key.ClassName, x.Value)));

    public bool Contains(ProductType type, string className) =>
        _places.ContainsKey((type, className));

    /// <summary>The item, parsed for the caller alone; null when the release has none.</summary>
    public JsonObject? Find(ProductType type, string className) =>
        _places.TryGetValue((type, className), out var place) ? Parse(className, place) : null;

    /// <summary>The same items in other numbers of the hotel's; the file is shared, not copied.</summary>
    public HabboFurnitureList In(HabboItemNumbers numbers) => new(_file, _places, numbers);

    /// <summary>
    /// A release's furniture data, gzipped as it is kept; its items in the hotel's
    /// <paramref name="numbers"/>, or in Habbo's own without any.
    /// </summary>
    public static HabboFurnitureList Read(byte[] gzipped, HabboItemNumbers? numbers = null)
    {
        var file = GamedataBytes.Decompress(gzipped);
        var places = new Dictionary<(ProductType, string), Place>();
        var reader = new Utf8JsonReader(file);

        reader.Read();

        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            ProductType? type =
                reader.ValueTextEquals("roomitemtypes"u8) ? ProductType.Floor
                : reader.ValueTextEquals("wallitemtypes"u8) ? ProductType.Wall
                : null;

            reader.Read();

            if (type is { } kind && reader.TokenType == JsonTokenType.StartObject)
                ReadKind(ref reader, kind, places);
            else
                reader.Skip();
        }

        return new HabboFurnitureList(file, places, numbers);
    }

    private static void ReadKind(
        ref Utf8JsonReader reader,
        ProductType type,
        Dictionary<(ProductType, string), Place> places
    )
    {
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var isList = reader.ValueTextEquals("furnitype"u8);

            reader.Read();

            if (!isList || reader.TokenType != JsonTokenType.StartArray)
            {
                reader.Skip();

                continue;
            }

            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (reader.TokenType == JsonTokenType.StartObject)
                    ReadItem(ref reader, type, places);
                else
                    reader.Skip();
            }
        }
    }

    private static void ReadItem(
        ref Utf8JsonReader reader,
        ProductType type,
        Dictionary<(ProductType, string), Place> places
    )
    {
        var start = (int)reader.TokenStartIndex;
        string? className = null;
        var revision = 0;

        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var isClassName = reader.ValueTextEquals("classname"u8);
            var isRevision = reader.ValueTextEquals("revision"u8);

            reader.Read();

            if (isClassName && reader.TokenType == JsonTokenType.String)
                className = reader.GetString();
            else if (isRevision)
                revision = FurnitureValues.ToInt(JsonNode.Parse(ref reader), "revision");
            else
                reader.Skip();
        }

        if (className is { Length: > 0 })
            places[(type, className)] = new Place(
                start,
                (int)reader.BytesConsumed - start,
                revision
            );
    }

    private JsonObject Parse(string className, Place place)
    {
        var item = JsonNode.Parse(_file.AsSpan(place.Start, place.Length))!.AsObject();

        _numbers?.Apply(className, item);

        return item;
    }

    /// <summary>Where an item is in the file, in bytes, and the revision it names.</summary>
    private readonly record struct Place(int Start, int Length, int Revision);
}
