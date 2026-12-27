namespace Turbo.Primitives.ClientReleases.Enums;

/// <summary>What a build's word that it is published led to.</summary>
public enum ClientBuildReport
{
    /// <summary>It has the ids the server speaks already: there is nothing to bring into use.</summary>
    NothingToDo,

    /// <summary>The hotel is changing to its ids.</summary>
    Changing,

    /// <summary>It was made with other ids than the ones waiting.</summary>
    OtherIds,
}
