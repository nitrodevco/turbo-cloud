using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Plugins.Messages;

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
