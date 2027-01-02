using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Turbo.Assets.Nitro;

namespace Turbo.Assets.Conversion;

/// <summary>
/// What a library whose pictures are named by number holds, whatever those numbers are. A hotel
/// renames a clothing library to its own part numbers and an effect library to its effect's
/// (<see cref="FigureLibraryParts.Renumber"/>, <see cref="EffectLibraryNumbers.RenumberOwn"/>),
/// so the same file has other bytes on each. Here the numbers are counted in the order the
/// library names them, and its JSON is read for what it says rather than how it is written: a
/// file and every renumbered copy of it have one hash.
/// </summary>
public static class LibraryContent
{
    /// <summary>The number every effect library is hashed as: none an effect has.</summary>
    private const int ANY_EFFECT = 999_999_999;

    /// <summary>The hash of a clothing library, whatever numbers its parts have.</summary>
    public static string HashOfFigure(NitroBundle bundle, string name)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var counted = new Dictionary<(string Type, int Number), int>();

        foreach (var part in FigureLibraryParts.Read(bundle, name))
            counted[part] = counts[part.Type] = counts.GetValueOrDefault(part.Type) + 1;

        return HashOf(FigureLibraryParts.Renumber(bundle, name, counted));
    }

    /// <summary>The hash of an effect library, whatever number its effect has.</summary>
    public static string HashOfEffect(NitroBundle bundle, string name) =>
        HashOf(EffectLibraryNumbers.RenumberOwn(bundle, name, ANY_EFFECT));

    private static string HashOf(NitroBundle bundle)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        foreach (var (file, data) in bundle.Files.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            var content = ContentOf(file, data);

            hash.AppendData(Encoding.UTF8.GetBytes($"{file}\n{content.Length}\n"));
            hash.AppendData(content);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static byte[] ContentOf(string file, byte[] data)
    {
        if (!string.Equals(Path.GetExtension(file), ".json", StringComparison.OrdinalIgnoreCase))
            return data;

        try
        {
            return JsonNode.Parse(data) is { } json
                ? Encoding.UTF8.GetBytes(json.ToJsonString())
                : data;
        }
        catch (JsonException)
        {
            // A file the client does not read either: its bytes are all it is.
            return data;
        }
    }
}
