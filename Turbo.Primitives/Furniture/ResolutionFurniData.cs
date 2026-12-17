namespace Turbo.Primitives.Furniture;

/// <summary>
/// Achievement resolution furni data as the client reads it: a string array laid out as a badge
/// display's (<see cref="BadgeDisplayData"/>) - the state, the badge code, the name of who
/// reached it and the date.
/// </summary>
public static class ResolutionFurniData
{
    /// <summary>The badge code of a furni with no badge yet (the client's <c>ACH_NOT_SET</c>).</summary>
    public const string NO_BADGE = "ACH_0";

    public static string[] Compose(int state, string badgeCode, string playerName, string date) =>
        [state.ToString(), badgeCode.Length > 0 ? badgeCode : NO_BADGE, playerName, date];
}
