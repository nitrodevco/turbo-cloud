using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Rooms.Object.Furniture;

namespace Turbo.Primitives.Rooms;

/// <summary>
/// A room system that keeps some of its own kind of furni from players who may otherwise pick
/// furni up. The pickup path asks every registered limit and knows none of them: the system that
/// owns the kind recognises its items and refuses with its own message.
/// </summary>
public interface IRoomPickupLimit
{
    /// <summary>
    /// The message a player refused this item is shown (a <c>furni_placement_error</c>); null
    /// when this limit lets them pick it up.
    /// </summary>
    public Task<string?> GetPickUpRefusalAsync(ActionContext ctx, IRoomItem item);
}
