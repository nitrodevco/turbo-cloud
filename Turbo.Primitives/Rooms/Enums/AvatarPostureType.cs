namespace Turbo.Primitives.Rooms.Enums;

/// <summary>
/// How an avatar holds itself. A client asks for the first two (<c>ChangePosture</c>); an avatar
/// lies down only on a bed.
/// </summary>
public enum AvatarPostureType
{
    Stand = 0,
    Sit = 1,
    Lay = 2,
}
