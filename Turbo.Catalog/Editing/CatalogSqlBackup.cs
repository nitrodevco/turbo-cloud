using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Turbo.Database.Backups;

namespace Turbo.Catalog.Editing;

/// <summary>
/// The catalog's rows as SQL that puts its tables back has them: a database backup's
/// (<see cref="DatabaseDump"/>), mysqldump's or phpMyAdmin's, read by
/// <see cref="DatabaseDumpReader"/> without running any of it. Each column comes back as its
/// property's value through the model, as the database would give it; a column the file does not
/// have comes back as a new row would have it, and one the model does not have is left out. A
/// table the file has nothing of is not held, so a restore leaves it as it is.
/// </summary>
internal static class CatalogSqlBackup
{
    /// <summary>The longest value an error shows.</summary>
    private const int SHOWN_MAX_LENGTH = 40;

    /// <summary>
    /// The rows <paramref name="data"/>, which it closes, gives the journaled tables; a column it
    /// leaves out takes the model's default, or <paramref name="now"/> for a time every row has.
    /// Throws <see cref="InvalidDataException"/>, saying why, when it can't be read as the
    /// catalog's.
    /// </summary>
    public static CatalogBackupContent Read(
        IModel model,
        Stream data,
        DateTime now,
        CancellationToken ct
    )
    {
        var types = CatalogEditJournal.Tables.ToDictionary(
            x => model.FindEntityType(x)!.GetTableName()!,
            x => x,
            StringComparer.OrdinalIgnoreCase
        );
        IReadOnlyDictionary<string, DatabaseDumpTable> tables;

        using (var text = new StreamReader(data, Encoding.UTF8))
            tables = DatabaseDumpReader.Read(text, [.. types.Keys], ct);

        if (tables.Count == 0)
            throw new InvalidDataException(
                $"The file holds none of the catalog's tables ({string.Join(", ", types.Keys)})."
            );

        var rows = new Dictionary<CatalogRow, CatalogRowImage>();
        var held = new HashSet<Type>();

        foreach (var table in tables.Values)
        {
            var type = types[table.Name];
            var entityType = model.FindEntityType(type)!;
            var fresh = Activator.CreateInstance(type)!;
            var number = 0;

            held.Add(type);

            foreach (var columns in table.Rows)
            {
                number++;

                var values = new Dictionary<string, object?>();

                foreach (var property in entityType.GetProperties())
                {
                    var column = property.GetColumnName();

                    values[property.Name] = columns.TryGetValue(column, out var raw)
                        ? Value(table.Name, number, column, property, raw)
                        : Missing(table.Name, column, property, fresh, now);
                }

                var image = new CatalogRowImage(values);

                if (!rows.TryAdd(new CatalogRow(type, image.Id), image))
                    throw new InvalidDataException($"{table.Name} has the row {image.Id} twice.");
            }
        }

        return new CatalogBackupContent(rows, held);
    }

    /// <summary>
    /// What a column the file leaves out holds: the model's default, the time of the restore for
    /// a time every row has (when it was made), or what a new row holds. Refused for the id, and
    /// for a column every row needs a value of and nothing gives one.
    /// </summary>
    private static object? Missing(
        string table,
        string column,
        IProperty property,
        object fresh,
        DateTime now
    )
    {
        var value = property.IsPrimaryKey()
            ? null
            : property.GetDefaultValue()
                ?? (
                    property.ClrType == typeof(DateTime)
                        ? now
                        : property.PropertyInfo?.GetValue(fresh)
                );

        return value is null && !property.IsNullable
            ? throw new InvalidDataException(
                $"{table} has no {column} column, which every row needs."
            )
            : value;
    }

    /// <summary>A column's value as its property holds it, through the property's converter as the database's would be.</summary>
    private static object? Value(
        string table,
        int row,
        string column,
        IProperty property,
        object? raw
    )
    {
        if (raw is null)
            return property.IsNullable
                ? null
                : throw new InvalidDataException(
                    $"Row {row} of {table} has no {column} (NULL), which every row needs."
                );

        var converter = property.GetTypeMapping().Converter;
        var type = converter?.ProviderClrType ?? property.ClrType;

        try
        {
            var value = Parse(raw, Nullable.GetUnderlyingType(type) ?? type);

            return converter is null ? value : converter.ConvertFromProvider(value);
        }
        catch (Exception ex)
            when (ex
                    is FormatException
                        or OverflowException
                        or InvalidCastException
                        or ArgumentException
                        or JsonException
            )
        {
            var shown = raw is string text
                ? $"\"{(text.Length > SHOWN_MAX_LENGTH ? text[..SHOWN_MAX_LENGTH] + "..." : text)}\""
                : "bytes";

            throw new InvalidDataException(
                $"Row {row} of {table} has {shown} in {column}, which can't be read as {Nullable.GetUnderlyingType(type)?.Name ?? type.Name}.",
                ex
            );
        }
    }

    /// <summary>Text or bytes from the file as <paramref name="type"/>: a number, a flag, a time as UTC.</summary>
    private static object Parse(object raw, Type type)
    {
        if (raw is byte[] bytes)
            return type == typeof(byte[]) ? bytes
                : type == typeof(string) ? Encoding.UTF8.GetString(bytes)
                : throw new FormatException("Bytes are not a value of this column.");

        var text = (string)raw;

        if (type == typeof(string))
            return text;

        if (type == typeof(byte[]))
            return Encoding.UTF8.GetBytes(text);

        if (type == typeof(bool))
            return bool.TryParse(text, out var flag)
                ? flag
                : decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture) != 0;

        if (type.IsEnum)
            return long.TryParse(
                text,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var n
            )
                ? Enum.ToObject(type, n)
                : Enum.Parse(type, text, ignoreCase: true);

        if (type == typeof(DateTime))
            return DateTime.Parse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal
            );

        if (type == typeof(DateTimeOffset))
            return DateTimeOffset.Parse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal
            );

        if (type == typeof(Guid))
            return Guid.Parse(text, CultureInfo.InvariantCulture);

        if (type == typeof(TimeSpan))
            return TimeSpan.Parse(text, CultureInfo.InvariantCulture);

        if (type == typeof(double))
            return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);

        if (type == typeof(float))
            return float.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);

        return Convert.ChangeType(
            decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture),
            type,
            CultureInfo.InvariantCulture
        );
    }
}
