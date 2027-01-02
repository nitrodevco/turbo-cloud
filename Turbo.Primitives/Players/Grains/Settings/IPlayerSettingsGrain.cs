using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Navigator.Enums;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Snapshots.Settings;
using Turbo.Primitives.Rooms;

namespace Turbo.Primitives.Players.Grains.Settings;

/// <summary>
/// Owns a player's account preferences. Setters validate and log rejections themselves; the
/// client never expects a response, so callers have nothing to act on.
/// </summary>
public interface IPlayerSettingsGrain : IGrainWithIntegerKey
{
    public Task<PlayerSettingsSnapshot> GetSettingsAsync(CancellationToken ct);

    /// <summary>Whether the player owns the purchasable chat style the client knows by this id.</summary>
    public Task<bool> OwnsChatStyleAsync(int clientStyleId, CancellationToken ct);

    /// <summary>The client ids of the NFT chat styles the player owns, lowest first.</summary>
    public Task<List<int>> GetOwnedNftChatStyleIdsAsync(CancellationToken ct);

    /// <summary>The client ids of the other chat styles the player owns, whatever their range, lowest first.</summary>
    public Task<List<int>> GetOwnedPurchasableChatStyleIdsAsync(CancellationToken ct);

    /// <summary>
    /// Gives the player a chat style that has to be owned to be used - a purchasable one, or one
    /// in the client's NFT range - and tells their client. False when the hotel has no such
    /// style, it is not one a player owns, or they own it already.
    /// </summary>
    public Task<bool> GrantChatStyleAsync(int clientStyleId, CancellationToken ct);

    /// <summary>
    /// Takes an owned chat style back and tells the player's client; a player speaking with it
    /// goes back to the plain bubble. False when they do not own it.
    /// </summary>
    public Task<bool> RevokeChatStyleAsync(int clientStyleId, CancellationToken ct);

    /// <summary>The words in the player's own word filter, in the order they were added.</summary>
    public Task<List<string>> GetCustomFilterWordsAsync(CancellationToken ct);

    /// <summary>
    /// Adds a word to the player's own word filter; false when it is empty, too long, already
    /// there (whatever its case) or the filter is full.
    /// </summary>
    public Task<bool> AddCustomFilterWordAsync(string word, CancellationToken ct);

    /// <summary>Takes a word out of the player's own word filter; false when it was not there.</summary>
    public Task<bool> RemoveCustomFilterWordAsync(string word, CancellationToken ct);

    /// <summary>Saves the volumes; a null <paramref name="wiredVolume"/> leaves that one as it is.</summary>
    public Task SetSoundSettingsAsync(
        int genericVolume,
        int furniVolume,
        int traxVolume,
        int? wiredVolume,
        CancellationToken ct
    );

    /// <summary>Saves the keyboard the player types on; an unknown layout is refused and logged.</summary>
    public Task SetKeyboardLayoutAsync(KeyboardLayoutType layout, CancellationToken ct);

    /// <summary>
    /// Sets who may invite the player to a group. False, and nothing changed, for a mode there is
    /// not: the client waits for an answer to this one.
    /// </summary>
    public Task<bool> SetGroupInvitationModeAsync(
        GuildInvitationModeType mode,
        CancellationToken ct
    );
    public Task SetChatPreferencesAsync(
        ChatModeType chatMode,
        ChatBubbleWidthType bubbleWidth,
        ChatScrollSpeedType scrollSpeed,
        CancellationToken ct
    );
    public Task SetChatStyleAsync(int chatStyleId, ChatSizeType fontSize, CancellationToken ct);
    public Task SetIgnoreRoomInvitesAsync(bool ignoreRoomInvites, CancellationToken ct);

    /// <summary>
    /// Closes or opens the player to friend requests. The client sends no packet for it (it was
    /// a website preference), so this is the entry point for web and admin tools.
    /// </summary>
    public Task SetFriendRequestsDisabledAsync(bool friendRequestsDisabled, CancellationToken ct);

    /// <summary>
    /// Stops or lets the player's friends follow them from room to room. Another website
    /// preference the client sends no packet for; <see cref="Turbo.Primitives.Players.Messenger.IMessengerService.SetFollowingAllowedAsync"/>
    /// also tells the player's friends.
    /// </summary>
    public Task SetFollowingDisabledAsync(bool followingDisabled, CancellationToken ct);

    /// <summary>
    /// Hides or shows the player's profile to others. Like friend requests, a website preference
    /// the client sends no packet for; the entry point for web and admin tools.
    /// </summary>
    public Task SetProfileHiddenAsync(bool profileHidden, CancellationToken ct);
    public Task SetRoomCameraFollowDisabledAsync(bool cameraFollowDisabled, CancellationToken ct);

    /// <summary>
    /// Who the player is told about coming online; a value that is not an
    /// <c>OnlineIndicatorPreferenceType</c> is refused and logged.
    /// </summary>
    public Task SetOnlineIndicatorPreferenceAsync(int preference, CancellationToken ct);
    public Task SetUIFlagsAsync(UIFlags uiFlags, CancellationToken ct);

    /// <summary>Keeps the Discord settings window's choices. A version of 0 or less is refused.</summary>
    public Task SetDiscordPreferencesAsync(
        int version,
        bool showHabbo,
        bool shareActivity,
        bool hideInHiddenRooms,
        bool allowJoining,
        CancellationToken ct
    );
    public Task SetWiredPreferencesAsync(
        bool menuButton,
        bool inspectButton,
        bool playTestMode,
        int variableSyntaxMode,
        bool whisperDisabled,
        bool showAllNotifications,
        string uiStyle,
        CancellationToken ct
    );

    /// <summary>Sets the home room (a non-positive id clears it) and tells the player.</summary>
    public Task SetHomeRoomAsync(RoomId roomId, CancellationToken ct);
    public Task SetNavigatorWindowPreferencesAsync(
        int x,
        int y,
        int width,
        int height,
        bool leftPaneHidden,
        NavigatorViewModeType resultsMode,
        CancellationToken ct
    );
}
