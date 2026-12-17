namespace Turbo.Primitives.Rooms.Enums.Wired;

/// <summary>
/// What a wired UI furni opens (habbo-js 140 <c>UnknownClass_ece851</c>); the short after the
/// furni id in every wired UI message. There is no 4.
/// </summary>
public enum WiredUiType
{
    Notification = 0,
    Warning = 1,
    Confirmation = 2,
    Keyboard = 3,
    Cutscene = 5,
}
