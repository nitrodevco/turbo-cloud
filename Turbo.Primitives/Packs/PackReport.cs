using System;
using System.Collections.Immutable;
using System.Linq;
using Turbo.Primitives.Packs.Enums;

namespace Turbo.Primitives.Packs;

/// <summary>
/// What installing a pack does, section by section: the plan before an install (its dry run),
/// what an install did, or what the ledger holds of the pack now. <see cref="Version"/> is the
/// pack's version it is about, null when no install of it came to its end.
/// </summary>
public sealed record PackReport(
    string PackKey,
    string? Version,
    ImmutableArray<PackSectionReport> Sections
)
{
    /// <summary>
    /// The player the pack's rooms are built for, as staff named them; null for the hotel's
    /// owner.
    /// </summary>
    public string? RoomOwner { get; init; }

    public bool IsEmpty => Sections.IsDefaultOrEmpty;

    public int Count(PackOutcome outcome) => Sections.Sum(x => x.Count(outcome));

    /// <summary>"3 added, 2 adopted, 1 waiting", naming only what happened; empty when nothing did.</summary>
    public string Summary() => Words(Count, Sections.Sum(x => x.Unreadable));

    /// <summary>The counts by outcome in words, for a section or a whole report.</summary>
    internal static string Words(Func<PackOutcome, int> count, int unreadable)
    {
        string?[] parts =
        [
            Part(PackOutcome.Given, "added"),
            Part(PackOutcome.Updated, "updated"),
            Part(PackOutcome.Adopted, "adopted"),
            Part(PackOutcome.Kept, "kept as the hotel's"),
            Part(PackOutcome.Waiting, "waiting"),
            Part(PackOutcome.Refused, "refused"),
            Part(PackOutcome.Removed, "left removed"),
            Part(PackOutcome.Dropped, "no longer in the pack"),
            Part(PackOutcome.Pruned, "deleted"),
            unreadable > 0 ? $"{unreadable} unreadable" : null,
        ];

        return string.Join(", ", parts.OfType<string>());

        string? Part(PackOutcome outcome, string what) =>
            count(outcome) is > 0 and var n ? $"{n} {what}" : null;
    }
}
