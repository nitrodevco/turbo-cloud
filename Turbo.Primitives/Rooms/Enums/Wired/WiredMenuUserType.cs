namespace Turbo.Primitives.Rooms.Enums.Wired;

/// <summary>Whose menu a "Context Menu Item" is in, seen from who opens it (<c>wiredfurni.context_menu.restrictions.user.*</c>).</summary>
public enum WiredMenuUserType
{
    Everyone = 0,
    SameTeam = 1,
    EveryoneButMe = 2,
    OnlyMe = 3,
    OtherTeams = 4,
}
