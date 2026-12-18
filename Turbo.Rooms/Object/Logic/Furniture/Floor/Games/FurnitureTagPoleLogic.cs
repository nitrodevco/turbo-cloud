using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Rooms.Grains.Systems;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Games;

/// <summary>
/// The pole of a tag game (<c>es_tagging</c> for ice tag, <c>easter11_tag</c> for bunny run;
/// roller skating has none, so nobody is tagged on the rink). Its furni data's
/// <c>customparams</c> is the game's number. Each pole is a tagger's place in its game, which has
/// no tagger without one (<see cref="RoomTagSystem"/>), and it lights for <see cref="FLASH_MS"/>
/// when its place is handed on, as in Arcturus Morningstar (<c>TagGame.tagged</c>).
/// </summary>
[RoomObjectLogic(LOGIC_NAME, NeedsCustomParams = true)]
public class FurnitureTagPoleLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "tag_pole";

    public const int FLASH_MS = 1000;

    private const int IDLE_STATE = 0;
    private const int TAGGED_STATE = 1;

    public RoomObjectId ObjectId => _ctx.ObjectId;

    /// <summary>The tag game it is a pole of; 0 when its furni data names none.</summary>
    public int TagGameId { get; } =
        int.TryParse(
            ctx.Definition.CustomParams?.Trim(),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var tagGameId
        )
            ? tagGameId
            : 0;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Nobody;

    public async Task FlashAsync()
    {
        await SetStateAsync(TAGGED_STATE);

        TimerSystem.Schedule(_ctx.ObjectId, FLASH_MS, _ => SetStateAsync(IDLE_STATE));
    }

    public override Task OnAttachAsync(CancellationToken ct)
    {
        PutOut();

        return base.OnAttachAsync(ct);
    }

    public override async Task OnPlaceAsync(ActionContext ctx, CancellationToken ct)
    {
        await base.OnPlaceAsync(ctx, ct);

        if (TagGameId > 0)
            await TagSystem.AddPoleAsync(TagGameId, ct);
    }

    public override async Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        TimerSystem.Cancel(_ctx.ObjectId);
        PutOut();

        await base.OnPickupAsync(ctx, ct);

        if (TagGameId > 0)
            await TagSystem.ForgetPoleAsync(TagGameId, _ctx.ObjectId, ct);
    }

    private void PutOut() => EndPassingState(TAGGED_STATE.ToString(), IDLE_STATE.ToString());
}
