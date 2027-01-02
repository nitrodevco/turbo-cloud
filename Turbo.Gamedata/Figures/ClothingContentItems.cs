using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Turbo.Database.Entities.Gamedata;
using Turbo.Habbo.Files;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Gamedata.Figures;

/// <summary>
/// Between a piece of clothing as a pack holds it (<see cref="ClothingContentItem"/>) and as the
/// hotel does: the row it reads back from, and the record it is saved as
/// (<see cref="FigureRecords"/>).
/// </summary>
internal static class ClothingContentItems
{
    private const string ANYONE = "U";

    /// <summary>
    /// The item whole, and written as the hotel's own piece reads back: what it may leave out
    /// said or, where that is what nearly every piece has, left out. Throws
    /// <see cref="ArgumentException"/>, with why, for one that makes no piece.
    /// </summary>
    public static ClothingContentItem Normalize(ClothingContentItem item)
    {
        var key = item.Key?.Trim() ?? string.Empty;

        if (!PieceNames.IsValid(key))
            throw new ArgumentException(
                $"Its key is up to {FigureSetEntity.NAME_MAX_LENGTH} small letters, digits, _ - and ., and begins with a letter or a digit."
            );

        if (item.Parts is not { Count: > 0 } parts)
            throw new ArgumentException($"{key} has no parts.");

        var access = item.Access?.Trim() ?? ClothingContentItem.EVERYONE;

        switch (access)
        {
            case ClothingContentItem.EVERYONE when item.Club is > 0:
                throw new ArgumentException(
                    $"{key} is for everyone and for a club level: its access is {ClothingContentItem.CLUB}."
                );
            case ClothingContentItem.CLUB when item.Club is <= 0:
                throw new ArgumentException($"{key} is for the club: its level is from 1.");
            case ClothingContentItem.EVERYONE
            or ClothingContentItem.CLUB
            or ClothingContentItem.OWNED:
                break;
            default:
                throw new ArgumentException(
                    $"{key}'s access is {ClothingContentItem.EVERYONE}, {ClothingContentItem.CLUB} or {ClothingContentItem.OWNED}, not {access}."
                );
        }

        var whole = item with
        {
            Key = key,
            Type = item.Type?.Trim(),
            Gender = item.Gender?.Trim().ToUpperInvariant() ?? ANYONE,
            Access = access,
            Club = ClubOf(access, LevelOf(access, item.Club)),
            Selectable = item.Selectable is false ? false : null,
            Preselectable = item.Preselectable is true ? true : null,
            Hides = item.Hides is { Count: > 0 } hides ? hides : null,
            Parts = [.. parts.Select(x => Normalize(key, x))],
        };

        // What a record can't hold is the file's fault, whatever numbers its parts get here.
        var record = FigureRecords.Normalize(FigureRecordKind.Set, Record(whole, 0, _ => 0));

        return FigureRowWriter.Refusal(FigureRecordKind.Set, record) is { } refusal
            ? throw new ArgumentException(refusal)
            : whole;
    }

    private static ClothingContentPart Normalize(string key, ClothingContentPart part)
    {
        var bundle = part.Bundle?.Trim().ToLowerInvariant();

        if (
            bundle is { Length: 0 }
            || (bundle is null) != (part.Number is null)
            || (bundle is null) == (part.Habbo is null)
        )
            throw new ArgumentException(
                $"A part of {key} is named by its bundle and its number there, or by habbo and Habbo's number."
            );

        if (part.Number is < 0 || part.Habbo is < 0 || part.Layer < 0 || part.Colour < 0)
            throw new ArgumentException($"A part of {key} has a number below 0.");

        return part with
        {
            Bundle = bundle,
            Type = part.Type?.Trim(),
        };
    }

