using System;
using System.Collections.Immutable;
using Turbo.Primitives.Updates.Enums;

namespace Turbo.Primitives.Updates.Snapshots;

/// <summary>
/// The version of the hotel that is live and the newest there is, as the updater last saw them.
/// <see cref="Commits"/> are the newest of the <see cref="CommitCount"/> changes that one brings, and
/// <see cref="Restarts"/> is whether the hotel restarts for them. <see cref="Message"/> says why it waits or failed.
/// </summary>
public sealed record HotelUpdateVersionSnapshot(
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
