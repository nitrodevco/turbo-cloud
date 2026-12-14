using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Selectors;

/// <summary>
/// Picks every avatar of a kind: param 0 is the editor's user type (<c>wiredfurni.params.usertype.1</c>
/// / <c>.2</c> / <c>.4</c>: 1 Habbo, 2 pet, 4 bot), one radio and so one kind. This is the box that
/// narrows a selection down to one kind; every other selector takes all three.
/// </summary>
/// <remarks>
/// The number is no mask. Habbo's server takes any, holds it within 1 to 4 and picks the one
/// kind it then names: 0 and -1 picked the Habbos, 5 to 8 the bots, and 3 nobody in a room with
/// a Habbo and a bot (official client capture 2026-12-14, stack lab ctx3 u4b and ctx4 b).
/// </remarks>
[RoomObjectLogic("wf_slc_users_bytype")]
public class WiredSelectorEntitiesByType(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredSelectorLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredSelectorType.USERS_BY_TYPE;

    public override bool SelectsFurni => false;

    public override bool SelectsUsers => true;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredClampParamRule(
                (int)WiredUserTypeFlags.Player,
                (int)WiredUserTypeFlags.Bot,
                (int)WiredUserTypeFlags.Player
            ),
        ];

    public override Task<IWiredSelectionSet> SelectAsync(
        IWiredProcessingContext ctx,
        CancellationToken ct
    )
    {
        var output = new WiredSelectionSet();
        var kind = (WiredUserTypeFlags)GetIntParamOrDefault(0, (int)WiredUserTypeFlags.Player);

        foreach (var avatar in AvatarModule.Avatars)
        {
            if (kind == WiredUsers.TypeOf(avatar))
                output.SelectedAvatarIds.Add(avatar.ObjectId);
        }

        return Task.FromResult<IWiredSelectionSet>(output);
    }
}
