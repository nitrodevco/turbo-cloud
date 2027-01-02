using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Gamedata;

/// <summary>
/// Every change made to the hotel's gamedata, newest first, and rolling one back. A rollback is a
/// change set of its own, which can't be rolled back in turn. An old set stays listed without its
/// changes (<see cref="GamedataChangeSetSnapshot.DetailsDeleted"/>).
/// </summary>
public interface IGamedataHistoryService
{
    /// <summary>
    /// A page of the sets that changed a record of one of the types given, newest first, with how
    /// many those types take in on every page; every set when none is given.
    /// </summary>
    public Task<GamedataHistoryPage> PageAsync(
        int page,
        IReadOnlyCollection<GamedataRecordType> recordTypes,
        CancellationToken ct
    );

    /// <summary>The set's changes, none once they were deleted; null when there is no such set.</summary>
    public Task<ImmutableArray<GamedataChangeSnapshot>?> GetChangesAsync(
        int changeSetId,
        CancellationToken ct
    );

    /// <summary>
    /// Undoes the set: each field it changed goes back to its earlier value, unless it has
    /// changed again since, and each row it made is removed, unless something uses it now. Null
    /// when there is no such set; throws <see cref="System.InvalidOperationException"/> when it
    /// has been rolled back already, is a rollback itself, or its changes were deleted.
    /// </summary>
    public Task<GamedataRollbackResult?> RollbackAsync(
        int changeSetId,
        PlayerId player,
        CancellationToken ct
    );
}
