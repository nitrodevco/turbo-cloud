namespace Turbo.Primitives.Achievements.Enums;

/// <summary>
/// Whether an achievement may be picked for a resolution, by the client's numbers: each but the
/// first greys it out and says why (<c>resolution.disabled.1</c>, <c>resolution.disabled.2</c>).
/// </summary>
public enum ResolutionChoiceState
{
    Available = 0,
    AllLevelsCompleted = 1,

    /// <summary>The player has an unfinished resolution for it on another furni.</summary>
    InProgress = 2,
}
