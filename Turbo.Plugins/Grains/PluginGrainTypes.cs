using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Orleans.Serialization.TypeSystem;

namespace Turbo.Plugins.Grains;

/// <summary>
/// Resolves the types of plugins with grains, which Orleans names by their assembly, to the code the
/// silo started with. Orleans takes the last assembly loaded by that name, which is another's once
/// a process holds two copies of a plugin, as a test run with two hotels does.
/// </summary>
internal sealed class PluginGrainTypes(PluginGrainHost plugins) : TypeResolver
{
    private readonly CachedTypeResolver _rest = new();
    private readonly ConcurrentDictionary<string, Type> _own = new();

    public override Type ResolveType(string name) =>
        TryResolveType(name, out var type)
            ? type
            : throw new TypeAccessException($"Unable to find a type named {name}");

    public override bool TryResolveType(string name, out Type type)
    {
        if (_own.TryGetValue(name, out type!))
            return true;

        // The plugin's assembly is that of the type or of one of its type arguments.
        if (plugins.IsNamedIn(name))
        {
            if (Type.GetType(name, Find, typeResolver: null, throwOnError: false) is { } own)
            {
                _own[name] = type = own;

                return true;
            }
        }

        return _rest.TryResolveType(name, out type);
    }

    private Assembly? Find(AssemblyName assembly) =>
        plugins.Named(assembly.Name)
        ?? AssemblyLoadContext.Default.Assemblies.FirstOrDefault(x =>
            x.GetName().Name == assembly.Name
        );
}
