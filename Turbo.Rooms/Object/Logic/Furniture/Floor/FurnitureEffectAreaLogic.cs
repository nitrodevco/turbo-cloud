using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Quests;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// Furni that puts an avatar effect on whoever stands on it and takes it off when they step off
/// (Sulake's <c>AvatarEffectAreaFurniture</c>: pools and hot tubs swim, 29; dance floors, 140;
/// trampolines and bouncy castles, 193; the Builders Club water block). The effect is its
/// definition's <c>customparams</c> and is the hotel's, not one the player owns.
/// <para>
/// Official client capture 2026-12-23 and 2026-12-24 (a trampoline, a treadmill, a cross trainer
/// and a pool): as the step onto it begins it goes to state 1 and the effect goes on, and as the
/// step off it begins both go again, also for one who only walks across. That holds for a pool
/// whose furni data lists no states. The effect kept before it does not come back after it. Bots
/// count as users do; a pet neither presses it nor wears its effect. Nobody can use it (usage 0).
/// </para>
/// <para>
/// Stepping from one tile of it onto another, or onto other furni with the same effect, keeps the
/// effect on: a step tells the tile left before the tile landed on, so the effect is only taken
/// off once the step is settled and the avatar stands on nothing that gives it. An avatar that
/// put on something else meanwhile keeps it.
/// </para>
/// </summary>
[RoomObjectLogic("effect_area", NeedsCustomParams = true)]
public class FurnitureEffectAreaLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurniturePressurePlateLogic(stuffDataFactory, ctx)
{
    private readonly int? _effectId = AvatarEffectFurni.EffectIdOf(ctx.Definition);

    /// <summary>
    /// The effects the client takes for swimming (<c>AvatarInfoWidget.isSwimming</c>): getting one
    /// from water counts for a reward track's <c>swim</c> task, and it is shown over a wired
    /// effect, where a trampoline's or a cross trainer's is not (official client capture
    /// 2026-12-23).
    /// </summary>
    private static readonly HashSet<int> SWIM_EFFECT_IDS = [29, 30, 185];

    /// <summary>Avatars that stepped off it, settled on the next timer run.</summary>
    private readonly HashSet<RoomObjectId> _leaving = [];

    protected override bool IsPressedBy(IRoomAvatar avatar) => avatar is not IRoomPet;

    public override async Task OnWalkOnAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        await base.OnWalkOnAsync(avatar, ct);

        _leaving.Remove(avatar.ObjectId);

        // A teleport's effect stays until it ends, and this one comes on then.
        if (HasEffectFor(avatar) && avatar.EffectSource != AvatarEffectSource.Teleport)
            await PutEffectOnAsync(avatar, ct);
    }

    public override async Task OnWalkOffAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        _leaving.Add(avatar.ObjectId);

        await base.OnWalkOffAsync(avatar, ct);
    }

    public override async Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        _leaving.Clear();

        IRoomAvatar[] standing =
        [
            .. FloorFootprint
                .Of(_ctx.RoomObject)
                .Tiles()
                .SelectMany(tile => AvatarModule.GetAvatarsOnTile(MapModule.ToIdx(tile.X, tile.Y))),
        ];

        await base.OnPickupAsync(ctx, ct);

        foreach (var avatar in standing)
            await TakeEffectOffAsync(avatar, ct);
    }

    /// <summary>Whether it has an effect for this avatar: a pet shows none.</summary>
    internal bool HasEffectFor(IRoomAvatar avatar) => _effectId > 0 && avatar is not IRoomPet;

    /// <summary>Puts its effect on an avatar that stands on it, unless it wears it already.</summary>
    internal async Task PutEffectOnAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        if (_effectId is not { } effectId || avatar.EffectId == effectId)
            return;

        var swims = SWIM_EFFECT_IDS.Contains(effectId);

        await AvatarModule.SetAvatarEffectAsync(
            avatar.ObjectId,
            effectId,
            swims ? AvatarEffectSource.Water : AvatarEffectSource.Area,
            ct
        );

        if (swims)
            CountRewardTrackAction(avatar, RewardTrackActionTypes.SWIM);
    }

    protected override async Task LookAgainAsync(CancellationToken ct)
    {
        foreach (var objectId in _leaving.ToArray())
        {
            _leaving.Remove(objectId);

            if (
                AvatarModule.TryGetAvatar(objectId, out var avatar)
                && !GivesSameEffect(MapModule.TileOf(avatar))
            )
                await TakeEffectOffAsync(avatar, ct);
        }

        await base.LookAgainAsync(ct);
    }

    private Task TakeEffectOffAsync(IRoomAvatar avatar, CancellationToken ct) =>
        HasEffectFor(avatar) && avatar.EffectId == _effectId
            ? AvatarModule.SetAvatarEffectAsync(avatar.ObjectId, 0, ct)
            : Task.CompletedTask;

    private bool GivesSameEffect(int tileIdx) =>
        MapModule.TryGetHighestFloorItem(tileIdx, out var item)
        && item.Logic is FurnitureEffectAreaLogic area
        && area._effectId == _effectId;
}
