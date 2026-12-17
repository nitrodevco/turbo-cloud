using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Selectors;

/// <summary>
/// Picks the players wearing a group's badge: the room's own group when the string param is
/// empty (the editor's "Current group", <c>wiredfurni.params.grouptype.0</c>), otherwise the group
/// with that id. A room without a group has no current group, and nobody is picked.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class WiredSelectorEntitiesInGroup(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredSelectorLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "wf_slc_users_group";

    public override int WiredCode => (int)WiredSelectorType.USERS_IN_GROUP;

    // The id of the group picked from the list, or nothing for the room's own (habbo-js
    // selectors/UsersInGroup.js readStringParamFromForm): an int's digits at most.
    protected override int GetStringParamMaxLength() => 10;

    public override bool SelectsFurni => false;

    public override bool SelectsUsers => true;

    public override Task<IWiredSelectionSet> SelectAsync(
        IWiredProcessingContext ctx,
        CancellationToken ct
    )
    {
        var output = new WiredSelectionSet();
        var wantedGroupId = GetPositiveIdParam() ?? State.RoomSnapshot?.Guild?.GuildId.Value;

        if (wantedGroupId is not > 0)
            return Task.FromResult<IWiredSelectionSet>(output);

        foreach (var avatar in AvatarModule.Avatars)
        {
            if (avatar is RoomPlayerAvatar player && player.GuildId == wantedGroupId)
                output.SelectedAvatarIds.Add(player.ObjectId);
        }

        return Task.FromResult<IWiredSelectionSet>(output);
    }
}
