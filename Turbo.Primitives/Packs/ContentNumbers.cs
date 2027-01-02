using System;
using System.Collections.Generic;

namespace Turbo.Primitives.Packs;

/// <summary>
/// What the hotel numbers, as it is now: its clothing, its effects and its pets. A number is one
/// hotel's own, so content that names one (an outfit, a clothing furni, an effect's offer, a pet
/// in a room) is written in a pack with a name in braces where the thing is the hotel's own, and
/// Habbo's number where it is Habbo's, and read back in the numbers of the hotel it is
/// installed on. Each place asks it through <see cref="ToPack"/> and <see cref="ToHotel"/>.
/// </summary>
public sealed class ContentNumbers(
    IReadOnlyDictionary<ContentNumberKind, ContentNumberTable> tables
)
{
    /// <summary>A hotel with nothing of its own, where all of Habbo's has Habbo's number.</summary>
    public static readonly ContentNumbers Habbos = new(
        new Dictionary<ContentNumberKind, ContentNumberTable>()
    );

    /// <summary>What a pack wrote, each name in one case, so two that say the same are the same text.</summary>
    public static ContentTranslation Tidy() =>
        new(
            (_, token) =>
                ContentNumberTable.NameIn(token) is { } name
                    ? ContentNumberTable.Named(name)
                    : token
        );

    /// <summary>The hotel's numbers as a pack holds them.</summary>
    public ContentTranslation ToPack() => new((kind, token) => TableOf(kind).ToPack(token));

    /// <summary>What a pack holds in the hotel's numbers; a name the hotel has nothing under is missing.</summary>
    public ContentTranslation ToHotel() => new((kind, token) => TableOf(kind).ToHotel(token));

    /// <summary>What an item waits for that names <paramref name="token"/>, one of the hotel's own.</summary>
    internal static string WaitsFor(ContentNumberKind kind, string token)
    {
        var name = ContentNumberTable.NameIn(token) ?? token;

        return kind switch
        {
            ContentNumberKind.Piece => ContentNames.ClothingPiece(name),
            ContentNumberKind.Effect => ContentNames.Effect(name),
            ContentNumberKind.Pet => ContentNames.Pet(name),
            ContentNumberKind.Color => $"clothing colour {name}",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
    }

    private ContentNumberTable TableOf(ContentNumberKind kind) =>
        tables.TryGetValue(kind, out var table) ? table : ContentNumberTable.Empty;
}
