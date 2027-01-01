using System;
using System.Collections.Generic;
using Turbo.Primitives.Vault;
using Turbo.Runtime;

namespace Turbo.Catalog.Vault;

/// <summary>Copy-on-write, so a claim being paid keeps the sources it read.</summary>
public sealed class IncomeRewardSourceRegistry : IIncomeRewardSourceRegistry
{
    private readonly CopyOnWriteList<IIncomeRewardSource> _sources = new();

    public IReadOnlyList<IIncomeRewardSource> Sources => _sources.Items;

    public IDisposable Register(IEnumerable<IIncomeRewardSource> sources) => _sources.Add(sources);
}
