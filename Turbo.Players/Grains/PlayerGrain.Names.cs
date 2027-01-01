using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Entities.Players;
using Turbo.Database.Extensions;
using Turbo.Logging;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Navigator;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Rooms;

namespace Turbo.Players.Grains;

internal sealed partial class PlayerGrain
{
    public async Task<PaidNameChangeResultType> ChangeNameAsync(
        string name,
        MovementCause cause,
        CancellationToken ct
    )
    {
        var rules = _playerConfig.NameChange;

        name = name.Trim();

        if (!rules.Enabled || name == _state.Name)
            return PaidNameChangeResultType.NotAllowed;

        var previous = _state.Name;
        var key = PlayerNames.Key(name);
        // A change of case keeps the name: nothing to reserve, nobody else to ask.
        var sameName = PlayerNames.Same(name, previous);
        var now = DateTime.UtcNow;

        PaidNameChangeResultType result;

        try
        {
            result = await _dbCtxFactory.InTransactionAsync(
                async db =>
                {
                    var player = await db.Players.SingleAsync(x => x.Id == PlayerId.Value, ct);

                    if (
                        rules.CooldownDays > 0
                        && player.NameChangedAt is { } changedAt
                        && changedAt.AddDays(rules.CooldownDays) > now
                    )
                        return UnitOfWork.Rollback(PaidNameChangeResultType.NotAllowed);

                    if (!sameName)
                    {
                        var holder = await db.FindNameHolderAsync(key, ct);

                        if (holder is not null && holder != PlayerId.Value)
                            return UnitOfWork.Rollback(
                                await db.Players.AnyAsync(x => x.NameKey == key, ct)
                                    ? PaidNameChangeResultType.NameInUse
                                    : PaidNameChangeResultType.NameReserved
                            );
                    }

                    var reserved = await db
                        .PlayerReservedNames.Where(x => x.PlayerEntityId == PlayerId.Value)
                        .ToListAsync(ct);
                    var takenBack = reserved.FirstOrDefault(x => x.NameKey == key);
                    var kept = reserved.Count - (takenBack is null ? 0 : 1) + (sameName ? 0 : 1);

                    if (rules.ReservedNamesLimit > 0 && kept > rules.ReservedNamesLimit)
                        return UnitOfWork.Rollback(PaidNameChangeResultType.NotAllowed);

                    if (takenBack is not null)
                        db.PlayerReservedNames.Remove(takenBack);

                    if (!sameName)
                        db.PlayerReservedNames.Add(
                            new PlayerReservedNameEntity
                            {
                                PlayerEntityId = PlayerId.Value,
                                Name = previous,
                            }
                        );

                    // Tracked rather than ExecuteUpdate: setting Name sets the name key.
                    player.Name = name;
                    player.NameChangedAt = now;
                    db.HandOverPaid(cause);

                    return UnitOfWork.Commit(PaidNameChangeResultType.Success);
                },
                ct
            );
        }
        catch (DbUpdateException ex)
        {
            // Taken between the check and the write: a unique name key says so.
            _logger.LogWarning(
                ex,
                "Player {PlayerId} could not change their name to {PlayerName}: taken meanwhile",
                PlayerId,
                name
            );

            return PaidNameChangeResultType.NameInUse;
        }

        if (result != PaidNameChangeResultType.Success)
            return result;

        _state.Name = name;

        _logger.LogInformation(
            "Player {PlayerId} changed their name to {PlayerName} (was {PreviousName})",
            PlayerId,
            name,
            previous
        );

        await PublishRenameAsync(ct);

        return PaidNameChangeResultType.Success;
    }

    public async Task<bool> ReleaseReservedNameAsync(int reservedNameId, CancellationToken ct)
    {
        await using var db = await _dbCtxFactory.CreateDbContextAsync(ct);

        return await db
                .PlayerReservedNames.Where(x =>
                    x.Id == reservedNameId && x.PlayerEntityId == PlayerId.Value
                )
                .ExecuteDeleteAsync(ct) > 0;
    }

