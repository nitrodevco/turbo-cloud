using System;
using System.Collections.Immutable;
using Turbo.Primitives.ClientReleases.Enums;

namespace Turbo.Primitives.ClientReleases.Snapshots;

/// <summary>The imager that draws the hotel's avatars, badges, pets and furniture, as its service last said.</summary>
public sealed record ClientImagerSnapshot
{
    public required ClientImagerStatus Status { get; init; }

    /// <summary>The commit it was last given to run; null before one was built, and while it is off.</summary>
    public string? Wanted { get; init; }

    /// <summary>The commit that draws now; null when none does.</summary>
    public string? Running { get; init; }

    public DateTime? RunningSinceUtc { get; init; }

    /// <summary>Where that one listens, for the web server in front of it: <c>127.0.0.1:3030</c>.</summary>
    public string? ListensAt { get; init; }

    /// <summary>Why <see cref="Wanted"/> does not run, in words; null when it does.</summary>
    public string? Problem { get; init; }

    /// <summary>What the service and its imagers said last.</summary>
    public ImmutableArray<string> Log { get; init; } = [];
}
