using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Orleans;
using Orleans.Runtime;
using Turbo.Plugins.Compilation;
using Turbo.Primitives.Orleans;
using Turbo.Runtime;

namespace Turbo.Plugins.Grains;

/// <summary>
/// One plugin whose grains the silo started with (<c>docs/grains.md</c>): the code they are of,
/// which stays loaded and is what the plugin runs until the server restarts, and its grains that
/// are active. They are built over the plugin's services, so only while the plugin runs
/// (<see cref="Open"/>).
/// </summary>
internal sealed class PluginGrains(string key, PluginCode code)
{
    private readonly Lock _lock = new();
    private readonly Dictionary<IGrainContext, Activation> _active =
    [
        with(ReferenceEqualityComparer.Instance),
    ];

    // The plugin's services while it runs.
    private Run? _run;

    public string Key { get; } = key;

    /// <summary>The plugin's code, with no context to unload: the silo holds its types.</summary>
    public PluginCode Code { get; } = code with { Assembly = code.Assembly with { Alc = null } };

    public Assembly Assembly => Code.Assembly.Assembly;

    /// <summary>
    /// Lets the plugin's grains activate, each over a scope of <paramref name="services"/> with
    /// <paramref name="host"/> behind it. Disposing the result, which the plugin does as it stops
    /// and before its services go, deactivates those active and waits for them, at most
    /// <paramref name="stopWait"/>; from then on a call to one fails.
    /// </summary>
    public IAsyncDisposable Open(
        IServiceProvider services,
        IServiceProvider host,
        TimeSpan stopWait,
        ILogger logger
    )
    {
        var run = new Run(this, services, host, stopWait, logger);

        lock (_lock)
            _run = run;

        return run;
    }

    /// <summary>Builds a grain that is activating. Throws while the plugin does not run.</summary>
    public object Create(IGrainContext context, Type type, ObjectFactory factory)
    {
        Activation activation;

        lock (_lock)
        {
            if (_run is not { } run)
                throw new InvalidOperationException(
                    $"The plugin {Key} is not running, so its grain {type.Name} cannot activate."
                );

            activation = new Activation(run, run.Services.CreateAsyncScope());
            _active.Add(context, activation);
        }

        try
        {
            return factory(
                new CompositeServiceProvider(
                    activation.Scope.ServiceProvider,
                    new GrainServices(context, activation.Run.Host)
                ),
                []
            );
        }
        catch
        {
            lock (_lock)
                _active.Remove(context);

            activation
                .Scope.DisposeAsync()
                .AsTask()
                .LogAndForget(
                    activation.Run.Logger,
                    $"disposing the services of a grain of plugin {Key} that could not be built"
                );

            throw;
        }
    }

    /// <summary>
    /// Disposes a deactivated grain and what was built for it. Orleans calls it on the grain's own
    /// scheduler, so nothing here leaves it, as in grain code.
    /// </summary>
    public async ValueTask DisposeAsync(IGrainContext context, object instance)
    {
        try
        {
            switch (instance)
            {
                case IAsyncDisposable async:
                    await async.DisposeAsync().ConfigureAwait(true);
                    break;
                case IDisposable disposable:
                    disposable.Dispose();
                    break;
            }
        }
        finally
        {
            Activation? activation;

            lock (_lock)
                _active.Remove(context, out activation);

            if (activation is not null)
                await activation.Scope.DisposeAsync().ConfigureAwait(true);
        }
    }

    private async ValueTask CloseAsync(Run run)
    {
        List<IGrainContext> active;

        lock (_lock)
        {
            if (_run == run)
                _run = null;

            active = [.. _active.Where(x => x.Value.Run == run).Select(x => x.Key)];
        }

        if (active.Count == 0)
            return;

        foreach (var context in active)
            context.Deactivate(
                new DeactivationReason(
                    DeactivationReasonCode.ApplicationRequested,
                    $"The plugin {Key} is stopping."
                )
            );

        try
        {
            await Task.WhenAll(active.Select(x => x.Deactivated))
                .WaitAsync(run.StopWait)
                .ConfigureAwait(true);
        }
        catch (TimeoutException)
        {
            run.Logger.LogWarning(
                "{Count} grains of plugin {Key} did not deactivate within {Wait}; it stops without them, so what they had not saved may be lost",
                active.Count(x => !x.Deactivated.IsCompleted),
                Key,
                run.StopWait
            );
        }
    }

    /// <summary>An active grain's scope of the plugin's services, and the run they are of.</summary>
    private sealed record Activation(Run Run, AsyncServiceScope Scope);

    /// <summary>The plugin from one start to its stop.</summary>
    private sealed class Run(
        PluginGrains grains,
        IServiceProvider services,
        IServiceProvider host,
        TimeSpan stopWait,
        ILogger logger
    ) : IAsyncDisposable
    {
        public IServiceProvider Services { get; } = services;

        public IServiceProvider Host { get; } = host;

        public TimeSpan StopWait { get; } = stopWait;

        public ILogger Logger { get; } = logger;

        public ValueTask DisposeAsync() => grains.CloseAsync(this);
    }

    /// <summary>The host's services, and the grain's own context.</summary>
    private sealed class GrainServices(IGrainContext context, IServiceProvider host)
        : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(IGrainContext) ? context : host.GetService(serviceType);
    }
}
