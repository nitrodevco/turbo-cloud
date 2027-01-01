namespace Turbo.Primitives.Updates.Enums;

/// <summary>How an update ended.</summary>
public enum HotelUpdateOutcome
{
    /// <summary>The new version is live.</summary>
    Updated,

    /// <summary>There was nothing newer.</summary>
    Nothing,

    /// <summary>It waits for staff: the new version would not load a plugin that is installed, or would delete data.</summary>
    Waiting,

    /// <summary>It was called off, or the hotel was closing already.</summary>
    Postponed,

    /// <summary>It failed. What was live still is.</summary>
    Failed,
}
