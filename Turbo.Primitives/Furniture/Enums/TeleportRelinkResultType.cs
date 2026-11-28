namespace Turbo.Primitives.Furniture.Enums;

/// <summary>
/// The answer to a teleport relink. The client reads zero as linked and anything else as "could
/// not be linked", with no reason shown, so there is one refusal.
/// </summary>
public enum TeleportRelinkResultType
{
    Success = 0,
    Failed = 1,
}
