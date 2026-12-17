using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots.Wired;

namespace Turbo.Rooms.Grains;

public sealed partial class RoomGrain
{
    public async Task<WiredUiSnapshot?> GetWiredUiAsync(
        ActionContext ctx,
        RoomObjectId furniId,
        CancellationToken ct
    ) =>
        await CanModifyWiredAsync(ctx, ct) && WiredUiSystem.TryGetFurni(furniId, out var ui)
            ? ui.Ui
            : null;

    public async Task<WiredUiSaveErrorType> SaveWiredUiAsync(
        ActionContext ctx,
        WiredUiSnapshot ui,
        CancellationToken ct
    )
    {
        try
        {
            if (!await CanModifyWiredAsync(ctx, ct))
                return WiredUiSaveErrorType.NoPermission;

            return await WiredUiSystem.SaveAsync(ctx, ui, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to save wired UI furni {ItemId} in room {RoomId} for player {PlayerId}",
                ui.FurniId,
                _state.RoomId,
                ctx.PlayerId
            );

            return WiredUiSaveErrorType.FurniGone;
        }
    }

    public async Task WiredUiInputAsync(
        ActionContext ctx,
        RoomObjectId furniId,
        int requestId,
        string input,
        string value,
        CancellationToken ct
    )
    {
        try
        {
            await WiredUiSystem.OnInputAsync(ctx, furniId, requestId, input, value, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to take a wired UI input of player {PlayerId} on item {ItemId} in room {RoomId}",
                ctx.PlayerId,
                furniId,
                _state.RoomId
            );
        }
    }

    public async Task SelectWiredContextMenuAsync(
        ActionContext ctx,
        bool isUser,
        int objectId,
        RoomObjectId optionId,
        CancellationToken ct
    )
    {
        try
        {
            await WiredSystem.SelectMenuItemAsync(ctx, isUser, objectId, optionId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to take a press of player {PlayerId} on context menu item {ItemId} in room {RoomId}",
                ctx.PlayerId,
                optionId,
                _state.RoomId
            );
        }
    }

    public async Task SkipWiredCinematicAsync(ActionContext ctx, CancellationToken ct)
    {
        try
        {
            await CinematicSystem.SkipAsync(ctx, await CanModifyWiredAsync(ctx, ct), ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to give player {PlayerId} their camera back in room {RoomId}",
                ctx.PlayerId,
                _state.RoomId
            );
        }
    }

    public async Task WiredCinematicSpeechDoneAsync(
        ActionContext ctx,
        int speechId,
        WiredSpeechDoneReasonType reason,
        CancellationToken ct
    )
    {
        try
        {
            await CinematicSystem.OnSpeechDoneAsync(ctx, speechId, reason, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to end speech card {SpeechId} of player {PlayerId} in room {RoomId}",
                speechId,
                ctx.PlayerId,
                _state.RoomId
            );
        }
    }
}
