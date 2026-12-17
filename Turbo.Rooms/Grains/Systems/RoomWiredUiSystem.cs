using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.WiredUi;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// The wired windows users have open (<see cref="FurnitureWiredUiLogic"/>, habbo-js 140
/// <c>UnknownClass_875458</c>). The room knows what each user has open because it opened it: an
/// input counts only for a window it opened, and the "UI is open" conditions ask here. The client
/// reports every press and every close, whether a "UI Input received" box waits for it or not.
/// <para>
/// A dialog closes on any of its buttons and a cutscene on its choice; a keyboard stays until
/// wired closes it, as it has no close button. The client closes a window itself when no box waits
/// for the press and waits for the room when one does, so the room closes it then: a button does
/// the same whichever boxes stand in the room.
/// </para>
/// </summary>
public sealed partial class RoomWiredUiSystem(RoomGrain roomGrain)
    : RoomGrainComponent(roomGrain),
        IRoomEventListener
{
    private sealed class PlayerWindows
    {
        /// <summary>The open windows, in the order they were opened.</summary>
        public List<FurnitureWiredUiLogic> Open { get; } = [];

        /// <summary>When the user's latest inputs came in, for <see cref="Configuration.WiredConfig.UiInputLimit"/>.</summary>
        public Queue<long> Inputs { get; } = new();
    }

    private readonly Dictionary<PlayerId, PlayerWindows> _windowsByPlayer = [];

    /// <summary>The room's wired UI furni.</summary>
    public IEnumerable<FurnitureWiredUiLogic> Furni =>
        FurniModule.Items.Select(x => x.Logic).OfType<FurnitureWiredUiLogic>();

    public bool TryGetFurni(RoomObjectId furniId, out FurnitureWiredUiLogic ui)
    {
        ui = null!;

        if (
            !FurniModule.TryGetFloorItem(furniId, out var item)
            || item.Logic is not FurnitureWiredUiLogic found
        )
            return false;

        ui = found;

        return true;
    }

    /// <summary>
    /// Whether the player has the furni's window open or, with <paramref name="sameGroup"/>, one
    /// of its Window Group.
    /// </summary>
    public bool IsOpen(PlayerId playerId, FurnitureWiredUiLogic ui, bool sameGroup) =>
        Matching(playerId, ui, sameGroup).Any();

    /// <summary>
    /// Opens the furni's window for the player. When one of the same Window Group, or the window
    /// itself, is open already, <paramref name="closeExisting"/> decides: on, the new one takes
    /// its place; off, what is open stays and nothing opens.
    /// </summary>
    public async Task<bool> ShowAsync(
        IRoomPlayer player,
        FurnitureWiredUiLogic ui,
        bool closeExisting,
        CancellationToken ct
    )
    {
        if (!ui.CanShow)
            return false;

        var existing = Matching(player.PlayerId, ui, sameGroup: true).ToList();

        if (existing.Count > 0 && !closeExisting)
            return false;

        // The window itself shown again is the same window with a new content, not a close.
        foreach (var other in existing.Where(x => x != ui))
            await CloseAsync(player.PlayerId, other, ct);

        if (!_windowsByPlayer.TryGetValue(player.PlayerId, out var windows))
            _windowsByPlayer[player.PlayerId] = windows = new PlayerWindows();

        if (!windows.Open.Contains(ui))
        {
            if (windows.Open.Count >= WiredConfig.UiMaxOpenWindows)
                return false;

            windows.Open.Add(ui);
        }

        await GrainFactory.SendComposerToPlayerAsync(
            player.PlayerId,
            new WiredUiShowMessageComposer { Ui = ui.Ui },
            ct
        );

        return true;
    }

    /// <summary>Closes the furni's window for the player or, with <paramref name="sameGroup"/>, every one of its group.</summary>
    public async Task<bool> HideAsync(
        IRoomPlayer player,
        FurnitureWiredUiLogic ui,
        bool sameGroup,
        CancellationToken ct
    )
    {
        var windows = Matching(player.PlayerId, ui, sameGroup).ToList();

        foreach (var window in windows)
            await CloseAsync(player.PlayerId, window, ct);

        return windows.Count > 0;
    }

    /// <summary>The furni left the room: its window closes on every screen, and no "UI Closed" fires for it.</summary>
    public async Task CloseForEveryoneAsync(RoomObjectId furniId, CancellationToken ct)
    {
        var viewers = new List<PlayerId>();

        foreach (var (playerId, windows) in _windowsByPlayer)
        {
            if (windows.Open.RemoveAll(x => x.Context.ObjectId == furniId) > 0)
                viewers.Add(playerId);
        }

        if (viewers.Count > 0)
            await GrainFactory.SendComposerToPlayersAsync(
                viewers,
                new WiredUiHideMessageComposer { FurniId = furniId },
                ct
            );
    }

    /// <summary>
    /// A press the client reports. It counts when the window is open for the player and has such
    /// an input; a close is always taken, so that what the room thinks is open stays true.
    /// </summary>
    public async Task OnInputAsync(
        ActionContext ctx,
        RoomObjectId furniId,
        int requestId,
        string input,
        string value,
        CancellationToken ct
    )
    {
        if (!AvatarModule.TryGetPlayer(ctx.PlayerId, out _))
            return;

        var result = WiredUiInputResultType.Refused;
        FurnitureWiredUiLogic? ui = null;

        if (_windowsByPlayer.TryGetValue(ctx.PlayerId, out var windows))
            ui = windows.Open.FirstOrDefault(x => x.Context.ObjectId == furniId);

        if (ui is not null && WiredUiInputs.Of(ui.Ui).Contains(input, StringComparer.Ordinal))
            result =
                input == WiredUiInputs.CLOSE || TryCountInput(windows!)
                    ? WiredUiInputResultType.Accepted
                    : WiredUiInputResultType.Ignored;

        await GrainFactory.SendComposerToPlayerAsync(
            ctx.PlayerId,
            new WiredUiInputResultMessageComposer
            {
                FurniId = furniId,
                RequestId = requestId,
                // Only a name this window has is sent back as it came.
                Input = result == WiredUiInputResultType.Refused ? string.Empty : input,
                Result = result,
                Value = result == WiredUiInputResultType.Accepted ? Cut(value) : string.Empty,
            },
            ct
        );

        if (ui is null || result != WiredUiInputResultType.Accepted)
            return;

        await _roomGrain.PublishRoomEventAsync(
            new PlayerWiredUiInputEvent
            {
                RoomId = State.RoomId,
                CausedBy = ctx,
                PlayerId = ctx.PlayerId,
                FurniId = furniId,
                InputPath = WiredUiInputs.PathOf(ui.Ui, input),
            },
            ct
        );

        if (ui.UiType != WiredUiType.Keyboard)
            await CloseAsync(ctx.PlayerId, ui, ct);
    }

    public Task OnRoomEventAsync(RoomEvent evt, CancellationToken ct)
    {
        if (evt is PlayerLeftEvent left)
            _windowsByPlayer.Remove(left.PlayerId);

        return Task.CompletedTask;
    }

    private static string Cut(string value) =>
        value.Length > Primitives.Furniture.ExtraData.WiredUiData.OPTION_TEXT_MAX_LENGTH
            ? string.Empty
            : value;

    private async Task CloseAsync(PlayerId playerId, FurnitureWiredUiLogic ui, CancellationToken ct)
    {
        if (!_windowsByPlayer.TryGetValue(playerId, out var windows) || !windows.Open.Remove(ui))
            return;

        await GrainFactory.SendComposerToPlayerAsync(
            playerId,
            new WiredUiHideMessageComposer { FurniId = ui.Context.ObjectId },
            ct
        );

        await _roomGrain.PublishRoomEventAsync(
            new PlayerWiredUiClosedEvent
            {
                RoomId = State.RoomId,
                CausedBy = ActionContext.CreateForPlayer(playerId, State.RoomId),
                PlayerId = playerId,
                FurniId = ui.Context.ObjectId,
            },
            ct
        );
    }

    private IEnumerable<FurnitureWiredUiLogic> Matching(
        PlayerId playerId,
        FurnitureWiredUiLogic ui,
        bool sameGroup
    )
    {
        if (!_windowsByPlayer.TryGetValue(playerId, out var windows))
            return [];

        var group = ui.Ui.WindowGroup;

        return windows.Open.Where(x =>
            x == ui || (sameGroup && group.Length > 0 && x.Ui.WindowGroup == group)
        );
    }

    /// <summary>A held key repeats every 100 ms on the client, so the limit leaves room for that and little more.</summary>
    private bool TryCountInput(PlayerWindows windows)
    {
        var now = NowMs();

        while (windows.Inputs.TryPeek(out var first) && now - first >= WiredConfig.UiInputWindowMs)
            windows.Inputs.Dequeue();

        if (windows.Inputs.Count >= WiredConfig.UiInputLimit)
            return false;

        windows.Inputs.Enqueue(now);

        return true;
    }
}
