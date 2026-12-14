using System;
using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;

/// <summary>True when the triggering users wear the badge named in the string param.</summary>
[RoomObjectLogic("wf_cnd_wearing_badge")]
public class WiredConditionHabboHasWearingBadge(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredConditionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredConditionType.ACTOR_IS_WEARING_BADGE;

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    // "Badge code:", TextInputParam("", 1e3, ...) (habbo-js conditions/ActorIsWearingBadge.js).
    protected override int GetStringParamMaxLength() => 1000;

    protected override bool EvaluateCore(IWiredProcessingContext ctx)
    {
        var badgeCode = GetStringParam();

        if (badgeCode.Length == 0)
            return false;

        // A bot wears no badge (inference from Actor In Group, GetUsers).
        var users = GetUsers(ctx.GetSelection(this));

        return Quantify(
            users.Select(user =>
                user is IRoomPlayer player
                && player.BadgeCodes.Any(code =>
                    string.Equals(code, badgeCode, StringComparison.OrdinalIgnoreCase)
                )
            ),
            true
        );
    }
}
