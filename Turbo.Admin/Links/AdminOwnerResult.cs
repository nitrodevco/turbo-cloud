using Turbo.Primitives.Players;

namespace Turbo.Admin.Links;

/// <summary>
/// What <see cref="AdminOwners.MakeAsync"/> came to: the player who owns the hotel now, or why
/// nobody was made the owner, in words. <see cref="IsTaken"/> when that is because the hotel has a
/// player of the name, who may be them.
/// </summary>
public sealed record AdminOwnerResult(PlayerId Player, string? Error, bool IsTaken = false)
{
    public static AdminOwnerResult Refused(string error) => new(PlayerId.Invalid, error);

    public static AdminOwnerResult Taken(string name) =>
        new(PlayerId.Invalid, $"There is already a player called {name}.", IsTaken: true);
}
