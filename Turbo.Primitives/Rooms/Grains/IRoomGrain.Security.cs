using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Snapshots.Settings;

namespace Turbo.Primitives.Rooms.Grains;

public partial interface IRoomGrain
{
    public Task<RoomControllerType> GetControllerLevelAsync(
        PlayerId playerId,
        CancellationToken ct
    );

    /// <summary>
    /// Players with explicitly assigned rights, or null when the caller is below owner level.
    /// </summary>
    public Task<ImmutableArray<RoomControllerSnapshot>?> GetControllersAsync(
        ActionContext ctx,
        CancellationToken ct
    );
    public Task GiveRightsToPlayerAsync(ActionContext ctx, PlayerId playerId, CancellationToken ct);

    /// <summary>
    /// Takes away the rights of those of the players who have them, in one go. Owner only, and
    /// not in a group's room, whose rights come from the group.
    /// </summary>
    public Task RemoveRightsFromPlayersAsync(
        ActionContext ctx,
        ImmutableArray<PlayerId> playerIds,
        CancellationToken ct
    );

    /// <summary>
    /// Revokes every explicitly assigned right in the room. Owner only.
    /// </summary>
    public Task RemoveAllRightsAsync(ActionContext ctx, CancellationToken ct);
}
