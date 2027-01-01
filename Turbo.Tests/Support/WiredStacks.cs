using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Variables;
using Xunit;

namespace Turbo.Tests.Support;

/// <summary>
/// Whole wired stacks in a <see cref="WiredRoom"/>: saved as an editor saves them, built, and
/// fired for a user by their trigger. <see cref="FireAsync"/> fires the "User Skips Camera
/// Control" boxes, which need nothing in the room but the user.
/// </summary>
public sealed class WiredStacks(int width = 10, int height = 10)
{
    private long _now = 10_000;
    private int _nextId = 1_000;

    public WiredRoom Room { get; } = new(width, height);

    public RoomWiredSystem Wired => Room.Harness.Module<RoomWiredSystem>();
    private RoomWiredMonitorSystem Monitor => Room.Harness.Module<RoomWiredMonitorSystem>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A trigger on a tile that <see cref="FireAsync"/> fires.</summary>
    public async Task AddTriggerAsync(int x, int y)
    {
        var id = _nextId++;

        Room.AddBox<WiredTriggerSkipCamera>(id, x, y, "wf_trg_cine_skip_camera");
        await Saved<UpdateTriggerMessage>(id);
        await BuildAsync(x, y);
    }

    /// <summary>An effect on a tile, saved with these params; the save has to pass.</summary>
    public async Task<T> AddActionAsync<T>(
        int x,
        int y,
        string logic,
        int[]? intParams = null,
        string text = "",
        int[]? stuffIds = null,
        WiredFurniSourceType[][]? furniSources = null,
        WiredPlayerSourceType[][]? playerSources = null,
        string[]? variableIds = null
    )
        where T : class, IRoomObjectLogic
    {
        var id = _nextId++;
        var box = Room.AddBox<T>(id, x, y, logic);

        (
            await Room.SaveWithResultAsync<UpdateActionMessage>(
                id,
                intParams,
                stuffIds,
                furniSources: furniSources,
                playerSources: playerSources,
                definitionSpecifics: [0],
                stringParam: text,
                variableIds: variableIds
            )
        )
            .IsSaved.Should()
            .BeTrue();
        await BuildAsync(x, y);

        return box;
    }

    /// <summary>A user variable with a value, which a room builder made.</summary>
    public async Task<WiredVariableUser> AddUserVariableAsync(string name)
    {
        var id = _nextId++;
        var variable = Room.AddBox<WiredVariableUser>(id, 9, 9, "wf_var_user");

        await Saved<UpdateVariableMessage>(id, [(int)WiredAvailabilityType.UserActive, 1], name);
        await variable.LoadWiredAsync(Ct);
        await BuildAsync(9, 9);

        return variable;
    }

    public async Task GiveAsync(WiredVariableUser variable, int objectId, long value) =>
        await Wired.StoreValueAsync(
            variable,
            KeyOf(variable, objectId),
            new WiredVariableValue(value),
            Ct
        );

    public long? ValueOf(WiredVariableUser variable, int objectId) =>
        variable.TryGetValue(KeyOf(variable, objectId), out var value) ? (long)value : null;

    private static WiredVariableKey KeyOf(WiredVariableUser variable, int objectId) =>
        new(variable.GetVarSnapshot().VariableId, WiredVariableTargetType.User, objectId);

    public async Task BuildAsync(int x, int y)
    {
        await Wired.OnRoomEventAsync(
            new RoomWiredStackChangedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                StackIds = [Room.Map.ToIdx(x, y)],
            },
            Ct
        );
        await TickAsync();
    }

    /// <summary>Fires every <see cref="AddTriggerAsync"/> stack with this user as the triggerer.</summary>
    public async Task FireAsync(int objectId)
    {
        await PublishAsync(objectId);
        await TickAsync();
    }

    /// <summary>What fires them, and the wired clock left to the test.</summary>
    public Task PublishAsync(int objectId) =>
        Room.Harness.Room.PublishRoomEventAsync(
            new PlayerWiredCameraSkippedEvent
            {
                RoomId = 1,
                CausedBy = ActionContext.CreateForSystem(1),
                PlayerId = Room.Avatars[objectId].PlayerId,
            },
            Ct
        );

    public async Task TickAsync()
    {
        for (var i = 0; i < 3; i++)
        {
            _now += 1_000;
            await Wired.ProcessWiredAsync(_now, dormant: false, Ct);
        }
    }

    /// <summary>The camera operations a user was sent, oldest first.</summary>
    public List<WiredCinematicOperationSnapshot> OperationsOf(int objectId) =>
        [
            .. Room
                .Harness.Fakes.SentToPlayer<WiredCinematicMessageComposer>(
                    Room.Avatars[objectId].PlayerId.Value
                )
                .SelectMany(x => x.Operations),
        ];

    /// <summary>How often the room's monitor has counted an error.</summary>
    public int ErrorCount(string name) =>
        Monitor.GetErrorLogs(_now).Single(x => x.ErrorName == name).ThrowCount;

    private async Task Saved<TMessage>(int id, int[]? intParams = null, string text = "")
        where TMessage : UpdateWiredMessage =>
        (await Room.SaveAsync<TMessage>(id, intParams, stringParam: text)).Should().BeTrue();
}
