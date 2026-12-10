using System;
using System.Collections.Immutable;

namespace Turbo.Runtime.Jobs;

/// <summary>
/// A job of <see cref="HostJobs{TKind}"/> running, or the last one: what it is, the step it is on
/// and how far through that step, and the newest lines of its log. Each feature shows it as its
/// own snapshot.
/// </summary>
public sealed record HostJobSnapshot<TKind>(
    Guid Id,
    TKind Kind,
    string Title,
    HostJobStatus Status,
    string Phase,
    int Total,
    int Done,
    int Failed,
    ImmutableArray<string> Log,
    string? Result,
    string? Error,
    int PlayerId,
    DateTime StartedAt,
    DateTime? FinishedAt
);
