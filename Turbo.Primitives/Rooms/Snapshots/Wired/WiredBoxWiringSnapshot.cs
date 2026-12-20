using System.Collections.Generic;
using Orleans;
using Turbo.Primitives.Rooms.Enums.Wired;

namespace Turbo.Primitives.Rooms.Snapshots.Wired;

/// <summary>
/// The part of a wired box's settings that says what it is connected to rather than what it
/// does: its picked furni and where each of its slots takes furni and users from. A member left
/// null keeps what the box has; the rest of the box (its params, text, variables) is never
/// touched. Furni are named as the box's editor names them (a wall item by its id made
/// negative). For whoever wires boxes together without the box's own editor.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record WiredBoxWiringSnapshot
{
    [Id(0)]
    public List<int>? StuffIds { get; init; }

    [Id(1)]
    public List<int>? StuffIds2 { get; init; }

    [Id(2)]
    public List<WiredFurniSourceType[]>? FurniSources { get; init; }

    [Id(3)]
    public List<WiredPlayerSourceType[]>? PlayerSources { get; init; }
}
