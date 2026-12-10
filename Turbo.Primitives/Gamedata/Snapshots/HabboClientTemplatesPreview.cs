using System.Collections.Immutable;
using Orleans;

namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>
/// What taking in the window templates of Habbo's HTML client would do now, before anything is
/// built: the libraries of the release followed whose templates the hotel lacks, those Habbo
/// changed since the hotel's bundles were built, and those the release no longer has. A build
/// leaves the templates as they are until these are taken in.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record HabboClientTemplatesPreview
{
    /// <summary>The release of Habbo's HTML client the hotel builds from.</summary>
    [Id(0)]
    public required string Version { get; init; }

    /// <summary>The environment that release is of: <c>production</c> or <c>sandbox</c>.</summary>
    [Id(1)]
    public required string Environment { get; init; }

    /// <summary>The release the hotel's template bundles were built from; null when it is not known.</summary>
    [Id(2)]
    public string? TakenVersion { get; init; }

    /// <summary>The libraries waiting, by name; empty when the templates are the release's.</summary>
    [Id(3)]
    public required ImmutableArray<HabboClientTemplateUpdate> Items { get; init; }
}
