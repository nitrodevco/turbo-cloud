using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Plugins.Messages;

namespace WiredBlueprints;

// Who may build is the room's to say (the wired.virtual node and the room's wired right, checked
// by the room grain on every call), so a handler asks the room rather than checking a node.

/// <summary>The blueprints of the room the player is in; none for who may not build there.</summary>
public sealed class OpenBlueprintsHandler(
    IGrainFactory grains,
    IFurnitureDefinitionProvider definitions,
    IBlueprintStore store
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
            return;

        await ctx.ReplyAsync(
            new BlueprintList([.. store.In(ctx.RoomId.Value).Select(BlueprintJson.Write)]),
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
    IBlueprintStore store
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

        var kept = store.Find(ctx.RoomId.Value, drawn.Id);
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
            store.Save(ctx.RoomId.Value, build.Graph);

        await ctx.ReplyAsync(
            new BlueprintBuilt(drawn.Id, BlueprintJson.Write(build.Graph), [.. build.Errors]),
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
        if (ctx.RoomId.Value <= 0 || store.Find(ctx.RoomId.Value, message.Id) is not { } graph)
            return;

        var room = GrainBlueprintRoom.For(grains, definitions, ctx.RoomId, ctx.PlayerId);
        var build = await BlueprintBuilder.DemolishAsync(graph, room, ct);

        if (build.IsBuilt)
            store.Remove(ctx.RoomId.Value, message.Id);
        else
            store.Save(ctx.RoomId.Value, build.Graph);

        await ctx.ReplyAsync(
            new BlueprintBuilt(
                message.Id,
                build.IsBuilt ? string.Empty : BlueprintJson.Write(build.Graph),
                [.. build.Errors]
            ),
            ct
        );
    }
}
