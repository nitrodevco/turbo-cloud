using System;
using System.Collections.Generic;
using System.Collections.Immutable;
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
/// <c>UnknownClass_875458</c>, AS3 <c>wired_ui.WiredUIController</c>). The room knows what each
/// user has open because it opened it: an input counts only for a window it opened, and the "UI is
/// open" conditions ask here. The client reports every press and every close, whether a "UI Input
/// received" box waits for it or not.
/// <para>
/// A window is what its furni held when it opened, its texts filled in by the placeholders of the
/// stack that opened it. Saving the furni or picking it up changes nothing about it: it stays, and
/// takes the inputs it was opened with.
/// </para>
/// <para>
/// A dialog closes on any of its buttons and a cutscene on its choice; a keyboard stays until
/// wired closes it, as it has no close button. The stacks the press fires run first, with the
/// window still open (<see cref="SettleAsync"/>). All of it as recorded on Habbo (official client
/// capture 2026-12-17, WIN63-202612171457), but for the cutscene, which was not for sale.
/// </para>
/// </summary>
public sealed partial class RoomWiredUiSystem(RoomGrain roomGrain)
    : RoomGrainComponent(roomGrain),
        IRoomEventListener
{
    private sealed class OpenWindow(WiredUiSnapshot ui)
    {
        /// <summary>What the furni held when the window opened.</summary>
        public WiredUiSnapshot Ui { get; } = ui;

        /// <summary>Whether a press that closes it waits for its stacks; it takes no other.</summary>
        public bool IsAnswered { get; set; }
    }

    private sealed class PlayerWindows(WiredPressBucket presses)
    {
        /// <summary>The open windows, in the order they were opened.</summary>
        public List<OpenWindow> Open { get; } = [];

        public WiredPressBucket Presses { get; } = presses;
    }

    /// <summary>A press taken and not yet answered.</summary>
    private sealed record Press(OpenWindow Window, int RequestId, string Input);

    private readonly Dictionary<PlayerId, PlayerWindows> _windowsByPlayer = [];

    private readonly Dictionary<PlayerWiredUiInputEvent, Press> _presses = new(
        ReferenceEqualityComparer.Instance
    );

    /// <summary>The room's wired UI furni.</summary>
    public ImmutableArray<FurnitureWiredUiLogic> Furni =>
        FurniModule.LogicsOf<FurnitureWiredUiLogic>();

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
        Matching(playerId, ui.Ui, sameGroup).Any();

    /// <summary>
    /// Opens a furni's window for the player, showing <paramref name="ui"/>: what the furni holds,
    /// its texts as the stack that opens it filled them in. When one of the same Window Group, or
    /// the window itself, is open already, <paramref name="closeExisting"/> decides: on, it closes
    /// ("UI Closed" fires, for the window itself as well) and the new one opens; off, what is open
    /// stays and nothing opens.
    /// </summary>
    public async Task<bool> ShowAsync(
        IRoomPlayer player,
        WiredUiSnapshot ui,
        bool closeExisting,
        CancellationToken ct
    )
    {
        if (!CanShow(ui))
            return false;

        var existing = Matching(player.PlayerId, ui, sameGroup: true).ToList();

        if (existing.Count > 0 && !closeExisting)
            return false;

        foreach (var other in existing)
            await CloseAsync(player.PlayerId, other, ct);

        if (!_windowsByPlayer.TryGetValue(player.PlayerId, out var windows))
            _windowsByPlayer[player.PlayerId] = windows = new PlayerWindows(
                new WiredPressBucket(WiredConfig)
            );

        if (windows.Open.Count >= WiredConfig.UiMaxOpenWindows)
            return false;

        var window = new OpenWindow(ui);

        windows.Open.Add(window);

        // Told, not awaited, as everything this system sends: it runs in the room tick. The
        // client gets them in the order they are made here, a hide before the show after it.
        GrainFactory
            .SendComposerToPlayerAsync(
                player.PlayerId,
                new WiredUiShowMessageComposer { Ui = window.Ui },
                CancellationToken.None
            )
            .LogAndForget(
                Logger,
                "open wired window {FurniId} for player {PlayerId} in room {RoomId}",
                window.Ui.FurniId,
                player.PlayerId,
                State.RoomId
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
        var windows = Matching(player.PlayerId, ui.Ui, sameGroup).ToList();

        foreach (var window in windows)
            await CloseAsync(player.PlayerId, window, ct);

        return windows.Count > 0;
    }

    /// <summary>
    /// A press the client reports. It counts when the window is open for the player, has such an
    /// input and the press carries no value; past the limit (<see cref="WiredPressBucket"/>) it is
    /// dropped without an answer. A close is always taken, so that what the room thinks is open
    /// stays true.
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

        _windowsByPlayer.TryGetValue(ctx.PlayerId, out var windows);

        var window = windows?.Open.FirstOrDefault(x => x.Ui.FurniId == furniId);

        if (
            window is null
            || window.IsAnswered
            || value.Length > 0
            || !WiredUiInputs.Of(window.Ui).Contains(input, StringComparer.Ordinal)
        )
        {
            SendResult(ctx.PlayerId, furniId, requestId, input, WiredUiInputResultType.Refused);

            return;
        }

        if (input != WiredUiInputs.CLOSE && !windows!.Presses.TryTake(NowMs()))
            return;

        var evt = new PlayerWiredUiInputEvent
        {
            RoomId = State.RoomId,
            CausedBy = ctx,
            PlayerId = ctx.PlayerId,
            FurniId = furniId,
            InputPath = WiredUiInputs.PathOf(window.Ui, input),
        };

        window.IsAnswered = window.Ui.Type != WiredUiType.Keyboard;
        _presses[evt] = new Press(window, requestId, input);

        await _roomGrain.PublishRoomEventAsync(evt, ct);

        if (!WiredSystem.IsWaiting(evt))
            await SettleAsync(evt, ct);
    }

    /// <summary>
    /// Ends a press once the stacks it fired have run: its window closes, unless it is a keyboard,
    /// and the client is told the press was taken. When a stack closed the window or opened it
    /// anew, what is open now stays and the press is answered as refused.
    /// </summary>
    internal async Task SettleAsync(PlayerWiredUiInputEvent evt, CancellationToken ct)
    {
        if (
            !_presses.Remove(evt, out var press)
            || !_windowsByPlayer.TryGetValue(evt.PlayerId, out var windows)
        )
            return;

        var isOpen = windows.Open.Contains(press.Window);

        if (isOpen && press.Window.Ui.Type != WiredUiType.Keyboard)
            await CloseAsync(evt.PlayerId, press.Window, ct);

        SendResult(
            evt.PlayerId,
            evt.FurniId,
            press.RequestId,
            press.Input,
            isOpen ? WiredUiInputResultType.Accepted : WiredUiInputResultType.Refused
        );
    }

    /// <summary>
    /// Ends the presses whose stacks will not run any more: a KILLED room drops what waited, and
    /// the window could not be answered again.
    /// </summary>
    internal async Task SettleDroppedAsync(CancellationToken ct)
    {
        if (_presses.Count == 0)
            return;

        foreach (var evt in _presses.Keys.Where(x => !WiredSystem.IsWaiting(x)).ToList())
            await SettleAsync(evt, ct);
    }

    public Task OnRoomEventAsync(RoomEvent evt, CancellationToken ct)
    {
        if (evt is PlayerLeftEvent left)
            _windowsByPlayer.Remove(left.PlayerId);

        return Task.CompletedTask;
    }

    private void SendResult(
        PlayerId playerId,
        RoomObjectId furniId,
        int requestId,
        string input,
        WiredUiInputResultType result
    ) =>
        GrainFactory
            .SendComposerToPlayerAsync(
                playerId,
                new WiredUiInputResultMessageComposer
                {
                    FurniId = furniId,
                    RequestId = requestId,
                    Input = input,
                    Result = result,
                    Value = string.Empty,
                },
                CancellationToken.None
            )
            .LogAndForget(
                Logger,
                "answer a press in wired window {FurniId} of player {PlayerId} in room {RoomId}",
                furniId,
                playerId,
                State.RoomId
            );

    private async Task CloseAsync(PlayerId playerId, OpenWindow window, CancellationToken ct)
    {
        if (
            !_windowsByPlayer.TryGetValue(playerId, out var windows) || !windows.Open.Remove(window)
        )
            return;

        GrainFactory
            .SendComposerToPlayerAsync(
                playerId,
                new WiredUiHideMessageComposer { FurniId = window.Ui.FurniId },
                CancellationToken.None
            )
            .LogAndForget(
                Logger,
                "close wired window {FurniId} of player {PlayerId} in room {RoomId}",
                window.Ui.FurniId,
                playerId,
                State.RoomId
            );

        await _roomGrain.PublishRoomEventAsync(
            new PlayerWiredUiClosedEvent
            {
                RoomId = State.RoomId,
                CausedBy = ActionContext.CreateForPlayer(playerId, State.RoomId),
                PlayerId = playerId,
                FurniId = window.Ui.FurniId,
            },
            ct
        );
    }

    /// <summary>
    /// Whether there is anything to show. A cutscene never saved, whose one choice has no id and
    /// no text, is not shown (official client capture 2026-12-21: Open UI on a fresh one sent
    /// nothing, and its choice "1" was refused); a saved one always has an identifier. The others
    /// have the client's texts.
    /// </summary>
    private static bool CanShow(WiredUiSnapshot ui) =>
        ui.Type != WiredUiType.Cutscene || ui.WindowId.Length > 0;

    private IEnumerable<OpenWindow> Matching(PlayerId playerId, WiredUiSnapshot ui, bool sameGroup)
    {
        if (!_windowsByPlayer.TryGetValue(playerId, out var windows))
            return [];

        var group = ui.WindowGroup;

        return windows.Open.Where(x =>
            x.Ui.FurniId == ui.FurniId
            || (sameGroup && group.Length > 0 && x.Ui.WindowGroup == group)
        );
    }
}
