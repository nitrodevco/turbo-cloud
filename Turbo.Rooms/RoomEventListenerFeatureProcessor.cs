using System;
using System.Collections.Generic;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Rooms;
using Turbo.Rooms.Grains;
using Turbo.Runtime.AssemblyProcessing;

namespace Turbo.Rooms;

/// <summary>
/// Registers the <see cref="IRoomEventListener"/>s an assembly declares, so a plugin can watch
/// room events while it is loaded and stops hearing them when it unloads. The room's own systems
/// also implement the interface but belong to a grain and are built by it, so they are skipped.
/// </summary>
internal sealed class RoomEventListenerFeatureProcessor(IRoomEventListenerRegistry registry)
    : AssigneeFeatureProcessor<IRoomEventListener>
{
    protected override bool Takes(Type concrete) =>
        !typeof(RoomGrainComponent).IsAssignableFrom(concrete);

    protected override IDisposable Register(
        IReadOnlyList<IRoomEventListener> found,
        IServiceProvider services
    )
    {
        foreach (var listener in found)
            services.Contributes(PluginContributionKinds.LISTENER, listener.GetType().Name);

        return registry.Register(found);
    }
}
