using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// Takes the selected users back to the start of a reward track (Flash
/// <c>actiontypes._-F22</c>, <c>ActionTypeCodes.RESET_REWARD_TRACK</c> 59; its one field is the
/// track id, "Reward track:"). Their task counts, points and claimed prizes go; a premium they
/// bought stays (inferred: it was paid for). The client is sent the tracks again with
/// <c>reload</c> set.
/// </summary>
[RoomObjectLogic("wf_act_reset_reward_track")]
public class WiredActionResetRewardTrack(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.RESET_REWARD_TRACK;

    protected override IReadOnlyList<WiredTextField> GetTextFields() =>
        [WiredActionProgressRewardTrack.IdField];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var trackId = GetStringParam();

        if (trackId.Length == 0)
            return false;

        var players = GetPlayers(WiredSlotSelection.ForUserSlot(this, ctx, 0));

        // Each player's own grain, asked side by side.
        var reset = await Task.WhenAll(
            players.Select(player => ResetAsync(player.PlayerId, trackId, ct))
        );

        return reset.Contains(true);
    }

    private async Task<bool> ResetAsync(PlayerId playerId, string trackId, CancellationToken ct)
    {
        try
        {
            return await GrainFactory
                .GetPlayerRewardTrackGrain(playerId)
                .ResetTrackAsync(trackId, ct);
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Wired reward track {TrackId} could not be reset for player {PlayerId} in room {RoomId}",
                trackId,
                playerId,
                _roomGrain.RoomId
            );

            return false;
        }
    }
}
