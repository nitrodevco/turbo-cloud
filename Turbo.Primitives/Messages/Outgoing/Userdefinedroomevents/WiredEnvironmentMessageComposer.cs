using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;

/// <summary>
/// Whether the room has a "user clicks user" trigger. While it does, the client reports clicks on
/// avatars with <c>WiredClickUser</c>, holds the avatar menu until the room answers, and stops
/// turning its own avatar towards whoever it clicked (Flash <c>WiredEnvironment</c>,
/// <c>RoomObjectEventHandler.setSelectedAvatar</c>). After the flag come the achievements the
/// room's Achievement Enabler add-ons enable, read only when there are bytes left: the
/// <c>ProgressAchievement</c> editor lists them (<c>HabboUserDefinedRoomEvents.achievementsInRoom</c>)
/// and the achievements window's "wired_games" category shows the <c>WF_</c> ones named here
/// (<c>AchievementController.achievementIsVisible</c>). Build 140 reads the wired windows' half
/// after them, the same way.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record WiredEnvironmentMessageComposer : IComposer
{
    [Id(0)]
    public required bool HasClickUserWired { get; init; }

    /// <summary>The enabled achievement names, without their <c>ACH_WF_</c> prefix.</summary>
    [Id(1)]
    public ImmutableArray<string> EnabledAchievements { get; init; } = [];

    /// <summary>
    /// The inputs of wired windows the room's "UI Input received" boxes wait for, each
    /// <c>&lt;window&gt;.&lt;input&gt;</c>. Every press is reported; a window whose press is not
    /// listed closes without waiting for the answer (habbo-js 140 <c>UnknownClass_875458</c>).
    /// </summary>
    [Id(2)]
    public ImmutableArray<string> UiInputPaths { get; init; } = [];

    /// <summary>The room can open wired windows, so the client warns what such a window is not.</summary>
    [Id(3)]
    public bool ShowUiSafetyWarning { get; init; }
}
