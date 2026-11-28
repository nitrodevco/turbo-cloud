using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Primitives.Players;

namespace Turbo.Database.Extensions;

/// <summary>
/// Who holds a name. A name is held by the player whose name it is and by the player who keeps
/// it reserved after a paid name change (<c>player_reserved_names</c>), and every way a name is
/// taken (signing up, the new user flow, a paid change) asks here, so a reserved name is
/// refused the same everywhere. Keys are <see cref="PlayerNames.Key"/>.
/// </summary>
public static class PlayerNameExtensions
{
    /// <summary>The id of the player who holds <paramref name="nameKey"/>, or null when nobody does.</summary>
    public static async Task<int?> FindNameHolderAsync(
        this TurboDbContext db,
        string nameKey,
        CancellationToken ct
    ) =>
        await db
            .Players.AsNoTracking()
            .Where(x => x.NameKey == nameKey)
            .Select(x => (int?)x.Id)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false)
        ?? await db
            .PlayerReservedNames.AsNoTracking()
            .Where(x => x.NameKey == nameKey)
            .Select(x => (int?)x.PlayerEntityId)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

    /// <summary>Whether anyone holds <paramref name="nameKey"/>.</summary>
    public static async Task<bool> IsNameHeldAsync(
        this TurboDbContext db,
        string nameKey,
        CancellationToken ct
    ) => await db.FindNameHolderAsync(nameKey, ct).ConfigureAwait(false) is not null;

    /// <summary>Those of <paramref name="nameKeys"/> that someone holds.</summary>
    public static async Task<HashSet<string>> FindHeldNameKeysAsync(
        this TurboDbContext db,
        IReadOnlyCollection<string> nameKeys,
        CancellationToken ct
    )
    {
        var named = await db
            .Players.AsNoTracking()
            .Where(x => nameKeys.Contains(x.NameKey))
            .Select(x => x.NameKey)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var reserved = await db
            .PlayerReservedNames.AsNoTracking()
            .Where(x => nameKeys.Contains(x.NameKey))
            .Select(x => x.NameKey)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return [with(StringComparer.Ordinal), .. named, .. reserved];
    }
}
