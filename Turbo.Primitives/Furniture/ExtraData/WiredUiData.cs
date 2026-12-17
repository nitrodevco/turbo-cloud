using System.Collections.Generic;

namespace Turbo.Primitives.Furniture.ExtraData;

/// <summary>
/// What a wired UI furni (<c>wf_ui_*</c>) opens, under <see cref="SECTION"/> in the item extra
/// data. Which fields count depends on the furni's kind. The limits are the ones the hotel's
/// <c>wired.ui.error.*</c> texts name; the client's editor holds the same.
/// </summary>
public sealed record WiredUiData
{
    public const string SECTION = "wired_ui";

    public const int TITLE_MAX_LENGTH = 80;
    public const int BODY_MAX_LENGTH = 2000;
    public const int LABEL_MAX_LENGTH = 40;
    public const int WINDOW_GROUP_MAX_LENGTH = 64;
    public const int WINDOW_ID_MAX_LENGTH = 40;
    public const int OPTION_ID_MAX_LENGTH = 40;
    public const int OPTION_TEXT_MAX_LENGTH = 120;
    public const int MAX_OPTIONS = 20;

    public string WindowGroup { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public string Body { get; init; } = string.Empty;

    public string PrimaryLabel { get; init; } = string.Empty;

    /// <summary>Null when the window has no second button.</summary>
    public string? SecondaryLabel { get; init; }

    /// <summary>Null until a keyboard is first saved, which reads the editor's own start.</summary>
    public List<int>? KeyCodes { get; init; }

    public bool BindWasdToArrows { get; init; } = true;

    public bool RepeatWhenPressed { get; init; } = true;

    public string WindowId { get; init; } = string.Empty;

    public List<WiredUiOptionData> Options { get; init; } = [];
}
