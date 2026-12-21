using System;
using System.Collections.Immutable;
using System.Linq;
using Turbo.Primitives.Plugins.Enums;

namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// What installing a plugin's content does, section by section: the plan before an install (its
/// dry run), what an install did, or what the ledger holds of the plugin now.
/// <see cref="Version"/> is the plugin version whose content it is.
/// </summary>
public sealed record PluginContentReport(
    string PluginKey,
    string? Version,
    ImmutableArray<PluginContentSectionReport> Sections
)
{
    /// <summary>
    /// The player the plugin's rooms are built for, as staff named them; null for the hotel's
    /// owner.
    /// </summary>
    public string? RoomOwner { get; init; }

    public bool IsEmpty => Sections.IsDefaultOrEmpty;

    public int Count(PluginContentOutcome outcome) => Sections.Sum(x => x.Count(outcome));

    /// <summary>"3 added, 2 adopted, 1 waiting", naming only what happened; empty when nothing did.</summary>
    public string Summary() => Words(Count, Sections.Sum(x => x.Unreadable));

    /// <summary>The counts by outcome in words, for a section or a whole report.</summary>
    internal static string Words(Func<PluginContentOutcome, int> count, int unreadable)
    {
        string?[] parts =
        [
            Part(PluginContentOutcome.Given, "added"),
            Part(PluginContentOutcome.Updated, "updated"),
            Part(PluginContentOutcome.Adopted, "adopted"),
            Part(PluginContentOutcome.Kept, "kept as the hotel's"),
            Part(PluginContentOutcome.Waiting, "waiting"),
            Part(PluginContentOutcome.Refused, "refused"),
            Part(PluginContentOutcome.Removed, "left removed"),
            Part(PluginContentOutcome.Dropped, "no longer in the pack"),
            Part(PluginContentOutcome.Pruned, "deleted"),
            unreadable > 0 ? $"{unreadable} unreadable" : null,
        ];

        return string.Join(", ", parts.OfType<string>());

        string? Part(PluginContentOutcome outcome, string what) =>
            count(outcome) is > 0 and var n ? $"{n} {what}" : null;
    }
}
