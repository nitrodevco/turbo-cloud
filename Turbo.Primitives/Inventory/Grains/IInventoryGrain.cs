using System.Threading;
using System.Threading.Tasks;
using Orleans;

namespace Turbo.Primitives.Inventory.Grains;

public partial interface IInventoryGrain : IGrainWithIntegerKey
{
    /// <summary>
    /// The owner was renamed (a paid name change): what this inventory makes from now on carries
    /// the new name - a pet or bot placed, a trophy engraved - and its pets and bots are read
    /// again. Told by the player grain, never awaited.
    /// </summary>
    public Task OnOwnerRenamedAsync(string name, CancellationToken ct);
}
