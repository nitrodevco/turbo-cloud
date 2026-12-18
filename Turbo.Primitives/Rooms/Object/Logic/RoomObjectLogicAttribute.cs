using System;

namespace Turbo.Primitives.Rooms.Object.Logic;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class RoomObjectLogicAttribute(string key) : Attribute
{
    public string Key { get; } = key;

    /// <summary>
    /// Whether a furni of this logic does nothing without its definition's custom params (the
    /// effect a tile gives, the clothing sets a clothing furni unlocks): the furni library tags a
    /// definition of it whose custom params are empty.
    /// </summary>
    public bool NeedsCustomParams { get; init; }
}
