using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Plugins.Messages;
using Turbo.Primitives.Rooms.Snapshots.Wired;

namespace WiredBlueprints;

// Who may build is the room's to say (the wired.virtual node and the room's wired right, checked
// by the room grain on every call), so a handler asks the room rather than checking a node.

/// <summary>The blueprints of the room the player is in; a refusal for who may not build there.</summary>
public sealed class OpenBlueprintsHandler(
    IGrainFactory grains,
    IFurnitureDefinitionProvider definitions,
    IBlueprintStore store,
    BlueprintCatalog catalog
) : IPluginMessageHandler<OpenBlueprints>
{
    public async ValueTask HandleAsync(
        OpenBlueprints message,
        PluginMessageContext ctx,
        CancellationToken ct
    )
    {
        if (ctx.RoomId.Value <= 0)
            return;

        var room = GrainBlueprintRoom.For(grains, definitions, ctx.RoomId, ctx.PlayerId);

        if (await room.StacksAsync(ct) is null)
        {
            await ctx.ReplyAsync(new BlueprintList(false, [], [], []), ct);

            return;
        }

        var graphs = await store.InAsync(ctx.RoomId.Value, ct);

        await ctx.ReplyAsync(
            new BlueprintList(
                true,
                catalog.Toolbox(),
                [.. graphs.Select(BlueprintJson.Write)],
                await catalog.PinsAsync(graphs, room, ct)
            ),
            ct
        );
    }
}

/// <summary>
/// Builds the blueprint the editor sent and keeps it. What the build knows that the editor does
/// not (the items it made) is taken from the blueprint as it was last kept, never from the
/// client: a blueprint may only remove what it built itself.
/// </summary>
public sealed class SaveBlueprintHandler(
    IGrainFactory grains,
    IFurnitureDefinitionProvider definitions,
    IBlueprintStore store,
    BlueprintCatalog catalog
) : IPluginMessageHandler<SaveBlueprint>
{
    public async ValueTask HandleAsync(
        SaveBlueprint message,
        PluginMessageContext ctx,
        CancellationToken ct
    )
    {
        if (ctx.RoomId.Value <= 0 || BlueprintJson.Read(message.Graph) is not { } drawn)
            return;

        var kept = await store.FindAsync(ctx.RoomId.Value, drawn.Id, ct);
        var graph = drawn with
        {
            Generated = kept?.Generated ?? [],
            Owned = kept?.Owned ?? [],
            // A node may name only an item this blueprint made.
            Nodes =
            [
                .. drawn.Nodes.Select(x =>
                    kept?.Owned.Contains(x.ItemId) == true ? x : x with { ItemId = 0 }
                ),
            ],
        };
        var room = GrainBlueprintRoom.For(grains, definitions, ctx.RoomId, ctx.PlayerId);
        var build = await BlueprintBuilder.BuildAsync(graph, room, ct);

        if (build.Errors.All(x => x.Code != BlueprintBuilder.REFUSED))
            await store.SaveAsync(ctx.RoomId.Value, build.Graph, ct);

        await ctx.ReplyAsync(
            new BlueprintBuilt(
                drawn.Id,
                BlueprintJson.Write(build.Graph),
                [.. build.Errors],
                await catalog.PinsAsync([build.Graph], room, ct)
            ),
            ct
        );
    }
}

/// <summary>Takes a blueprint and everything it built out of the room.</summary>
public sealed class DeleteBlueprintHandler(
    IGrainFactory grains,
    IFurnitureDefinitionProvider definitions,
    IBlueprintStore store
) : IPluginMessageHandler<DeleteBlueprint>
{
    public async ValueTask HandleAsync(
        DeleteBlueprint message,
        PluginMessageContext ctx,
        CancellationToken ct
    )
    {
        if (
            ctx.RoomId.Value <= 0
            || await store.FindAsync(ctx.RoomId.Value, message.Id, ct) is not { } graph
        )
            return;

        var room = GrainBlueprintRoom.For(grains, definitions, ctx.RoomId, ctx.PlayerId);
        var build = await BlueprintBuilder.DemolishAsync(graph, room, ct);

        if (build.IsBuilt)
            await store.RemoveAsync(ctx.RoomId.Value, message.Id, ct);
        else
            await store.SaveAsync(ctx.RoomId.Value, build.Graph, ct);

        await ctx.ReplyAsync(
            new BlueprintBuilt(
                message.Id,
                build.IsBuilt ? string.Empty : BlueprintJson.Write(build.Graph),
                [.. build.Errors],
                []
            ),
            ct
        );
    }
}

/// <summary>
/// Has the client open the wired form of a node's box. The item is the one the blueprint as kept
/// names for the node, never one the client names; the room decides whether the player may open
/// and save it, as it does for a placed box.
/// </summary>
public sealed class ConfigureBlueprintNodeHandler(IGrainFactory grains, IBlueprintStore store)
    : IPluginMessageHandler<ConfigureBlueprintNode>
{
    public async ValueTask HandleAsync(
        ConfigureBlueprintNode message,
        PluginMessageContext ctx,
        CancellationToken ct
    )
    {
        if (
            ctx.RoomId.Value <= 0
            || await store.FindAsync(ctx.RoomId.Value, message.Id, ct) is not { } graph
        )
            return;

        var node = graph.Nodes.FirstOrDefault(x =>
            x.Id == message.NodeId && x.Kind == BlueprintNodeKind.Box && x.ItemId != 0
        );

        if (node is null)
            return;

        await grains.SendComposerToPlayerAsync(
            ctx.PlayerId,
            new OpenEventMessageComposer { ItemId = node.ItemId },
            ct
        );
    }
}

