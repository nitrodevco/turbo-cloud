using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Orleans.Serialization;
using Orleans.Serialization.Configuration;

namespace Turbo.Tests.Support;

/// <summary>
/// The server's Orleans serializer, which knows the types of no plugin but one it is given. Orleans
/// gives one the types of every assembly in the process, and in a test run those include the plugins
/// other tests have loaded: with two copies of one plugin it looks the types of the first up in the
/// second, and is not built when they are not there.
/// </summary>
internal static class HostSerializer
{
    /// <summary>The value as it arrives after a grain call or a stream.</summary>
    public static T? RoundTrip<T>(T value)
    {
        using var provider = Create();
        var serializer = provider.GetRequiredService<Serializer>();

        return serializer.Deserialize<T>(serializer.SerializeToArray(value));
    }

    /// <summary>The services of a <see cref="Serializer"/>, with the types of <paramref name="plugin"/>.</summary>
    public static ServiceProvider Create(Assembly? plugin = null)
    {
        var services = new ServiceCollection();

        services.AddSerializer();

        for (var i = services.Count - 1; i >= 0; i--)
            if (
                services[i].ServiceType == typeof(IConfigureOptions<TypeManifestOptions>)
                && services[i].ImplementationType is { Assembly.IsCollectible: true }
            )
                services.RemoveAt(i);

        if (plugin is not null)
            services.AddSerializer(x => x.AddAssembly(plugin));

        return services.BuildServiceProvider();
    }
}
