using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace WiredBlueprints;

/// <summary>
/// Where a room's blueprints are kept: the drawing, and which virtual items it built (so the
/// next build, or a delete, finds them again). What a blueprint runs is those items, which the
/// room saves itself.
/// </summary>
public interface IBlueprintStore
{
    Task<IReadOnlyList<BlueprintGraph>> InAsync(int roomId, CancellationToken ct);

    Task<BlueprintGraph?> FindAsync(int roomId, string id, CancellationToken ct);

    Task SaveAsync(int roomId, BlueprintGraph graph, CancellationToken ct);

    Task RemoveAsync(int roomId, string id, CancellationToken ct);
}
