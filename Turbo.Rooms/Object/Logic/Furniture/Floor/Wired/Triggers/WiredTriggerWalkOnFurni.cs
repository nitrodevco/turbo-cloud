using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.Avatar;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;

/// <summary>
/// "User Walks On Furni". Build 140 added one param, "Also trigger on each step across the same
/// furni"; a box saved before it has none and fires only as someone comes onto the furni.
/// </summary>
[RoomObjectLogic("wf_trg_walks_on_furni")]
public class WiredTriggerWalkOnFurni(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredFurniEventTriggerLogic<AvatarWalkOnFurniEvent>(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredTriggerType.AVATAR_WALKS_ON_FURNI;

    public override List<Type> SupportedEventTypes { get; } =
    [typeof(AvatarWalkOnFurniEvent), typeof(AvatarStepOnFurniEvent)];

    public override List<IWiredParamRule> GetIntParamRules() => [new WiredBoolParamRule(false)];

    protected override int GetRequiredIntParamCount() => 0;

    protected override RoomObjectId GetFurniId(AvatarWalkOnFurniEvent evt) => evt.FurniId;

    public override async Task<bool> MatchesEventAsync(RoomEvent evt, CancellationToken ct) =>
        evt is AvatarStepOnFurniEvent step
            ? FiresOnEachStep
                && (!TakesOnlyPickedFurni() || GetStuffIds().Contains(step.FurniId.Value))
            : await base.MatchesEventAsync(evt, ct);

    public override async Task<bool> CanTriggerAsync(
        IWiredProcessingContext ctx,
        CancellationToken ct
    ) =>
        ctx.Event is AvatarStepOnFurniEvent step
            ? FiresOnEachStep
                && ctx.GetSelection(this).SelectedFurniIds.Contains(step.FurniId.Value)
            : await base.CanTriggerAsync(ctx, ct);

    private bool FiresOnEachStep => GetIntParamOrDefault(0, false);
}
