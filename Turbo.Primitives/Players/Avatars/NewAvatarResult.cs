using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Snapshots;

namespace Turbo.Primitives.Players.Avatars;

/// <summary>The avatar made; or, with none, why not.</summary>
public sealed record NewAvatarResult(
    AccountAvatarSnapshot? Created,
    CreateAvatarFailureType Failure
)
{
    public static NewAvatarResult Done(AccountAvatarSnapshot avatar) =>
        new(avatar, CreateAvatarFailureType.Refused);

    public static NewAvatarResult Failed(CreateAvatarFailureType failure) => new(null, failure);
}
