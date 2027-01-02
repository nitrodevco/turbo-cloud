using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Database.Entities.Security;
using Turbo.Primitives.Authentication;

namespace Turbo.Authentication;

/// <summary>
/// The player a login ticket is for. A ticket that has run out is refused and removed; one that is
/// not reusable is removed by the login that uses it, and only one login can use it.
/// </summary>
public sealed class AuthenticationService(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    TimeProvider timeProvider
) : IAuthenticationService
{
    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory = dbCtxFactory;

    public async Task<int> FindPlayerIdFromTicketAsync(
        string ticket,
        CancellationToken ct = default
    )
    {
        if (ticket is null || ticket.Length == 0)
            return 0;

        var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        if (dbCtx.SecurityTickets is null)
            return 0;

        var entity = await FindAsync(dbCtx, ticket, ct).ConfigureAwait(false);

        return entity is null || HasRunOut(entity) ? 0 : entity.PlayerEntityId;
    }

    public async Task<int> GetPlayerIdFromTicketAsync(string ticket, CancellationToken ct = default)
    {
        if (ticket is null || ticket.Length == 0)
            return 0;

        var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);

        try
        {
            if (dbCtx.SecurityTickets is null)
                return 0;

            var entity = await FindAsync(dbCtx, ticket, ct).ConfigureAwait(false);

            if (entity is null)
                return 0;

            if (HasRunOut(entity))
            {
                await dbCtx
                    .SecurityTickets.Where(x => x.Id == entity.Id)
                    .ExecuteDeleteAsync(ct)
                    .ConfigureAwait(false);

                return 0;
            }

            // Used up by this login: whichever of two logins with it removes it gets in.
            if (
                !entity.IsLocked
                && await dbCtx
                    .SecurityTickets.Where(x => x.Id == entity.Id)
                    .ExecuteDeleteAsync(ct)
                    .ConfigureAwait(false) == 0
            )
                return 0;

            return entity.PlayerEntityId;
        }
        finally
        {
            await dbCtx.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The row a ticket is for. An issued ticket is stored as its hash, one written by something
    /// else (a CMS) as it was written, and a stored hash is never itself a ticket, so a copy of
    /// the table can't be replayed. The database only narrows it down: its collation calls
    /// <c>SHA256:ab</c> and <c>sha256:ab</c> equal, so which row it is gets decided here, exactly.
    /// </summary>
    private static async Task<SecurityTicketEntity?> FindAsync(
        TurboDbContext dbCtx,
        string ticket,
        CancellationToken ct
    )
    {
        var hashed = SecurityTicketEntity.Hash(ticket);
        var rows = await dbCtx
            .SecurityTickets.AsNoTracking()
            .Where(x => x.Ticket == hashed || x.Ticket == ticket)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return rows.Find(x => string.Equals(x.Ticket, hashed, StringComparison.Ordinal))
            ?? rows.Find(x =>
                string.Equals(x.Ticket, ticket, StringComparison.Ordinal)
                && !x.Ticket.StartsWith(
                    SecurityTicketEntity.HASH_PREFIX,
                    StringComparison.OrdinalIgnoreCase
                )
            );
    }

    private bool HasRunOut(SecurityTicketEntity entity) =>
        entity.ExpiresAt is { } expires && expires <= timeProvider.GetUtcNow().UtcDateTime;
}
