using System;
using System.Collections.Immutable;

namespace Turbo.Gamedata.ClientReleases.Imager;

/// <summary><c>state.json</c>, what the imager's service says of itself every few seconds.</summary>
internal sealed record ImagerServiceState
{
    /// <summary>When it wrote this; null once it was stopped.</summary>
    public DateTime? SeenAt { get; init; }

    /// <summary>The last request it is done with, whatever became of it.</summary>
    public string? Request { get; init; }

    /// <summary>Why the build asked for does not run.</summary>
    public string? Failed { get; init; }

    public RunningImager? Running { get; init; }

    /// <summary>The build that last answered, which it goes back to.</summary>
    public ImagerBuild? Last { get; init; }

    public ImmutableArray<string> Log { get; init; } = [];

    internal sealed record RunningImager(
        string Build,
        string Commit,
        string Address,
        DateTime Since
    );
}