    /// <summary>
    /// Every rename ends here, the new user flow's first name and a paid change alike. Whatever
    /// keeps a copy of the name is told: the directory and the presence (the room the player is
    /// in and their friends) awaited, as before; the inventory and every loaded room that holds
    /// the player's furni, pets or bots or is theirs told, never awaited, since a room asks this
    /// grain for summaries. The navigator drops the listings that name them.
    /// </summary>
    private async Task PublishRenameAsync(CancellationToken ct)
    {
        var name = _state.Name;

        await _grainFactory.GetPlayerDirectoryGrain().SetPlayerNameAsync(PlayerId, name, ct);
        await _grainFactory
            .GetPlayerPresenceGrain(PlayerId)
            .OnPlayerUpdatedAsync(await GetSummaryAsync(ct), ct);

        _grainFactory
            .GetInventoryGrain(PlayerId)
            .OnOwnerRenamedAsync(name, CancellationToken.None)
            .LogAndForget(
                _logger,
                "tell the inventory of player {PlayerId} their new name",
                PlayerId
            );

        var (owned, holding) = await ReadRoomsKnowingNameAsync(ct);

        if (owned.Count + holding.Count == 0)
            return;

        var directory = _grainFactory.GetRoomDirectoryGrain();
        var loaded = await directory.GetActiveAmongAsync(
            [.. owned.Keys.Concat(holding).Distinct().Select(RoomId.Parse)],
            ct
        );

        foreach (var roomId in loaded)
            _grainFactory
                .GetRoomGrain(roomId)
                .OnPlayerRenamedAsync(PlayerId, name, CancellationToken.None)
                .LogAndForget(
                    _logger,
                    "tell room {RoomId} that player {PlayerId} was renamed",
                    roomId,
                    PlayerId
                );

        if (owned.Count == 0)
            return;

        // Every listing row of the player's rooms names them, as when a room changes owner.
        await directory.PublishListingChangesAsync(
            [
                NavigatorListingKeys.Owner(PlayerId),
                .. owned.Keys.Select(x => NavigatorListingKeys.Room(RoomId.Parse(x))),
                .. owned
                    .Values.Where(x => x is not null)
                    .Distinct()
                    .Select(x => NavigatorListingKeys.Category(x!.Value)),
                NavigatorListingKeys.HIGHEST_SCORED,
                NavigatorListingKeys.STAFF_PICKS,
                NavigatorListingKeys.SEARCH,
                NavigatorListingKeys.TAGS,
                NavigatorListingKeys.EVENTS,
            ],
            ct
        );
    }

    /// <summary>
    /// The rooms that keep the player's name: those they own, with each one's navigator category,
    /// and those holding their furni, borrowed furni, pets or bots.
    /// </summary>
    private async Task<(
        Dictionary<int, int?> Owned,
        HashSet<int> Holding
    )> ReadRoomsKnowingNameAsync(CancellationToken ct)
    {
        await using var db = await _dbCtxFactory.CreateDbContextAsync(ct);

        var owned = await db
            .Rooms.AsNoTracking()
            .Where(x => x.PlayerEntityId == PlayerId.Value)
            .Select(x => new { x.Id, x.NavigatorCategoryEntityId })
            .ToDictionaryAsync(x => x.Id, x => x.NavigatorCategoryEntityId, ct);

        HashSet<int> holding =
        [
            .. await db
                .Furnitures.AsNoTracking()
                .Where(x => x.PlayerEntityId == PlayerId.Value && x.RoomEntityId != null)
                .Select(x => x.RoomEntityId!.Value)
                .Distinct()
                .ToListAsync(ct),
            .. await db
                .BuildersClubFurnitures.AsNoTracking()
                .Where(x => x.PlacedByPlayerEntityId == PlayerId.Value)
                .Select(x => x.RoomEntityId)
                .Distinct()
                .ToListAsync(ct),
            .. await db
                .Pets.AsNoTracking()
                .Where(x => x.PlayerEntityId == PlayerId.Value && x.RoomEntityId != null)
                .Select(x => x.RoomEntityId!.Value)
                .Distinct()
                .ToListAsync(ct),
            .. await db
                .Bots.AsNoTracking()
                .Where(x => x.PlayerEntityId == PlayerId.Value && x.RoomEntityId != null)
                .Select(x => x.RoomEntityId!.Value)
                .Distinct()
                .ToListAsync(ct),
        ];

        return (owned, holding);
    }
}
