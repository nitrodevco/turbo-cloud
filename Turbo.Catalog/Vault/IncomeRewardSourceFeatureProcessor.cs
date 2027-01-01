using System;
using System.Collections.Generic;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Vault;
using Turbo.Runtime.AssemblyProcessing;

namespace Turbo.Catalog.Vault;

/// <summary>
/// Registers the <see cref="IIncomeRewardSource"/>s an assembly declares: this one's own (the
/// marketplace's sales) as the hotel starts, a plugin's while it is loaded.
/// </summary>
internal sealed class IncomeRewardSourceFeatureProcessor(IIncomeRewardSourceRegistry registry)
    : AssigneeFeatureProcessor<IIncomeRewardSource>
{
    protected override IDisposable Register(
        IReadOnlyList<IIncomeRewardSource> found,
        IServiceProvider services
    )
    {
        foreach (var source in found)
            services.Contributes(
                PluginContributionKinds.INCOME_REWARD_SOURCE,
                source.GetType().Name,
                source.Category.ToString()
            );

        return registry.Register(found);
    }
}
