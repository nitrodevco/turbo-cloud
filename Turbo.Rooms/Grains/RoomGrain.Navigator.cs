using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Achievements;
using Turbo.Database.Entities.Room;
using Turbo.Database.Extensions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Outgoing.Advertisement;
using Turbo.Primitives.Messages.Outgoing.Navigator;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Navigator;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums.Messenger;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Snapshots;

namespace Turbo.Rooms.Grains;

public sealed partial class RoomGrain
{
    public async Task<bool> RateRoomAsync(ActionContext ctx, int points, CancellationToken ct)
    {
        // One vote per player, up or down.
        if (points is not (1 or -1) || !CanRate(ctx.PlayerId))
            return false;

        try
        {
            await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);
            await using var transaction = await dbCtx.Database.BeginTransactionAsync(ct);

            dbCtx.RoomRatings.Add(
                new RoomRatingEntity
                {
                    RoomEntityId = _state.RoomId.Value,
                    PlayerEntityId = ctx.PlayerId.Value,
                    Rating = points,
                }
            );

            await dbCtx.SaveChangesAsync(ct);

            var changed = await dbCtx
                .Rooms.Where(x => x.Id == _state.RoomId.Value)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Score, x => x.Score + points), ct);
            if (changed != 1)
                throw new InvalidOperationException("Rated room no longer exists.");
            await AchievementRoomCriteria.RecordRankingsAsync(dbCtx, _achievementFacts, ct);
            await dbCtx.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to rate room {RoomId} by player {PlayerId}",
                _state.RoomId,
                ctx.PlayerId
            );

            return false;
        }

        _state.PlayerIdsWhoRated.Add(ctx.PlayerId);
        _state.RoomSnapshot = _state.RoomSnapshot with
        {
            Score = _state.RoomSnapshot.Score + points,
        };

        await PublishToDirectoryAsync(ct);

        await _grainFactory.SendComposerToPlayerAsync(
            ctx.PlayerId,
            new RoomRatingMessageComposer { Rating = _state.RoomSnapshot.Score, CanRate = false },
            ct
        );

        return true;
    }

    /// <summary>One vote per player, and none for the owner.</summary>
    private bool CanRate(PlayerId playerId) =>
        playerId.Value > 0
        && !_state.PlayerIdsWhoRated.Contains(playerId)
        && !SecurityModule.IsOwnedBy(playerId);

    public async Task SetStaffPickAsync(bool staffPick, CancellationToken ct)
    {
        if (_state.RoomSnapshot.StaffPick == staffPick)
            return;

        try
        {
            await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

            // When it was picked orders the staff picks block, newest first.
            DateTime? pickedAt = staffPick ? UtcNow.UtcDateTime : null;

            await dbCtx
                .Rooms.Where(x => x.Id == _state.RoomId.Value)
                .ExecuteUpdateAsync(
                    s =>
                        s.SetProperty(x => x.StaffPick, staffPick)
                            .SetProperty(x => x.StaffPickedAt, pickedAt),
                    ct
                );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to set staff pick {StaffPick} for room {RoomId}",
                staffPick,
                _state.RoomId
            );

            return;
        }

        _state.RoomSnapshot = _state.RoomSnapshot with { StaffPick = staffPick };

        await PublishRoomInfoUpdatedAsync(ct);
        await _grainFactory
            .GetRoomDirectoryGrain()
            .PublishListingChangesAsync([NavigatorListingKeys.STAFF_PICKS], ct);
    }

    public async Task<bool> SetTagsAsync(
        ActionContext ctx,
        ImmutableArray<string> tags,
        CancellationToken ct
    )
    {
        if (!await SecurityModule.GetIsRoomOwnerAsync(ctx))
            return false;

        tags = _wordFilter.FilterTags(
            RoomTags.Normalize(tags, _roomConfig.RoomTagsMax, _roomConfig.RoomTagMaxLength)
        );

        var value = RoomTags.Join(tags);

        if (value.Length > RoomEntity.TAGS_MAX_LENGTH)
            return false;

        try
        {
            await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

            await dbCtx
                .Rooms.Where(x => x.Id == _state.RoomId.Value)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(x => x.Tags, value.Length == 0 ? null : value),
                    ct
                );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to set tags for room {RoomId}", _state.RoomId);

            return false;
        }

        _state.RoomSnapshot = _state.RoomSnapshot with { Tags = tags };

        await PublishRoomInfoUpdatedAsync(ct);

        return true;
    }

    public async Task<bool> RemoveOwnRightsAsync(ActionContext ctx, CancellationToken ct)
    {
        try
        {
            await SecurityModule.EnsureRightsLoadedAsync(ct);

            return await SecurityModule.RemoveOwnRightsAsync(ctx.PlayerId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to remove own rights of player {PlayerId} in room {RoomId}",
                ctx.PlayerId,
                _state.RoomId
            );

            return false;
        }
    }

    public Task<RoomEventSnapshot?> GetActiveEventAsync(CancellationToken ct) =>
        Task.FromResult(GetActiveEvent());

    public async Task<RoomEventSnapshot?> CreateEventAsync(
        PlayerId playerId,
        int categoryId,
        string name,
        string description,
        TimeSpan duration,
        MovementCause cause,
        CancellationToken ct
    )
    {
        if (
            duration <= TimeSpan.Zero
            || !IsValidEventText(name, description)
            || !await SecurityModule.GetIsRoomOwnerAsync(playerId)
        )
            return null;

        (name, description) = FilterEventText(name, description);

        var now = UtcNow.UtcDateTime;
        var current = GetActiveEvent();
        RoomEventSnapshot next;

        try
        {
            next = await _dbCtxFactory.InTransactionAsync(
                async dbCtx =>
                {
                    dbCtx.HandOverPaid(cause);

                    if (current is not null)
                    {
                        var expiresAt = current.ExpiresAtUtc + duration;

                        await dbCtx
                            .RoomEvents.Where(x => x.Id == current.EventId)
                            .ExecuteUpdateAsync(
                                s => s.SetProperty(x => x.ExpiresAt, expiresAt),
                                ct
                            );

                        return UnitOfWork.Commit(current with { ExpiresAtUtc = expiresAt });
                    }

                    var entity = new RoomEventEntity
                    {
                        RoomEntityId = _state.RoomId.Value,
                        PlayerEntityId = playerId.Value,
                        NavigatorEventCategoryEntityId = categoryId,
                        Name = name,
                        Description = description,
                        ExpiresAt = now + duration,
                    };

                    dbCtx.RoomEvents.Add(entity);

                    // The snapshot names the row's id, which exists once it is inserted.
                    await dbCtx.SaveChangesAsync(ct);

                    // The row's created-at is stamped by the database, so the snapshot takes ours.
                    return UnitOfWork.Commit(
                        entity.ToSnapshot(_state.RoomSnapshot.OwnerName) with
                        {
                            CreatedAtUtc = now,
                        }
                    );
                },
                ct
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create event for room {RoomId}", _state.RoomId);

            return null;
        }

        _state.RoomSnapshot = _state.RoomSnapshot with { ActiveEvent = next };

        await PublishToDirectoryAsync(ct);
        await SendComposerToRoomAsync(
            new RoomEventMessageComposer { Event = next, SentAtUtc = now },
            ct
        );

        // A new event, not one made longer, is news for the owner's friends: their friend bar
        // shows it on the owner's tab ("started an event" and its name). Told, not awaited - the
        // messenger asks presences, and this room has nothing to wait on from it.
        if (current is null)
            _grainFactory
                .GetPlayerMessengerGrain(playerId)
                .NotifyFriendsAsync(
                    FriendNotificationCodeType.RoomEvent,
                    name,
                    CancellationToken.None
                )
                .LogAndForget(
                    _logger,
                    "tell the friends of player {PlayerId} about the event in room {RoomId}",
                    playerId,
                    _state.RoomId
                );

        return next;
    }

    public async Task<bool> UpdateEventAsync(
        ActionContext ctx,
        int eventId,
        string name,
        string description,
        CancellationToken ct
    )
    {
        var current = GetActiveEvent();

        if (
            current is null
            || current.EventId != eventId
            || !IsValidEventText(name, description)
            || !await CanManageEventAsync(ctx)
        )
            return false;

        if (FindFilteredEventText(name, description) is { } refusal)
        {
            await _grainFactory.SendComposerToPlayerAsync(ctx.PlayerId, refusal, ct);

            return false;
        }

        (name, description) = FilterEventText(name, description);

        try
        {
            await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

            await dbCtx
                .RoomEvents.Where(x => x.Id == eventId)
                .ExecuteUpdateAsync(
                    s =>
                        s.SetProperty(x => x.Name, name)
                            .SetProperty(x => x.Description, description),
                    ct
                );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to update event {EventId} in room {RoomId}",
                eventId,
                _state.RoomId
            );

            return false;
        }

        var next = current with { Name = name, Description = description };

        _state.RoomSnapshot = _state.RoomSnapshot with { ActiveEvent = next };

        await PublishToDirectoryAsync(ct);
        await SendComposerToRoomAsync(
            new RoomEventMessageComposer { Event = next, SentAtUtc = UtcNow.UtcDateTime },
            ct
        );

        return true;
    }

    /// <summary>
    /// Editing or ending the room's event: its owner, or staff who may edit any room's event (the
    /// client's `eventMod`, which it sets at security level 5).
    /// </summary>
    private async Task<bool> CanManageEventAsync(ActionContext ctx) =>
        await SecurityModule.GetIsRoomOwnerAsync(ctx)
        || await SecurityModule.HasPermissionAsync(
            ctx.PlayerId,
            PermissionNodes.Room.EVENT_EDIT_ANY
        );

    public async Task<bool> CancelEventAsync(ActionContext ctx, int eventId, CancellationToken ct)
    {
        var current = GetActiveEvent();

        if (current is null || current.EventId != eventId || !await CanManageEventAsync(ctx))
            return false;

        return await EndEventAsync(eventId, ct);
    }

    /// <summary>Ends the room's event, whoever asked; the callers check.</summary>
    private async Task<bool> EndEventAsync(int eventId, CancellationToken ct)
    {
        var now = UtcNow.UtcDateTime;

        try
        {
            await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

            // Expire rather than delete, so the event stays in the history.
            await dbCtx
                .RoomEvents.Where(x => x.Id == eventId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ExpiresAt, now), ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to cancel event {EventId} in room {RoomId}",
                eventId,
                _state.RoomId
            );

            return false;
        }

        _state.RoomSnapshot = _state.RoomSnapshot with { ActiveEvent = null };

        await PublishToDirectoryAsync(ct);
        await SendComposerToRoomAsync(new RoomEventCancelMessageComposer(), ct);

        return true;
    }

    private static bool IsValidEventText(string name, string description) =>
        !string.IsNullOrWhiteSpace(name)
        && name.Length <= RoomEventEntity.NAME_MAX_LENGTH
        && description is not null
        && description.Length <= RoomEventEntity.DESCRIPTION_MAX_LENGTH;

    private (string Name, string Description) FilterEventText(string name, string description) =>
        (
            _wordFilter.FilterAndTruncate(name, RoomEventEntity.NAME_MAX_LENGTH),
            _wordFilter.FilterAndTruncate(description, RoomEventEntity.DESCRIPTION_MAX_LENGTH)
        );

    /// <summary>
    /// An edit holding a filtered word is refused with the field and its filtered text, the name
    /// first: the event window shows one error at a time (it clears the errors on each), and its
    /// next save sends the text it was handed back.
    /// </summary>
    private RoomAdErrorEventMessageComposer? FindFilteredEventText(string name, string description)
    {
        if (!_wordFilter.IsClean(name))
            return new RoomAdErrorEventMessageComposer
            {
                ErrorCode = RoomAdErrorEventMessageComposer.NAME,
                FilteredText = _wordFilter.FilterAndTruncate(name, RoomEventEntity.NAME_MAX_LENGTH),
            };

        if (!_wordFilter.IsClean(description))
            return new RoomAdErrorEventMessageComposer
            {
                ErrorCode = RoomAdErrorEventMessageComposer.DESCRIPTION,
                FilteredText = _wordFilter.FilterAndTruncate(
                    description,
                    RoomEventEntity.DESCRIPTION_MAX_LENGTH
                ),
            };

        return null;
    }

    private RoomEventSnapshot? GetActiveEvent()
    {
        var current = _state.RoomSnapshot.ActiveEvent;

        if (current is null)
            return null;

        if (current.IsActiveAt(UtcNow.UtcDateTime))
            return current;

        _state.RoomSnapshot = _state.RoomSnapshot with { ActiveEvent = null };

        return null;
    }

    /// <summary>
    /// The navigator overlays the directory's copy of active rooms on its cached database rows,
    /// so every change to navigator-visible data is pushed there straight away.
    /// </summary>
    private Task PublishToDirectoryAsync(CancellationToken ct)
    {
        _state.IsListingChanged = true;

        return _grainFactory.GetRoomDirectoryGrain().UpsertActiveRoomAsync(_state.RoomSnapshot, ct);
    }

    private async Task PublishRoomInfoUpdatedAsync(CancellationToken ct)
    {
        await PublishToDirectoryAsync(ct);
        await SendComposerToRoomAsync(
            new RoomInfoUpdatedMessageComposer { RoomId = _state.RoomId },
            ct
        );
    }
}
