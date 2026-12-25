using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Database.Entities;

namespace Turbo.Gamedata;

/// <summary>
/// What a table of the gamedata stands at, as cheaply as the database can say it, so that what is
/// made from its rows is made again only once they changed. Every import, edit and rollback the
/// gamedata makes is a change set: the newest one, and how many there are, for one another server
/// commits after a newer one. Rows added or removed without one show in how many rows there are
/// and the newest.
/// </summary>
internal sealed record RowsStamp(int ChangeSets, int? ChangeSet, int Rows, int? MaxId)
{
    /// <summary>
    /// The stamp of these rows. Read it before the rows: a change made in between is then seen
    /// the next time.
    /// </summary>
    public static async Task<RowsStamp> ReadAsync<T>(
        TurboDbContext dbCtx,
        IQueryable<T> rows,
        CancellationToken ct
    )
        where T : TurboEntity
    {
        var changeSets = dbCtx.GamedataChangeSets.AsNoTracking().Select(x => x.Id);
        var ids = rows.AsNoTracking().Select(x => x.Id);

        return new RowsStamp(
            await changeSets.CountAsync(ct).ConfigureAwait(false),
            await changeSets.MaxAsync(x => (int?)x, ct).ConfigureAwait(false),
            await ids.CountAsync(ct).ConfigureAwait(false),
            await ids.MaxAsync(x => (int?)x, ct).ConfigureAwait(false)
        );
    }
}
