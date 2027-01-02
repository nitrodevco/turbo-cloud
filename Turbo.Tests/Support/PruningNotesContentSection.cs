using System.Collections.Immutable;
using Turbo.Primitives.Packs;

namespace Turbo.Tests.Support;

/// <summary>
/// Notes an install may delete when their pack no longer has them, but for those whose text
/// starts with <see cref="HELD"/>: what an editor won't let go.
/// </summary>
internal sealed class PruningNotesContentSection(string name, string title, int order)
    : NotesContentSection(name, title, order),
        IPruningContentSection
{
    public const string HELD = "held";

    public Task<ImmutableArray<ContentWritten>> RemoveAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    )
    {
        var removed = ImmutableArray.CreateBuilder<ContentWritten>(rows.Length);

        foreach (var row in rows)
        {
            var id = IdOf(row.TargetId) ?? 0;

            if (
                Rows.TryGetValue(id, out var note)
                && note.Text!.StartsWith(HELD, StringComparison.Ordinal)
            )
            {
                removed.Add(ContentWritten.Refused(row.Key, "Players hold it."));
                continue;
            }

            if (!dryRun)
                Rows.Remove(id);

            removed.Add(ContentWritten.Done(row.Key, row.TargetId));
        }

        return Task.FromResult(removed.MoveToImmutable());
    }
}
