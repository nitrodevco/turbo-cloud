using System;
using System.Linq;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Rooms.Configuration;

namespace Turbo.Rooms.Wired;

/// <summary>
/// Which furni are the antennas signals go to (<see cref="WiredConfig.AntennaLogicNames"/>): known
/// by their class name, which Habbo's antennas keep whatever logic a hotel gave them, or by their
/// logic.
/// </summary>
internal static class WiredAntennas
{
    /// <summary>Whether a signal box takes the furni; an empty list takes any.</summary>
    public static bool TakesAsAntenna(this WiredConfig config, IRoomItem? item) =>
        config.AntennaLogicNames is not { Length: > 0 }
        || (item is not null && config.IsListedAntenna(item));

    /// <summary>Whether the furni is one of the listed antennas; an empty list names none.</summary>
    public static bool IsListedAntenna(this WiredConfig config, IRoomItem item) =>
        config.AntennaLogicNames is { } antennas
        && (
            antennas.Contains(item.Definition.Name, StringComparer.OrdinalIgnoreCase)
            || antennas.Contains(item.Definition.LogicName, StringComparer.OrdinalIgnoreCase)
        );
}
