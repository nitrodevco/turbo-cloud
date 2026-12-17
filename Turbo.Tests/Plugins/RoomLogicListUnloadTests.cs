using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using FluentAssertions;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Runtime.AssemblyProcessing;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Plugins;

/// <summary>
/// A plugin's furni may ask its room for every furni of a type the plugin brings. The room keeps
/// a list for each type it is asked for, and the list must go with the plugin: the type alone
/// keeps its assembly and the plugin's whole load context alive.
/// </summary>
[Collection("Plugin unload")]
public sealed class RoomLogicListUnloadTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_room_asked_for_a_plugins_own_type_lets_the_plugin_unload()
    {
        var room = new WiredRoom();
        var registration = room.Harness.LogicProvider.RegisterLogic(
            "test_unloading_plugin",
            room.Harness.Services,
            typeof(IRoomFloorItemContext),
            (_, ctx) =>
                new FurnitureFloorLogic(
                    (IStuffDataFactory)room.Harness.Services.GetService(typeof(IStuffDataFactory))!,
                    (IRoomFloorItemContext)ctx
                )
        );
        var context = AskedForAPluginsType(room.Harness.Room.FurniModule);

        // The plugin goes: its furni logic is taken out, and the room hears of it on its tick.
        registration.Dispose();
        await room.Harness.Room.ObjectModule.RebindStaleLogicsAsync(Ct);

        (await AssemblyMemoryLoader.WaitForUnloadAsync(context, maxMs: 0, Ct, minCollections: 50))
            .Should()
            .BeTrue("nothing in the room should keep a plugin's type once the plugin is gone");

        GC.KeepAlive(room);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AskedForAPluginsType(RoomFurniModule furni)
    {
        var context = new AssemblyLoadContext("room-logic-list-unload", isCollectible: true);
        var type = context
            .LoadFromStream(
                new MemoryStream(
                    PluginBuilder.Compile(
                        "RoomLogicListPlugin",
                        "public interface IPluginFurni { }"
                    )
                )
            )
            .GetType("IPluginFurni", throwOnError: true)!;

        typeof(RoomFurniModule)
            .GetMethod(nameof(RoomFurniModule.LogicsOf))!
            .MakeGenericMethod(type)
            .Invoke(furni, null);

        context.Unload();

        return new WeakReference(context);
    }
}
