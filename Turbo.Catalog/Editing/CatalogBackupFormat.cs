using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Turbo.Database.Entities;
using Turbo.Database.Entities.Catalog;

namespace Turbo.Catalog.Editing;

/// <summary>
/// How a catalog backup keeps its rows: JSON laid out as a capture of Habbo's catalogue is, the
/// pages as a tree, each with its offers and each offer with its products, then the front page's
/// featured items. Unlike a capture it leaves nothing out: every column of every row is there,
/// under its column's name in camel case, ids included; only the column that says what a row is
/// under (a page's parent, an offer's page, a product's offer) is left to where the row is. Kept
/// gzipped, and read gzipped or not. Read back through the model, so every value comes back as
/// its property's type, and a column the file leaves out comes back as a new row would have it.
/// A backup taken before this layout (each table's rows under the table's name) is still read.
/// </summary>
internal static class CatalogBackupFormat
{
    private const int VERSION = 2;

    /// <summary>The layout before this one: each journaled table's rows under its name.</summary>
    private const int TABLES_VERSION = 1;

    private const string VERSION_KEY = "version";
    private const string TABLES_KEY = "tables";
    private const string PAGES_KEY = "pages";
    private const string FRONT_PAGE_ITEMS_KEY = "frontPageItems";
    private const string CHILDREN_KEY = "children";
    private const string OFFERS_KEY = "offers";
    private const string PRODUCTS_KEY = "products";
    private const string EXPIRY_KEY = "expiry";

    /// <summary>The longest value an error shows.</summary>
    private const int SHOWN_MAX_LENGTH = 40;

    private const string ID = nameof(TurboEntity.Id);
    private const string PAGE_PARENT = nameof(CatalogPageEntity.ParentEntityId);
    private const string PAGE_SORT = nameof(CatalogPageEntity.SortOrder);
    private const string OFFER_PAGE = nameof(CatalogOfferEntity.CatalogPageEntityId);
    private const string OFFER_SORT = nameof(CatalogOfferEntity.SortOrder);
    private const string PRODUCT_OFFER = nameof(CatalogProductEntity.CatalogOfferEntityId);
    private const string EXPIRY_PAGE = nameof(CatalogPageExpiryEntity.CatalogPageEntityId);
    private const string FEATURED_POSITION = nameof(CatalogFeaturedItemEntity.Position);

