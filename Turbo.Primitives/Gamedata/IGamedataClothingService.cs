using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Gamedata;

/// <summary>
/// Clothing made from bundles of the hotel's own. A bundle holds pictures, and nobody can wear it
/// until a piece of the figure data (<see cref="IGamedataFigureService"/>) names what it draws:
/// this reads what a bundle would make, finds those no piece names yet, and makes the pieces.
/// </summary>
public interface IGamedataClothingService
{
    /// <summary>
    /// What a <c>.nitro</c> clothing bundle would make, kept or not, beside what the hotel has under
    /// its name. Throws <see cref="System.ArgumentException"/>, with why, for one that can't be read.
    /// </summary>
    Task<ClothingBundleSnapshot> ReadAsync(string name, byte[] bundle, CancellationToken ct);

    /// <summary>The same for a bundle the hotel has; null when it has none of the name.</summary>
    Task<ClothingBundleSnapshot?> GetAsync(string name, CancellationToken ct);

    /// <summary>The names of the uploaded bundles that draw parts and that no piece is made of.</summary>
    Task<ImmutableArray<string>> ListUnwornAsync(CancellationToken ct);

    /// <summary>
    /// Makes the pieces, or adds to those they name, in one change set; the pieces' ids in the order
    /// given. Each part is found in its bundle by the number the bundle's file had for it, or has now.
    /// With <paramref name="furnitureId"/> that floor furni becomes a clothing furni that gives its
    /// owner those of them only an owner may wear, beside what it gives already. Throws
    /// <see cref="System.ArgumentException"/>, with why and before anything is made, for a bundle, a
    /// part, a piece or a furni that won't do.
    /// </summary>
    Task<ImmutableArray<int>> MakeAsync(
        IReadOnlyList<ClothingPieceDraft> pieces,
        int? furnitureId,
        PlayerId player,
        CancellationToken ct
    );
}
