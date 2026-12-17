using Orleans;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Navigator.Enums;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Rooms;

namespace Turbo.Primitives.Players.Snapshots.Settings;

[GenerateSerializer, Immutable]
public sealed record PlayerSettingsSnapshot
{
    [Id(0)]
    public required int GenericVolume { get; init; }

    [Id(1)]
    public required int FurniVolume { get; init; }

    [Id(2)]
    public required int TraxVolume { get; init; }

    [Id(3)]
    public required bool RoomInvitesIgnored { get; init; }

    [Id(4)]
    public required bool RoomCameraFollowDisabled { get; init; }

    [Id(5)]
    public required UIFlags UIFlags { get; init; }

    [Id(6)]
    public required int ChatStyleId { get; init; }

    [Id(7)]
    public required ChatSizeType ChatFontSize { get; init; }

    [Id(8)]
    public required ChatModeType ChatMode { get; init; }

    [Id(9)]
    public required ChatBubbleWidthType ChatBubbleWidth { get; init; }

    [Id(10)]
    public required ChatScrollSpeedType ChatScrollSpeed { get; init; }

    [Id(11)]
    public required bool WiredMenuButton { get; init; }

    [Id(12)]
    public required bool WiredInspectButton { get; init; }

    [Id(13)]
    public required bool WiredPlayTestMode { get; init; }

    [Id(14)]
    public required int WiredVariableSyntaxMode { get; init; }

    [Id(15)]
    public required bool WiredWhisperDisabled { get; init; }

    [Id(16)]
    public required bool WiredShowAllNotifications { get; init; }

    [Id(17)]
    public required string WiredUIStyle { get; init; }

    [Id(18)]
    public required int OnlineIndicatorPreference { get; init; }

    [Id(19)]
    public required RoomId HomeRoomId { get; init; }

    [Id(20)]
    public required int NavigatorWindowX { get; init; }

    [Id(21)]
    public required int NavigatorWindowY { get; init; }

    [Id(22)]
    public required int NavigatorWindowWidth { get; init; }

    [Id(23)]
    public required int NavigatorWindowHeight { get; init; }

    [Id(24)]
    public required bool NavigatorLeftPaneHidden { get; init; }

    [Id(25)]
    public required NavigatorViewModeType NavigatorResultsMode { get; init; }

    /// <summary>Whether others may not ask this player to be a friend.</summary>
    [Id(26)]
    public required bool FriendRequestsDisabled { get; init; }

    /// <summary>Whether the player's profile is hidden from others.</summary>
    [Id(27)]
    public required bool ProfileHidden { get; init; }

    /// <summary>The Discord settings' version; 0 when the player never saved them.</summary>
    [Id(28)]
    public int DiscordPreferencesVersion { get; init; }

    [Id(29)]
    public bool DiscordShowHabbo { get; init; }

    [Id(30)]
    public bool DiscordShareActivity { get; init; }

    [Id(31)]
    public bool DiscordHideInHiddenRooms { get; init; }

    [Id(32)]
    public bool DiscordAllowJoining { get; init; }

    /// <summary>Whether the player's friends may not follow them from room to room.</summary>
    [Id(33)]
    public bool FollowingDisabled { get; init; }

    /// <summary>How loud the sounds wired plays are.</summary>
    [Id(34)]
    public required int WiredVolume { get; init; }

    [Id(35)]
    public required KeyboardLayoutType KeyboardLayout { get; init; }

    /// <summary>Who may invite the player to a group.</summary>
    [Id(36)]
    public required GuildInvitationModeType GroupInvitationMode { get; init; }
}
