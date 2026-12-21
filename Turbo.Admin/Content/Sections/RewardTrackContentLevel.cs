namespace Turbo.Admin.Content.Sections;

/// <summary>One level of a task in a pack: the count that reaches it, and the points it gives.</summary>
internal sealed record RewardTrackContentLevel(int? RequiredCount, int? Points, bool? Premium);
