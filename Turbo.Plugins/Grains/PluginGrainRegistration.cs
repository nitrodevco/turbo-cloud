using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans.Metadata;
using Orleans.Runtime;
using Orleans.Serialization;
using Orleans.Serialization.Configuration;
using Orleans.Serialization.TypeSystem;
using Turbo.Runtime.AssemblyProcessing;

namespace Turbo.Plugins.Grains;

/// <summary>Gives a silo that is being built the grains of plugins.</summary>
internal static class PluginGrainRegistration
{
    /// <summary>
    /// Registers the grain types of each of <paramref name="candidates"/> and adds it to
    /// <paramref name="plugins"/>, which the silo's services then hold. Called before Orleans is
    /// added, whose providers are asked after these. A plugin whose types the silo could not start
    /// with (an <c>[Alias]</c> another type has) is refused there instead: the hotel opens without it.
    /// </summary>
    public static void AddPluginGrains(
        this IServiceCollection services,
        PluginGrainHost plugins,
        IReadOnlyList<PluginGrains> candidates,
        ILogger logger
    )
    {
        services.AddSingleton(plugins);

        // Orleans takes every assembly loaded by now, so plugins' are taken out and put back one
        // by one: each once, and none of another host's in this process (a test run's).
        services.AddSerializer();

        for (var i = services.Count - 1; i >= 0; i--)
            if (
                Manifest(services[i]) is { } type
                && (type.Assembly.IsCollectible || candidates.Any(x => x.Assembly == type.Assembly))
            )
                services.RemoveAt(i);

        if (candidates.Count == 0)
            return;

        services.AddSingleton<IGrainTypeProvider>(new PluginGrainNames(plugins));
        services.AddSingleton<IGrainInterfaceTypeProvider>(new PluginGrainNames(plugins));
        services.AddSingleton<IConfigureGrainTypeComponents, PluginGrainActivation>();
        services.Replace(ServiceDescriptor.Singleton<TypeResolver>(new PluginGrainTypes(plugins)));

        var taken = services.Select(Manifest).OfType<Type>().ToList();
        var known = Read(taken);

        foreach (var grains in candidates)
        {
            var own = grains
                .Assembly.GetCustomAttributes<TypeManifestProviderAttribute>()
                .Select(x => x.ProviderType)
                .ToList();

            try
            {
                foreach (var type in own)
                    Read(type, known);
            }
            catch (Exception ex)
            {
                var reason =
                    $"Orleans cannot start with its grains: {(ex.InnerException ?? ex).Message}";

                plugins.Refuse(grains.Key, grains.Code.Hash, reason);
                logger.LogError(
                    ex,
                    "The hotel starts without the plugin {Key}: {Reason}",
                    grains.Key,
                    reason
                );
                known = Read(taken);

                // Nothing runs it: its code goes as an unloaded plugin's does.
                if (AssemblyLoadContext.GetLoadContext(grains.Assembly) is ByteLoadingAlc context)
                    context.Unload();

                continue;
            }

            taken.AddRange(own);
            services.AddSerializer(x => x.AddAssembly(grains.Assembly));
            plugins.Add(grains);
        }
    }

    /// <summary>The generated type listing an assembly's grains and serializers, when the service is one.</summary>
    private static Type? Manifest(ServiceDescriptor service) =>
        service.ServiceType == typeof(IConfigureOptions<TypeManifestOptions>)
        && !service.IsKeyedService
            ? service.ImplementationType
            : null;

    private static TypeManifestOptions Read(IEnumerable<Type> manifests)
    {
        var options = new TypeManifestOptions();

        foreach (var type in manifests)
            Read(type, options);

        return options;
    }

    private static void Read(Type manifest, TypeManifestOptions options) =>
        (
            (IConfigureOptions<TypeManifestOptions>)
                Activator.CreateInstance(manifest, nonPublic: true)!
        ).Configure(options);
}
