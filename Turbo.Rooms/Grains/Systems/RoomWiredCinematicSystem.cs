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
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// Whose camera wired controls, and the Cinematic Speech cards each user has open (habbo-js 140
/// <c>UnknownClass_0e5e59</c>, <c>UnknownClass_bb7890</c>). The effects themselves are the
/// client's: it is sent one operation per effect and plays it. What the room keeps is what it is
/// asked: the "Camera is Controlled" conditions and <c>@is_camera_controlled</c>, which effects
/// the client would drop because it has no control, what the user may still do meanwhile, and
/// which card a "speech done" is about.
/// <para>
/// All of it is one user's and gone when they leave, so there is nothing to send someone who
/// walks in later.
/// </para>
/// </summary>
public sealed class RoomWiredCinematicSystem(RoomGrain roomGrain)
    : RoomGrainComponent(roomGrain),
        IRoomEventListener
{
    // The object categories of the client's room engine (RoomObjectCategoryEnum).
    private const int CATEGORY_FLOOR = 10;
    private const int CATEGORY_WALL = 20;
    private const int CATEGORY_USER = 100;

    /// <summary>The zoom back of "Stop Camera Control" as its editor starts it, for a skip.</summary>
    public const int DEFAULT_ZOOM_BACK_MS = 800;

    // "A user can have up to 20 Cinematic Speech cards open at once."
    // (room.error.wired.cinematic_speech_limit)
    private const int MAX_SPEECH_CARDS = 20;

    private sealed class Viewer
    {
        /// <summary>What the user may still do, null while wired does not control their camera.</summary>
        public WiredCameraFreedoms? Control { get; set; }

        /// <summary>The open cards by who speaks: one speaker has one card.</summary>
        public Dictionary<(int Category, int ObjectId), OpenCard> Cards { get; } = [];
    }

    private sealed record OpenCard(int SpeechId, WiredSpeechCard Card, long ShownAtMs);

    private readonly Dictionary<PlayerId, Viewer> _viewers = [];

    // What the running wired execution has played for each user, sent when it ends.
    private readonly Dictionary<PlayerId, List<WiredCinematicOperationSnapshot>> _held = [];

    private int _lastSpeechId;

    public bool IsControlled(PlayerId playerId) =>
        _viewers.TryGetValue(playerId, out var viewer) && viewer.Control is not null;

    /// <summary>Whether what a player asks for is left to them while wired controls their camera.</summary>
    internal bool Allows(ActionContext ctx, WiredCameraFreedoms freedom) =>
        ctx.Origin != ActionOrigin.Player
        || !_viewers.TryGetValue(ctx.PlayerId, out var viewer)
        || viewer.Control is not { } control
        || control.HasFlag(freedom);

    /// <summary>
    /// Takes the user's camera, or changes what they may do when it is taken already. A user who
    /// is not left walking stops at once; a walk wired sends them on afterwards is not theirs.
    /// </summary>
    public async Task ControlAsync(
        IRoomPlayer player,
        WiredCameraFreedoms freedoms,
        ImmutableArray<int> operation,
        CancellationToken ct
    )
    {
        GetOrAdd(player.PlayerId).Control = freedoms;

        if (!freedoms.HasFlag(WiredCameraFreedoms.Walk))
            await AvatarModule.StopWalkingAsync(player, ct);

        await SendAsync(
            player.PlayerId,
            WiredActionType.CINEMATIC_CONTROL_CAMERA,
            operation,
            string.Empty,
            ct
        );
    }

    /// <summary>
    /// "Stop Camera Control": gives the camera back and closes the user's speech cards, as their
    /// client does with it; with <paramref name="stopEffects"/> the screen effects and the
    /// darkness go as well. It is sent whether or not wired had the camera, with either switch
    /// (official client capture 2026-12-21: Stop with and without the effects reached a user
    /// whose camera nothing controlled).
    /// </summary>
    public async Task StopAsync(
        IRoomPlayer player,
        int zoomBackMs,
        bool stopEffects,
        CancellationToken ct
    )
    {
        _viewers.Remove(player.PlayerId, out var viewer);

        await SendStopAsync(player.PlayerId, zoomBackMs, stopEffects, ct);

        foreach (var open in viewer?.Cards.Values.ToList() ?? [])
            await CompleteAsync(
                player.PlayerId,
                open,
                WiredSpeechCompletionFlags.ClosedByWired,
                ct
            );
    }

    /// <summary>
    /// Plays one camera effect for a user. One that needs their camera controlled is dropped by
    /// a client without control, so it is not sent, and the room's monitor says so.
    /// </summary>
    public async Task<bool> PlayAsync(
        IRoomPlayer player,
        WiredActionType action,
        ImmutableArray<int> operation,
        bool needsControl,
        CancellationToken ct
    )
    {
        if (needsControl && !RequireControl(player))
            return false;

        await SendAsync(player.PlayerId, action, operation, string.Empty, ct);

        return true;
    }

    private bool RequireControl(IRoomPlayer player)
    {
        if (IsControlled(player.PlayerId))
            return true;

        WiredMonitorSystem.RecordError(WiredErrorKind.CameraNotControlled, NowMs());

        return false;
    }

    /// <summary>
    /// Shows a user a speech card, which needs their camera controlled. The same speaker's card is replaced; another speaker's past
    /// <see cref="MAX_SPEECH_CARDS"/> is not shown.
    /// </summary>
    internal async Task<bool> ShowSpeechAsync(
        IRoomPlayer player,
        WiredSpeechCard card,
        CancellationToken ct
    )
    {
        if (!RequireControl(player))
            return false;

        var cards = GetOrAdd(player.PlayerId).Cards;
        var speaker = AddressOf(card.Speaker);
        var replaces = cards.TryGetValue(speaker, out var before);

        if (!replaces && cards.Count >= MAX_SPEECH_CARDS)
        {
            WiredMonitorSystem.RecordError(WiredErrorKind.CinematicSpeechLimit, NowMs());

            return false;
        }

        var open = new OpenCard(++_lastSpeechId, card, NowMs());

        cards[speaker] = open;

        await SendAsync(
            player.PlayerId,
            WiredActionType.CINEMATIC_SPEECH,
            [
                speaker.Category,
                speaker.ObjectId,
                card.TimeoutMs,
                card.RevealsText ? 1 : 0,
                card.NextAfterMs,
                open.SpeechId,
                card.SpeakerOnRight ? 1 : 0,
            ],
            card.Text,
            ct
        );

        if (before is not null)
            await CompleteAsync(player.PlayerId, before, WiredSpeechCompletionFlags.Replaced, ct);

        return true;
    }

    /// <summary>"Close Cinematic Speech": takes one speaker's card away from a user.</summary>
    public async Task<bool> CloseSpeechAsync(
        IRoomPlayer player,
        IRoomObject speaker,
        CancellationToken ct
    )
    {
        if (!RequireControl(player))
            return false;

        var address = AddressOf(speaker);

        if (
            !_viewers.TryGetValue(player.PlayerId, out var viewer)
            || !viewer.Cards.Remove(address, out var open)
        )
            return false;

        await SendAsync(
            player.PlayerId,
            WiredActionType.CINEMATIC_CLOSE_SPEECH,
            [address.Category, address.ObjectId],
            string.Empty,
            ct
        );
        await CompleteAsync(player.PlayerId, open, WiredSpeechCompletionFlags.ClosedByWired, ct);

        return true;
    }

    /// <summary>
    /// "Skip" pressed. The box that took the camera says whether the user may; one who may change
    /// the room's wired always may (<c>wiredfurni.params.cinematic.allow_skip.info</c>). The cards
    /// close with it and change nothing: the scene they would go on with was skipped (inference).
    /// </summary>
    public async Task SkipAsync(ActionContext ctx, bool canModifyWired, CancellationToken ct)
    {
        if (
            !AvatarModule.TryGetPlayer(ctx.PlayerId, out _)
            || !_viewers.TryGetValue(ctx.PlayerId, out var viewer)
            || viewer.Control is not { } control
            || (!control.HasFlag(WiredCameraFreedoms.Skip) && !canModifyWired)
        )
            return;

        _viewers.Remove(ctx.PlayerId);

        await SendStopAsync(ctx.PlayerId, DEFAULT_ZOOM_BACK_MS, stopEffects: false, ct);
        await _roomGrain.PublishRoomEventAsync(
            new PlayerWiredCameraSkippedEvent
            {
                RoomId = State.RoomId,
                CausedBy = ctx,
                PlayerId = ctx.PlayerId,
            },
            ct
        );
    }

    /// <summary>
    /// The client says a card ended. It counts for a card the room showed and only as that card
    /// can end: "Next" not before it shows, a timeout not before its time, a speaker gone only
    /// when they are. A client that has the speaker hidden gives the card up too; that closes it
    /// and changes nothing.
    /// </summary>
    public async Task OnSpeechDoneAsync(
        ActionContext ctx,
        int speechId,
        WiredSpeechDoneReasonType reason,
        CancellationToken ct
    )
    {
        if (
            !AvatarModule.TryGetPlayer(ctx.PlayerId, out _)
            || !_viewers.TryGetValue(ctx.PlayerId, out var viewer)
        )
            return;

        var (speaker, open) = viewer.Cards.FirstOrDefault(x => x.Value.SpeechId == speechId);

        if (open is null)
            return;

        var card = open.Card;
        var shownForMs = NowMs() - open.ShownAtMs;
        WiredSpeechCompletionFlags ended;

        switch (reason)
        {
            case WiredSpeechDoneReasonType.Next:
                if (card.NextAfterMs < 0 || shownForMs < card.NextAfterMs)
                    return;

                ended = WiredSpeechCompletionFlags.Next;
                break;
            case WiredSpeechDoneReasonType.Timeout:
                if (card.TimeoutMs <= 0 || shownForMs < card.TimeoutMs)
                    return;

                ended = WiredSpeechCompletionFlags.Timeout;
                break;
            case WiredSpeechDoneReasonType.Cancelled:
                ended = IsInRoom(card.Speaker)
                    ? WiredSpeechCompletionFlags.None
                    : WiredSpeechCompletionFlags.SpeakerLeft;
                break;
            default:
                return;
        }

        viewer.Cards.Remove(speaker);

        await CompleteAsync(ctx.PlayerId, open, ended, ct);
    }

    public Task OnRoomEventAsync(RoomEvent evt, CancellationToken ct)
    {
        if (evt is PlayerLeftEvent left)
            _viewers.Remove(left.PlayerId);

        return Task.CompletedTask;
    }

    /// <summary>An object as the client's room engine finds it: its category, then its id there.</summary>
    internal static (int Category, int ObjectId) AddressOf(IRoomObject target) =>
        (
            target switch
            {
                IRoomAvatar => CATEGORY_USER,
                IRoomWallItem => CATEGORY_WALL,
                _ => CATEGORY_FLOOR,
            },
            target.ObjectId.Value
        );

    /// <summary>Changes the viewer's variable when the card asks for it and the viewer holds it.</summary>
    private async Task CompleteAsync(
        PlayerId playerId,
        OpenCard open,
        WiredSpeechCompletionFlags ended,
        CancellationToken ct
    )
    {
        if (
            open.Card.Completion is not { } completion
            || (completion.When & ended) == WiredSpeechCompletionFlags.None
            || !AvatarModule.TryGetPlayer(playerId, out var player)
            || WiredSystem.GetVariableById(completion.VariableId) is not { } variable
        )
            return;

        var key = new WiredVariableKey(
            completion.VariableId,
            WiredVariableTargetType.User,
            player.ObjectId.Value
        );

        if (!variable.TryGetValue(key, out var current))
            return;

        await WiredSystem.StoreValueAsync(
            variable,
            key,
            new WiredVariableValue(
                WiredVariableOperations.Apply(completion.Operation, current, completion.Operand)
            ),
            ct
        );
    }

    private bool IsInRoom(IRoomObject target) =>
        target switch
        {
            IRoomAvatar avatar => AvatarModule.TryGetAvatar(avatar.ObjectId, out var found)
                && ReferenceEquals(found, avatar),
            IRoomItem item => FurniModule.TryGetItem(item.ObjectId, out _),
            _ => false,
        };

    private Viewer GetOrAdd(PlayerId playerId)
    {
        if (!_viewers.TryGetValue(playerId, out var viewer))
            _viewers[playerId] = viewer = new Viewer();

        return viewer;
    }

    private Task SendStopAsync(
        PlayerId playerId,
        int zoomBackMs,
        bool stopEffects,
        CancellationToken ct
    ) =>
        SendAsync(
            playerId,
            WiredActionType.CINEMATIC_STOP_CAMERA,
            [zoomBackMs, stopEffects ? 1 : 0],
            string.Empty,
            ct
        );

    /// <summary>
    /// Sends one operation, or holds it until the wired execution playing it ends: Habbo sends
    /// everything an execution plays for a user as one message, in the order played (official
    /// client capture 2026-12-21: Control User Camera, Camera Shake, Move Camera and Zoom Camera
    /// of one stack came as one <c>CinematicWired</c>). Whether two stacks of one execution share
    /// it was not seen; here they do.
    /// </summary>
    private Task SendAsync(
        PlayerId playerId,
        WiredActionType action,
        ImmutableArray<int> operation,
        string text,
        CancellationToken ct
    )
    {
        var snapshot = new WiredCinematicOperationSnapshot
        {
            Action = action,
            Params = operation,
            Text = text,
        };

        if (!WiredSystem.IsExecuting)
            return GrainFactory.SendComposerToPlayerAsync(playerId, Composer([snapshot]), ct);

        if (!_held.TryGetValue(playerId, out var held))
            _held[playerId] = held = [];

        held.Add(snapshot);

        return Task.CompletedTask;
    }

    /// <summary>Sends each user what the execution that just ended played for them.</summary>
    internal void SendHeldOperations()
    {
        if (_held.Count == 0)
            return;

        foreach (var (playerId, operations) in _held)
            GrainFactory
                .SendComposerToPlayerAsync(playerId, Composer([.. operations]), default)
                .LogAndForget(
                    Logger,
                    "send the camera operations of a wired execution in room {RoomId}",
                    State.RoomId
                );

        _held.Clear();
    }

    private WiredCinematicMessageComposer Composer(
        ImmutableArray<WiredCinematicOperationSnapshot> operations
    ) => new() { RoomId = State.RoomId, Operations = operations };
}
