using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Primitives.Gamedata;

/// <summary>
/// The avatar effects the hotel has: each is a row (<c>avatar_effects</c>) whose library has a
/// file, so the client can draw it. An effect's number is its row's, and nothing else says
/// which numbers are effects. Read from memory: loaded as the server starts, and again whenever
/// an effect library is kept or removed.
/// </summary>
public interface IAvatarEffectProvider
{
    /// <summary>Every effect the hotel has, ascending.</summary>
    ImmutableArray<int> Ids { get; }

    /// <summary>Whether the hotel has the effect.</summary>
    bool Has(int effectId);

    /// <summary>
    /// Seconds one use of the effect lasts, when it has a length of its own; null for the
    /// hotel's usual one, and for an effect the hotel has not.
    /// </summary>
    int? DurationSecondsOf(int effectId);

    Task ReloadAsync(CancellationToken ct);
}
