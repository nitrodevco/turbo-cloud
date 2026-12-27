using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// "Play Trax Sound" (habbo-js 140 <c>UnknownDefaultActionType_1da837</c>): one sample of a Trax
/// pack. Params: the pack, the sample as a number or a variable (switch, number, target), whether
/// the pack is the configured one or a picked furni's, and whether everyone hears it or the
/// selected users. The configured pack has to stand in the room, when the box is saved and when
/// it runs.
/// </summary>
[RoomObjectLogic("wf_act_play_trax_sound")]
public class WiredActionPlayTraxSound(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    private const int PARAM_PACK = 0;
    private const int PARAM_SAMPLE_IS_VARIABLE = 1;
    private const int PARAM_SAMPLE = 2;
    private const int PARAM_SAMPLE_TARGET = 3;
    private const int PARAM_PACK_IS_FURNI = 4;
    private const int PARAM_AUDIENCE_IS_CUSTOM = 5;
    private const int PARAM_COUNT = 6;

    private const int VARIABLE_SAMPLE = 0;

    private const int SLOT_PACK = 0;
    private const int SLOT_REFERENCE = 1;
    private const int SLOT_AUDIENCE = 0;

    public override int WiredCode => (int)WiredActionType.PLAY_TRAX_SOUND;

    public override int GetMaxVariableIds() => 1;

    protected override bool HasPositionalVariableIds => true;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredRangeParamRule(1, int.MaxValue, WiredTraxPacks.DEFAULT),
            new WiredBoolParamRule(false),
            // 0 is stored as 1 and 10 as 9 (official client capture 2026-12-23).
            new WiredClampParamRule(1, WiredTraxPacks.SAMPLES, 1),
            // A fresh box's (official client capture 2026-12-21).
            WiredRules.VariableTarget(WiredVariableTargetType.Context),
            new WiredBoolParamRule(false),
            new WiredBoolParamRule(false),
        ];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() =>
        [
            WiredSources.FurniOrSecondary,
            WiredSources.FurniOrSecondary.DefaultingTo(WiredFurniSourceType.TriggeredItem),
        ];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() =>
        [WiredSources.Users, WiredSources.Users];

    public override List<WiredVariableContextSnapshot> GetWiredContextSnapshots() =>
        AllVariablesContext();

    public override Task<bool> ApplyWiredUpdateAsync(
        ActionContext ctx,
        UpdateWiredMessage update,
        CancellationToken ct
    )
    {
        if (
            update.IntParams.Count != PARAM_COUNT
            || !WiredTraxPacks.Exists(update.IntParams[PARAM_PACK])
        )
            throw new WiredSaveRefusedException(WiredSaveErrors.TRAX_SOUND_INVALID_CONFIGURATION);

        if (
            update.IntParams[PARAM_PACK_IS_FURNI] == 0
            && !IsPackInRoom(update.IntParams[PARAM_PACK])
        )
            throw new WiredSaveRefusedException(WiredSaveErrors.TRAX_SOUND_PACK_NOT_IN_ROOM);

        return base.ApplyWiredUpdateAsync(ctx, update, ct);
    }

    public override Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct) =>
        Task.FromResult(Play(ctx));

    private bool Play(IWiredExecutionContext ctx)
    {
        if (GetPack(ctx) is not { } pack)
            return false;

        long sample = GetIntParamOrDefault(PARAM_SAMPLE, 1);

        if (
            GetIntParamOrDefault(PARAM_SAMPLE_IS_VARIABLE, false)
            && !TryReadVariableOperand(
                VARIABLE_SAMPLE,
                PARAM_SAMPLE_TARGET,
                GetMergedSelection(ctx, SLOT_REFERENCE),
                out sample
            )
        )
            return false;

        // A variable can hold any number; one that is no sample plays nothing: 10 did not, 3 and 9
        // did (official client capture 2026-12-23).
        if (sample is < 1 or > WiredTraxPacks.SAMPLES)
            return false;

        var composer = new WiredPlaySampleMessageComposer
        {
            RoomId = _roomGrain.RoomId,
            SampleId = WiredTraxPacks.SampleIdOf(pack, (int)sample),
        };

        if (!GetIntParamOrDefault(PARAM_AUDIENCE_IS_CUSTOM, false))
        {
            _roomGrain.SendComposerToRoomAndForget(composer);

            return true;
        }

        var audience = GetPlayers(WiredSlotSelection.ForUserSlot(this, ctx, SLOT_AUDIENCE));

        if (audience.Count == 0)
            return false;

        // Told, not awaited: this runs in the room tick.
        GrainFactory
            .SendComposerToPlayersAsync(
                audience.Select(x => x.PlayerId),
                composer,
                CancellationToken.None
            )
            .LogAndForget(Logger, "play a Trax sample in room {RoomId}", _roomGrain.RoomId);

        return true;
    }

    /// <summary>
    /// One of the picked packs, drawn anew each run, or the configured one when it is here. Picks
    /// that are no pack are not drawn (official client capture 2026-12-23).
    /// </summary>
    private int? GetPack(IWiredContext ctx)
    {
        if (GetIntParamOrDefault(PARAM_PACK_IS_FURNI, false))
        {
            var packs = GetFloorItems(WiredSlotSelection.ForSlot(this, ctx, SLOT_PACK))
                .Select(x => WiredTraxPacks.PackOf(x.Definition))
                .Where(x => x is not null)
                .ToList();

            return packs.Count == 0 ? null : packs[Random.Shared.Next(packs.Count)];
        }

        var pack = GetIntParamOrDefault(PARAM_PACK, WiredTraxPacks.DEFAULT);

        if (IsPackInRoom(pack))
            return pack;

        WiredMonitorSystem.RecordError(WiredErrorKind.TraxPackNotInRoom, NowMs());

        return null;
    }

    private bool IsPackInRoom(int pack) =>
        FurniModule.Items.Any(x => WiredTraxPacks.PackOf(x.Definition) == pack);
}
