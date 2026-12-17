using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Database.Context;
using Turbo.Database.Entities.Players;
using Turbo.Players.Configuration;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Messages.Outgoing.Navigator;
using Turbo.Primitives.Messages.Outgoing.Nft;
using Turbo.Primitives.Messages.Outgoing.Room.Chat;
using Turbo.Primitives.Navigator.Enums;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Grains.Settings;
using Turbo.Primitives.Players.Snapshots.Settings;
using Turbo.Primitives.Rooms;

namespace Turbo.Players.Grains.Settings;

/// <summary>
/// Owns a player's account preferences (sound, chat, UI flags, room invite/camera toggles, wired
/// editor preferences) and the chat styles they own. Mutations are applied in memory immediately and flushed to the database
/// on a timer and on deactivation, so bursts of preference changes do not each block the grain
/// turn on a DB write.
/// </summary>
internal sealed class PlayerSettingsGrain : Grain, IPlayerSettingsGrain
{
    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory;
    private readonly PlayerConfig _playerConfig;
    private readonly IGrainFactory _grainFactory;
    private readonly ILogger<IPlayerSettingsGrain> _logger;

    private readonly PlayerSettingsLiveState _state;

    private IDisposable? _flushTimer;

    public PlayerSettingsGrain(
        IDbContextFactory<TurboDbContext> dbCtxFactory,
        IOptions<PlayerConfig> playerConfig,
        IGrainFactory grainFactory,
        ILogger<IPlayerSettingsGrain> logger
    )
    {
        _dbCtxFactory = dbCtxFactory;
        _playerConfig = playerConfig.Value;
        _grainFactory = grainFactory;
        _logger = logger;

        _state = new()
        {
            PlayerId = this.GetPlayerId(),
            Settings = FromEntity(new PlayerSettingsEntity { PlayerEntityId = 0 }),
        };
    }

    public override async Task OnActivateAsync(CancellationToken ct)
    {
        try
        {
            await HydrateAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to hydrate settings for player {PlayerId}",
                _state.PlayerId
            );

            throw;
        }

