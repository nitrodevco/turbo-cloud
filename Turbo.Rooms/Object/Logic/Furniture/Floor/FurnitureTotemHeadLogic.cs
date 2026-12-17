using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A totem's head (<c>totem_head</c>, "Which animal are you?"; the Jungle Totem Body): a use, or
/// wired's toggle, turns it into the next animal. Its colour is not its own: it has that of the
/// legs under it, and none without legs (<see cref="TotemStates"/>).
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureTotemHeadLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureTotemPieceLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "totem_head";

    private int Animal => TotemStates.AnimalOfHead(GetState());

    public override int GetNextToggleableState() => StateOf((Animal + 1) % TotemStates.ANIMALS);

    public override int GetPrevToggleableState() =>
        StateOf((Animal + TotemStates.ANIMALS - 1) % TotemStates.ANIMALS);

    public override async Task OnPlaceAsync(ActionContext ctx, CancellationToken ct)
    {
        await base.OnPlaceAsync(ctx, ct);

        // The room is told of the head itself right after, in the state it has by then.
        await TakeColourAsync(refresh: false);
    }

    public override async Task OnMoveAsync(ActionContext ctx, int prevIdx, CancellationToken ct)
    {
        await base.OnMoveAsync(ctx, prevIdx, ct);
        await TakeColourAsync();
    }

    /// <summary>Takes the colour of the legs under it now; what it is under or on changed.</summary>
    internal Task TakeColourAsync(bool refresh = true)
    {
        var state = StateOf(Animal);

        return state != GetState() ? SetStateAsync(state, refresh) : Task.CompletedTask;
    }

    private int StateOf(int animal) =>
        TotemStates.HeadOf(animal, Under<FurnitureTotemLegLogic>()?.GetState());
}
