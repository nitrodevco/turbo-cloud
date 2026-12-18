using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Rooms.Grains.Systems;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// The field of a tag game: the ice of ice tag (<c>es_skating_ice</c>), the rink of roller
/// skating (<c>val11_floor</c>) and the grass of bunny run (<c>easter11_grasspatch</c>). Its
/// furni data's <c>customparams</c> are the game's effects and number (<see cref="TagEffects"/>).
/// A player who steps on it skates in the game; the room's <see cref="RoomTagSystem"/> plays it.
/// </summary>
[RoomObjectLogic(LOGIC_NAME, NeedsCustomParams = true)]
public class FurnitureTagFieldLogic : FurnitureFloorLogic
{
    public const string LOGIC_NAME = "tag_field";

    private readonly TagEffects _effects;

    /// <summary>The tag game it is a field of; 0 when its furni data names none, and it is plain floor.</summary>
    public int TagGameId { get; }

    public FurnitureTagFieldLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
        : base(stuffDataFactory, ctx)
    {
        if (TagEffects.TryParse(ctx.Definition.CustomParams, out _effects, out var tagGameId))
            TagGameId = tagGameId;
    }

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Nobody;

    public override async Task OnWalkOnAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        await base.OnWalkOnAsync(avatar, ct);

        if (TagGameId > 0 && avatar is IRoomPlayer player)
            await TagSystem.StepOnFieldAsync(player, TagGameId, _effects, ct);
    }

    public override async Task OnWalkOffAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        await base.OnWalkOffAsync(avatar, ct);

        // A step tells the tile left before the tile landed on: who is out is known once it is
        // settled, on the next timer run.
        if (TagGameId > 0)
            TimerSystem.Schedule(_ctx.ObjectId, 0, SettleAsync);
    }

    public override async Task OnPlaceAsync(ActionContext ctx, CancellationToken ct)
    {
        await base.OnPlaceAsync(ctx, ct);

        if (TagGameId > 0)
            TagSystem.CountFields(TagGameId);
    }

    public override async Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        TimerSystem.Cancel(_ctx.ObjectId);

        await base.OnPickupAsync(ctx, ct);

        if (TagGameId > 0)
            await TagSystem.SettleAsync(TagGameId, _ctx.ObjectId, ct);
    }

    private Task SettleAsync(CancellationToken ct) =>
        TagSystem.SettleAsync(TagGameId, withoutFieldId: null, ct);
}
