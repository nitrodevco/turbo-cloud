using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;

/// <summary>
/// "Group Membership Changes" (habbo-js 140 <c>UnknownDefaultTriggerConf_b795cd</c>): a user in
/// the room joins (0) or leaves (1) the group the text names, the room's own when it is empty.
/// </summary>
[RoomObjectLogic("wf_trg_group_membership")]
public class WiredTriggerGroupMembership(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredTriggerLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredTriggerType.GROUP_MEMBERSHIP;

    public override List<Type> SupportedEventTypes { get; } =
    [typeof(PlayerGuildMembershipChangedEvent)];

    public override List<IWiredParamRule> GetIntParamRules() => [new WiredBoolParamRule(false)];

    // A group's id or nothing: an int's digits at most.
    protected override int GetStringParamMaxLength() => 10;

    public override async Task<bool> MatchesEventAsync(RoomEvent evt, CancellationToken ct) =>
        await base.MatchesEventAsync(evt, ct) && IsWanted(evt);

    public override Task<bool> CanTriggerAsync(IWiredProcessingContext ctx, CancellationToken ct) =>
        Task.FromResult(IsWanted(ctx.Event));

    private bool IsWanted(RoomEvent? evt)
    {
        var groupId = GetPositiveIdParam() ?? State.RoomSnapshot?.Guild?.GuildId.Value;
        var onLeaving = GetIntParamOrDefault(0, false);

        return evt is PlayerGuildMembershipChangedEvent changed
            && changed.Joined != onLeaving
            && changed.GuildId.Value == groupId;
    }
}
