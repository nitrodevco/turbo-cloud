using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Context;
using Turbo.Database.Entities.Permissions;
using Turbo.Players.Permissions;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Players.Accounts;

/// <summary>
/// Makes a player the hotel's owner for <c>Turbo.Main setup</c>: in the <c>admin</c> group, with
/// <c>permissions.superuser</c>, which lets them make other admins. The server is stopped then, so
/// no permission grain holds the player's rows and they are written here, as the grain writes them
/// (<see cref="PermissionRowWrites"/>) and audited like it, as the console. In a running hotel
/// permissions are the grain's alone.
/// </summary>
public sealed class HotelOwners(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IPlayerAccountService accounts,
    TimeProvider time
)
{
    /// <summary>The group an owner is in: the one a new hotel has with every node.</summary>
    public const string OWNER_GROUP = "admin";

    /// <summary>
    /// The player called <paramref name="name"/>, whatever its case, made the owner; a new player
    /// when there is none. Making the owner again changes nothing.
    /// </summary>
    public async Task<HotelOwnerResult> MakeAsync(string name, CancellationToken ct)
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        // Before the player is made, so a hotel without its groups gets no player who owns nothing.
        var group = await db
            .PermissionGroups.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Name == OWNER_GROUP, ct)
            .ConfigureAwait(false);

        if (group is null)
            return HotelOwnerResult.Refused(
                $"The hotel has no {OWNER_GROUP} permission group to put its owner in."
            );

        var key = PlayerNames.Key(name);
        var player = await db
            .Players.AsNoTracking()
            .FirstOrDefaultAsync(x => x.NameKey == key, ct)
            .ConfigureAwait(false);
        var created = player is null;

        if (player is null)
        {
            var made = await accounts
                .CreateAsync(new NewPlayer(name, null, AvatarGenderType.Male, null), ct)
                .ConfigureAwait(false);

            if (made.Created is not { } id)
                return HotelOwnerResult.Refused(made.Error ?? "The player could not be made.");

            player = await db
                .Players.AsNoTracking()
                .FirstAsync(x => x.Id == id.Value, ct)
                .ConfigureAwait(false);
        }

        await GrantAsync(db, player.Id, group.Id, ct).ConfigureAwait(false);

        return new(
            new PlayerId(player.Id),
            player.Name,
            created,
            player.LastLoginAt is not null,
            null
        );
    }

    private async Task GrantAsync(
        TurboDbContext db,
        int playerId,
        int groupId,
        CancellationToken ct
    )
    {
        var now = time.GetUtcNow().UtcDateTime;

        var (group, _) = await PermissionRowWrites
            .SetExpiryAsync(
                db.PlayerPermissionGroups,
                x => x.PlayerEntityId == playerId && x.GroupEntityId == groupId && !x.IsTemporary,
                until => new PlayerPermissionGroupEntity
                {
                    PlayerEntityId = playerId,
                    GroupEntityId = groupId,
                    ExpiresAt = until,
                },
                null,
                PermissionExpiryModeType.Replace,
                now,
                ct
            )
            .ConfigureAwait(false);

        if (group == PermissionChangeResultType.Changed)
            db.PermissionAudit.Add(
                Audit(playerId, PermissionAuditActionType.GroupAdded, OWNER_GROUP, null)
            );

        var (node, _) = await PermissionRowWrites
            .SetAsync(
                db.PlayerPermissionNodes,
                x =>
                    x.PlayerEntityId == playerId
                    && x.Node == PermissionNodes.Permissions.SUPERUSER
                    && !x.IsTemporary,
                until => new PlayerPermissionNodeEntity
                {
                    PlayerEntityId = playerId,
                    Node = PermissionNodes.Permissions.SUPERUSER,
                    Value = true,
                    ExpiresAt = until,
                },
                true,
                null,
                PermissionExpiryModeType.Replace,
                now,
                ct
            )
            .ConfigureAwait(false);

        if (node == PermissionChangeResultType.Changed)
            db.PermissionAudit.Add(
                Audit(
                    playerId,
                    PermissionAuditActionType.NodeSet,
                    PermissionNodes.Permissions.SUPERUSER,
                    PermissionAuditEntries.Format(true)
                )
            );

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    private static PermissionAuditEntity Audit(
        int playerId,
        PermissionAuditActionType action,
        string subject,
        string? value
    ) =>
        PermissionAuditEntries.Create(
            PermissionAuditTargetType.Player,
            playerId,
            action,
            subject,
            null,
            value
        );
}
