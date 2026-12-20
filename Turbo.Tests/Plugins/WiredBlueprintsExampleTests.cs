using FluentAssertions;
using Orleans;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Players.Snapshots.Permissions;
using Turbo.Primitives.Plugins.Messages;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using WiredBlueprints;
using Xunit;

namespace Turbo.Tests.Plugins;

/// <summary>
/// The wired blueprints example in a live room: a drawing is built as virtual wired and the room
/// runs it, with no wired furni placed. What a drawing compiles to is the example's own tests
/// (<c>docs/examples/wired-blueprints/tests</c>).
/// </summary>
public sealed class WiredBlueprintsExampleTests
{
    private const int SWITCH = 60;
    private const int LAMP = 61;
    private const int OTHER_LAMP = 62;
    private const int MAT = 63;
    private const int FAR_MAT = 64;
    private const int AVATAR = 1;
    private const int PLAYER = 1;

    private static readonly string[] _types =
    [
        "wf_trg_state_changed",
        "wf_act_toggle_state",
        "wf_cnd_trggrer_on_frn",
        BlueprintCompiler.ANTENNA,
        BlueprintCompiler.SEND_SIGNAL,
        BlueprintCompiler.RECEIVE_SIGNAL,
        BlueprintCompiler.NEGATIVE_CALL,
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(12, 14);
    private readonly IBlueprintRoom _blueprints;
    private readonly IRoomFloorItem _lamp;
    private readonly IRoomFloorItem _otherLamp;
    private long _wiredNow = 10_000;

    private RoomWiredSystem Wired => _room.Harness.Module<RoomWiredSystem>();

    private RoomFurniModule Furni => _room.Harness.Module<RoomFurniModule>();

    public WiredBlueprintsExampleTests()
    {
        var fakes = _room.Harness.Fakes;
        var registry = new PermissionRegistry([new CorePermissionNodeSource()]);

        fakes.Handlers["CreateFloorItem"] = call =>
        {
            var item = new RoomFloorItem
            {
                ObjectId = (RoomObjectId)call.Args[0]!,
                OwnerId = (PlayerId)call.Args[1]!,
                OwnerName = string.Empty,
                Definition = (FurnitureDefinitionSnapshot)call.Args[2]!,
            };

            item.SetExtraData(null);

            return item;
        };
        fakes.Handlers["get_Current"] = call =>
            call.Interface == typeof(IPermissionRegistryProvider) ? registry : Fakes.NotHandled;
        fakes.Handlers["TryGetDefinition"] = call =>
            call.Interface == typeof(IFurnitureDefinitionProvider)
            && (int)call.Args[0]! - 6000 is >= 0 and var index
            && index < _types.Length
                ? Definition(index)
                : null;
        fakes.Handlers["TryGetDefinitionByName"] = call =>
            Array.IndexOf(_types, (string)call.Args[0]!) is >= 0 and var index
                ? Definition(index)
                : null;

        _blueprints = new GrainBlueprintRoom(
            _room.Harness.Room,
            fakes.Create<IFurnitureDefinitionProvider>(),
            ActionContext.CreateForPlayer(PLAYER, 1)
        );

        _room
            .Enter(AVATAR, 5, 9, playerId: PLAYER)
            .SetPermissions(
                ResolvedPermissionsSnapshot.EMPTY with
                {
                    Granted = [PermissionNodes.Wired.VIRTUAL],
                }
            );
        _room.AddFloorItem(
            SWITCH,
            6,
            9,
            FurnitureFloorSwitchLogic.LOGIC_NAME,
            canWalk: false,
            createLogic: (_, ctx) =>
                _room.Harness.LogicProvider.CreateLogicInstance(
                    FurnitureFloorSwitchLogic.LOGIC_NAME,
                    ctx
                ),
            totalStates: 2,
            className: "wf_floor_switch1"
        );
        _lamp = _room.AddFloorItem(LAMP, 8, 9, canWalk: false);
        _otherLamp = _room.AddFloorItem(OTHER_LAMP, 9, 9, canWalk: false);
        _room.AddFloorItem(MAT, 5, 9);
        _room.AddFloorItem(FAR_MAT, 2, 2);
    }

    private static FurnitureDefinitionSnapshot Definition(int index) =>
        WiredRoom.NewFloorItem(0, 0, 0, _types[index], definitionId: 6000 + index).Definition;

    [Fact]
    public async Task A_drawn_flow_is_built_as_virtual_wired_and_runs_on_the_rooms_furni()
    {
        var graph = Graph(
            [
                Box("used", "wf_trg_state_changed"),
                Box("toggle", "wf_act_toggle_state"),
                Pick("switch", SWITCH),
                Pick("lamp", LAMP),
            ],
            Flow("used", "toggle"),
            Furniture("switch", "used"),
            Furniture("lamp", "toggle")
        );

        var build = await BlueprintBuilder.BuildAsync(graph, _blueprints, Ct);

        build.Errors.Should().BeEmpty();
        build.Graph.Owned.Should().HaveCount(2);
        build
            .Graph.Nodes.Where(x => x.Kind == BlueprintNodeKind.Box)
            .Should()
            .OnlyContain(x => build.Graph.Owned.Contains(x.ItemId));
        Furni.Items.Should().NotContain(x => x.Logic is IWiredBox, "nothing was placed");

        await UseSwitchAsync();

        _lamp.Logic.GetState().Should().Be(1);
    }

    /// <summary>
    /// Building what is already built changes nothing; a node taken out of the drawing takes its
    /// box out of the room, and a box the blueprint did not make stays.
    /// </summary>
    [Fact]
    public async Task A_rebuild_keeps_what_stands_and_removes_only_what_the_blueprint_made()
    {
        var foreign = (await _blueprints.AddAsync("wf_act_toggle_state", Ct))!.ItemId;
        var graph = Graph(
            [
                Box("used", "wf_trg_state_changed"),
                Box("toggle", "wf_act_toggle_state"),
                Box("spare", "wf_act_toggle_state"),
                Pick("switch", SWITCH),
                Pick("lamp", LAMP),
            ],
            Flow("used", "toggle"),
            Furniture("switch", "used"),
            Furniture("lamp", "toggle")
        );
        var first = await BlueprintBuilder.BuildAsync(graph, _blueprints, Ct);
        var before = await Standing();

        var second = await BlueprintBuilder.BuildAsync(first.Graph, _blueprints, Ct);

        second.Errors.Should().BeEmpty();
        second.Graph.Owned.Should().Equal(first.Graph.Owned);
        (await Standing()).Should().Equal(before, "nothing moved");

        var third = await BlueprintBuilder.BuildAsync(
            second.Graph with
            {
                Nodes = [.. second.Graph.Nodes.Where(x => x.Id != "spare")],
            },
            _blueprints,
            Ct
        );

        third.Errors.Should().BeEmpty();
        third.Graph.Owned.Should().HaveCount(2);
        (await Standing())
            .Select(x => x.Item)
            .Should()
            .BeEquivalentTo([.. third.Graph.Owned, foreign]);

        var gone = await BlueprintBuilder.DemolishAsync(third.Graph, _blueprints, Ct);

        gone.IsBuilt.Should().BeTrue();
        (await Standing()).Select(x => x.Item).Should().Equal(foreign);
    }

    /// <summary>
    /// The False side of a condition runs when it fails and the True side when it holds; moving
    /// a wire and building again is enough to change which.
    /// </summary>
    [Fact]
    public async Task A_condition_runs_its_true_side_or_its_false_side()
    {
        var graph = Graph(
            [
                Box("used", "wf_trg_state_changed"),
                Box("standing", "wf_cnd_trggrer_on_frn"),
                Box("yes", "wf_act_toggle_state"),
                Box("no", "wf_act_toggle_state"),
                Pick("switch", SWITCH),
                Pick("mat", FAR_MAT),
                Pick("lamp", LAMP),
                Pick("other", OTHER_LAMP),
            ],
            Flow("used", "standing"),
            Flow("standing", "yes", BlueprintPins.TRUE),
            Flow("standing", "no", BlueprintPins.FALSE),
            Furniture("switch", "used"),
            Furniture("mat", "standing"),
            Furniture("lamp", "yes"),
            Furniture("other", "no")
        );
        var build = await BlueprintBuilder.BuildAsync(graph, _blueprints, Ct);

        build.Errors.Should().BeEmpty();

        await UseSwitchAsync();

        (_lamp.Logic.GetState(), _otherLamp.Logic.GetState())
            .Should()
            .Be((0, 1), "the player stands on no far mat");

        build = await BlueprintBuilder.BuildAsync(
            build.Graph with
            {
                Nodes = [.. build.Graph.Nodes.Select(x => x.Id == "mat" ? Pick("mat", MAT) : x)],
            },
            _blueprints,
            Ct
        );

        build.Errors.Should().BeEmpty();

        await UseSwitchAsync();

        (_lamp.Logic.GetState(), _otherLamp.Logic.GetState())
            .Should()
            .Be((1, 1), "the player stands on the mat");
    }

    /// <summary>
    /// A condition drawn after an effect runs in a second stack, which a signal starts: the
    /// player who used the switch is still who the condition asks about.
    /// </summary>
    [Fact]
    public async Task A_condition_after_an_effect_still_asks_about_the_player_who_started_the_flow()
    {
        var graph = Graph(
            [
                Box("used", "wf_trg_state_changed"),
                Box("first", "wf_act_toggle_state"),
                Box("standing", "wf_cnd_trggrer_on_frn"),
                Box("then", "wf_act_toggle_state"),
                Pick("switch", SWITCH),
                Pick("mat", MAT),
                Pick("lamp", LAMP),
                Pick("other", OTHER_LAMP),
            ],
            Flow("used", "first"),
            Flow("first", "standing"),
            Flow("standing", "then", BlueprintPins.TRUE),
            Furniture("switch", "used"),
            Furniture("mat", "standing"),
            Furniture("lamp", "first"),
            Furniture("other", "then")
        );
        var build = await BlueprintBuilder.BuildAsync(graph, _blueprints, Ct);

        build.Errors.Should().BeEmpty();
        build
            .Graph.Generated.Keys.Should()
            .BeEquivalentTo(["hop-antenna:standing", "hop-send:standing", "hop-receive:standing"]);

        await UseSwitchAsync();

        (_lamp.Logic.GetState(), _otherLamp.Logic.GetState()).Should().Be((1, 1));
    }

    [Fact]
    public async Task A_drawing_that_does_not_compile_names_its_node_and_leaves_the_last_build_running()
    {
        var graph = Graph(
            [
                Box("used", "wf_trg_state_changed"),
                Box("toggle", "wf_act_toggle_state"),
                Pick("switch", SWITCH),
                Pick("lamp", LAMP),
            ],
            Flow("used", "toggle"),
            Furniture("switch", "used"),
            Furniture("lamp", "toggle")
        );
        var good = await BlueprintBuilder.BuildAsync(graph, _blueprints, Ct);

        var bad = await BlueprintBuilder.BuildAsync(
            good.Graph with
            {
                Wires = [.. good.Graph.Wires, Flow("toggle", "used")],
            },
            _blueprints,
            Ct
        );

        bad.Errors.Should().ContainSingle().Which.NodeId.Should().Be("used");

        await UseSwitchAsync();

        _lamp.Logic.GetState().Should().Be(1, "the last good build still stands");
    }

    [Fact]
    public async Task Who_may_not_build_virtual_wired_builds_nothing()
    {
        var stranger = new GrainBlueprintRoom(
            _room.Harness.Room,
            _room.Harness.Fakes.Create<IFurnitureDefinitionProvider>(),
            ActionContext.CreateForPlayer(999, 1)
        );

        var build = await BlueprintBuilder.BuildAsync(
            Graph([Box("used", "wf_trg_state_changed")]),
            stranger,
            Ct
        );

        build.Errors.Should().ContainSingle().Which.Code.Should().Be(BlueprintBuilder.REFUSED);
        Furni.OffMapItemCount.Should().Be(0);
    }

    [Fact]
    public void The_toolbox_offers_the_hotels_wired_by_kind_and_nothing_else()
    {
        var fakes = _room.Harness.Fakes;

        fakes.Handlers["FindNames"] = _ => (string[])[.. _types, "wf_floor_switch1"];

        var toolbox = new BlueprintCatalog(fakes.Create<IFurnitureDefinitionProvider>()).Toolbox();

        toolbox.Select(x => x.Type).Should().NotContain("wf_floor_switch1");
        toolbox
            .Should()
            .Contain(x => x.Type == "wf_trg_state_changed" && x.Kind == BlueprintCatalog.TRIGGER)
            .And.Contain(x => x.Type == "wf_act_toggle_state" && x.Kind == BlueprintCatalog.ACTION)
            .And.Contain(x =>
                x.Type == "wf_cnd_trggrer_on_frn" && x.Kind == BlueprintCatalog.CONDITION
            )
            .And.Contain(x =>
                x.Type == BlueprintCompiler.ANTENNA && x.Kind == BlueprintCatalog.CHANNEL
            );
    }

    [Fact]
    public async Task The_editor_learns_a_boxs_pins_from_the_built_box()
    {
        var catalog = new BlueprintCatalog(
            _room.Harness.Fakes.Create<IFurnitureDefinitionProvider>()
        );
        var drawn = Graph([Box("used", "wf_trg_state_changed")]);

        (await catalog.PinsAsync([drawn], _blueprints, Ct))
            .Should()
            .BeEmpty("nothing is built yet, so there is no box to ask");

        var build = await BlueprintBuilder.BuildAsync(drawn, _blueprints, Ct);
        var pins = await catalog.PinsAsync([build.Graph], _blueprints, Ct);

        pins.Should().ContainSingle().Which.Furni.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Asking_for_a_nodes_settings_has_the_client_open_the_box_the_blueprint_built()
    {
        var fakes = _room.Harness.Fakes;
        var build = await BlueprintBuilder.BuildAsync(
            Graph([Box("used", "wf_trg_state_changed"), Pick("switch", SWITCH)]),
            _blueprints,
            Ct
        );
        var handler = new ConfigureBlueprintNodeHandler(
            fakes.Create<IGrainFactory>(),
            new OneBlueprint(build.Graph)
        );
        var session = new Session(PLAYER, 1);

        // A furni pick is no box, and a node of another blueprint is not this one's to open.
        await handler.HandleAsync(new ConfigureBlueprintNode("test", "switch"), session, Ct);
        await handler.HandleAsync(new ConfigureBlueprintNode("other", "used"), session, Ct);

        fakes.SentToPlayer<OpenEventMessageComposer>(PLAYER).Should().BeEmpty();

        await handler.HandleAsync(new ConfigureBlueprintNode("test", "used"), session, Ct);

        fakes
            .SentToPlayer<OpenEventMessageComposer>(PLAYER)
            .Should()
            .ContainSingle()
            .Which.ItemId.Value.Should()
            .Be(build.Graph.Nodes.Single(x => x.Id == "used").ItemId);
    }

    [Fact]
    public async Task The_editor_is_told_the_stacks_a_blueprint_stands_in_and_keeps_its_comments()
    {
        var drawn = Graph(
            [
                Box("used", "wf_trg_state_changed"),
                Box("toggle", "wf_act_toggle_state"),
                Pick("switch", SWITCH),
                Pick("lamp", LAMP),
            ],
            Flow("used", "toggle"),
            Furniture("switch", "used"),
            Furniture("lamp", "toggle")
        ) with
        {
            Comments =
            [
                new BlueprintComment
                {
                    Id = "note",
                    Text = "The lamp",
                    Width = 200,
                    Height = 100,
                },
            ],
        };
        var build = await BlueprintBuilder.BuildAsync(drawn, _blueprints, Ct);

        BlueprintJson
            .Read(BlueprintJson.Write(build.Graph))!
            .Comments.Should()
            .ContainSingle()
            .Which.Text.Should()
            .Be("The lamp");

        var session = new Session(PLAYER, 1);
        var fakes = _room.Harness.Fakes;

        fakes.Instances[(typeof(IRoomGrain), (object)1L)] = _room.Harness.Room;

        var handler = new DescribeBlueprintHandler(
            fakes.Create<IGrainFactory>(),
            fakes.Create<IFurnitureDefinitionProvider>(),
            new OneBlueprint(build.Graph)
        );

        await handler.HandleAsync(new DescribeBlueprint("test"), session, Ct);

        var described = session.Replies.OfType<BlueprintDescribed>().Single();

        described.Stacks.Should().Be(1, "a trigger and its effect are one stack");
        described.RoomBoxes.Should().Be(2);
    }

    [Fact]
    public async Task A_test_run_of_a_trigger_node_runs_its_stack_and_lights_the_nodes_that_ran()
    {
        var build = await BlueprintBuilder.BuildAsync(
            Graph(
                [
                    Box("used", "wf_trg_state_changed"),
                    Box("toggle", "wf_act_toggle_state"),
                    Pick("switch", SWITCH),
                    Pick("lamp", LAMP),
                ],
                Flow("used", "toggle"),
                Furniture("switch", "used"),
                Furniture("lamp", "toggle")
            ),
            _blueprints,
            Ct
        );
        var session = new Session(PLAYER, 1);
        var fakes = _room.Harness.Fakes;

        fakes.Instances[(typeof(IRoomGrain), (object)1L)] = _room.Harness.Room;

        var store = new OneBlueprint(build.Graph);
        var test = new TestBlueprintNodeHandler(
            fakes.Create<IGrainFactory>(),
            fakes.Create<IFurnitureDefinitionProvider>(),
            store
        );
        var watch = new WatchBlueprintHandler(
            fakes.Create<IGrainFactory>(),
            fakes.Create<IFurnitureDefinitionProvider>(),
            store
        );

        await RunWiredAsync();
        await test.HandleAsync(new TestBlueprintNode("test", "toggle"), session, Ct);
        await test.HandleAsync(new TestBlueprintNode("test", "used"), session, Ct);
        await RunWiredAsync();
        await watch.HandleAsync(new WatchBlueprint("test"), session, Ct);

        session
            .Replies.OfType<BlueprintTested>()
            .Select(x => (x.NodeId, x.Started))
            .Should()
            .Equal(("toggle", false), ("used", true));
        _lamp.Logic.GetState().Should().Be(1, "the trigger's stack ran");
        session
            .Replies.OfType<BlueprintActivity>()
            .Single()
            .Nodes.Should()
            .BeEquivalentTo([new NodeActivity("used", 1), new NodeActivity("toggle", 1)]);
    }

    [Fact]
    public void A_blueprint_survives_the_trip_to_the_editor_and_back()
    {
        var graph = Graph(
            [
                Box("used", "wf_trg_state_changed") with
                {
                    ItemId = 5,
                    X = 10.5,
                },
                Pick("switch", SWITCH),
            ],
            Furniture("switch", "used")
        ) with
        {
            Generated = new() { ["hop-send:x"] = 7 },
            Owned = [5, 7],
        };

        var read = BlueprintJson.Read(BlueprintJson.Write(graph))!;

        read.Nodes.Should().BeEquivalentTo(graph.Nodes);
        read.Wires.Should().Equal(graph.Wires);
        read.Generated.Should().Equal(graph.Generated);
        read.Owned.Should().Equal(graph.Owned);
        BlueprintJson.Read("{").Should().BeNull();
        BlueprintJson.Read("{}").Should().BeNull();
    }

    private static BlueprintGraph Graph(BlueprintNode[] nodes, params BlueprintWire[] wires) =>
        new()
        {
            Id = "test",
            Nodes = [.. nodes],
            Wires = [.. wires],
        };

    private static BlueprintNode Box(string id, string type) => new() { Id = id, Type = type };

    private static BlueprintNode Pick(string id, params int[] furni) =>
        new()
        {
            Id = id,
            Kind = BlueprintNodeKind.Pick,
            Furni = [.. furni],
        };

    private static BlueprintWire Flow(string from, string to, string pin = BlueprintPins.THEN) =>
        new(from, pin, to, BlueprintPins.EXEC);

    private static BlueprintWire Furniture(string from, string to, int slot = 0) =>
        new(from, BlueprintPins.OUT, to, BlueprintPins.FURNI + slot);

    private async Task<List<(int Item, int Stack, int Position)>> Standing() =>
        [
            .. (await _blueprints.StacksAsync(Ct))!
                .Where(x => x.IsVirtual)
                .SelectMany(x => x.Items.Select(i => (i.ItemId, x.StackId, i.Position)))
                .OrderBy(x => x.ItemId),
        ];

    private async Task UseSwitchAsync()
    {
        await RunWiredAsync();
        await _room.Harness.Room.UseItemByIdAsync(
            ActionContext.CreateForPlayer(PLAYER, 1),
            SWITCH,
            param: -1,
            Ct
        );
        await RunWiredAsync();
    }

    private async Task RunWiredAsync()
    {
        for (var i = 0; i < 10; i++)
        {
            _wiredNow += 50;
            await Wired.ProcessWiredAsync(_wiredNow, dormant: false, Ct);
        }
    }

    private sealed class OneBlueprint(BlueprintGraph graph) : IBlueprintStore
    {
        public Task<IReadOnlyList<BlueprintGraph>> InAsync(int roomId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<BlueprintGraph>>([graph]);

        public Task<BlueprintGraph?> FindAsync(int roomId, string id, CancellationToken ct) =>
            Task.FromResult(id == graph.Id ? graph : null);

        public Task SaveAsync(int roomId, BlueprintGraph saved, CancellationToken ct) =>
            Task.CompletedTask;

        public Task RemoveAsync(int roomId, string id, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class Session(PlayerId player, RoomId room) : PluginMessageContext
    {
        public override PlayerId PlayerId => player;

        public override RoomId RoomId => room;

        public override SessionKey SessionKey => default;

        public List<IPluginMessage> Replies { get; } = [];

        public override Task ReplyAsync(IPluginMessage message, CancellationToken ct)
        {
            Replies.Add(message);

            return Task.CompletedTask;
        }
    }
}
