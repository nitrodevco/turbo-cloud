using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Gamedata;

namespace Turbo.Gamedata.Furniture;

/// <summary>
/// The sprite ids a new definition can take: the number the client knows a furni by, counted
/// apart for floor and wall. Habbo's furni take Habbo's; everything else gets one from
/// <see cref="CustomNumbers.FURNI_START"/> up, above every one the hotel's definitions and
/// Habbo's items use.
/// </summary>
internal sealed class FurnitureNumbers
{
    private readonly HashSet<(ProductType Type, int SpriteId)> _taken = [];
    private readonly Dictionary<ProductType, int> _highest = [];

    /// <summary>The numbers as the hotel's definitions and Habbo's records hold them now.</summary>
    public static async Task<FurnitureNumbers> LoadAsync(TurboDbContext dbCtx, CancellationToken ct)
    {
        var numbers = new FurnitureNumbers();

        foreach (
            var row in await dbCtx
                .FurnitureDefinitions.AsNoTracking()
                .Select(x => new { x.ProductType, x.SpriteId })
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
            numbers.Take(row.ProductType, row.SpriteId);

        foreach (
            var highest in await dbCtx
                .HabboFurniture.AsNoTracking()
                .GroupBy(x => x.ProductType)
                .Select(x => new { ProductType = x.Key, SpriteId = x.Max(y => y.SpriteId) })
                .ToListAsync(ct)
                .ConfigureAwait(false)
        )
            numbers.PassOver(highest.ProductType, highest.SpriteId);

        return numbers;
    }

    /// <summary>A definition has the number.</summary>
    public void Take(ProductType type, int spriteId)
    {
        _taken.Add((type, spriteId));
        PassOver(type, spriteId);
    }

    /// <summary>One of Habbo's items has the number: still free for that item, and for no other.</summary>
    public void PassOver(ProductType type, int spriteId) =>
        _highest[type] = Math.Max(Highest(type), spriteId);

    /// <summary>Takes the next number of the hotel's own.</summary>
    public int TakeNext(ProductType type)
    {
        var next = Highest(type) + 1;

        Take(type, next);

        return next;
    }

    /// <summary>Takes Habbo's number for one of its items, or the next of the hotel's own when a definition has it.</summary>
    public int TakeHabbos(ProductType type, int spriteId)
    {
        if (_taken.Contains((type, spriteId)))
            return TakeNext(type);

        Take(type, spriteId);

        return spriteId;
    }

    private int Highest(ProductType type) =>
        _highest.GetValueOrDefault(type, CustomNumbers.FURNI_START - 1);
}
