using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Wired;

namespace WiredBlueprints;

/// <summary>
/// The room a blueprint is built in, as one player: the virtual wired calls of the room grain
/// (<c>IRoomGrain.Wired</c>). Every call answers as the room does for that player, so a player
/// who may not build virtual wired there builds nothing.
/// </summary>
public interface IBlueprintRoom
{
    /// <summary>Every wired stack of the room; null when the player may not build here.</summary>
    Task<IReadOnlyList<WiredStackSnapshot>?> StacksAsync(CancellationToken ct);

    /// <summary>
    /// Adds a virtual item of the furni named <paramref name="type"/> to a new stack; null when
    /// there is no such furni, it is no wired furni, or the room refuses it.
    /// </summary>
    Task<VirtualWiredItemSnapshot?> AddAsync(string type, CancellationToken ct);

    /// <summary>Moves a virtual item to a place in a stack; stack 0 is a new one.</summary>
    Task<bool> MoveAsync(int itemId, int stackId, int position, CancellationToken ct);

    Task<bool> RemoveAsync(int itemId, CancellationToken ct);

    /// <summary>A box as its editor reads it; null for what is no box.</summary>
    Task<WiredDataSnapshot?> BoxAsync(int itemId, CancellationToken ct);

    Task<WiredSaveResult> WireAsync(
        int itemId,
        WiredBoxWiringSnapshot wiring,
        CancellationToken ct
    );

    /// <summary>How often each virtual wired item has flashed since the room loaded; null when the player may not read it.</summary>
    Task<IReadOnlyList<WiredActivitySnapshot>?> ActivityAsync(CancellationToken ct);

    /// <summary>Runs a trigger's stack as though it had fired for the player; whether the room took the run.</summary>
    Task<bool> TestAsync(int itemId, CancellationToken ct);
}
