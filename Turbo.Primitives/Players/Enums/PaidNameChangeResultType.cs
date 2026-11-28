namespace Turbo.Primitives.Players.Enums;

/// <summary>
/// The answer to a paid name change (client build 116), as its controller reads it: success closes
/// the window, 3 and 4 say the name is unavailable and anything else that it could not be changed.
/// </summary>
public enum PaidNameChangeResultType : short
{
    Success = 1,
    InvalidName = 2,
    NameInUse = 3,
    NameReserved = 4,
    NotAllowed = 5,
    NoClub = 6,
    Banned = 9,
}
