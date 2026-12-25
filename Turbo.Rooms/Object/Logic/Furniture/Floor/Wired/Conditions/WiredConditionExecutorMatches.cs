using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Conditions;

/// <summary>
/// True when the triggerer is of the wanted kind. Param 0 is the editor's user type
/// (<c>wiredfurni.params.usertype.1</c> / <c>.2</c> / <c>.4</c>: 1 Habbo, 2 pet, 4 bot), one kind
/// as on Users By Type (<see cref="WiredRules.UserType"/>); the string param names one avatar,
/// empty for any. The selection holds players, pets and bots alike.
/// </summary>
[RoomObjectLogic("wf_cnd_triggerer_match")]
public class WiredConditionExecutorMatches(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredConditionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredConditionType.TRIGGERER_MATCHES;

    public override List<IWiredParamRule> GetIntParamRules() => [WiredRules.UserType()];

    // The editor's field takes 32 characters (habbo-js conditions/TriggererMatches.js), Habbo any:
    // names of 100 and of 500 were kept whole (official client capture 2026-12-25, qlab-ctx63).
    protected override int GetStringParamMaxLength() => WiredConfig.StringParamMaxLength;

    // The users to match, then the users to compare with: the user named in the box by default
    // (sources.users.title.match.0 / .1, AS3 1318 TriggererMatches.as:72-75; official form
    // contract users [0,200,201] default 0 and [0,101,200,201] default 101).
    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() =>
        [
            WiredSources.Users,
            [
                WiredPlayerSourceType.UserByName,
                WiredPlayerSourceType.TriggeredUser,
                WiredPlayerSourceType.SelectorUsers,
                WiredPlayerSourceType.SignalUsers,
            ],
        ];

    // The users' quantifier radio (quantifierType 2 in the official Opens of codes 26 and 27,
    // 2026-10-20T17-37-19).
    protected override WiredQuantifierType QuantifierType => WiredQuantifierType.Users;

    protected override bool EvaluateCore(IWiredProcessingContext ctx)
    {
        var kind = (WiredUserTypeFlags)GetIntParamOrDefault(0, (int)WiredUserTypeFlags.Player);
        var wantedName = GetStringParam();

        // By name, an empty name is any user; otherwise a user matches when it is one of the
        // users to compare with (inference: the form contract gives the slot, not the rule).
        var byName = GetPlayerSources()[1].Contains(WiredPlayerSourceType.UserByName);
        var compareWith = byName
            ? null
            : WiredSlotSelection.ForUserSlot(this, ctx, 1).SelectedAvatarIds;

        return Quantify(
            GetAvatars(WiredSlotSelection.ForUserSlot(this, ctx, 0))
                .Select(avatar =>
                    kind == WiredUsers.TypeOf(avatar)
                    && (
                        compareWith?.Contains(avatar.ObjectId)
                        ?? (wantedName.Length == 0 || NamesMatch(avatar.Name, wantedName))
                    )
                ),
            QuantifierRequiresAll
        );
    }
}
