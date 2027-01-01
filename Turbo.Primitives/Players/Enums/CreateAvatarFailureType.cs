namespace Turbo.Primitives.Players.Enums;

/// <summary>
/// Why no avatar was made, sent to client build 153 in place of the new avatar's id. It shows a
/// text of its own for each negative one and "something went wrong" for any other.
/// </summary>
public enum CreateAvatarFailureType
{
    /// <summary>Anything without a code of Habbo's: a registration policy's refusal.</summary>
    Refused = 0,
    TooManyAvatars = -1,

    /// <summary>"You have no free avatar slots"; the client lists the avatars again.</summary>
    OutOfSlots = -2,
    InvalidName = -3,

    /// <summary>The client asks for the starter looks again.</summary>
    InvalidFigure = -4,

    /// <summary>"Verify your email address before creating another avatar"; Turbo keeps no address.</summary>
    IdentityNotVerified = -5,
}
