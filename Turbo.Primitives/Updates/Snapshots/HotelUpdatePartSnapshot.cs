using System;
using System.Collections.Immutable;
using Turbo.Primitives.Updates.Enums;

namespace Turbo.Primitives.Updates.Snapshots;

/// <summary>
/// A part of the hotel as the updater last saw it. <see cref="Commits"/> are the newest of the
/// <see cref="CommitCount"/> changes its newest version brings, and <see cref="Restarts"/> is whether the hotel
/// restarts for them. <see cref="Message"/> says why it waits or failed.
/// </summary>
public sealed record HotelUpdatePartSnapshot(
    HotelUpdatePart Part,
    HotelUpdateState State,
    string Branch,
    string Live,
    DateTime? LiveAt,
    string Newest,
    DateTime? NewestAt,
    ImmutableArray<HotelUpdateCommitSnapshot> Commits,
    int CommitCount,
    bool Restarts,
    string Message
);
