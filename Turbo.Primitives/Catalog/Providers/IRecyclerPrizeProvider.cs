using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Catalog.Snapshots;

namespace Turbo.Primitives.Catalog.Providers;

/// <summary>
/// The recycler's prize table (<c>recycler_levels</c>, <c>recycler_prizes</c>), kept in memory
/// and reloaded when staff or a plugin change it.
/// </summary>
public interface IRecyclerPrizeProvider
{
    /// <summary>
    /// The table as a player is shown it and a recycle draws from it: the levels, lowest first,
    /// each with its odds and those of its prizes the hotel has furni for. A level with none is
    /// left out, so an empty answer is a recycler with nothing to give.
    /// </summary>
    public ImmutableArray<RecyclerPrizeLevelSnapshot> GetPrizeLevels();

    public Task ReloadAsync(CancellationToken ct);
}
