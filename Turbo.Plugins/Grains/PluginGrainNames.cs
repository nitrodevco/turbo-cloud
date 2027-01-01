using System;
using Orleans.Metadata;
using Orleans.Runtime;

namespace Turbo.Plugins.Grains;

/// <summary>
/// Names plugins' grains and grain interfaces <c>plugin.&lt;key&gt;.&lt;type&gt;</c>. Orleans names a
/// grain by its class name alone and does not start with two of one name, so a plugin's
/// <c>PlayerGrain</c> would keep the hotel from opening.
/// </summary>
internal sealed class PluginGrainNames(PluginGrainHost plugins)
    : IGrainTypeProvider,
        IGrainInterfaceTypeProvider
{
    public bool TryGetGrainType(Type grainClass, out GrainType grainType)
    {
        var name = NameOf(grainClass);

        grainType = name is null ? default : GrainType.Create(name);

        return name is not null;
    }

    public bool TryGetGrainInterfaceType(Type type, out GrainInterfaceType grainInterfaceType)
    {
        var name = NameOf(type);

        grainInterfaceType = name is null ? default : GrainInterfaceType.Create(name);

        return name is not null;
    }

    private string? NameOf(Type type) =>
        plugins.Of(type.Assembly) is { } grains
            ? $"plugin.{grains.Key}.{(type.IsConstructedGenericType ? type.GetGenericTypeDefinition() : type).FullName}"
            : null;
}
