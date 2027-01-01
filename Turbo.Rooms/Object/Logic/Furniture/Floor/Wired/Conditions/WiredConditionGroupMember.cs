using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;

/// <summary>
/// True when the triggering users are in a group: the room's own group when the string
/// param is empty (the editor's "Current group", <c>wiredfurni.params.grouptype.0</c>), otherwise
/// the group with that id. A room without a group has no current group to match.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class WiredConditionGroupMember(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredConditionLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "wf_cnd_actor_in_group";

    public override int WiredCode => (int)WiredConditionType.ACTOR_IS_GROUP_MEMBER;

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    // The id of the group picked from the list, or nothing for the room's own (habbo-js
    // conditions/ActorIsGroupMember.js readStringParamFromForm). Cut only once it is read as one.
    protected override int GetStringParamMaxLength() => WiredConfig.StringParamMaxLength;

    protected override Task<string> StoredStringParamAsync(
        string stringParam,
        CancellationToken ct
    ) => Task.FromResult(StoredGroupIdText(stringParam));

    // The users' quantifier radio (quantifierType 2 in the official Open of code 10 and 21, 2026-10-20T17-37-19).
    protected override WiredQuantifierType QuantifierType => WiredQuantifierType.Users;

    protected override bool EvaluateCore(IWiredProcessingContext ctx)
    {
        var wanted = GetGroupIdParam();
        // A bot is in no group: one triggering fails the box (official client capture
        // 2026-10-24, W3 lab condition.10.B2, 4/4).
        var users = GetUsers(ctx.GetSelection(this));

        // Any group they are in, not only the one they wear: a member of 436880 wearing 312808
        // passed for both (official client capture 2026-12-23).
        return Quantify(
            users.Select(x =>
                wanted is { } groupId
                && x is IRoomPlayer player
                && player.GuildMemberships.Contains(groupId)
            ),
            QuantifierRequiresAll
        );
    }
}
