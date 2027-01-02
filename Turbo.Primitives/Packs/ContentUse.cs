using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Players.Wallet;

namespace Turbo.Primitives.Packs;

/// <summary>
/// Something a row of the hotel names that is a row of its own (<see cref="IContentSection.UsesAsync"/>):
/// a clothing furni its piece, a piece the bundle that draws it. A new pack takes those of
/// <see cref="Rows"/> the hotel made or changed along with the row; what it has none of is
/// Habbo's or every hotel's, and the pack only names it, as <see cref="Name"/>
/// (<see cref="ContentNames"/>). <see cref="Name"/> is null for what a row may well be without
/// (a badge's description): nobody is told the pack lacks it.
/// </summary>
public sealed record ContentUse(string? Name, ImmutableArray<(string Section, string Key)> Rows)
{
    /// <summary>A furni, by its classname; either kind's when <paramref name="type"/> does not say.</summary>
    public static ContentUse Furni(string className, ProductType? type = null) =>
        new(
            ContentNames.Furni(className),
            type is { } known
                ? [(PackFurniture.SECTION, PackFurniture.KeyOf(known, className))]
                :
                [
                    (PackFurniture.SECTION, PackFurniture.KeyOf(ProductType.Floor, className)),
                    (PackFurniture.SECTION, PackFurniture.KeyOf(ProductType.Wall, className)),
                ]
        );

    /// <summary>What a floor furni does that its definition does not say, which most have none of.</summary>
    public static ContentUse Behaviour(string className) =>
        new(null, [(ContentSections.FURNITURE_BEHAVIOURS, className)]);

    /// <summary>An asset bundle, by the folder of its kind and its name.</summary>
    public static ContentUse Bundle(string folder, string name)
    {
        var key = PackBundles.KeyOf(folder, name);

        return new(ContentNames.Bundle(key), [(PackBundles.SECTION, key)]);
    }

    /// <summary>A currency, by its key (<see cref="CurrencyKeys.KeyOf"/>); nothing for one every hotel has.</summary>
    public static IEnumerable<ContentUse> Currency(string key) =>
        CurrencyKeys.EVERY_HOTELS.Contains(key)
            ? []
            : [new(ContentNames.Currency(key), [(ContentSections.CURRENCIES, key)])];

    /// <summary>A catalog page, by its internal name.</summary>
    public static ContentUse CatalogPage(string name) =>
        new(ContentNames.CatalogPage(name), [(ContentSections.CATALOG_PAGES, name)]);

    /// <summary>A chat style, by the id the client knows its bubble by.</summary>
    public static ContentUse ChatStyle(string id) =>
        new(ContentNames.ChatStyle(id), [(ContentSections.CHAT_STYLES, id)]);

    /// <summary>A picture of the image library, by its path there (<c>catalogue/spring.gif</c>).</summary>
    public static ContentUse Picture(string path) =>
        new(ContentNames.Picture(path), [(ContentSections.IMAGES, path)]);

    /// <summary>One of the external texts, which a hotel that lacks it may have under Habbo's value.</summary>
    public static ContentUse Text(string key) => new(null, [(ContentSections.TEXTS, key)]);

    /// <summary>A badge, by its code: its picture, and what it is called and says, by its own code or its levels'.</summary>
    public static IEnumerable<ContentUse> Badge(string code)
    {
        yield return new(
            ContentNames.BadgePicture(code),
            [(ContentSections.IMAGES, $"{ImageLibraryPaths.BADGES}{code}.gif")]
        );

        foreach (var key in AchievementBadgeCodes.TextKeysOf(code))
            yield return Text(key);
    }

    /// <summary>
    /// The clothing, effects and pets of the hotel's own that <paramref name="read"/> comes by:
    /// it is given a translation to put over the row, as the row's own section does to write its
    /// numbers, and each name in braces that meets is one (<see cref="ContentNumberTable"/>).
    /// </summary>
    public static ImmutableArray<ContentUse> Numbered(Action<ContentTranslation> read)
    {
        var uses = ImmutableArray.CreateBuilder<ContentUse>();

        read(
            new ContentTranslation(
                (kind, token) =>
                {
                    if (
                        ContentNumberTable.NameIn(token) is { } name
                        && OfNumber(kind, name) is { } use
                    )
                        uses.Add(use);

                    return token;
                }
            )
        );

        return uses.ToImmutable();
    }

    private static ContentUse? OfNumber(ContentNumberKind kind, string name) =>
        kind switch
        {
            ContentNumberKind.Piece => new(
                ContentNames.ClothingPiece(name),
                [(ContentSections.CLOTHING, name)]
            ),
            ContentNumberKind.Effect => new(
                ContentNames.Effect(name),
                [(ContentSections.EFFECTS, name)]
            ),
            ContentNumberKind.Pet => new(ContentNames.Pet(name), [(ContentSections.PETS, name)]),
            // A pack brings no colours.
            _ => null,
        };
}
