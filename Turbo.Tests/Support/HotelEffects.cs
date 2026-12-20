using System.Collections.Immutable;
using Turbo.Primitives.Gamedata;

namespace Turbo.Tests.Support;

/// <summary>
/// The avatar effects a test's hotel has (<see cref="IAvatarEffectProvider"/>): every number up
/// to <see cref="LAST"/> unless the test names them, as a hotel that took in Habbo's has; none
/// has a length of its own until <see cref="Lasting"/> gives it one.
/// </summary>
internal sealed class HotelEffects(IEnumerable<int>? ids = null) : IAvatarEffectProvider
{
    /// <summary>The last effect a hotel has by default; one past it is an effect it has not.</summary>
    public const int LAST = 1000;

    private readonly Dictionary<int, int?> _effects = (
        ids ?? Enumerable.Range(1, LAST)
    ).ToDictionary(x => x, _ => (int?)null);

    public ImmutableArray<int> Ids => [.. _effects.Keys.Order()];

    public bool Has(int effectId) => _effects.ContainsKey(effectId);

    public int? DurationSecondsOf(int effectId) => _effects.GetValueOrDefault(effectId);

    public Task ReloadAsync(CancellationToken ct) => Task.CompletedTask;

    /// <summary>Gives the effect a length of its own, and the hotel the effect if it had not.</summary>
    public HotelEffects Lasting(int effectId, int seconds)
    {
        _effects[effectId] = seconds;

        return this;
    }
}