        _flushTimer = this.RegisterGrainTimer<object?>(
            static async (self, ct) => await ((PlayerSettingsGrain)self!).FlushAsync(ct),
            this,
            TimeSpan.FromMilliseconds(_playerConfig.SettingsFlushMs),
            TimeSpan.FromMilliseconds(_playerConfig.SettingsFlushMs)
        );
    }

    public override async Task OnDeactivateAsync(DeactivationReason reason, CancellationToken ct)
    {
        _flushTimer?.Dispose();
        _flushTimer = null;

        await FlushAsync(ct);
    }

    public Task<PlayerSettingsSnapshot> GetSettingsAsync(CancellationToken ct) =>
        Task.FromResult(_state.Settings);

    public Task<bool> OwnsChatStyleAsync(int clientStyleId, CancellationToken ct) =>
        Task.FromResult(_state.OwnedChatStyleIds.Contains(clientStyleId));

    public Task<List<int>> GetOwnedNftChatStyleIdsAsync(CancellationToken ct) =>
        Task.FromResult(_state.OwnedChatStyleIds.Where(ChatStyles.IsNftStyle).Order().ToList());

    public Task<List<int>> GetOwnedPurchasableChatStyleIdsAsync(CancellationToken ct) =>
        Task.FromResult(
            _state.OwnedChatStyleIds.Where(ChatStyles.IsPurchasableStyle).Order().ToList()
        );

    public async Task<bool> GrantChatStyleAsync(int clientStyleId, CancellationToken ct)
    {
        if (_state.OwnedChatStyleIds.Contains(clientStyleId))
            return false;

        await using (var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct))
        {
            var style = await dbCtx
                .PlayerChatStyles.AsNoTracking()
                .Where(x => x.ClientStyleId == clientStyleId)
                .Select(x => new { x.Id, x.Purchasable })
                .FirstOrDefaultAsync(ct);

            // Any other style is everyone's, or gated by club or rank: owning it means nothing.
            if (style is null || !(style.Purchasable || ChatStyles.IsNftStyle(clientStyleId)))
                return false;

            // Written through, not on the flush timer: a style is given once, by a purchase or
            // by staff, and must not be lost with the grain.
            dbCtx.PlayerOwnedChatStyles.Add(
                new PlayerChatStyleOwnedEntity
                {
                    PlayerEntityId = _state.PlayerId.Value,
                    ChatStyleId = style.Id,
                    PlayerEntity = null!,
                    ChatStyle = null!,
                }
            );

            await dbCtx.SaveChangesAsync(ct);
        }

        _state.OwnedChatStyleIds = _state.OwnedChatStyleIds.Append(clientStyleId).ToFrozenSet();

        await SendOwnedChatStyleChangeAsync(clientStyleId, added: true, ct);

        return true;
    }

    public async Task<bool> RevokeChatStyleAsync(int clientStyleId, CancellationToken ct)
    {
        if (!_state.OwnedChatStyleIds.Contains(clientStyleId))
            return false;

        await using (var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct))
        {
            await dbCtx
                .PlayerOwnedChatStyles.Where(x =>
                    x.PlayerEntityId == _state.PlayerId.Value
                    && x.ChatStyle.ClientStyleId == clientStyleId
                )
                .ExecuteDeleteAsync(ct);
        }

        _state.OwnedChatStyleIds = _state
            .OwnedChatStyleIds.Where(x => x != clientStyleId)
            .ToFrozenSet();

        if (_state.Settings.ChatStyleId == clientStyleId)
            Apply(_state.Settings with { ChatStyleId = ChatStyles.DEFAULT_STYLE_ID });

        await SendOwnedChatStyleChangeAsync(clientStyleId, added: false, ct);

        return true;
    }

    /// <summary>
    /// The client keeps the two kinds of owned style apart: a purchasable one is added or taken
    /// by <c>UserPurchasableChatStyleChanged</c>; the NFT ones have no such message, so their
    /// whole list is sent again.
    /// </summary>
    private Task SendOwnedChatStyleChangeAsync(int clientStyleId, bool added, CancellationToken ct)
    {
        if (ChatStyles.IsPurchasableStyle(clientStyleId))
            return _grainFactory.SendComposerToPlayerAsync(
                _state.PlayerId,
                new UserPurchasableChatStyleChangedMessageComposer
                {
                    Added = added,
                    ChatStyleId = clientStyleId,
                },
                ct
            );

        if (ChatStyles.IsNftStyle(clientStyleId))
            return _grainFactory.SendComposerToPlayerAsync(
                _state.PlayerId,
                new UserNftChatStylesMessageComposer
                {
                    ChatStyleIds =
                    [
                        .. _state.OwnedChatStyleIds.Where(ChatStyles.IsNftStyle).Order(),
                    ],
                },
                ct
            );

        return Task.CompletedTask;
    }

    public async Task<List<string>> GetCustomFilterWordsAsync(CancellationToken ct) =>
        [.. await LoadCustomFilterWordsAsync(ct)];

    public async Task<bool> AddCustomFilterWordAsync(string word, CancellationToken ct)
    {
        var words = await LoadCustomFilterWordsAsync(ct);

        word = word.Trim();

        if (
            word.Length == 0
            || word.Length
                > Math.Min(
                    _playerConfig.CustomFilterWordMaxLength,
                    PlayerCustomFilterWordEntity.WORD_MAX_LENGTH
                )
            || words.Count >= _playerConfig.CustomFilterMaxWords
            || words.Contains(word, StringComparer.OrdinalIgnoreCase)
        )
            return false;

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        dbCtx.PlayerCustomFilterWords.Add(
            new PlayerCustomFilterWordEntity
            {
                PlayerEntityId = _state.PlayerId.Value,
                Word = word,
                PlayerEntity = null!,
            }
        );
        await dbCtx.SaveChangesAsync(ct);

        words.Add(word);

        await TellRoomAboutCustomFilterAsync(words, ct);

        return true;
    }

    public async Task<bool> RemoveCustomFilterWordAsync(string word, CancellationToken ct)
    {
        var words = await LoadCustomFilterWordsAsync(ct);
        var index = words.FindIndex(x =>
            string.Equals(x, word, StringComparison.OrdinalIgnoreCase)
        );

        if (index < 0)
            return false;

        var stored = words[index];

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        dbCtx.PlayerCustomFilterWords.RemoveRange(
            await dbCtx
                .PlayerCustomFilterWords.Where(x =>
                    x.PlayerEntityId == _state.PlayerId.Value && x.Word == stored
                )
                .ToListAsync(ct)
        );
        await dbCtx.SaveChangesAsync(ct);

        words.RemoveAt(index);

        await TellRoomAboutCustomFilterAsync(words, ct);

        return true;
    }

    // The room the player stands in masks what it sends them, so a change applies to the next
    // line said there, not only from the next room on.
    private Task TellRoomAboutCustomFilterAsync(List<string> words, CancellationToken ct) =>
        _grainFactory
            .GetPlayerPresenceGrain(_state.PlayerId)
            .OnCustomFilterWordsChangedAsync([.. words], ct);

    private async Task<List<string>> LoadCustomFilterWordsAsync(CancellationToken ct)
    {
        if (_state.CustomFilterWords is { } loaded)
            return loaded;

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        _state.CustomFilterWords = await dbCtx
            .PlayerCustomFilterWords.AsNoTracking()
            .Where(x => x.PlayerEntityId == _state.PlayerId.Value)
            .OrderBy(x => x.Id)
            .Select(x => x.Word)
            .ToListAsync(ct);

        return _state.CustomFilterWords;
    }

    public Task SetSoundSettingsAsync(
        int genericVolume,
        int furniVolume,
        int traxVolume,
        int? wiredVolume,
        CancellationToken ct
    )
    {
        if (
            !IsValidVolume(genericVolume)
            || !IsValidVolume(furniVolume)
            || !IsValidVolume(traxVolume)
            || wiredVolume is { } wired && !IsValidVolume(wired)
        )
        {
            _logger.LogWarning(
                "Rejected sound settings for player {PlayerId}: volumes {Generic}/{Furni}/{Trax}/{Wired} outside {Min}..{Max}",
                _state.PlayerId,
                genericVolume,
                furniVolume,
                traxVolume,
                wiredVolume,
                PlayerSettingsEntity.VOLUME_MIN,
                PlayerSettingsEntity.VOLUME_MAX
            );

            return Task.CompletedTask;
        }

        Apply(
            _state.Settings with
            {
                GenericVolume = genericVolume,
                FurniVolume = furniVolume,
                TraxVolume = traxVolume,
                WiredVolume = wiredVolume ?? _state.Settings.WiredVolume,
            }
        );

        return Task.CompletedTask;
    }

    public Task SetKeyboardLayoutAsync(KeyboardLayoutType layout, CancellationToken ct)
    {
        if (!Enum.IsDefined(layout))
        {
            _logger.LogWarning(
                "Rejected keyboard layout {Layout} for player {PlayerId}",
                layout,
                _state.PlayerId
            );

            return Task.CompletedTask;
        }

        Apply(_state.Settings with { KeyboardLayout = layout });

        return Task.CompletedTask;
    }

    public Task<bool> SetGroupInvitationModeAsync(
        GuildInvitationModeType mode,
        CancellationToken ct
    )
    {
        if (!Enum.IsDefined(mode))
        {
            _logger.LogWarning(
                "Rejected group invitation mode {Mode} for player {PlayerId}",
                mode,
                _state.PlayerId
            );

            return Task.FromResult(false);
        }

        Apply(_state.Settings with { GroupInvitationMode = mode });

        return Task.FromResult(true);
    }

    public Task SetChatPreferencesAsync(
        ChatModeType chatMode,
        ChatBubbleWidthType bubbleWidth,
        ChatScrollSpeedType scrollSpeed,
        CancellationToken ct
    )
    {
        if (
            !Enum.IsDefined(chatMode)
            || !Enum.IsDefined(bubbleWidth)
            || !Enum.IsDefined(scrollSpeed)
        )
        {
            _logger.LogWarning(
                "Rejected chat preferences for player {PlayerId}: mode {ChatMode}, bubble width {BubbleWidth}, scroll speed {ScrollSpeed}",
                _state.PlayerId,
                chatMode,
                bubbleWidth,
                scrollSpeed
            );

            return Task.CompletedTask;
        }

        Apply(
            _state.Settings with
            {
                ChatMode = chatMode,
                ChatBubbleWidth = bubbleWidth,
                ChatScrollSpeed = scrollSpeed,
            }
        );

        return Task.CompletedTask;
    }

    public Task SetChatStyleAsync(int chatStyleId, ChatSizeType fontSize, CancellationToken ct)
    {
        if (chatStyleId < 0 || !Enum.IsDefined(fontSize))
        {
            _logger.LogWarning(
                "Rejected chat style for player {PlayerId}: style {ChatStyleId}, font size {FontSize}",
                _state.PlayerId,
                chatStyleId,
                fontSize
            );

            return Task.CompletedTask;
        }

        Apply(_state.Settings with { ChatStyleId = chatStyleId, ChatFontSize = fontSize });

        return Task.CompletedTask;
    }

    public Task SetIgnoreRoomInvitesAsync(bool ignoreRoomInvites, CancellationToken ct)
    {
        Apply(_state.Settings with { RoomInvitesIgnored = ignoreRoomInvites });

        return Task.CompletedTask;
    }

    public Task SetFriendRequestsDisabledAsync(bool friendRequestsDisabled, CancellationToken ct)
    {
        Apply(_state.Settings with { FriendRequestsDisabled = friendRequestsDisabled });

        return Task.CompletedTask;
    }

    public Task SetFollowingDisabledAsync(bool followingDisabled, CancellationToken ct)
    {
        Apply(_state.Settings with { FollowingDisabled = followingDisabled });

        return Task.CompletedTask;
    }

    public Task SetProfileHiddenAsync(bool profileHidden, CancellationToken ct)
    {
        Apply(_state.Settings with { ProfileHidden = profileHidden });

        return Task.CompletedTask;
    }

    public Task SetRoomCameraFollowDisabledAsync(bool cameraFollowDisabled, CancellationToken ct)
    {
        Apply(_state.Settings with { RoomCameraFollowDisabled = cameraFollowDisabled });

        return Task.CompletedTask;
    }

    public Task SetOnlineIndicatorPreferenceAsync(int preference, CancellationToken ct)
    {
        if (!Enum.IsDefined((OnlineIndicatorPreferenceType)preference))
        {
            _logger.LogWarning(
                "Rejected online indicator preference {Preference} for player {PlayerId}",
                preference,
                _state.PlayerId
            );

            return Task.CompletedTask;
        }

        Apply(_state.Settings with { OnlineIndicatorPreference = preference });

        return Task.CompletedTask;
    }

    public Task SetDiscordPreferencesAsync(
        int version,
        bool showHabbo,
        bool shareActivity,
        bool hideInHiddenRooms,
        bool allowJoining,
        CancellationToken ct
    )
    {
        // Version 0 is what "never saved" reads as, and the client never sends less than 1.
        if (version <= 0)
        {
            _logger.LogWarning(
                "Rejected Discord preferences version {Version} for player {PlayerId}",
                version,
                _state.PlayerId
            );

            return Task.CompletedTask;
        }

        Apply(
            _state.Settings with
            {
                DiscordPreferencesVersion = version,
                DiscordShowHabbo = showHabbo,
                DiscordShareActivity = shareActivity,
                DiscordHideInHiddenRooms = hideInHiddenRooms,
                DiscordAllowJoining = allowJoining,
            }
        );

        return Task.CompletedTask;
    }

    public Task SetUIFlagsAsync(UIFlags uiFlags, CancellationToken ct)
    {
        Apply(_state.Settings with { UIFlags = uiFlags });

        return Task.CompletedTask;
    }

    public Task SetWiredPreferencesAsync(
        bool menuButton,
        bool inspectButton,
        bool playTestMode,
        int variableSyntaxMode,
        bool whisperDisabled,
        bool showAllNotifications,
        string uiStyle,
        CancellationToken ct
    )
    {
        if (
            variableSyntaxMode < 0
            || uiStyle is null
            || uiStyle.Length > PlayerSettingsEntity.WIRED_UI_STYLE_MAX_LENGTH
        )
        {
            _logger.LogWarning(
                "Rejected wired preferences for player {PlayerId}: variable syntax mode {VariableSyntaxMode}, ui style length {UIStyleLength} (max {MaxLength})",
                _state.PlayerId,
                variableSyntaxMode,
                uiStyle?.Length ?? -1,
                PlayerSettingsEntity.WIRED_UI_STYLE_MAX_LENGTH
            );

            return Task.CompletedTask;
        }

        Apply(
            _state.Settings with
            {
                WiredMenuButton = menuButton,
                WiredInspectButton = inspectButton,
                WiredPlayTestMode = playTestMode,
                WiredVariableSyntaxMode = variableSyntaxMode,
                WiredWhisperDisabled = whisperDisabled,
                WiredShowAllNotifications = showAllNotifications,
                WiredUIStyle = uiStyle,
            }
        );

        return Task.CompletedTask;
    }

    public async Task SetHomeRoomAsync(RoomId roomId, CancellationToken ct)
    {
        var homeRoomId = roomId.Value > 0 ? roomId : RoomId.Invalid;

        Apply(_state.Settings with { HomeRoomId = homeRoomId });

        await _grainFactory.SendComposerToPlayerAsync(
            _state.PlayerId,
            new NavigatorSettingsMessageComposer
            {
                HomeRoomId = homeRoomId,
                RoomIdToEnter = RoomId.Invalid,
            },
            ct
        );
    }

    public Task SetNavigatorWindowPreferencesAsync(
        int x,
        int y,
        int width,
        int height,
        bool leftPaneHidden,
        NavigatorViewModeType resultsMode,
        CancellationToken ct
    )
    {
        if (width <= 0 || height <= 0 || !Enum.IsDefined(resultsMode))
        {
            _logger.LogWarning(
                "Rejected navigator window preferences for player {PlayerId}: size {Width}x{Height}, results mode {ResultsMode}",
                _state.PlayerId,
                width,
                height,
                resultsMode
            );

            return Task.CompletedTask;
        }

        Apply(
            _state.Settings with
            {
                NavigatorWindowX = x,
                NavigatorWindowY = y,
                NavigatorWindowWidth = width,
                NavigatorWindowHeight = height,
                NavigatorLeftPaneHidden = leftPaneHidden,
                NavigatorResultsMode = resultsMode,
            }
        );

        return Task.CompletedTask;
    }

    private static bool IsValidVolume(int volume) =>
        volume is >= PlayerSettingsEntity.VOLUME_MIN and <= PlayerSettingsEntity.VOLUME_MAX;

    private void Apply(PlayerSettingsSnapshot next)
    {
        if (next == _state.Settings)
            return;

        _state.Settings = next;
        _state.IsDirty = true;
    }

    private async Task HydrateAsync(CancellationToken ct)
    {
        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var entity = await dbCtx
            .PlayerSettings.AsNoTracking()
            .FirstOrDefaultAsync(x => x.PlayerEntityId == _state.PlayerId.Value, ct);

        // A missing row means the player has never changed anything; the entity's property
        // initializers are the single source of the defaults.
        _state.Settings = FromEntity(
            entity ?? new PlayerSettingsEntity { PlayerEntityId = _state.PlayerId.Value }
        );
        _state.IsDirty = false;

        var ownedChatStyleIds = await dbCtx
            .PlayerOwnedChatStyles.AsNoTracking()
            .Where(x => x.PlayerEntityId == _state.PlayerId.Value)
            .Select(x => x.ChatStyle.ClientStyleId)
            .ToListAsync(ct);

        _state.OwnedChatStyleIds = ownedChatStyleIds.ToFrozenSet();
    }

    private async Task FlushAsync(CancellationToken ct)
    {
        if (!_state.IsDirty)
            return;

        var settings = _state.Settings;

        try
        {
            await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

            var entity = await dbCtx.PlayerSettings.FirstOrDefaultAsync(
                x => x.PlayerEntityId == _state.PlayerId.Value,
                ct
            );

            if (entity is null)
            {
                entity = new PlayerSettingsEntity { PlayerEntityId = _state.PlayerId.Value };

                dbCtx.PlayerSettings.Add(entity);
            }

            ApplyTo(entity, settings);

            await dbCtx.SaveChangesAsync(ct);

            // Only clear the dirty flag if nothing changed while the write was in flight.
            if (ReferenceEquals(settings, _state.Settings))
                _state.IsDirty = false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to flush settings for player {PlayerId}", _state.PlayerId);
        }
    }

    private static PlayerSettingsSnapshot FromEntity(PlayerSettingsEntity entity) =>
        new()
        {
            GenericVolume = entity.GenericVolume,
            FurniVolume = entity.FurniVolume,
            TraxVolume = entity.TraxVolume,
            RoomInvitesIgnored = entity.RoomInvitesIgnored,
            FriendRequestsDisabled = entity.FriendRequestsDisabled,
            FollowingDisabled = entity.FollowingDisabled,
            WiredVolume = entity.WiredVolume,
            KeyboardLayout = entity.KeyboardLayout,
            GroupInvitationMode = entity.GroupInvitationMode,
            ProfileHidden = entity.ProfileHidden,
            RoomCameraFollowDisabled = entity.RoomCameraFollowDisabled,
            UIFlags = entity.UIFlags,
            ChatStyleId = entity.ChatStyleId,
            ChatFontSize = entity.ChatFontSize,
            ChatMode = entity.ChatMode,
            ChatBubbleWidth = entity.ChatBubbleWidth,
            ChatScrollSpeed = entity.ChatScrollSpeed,
            OnlineIndicatorPreference = entity.OnlineIndicatorPreference,
            WiredMenuButton = entity.WiredMenuButton,
            WiredInspectButton = entity.WiredInspectButton,
            WiredPlayTestMode = entity.WiredPlayTestMode,
            WiredVariableSyntaxMode = entity.WiredVariableSyntaxMode,
            WiredWhisperDisabled = entity.WiredWhisperDisabled,
            WiredShowAllNotifications = entity.WiredShowAllNotifications,
            WiredUIStyle = entity.WiredUIStyle,
            HomeRoomId = entity.HomeRoomId is > 0 ? entity.HomeRoomId.Value : RoomId.Invalid,
            NavigatorWindowX = entity.NavigatorWindowX,
            NavigatorWindowY = entity.NavigatorWindowY,
            NavigatorWindowWidth = entity.NavigatorWindowWidth,
            NavigatorWindowHeight = entity.NavigatorWindowHeight,
            NavigatorLeftPaneHidden = entity.NavigatorLeftPaneHidden,
            NavigatorResultsMode = entity.NavigatorResultsMode,
            DiscordPreferencesVersion = entity.DiscordPreferencesVersion,
            DiscordShowHabbo = entity.DiscordShowHabbo,
            DiscordShareActivity = entity.DiscordShareActivity,
            DiscordHideInHiddenRooms = entity.DiscordHideInHiddenRooms,
            DiscordAllowJoining = entity.DiscordAllowJoining,
        };

    private static void ApplyTo(PlayerSettingsEntity entity, PlayerSettingsSnapshot settings)
    {
        entity.GenericVolume = settings.GenericVolume;
        entity.FurniVolume = settings.FurniVolume;
        entity.TraxVolume = settings.TraxVolume;
        entity.RoomInvitesIgnored = settings.RoomInvitesIgnored;
        entity.FriendRequestsDisabled = settings.FriendRequestsDisabled;
        entity.FollowingDisabled = settings.FollowingDisabled;
        entity.WiredVolume = settings.WiredVolume;
        entity.KeyboardLayout = settings.KeyboardLayout;
        entity.GroupInvitationMode = settings.GroupInvitationMode;
        entity.ProfileHidden = settings.ProfileHidden;
        entity.RoomCameraFollowDisabled = settings.RoomCameraFollowDisabled;
        entity.UIFlags = settings.UIFlags;
        entity.ChatStyleId = settings.ChatStyleId;
        entity.ChatFontSize = settings.ChatFontSize;
        entity.ChatMode = settings.ChatMode;
        entity.ChatBubbleWidth = settings.ChatBubbleWidth;
        entity.ChatScrollSpeed = settings.ChatScrollSpeed;
        entity.OnlineIndicatorPreference = settings.OnlineIndicatorPreference;
        entity.WiredMenuButton = settings.WiredMenuButton;
        entity.WiredInspectButton = settings.WiredInspectButton;
        entity.WiredPlayTestMode = settings.WiredPlayTestMode;
        entity.WiredVariableSyntaxMode = settings.WiredVariableSyntaxMode;
        entity.WiredWhisperDisabled = settings.WiredWhisperDisabled;
        entity.WiredShowAllNotifications = settings.WiredShowAllNotifications;
        entity.WiredUIStyle = settings.WiredUIStyle;
        entity.HomeRoomId = settings.HomeRoomId.Value > 0 ? settings.HomeRoomId.Value : null;
        entity.NavigatorWindowX = settings.NavigatorWindowX;
        entity.NavigatorWindowY = settings.NavigatorWindowY;
        entity.NavigatorWindowWidth = settings.NavigatorWindowWidth;
        entity.NavigatorWindowHeight = settings.NavigatorWindowHeight;
        entity.NavigatorLeftPaneHidden = settings.NavigatorLeftPaneHidden;
        entity.NavigatorResultsMode = settings.NavigatorResultsMode;
        entity.DiscordPreferencesVersion = settings.DiscordPreferencesVersion;
        entity.DiscordShowHabbo = settings.DiscordShowHabbo;
        entity.DiscordShareActivity = settings.DiscordShareActivity;
        entity.DiscordHideInHiddenRooms = settings.DiscordHideInHiddenRooms;
        entity.DiscordAllowJoining = settings.DiscordAllowJoining;
    }
}
