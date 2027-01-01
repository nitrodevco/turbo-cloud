namespace Turbo.Primitives.Players.Onboarding;

/// <summary>What a player wants a name for, which decides whether a free one is theirs to take.</summary>
public enum NameCheckPurpose
{
    /// <summary>
    /// The new user flow's first name or a paid name change: a client before build 153 asks the
    /// same for both.
    /// </summary>
    OwnName,

    /// <summary>A paid name change, and nothing else.</summary>
    PaidChange,

    /// <summary>The new user flow's first name, or another avatar's.</summary>
    FirstName,
}
