using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Selectors;

/// <summary>
/// Picks the players who are in a group: the room's own group when the string param is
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
    // selectors/UsersInGroup.js readStringParamFromForm). Cut only once it is read as one.
    protected override int GetStringParamMaxLength() => WiredConfig.StringParamMaxLength;

    protected override Task<string> StoredStringParamAsync(
        string stringParam,
        CancellationToken ct
    ) => Task.FromResult(StoredGroupIdText(stringParam));

    public override bool SelectsFurni => false;

    public override bool SelectsUsers => true;

    public override Task<IWiredSelectionSet> SelectAsync(
        IWiredProcessingContext ctx,
        CancellationToken ct
    )
    {
        var output = new WiredSelectionSet();

        if (GetGroupIdParam() is not { } groupId)
            return Task.FromResult<IWiredSelectionSet>(output);

        // Any group they are in, not only the one they wear (official client capture 2026-12-23).
        foreach (var avatar in AvatarModule.Avatars)
        {
            if (avatar is IRoomPlayer player && player.GuildMemberships.Contains(groupId))
                output.SelectedAvatarIds.Add(player.ObjectId);
        }

        return Task.FromResult<IWiredSelectionSet>(output);
    }
}
