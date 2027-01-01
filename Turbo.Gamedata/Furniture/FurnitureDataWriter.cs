using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Database.Entities.Furniture;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;

namespace Turbo.Gamedata.Furniture;

/// <summary>
/// FurnitureData.json from the definitions, as Habbo's own file is laid out: <c>roomitemtypes</c>
/// and <c>wallitemtypes</c>, each item's fields in Habbo's order for its kind (a wall item lists
/// its offers last and has no footprint, colours or seating), and <c>partcolors</c> left out of an
/// item without colours. The offers come from the catalog (<see cref="FurnitureOfferStamps"/>):
/// <c>buyout</c> and <c>bc</c> say whether there is one, as they do in Habbo's file, and nothing
/// is rented (<c>rentofferid</c> -1).
/// </summary>
internal static class FurnitureDataWriter
{
    private const int NO_OFFER = -1;
    private const int FLUSH_AT = 64 * 1024;

    // Habbo's texts are full of apostrophes and accents: written as they are, not escaped.
    private static readonly JsonWriterOptions WRITER_OPTIONS = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly ImmutableArray<FurnitureField> FLOOR_LEADING = Fields([
        "revision",
        "category",
        "defaultdir",
        "xdim",
        "ydim",
        "partcolors",
        "name",
        "description",
        "adurl",
    ]);

    private static readonly ImmutableArray<FurnitureField> FLOOR_TRAILING = Fields([
        "customparams",
        "specialtype",
        "canstandon",
        "cansiton",
        "canlayon",
        "canputstuffon",
        "height",
        "furniline",
        "environment",
        "rare",
        "tradeable",
        "recyclable",
    ]);

    private static readonly ImmutableArray<FurnitureField> WALL_LEADING = Fields([
        "revision",
        "category",
        "name",
        "description",
        "adurl",
        "specialtype",
        "furniline",
        "environment",
        "rare",
        "tradeable",
        "recyclable",
    ]);

    /// <summary>
    /// The file, UTF-8, the definitions in the order given, and how many it has. Each is written
    /// as it is read and then let go: held as JSON until the last was read, the hotel's 18,000 took
    /// ten times the file's size, on the next request after every edit.
    /// </summary>
    /// <param name="sizeHint">About how long the file will be, so it is not copied as it grows; 0 when not known.</param>
    public static async Task<(ReadOnlyMemory<byte> Content, int Count)> WriteAsync(
        IAsyncEnumerable<FurnitureDefinitionEntity> floor,
        IAsyncEnumerable<FurnitureDefinitionEntity> wall,
        IReadOnlyDictionary<int, int> offers,
        IReadOnlyDictionary<int, int> buildersClubOffers,
        int sizeHint,
        CancellationToken ct
    )
    {
        using var stream = new MemoryStream(sizeHint);
        var count = 0;

        using (var writer = new Utf8JsonWriter(stream, WRITER_OPTIONS))
        {
            writer.WriteStartObject();

            foreach (
                var (name, definitions) in new[]
                {
                    ("roomitemtypes", floor),
                    ("wallitemtypes", wall),
                }
            )
            {
                writer.WriteStartObject(name);
                writer.WriteStartArray("furnitype");

                await foreach (
                    var definition in definitions.WithCancellation(ct).ConfigureAwait(false)
                )
                {
                    WriteItem(writer, definition, offers, buildersClubOffers);
                    count++;

                    // The writer keeps what it wrote until it is told to pass it on.
                    if (writer.BytesPending >= FLUSH_AT)
                        await writer.FlushAsync(ct).ConfigureAwait(false);
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        return (stream.GetBuffer().AsMemory(0, (int)stream.Length), count);
    }

    /// <summary>One definition's item, as the file writes it.</summary>
    public static string Item(
        FurnitureDefinitionEntity definition,
        IReadOnlyDictionary<int, int> offers,
        IReadOnlyDictionary<int, int> buildersClubOffers
    )
    {
        using var stream = new MemoryStream();

        using (var writer = new Utf8JsonWriter(stream, WRITER_OPTIONS))
            WriteItem(writer, definition, offers, buildersClubOffers);

        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    private static void WriteItem(
        Utf8JsonWriter writer,
        FurnitureDefinitionEntity definition,
        IReadOnlyDictionary<int, int> offers,
        IReadOnlyDictionary<int, int> buildersClubOffers
    )
    {
        var offerId = offers.GetValueOrDefault(definition.Id, NO_OFFER);
        var buildersClubOfferId = buildersClubOffers.GetValueOrDefault(definition.Id, NO_OFFER);

        writer.WriteStartObject();
        writer.WriteNumber("id", definition.SpriteId);
        writer.WriteString("classname", definition.Name);

        if (definition.ProductType == ProductType.Wall)
        {
            WriteFields(writer, definition, WALL_LEADING);
            WriteOffers(writer, definition, offerId, buildersClubOfferId);
        }
        else
        {
            WriteFields(writer, definition, FLOOR_LEADING);
            WriteOffers(writer, definition, offerId, buildersClubOfferId);
            WriteFields(writer, definition, FLOOR_TRAILING);

            // Client build 116 offers its relink dialog only for a floor furni marked so. Only a
            // teleporter is, and last: where Habbo's own file puts the field is not known.
            if (TeleportFurniture.IsTeleport(definition.Logic))
                writer.WriteBoolean("canrelink", true);
        }

        writer.WriteEndObject();
    }

    private static void WriteFields(
        Utf8JsonWriter writer,
        FurnitureDefinitionEntity definition,
        ImmutableArray<FurnitureField> fields
    )
    {
        foreach (var field in fields)
        {
            // Habbo leaves colours out of an item without.
            if (field.Key == "partcolors" && definition.PartColors is null or { Count: 0 })
                continue;

            writer.WritePropertyName(field.Key);

            // A definition without a name of its own (the hotel's furniture before it was given
            // one) shows its classname.
            if (field.Key == "name" && definition.PublicName is null)
                writer.WriteStringValue(definition.Name);
            else
                field.WriteTo(writer, definition);
        }
    }

    private static void WriteOffers(
        Utf8JsonWriter writer,
        FurnitureDefinitionEntity definition,
        int offerId,
        int buildersClubOfferId
    )
    {
        writer.WriteNumber("offerid", offerId);
        writer.WriteBoolean("buyout", offerId != NO_OFFER);
        writer.WriteNumber("rentofferid", NO_OFFER);
        writer.WriteBoolean("rentbuyout", false);
        writer.WriteBoolean("bc", buildersClubOfferId != NO_OFFER);
        writer.WriteBoolean("excludeddynamic", definition.ExcludedDynamic);
        writer.WriteNumber("bcofferid", buildersClubOfferId);
    }

    private static ImmutableArray<FurnitureField> Fields(ReadOnlySpan<string> keys)
    {
        var fields = ImmutableArray.CreateBuilder<FurnitureField>(keys.Length);

        foreach (var key in keys)
            fields.Add(FurnitureFields.ByKey[key]);

        return fields.MoveToImmutable();
    }
}
