using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Object;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// The "user clicks user" trigger and the client's half of it (Flash <c>WiredEnvironment</c>).
/// While a room has the trigger, the client is told so (<c>WiredEnvironment</c>); it then reports
/// a click on an avatar with <c>WiredClickUser</c>, does not turn its avatar itself
/// (<c>RoomObjectEventHandler.setSelectedAvatar</c> skips its <c>LookTo</c>) and holds the avatar
/// menu until the room answers (<c>AvatarInfoWidget.maybeSetupMenuView</c>). So the room turns
/// the clicker unless a trigger says "do not rotate", and answers whether the menu may open
/// unless one says "do not open avatar menu". That the trigger fires on this report rather than
/// on the plain avatar click is inferred: the client sends the report only for this trigger.
/// </summary>
public sealed partial class RoomWiredSystem
{
    // What the room last told its players, so a rebuild that changes nothing sends nothing.
    private bool _hasClickUserWired;
    private ImmutableArray<string> _enabledAchievements = [];
    private ImmutableArray<string> _uiInputPaths = [];
    private bool _showsUiSafetyWarning;

    /// <summary>
    /// The achievements the room's Achievement Enabler add-ons enable, in stack order, as the
    /// room last sent them in <c>WiredEnvironment</c>.
    /// </summary>
    public ImmutableArray<string> EnabledAchievements => _enabledAchievements;

    public async Task OnAvatarClickedAsync(
        ActionContext ctx,
        RoomObjectId targetObjectId,
        CancellationToken ct
    )
    {
        if (
            !AvatarModule.TryGetPlayer(ctx.PlayerId, out var clicker)
            || !AvatarModule.TryGetAvatar(targetObjectId, out var target)
            || !CinematicSystem.Allows(ctx, WiredCameraFreedoms.ClickUsers)
        )
            return;

        var triggers = _stacksById
            .Values.SelectMany(x => x.Triggers)
            .OfType<WiredTriggerClickUser>()
            .ToList();

        if (!triggers.Any(x => x.KeepsClickerFacing))
            await AvatarModule.LookToAsync(ctx, target.X, target.Y, ct);

        await _roomGrain.PublishRoomEventAsync(
            new PlayerClickedAvatarEvent
            {
                RoomId = _roomGrain.RoomId,
                CausedBy = ctx,
                PlayerId = ctx.PlayerId,
                TargetObjectId = targetObjectId,
            },
            ct
        );

        await GrainFactory.SendComposerToPlayerAsync(
            ctx.PlayerId,
            new WiredClickUserResponseMessageComposer
            {
                ObjectId = targetObjectId,
                OpenMenu = !triggers.Any(x => x.BlocksAvatarMenu),
                Options = await BuildMenuAsync(clicker, targetObjectId, isUser: true, ct),
            },
            ct
        );
    }

    /// <summary>After the stacks were rebuilt: tells the room when the trigger, the enabled achievements or the wired windows' half changed.</summary>
    private Task RefreshClickUserEnvironmentAsync(CancellationToken ct)
    {
        // The client waits for the room's answer to a click, and so for the room's own buttons in
        // the menu, only where it was told that clicks on users are wired.
        var hasClickUserWired =
            HasUserMenuItems
            || _stacksById.Values.Any(x => x.Triggers.Any(t => t is WiredTriggerClickUser));
        ImmutableArray<string> enabledAchievements =
        [
            .. _stacksById
                .OrderBy(x => x.Key)
                .SelectMany(x => x.Value.Addons.OfType<WiredAddonAchievementEnabler>())
                .SelectMany(x => x.EnabledAchievements)
                .Distinct(StringComparer.Ordinal),
        ];
        ImmutableArray<string> uiInputPaths =
        [
            .. _stacksById
                .OrderBy(x => x.Key)
                .SelectMany(x => x.Value.Triggers.OfType<WiredTriggerUiInput>())
                .SelectMany(x => x.InputPaths)
                .Distinct(StringComparer.Ordinal),
        ];

        // A keyboard shows no text of the room's builder but its title, so it needs no warning;
        // the client makes the same difference when a window opens.
        var showsUiSafetyWarning = WiredUiSystem.Furni.Any(x => x.UiType != WiredUiType.Keyboard);

        if (
            hasClickUserWired == _hasClickUserWired
            && enabledAchievements.SequenceEqual(_enabledAchievements)
            && uiInputPaths.SequenceEqual(_uiInputPaths)
            && showsUiSafetyWarning == _showsUiSafetyWarning
        )
            return Task.CompletedTask;

        _hasClickUserWired = hasClickUserWired;
        _enabledAchievements = enabledAchievements;
        _uiInputPaths = uiInputPaths;
        _showsUiSafetyWarning = showsUiSafetyWarning;

        return _roomGrain.SendComposerToRoomAsync(BuildEnvironment(), ct);
    }

    /// <summary>
    /// What the players here were told. One who walks in learns it too (<see cref="GetEntryState"/>),
    /// even when it is nothing, as Habbo does: the client keeps the enabled achievements of the
    /// room before (the Progress Achievement editor lists them) until it is told otherwise.
    /// </summary>
    private WiredEnvironmentMessageComposer BuildEnvironment() =>
        new()
        {
            HasClickUserWired = _hasClickUserWired,
            EnabledAchievements = _enabledAchievements,
            UiInputPaths = _uiInputPaths,
            ShowUiSafetyWarning = _showsUiSafetyWarning,
        };
}
