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
/// auth grain's, and everything goes through it; <c>Turbo.Main setup</c>, which runs with the
/// server stopped, makes the owner's here. Nothing is held in memory, so a link either made is
/// good in the other, and a link is spent by whoever deletes its row.
/// </summary>
public sealed class AdminSetupLinks(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IOptions<AdminConfig> config,
    TimeProvider time
)
{
    /// <summary>A new link for the player, which works once and for <see cref="AdminConfig.SetupLinkHours"/>.</summary>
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
                PlayerEntityId = player.Value,
                TokenHash = AdminTokens.Hash(token),
                ExpiresAt = expiresAt,
            }
        );
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return new AdminSetupLinkSnapshot { Token = token, ExpiresAtUtc = expiresAt };
    }

    /// <summary>Whose link this is, without spending it; null when unknown, used or expired.</summary>
    public async Task<PlayerId?> FindAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(token))
            return null;

        var hash = AdminTokens.Hash(token);
        var now = UtcNow;

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var player = await db
            .AdminSetupLinks.AsNoTracking()
            .Where(x => x.TokenHash == hash && x.ExpiresAt > now)
            .Select(x => (int?)x.PlayerEntityId)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        return player is { } id ? new PlayerId(id) : null;
    }

    /// <summary>Spends a link: whose it was, or null when it is unknown, used or expired.</summary>
    public async Task<PlayerId?> RedeemAsync(string token, CancellationToken ct)
    {
        if (await FindAsync(token, ct).ConfigureAwait(false) is not { } player)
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
