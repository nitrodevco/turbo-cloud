using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// Progresses one reward track task for the selected users (Flash
/// <c>actiontypes.ProgressRewardTrack</c>, <c>ActionTypeCodes.PROGRESS_REWARD_TRACK</c> 58).
/// <para>
/// String param: the track id and the task id joined by a tab
/// (<c>readStringParamFromForm</c>). Int params, as the editor writes them: 1 "Add to existing
/// score" or 0 to set it, then the value-or-variable section (0 the number, 1 a variable), the
/// number (1 and up), and the variable's target. User slot 0 is who is progressed; furni slot 0
/// and user slot 1 are the merged source the variable is read on (<c>mergedSelections [[0, 1]]</c>).
/// </para>
/// A task's count only moves forward, up to its last level, as the player's own actions move it
/// (inferred from the reward track's rules: no official word on a lower "set"; Reset Reward Track
/// takes a track back).
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class WiredActionProgressRewardTrack(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "wf_act_progress_reward_track";

    private const int PARAM_ADD = 0;
    private const int PARAM_IS_VARIABLE = 1;
    private const int PARAM_VALUE = 2;
    private const int PARAM_TARGET = 3;

    private const int SLOT_REFERENCE_FURNI = 0;
    private const int SLOT_USERS = 0;
    private const int SLOT_REFERENCE_USERS = 1;
    private const int VARIABLE_VALUE = 0;

    /// <summary>
    /// The track id field this box and Reset Reward Track have, and this box's task id field
    /// like it: <c>TextInputParam("", 100, ...)</c> (habbo-js <c>actiontypes/ProgressRewardTrack.js</c>,
    /// <c>ResetRewardTrack.js</c>).
    /// </summary>
    internal static readonly WiredTextField IdField = new(100);

    public override int WiredCode => (int)WiredActionType.PROGRESS_REWARD_TRACK;

    /// <summary>
    /// Progress on a track is prizes, so a room owner must never be able to give it: only hotel
    /// staff acting in the room may save this box, as with <see cref="WiredActionGiveReward"/>.
    /// </summary>
    public override RoomControllerType MinimumControllerLevelToSave => RoomControllerType.Moderator;

    protected override IReadOnlyList<WiredTextField> GetTextFields() => [IdField, IdField];

    protected override bool HasPositionalVariableIds => true;

    public override int GetMaxVariableIds() => 1;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredBoolParamRule(false),
            new WiredBoolParamRule(false),
            new WiredRangeParamRule(1, int.MaxValue, 1),
            WiredRules.VariableTarget(WiredVariableTargetType.User),
        ];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() =>
        [WiredSources.Users, WiredSources.Users];

    public override List<WiredVariableContextSnapshot> GetWiredContextSnapshots() =>
        AllVariablesContext();

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var ids = GetStringParam().Split(WiredTextField.SEPARATOR);

        if (ids.Length != 2 || ids[0].Length == 0 || ids[1].Length == 0)
            return false;

        var players = GetPlayers(WiredSlotSelection.ForUserSlot(this, ctx, SLOT_USERS));

        if (players.Count == 0)
            return false;

        var score = ResolveScore(ctx);
        var add = GetIntParamOrDefault(PARAM_ADD, false);

        // Each player's own grain, asked side by side.
        var progressed = await Task.WhenAll(
            players.Select(player => ProgressAsync(player.PlayerId, ids[0], ids[1], score, add, ct))
        );

        return progressed.Contains(true);
    }

    private async Task<bool> ProgressAsync(
        PlayerId playerId,
        string trackId,
        string taskId,
        int score,
        bool add,
        CancellationToken ct
    )
    {
        try
        {
            return await GrainFactory
                .GetPlayerRewardTrackGrain(playerId)
                .ProgressTaskAsync(trackId, taskId, score, add, ct);
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Wired reward track {TrackId}/{TaskId} could not be progressed for player {PlayerId} in room {RoomId}",
                trackId,
                taskId,
                playerId,
                _roomGrain.RoomId
            );

            return false;
        }
    }

    private int ResolveScore(IWiredExecutionContext ctx)
    {
        long value = GetIntParamOrDefault(PARAM_VALUE, 0);

        if (GetIntParamOrDefault(PARAM_IS_VARIABLE, false))
        {
            var reference = GetMergedSelection(ctx, SLOT_REFERENCE_FURNI, SLOT_REFERENCE_USERS);

            if (!TryReadVariableOperand(VARIABLE_VALUE, PARAM_TARGET, reference, out value))
                return 0;
        }

        return (int)Math.Clamp(value, 0, int.MaxValue);
    }
}
