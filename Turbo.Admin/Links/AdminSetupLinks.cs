using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Turbo.Admin.Configuration;
using Turbo.Admin.Grains;
using Turbo.Database.Context;
using Turbo.Database.Entities.Admin;
using Turbo.Primitives.Admin.Snapshots;
using Turbo.Primitives.Players;

namespace Turbo.Admin.Links;

/// <summary>
/// The panel's setup links, over <c>admin_setup_links</c>. In a running hotel they are the admin
/// auth grain's, and everything goes through it; <c>Turbo.Main setup</c>, a program of its own,
/// makes the owner's here. Nothing is held in memory, so a link either made is good in the other,
/// and a link is spent by whoever deletes its row.
/// </summary>
public sealed class AdminSetupLinks(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IOptions<AdminConfig> config,
    TimeProvider time
)
{
    /// <summary>
    /// Whose the link of the hotel's owner is until they have picked their username on it
    /// (<see cref="ClaimAsync"/>).
    /// </summary>
    public static readonly PlayerId NOBODY_YET = new(0);

    /// <summary>
    /// A new link for the player, which works once and for <see cref="AdminConfig.SetupLinkHours"/>.
    /// For <see cref="NOBODY_YET"/> it makes whoever opens it the hotel's owner, so only the
    /// server's own command makes such a one.
    /// </summary>
    public async Task<AdminSetupLinkSnapshot> CreateAsync(PlayerId player, CancellationToken ct)
    {
        var now = UtcNow;
        var token = AdminTokens.New();
        var expiresAt = now.AddHours(config.Value.SetupLinkHours);

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        await db
            .AdminSetupLinks.Where(x => x.ExpiresAt <= now)
            .ExecuteDeleteAsync(ct)
            .ConfigureAwait(false);

        db.AdminSetupLinks.Add(
            new AdminSetupLinkEntity
            {
                PlayerEntityId = player == NOBODY_YET ? null : player.Value,
                TokenHash = AdminTokens.Hash(token),
                ExpiresAt = expiresAt,
            }
        );
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return new AdminSetupLinkSnapshot { Token = token, ExpiresAtUtc = expiresAt };
    }

    /// <summary>
    /// Whose link this is, without spending it: <see cref="NOBODY_YET"/> for the owner's, and null
    /// when it is unknown, used or expired.
    /// </summary>
    public async Task<PlayerId?> FindAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(token))
            return null;

        var hash = AdminTokens.Hash(token);
        var now = UtcNow;

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var link = await db
            .AdminSetupLinks.AsNoTracking()
            .Where(x => x.TokenHash == hash && x.ExpiresAt > now)
            .Select(x => new { x.PlayerEntityId })
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        return link is null ? null
            : link.PlayerEntityId is { } id ? new PlayerId(id)
            : NOBODY_YET;
    }

    /// <summary>
    /// Makes the owner's link the player's own, as any other setup link from then on; false when it
    /// is somebody's already, unknown, used or expired.
    /// </summary>
    public async Task<bool> ClaimAsync(string token, PlayerId player, CancellationToken ct)
    {
        var hash = AdminTokens.Hash(token);
        var now = UtcNow;

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await db
                .AdminSetupLinks.Where(x =>
                    x.TokenHash == hash && x.ExpiresAt > now && x.PlayerEntityId == null
                )
                .ExecuteUpdateAsync(x => x.SetProperty(y => y.PlayerEntityId, player.Value), ct)
                .ConfigureAwait(false) == 1;
    }

    /// <summary>
    /// Spends a link: whose it was, or null when it is unknown, used or expired, or still nobody's.
    /// </summary>
    public async Task<PlayerId?> RedeemAsync(string token, CancellationToken ct)
    {
        if (
            await FindAsync(token, ct).ConfigureAwait(false) is not { } player
            || player == NOBODY_YET
        )
            return null;

        var hash = AdminTokens.Hash(token);

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        // Of two that spend it at once, only the one that deletes the row gets in.
        return
            await db
                .AdminSetupLinks.Where(x => x.TokenHash == hash)
                .ExecuteDeleteAsync(ct)
                .ConfigureAwait(false) == 1
            ? player
            : null;
    }

    private DateTime UtcNow => time.GetUtcNow().UtcDateTime;
}
