using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Turbo.Primitives.Rooms.Wired;

namespace Turbo.Rooms.Wired.Link;

/// <summary>
/// How the dataframe boxes store their rows, as the AS3 editor writes and checks them
/// (WIN63-202610201032 <c>LinkDataframeCodec.as</c>): the text is a JSON array of
/// <c>[key, text]</c> pairs, one per row in use; keys are normalised to lower-case word
/// characters, 1 to 40 of them.
/// </summary>
public static partial class WiredLinkDataframe
{
    public const int MAX_TEXT_BYTES = 3000;
    public const int MAX_MESSAGE_BYTES = 200;
    public const int MAX_KEY_LENGTH = 40;

    /// <summary>The <paramref name="count"/> rows of <paramref name="text"/>, or null when it does not hold exactly that many.</summary>
    public static List<(string Key, string Text)>? Decode(string? text, int count)
    {
        if (count < 0 || count > WiredLinkBoxes.MAX_ROWS)
            return null;

        if (string.IsNullOrEmpty(text))
            return count == 0 ? [] : null;

        try
        {
            using var doc = JsonDocument.Parse(text);

            if (
                doc.RootElement.ValueKind != JsonValueKind.Array
                || doc.RootElement.GetArrayLength() != count
            )
                return null;

            var rows = new List<(string, string)>(count);

            foreach (var row in doc.RootElement.EnumerateArray())
            {
                if (
                    row.ValueKind != JsonValueKind.Array
                    || row.GetArrayLength() != 2
                    || row[0].ValueKind != JsonValueKind.String
                    || row[1].ValueKind != JsonValueKind.String
                )
                    return null;

                rows.Add((row[0].GetString()!, row[1].GetString()!));
            }

            return rows;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Underscores and spaces as one, trimmed, lower case (AS3 <c>normalizeKey</c>).</summary>
    public static string NormalizeKey(string key) =>
        key.Replace('_', ' ').Trim(TrimmedChars).Replace(' ', '_').ToLowerInvariant();

    public static string? KeyError(string key)
    {
        key = NormalizeKey(key);

        if (key.Length == 0 || key.Length > MAX_KEY_LENGTH)
            return WiredSaveErrors.LINK_KEY_LENGTH;

        return WordRegex().IsMatch(key) ? null : WiredSaveErrors.VARIABLE_NAME_SYNTAX;
    }

    public static string? PlaceholderError(string name)
    {
        if (name.Length == 0 || name.Length > MAX_KEY_LENGTH)
            return WiredSaveErrors.PLACEHOLDER_NAME_LENGTH;

        if (!WordRegex().IsMatch(name))
            return WiredSaveErrors.PLACEHOLDER_NAME_SYNTAX;

        return string.Equals(
            name,
            WiredPlaceholderText.TRIGGER_TEXT_NAME,
            StringComparison.OrdinalIgnoreCase
        )
            ? WiredSaveErrors.PLACEHOLDER_RESERVED
            : null;
    }

    /// <summary>
    /// The size limits of a stored dataframe (AS3 <c>storageError</c>): the text at most 3000
    /// UTF-8 bytes, the ints joined with "|" at most 400 characters, the variable ids 240.
    /// </summary>
    public static string? StorageError(
        string text,
        IEnumerable<int> ints,
        IEnumerable<string> ids
    ) =>
        WiredLinkBoxes.Utf8Length(text) > MAX_TEXT_BYTES
        || string.Join("|", ints).Length > 400
        || string.Join("|", ids).Length > 240
            ? WiredSaveErrors.LINK_CONFIGURATION_TOO_LARGE
            : null;

    /// <summary>The control characters and space the AS3 trims (<c>/^[\x00- ]+|[\x00- ]+$/</c>).</summary>
    private static readonly char[] TrimmedChars =
    [
        .. Enumerable.Range(0, 0x21).Select(x => (char)x),
    ];

    [GeneratedRegex(@"^[A-Za-z0-9_]+\z")]
    private static partial Regex WordRegex();
}
