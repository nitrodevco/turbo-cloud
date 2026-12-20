using System.Collections.Immutable;
using Turbo.Primitives.Plugins.Enums;

namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// One item of a plugin's content and what an install does with it: the row it is in the hotel
/// (null when it is none), what it names that the hotel lacks, and why it was refused or kept.
/// </summary>
public sealed record PluginContentItemReport(
    string Key,
    PluginContentOutcome Outcome,
    string? TargetId,
    ImmutableArray<string> Missing,
    string? Reason
);
