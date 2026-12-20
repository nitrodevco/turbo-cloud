using System.Collections.Immutable;
using System.Linq;
using Turbo.Primitives.Plugins.Enums;

namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// One section of a plugin's content: its items and what became of each, the items of its file
/// that could not be read, and <see cref="Error"/> when the whole section could not be installed
/// (the server has no such section, or its editor failed).
/// </summary>
public sealed record PluginContentSectionReport(
    string Section,
    string Title,
    ImmutableArray<PluginContentItemReport> Items,
    ImmutableArray<ContentFault> Faults,
    string? Error
)
{
    public int Count(PluginContentOutcome outcome) => Items.Count(x => x.Outcome == outcome);

    /// <summary>The items of the pack that could not be read, counting a failed section as one.</summary>
    public int Unreadable => Faults.Length + (Error is null ? 0 : 1);

    /// <summary>"Room models: 3 added, 1 kept as the hotel's.", or why the section failed.</summary>
    public string Describe() =>
        Error is not null ? $"{Title}: {Error}"
        : PluginContentReport.Words(Count, Faults.Length) is { Length: > 0 } words
            ? $"{Title}: {words}."
        : $"{Title}: nothing changed.";
}
