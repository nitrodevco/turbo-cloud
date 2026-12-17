namespace Turbo.Primitives.Gamedata.Enums;

/// <summary>
/// How a part of a file (a window, a text, an image) differs from the older copy compared to the
/// newer: a publish target's to the hotel's, or the hotel's to what Habbo's release would build.
/// </summary>
public enum AssetDiffChange
{
    /// <summary>The newer copy has it and the older does not.</summary>
    Added = 0,

    /// <summary>The older copy has it and the newer does not.</summary>
    Removed = 1,

    /// <summary>Both have it, holding something else.</summary>
    Changed = 2,
}
