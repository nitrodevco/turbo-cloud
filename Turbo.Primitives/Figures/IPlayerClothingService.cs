using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Figures.Snapshots;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Figures;

/// <summary>
/// The clothing players own: the figure sets the figure data marks as sold, which a player may
/// wear only once they have them. A player online is told what they own when it changes, as the
/// client's avatar editor offers a sold piece only to its owner.
/// </summary>
public interface IPlayerClothingService
{
    public Task<ImmutableHashSet<int>> GetOwnedAsync(PlayerId playerId, CancellationToken ct);

    /// <summary>
    /// The sets the player owns that are numbered: bound from a limited clothing furni, whose
    /// number and series size they keep. None for a player whose clothing is all ordinary.
    /// </summary>
    public Task<ImmutableArray<PlayerFigureSetSnapshot>> GetNumberedAsync(
        PlayerId playerId,
        CancellationToken ct
    );

    /// <summary>Gives the player these sets, not numbered; the number they didn't have yet.</summary>
    public Task<int> GrantAsync(PlayerId playerId, IEnumerable<int> setIds, CancellationToken ct);

    /// <summary>
    /// The class names of the clothing furni the player has bound
    /// (<c>FigureSetIdsMessage.boundFurnitureNames</c>).
    /// </summary>
    public Task<ImmutableArray<string>> GetBoundFurnitureNamesAsync(
        PlayerId playerId,
        CancellationToken ct
    );

    /// <summary>
    /// Binds a clothing furni to the player: its sets are theirs and its definition is among the
    /// bound ones. The player, if online, is told what they own and have bound either way, as the
    /// client puts the clothes on when that answer lists the furni.
    /// <para>
    /// A numbered (limited) furni gives every set it lists its number and the size of its
    /// series (<paramref name="serialNumber"/> above zero). <b>The first number a set is given
    /// is the one it keeps</b>: a set owned without a number takes it, and a set that has one
    /// already keeps it when another copy of the furni, with another number, is bound later.
    /// What the player wears is then shown with its number where they are, without their
    /// changing looks.
    /// </para>
    /// </summary>
    /// <param name="serialNumber">The furni's number in its series; 0 for one that has none.</param>
    /// <param name="seriesSize">How many the series has; 0 when not known.</param>
    public Task BindFurnitureAsync(
        PlayerId playerId,
        int definitionId,
        IEnumerable<int> setIds,
        int serialNumber,
        int seriesSize,
        CancellationToken ct
    );

    /// <summary>Takes these sets from the player; the number they had.</summary>
    public Task<int> RevokeAsync(PlayerId playerId, IEnumerable<int> setIds, CancellationToken ct);

    /// <summary>Tells the player, if online, what they own and the clothing furni they have bound.</summary>
    public Task SendOwnedAsync(PlayerId playerId, CancellationToken ct);
}
