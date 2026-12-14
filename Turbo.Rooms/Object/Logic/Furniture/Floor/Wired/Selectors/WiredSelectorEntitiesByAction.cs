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

/// <summary>Picks the players currently in the state of the action in param 0.</summary>
[RoomObjectLogic("wf_slc_users_byaction")]
public class WiredSelectorEntitiesByAction(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredSelectorLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredSelectorType.USERS_PERFORMING_ACTION;

    // The sign ("17") or the dance ("dance 4") the editor narrows to, nothing otherwise
    // (habbo-js common/utils/WiredUserAction.js): "dance 4" is the longest it writes.
    protected override int GetStringParamMaxLength() => 7;

    public override bool SelectsFurni => false;

    public override bool SelectsUsers => true;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [new WiredEnumParamRule<WiredAvatarActionType>(WiredAvatarActionType.Wave)];

    public override Task<IWiredSelectionSet> SelectAsync(
        IWiredProcessingContext ctx,
        CancellationToken ct
    )
    {
        var output = new WiredSelectionSet();
        var action = GetIntParamOrDefault(0, WiredAvatarActionType.Wave);

        var now = NowMs();

        foreach (var avatar in AvatarModule.Avatars)
        {
            if (WiredAvatarActionMatcher.IsPerforming(avatar, action, _wiredData.StringParam, now))
                output.SelectedAvatarIds.Add(avatar.ObjectId);
        }

        return Task.FromResult<IWiredSelectionSet>(output);
    }
}
