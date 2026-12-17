namespace Turbo.Primitives.Rooms.Enums.Wired;

/// <summary>
/// The answer to a save of a wired window: 0 closes the editor, anything else shows the hotel
/// text <c>wired.ui.error.&lt;n&gt;</c> (habbo-js 140 <c>UnknownClass_875458</c>). The numbers
/// missing here have no hotel text.
/// </summary>
public enum WiredUiSaveErrorType
{
    None = 0,

    /// <summary>"The window type does not match this furniture"</summary>
    TypeMismatch = 1,

    /// <summary>"The title can contain up to 80 characters"</summary>
    TitleTooLong = 2,

    /// <summary>"The message can contain up to 2000 characters"</summary>
    BodyTooLong = 3,

    /// <summary>"Button labels can contain up to 40 characters"</summary>
    ButtonLabelTooLong = 4,

    /// <summary>"The Window Group can contain up to 64 characters"</summary>
    WindowGroupTooLong = 5,

    /// <summary>"You do not have permission to configure this window"</summary>
    NoPermission = 6,

    /// <summary>"The UI furniture is no longer in this room"</summary>
    FurniGone = 7,

    /// <summary>"Please change the window text before saving": the word filter's answer.</summary>
    TextNotAllowed = 8,

    /// <summary>"Window Group can contain only lowercase letters, numbers and underscores"</summary>
    WindowGroupSyntax = 10,

    /// <summary>"Select at least one supported keyboard key, without duplicates"</summary>
    InvalidKeys = 19,

    /// <summary>"Enter a window identifier of 1 to 40 characters using lowercase letters, numbers and underscores"</summary>
    InvalidWindowId = 23,

    /// <summary>"Another cutscene window in this room already uses this identifier"</summary>
    WindowIdInUse = 24,

    /// <summary>"Add between 1 and 20 options"</summary>
    OptionCount = 25,

    /// <summary>"Option identifiers can contain up to 40 lowercase letters, numbers and underscores."</summary>
    InvalidOptionId = 26,

    /// <summary>"Each option must have a unique identifier, including automatically assigned numbers"</summary>
    DuplicateOptionId = 27,

    /// <summary>"Enter text for every option, using 1 to 120 characters on one line"</summary>
    InvalidOptionText = 28,
}
