using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Primitives.Packs;

/// <summary>
/// The numbers the hotel gives its clothing, effects and pets, for content that names one
/// (<see cref="ContentNumbers"/>). Read anew for each batch: a pack's own pieces are numbered
/// while it is being installed.
/// </summary>
public interface IContentNumbers
{
    public Task<ContentNumbers> ReadAsync(CancellationToken ct);
}
