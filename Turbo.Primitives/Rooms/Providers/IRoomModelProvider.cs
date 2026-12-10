using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Rooms.Snapshots.Mapping;

namespace Turbo.Primitives.Rooms.Providers;

public interface IRoomModelProvider
{
    public RoomModelSnapshot GetModelById(int modelId);
    public Task ReloadAsync(CancellationToken ct = default);

    /// <summary>
    /// Re-reads one model and replaces it in the cache, for a model that changed while the hotel
    /// was running: a room saving its own floor plan. Null when the row is gone.
    /// </summary>
    public Task<RoomModelSnapshot?> ReloadModelAsync(int modelId, CancellationToken ct);

    /// <summary>Drops one model from the cache, for a row that was deleted.</summary>
    public void ForgetModel(int modelId);

    /// <summary>
    /// Reads a heightmap as a room would, without keeping it: what it compiles to, or why it does
    /// not read. For a model checked before it is saved, and for showing which stored ones are
    /// left out.
    /// </summary>
    public bool TryCompile(
        string model,
        [NotNullWhen(true)] out CompiledRoomModelSnapshot? compiled,
        out string reason
    );
}
