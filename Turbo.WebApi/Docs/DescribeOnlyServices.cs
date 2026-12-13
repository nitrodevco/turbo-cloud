using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Turbo.WebApi.Docs;

/// <summary>
/// The services a route set is built over when its routes are only read (the API document's
/// build), never called: no database, no silo, no hotel. An options class is its defaults, so
/// the document describes the routes the server ships with; anything else is a stand-in that
/// holds nothing and refuses to be used. Mapping a route may read options and nothing more; an
/// endpoint class that does work as it is constructed fails here, and the document's test says
/// so.
/// </summary>
internal sealed class DescribeOnlyServices : IServiceProvider
{
    private static readonly MethodInfo CREATE_OPTIONS = typeof(Options).GetMethod(
        nameof(Options.Create)
    )!;

    public object? GetService(Type serviceType)
    {
        if (serviceType == typeof(IServiceProvider))
            return this;

        // What the container itself is asked for while a class is constructed: it has none.
        if (serviceType == typeof(IServiceProviderIsService))
            return null;

        if (serviceType == typeof(TimeProvider))
            return TimeProvider.System;

        if (
            serviceType.IsGenericType
            && serviceType.GetGenericTypeDefinition() == typeof(IOptions<>)
        )
        {
            var options = serviceType.GetGenericArguments()[0];

            return CREATE_OPTIONS
                .MakeGenericMethod(options)
                .Invoke(null, [Activator.CreateInstance(options)]);
        }

        if (serviceType.IsInterface)
            return DispatchProxy.Create(serviceType, typeof(StandIn));

        return serviceType.IsAbstract ? null : RuntimeHelpers.GetUninitializedObject(serviceType);
    }

    /// <summary>An interface nothing may call while routes are only being read.</summary>
    public class StandIn : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new InvalidOperationException(
                $"{targetMethod?.DeclaringType?.Name}.{targetMethod?.Name} was called while the API document's routes were read. Mapping a route may read options only: move the work out of the endpoint class's constructor and Map."
            );
    }
}