    /// <summary>A value of a row as the file has it: an enum by its name, read by name or number.</summary>
    private static readonly JsonSerializerOptions ValueOptions = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static byte[] Write(IModel model, IReadOnlyDictionary<CatalogRow, CatalogRowImage> rows)
    {
        var pages = Under<CatalogPageEntity>(rows, PAGE_PARENT, PAGE_SORT);
        var offers = Under<CatalogOfferEntity>(rows, OFFER_PAGE, OFFER_SORT);
        var products = Under<CatalogProductEntity>(rows, PRODUCT_OFFER, ID);
        var expiries = Under<CatalogPageExpiryEntity>(rows, EXPIRY_PAGE, ID);
        var written = 0;

        using var buffer = new MemoryStream();

        using (var zip = new GZipStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
        using (var json = new Utf8JsonWriter(zip, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteNumber(VERSION_KEY, VERSION);
            json.WriteStartArray(PAGES_KEY);

            // The pages under no page: the root.
            foreach (var page in pages[null])
                WritePage(page);

            json.WriteEndArray();
            json.WriteStartArray(FRONT_PAGE_ITEMS_KEY);

            foreach (
                var item in rows.Where(x => x.Key.Type == typeof(CatalogFeaturedItemEntity))
                    .Select(x => x.Value)
                    .OrderBy(x => (int)x.Values[FEATURED_POSITION]!)
                    .ThenBy(x => x.Id)
            )
            {
                json.WriteStartObject();
                WriteColumns<CatalogFeaturedItemEntity>(item, link: null);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();

            void WritePage(CatalogRowImage page)
            {
                json.WriteStartObject();
                WriteColumns<CatalogPageEntity>(page, PAGE_PARENT);

                // One countdown a page at most, as the database keeps them.
                foreach (var expiry in expiries[page.Id])
                {
                    json.WriteStartObject(EXPIRY_KEY);
                    WriteColumns<CatalogPageExpiryEntity>(expiry, EXPIRY_PAGE);
                    json.WriteEndObject();
                }

                json.WriteStartArray(OFFERS_KEY);

                foreach (var offer in offers[page.Id])
                {
                    json.WriteStartObject();
                    WriteColumns<CatalogOfferEntity>(offer, OFFER_PAGE);
                    json.WriteStartArray(PRODUCTS_KEY);

                    foreach (var product in products[offer.Id])
                    {
                        json.WriteStartObject();
                        WriteColumns<CatalogProductEntity>(product, PRODUCT_OFFER);
                        json.WriteEndObject();
                    }

                    json.WriteEndArray();
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteStartArray(CHILDREN_KEY);

                foreach (var child in pages[page.Id])
                    WritePage(child);

                json.WriteEndArray();
                json.WriteEndObject();
            }

            // Every column but the one the row's place in the tree says.
            void WriteColumns<T>(CatalogRowImage row, string? link)
            {
                written++;

                foreach (var property in model.FindEntityType(typeof(T))!.GetProperties())
                {
                    if (property.Name == link)
                        continue;

                    json.WritePropertyName(Key(property));
                    JsonSerializer.Serialize(
                        json,
                        row.Values[property.Name],
                        property.ClrType,
                        ValueOptions
                    );
                }
            }
        }

        // A row under one that is not there has no place in the tree; the database does not keep
        // such a row, and a backup that dropped one without a word would not be a backup.
        return written == rows.Count
            ? buffer.ToArray()
            : throw new InvalidOperationException(
                $"The catalog has {rows.Count} rows, {rows.Count - written} of them under a row that is not there."
            );
    }

    /// <summary>
    /// The rows a backup holds, gzipped or not; null when it was written by a version of this
    /// format that is not known here. A column the file leaves out takes the model's default, or
    /// <paramref name="now"/> for a time every row has. Throws <see cref="InvalidDataException"/>,
    /// saying why, or <see cref="JsonException"/> when it is not a backup at all.
    /// </summary>
    public static CatalogBackupContent? Read(IModel model, byte[] data, DateTime now)
    {
        using Stream stream = data is [0x1f, 0x8b, ..]
            ? new GZipStream(new MemoryStream(data), CompressionMode.Decompress)
            : new MemoryStream(data);
        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(stream);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException("The file is gzipped, but can't be unpacked.", ex);
        }

        using (document)
        {
            var root = document.RootElement;

            if (
                root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty(VERSION_KEY, out var version)
                || !version.TryGetInt32(out var number)
            )
                throw new InvalidDataException(
                    "The file is JSON, but not a catalog backup: it names no version."
                );

            return number switch
            {
                VERSION => new TreeReader(model, now).Read(root),
                TABLES_VERSION when root.TryGetProperty(TABLES_KEY, out var tables) => ReadTables(
                    model,
                    tables
                ),
                _ => null,
            };
        }
    }

    /// <summary>A backup's JSON as it is downloaded: what <paramref name="data"/> keeps, unpacked.</summary>
    public static byte[] Unpack(byte[] data)
    {
        if (data is not [0x1f, 0x8b, ..])
            return data;

        using var unzip = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        using var buffer = new MemoryStream();

        unzip.CopyTo(buffer);

        return buffer.ToArray();
    }

    /// <summary>A column's name in the file: the database's, in camel case (<c>sort_order</c> is <c>sortOrder</c>).</summary>
    private static string Key(IProperty property)
    {
        var parts = property.GetColumnName().Split('_', StringSplitOptions.RemoveEmptyEntries);

        return string.Concat(
            parts.Select((part, at) => at == 0 ? part : char.ToUpperInvariant(part[0]) + part[1..])
        );
    }

    /// <summary>The rows of one table by the row each is under, in the order the file lists them.</summary>
    private static ILookup<int?, CatalogRowImage> Under<T>(
        IReadOnlyDictionary<CatalogRow, CatalogRowImage> rows,
        string link,
        string order
    ) =>
        rows.Where(x => x.Key.Type == typeof(T))
            .Select(x => x.Value)
            .OrderBy(x => (int)x.Values[order]!)
            .ThenBy(x => x.Id)
            .ToLookup(x => (int?)x.Values[link]);

    /// <summary>The layout before this one, as it was always read.</summary>
    private static CatalogBackupContent ReadTables(IModel model, JsonElement tables)
    {
        var rows = new Dictionary<CatalogRow, CatalogRowImage>();
        var held = new HashSet<Type>();

        foreach (var type in CatalogEditJournal.Tables)
        {
            var entityType = model.FindEntityType(type)!;

            if (!tables.TryGetProperty(entityType.GetTableName()!, out var table))
                continue;

            held.Add(type);

            var fresh = Activator.CreateInstance(type)!;

            foreach (var element in table.EnumerateArray())
            {
                var values = new Dictionary<string, object?>();

                foreach (var property in entityType.GetProperties())
                {
                    values[property.Name] = element.TryGetProperty(property.Name, out var value)
                        ? value.Deserialize(property.ClrType)
                        : property.PropertyInfo?.GetValue(fresh);
                }

                var image = new CatalogRowImage(values);

                rows[new CatalogRow(type, image.Id)] = image;
            }
        }

        return new CatalogBackupContent(rows, held);
    }

    /// <summary>Reads the tree: each row takes the row it is under from where it is.</summary>
    private sealed class TreeReader(IModel model, DateTime now)
    {
        private readonly Dictionary<CatalogRow, CatalogRowImage> _rows = [];
        private readonly Dictionary<Type, object> _fresh = [];

        public CatalogBackupContent Read(JsonElement root)
        {
            // The tree is the pages with all that hangs off them; a file with none has no catalog.
            var held = new HashSet<Type>
            {
                typeof(CatalogPageEntity),
                typeof(CatalogOfferEntity),
                typeof(CatalogProductEntity),
                typeof(CatalogPageExpiryEntity),
            };

            if (!root.TryGetProperty(PAGES_KEY, out var pages))
                throw new InvalidDataException($"The file has no {PAGES_KEY}.");

            foreach (var page in List(pages, $"The file's {PAGES_KEY}"))
                ReadPage(page, null);

            // Left out, the featured items stay as they are.
            if (root.TryGetProperty(FRONT_PAGE_ITEMS_KEY, out var items))
            {
                held.Add(typeof(CatalogFeaturedItemEntity));

                foreach (var item in List(items, $"The file's {FRONT_PAGE_ITEMS_KEY}"))
                    Row<CatalogFeaturedItemEntity>(item, "featured item", null, null, null);
            }

            return new CatalogBackupContent(_rows, held);
        }

        private void ReadPage(JsonElement element, int? parent)
        {
            var under = parent is { } id ? $" under page {id}" : null;
            var page = Row<CatalogPageEntity>(element, "page", under, PAGE_PARENT, parent);

            if (
                element.TryGetProperty(EXPIRY_KEY, out var expiry)
                && expiry.ValueKind != JsonValueKind.Null
            )
                Row<CatalogPageExpiryEntity>(
                    expiry,
                    "countdown",
                    $" to page {page}",
                    EXPIRY_PAGE,
                    page
                );

            foreach (var offer in Nested(element, OFFERS_KEY, $"Page {page}'s {OFFERS_KEY}"))
            {
                var offerId = Row<CatalogOfferEntity>(
                    offer,
                    "offer",
                    $" on page {page}",
                    OFFER_PAGE,
                    page
                );

                foreach (
                    var product in Nested(offer, PRODUCTS_KEY, $"Offer {offerId}'s {PRODUCTS_KEY}")
                )
                    Row<CatalogProductEntity>(
                        product,
                        "product",
                        $" of offer {offerId}",
                        PRODUCT_OFFER,
                        offerId
                    );
            }

            foreach (var child in Nested(element, CHILDREN_KEY, $"Page {page}'s {CHILDREN_KEY}"))
                ReadPage(child, page);
        }

        /// <summary>A list a row may leave out, as one with nothing in it.</summary>
        private static IEnumerable<JsonElement> Nested(JsonElement row, string key, string what) =>
            row.TryGetProperty(key, out var list) && list.ValueKind != JsonValueKind.Null
                ? List(list, what)
                : [];

        private static JsonElement.ArrayEnumerator List(JsonElement list, string what) =>
            list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray()
                : throw new InvalidDataException($"{what} are not a list.");

        /// <summary>
        /// One row, kept under its id, which is returned: its columns from
        /// <paramref name="element"/>, but <paramref name="link"/>, which is <paramref name="owner"/>.
        /// <paramref name="noun"/> and <paramref name="under"/> name it in an error.
        /// </summary>
        private int Row<T>(
            JsonElement element,
            string noun,
            string? under,
            string? link,
            int? owner
        )
        {
            var entityType = model.FindEntityType(typeof(T))!;
            var key = entityType.FindProperty(ID)!;

            if (
                element.ValueKind != JsonValueKind.Object
                || !element.TryGetProperty(Key(key), out var given)
                || !given.TryGetInt32(out var id)
            )
                throw new InvalidDataException(
                    $"{(noun[0] is 'o' ? "An" : "A")} {noun}{under} has no {Key(key)}."
                );

            var name = $"{char.ToUpperInvariant(noun[0])}{noun[1..]} {id}";
            var values = new Dictionary<string, object?>();

            foreach (var property in entityType.GetProperties())
            {
                values[property.Name] =
                    property.Name == link ? owner
                    : element.TryGetProperty(Key(property), out var value)
                        ? Value(name, property, value)
                    : Missing(name, noun, property, typeof(T));
            }

            if (!_rows.TryAdd(new CatalogRow(typeof(T), id), new CatalogRowImage(values)))
                throw new InvalidDataException($"The file has the {noun} {id} twice.");

            return id;
        }

        /// <summary>
        /// What a column the file leaves out holds: the model's default, the time of the restore
        /// for a time every row has (when it was made), or what a new row holds. Refused for a
        /// column every row needs a value of and nothing gives one.
        /// </summary>
        private object? Missing(string name, string noun, IProperty property, Type type)
        {
            if (!_fresh.TryGetValue(type, out var fresh))
                _fresh[type] = fresh = Activator.CreateInstance(type)!;

            var value = property.GetDefaultValue()
                ?? (
                    property.ClrType == typeof(DateTime)
                        ? now
                        : property.PropertyInfo?.GetValue(fresh)
                );

            return value is null && !property.IsNullable
                ? throw new InvalidDataException(
                    $"{name} has no {Key(property)}, which every {noun} needs."
                )
                : value;
        }

        private static object? Value(string name, IProperty property, JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Null)
                return property.IsNullable
                    ? null
                    : throw new InvalidDataException(
                        $"{name} has no {Key(property)} (null), which it needs."
                    );

            try
            {
                return value.Deserialize(property.ClrType, ValueOptions);
            }
            catch (Exception ex) when (ex is JsonException or FormatException)
            {
                var text = value.GetRawText();
                var type = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;

                throw new InvalidDataException(
                    $"{name} has {(text.Length > SHOWN_MAX_LENGTH ? text[..SHOWN_MAX_LENGTH] + "..." : text)} as its {Key(property)}, which can't be read as {type.Name}.",
                    ex
                );
            }
        }
    }
}

/// <summary>
/// A backup's rows, and the tables it holds: one taken before a table was journaled has none of
/// it, which says nothing of what that table held then.
/// </summary>
internal sealed record CatalogBackupContent(
    Dictionary<CatalogRow, CatalogRowImage> Rows,
    IReadOnlySet<Type> Tables
);
