using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Orleans.Metadata;
using Orleans.Runtime;

namespace Turbo.Plugins.Grains;

/// <summary>
/// Builds plugins' grains with their plugin's services, which the silo's own activator does not
/// have; every other grain is left to that one.
/// </summary>
internal sealed class PluginGrainActivation(GrainClassMap classes, PluginGrainHost plugins)
    : IConfigureGrainTypeComponents
{
    public void Configure(
        GrainType grainType,
        GrainProperties properties,
        GrainTypeSharedContext shared
    )
    {
        if (
            classes.TryGetGrainClass(grainType, out var type)
            && plugins.Of(type.Assembly) is { } grains
        )
            shared.SetComponent<IGrainActivator>(new Activator(type, grains));
    }

    private sealed class Activator(Type type, PluginGrains grains) : IGrainActivator
    {
        private readonly ObjectFactory _factory = ActivatorUtilities.CreateFactory(
            type,
            Type.EmptyTypes
        );

        public object CreateInstance(IGrainContext context) =>
            grains.Create(context, type, _factory);

        public ValueTask DisposeInstance(IGrainContext context, object instance) =>
            grains.DisposeAsync(context, instance);
    }
}
