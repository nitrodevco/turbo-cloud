using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Primitives.Rooms.Snapshots.Wired;

/// <summary>
/// What a wired UI furni (<c>wf_ui_*</c>) opens, as its editor saves it and as a user sees it
/// (habbo-js 140 <c>UnknownClass_ece851</c>). Which fields travel depends on
/// <see cref="Type"/>: a dialog's message and buttons, a keyboard's keys, a cutscene's choices.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record WiredUiSnapshot
{
    [Id(0)]
    public required RoomObjectId FurniId { get; init; }

    [Id(1)]
    public required WiredUiType Type { get; init; }

    /// <summary>The "Window Group": only one window of a group is open at a time; empty for none.</summary>
    [Id(2)]
    public string WindowGroup { get; init; } = string.Empty;

    /// <summary>Empty for the client's own title of the type (<c>wired.ui.default.title.&lt;type&gt;</c>).</summary>
    [Id(3)]
    public string Title { get; init; } = string.Empty;

    [Id(4)]
    public string Body { get; init; } = string.Empty;

    /// <summary>Empty for the client's own label (<c>wired.ui.default.primary.&lt;type&gt;</c>).</summary>
    [Id(5)]
    public string PrimaryLabel { get; init; } = string.Empty;

    /// <summary>The second button's label; null when the window has none (a warning may go without).</summary>
    [Id(6)]
    public string? SecondaryLabel { get; init; }

    /// <summary>The key codes a keyboard offers.</summary>
    [Id(7)]
    public ImmutableArray<int> KeyCodes { get; init; } = [];

    [Id(8)]
    public bool BindWasdToArrows { get; init; }

    [Id(9)]
    public bool RepeatWhenPressed { get; init; }

    /// <summary>A cutscene's "Window identifier", unique among the room's cutscenes.</summary>
    [Id(10)]
    public string WindowId { get; init; } = string.Empty;

    [Id(11)]
    public ImmutableArray<WiredUiOptionSnapshot> Options { get; init; } = [];
}
