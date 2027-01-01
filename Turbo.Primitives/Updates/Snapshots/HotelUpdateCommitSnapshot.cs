using System;

namespace Turbo.Primitives.Updates.Snapshots;

/// <summary>A change a newer version brings, from the repository it is in (<c>turbo-cloud</c>, <c>turbo-admin</c>...).</summary>
public sealed record HotelUpdateCommitSnapshot(
    string Repository,
    string Commit,
    string Title,
    DateTime At
);
