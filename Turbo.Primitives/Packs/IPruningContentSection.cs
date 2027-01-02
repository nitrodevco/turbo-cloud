using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Primitives.Packs;

/// <summary>
/// A content section a pack holds the whole of, as a catalogue's pages: an install may delete
/// the rows the pack gave whose items it no longer has, when staff ask for it
/// (<see cref="PackInstallOptions.Prune"/>). A row of any other section stays when its item
/// leaves the pack.
/// </summary>
public interface IPruningContentSection : IContentSection
{
    /// <summary>
    /// Why no install deletes a row of it, for a section that refuses every one; null where an
    /// install that is asked to may. The plan says it of what a newer pack no longer has.
    /// </summary>
    public string? WhyRowsStay => null;

    /// <summary>
    /// Deletes these rows the pack gave, each answering in <paramref name="rows"/>' order. A row
    /// the hotel stands on is refused with why, and stays. On a dry run nothing is deleted, and
    /// each row answers as it would.
    /// </summary>
    public Task<ImmutableArray<ContentWritten>> RemoveAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    );
}
