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

    public override List<IWiredParamRule> GetIntParamRules() =>
        [new WiredBoolParamRule(false) { Clamps = true }];

    // A save without the side was taken as joining (official client capture 2026-12-23).
    protected override int GetRequiredIntParamCount() => 0;

    // A group's id or nothing. Cut only once it is read as one.
    protected override int GetStringParamMaxLength() => WiredConfig.StringParamMaxLength;

    protected override Task<string> StoredStringParamAsync(
        string stringParam,
        CancellationToken ct
    ) => Task.FromResult(StoredGroupIdText(stringParam));

    public override async Task<bool> MatchesEventAsync(RoomEvent evt, CancellationToken ct) =>
        await base.MatchesEventAsync(evt, ct) && IsWanted(evt);

    public override Task<bool> CanTriggerAsync(IWiredProcessingContext ctx, CancellationToken ct) =>
        Task.FromResult(IsWanted(ctx.Event));

    private bool IsWanted(RoomEvent? evt)
    {
        var onLeaving = GetIntParamOrDefault(0, false);

        return evt is PlayerGuildMembershipChangedEvent changed
            && changed.Joined != onLeaving
            && changed.GuildId == GetGroupIdParam();
    }
}
