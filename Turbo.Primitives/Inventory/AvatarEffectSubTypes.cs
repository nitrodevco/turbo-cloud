namespace Turbo.Primitives.Inventory;

/// <summary>
/// An avatar effect's sub type, as the client reads it (<c>AvatarEffect.subType</c>). A costume
/// is what the costume hopper lets in, and the client's "Get a costume" button on that hopper's
/// refusal opens the avatar editor's effects tab for a player who owns one, the costumes catalog
/// page for anyone else (<c>CustomUserNotificationWidget</c>).
/// </summary>
public static class AvatarEffectSubTypes
{
    public const int EFFECT = 0;
    public const int COSTUME = 1;
}