    /// <summary>One of the hotel's pieces as a pack would hold it; its parts must be loaded, each with its part.</summary>
    public static ClothingContentItem Of(FigureSetEntity piece)
    {
        var access =
            piece.Sellable ? ClothingContentItem.OWNED
            : piece.Club > 0 ? ClothingContentItem.CLUB
            : ClothingContentItem.EVERYONE;
        var hides = FigureRows.HiddenLayers(piece.HiddenLayers);

        return new ClothingContentItem
        {
            Key = piece.Name,
            Type = piece.Type,
            Gender = piece.Gender,
            Access = access,
            Club = ClubOf(access, piece.Club),
            Selectable = piece.Selectable ? null : false,
            Preselectable = piece.Preselectable ? true : null,
            Hides = hides.Length == 0 ? null : hides,
            Parts =
            [
                .. (piece.Parts ?? [])
                    .OrderBy(x => x.Position)
                    .ThenBy(x => x.Id)
                    .Select(x => new ClothingContentPart
                    {
                        Bundle = IsHabbo(x.Part!) ? null : x.Part!.Library?.ToLowerInvariant(),
                        Habbo = x.Part!.HabboId,
                        Type = x.Part.Type,
                        Number = IsHabbo(x.Part) ? null : x.Part.FileId ?? x.Part.Number,
                        Layer = x.Index,
                        Colour = x.Colorable ? x.ColorIndex : 0,
                    }),
            ],
        };
    }

    /// <summary>Whether a pack can hold the piece: each of its parts is Habbo's or drawn by a bundle, and none is a pet's.</summary>
    public static bool CanHold(FigureSetEntity piece) =>
        piece.Parts is { Count: > 0 } parts
        && parts.All(x =>
            (IsHabbo(x.Part!) || x.Part!.Library is not null)
            && x is { PaletteMapId: null, Breed: null }
        );

    private static bool IsHabbo(FigurePartEntity part) => part.HabboId is not null;

    /// <summary>The record the item is saved as; <paramref name="numberOf"/> is the hotel's number of a part.</summary>
    /// <param name="id">The piece's number; null for a new one.</param>
    public static JsonObject Record(
        ClothingContentItem item,
        int? id,
        Func<ClothingContentPart, int> numberOf
    )
    {
        var record = new JsonObject
        {
            [FigureRecords.TYPE] = item.Type,
            [FigureRecords.GENDER] = item.Gender,
            [FigureRecords.CLUB] = LevelOf(item.Access!, item.Club),
            [FigureRecords.COLORABLE] = item.Parts!.Any(x => x.Colour > 0),
            [FigureRecords.SELECTABLE] = item.Selectable ?? true,
            [FigureRecords.PRESELECTABLE] = item.Preselectable ?? false,
            [FigureRecords.SELLABLE] = item.Access == ClothingContentItem.OWNED,
            [FigureRecords.PARTS] = new JsonArray([
                .. item.Parts!.Select(x =>
                    (JsonNode)
                        new JsonObject
                        {
                            [FigureRecords.ID] = numberOf(x),
                            [FigureRecords.TYPE] = x.Type,
                            [FigureRecords.COLORABLE] = x.Colour > 0,
                            [FigureRecords.INDEX] = x.Layer,
                            [FigureRecords.COLOR_INDEX] = x.Colour,
                        }
                ),
            ]),
            [FigureRecords.HIDDEN_LAYERS] = new JsonArray([
                .. (item.Hides ?? []).Select(x => (JsonNode)x),
            ]),
        };

        if (id is { } number)
            record[FigureRecords.ID] = number;

        return record;
    }

    /// <summary>The club level a piece takes: the first for one of the club's that names none.</summary>
    private static int LevelOf(string access, int? club) =>
        club ?? (access == ClothingContentItem.CLUB ? 1 : 0);

    /// <summary>The level as an item says it: left out where <see cref="LevelOf"/> reads it back.</summary>
    private static int? ClubOf(string access, int level) =>
        level == LevelOf(access, null) ? null : level;
}
