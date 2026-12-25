using Turbo.Primitives.Players;

namespace Turbo.Players.Accounts;

/// <summary>
/// What <see cref="HotelOwners.MakeAsync"/> did: who the owner is, whether they were made just now
/// and whether they have ever been in the hotel; or why nobody was made the owner.
/// </summary>
public sealed record HotelOwnerResult(
    PlayerId Player,
    string Name,
    bool Created,
    bool HasLoggedIn,
    string? Error
)
{
    public static HotelOwnerResult Refused(string error) =>
        new(PlayerId.Invalid, string.Empty, false, false, error);
}
