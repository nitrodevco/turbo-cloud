namespace Turbo.Primitives.Updates.Enums;

/// <summary>Where a part stands compared to the newest version of it.</summary>
public enum HotelUpdateState
{
    /// <summary>The newest version is live.</summary>
    Current,

    /// <summary>A newer version can go live.</summary>
    Available,

    /// <summary>The newest version would not load a plugin that is installed, or would delete data, so it waits for staff.</summary>
    Waiting,

    /// <summary>The newest version was called off while the hotel counted down to it.</summary>
    Postponed,

    /// <summary>The newest version didn't build, or the hotel didn't come up on it.</summary>
    Failed,
}
