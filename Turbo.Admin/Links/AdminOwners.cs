using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Orleans;
using Turbo.Database.Context;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Admin.Links;

/// <summary>
/// The hotel's owners: in the <c>admin</c> group, with <c>permissions.superuser</c>, which lets them
/// make other admins. One is made on the panel's setup page, from a link only the server's own
/// command hands out (<c>Turbo.Main setup</c>), under the name they pick there. Nobody becomes the
/// owner any other way.
/// </summary>
public sealed class AdminOwners(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IGrainFactory grainFactory,
    IPlayerAccountService accounts,
    TimeProvider time
)
{
    /// <summary>The group an owner is in: the one a new hotel has with every node.</summary>
    public const string GROUP = "admin";

    /// <summary>Who owns the hotel, by name; read from the table, so also while the server is stopped.</summary>
    public async Task<string[]> NamesAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;

        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return await db
            .PlayerPermissionNodes.AsNoTracking()
            .Where(x =>
                x.Node == PermissionNodes.Permissions.SUPERUSER
                && x.Value
                && (x.ExpiresAt == null || x.ExpiresAt > now)
            )
            .Join(db.Players, x => x.PlayerEntityId, x => x.Id, (_, player) => player.Name)
            .Distinct()
            .OrderBy(x => x)
            .ToArrayAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Makes a new player called <paramref name="name"/> the owner, or, when they say it is them
    /// (<paramref name="isExisting"/>), the player the hotel has of that name. Doing it again for
    /// the same player changes nothing.
    /// </summary>
    public async Task<AdminOwnerResult> MakeAsync(
        string name,
        bool isExisting,
        CancellationToken ct
    )
    {
        // First, so a hotel without its groups gets no player who owns nothing.
        var groups = await grainFactory
            .GetPermissionGroupDirectoryGrain()
            .GetSnapshotAsync(ct)
            .ConfigureAwait(false);

        if (!groups.Groups.Values.Any(x => x.Name == GROUP))
            return AdminOwnerResult.Refused(
                $"The hotel has no {GROUP} permission group to put its owner in. Fill in what it starts with first: Turbo.Main setup --data permissions."
            );

        var player = await grainFactory
            .GetPlayerDirectoryGrain()
            .GetPlayerIdAsync(name, ct)
            .ConfigureAwait(false);

        if (player is not null && !isExisting)
            return AdminOwnerResult.Taken(name.Trim());

        if (player is null)
        {
            var made = await accounts
                .CreateAsync(
                    new NewPlayer(name, null, AvatarGenderType.Male, null)
                    {
                        Source = RegistrationSource.Panel,
                    },
                    ct
                )
                .ConfigureAwait(false);

            if (made.Created is not { } id)
                return AdminOwnerResult.Refused(made.Error ?? "The player could not be made.");

            player = id;
        }

        // By nobody, as the console's: whoever has the link was given it on the server itself.
        var permissions = grainFactory.GetPlayerPermissionGrain(player.Value);
        var group = await permissions
            .AddGroupAsync(GROUP, null, PermissionExpiryModeType.Replace, null, ct)
            .ConfigureAwait(false);
        var node = await permissions
            .SetNodeAsync(
                PermissionNodes.Permissions.SUPERUSER,
                true,
                null,
                PermissionExpiryModeType.Replace,
                null,
                ct
            )
            .ConfigureAwait(false);

        return IsHeld(group) && IsHeld(node)
            ? new AdminOwnerResult(player.Value, null)
            : AdminOwnerResult.Refused(
                $"{name.Trim()} could not be given every permission ({group}, {node})."
            );
    }

    private static bool IsHeld(PermissionChangeResultType result) =>
        result is PermissionChangeResultType.Changed or PermissionChangeResultType.Unchanged;
}
