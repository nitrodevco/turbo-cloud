using System;
using System.Collections.Immutable;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// A reward track in a plugin's <c>content/reward-tracks.json</c>, by its <c>id</c>, which names
/// its <c>reward_track.&lt;id&gt;.*</c> texts. What a pack leaves out has the track's default: no
/// theme, on, no dates, no premium, no tasks and no prizes.
/// </summary>
internal sealed record RewardTrackContentItem(
    string? Id,
    string? Theme,
    bool? Enabled,
    DateTime? StartsAt,
    DateTime? EndsAt,
    RewardTrackContentPremium? Premium,
    ImmutableArray<RewardTrackContentTask>? Tasks,
    ImmutableArray<RewardTrackContentPrize>? Prizes
);
