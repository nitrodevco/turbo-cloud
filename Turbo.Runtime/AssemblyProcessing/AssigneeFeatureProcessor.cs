using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;

namespace Turbo.Runtime.AssemblyProcessing;

/// <summary>
/// The scan for one interface whose classes only have to be built and registered: each public,
/// concrete, top-level class of the assembly implementing <typeparamref name="T"/> is built once
/// with the assembly's services and handed to <see cref="Register"/>. As the assembly unloads its
/// registration goes first, then every instance that is <see cref="IDisposable"/> is disposed.
/// </summary>
public abstract class AssigneeFeatureProcessor<T> : IAssemblyFeatureProcessor
    where T : class
{
    public Task<IDisposable> ProcessAsync(
        Assembly assembly,
        IServiceProvider pluginServices,
        CancellationToken ct = default
    )
    {
        var found = AssemblyExplorer
            .FindAssignees(assembly, typeof(T))
            .Where(Takes)
            .Select(concrete => (T)ActivatorUtilities.CreateInstance(pluginServices, concrete))
            .ToList();

        var registrations = new CompositeDisposable();

        if (found.Count == 0)
            return Task.FromResult<IDisposable>(registrations);

        // Disposed in reverse: the registration goes first, so nothing is asked of an instance as
        // it is being disposed.
        registrations.Add(found.OfType<IDisposable>());

        try
        {
            registrations.Add(Register(found, pluginServices));
        }
        catch
        {
            // The assembly fails to load; what was built for it must not outlive that.
            registrations.Dispose();

            throw;
        }

        return Task.FromResult<IDisposable>(registrations);
    }

    /// <summary>Whether the scan builds <paramref name="concrete"/>; every one by default.</summary>
    protected virtual bool Takes(Type concrete) => true;

    /// <summary>
    /// Registers what the scan built, noting each as a contribution of <paramref name="services"/>'
    /// plugin; disposing the result removes it.
    /// </summary>
    protected abstract IDisposable Register(IReadOnlyList<T> found, IServiceProvider services);
}
