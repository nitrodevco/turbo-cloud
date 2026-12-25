using System;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Gamedata;

/// <summary>
/// What takes whole tables to work out (an import's preview, the furniture list's tags, the
/// bundles' checks), kept until what it is made from changes. The panel asks for these on every
/// visit, and a page may ask for several at once: each is worked out again only for another
/// version, and one at a time, so those asking together work it out once.
/// </summary>
/// <typeparam name="TVersion">What it is made from, as cheaply as that can be told.</typeparam>
/// <typeparam name="TValue">What is kept.</typeparam>
internal sealed class KeptUntilChanged<TVersion, TValue>
    where TVersion : IEquatable<TVersion>
    where TValue : class?
{
    private readonly SemaphoreSlim _working = new(1, 1);
    private Kept? _kept;

    /// <summary>The value as of <paramref name="version"/>. One that is null is not kept.</summary>
    public async Task<TValue> GetAsync(
        TVersion version,
        Func<Task<TValue>> workOut,
        CancellationToken ct
    )
    {
        if (_kept is { } kept && kept.Version.Equals(version))
            return kept.Value;

        await _working.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            if (_kept is { } done && done.Version.Equals(version))
                return done.Value;

            var value = await workOut().ConfigureAwait(false);

            _kept = value is null ? null : new Kept(version, value);

            return value;
        }
        finally
        {
            _working.Release();
        }
    }

    private sealed record Kept(TVersion Version, TValue Value);
}
