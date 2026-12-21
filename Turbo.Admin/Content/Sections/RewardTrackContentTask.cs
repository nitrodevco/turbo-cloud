using System.Collections.Immutable;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// One task of a track in a pack: its id, what it counts (one of
/// <c>RewardTrackActionTypes</c>), its parameter (none when left out), whether only a premium
/// owner counts it, and its levels in the order of their counts.
/// </summary>
internal sealed record RewardTrackContentTask(
    string? Id,
    string? ActionType,
    string? Parameter,
    bool? Premium,
    ImmutableArray<RewardTrackContentLevel>? Levels
);
