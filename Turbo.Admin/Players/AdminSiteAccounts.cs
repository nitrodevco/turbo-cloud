using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Contracts.Hotel;
using Turbo.Database.Context;
using Turbo.Primitives.Players;

namespace Turbo.Admin.Players;

/// <summary>
/// The public site's side of a player's account, as staff change it: the Discord account linked to
/// them, and their sign-ins to the site. Rows of the site's own tables; no grain holds them.
/// Linking one is for an admin's own account, while they are set up (<c>Turbo.Main setup</c>, the
/// panel's setup page): whoever has the Discord account signs in as the player from then on.
/// </summary>
public sealed class AdminSiteAccounts(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IHotelPlayers players
)
{
    /// <summary>Where Discord shows someone their own id, for whoever is asked for it.</summary>
    public const string DISCORD_ID_HELP =
        "In Discord, turn on Settings > Advanced > Developer Mode, then right-click your name and pick Copy User ID.";

    // A snowflake: Discord's first accounts have 17 digits, and 64 bits are never more than 20.
    private const int DISCORD_ID_MIN_DIGITS = 17;
    private const int DISCORD_ID_MAX_DIGITS = 20;

    /// <summary>Whether it can be a Discord user's id; a username, which people type instead, can't.</summary>
    public static bool IsDiscordId(string id) =>
        id.Length is >= DISCORD_ID_MIN_DIGITS and <= DISCORD_ID_MAX_DIGITS
        && id.All(char.IsAsciiDigit);

    /// <summary>Whether the player has a Discord account linked.</summary>
    public async Task<bool> HasDiscordAsync(PlayerId player, CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await db
            .PlayerDiscordLinks.AnyAsync(x => x.PlayerEntityId == player.Value, ct)
            .ConfigureAwait(false);
    }

    /// <summary>Why the Discord account can't be linked to the player, in words; null when it can, or is.</summary>
    public async Task<string?> DiscordRefusalAsync(
        PlayerId player,
        string discordId,
        CancellationToken ct
    ) => (await LookAsync(player, discordId, ct).ConfigureAwait(false)).Refused;

    /// <summary>
    /// Links the Discord account to the player, who signs in to the hotel with it from then on. Why
    /// not, in words, or null when it is linked now or was before. It takes no account from another
    /// player, nor swaps the player's own: that is unlinked first, by staff who may.
    /// </summary>
    public async Task<string?> LinkDiscordAsync(
        PlayerId player,
        string discordId,
        CancellationToken ct
    )
    {
        var (linked, refused) = await LookAsync(player, discordId, ct).ConfigureAwait(false);

        if (linked || refused is not null)
            return refused;

        // Their username there is not known until they sign in with it, which fills it in.
        var outcome = await players
            .LinkIdentityAsync(
                player,
                HotelIdentity.Discord(discordId, string.Empty),
                replace: false,
                ct
            )
            .ConfigureAwait(false);

        return outcome is IdentityLinkOutcome.Linked or IdentityLinkOutcome.AlreadyLinked
            ? null
            : "That Discord account could not be linked. Try again.";
    }

    private async Task<(bool Linked, string? Refused)> LookAsync(
        PlayerId player,
        string discordId,
        CancellationToken ct
    )
    {
        if (!IsDiscordId(discordId))
            return (
                false,
                $"A Discord user ID is {DISCORD_ID_MIN_DIGITS} to {DISCORD_ID_MAX_DIGITS} digits, not a username. {DISCORD_ID_HELP}"
            );

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var links = await db
            .PlayerDiscordLinks.AsNoTracking()
            .Where(x => x.DiscordId == discordId || x.PlayerEntityId == player.Value)
            .Select(x => new
            {
                x.PlayerEntityId,
                x.DiscordId,
                x.PlayerEntity.Name,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        if (links.Find(x => x.DiscordId == discordId) is { } held)
            return held.PlayerEntityId == player.Value
                ? (true, null)
                : (
                    false,
                    $"That Discord account is already {held.Name}'s. Unlink it on their page in the admin panel first."
                );

        return links.Count == 0
            ? (false, null)
            : (
                false,
                $"{links[0].Name} already has another Discord account linked. Unlink it on their page in the admin panel first."
            );
    }

    /// <summary>Unlinks the player's Discord account and ends their site sign-ins; false when none was linked.</summary>
    public async Task<bool> UnlinkDiscordAsync(PlayerId player, CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var unlinked = await db
            .PlayerDiscordLinks.Where(x => x.PlayerEntityId == player.Value)
            .ExecuteDeleteAsync(ct)
            .ConfigureAwait(false);

        await db
            .WebSessions.Where(x => x.PlayerEntityId == player.Value)
            .ExecuteDeleteAsync(ct)
            .ConfigureAwait(false);

        return unlinked > 0;
    }

    /// <summary>Ends every sign-in the player has on the public site; how many there were.</summary>
    public async Task<int> EndSessionsAsync(PlayerId player, CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await db
            .WebSessions.Where(x => x.PlayerEntityId == player.Value)
            .ExecuteDeleteAsync(ct)
            .ConfigureAwait(false);
    }
}
