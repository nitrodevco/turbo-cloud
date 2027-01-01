using System;
using System.Collections.Generic;

namespace Turbo.Primitives.Vault;

/// <summary>
/// The <see cref="IIncomeRewardSource"/>s in use now, core's and the live plugins'. The vault asks
/// it at every status and claim, so a source registered while the hotel runs is in the next one,
/// and one whose registration is disposed is not.
/// </summary>
public interface IIncomeRewardSourceRegistry
{
    /// <summary>The sources registered now, in registration order. Never mutated.</summary>
    public IReadOnlyList<IIncomeRewardSource> Sources { get; }

    /// <summary>Registers <paramref name="sources"/>; disposing the result removes them.</summary>
    public IDisposable Register(IEnumerable<IIncomeRewardSource> sources);
}
