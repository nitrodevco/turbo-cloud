using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Primitives.Furniture.Enums;

namespace Turbo.Database.Extensions;

/// <summary>
/// Habbo's own numbers for its furni. The hotel knows a furni by its definition's id and Habbo's
/// number means nothing to it, so a capture of Habbo that names a furni by number (a reward
/// track prize, a catalogue product with no classname) is read through Habbo's records
/// (<c>habbo_furniture</c>): the number gives the classname, and the classname the definition.
/// </summary>
public static class HabboFurnitureExtensions
{
    /// <summary>
    /// The classname of Habbo's furni of each kind and number, from every release taken in.
    /// Should two of Habbo's furni have had one number, the one a later release named has it.
    /// </summary>
    public static async Task<
        Dictionary<(ProductType Type, int Number), string>
    > HabboClassNamesByNumberAsync(this TurboDbContext db, CancellationToken ct)
    {
        var rows = await db
            .HabboFurniture.AsNoTracking()
            .OrderBy(x => x.HabboReleaseEntityId)
            .ThenBy(x => x.Id)
            .Select(x => new
            {
                x.ProductType,
                x.SpriteId,
                x.ClassName,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var names = new Dictionary<(ProductType, int), string>();

        foreach (var row in rows)
            names[(row.ProductType, row.SpriteId)] = row.ClassName;

        return names;
    }
}
