using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Gamedata.Furniture;

/// <summary>
/// Habbo's clothing furni in the hotel's numbers. A clothing furni's <c>customparams</c> list the
/// pieces it gives, by Habbo's numbers. A piece of Habbo's whose number the hotel had given to
/// another is a row under a number of its own (<c>habbo_figure_records.figure_id</c>), and the
/// furni that gives it must name that number: the client shows the piece, and the server gives
/// it, by what the furni's own data says. So one of Habbo's items is read in the hotel's numbers
/// before it is compared and kept, and what the hotel has and what Habbo had last are in them too.
/// </summary>
internal static class HabboClothingFurni
{
    /// <summary>The hotel's number for each of Habbo's pieces that has another than Habbo's.</summary>
    public static async Task<Dictionary<int, int>> MovedSetsAsync(
        TurboDbContext dbCtx,
        CancellationToken ct
    )
    {
        var pieces = await dbCtx
            .HabboFigures.AsNoTracking()
            .Where(x => x.Kind == FigureRecordKind.Set && x.FigureId != null)
            .Select(x => new { x.Key, x.FigureId })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var moved = new Dictionary<int, int>();

        foreach (var piece in pieces)
            if (
                int.TryParse(
                    piece.Key,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var habbo
                )
                && piece.FigureId is { } ours
                && ours != habbo
            )
                moved[habbo] = ours;

        return moved;
    }

    /// <summary>
    /// One of Habbo's items with the pieces a clothing furni gives named by the hotel's numbers.
    /// The item is changed where it is; any other item, and one that names no piece that moved,
    /// is left as it is.
    /// </summary>
    public static void InHotelNumbers(JsonObject habbo, IReadOnlyDictionary<int, int> moved)
    {
        if (
            moved.Count == 0
            || FurnitureValues.ToInt(
                habbo[FurnitureRecords.SPECIAL_TYPE_KEY],
                FurnitureRecords.SPECIAL_TYPE_KEY
            ) != (int)FurnitureCategory.FigurePurchasableSet
            || FurnitureValues.ToText(
                habbo[FurnitureRecords.CUSTOM_PARAMS_KEY],
                FurnitureRecords.CUSTOM_PARAMS_KEY
            )
                is not { } given
        )
            return;

        var ours = PurchasableClothing.Write(given, piece =>
            int.TryParse(piece, NumberStyles.None, CultureInfo.InvariantCulture, out var habbos)
            && moved.TryGetValue(habbos, out var number)
                ? number.ToString(CultureInfo.InvariantCulture)
                : piece
        );

        if (!ReferenceEquals(ours, given))
            habbo[FurnitureRecords.CUSTOM_PARAMS_KEY] = ours;
    }
}
