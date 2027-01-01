using System;
using System.Collections.Immutable;
using Turbo.Primitives.ClientReleases.Enums;

namespace Turbo.Primitives.ClientReleases.Snapshots;

/// <summary>A job that changes the client, running or the last one: its step, its log and how it ended.</summary>
public sealed record ClientJobSnapshot(
    Guid Id,
    string Title,
    ClientJobStatus Status,
    string Phase,
    int Total,
    int Done,
    ImmutableArray<string> Log,
    string? Result,
    string? Error,
    int PlayerId,
    DateTime StartedAt,
    DateTime? FinishedAt
);
