using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities;
using Turbo.Database.Entities.Gamedata;

namespace Turbo.Gamedata.Habbo;

/// <summary>Finding the versions of Habbo's files a check kept (<see cref="IHabboVersionEntity"/>).</summary>
internal static class HabboVersions
{
    /// <summary>The domain's versions, the newest first.</summary>
    public static IQueryable<T> Latest<T>(this IQueryable<T> versions, string domain)
        where T : TurboEntity, IHabboVersionEntity =>
        versions.Where(x => x.Domain == domain).OrderByDescending(x => x.Id);

    /// <summary>The version <paramref name="id"/>, or the domain's newest when none is named.</summary>
    public static Task<T?> FindOrLatestAsync<T>(
        this IQueryable<T> versions,
        int? id,
        string domain,
        CancellationToken ct
    )
        where T : TurboEntity, IHabboVersionEntity =>
        id is { } wanted
            ? versions.FirstOrDefaultAsync(x => x.Id == wanted, ct)
            : versions.Latest(domain).FirstOrDefaultAsync(ct);

    /// <summary>
    /// Deletes every version but each domain's newest <paramref name="keep"/>, never the newest;
    /// how many went. The files are megabytes each and only the newest is read.
    /// </summary>
    public static async Task<int> DeleteOldAsync<T>(
        this IQueryable<T> versions,
        int keep,
        CancellationToken ct
    )
        where T : TurboEntity, IHabboVersionEntity
    {
        var kept = await versions
            .Select(x => new { x.Id, x.Domain })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var old = kept.GroupBy(x => x.Domain)
            .SelectMany(x => x.OrderByDescending(v => v.Id).Skip(Math.Max(1, keep)))
            .Select(x => x.Id)
            .ToList();

        return old.Count == 0
            ? 0
            : await versions
                .Where(x => old.Contains(x.Id))
                .ExecuteDeleteAsync(ct)
                .ConfigureAwait(false);
    }
}
