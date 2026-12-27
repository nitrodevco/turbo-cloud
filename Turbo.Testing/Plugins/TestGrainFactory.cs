using System;
using Orleans;
using Orleans.Runtime;

namespace Turbo.Testing;

/// <summary>
/// A grain factory whose grains live in two places: those <paramref name="elsewhere"/> answers a
/// factory for (a plugin's own, in its silo), and the rest.
/// </summary>
internal sealed class TestGrainFactory(IGrainFactory rest, Func<Type, IGrainFactory?> elsewhere)
    : IGrainFactory
{
    private IGrainFactory For<T>() => For(typeof(T));

    private IGrainFactory For(Type type) => elsewhere(type) ?? rest;

    public T GetGrain<T>(Guid primaryKey, string? grainClassNamePrefix = null)
        where T : IGrainWithGuidKey => For<T>().GetGrain<T>(primaryKey, grainClassNamePrefix);

    public T GetGrain<T>(long primaryKey, string? grainClassNamePrefix = null)
        where T : IGrainWithIntegerKey => For<T>().GetGrain<T>(primaryKey, grainClassNamePrefix);

    public T GetGrain<T>(string primaryKey, string? grainClassNamePrefix = null)
        where T : IGrainWithStringKey => For<T>().GetGrain<T>(primaryKey, grainClassNamePrefix);

    public T GetGrain<T>(Guid primaryKey, string keyExtension, string? grainClassNamePrefix = null)
        where T : IGrainWithGuidCompoundKey =>
        For<T>().GetGrain<T>(primaryKey, keyExtension, grainClassNamePrefix);

    public T GetGrain<T>(long primaryKey, string keyExtension, string? grainClassNamePrefix = null)
        where T : IGrainWithIntegerCompoundKey =>
        For<T>().GetGrain<T>(primaryKey, keyExtension, grainClassNamePrefix);

    public T CreateObjectReference<T>(IGrainObserver obj)
        where T : IGrainObserver => For<T>().CreateObjectReference<T>(obj);

    public void DeleteObjectReference<T>(IGrainObserver obj)
        where T : IGrainObserver => For<T>().DeleteObjectReference<T>(obj);

    public IGrain GetGrain(Type grainInterfaceType, Guid grainPrimaryKey) =>
        For(grainInterfaceType).GetGrain(grainInterfaceType, grainPrimaryKey);

    public IGrain GetGrain(Type grainInterfaceType, long grainPrimaryKey) =>
        For(grainInterfaceType).GetGrain(grainInterfaceType, grainPrimaryKey);

    public IGrain GetGrain(Type grainInterfaceType, string grainPrimaryKey) =>
        For(grainInterfaceType).GetGrain(grainInterfaceType, grainPrimaryKey);

    public IGrain GetGrain(Type grainInterfaceType, Guid grainPrimaryKey, string keyExtension) =>
        For(grainInterfaceType).GetGrain(grainInterfaceType, grainPrimaryKey, keyExtension);

    public IGrain GetGrain(Type grainInterfaceType, long grainPrimaryKey, string keyExtension) =>
        For(grainInterfaceType).GetGrain(grainInterfaceType, grainPrimaryKey, keyExtension);

    public T GetGrain<T>(GrainId grainId)
        where T : IAddressable => For<T>().GetGrain<T>(grainId);

    public IAddressable GetGrain(GrainId grainId) => rest.GetGrain(grainId);

    public IAddressable GetGrain(GrainId grainId, GrainInterfaceType interfaceType) =>
        rest.GetGrain(grainId, interfaceType);

    public IAddressable GetGrain(
        Type interfaceType,
        IdSpan grainKey,
        string grainClassNamePrefix
    ) => For(interfaceType).GetGrain(interfaceType, grainKey, grainClassNamePrefix);

    public IAddressable GetGrain(Type interfaceType, IdSpan grainKey) =>
        For(interfaceType).GetGrain(interfaceType, grainKey);
}
