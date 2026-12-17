using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// "Camera Follows Object": keeps one furni or user in the middle of the screen until the camera
/// is moved, stopped or the object is gone. Needs the camera controlled.
/// </summary>
[RoomObjectLogic("wf_act_cine_follow_object")]
public class WiredActionCinematicFollowObject(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredCinematicActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.CINEMATIC_FOLLOW_OBJECT;

    protected override bool AllowsWallFurni => true;

    public override List<IWiredParamRule> GetIntParamRules() => [new WiredBoolParamRule(false)];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() =>
        [WiredSources.Users, WiredSources.Users];

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var target = GetSubjects(ctx, GetIntParamOrDefault(0, false)).FirstOrDefault();

        if (target is null)
            return false;

        var (category, objectId) = RoomWiredCinematicSystem.AddressOf(target);

        return await PlayForViewersAsync(ctx, [category, objectId], needsControl: true, ct);
    }
}
