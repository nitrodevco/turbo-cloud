using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Gamedata.Effects;
using Turbo.Gamedata.Figures;
using Turbo.Gamedata.Furniture;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Packs;

namespace Turbo.Gamedata;

/// <summary><see cref="IContentNumbers"/> from the hotel's figure data, effects and pet types.</summary>
internal sealed class ContentNumberReader(IDbContextFactory<TurboDbContext> dbCtxFactory)
    : IContentNumbers
{
    public async Task<ContentNumbers> ReadAsync(CancellationToken ct)
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var pieces = await dbCtx
            .FigureSets.AsNoTracking()
            .Where(x => x.Name != null)
            .ToDictionaryAsync(x => x.Id, x => x.Name!, ct)
            .ConfigureAwait(false);
        var effects = await dbCtx
            .AvatarEffects.AsNoTracking()
            .Where(x => x.HabboId == null)
            .ToDictionaryAsync(x => x.Id, x => x.Library, ct)
            .ConfigureAwait(false);
        var pets = await dbCtx
            .PetTypes.AsNoTracking()
            .Select(x => new
            {
                x.Id,
                x.Library,
                x.HabboId,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return new ContentNumbers(
            new Dictionary<ContentNumberKind, ContentNumberTable>
            {
                [ContentNumberKind.Piece] = new(
                    pieces,
                    await HabboClothingFurni.MovedSetsAsync(dbCtx, ct).ConfigureAwait(false)
                ),
                [ContentNumberKind.Color] = new(
                    [],
                    await MovedColorsAsync(dbCtx, ct).ConfigureAwait(false)
                ),
                [ContentNumberKind.Effect] = new(
                    effects,
                    await HabboEffectNumbers.MovedAsync(dbCtx, ct).ConfigureAwait(false)
                ),
                [ContentNumberKind.Pet] = new(
                    pets.Where(x => x.HabboId is null).ToDictionary(x => x.Id, x => x.Library),
                    pets.Where(x => x.HabboId is { } habbo && habbo != x.Id)
                        .ToDictionary(x => x.HabboId!.Value, x => x.Id)
                ),
            }
        );
    }

    /// <summary>
    /// The hotel's number for each of Habbo's colours that has another than Habbo's. A colour is
    /// keyed by its palette too, and an outfit names it by its number alone.
    /// </summary>
    private static async Task<Dictionary<int, int>> MovedColorsAsync(
        TurboDbContext dbCtx,
        CancellationToken ct
    )
    {
        var moved = new Dictionary<int, int>();

        foreach (
            var color in await dbCtx
                .HabboFigures.AsNoTracking()
                .Where(x => x.Kind == FigureRecordKind.Color && x.FigureId != null)
                .Select(x => new { x.Key, x.FigureId })
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
            if (
                int.TryParse(
                    color.Key.AsSpan(color.Key.IndexOf('/') + 1),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var habbo
                )
                && color.FigureId is { } ours
                && ours != habbo
            )
                moved.TryAdd(habbo, ours);

        return moved;
    }
}
