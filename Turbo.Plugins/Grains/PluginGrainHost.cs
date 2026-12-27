using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Turbo.Plugins.Grains;

/// <summary>
/// The plugins whose grains the silo started with, by key and by assembly. Orleans fixes its grain
/// types as the silo is built, so a plugin with grains runs this code until the server restarts;
/// <see cref="PluginManager"/> keeps a changed or new one waiting for that.
/// </summary>
internal sealed class PluginGrainHost
{
    private readonly ConcurrentDictionary<string, PluginGrains> _byKey = new(
        StringComparer.OrdinalIgnoreCase
    );
    private readonly ConcurrentDictionary<Assembly, PluginGrains> _byAssembly = new();
    private readonly ConcurrentDictionary<string, (string Hash, string Reason)> _refused = new(
        StringComparer.OrdinalIgnoreCase
    );

    public PluginGrains? Find(string key) => _byKey.GetValueOrDefault(key);

    public PluginGrains? Of(Assembly assembly) => _byAssembly.GetValueOrDefault(assembly);

    /// <summary>The code of the plugin whose assembly has this name; null when none has.</summary>
    public Assembly? Named(string? assembly) =>
        _byKey.Values.FirstOrDefault(x => x.Assembly.GetName().Name == assembly)?.Assembly;

    /// <summary>Whether a type's full name names one of the plugins' assemblies.</summary>
    public bool IsNamedIn(string type) =>
        _byKey.Values.Any(x => type.Contains(x.Assembly.GetName().Name!, StringComparison.Ordinal));

    public void Add(PluginGrains grains)
    {
        _byKey[grains.Key] = grains;
        _byAssembly[grains.Assembly] = grains;
    }

    /// <summary>
    /// Notes why the silo started without the grains of the plugin as it was then: a restart does
    /// not start them either until its code changes.
    /// </summary>
    public void Refuse(string key, string hash, string reason) => _refused[key] = (hash, reason);

    /// <summary>Why this code of the plugin's was left out as the silo started; null when it was not.</summary>
    public string? RefusalOf(string key, string hash) =>
        _refused.TryGetValue(key, out var refused) && refused.Hash == hash ? refused.Reason : null;
}
