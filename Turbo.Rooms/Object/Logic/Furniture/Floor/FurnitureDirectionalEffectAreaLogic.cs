using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// An effect area that also turns whoever is on it the way it faces, so they run along it (Sulake's
/// <c>DirectionDependentAvatarEffectAreaFurniture</c>: the treadmill, 194, and the cross trainer,
/// 195). Official client capture 2026-12-24: the step onto it is made facing its way already, also
/// by one who walks on across it, a user as a bot; one who stands on it as it is turned turns with
/// it at the next cycle; a pet is not turned.
/// </summary>
[RoomObjectLogic("effect_area_directional", NeedsCustomParams = true)]
public sealed class FurnitureDirectionalEffectAreaLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureEffectAreaLogic(stuffDataFactory, ctx)
{
    public override Rotation? TurnsAvatarTo(IRoomAvatar avatar) =>
        IsPressedBy(avatar) ? _ctx.RoomObject.Rotation : null;

    // Told of everybody standing on it as they arrive, and again when it is turned under them.
    public override async Task OnInvokeAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        await base.OnInvokeAsync(avatar, ct);

        if (TurnsAvatarTo(avatar) is { } rotation)
            avatar.SetRotation(rotation);
    }
}