/// <summary>
/// Tells the editor what the room holds of a blueprint: the stacks its boxes stand in and what
/// each box is set to. Asked after a build, and after a box's wired form may have been saved.
/// </summary>
public sealed class DescribeBlueprintHandler(
    IGrainFactory grains,
    IFurnitureDefinitionProvider definitions,
    IBlueprintStore store
) : IPluginMessageHandler<DescribeBlueprint>
{
    private const int MAX_SUMMARY = 60;

    public async ValueTask HandleAsync(
        DescribeBlueprint message,
        PluginMessageContext ctx,
        CancellationToken ct
    )
    {
        if (
            ctx.RoomId.Value <= 0
            || await store.FindAsync(ctx.RoomId.Value, message.Id, ct) is not { } graph
        )
            return;

        var room = GrainBlueprintRoom.For(grains, definitions, ctx.RoomId, ctx.PlayerId);

        if (await room.StacksAsync(ct) is not { } stacks)
            return;

        var owned = graph.Owned.ToHashSet();
        var boxes = graph
            .Nodes.Where(x => x.Kind == BlueprintNodeKind.Box && x.ItemId != 0)
            .ToList();
        var read = await Task.WhenAll(boxes.Select(x => room.BoxAsync(x.ItemId, ct)));

        await ctx.ReplyAsync(
            new BlueprintDescribed(
                graph.Id,
                stacks.Count(x => x.IsVirtual && x.Items.Any(item => owned.Contains(item.ItemId))),
                stacks.Where(x => x.IsVirtual).Sum(x => x.Items.Length),
                [
                    .. boxes
                        .Select((x, index) => new NodeSummary(x.Id, Summary(read[index])))
                        .Where(x => x.Text.Length > 0),
                ]
            ),
            ct
        );
    }

    /// <summary>The first line of the box's text, when it has one a person wrote.</summary>
    private static string Summary(WiredDataSnapshot? box)
    {
        var text = box?.StringParam ?? string.Empty;

        // A box that packs fields into its text separates them with tabs: nothing to read.
        if (text.Contains('\t'))
            return string.Empty;

        var line = text.Split('\n', '\r')[0].Trim();

        return line.Length > MAX_SUMMARY ? line[..MAX_SUMMARY] : line;
    }
}

/// <summary>
/// Tells the editor how often each box of a blueprint has run since the room loaded: a virtual
/// box flashes for nobody, so the editor asks while it is open and lights the nodes that ran.
/// </summary>
public sealed class WatchBlueprintHandler(
    IGrainFactory grains,
    IFurnitureDefinitionProvider definitions,
    IBlueprintStore store
) : IPluginMessageHandler<WatchBlueprint>
{
    public async ValueTask HandleAsync(
        WatchBlueprint message,
        PluginMessageContext ctx,
        CancellationToken ct
    )
    {
        if (
            ctx.RoomId.Value <= 0
            || await store.FindAsync(ctx.RoomId.Value, message.Id, ct) is not { } graph
        )
            return;

        var room = GrainBlueprintRoom.For(grains, definitions, ctx.RoomId, ctx.PlayerId);

        if (await room.ActivityAsync(ct) is not { } activity)
            return;

        var counts = activity.ToDictionary(x => x.ItemId, x => x.Count);

        await ctx.ReplyAsync(
            new BlueprintActivity(
                graph.Id,
                [
                    .. graph
                        .Nodes.Where(x => x.ItemId != 0 && counts.ContainsKey(x.ItemId))
                        .Select(x => new NodeActivity(x.Id, counts[x.ItemId])),
                ]
            ),
            ct
        );
    }
}

/// <summary>
/// A test run: the stack of a trigger node runs as though the trigger had fired for the player.
/// What ran shows as the nodes' activity (<see cref="WatchBlueprintHandler"/>).
/// </summary>
public sealed class TestBlueprintNodeHandler(
    IGrainFactory grains,
    IFurnitureDefinitionProvider definitions,
    IBlueprintStore store
) : IPluginMessageHandler<TestBlueprintNode>
{
    public async ValueTask HandleAsync(
        TestBlueprintNode message,
        PluginMessageContext ctx,
        CancellationToken ct
    )
    {
        if (
            ctx.RoomId.Value <= 0
            || await store.FindAsync(ctx.RoomId.Value, message.Id, ct) is not { } graph
        )
            return;

        var node = graph.Nodes.FirstOrDefault(x =>
            x.Id == message.NodeId && x.Kind == BlueprintNodeKind.Box && x.ItemId != 0
        );
        var started =
            node is not null
            && await GrainBlueprintRoom
                .For(grains, definitions, ctx.RoomId, ctx.PlayerId)
                .TestAsync(node.ItemId, ct);

        await ctx.ReplyAsync(new BlueprintTested(graph.Id, message.NodeId, started), ct);
    }
}
