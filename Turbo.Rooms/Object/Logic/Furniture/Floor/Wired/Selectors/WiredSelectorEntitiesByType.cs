using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Orleans;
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
/// / <c>.2</c> / <c>.4</c>: 1 Habbo, 2 pet, 4 bot), read as a bitmask. This is the box that narrows a
/// selection down to one kind; every other selector takes all three.
/// </summary>
[RoomObjectLogic("wf_slc_users_bytype")]
public class WiredSelectorEntitiesByType(
    IGrainFactory grainFactory,
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredSelectorLogic(grainFactory, stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredSelectorType.USERS_BY_TYPE;

    public override bool SelectsFurni => false;

    public override bool SelectsUsers => true;

    public override List<IWiredParamRule> GetIntParamRules() => [WiredRules.UserTypes()];

    public override Task<IWiredSelectionSet> SelectAsync(
        IWiredProcessingContext ctx,
        CancellationToken ct
    )
    {
        var output = new WiredSelectionSet();
        var kinds = GetIntParamOrDefault(0, WiredUserTypeFlags.Player);

        foreach (var avatar in AvatarModule.Avatars)
        {
            if ((kinds & WiredUsers.TypeOf(avatar)) != 0)
                output.SelectedAvatarIds.Add(avatar.ObjectId);
        }

        return Task.FromResult<IWiredSelectionSet>(output);
    }
}
